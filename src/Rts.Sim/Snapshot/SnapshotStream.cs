using System.Numerics;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

/// <summary>
/// (E4) Props and fog as deltas for one snapshot consumer (the client of a <see cref="SimRunner"/>), so the snapshot
/// cost stops growing with the map. Not sim state (never saved): owned by the runner, used on the sim thread by
/// <see cref="SnapshotWriter"/>, except <see cref="Taken"/> / <see cref="RequestFull"/> (client thread).
/// <list type="bullet">
/// <item>Every snapshot gets a write number (<see cref="SimSnapshot.StreamSeq"/>). The client reports the one it took
/// (<see cref="Taken"/>); a write carries the CURRENT state of every prop and fog tile that changed after the last
/// taken snapshot (<see cref="SimSnapshot.PropBaseSeq"/>). Changes accumulate until a snapshot is taken, so snapshots
/// the client never takes (fast game speed, a slow frame) cost nothing and cannot leave it stale; a
/// <see cref="SnapshotMirror"/> that applied the base (or later) is exact after applying the delta.</item>
/// <item>Everything is sent (<see cref="SimSnapshot.PropsFull"/> / <see cref="SimSnapshot.FogFull"/>) on the first write,
/// after a world swap (load, replay seek: <see cref="RequestFull"/> too), a change of the view army or of the fog
/// filter, when the client asks, or when the pending changes outgrow a quarter of the props / twice the tiles;
/// then until the client takes one of those full snapshots.</item>
/// <item>Prop changes come from <see cref="PropStore.StreamLog"/> (every Spawn / Free / Touch / SetFlags). Under fog the
/// stream sends what <see cref="PropFog"/> shows the view team (M7: no leak of props it has not seen): besides logged
/// props, the props of fog cells that became explored or came into vision (memo dropped: the live state shows), and
/// a removal for every memo of a freed prop the team forgot.</item>
/// <item>Fog: the team grid is compared with the copy of the last write; changed cells mark 16×16 tiles, a delta
/// carries the tiles changed since the base as row runs (<see cref="FogRect"/>).</item>
/// </list>
/// </summary>
public sealed class SnapshotStream
{
    public const int FogTile = 16;

    private long _seq, _taken, _fullSeq, _base;
    private volatile bool _resetAsked = true;
    private SimWorld? _world;
    private int _view = int.MinValue;
    private long _cursor;
    private readonly List<(long Seq, int Slot, int Id)> _pending = new();
    private readonly List<(long Seq, int Tile)> _tiles = new();
    private readonly List<int> _ghosts = new(), _query = new();
    private readonly HashSet<int> _ghostSet = new(), _emitted = new();
    private long[] _slotStamp = [];
    private int[] _slotStampId = [];
    private long[] _tileStamp = [];
    private bool[] _tileMark = [];
    private byte[] _sentFog = [];
    private bool _sentFogValid;

    /// <summary>Write number of the last snapshot written.</summary>
    public long LastWrittenSeq => _seq;
    /// <summary>Write number of the last snapshot the client took.</summary>
    public long TakenSeq => Interlocked.Read(ref _taken);
    /// <summary>The current write sends everything.</summary>
    public bool Full => _base < _fullSeq;
    /// <summary>Changes waiting for the client (diagnostics, tests).</summary>
    public int PendingProps => _pending.Count;

    /// <summary>Client thread: the client took (and applied) the snapshot with this <see cref="SimSnapshot.StreamSeq"/>.</summary>
    public void Taken(long seq)
    {
        long cur;
        do
        {
            cur = Interlocked.Read(ref _taken);
            if (seq <= cur) return;
        } while (Interlocked.CompareExchange(ref _taken, seq, cur) != cur);
    }

    /// <summary>Any thread: the next write sends everything (a mirror out of step, a swapped world).</summary>
    public void RequestFull() => _resetAsked = true;

