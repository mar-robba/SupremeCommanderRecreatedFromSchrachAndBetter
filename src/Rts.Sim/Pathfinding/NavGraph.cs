using System.Numerics;
using Rts.Sim.Core;

namespace Rts.Sim.Pathfinding;

/// <summary>
/// Hierarchical abstraction (HPA*-style) of a <see cref="NavGrid"/> for one clearance class.
/// The map is cut into <see cref="S"/>x<see cref="S"/> sectors; inside each sector the cells passable for the
/// clearance class are split into 4-connected <b>regions</b>. Regions of neighbouring sectors that touch are linked
/// by portal edges (cost = rep -> portal midpoint -> rep). Connected components over that graph give O(1)
/// reachability tests. Structures change only the sectors they touch: those are relabelled and the global arrays
/// are rebuilt (cheap: a few thousand regions), bumping <see cref="Version"/>.
/// <para>(E2) Compact layout: a sector with no passable cell or with every cell passable (one region) stores no
/// labels; a mixed sector stores a byte per cell (its local region id, at most 128 regions in 16x16 cells) in a
/// pooled block. Regions, their bounding boxes (sector-local, 4 bits per coordinate) and the portals (3 bytes:
/// both local regions and the doubled midpoint offset) live in flat arrays in sector / border order.</para>
/// Mutated only in sequential phases; read concurrently by path solvers.
/// </summary>
public sealed class NavGraph
{
    public const int S = 16;
    /// <summary>Cells per sector.</summary>
    public const int SC = S * S;
    private const byte NoLabel = 0xFF;
    /// <summary>Sector kinds in <see cref="_secLabel"/> (a value >= 0 is the sector's label block).</summary>
    private const int KindNone = -1, KindFull = -2;

    public readonly NavGrid Grid;
    public readonly int Req;
    /// <summary>(11a-1) Index in PathService's graph table (grid slot * stride + Req): the goal-field cache key.</summary>
    public int Slot;
    public readonly int SX, SY, SectorCount;
    public int Version;

    /// <summary>(E2) Per sector: <see cref="KindNone"/> (no passable cell), <see cref="KindFull"/> (every cell
    /// passable: one region, local id 0), else the index of its block of <see cref="SC"/> bytes in
    /// <see cref="_labels"/> (local region id per cell, row-major in the sector, <see cref="NoLabel"/> = not
    /// passable). Blocks of sectors that became uniform go to a free list.</summary>
    private readonly int[] _secLabel;
    private byte[] _labels;
    private int _blocks;
    private readonly List<int> _freeBlocks = new();

    /// <summary>A portal (3 bytes). Named Port, not Portal: saves before E2 hold a NavGraph+Portal struct of ushorts,
    /// which old saves now read as a type that no longer exists (dropped with the [NoSave] graphs).</summary>
    private struct Port
    {
        public byte A, B;   // local region in the west/north sector, local region in the east/south sector
        public byte Mid2;   // twice the portal midpoint's offset along the border (the midpoint lies on the border)
    }

    /// <summary>Portals of border b (sector*2 + 0 = east border, + 1 = south border): _ports[_portStart[b] .. _portStart[b + 1]).</summary>
    private int[] _portStart;
    private Port[] _ports;

    // Global arrays: regions in sector order (SectorBase[s] + local id).
    public int RegionCount { get; private set; }
    public int[] SectorBase;
    public int[] RegSector = [];
    public int[] RegRep = [];
    public int[] RegComp = [];
    /// <summary>Bounding box of each region in sector-local cells: minX | minZ &lt;&lt; 4 | maxX &lt;&lt; 8 | maxZ &lt;&lt; 12.</summary>
    private ushort[] _regBox = [];
    public int[] EdgeStart = [];
    public int[] EdgeTo = [];
    public int[] EdgeCost = [];