    /// <summary>Start of a write (before the fog and the props): numbers the snapshot, decides full or delta.</summary>
    internal void Begin(SimWorld w, SimSnapshot s, int viewArmy)
    {
        long n = ++_seq;
        s.StreamSeq = n;
        _base = TakenSeq;
        int eff = w.Intel.Enabled && (uint)viewArmy < (uint)w.Armies.Length ? viewArmy : -1;
        if (_resetAsked || !ReferenceEquals(w, _world) || eff != _view || _cursor < w.Props.StreamLogStart)
        {
            _resetAsked = false;
            _world = w;
            _view = eff;
            _sentFogValid = false;
            _ghosts.Clear();
            _ghostSet.Clear();
            ForceFull(w, n);
        }
        int k = 0;
        while (k < _pending.Count && _pending[k].Seq <= _base) k++;
        _pending.RemoveRange(0, k);
        k = 0;
        while (k < _tiles.Count && _tiles[k].Seq <= _base) k++;
        _tiles.RemoveRange(0, k);
        if (_slotStamp.Length != w.Props.Capacity) { _slotStamp = new long[w.Props.Capacity]; _slotStampId = new int[w.Props.Capacity]; }

        // Logged prop changes since the last write.
        var props = w.Props;
        var log = props.StreamLog;
        long end = props.StreamLogEnd;
        for (long c = _cursor; c < end; c++)
        {
            var (slot, id) = log![(int)(c - props.StreamLogStart)];
            Queue(n, slot, id);
        }
        _cursor = end;
        CheckOverflow(w, n);
    }

    /// <summary>Pending changes past a quarter of the props: sending everything is cheaper.</summary>
    private void CheckOverflow(SimWorld w, long n)
    {
        if (_pending.Count > Math.Max(1024, w.Props.Count / 4) || _tiles.Count > Math.Max(64, 2 * _tileStamp.Length)) ForceFull(w, n);
    }

    private void ForceFull(SimWorld w, long n)
    {
        _fullSeq = n;
        _pending.Clear();
        _tiles.Clear();
        _cursor = w.Props.StreamLogEnd;
    }

    private void Queue(long n, int slot, int id)
    {
        if (slot >= 0)
        {
            if (_slotStamp[slot] == n && _slotStampId[slot] == id) return;
            _slotStamp[slot] = n;
            _slotStampId[slot] = id;
        }
        _pending.Add((n, slot, id));
    }

    // ------------------------------------------------------------------ fog

    /// <summary>Fog of a filtered write (IntelSnapshotWriter.Begin): finds the changed cells, queues the props of cells
    /// that became explored or visible, writes the whole grid (full) or the changed tiles since the base.</summary>
    internal void WriteFog(SimWorld w, SimSnapshot s, ReadOnlySpan<byte> fog, int cols, int rows)
    {
        long n = _seq;
        int cells = cols * rows;
        int tw = (cols + FogTile - 1) / FogTile, th = (rows + FogTile - 1) / FogTile;
        if (_tileStamp.Length != tw * th) { _tileStamp = new long[tw * th]; _tileMark = new bool[tw * th]; }
        if (!_sentFogValid || _sentFog.Length != cells)
        {
            if (_sentFog.Length != cells) _sentFog = new byte[cells];
            fog.CopyTo(_sentFog);
            _sentFogValid = true;
            ForceFull(w, n); // also when only the grid size changed
        }
        else ScanFog(w, fog, cols, rows, tw, n);
        CheckOverflow(w, n);

        s.FogRectCount = 0;
        if (Full)
        {
            s.FogFull = true;
            if (s.Fog.Length != cells) s.Fog = new byte[cells];
            fog.CopyTo(s.Fog);
            return;
        }
        s.FogFull = false;
        foreach (var (_, t) in _tiles) _tileMark[t] = true;
        int bytes = 0;
        for (int ty = 0; ty < th; ty++)
        for (int tx = 0; tx < tw; tx++)
        {
            if (!_tileMark[ty * tw + tx]) continue;
            int tx1 = tx;
            while (tx1 + 1 < tw && _tileMark[ty * tw + tx1 + 1]) tx1++;
            var r = new FogRect { X = tx * FogTile, Y = ty * FogTile, Offset = bytes };
            r.W = Math.Min(cols, (tx1 + 1) * FogTile) - r.X;
            r.H = Math.Min(rows, (ty + 1) * FogTile) - r.Y;
            if (s.FogDelta.Length < bytes + r.W * r.H) Array.Resize(ref s.FogDelta, Math.Max(bytes + r.W * r.H, s.FogDelta.Length * 2));
            for (int y = 0; y < r.H; y++) fog.Slice((r.Y + y) * cols + r.X, r.W).CopyTo(s.FogDelta.AsSpan(bytes + y * r.W));
            bytes += r.W * r.H;
            if (s.FogRectCount == s.FogRects.Length) Array.Resize(ref s.FogRects, s.FogRects.Length * 2);
            s.FogRects[s.FogRectCount++] = r;
            for (int t = tx; t <= tx1; t++) _tileMark[ty * tw + t] = false;
            tx = tx1;
        }
    }

    private void ScanFog(SimWorld w, ReadOnlySpan<byte> fog, int cols, int rows, int tw, long n)
    {
        var intel = w.Intel;
        float cs = intel.CellSize;
        var props = w.Props;
        for (int z = 0; z < rows; z++)
        {
            var cur = fog.Slice(z * cols, cols);
            var old = _sentFog.AsSpan(z * cols, cols);
            int x = 0;
            while (x < cols)
            {
                x += cur[x..].CommonPrefixLength(old[x..]);
                if (x >= cols) break;
                byte o = old[x], v = cur[x];
                old[x] = v;
                int t = (z / FogTile) * tw + x / FogTile;
                if (_tileStamp[t] != n) { _tileStamp[t] = n; _tiles.Add((n, t)); }
                if ((o == IntelService.FogUnexplored || v == IntelService.FogVisible) && props.Count > 0)
                {
                    // Explored or in vision now: these props show (or show live after a memo).
                    int cell = z * cols + x;
                    _query.Clear();
                    props.QueryCells(new Vector2((x + 0.5f) * cs, (z + 0.5f) * cs), cs * 0.5f, _query);
                    foreach (int i in _query)
                        if (intel.CellIndex(props.Pos[i]) == cell) Queue(n, i, props.Id[i]);
                }
                x++;
            }
        }
    }

    // ------------------------------------------------------------------ props

    /// <summary>Delta props (not <see cref="Full"/>): the current view of every prop queued after the base.</summary>
    internal void WritePropDeltas(SimWorld w, SimSnapshot s, int viewArmy, bool fogged)
    {
        s.PropsFull = false;
        s.PropBaseSeq = _base;
        s.PropCount = 0;
        s.PropRemovedCount = 0;
        var props = w.Props;
        TeamIntel? ti = fogged ? w.Intel.Teams[w.Intel.TeamOf(viewArmy)] : null;
        if (ti != null && _ghosts.Count > 0)
        {
            int keep = 0;
            for (int g = 0; g < _ghosts.Count; g++)
            {
                int id = _ghosts[g];
                if (PropFog.HasMemo(ti, id)) { _ghosts[keep++] = id; continue; }
                _ghostSet.Remove(id);
                Queue(_seq, -1, id); // forgotten (its cell came into vision): remove it
            }
            _ghosts.RemoveRange(keep, _ghosts.Count - keep);
        }
        _emitted.Clear();
        foreach (var (_, slot, id) in _pending)
        {
            if (!_emitted.Add(id)) continue;
            bool shown;
            PropView v;
            if (ti == null)
            {
                shown = slot >= 0 && props.Alive[slot] && props.Id[slot] == id;
                v = shown ? PropFog.Live(w, slot) : default;
            }
            else shown = PropFog.ViewOne(w, ti, slot, id, out v);
            if (shown)
            {
                if (s.PropCount == s.Props.Length) Array.Resize(ref s.Props, s.Props.Length * 2);
                s.Props[s.PropCount++] = v;
                if (ti != null && !(slot >= 0 && props.Alive[slot] && props.Id[slot] == id) && _ghostSet.Add(id)) _ghosts.Add(id);
            }
            else
            {
                if (s.PropRemovedCount == s.PropRemoved.Length) Array.Resize(ref s.PropRemoved, s.PropRemoved.Length * 2);
                s.PropRemoved[s.PropRemovedCount++] = id;
            }
        }
    }

    /// <summary>After a full prop write: the base it answers, and (fog) the memos of freed props it showed.</summary>
    internal void AfterFullProps(SimWorld w, SimSnapshot s, int viewArmy, bool fogged)
    {
        s.PropBaseSeq = _base;
        _ghosts.Clear();
        _ghostSet.Clear();
        if (!fogged) return;
        PropFog.FreedShown(w, w.Intel.Teams[w.Intel.TeamOf(viewArmy)], _ghosts);
        foreach (int id in _ghosts) _ghostSet.Add(id);
    }
}