    public NavGraph(NavGrid grid, int req)
    {
        Grid = grid;
        Req = req;
        SX = (grid.Width + S - 1) / S;
        SY = (grid.Height + S - 1) / S;
        SectorCount = SX * SY;
        _secLabel = new int[SectorCount];
        SectorBase = new int[SectorCount + 1];
        // Each pass writes only the data of its own sector (or border); the blocks are numbered in sector order.
        Par.For(SectorCount, 64, (_, a, b) => { for (int s = a; s < b; s++) _secLabel[s] = Classify(s); });
        int blocks = 0;
        for (int s = 0; s < SectorCount; s++) if (_secLabel[s] >= 0) _secLabel[s] = blocks++;
        _blocks = blocks;
        _labels = new byte[blocks * SC];
        Par.For(SectorCount, 16, (_, a, b) =>
        {
            for (int s = a; s < b; s++)
            {
                int k = _secLabel[s];
                SectorBase[s + 1] = k == KindNone ? 0 : k == KindFull ? 1 : LabelSector(s, _labels.AsSpan(k * SC, SC));
            }
        });
        for (int s = 0; s < SectorCount; s++) SectorBase[s + 1] += SectorBase[s];
        int n = RegionCount = SectorBase[SectorCount];
        RegSector = new int[n];
        RegRep = new int[n];
        RegComp = new int[n];
        _regBox = new ushort[n];
        Par.For(SectorCount, 16, (_, a, b) => { for (int s = a; s < b; s++) RegionInfos(s); });
        _portStart = new int[SectorCount * 2 + 1];
        Par.For(SectorCount, 32, (_, a, b) =>
        {
            for (int s = a; s < b; s++)
            {
                _portStart[s * 2 + 1] = ScanBorder(s, 0, default);
                _portStart[s * 2 + 2] = ScanBorder(s, 1, default);
            }
        });
        for (int b = 0; b < SectorCount * 2; b++) _portStart[b + 1] += _portStart[b];
        _ports = new Port[_portStart[SectorCount * 2]];
        Par.For(SectorCount, 32, (_, a, b) =>
        {
            for (int s = a; s < b; s++)
            for (int dir = 0; dir < 2; dir++)
            {
                int bi = s * 2 + dir;
                if (_portStart[bi + 1] > _portStart[bi]) ScanBorder(s, dir, _ports.AsSpan(_portStart[bi], _portStart[bi + 1] - _portStart[bi]));
            }
        });
        RebuildEdges();
    }

    public int SectorOfCell(int cell) => (cell % Grid.Width) / S + (cell / Grid.Width) / S * SX;

    /// <summary>Local region id of a cell inside its sector, or -1 if the cell is not passable for this clearance class.</summary>
    public int LabelOf(int cell)
    {
        int w = Grid.Width;
        int x = cell % w, z = cell / w;
        return Label(_secLabel[x / S + z / S * SX], (z % S) * S + x % S);
    }

    /// <summary>Global region of a cell, or -1 if the cell is not passable for this clearance class.</summary>
    public int RegionOfCell(int cell)
    {
        int w = Grid.Width;
        int x = cell % w, z = cell / w;
        int s = x / S + z / S * SX;
        int l = Label(_secLabel[s], (z % S) * S + x % S);
        return l < 0 ? -1 : SectorBase[s] + l;
    }

    public int ComponentOfCell(int cell)
    {
        int r = RegionOfCell(cell);
        return r < 0 ? -1 : RegComp[r];
    }

    /// <summary>(E2) Label bytes (mixed sectors only) and sectors stored without labels, for the scale probe.</summary>
    public (int mixedSectors, int uniformSectors, long labelBytes) LabelStats()
    {
        int mixed = 0;
        foreach (int k in _secLabel) if (k >= 0) mixed++;
        return (mixed, SectorCount - mixed, _labels.LongLength);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int Label(int kind, int local)
    {
        if (kind == KindNone) return -1;
        if (kind == KindFull) return 0;
        byte b = _labels[kind * SC + local];
        return b == NoLabel ? -1 : b;
    }

    private void SectorRect(int s, out int cx0, out int cz0, out int cw, out int ch)
    {
        cx0 = s % SX * S;
        cz0 = s / SX * S;
        cw = Math.Min(Grid.Width, cx0 + S) - cx0;
        ch = Math.Min(Grid.Height, cz0 + S) - cz0;
    }

    /// <summary>KindNone, KindFull, or 0 for a mixed sector (some cells passable, some not).</summary>
    private int Classify(int s)
    {
        SectorRect(s, out int cx0, out int cz0, out int cw, out int ch);
        int w = Grid.Width, req = Req, pass = 0;
        var clear = Grid.Clear;
        for (int lz = 0; lz < ch; lz++)
        {
            int row = (cz0 + lz) * w + cx0;
            for (int lx = 0; lx < cw; lx++)
                if (clear[row + lx] >= req) pass++;
        }
        return pass == 0 ? KindNone : pass == cw * ch ? KindFull : 0;
    }

    /// <summary>Marks the sectors overlapping the (inclusive) cell rectangle for relabelling. SEQUENTIAL.</summary>
    public void MarkDirty(int x0, int z0, int x1, int z1)
    {
        _dirty ??= new bool[SectorCount];
        int sx0 = Math.Max(0, x0 / S), sx1 = Math.Min(SX - 1, x1 / S);
        int sz0 = Math.Max(0, z0 / S), sz1 = Math.Min(SY - 1, z1 / S);
        for (int sz = sz0; sz <= sz1; sz++)
        for (int sx = sx0; sx <= sx1; sx++)
            _dirty[sz * SX + sx] = true;
        _anyDirty = true;
    }

    /// <summary>Relabels dirty sectors, rescans the borders touching them and rebuilds the graph once. SEQUENTIAL.</summary>
    public void CommitDirty()
    {
        if (!_anyDirty || _dirty == null) return;
        _anyDirty = false;
        Span<byte> scratch = stackalloc byte[SC];
        _dirtyList.Clear();
        _dirtyCount.Clear();
        bool countsChanged = false;
        for (int s = 0; s < SectorCount; s++)
        {
            if (!_dirty[s]) continue;
            int count = LabelSector(s, scratch);
            StoreLabels(s, scratch, count);
            _dirtyList.Add(s);
            _dirtyCount.Add(count);
            if (count != SectorBase[s + 1] - SectorBase[s]) countsChanged = true;
        }
        if (countsChanged) Relayout();
        foreach (int s in _dirtyList) RegionInfos(s);
        RescanBorders();
        Array.Clear(_dirty);
        RebuildEdges();
    }

    private bool[]? _dirty;
    private bool _anyDirty;
    private readonly List<int> _dirtyList = new();
    private readonly List<int> _dirtyCount = new();

    /// <summary>Flood-fills the passable cells of sector s into 4-connected regions: lab gets the local id per cell
    /// (row-major in the sector, ids in order of each region's first cell), returns the region count.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    private int LabelSector(int s, Span<byte> lab)
    {
        SectorRect(s, out int cx0, out int cz0, out int cw, out int ch);
        int w = Grid.Width, req = Req;
        var clear = Grid.Clear;
        lab.Fill(NoLabel);
        Span<byte> stack = stackalloc byte[SC]; // a cell is pushed once (labelled when pushed)
        int count = 0;
        for (int lz = 0; lz < ch; lz++)
        for (int lx = 0; lx < cw; lx++)
        {
            int li = lz * S + lx;
            if (lab[li] != NoLabel || clear[(cz0 + lz) * w + cx0 + lx] < req) continue;
            byte id = (byte)count++;
            int sp = 0;
            lab[li] = id;
            stack[sp++] = (byte)li;
            while (sp > 0)
            {
                int cur = stack[--sp];
                int px = cur % S, pz = cur / S;
                int c = (cz0 + pz) * w + cx0 + px;
                if (px > 0 && lab[cur - 1] == NoLabel && clear[c - 1] >= req) { lab[cur - 1] = id; stack[sp++] = (byte)(cur - 1); }
                if (px < cw - 1 && lab[cur + 1] == NoLabel && clear[c + 1] >= req) { lab[cur + 1] = id; stack[sp++] = (byte)(cur + 1); }
                if (pz > 0 && lab[cur - S] == NoLabel && clear[c - w] >= req) { lab[cur - S] = id; stack[sp++] = (byte)(cur - S); }
                if (pz < ch - 1 && lab[cur + S] == NoLabel && clear[c + w] >= req) { lab[cur + S] = id; stack[sp++] = (byte)(cur + S); }
            }
        }
        return count;
    }

    /// <summary>Stores freshly computed labels of sector s: uniform sectors drop their block, mixed ones keep or get one.</summary>
    private void StoreLabels(int s, ReadOnlySpan<byte> lab, int count)
    {
        int old = _secLabel[s];
        int kind = count == 0 ? KindNone : Classify(s) == KindFull ? KindFull : old >= 0 ? old : NewBlock();
        if (old >= 0 && kind < 0) _freeBlocks.Add(old);
        if (kind >= 0) lab.CopyTo(_labels.AsSpan(kind * SC, SC));
        _secLabel[s] = kind;
    }

    private int NewBlock()
    {
        if (_freeBlocks.Count > 0)
        {
            int b = _freeBlocks[^1];
            _freeBlocks.RemoveAt(_freeBlocks.Count - 1);
            return b;
        }
        if ((_blocks + 1) * SC > _labels.Length) Array.Resize(ref _labels, (_blocks + 4 + _blocks / 8) * SC);
        return _blocks++;
    }

    /// <summary>Representative (member cell closest to the region centroid, ties: first in row-major order) and
    /// bounding box of every region of sector s, written at SectorBase[s].</summary>
    private void RegionInfos(int s)
    {
        int b0 = SectorBase[s], count = SectorBase[s + 1] - b0;
        if (count == 0) return;
        SectorRect(s, out int cx0, out int cz0, out int cw, out int ch);
        int w = Grid.Width, kind = _secLabel[s];
        Span<int> num = stackalloc int[count];
        Span<long> sumX = stackalloc long[count], sumZ = stackalloc long[count];
        Span<int> box = stackalloc int[count * 4]; // minX, minZ, maxX, maxZ (local)
        for (int l = 0; l < count; l++) { box[l * 4] = box[l * 4 + 1] = S; box[l * 4 + 2] = box[l * 4 + 3] = -1; }
        for (int lz = 0; lz < ch; lz++)
        for (int lx = 0; lx < cw; lx++)
        {
            int l = Label(kind, lz * S + lx);
            if (l < 0) continue;
            num[l]++;
            sumX[l] += cx0 + lx;
            sumZ[l] += cz0 + lz;
            if (lx < box[l * 4]) box[l * 4] = lx;
            if (lz < box[l * 4 + 1]) box[l * 4 + 1] = lz;
            if (lx > box[l * 4 + 2]) box[l * 4 + 2] = lx;
            if (lz > box[l * 4 + 3]) box[l * 4 + 3] = lz;
        }
        for (int l = 0; l < count; l++)
        {
            float mx = (float)sumX[l] / num[l], mz = (float)sumZ[l] / num[l];
            float best = float.MaxValue;
            int rep = 0;
            int x0 = box[l * 4], z0 = box[l * 4 + 1], x1 = box[l * 4 + 2], z1 = box[l * 4 + 3];
            for (int lz = z0; lz <= z1; lz++)
            for (int lx = x0; lx <= x1; lx++)
            {
                if (Label(kind, lz * S + lx) != l) continue;
                int rx = cx0 + lx, rz = cz0 + lz;
                float d = (rx - mx) * (rx - mx) + (rz - mz) * (rz - mz);
                if (d < best) { best = d; rep = rz * w + rx; }
            }
            RegRep[b0 + l] = rep;
            RegSector[b0 + l] = s;
            _regBox[b0 + l] = (ushort)(x0 | z0 << 4 | x1 << 8 | z1 << 12);
        }
    }

    /// <summary>New region layout after dirty sectors changed their region counts: the regions of the other sectors
    /// move with their runs (Array.Copy between dirty sectors); the dirty ones are filled by RegionInfos after.</summary>
    private void Relayout()
    {
        var oldBase = SectorBase;
        var nb = new int[SectorCount + 1];
        for (int s = 0, di = 0; s < SectorCount; s++)
        {
            int c = di < _dirtyList.Count && _dirtyList[di] == s ? _dirtyCount[di++] : oldBase[s + 1] - oldBase[s];
            nb[s + 1] = nb[s] + c;
        }
        int n = nb[SectorCount];
        var sec = new int[n];
        var rep = new int[n];
        var bx = new ushort[n];
        for (int s = 0, di = 0; ;)
        {
            int e = di < _dirtyList.Count ? _dirtyList[di] : SectorCount; // the run [s, e) is unchanged
            int o0 = oldBase[s], len = oldBase[e] - o0;
            if (len > 0)
            {
                Array.Copy(RegSector, o0, sec, nb[s], len);
                Array.Copy(RegRep, o0, rep, nb[s], len);
                Array.Copy(_regBox, o0, bx, nb[s], len);
            }
            if (e >= SectorCount) break;
            s = e + 1;
            di++;
        }
        SectorBase = nb;
        RegSector = sec;
        RegRep = rep;
        _regBox = bx;
        RegComp = new int[n];
        RegionCount = n;
    }

    private bool BorderDirty(int s, int dir)
    {
        if (_dirty![s]) return true;
        return dir == 0 ? s % SX + 1 < SX && _dirty[s + 1] : s / SX + 1 < SY && _dirty[s + SX];
    }

    /// <summary>Rescans the borders touching a dirty sector (east border: s and s+1, south border: s and s+SX): in
    /// place when every rescanned border keeps its portal count, else into new portal arrays.</summary>
    private void RescanBorders()
    {
        Span<Port> tmp = stackalloc Port[S + 1];
        bool same = true;
        for (int s = 0; s < SectorCount && same; s++)
        for (int dir = 0; dir < 2; dir++)
        {
            if (!BorderDirty(s, dir)) continue;
            int b = s * 2 + dir;
            if (ScanBorder(s, dir, tmp) != _portStart[b + 1] - _portStart[b]) { same = false; break; }
        }
        if (same)
        {
            for (int s = 0; s < SectorCount; s++)
            for (int dir = 0; dir < 2; dir++)
            {
                int b = s * 2 + dir;
                if (BorderDirty(s, dir)) ScanBorder(s, dir, _ports.AsSpan(_portStart[b], _portStart[b + 1] - _portStart[b]));
            }
            return;
        }
        var ns = new int[_portStart.Length];
        for (int s = 0; s < SectorCount; s++)
        for (int dir = 0; dir < 2; dir++)
        {
            int b = s * 2 + dir;
            ns[b + 1] = ns[b] + (BorderDirty(s, dir) ? ScanBorder(s, dir, tmp) : _portStart[b + 1] - _portStart[b]);
        }
        var np = new Port[ns[^1]];
        for (int s = 0; s < SectorCount; s++)
        for (int dir = 0; dir < 2; dir++)
        {
            int b = s * 2 + dir, len = ns[b + 1] - ns[b];
            if (len == 0) continue;
            if (BorderDirty(s, dir)) ScanBorder(s, dir, np.AsSpan(ns[b], len));
            else Array.Copy(_ports, _portStart[b], np, ns[b], len);
        }
        _portStart = ns;
        _ports = np;
    }

    /// <summary>Finds portals (runs of touching cell pairs between the same two regions) on a sector border; writes
    /// them into dst (as many as fit) and returns their count.</summary>
    private int ScanBorder(int s, int dir, Span<Port> dst)
    {
        int sx = s % SX, sz = s / SX;
        if (dir == 0 && sx + 1 >= SX) return 0;
        if (dir == 1 && sz + 1 >= SY) return 0;
        int ka = _secLabel[s], kb = _secLabel[dir == 0 ? s + 1 : s + SX];
        if (ka == KindNone || kb == KindNone) return 0;
        int len = dir == 0 ? Math.Min(Grid.Height, sz * S + S) - sz * S : Math.Min(Grid.Width, sx * S + S) - sx * S;
        int runA = -1, runB = -1, runStart = 0, count = 0;
        for (int k = 0; k <= len; k++)
        {
            int a = -1, b = -1;
            if (k < len)
            {
                // East border: last column of s, first column of s+1; south border: last row of s, first row of s+SX.
                int la = dir == 0 ? k * S + S - 1 : (S - 1) * S + k;
                int lb = dir == 0 ? k * S : k;
                int va = Label(ka, la), vb = Label(kb, lb);
                if (va >= 0 && vb >= 0) { a = va; b = vb; }
            }
            if (a == runA && b == runB && a >= 0) continue;
            if (runA >= 0)
            {
                if (count < dst.Length) dst[count] = new Port { A = (byte)runA, B = (byte)runB, Mid2 = (byte)(runStart + k) };
                count++;
            }
            runA = a; runB = b; runStart = k;
        }
        return count;
    }

    private Vector2 PortalMid(int s, int dir, in Port p)
    {
        float mid = p.Mid2 * 0.5f; // (runStart + runEnd - 1) / 2 + 0.5, exact in floats
        int sx = s % SX, sz = s / SX;
        return dir == 0 ? new Vector2(sx * S + S, sz * S + mid) : new Vector2(sx * S + mid, sz * S + S);
    }

    /// <summary>Rebuilds the CSR adjacency and the connected components from the regions and portals.</summary>
    private void RebuildEdges()
    {
        int n = RegionCount;
        if (EdgeStart.Length < n + 1) EdgeStart = new int[n + 1]; // (A3) n = 0 (no cell fits this layer and size) needs EdgeStart[0]
        // Degree count, then fill (each portal yields two directed edges).
        Array.Clear(EdgeStart, 0, n + 1);
        int edges = 0;
        for (int s = 0; s < SectorCount; s++)
        for (int dir = 0; dir < 2; dir++)
        {
            int b = s * 2 + dir;
            if (_portStart[b + 1] == _portStart[b]) continue;
            int t = dir == 0 ? s + 1 : s + SX;
            for (int p = _portStart[b]; p < _portStart[b + 1]; p++)
            {
                EdgeStart[SectorBase[s] + _ports[p].A + 1]++;
                EdgeStart[SectorBase[t] + _ports[p].B + 1]++;
                edges += 2;
            }
        }
        for (int r = 0; r < n; r++) EdgeStart[r + 1] += EdgeStart[r];
        if (EdgeTo.Length < edges)
        {
            int cap = EdgeTo.Length == 0 ? edges : edges + edges / 16 + 16;
            EdgeTo = new int[cap];
            EdgeCost = new int[cap];
        }
        // EdgeStart[r] serves as region r's write cursor (it ends at the start of r + 1), then shifts back.
        int w = Grid.Width;
        for (int s = 0; s < SectorCount; s++)
        for (int dir = 0; dir < 2; dir++)
        {
            int b = s * 2 + dir;
            if (_portStart[b + 1] == _portStart[b]) continue;
            int t = dir == 0 ? s + 1 : s + SX;
            for (int p = _portStart[b]; p < _portStart[b + 1]; p++)
            {
                ref var pt = ref _ports[p];
                int ra = SectorBase[s] + pt.A, rb = SectorBase[t] + pt.B;
                var mid = PortalMid(s, dir, pt);
                var pa = new Vector2(RegRep[ra] % w + 0.5f, RegRep[ra] / w + 0.5f);
                var pb = new Vector2(RegRep[rb] % w + 0.5f, RegRep[rb] / w + 0.5f);
                int cost = (int)((DMath.Distance(pa, mid) + DMath.Distance(mid, pb)) * 10f) + 1;
                EdgeTo[EdgeStart[ra]] = rb; EdgeCost[EdgeStart[ra]++] = cost;
                EdgeTo[EdgeStart[rb]] = ra; EdgeCost[EdgeStart[rb]++] = cost;
            }
        }
        for (int r = n; r > 0; r--) EdgeStart[r] = EdgeStart[r - 1];
        EdgeStart[0] = 0;

        // Components (union-find in RegComp); component id = smallest region index in it (deterministic).
        var parent = RegComp;
        for (int r = 0; r < n; r++) parent[r] = r;
        int Find(int x)
        {
            while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
            return x;
        }
        for (int r = 0; r < n; r++)
        for (int e = EdgeStart[r]; e < EdgeStart[r + 1]; e++)
        {
            int a = Find(r), b = Find(EdgeTo[e]);
            if (a == b) continue;
            if (a < b) parent[b] = a; else parent[a] = b;
        }
        for (int r = 0; r < n; r++) parent[r] = Find(r);
        Version++;
    }

    /// <summary>
    /// Nearest passable cell (to point p) whose component is comp. Searches sector rings outward from p; regions are
    /// pruned by bounding box. Deterministic (fixed scan order, strict improvement). Returns -1 if none.
    /// </summary>
    public int NearestCellInComponent(Vector2 p, int comp)
    {
        int w = Grid.Width;
        int psx = Math.Clamp((int)(p.X / S), 0, SX - 1), psz = Math.Clamp((int)(p.Y / S), 0, SY - 1);
        float best = float.MaxValue;
        int bestCell = -1;
        int maxRing = Math.Max(SX, SY);
        for (int ring = 0; ring <= maxRing; ring++)
        {
            float lb = (ring - 1) * S;
            if (lb > 0 && lb * lb >= best) break;
            for (int sz = psz - ring; sz <= psz + ring; sz++)
            {
                if (sz < 0 || sz >= SY) continue;
                for (int sx = psx - ring; sx <= psx + ring; sx++)
                {
                    if (sx < 0 || sx >= SX) continue;
                    if (Math.Max(Math.Abs(sx - psx), Math.Abs(sz - psz)) != ring) continue;
                    int s = sz * SX + sx;
                    int b0 = SectorBase[s], cnt = SectorBase[s + 1] - b0;
                    if (cnt == 0) continue;
                    int kind = _secLabel[s], cx0 = sx * S, cz0 = sz * S;
                    for (int l = 0; l < cnt; l++)
                    {
                        if (RegComp[b0 + l] != comp) continue;
                        int box = _regBox[b0 + l];
                        int minX = cx0 + (box & 15), minZ = cz0 + (box >> 4 & 15), maxX = cx0 + (box >> 8 & 15), maxZ = cz0 + (box >> 12);
                        float bx = Math.Clamp(p.X, minX + 0.5f, maxX + 0.5f) - p.X;
                        float bz = Math.Clamp(p.Y, minZ + 0.5f, maxZ + 0.5f) - p.Y;
                        if (bx * bx + bz * bz >= best) continue;
                        for (int z = minZ; z <= maxZ; z++)
                        for (int x = minX; x <= maxX; x++)
                        {
                            if (Label(kind, (z - cz0) * S + (x - cx0)) != l) continue;
                            float dx = x + 0.5f - p.X, dz = z + 0.5f - p.Y;
                            float d = dx * dx + dz * dz;
                            if (d < best) { best = d; bestCell = z * w + x; }
                        }
                    }
                }
            }
        }
        return bestCell;
    }
}

/// <summary>
/// Region-level "flow field" toward one goal region: Dijkstra over the region graph from the goal. Every region of
/// the goal's component learns its distance and the next region on the way. Shared (cached) by all units of the
/// same layer/clearance heading to the same goal region, whatever their start.
/// </summary>
public sealed class GoalField
{
    public readonly int GraphVersion;
    public readonly int GoalRegion;
    public readonly int[] Dist;
    public readonly int[] Next;
    public int LastUsedTick;
    /// <summary>(E2) Bytes of the field's arrays (what the cache bound counts).</summary>
    public long Bytes => 4L * (Dist.Length + Next.Length);

    [ThreadStatic, Persistence.NoSave] private static PriorityQueue<int, long>? t_heap;

    /// <param name="svc">Recycles arrays of evicted fields (null = new arrays). The arrays may be longer than the
    /// region count (entries past it stay unreached).</param>
    public GoalField(NavGraph g, int goalRegion, Systems.PathService? svc = null)
    {
        GraphVersion = g.Version;
        GoalRegion = goalRegion;
        int n = g.RegionCount;
        Dist = svc?.RentFieldArray(n) ?? new int[n];
        Next = svc?.RentFieldArray(n) ?? new int[n];
        Array.Fill(Dist, int.MaxValue);
        Array.Fill(Next, -1);
        // Per-thread reusable heap (fields are built inside parallel solves): keys are unique, so the order does not
        // depend on the heap's history; saves the queue and its growing arrays for every new field.
        var heap = t_heap ??= new PriorityQueue<int, long>();
        heap.Clear();
        Dist[goalRegion] = 0;
        heap.Enqueue(goalRegion, goalRegion);
        while (heap.TryDequeue(out int r, out long key))
        {
            int d = (int)(key >> 24);
            if (d != Dist[r]) continue;
            for (int e = g.EdgeStart[r]; e < g.EdgeStart[r + 1]; e++)
            {
                int t = g.EdgeTo[e];
                int nd = d + g.EdgeCost[e];
                if (nd >= Dist[t]) continue;
                Dist[t] = nd;
                Next[t] = r;
                heap.Enqueue(t, ((long)nd << 24) | (uint)t);
            }
        }
        svc?.CountField(this);
    }
}
