using System.Numerics;
using Rts.Sim.Core;

namespace Rts.Sim.World;

/// <summary>What a prop is (append-only). Wrecks come from dead units; trees and rocks from the map generator.</summary>
public enum PropKind : byte { Wreck, Tree, Rock }

/// <summary>Tree state (wrecks and rocks keep None). Fallen and Burning/Burnt combine.</summary>
[Flags]
public enum PropFlags : byte { None = 0, Fallen = 1, Burning = 2, Burnt = 4 }

/// <summary>
/// Reclaimable props: unit wrecks, trees and rocks. Fixed-capacity SoA with a free list and generations,
/// like <see cref="UnitStore"/>. Spawn/free/state changes only in SEQUENTIAL phases (unit death hook,
/// ConstructionSystem, <see cref="PropSystem"/>). Props do not block movement or placement; a new structure absorbs
/// (auto-reclaims) the props under its footprint. A prop reference is stored as <c>UnitHandle(propIndex, propGen)</c>
/// (e.g. in Order.Spawned of Reclaim orders); validate it with <see cref="IsActive"/>.
/// Spatial queries (<see cref="FindNearest"/>, <see cref="QueryRadius"/>) use a lazy [NoSave] grid whose results do not
/// depend on when it was built (sorted by index / ties by lowest index), so they equal a linear scan.
/// </summary>
public sealed class PropStore : Persistence.ISaveMigrated, Persistence.IAfterLoad
{
    public readonly int Capacity;
    public readonly bool[] Alive;
    public readonly int[] Gen;
    /// <summary>Unique id (never reused) for client-side tracking/interpolation.</summary>
    public readonly int[] Id;
    public readonly Vector2[] Pos;
    public readonly float[] Heading;
    /// <summary>Footprint radius (selection / reclaim range).</summary>
    public readonly float[] Radius;
    /// <summary>Remaining reclaimable mass / energy.</summary>
    public readonly float[] Mass;
    public readonly float[] Energy;
    /// <summary>Initial mass / energy (reclaim time and "how much is left" visuals).</summary>
    public readonly float[] MassMax;
    public readonly float[] EnergyMax;
    /// <summary>(M3) Wreck hit points and their start value (FA: Wreckage.HealthMult × the unit's MaxHealth, set by
    /// ConstructionSystem.SpawnWreck); 0 = indestructible (trees, rocks, wrecks of units without health).</summary>
    public float[] Health;
    public float[] HealthMax;
    /// <summary>Blueprint of the unit this wreck came from (visuals), -1 for generic props.</summary>
    public readonly int[] BlueprintIndex;
    // ---- wave 8b: trees and rocks (additive)
    public readonly PropKind[] Kind;
    public readonly PropFlags[] Flags;
    /// <summary>Visual variant (tree species / rock shape), chosen by the map generator.</summary>
    public readonly byte[] Variant;
    /// <summary>Direction a fallen tree points to (heading convention).</summary>
    public readonly float[] FallHeading;
    /// <summary>Tick of the last Flags change (client animations: fall, burn).</summary>
    public readonly int[] StateTick;
    /// <summary>Burning trees end at this tick (become Burnt).</summary>
    public readonly int[] BurnEnd;
    /// <summary>Burning trees in ignition order (handles: a prop may be reclaimed while it burns). Saved state.</summary>
    public readonly List<UnitHandle> Burning = new();
    /// <summary>PropSystem's per-chunk fall events (scratch).</summary>
    [Persistence.NoSave] internal ChunkedBuffer<(int, float)>? FallScratch;

    /// <summary>(M7) Spawns, changes and frees of this tick with the state before each (Intel/PropFog.cs); emptied by
    /// <c>PropFog.Flush</c> at the end of every tick (so never saved with content); null until the first flush, so the
    /// map setup is not logged; a loaded game logs from its first tick (<see cref="AfterLoad"/>: the memos of a loaded
    /// game match the ones of the game that went on). Sequential writers only.</summary>
    [Persistence.NoSave] public List<Systems.PropChange>? ChangeLog;

    /// <summary>A save is taken after the setup: log the changes of the first tick after the load too.</summary>
    public void AfterLoad()
    {
        ChangeLog ??= new List<Systems.PropChange>();
        // (E4) FallTick is not saved: a fallen tree that is not burning fell at its StateTick; one that burns or burnt
        // fell earlier (unknown): 0 = long ago (no fall replay after a load).
        FallTick = new int[Capacity];
        for (int i = 0; i < Capacity; i++)
            if (Alive[i] && (Flags[i] & PropFlags.Fallen) != 0 && (Flags[i] & (PropFlags.Burning | PropFlags.Burnt)) == 0) FallTick[i] = StateTick[i];
    }

    /// <summary>(M7) Call before changing a live prop's mass, energy, health or pose in place (fog memory).</summary>
    public void Touch(int i)
    {
        ChangeLog?.Add(new Systems.PropChange { Slot = i, Id = Id[i], Kind = Systems.PropChangeKind.Changed, Pre = ViewOf(i) });
        LogStream(i);
    }

    /// <summary>(E4) Sim tick when a tree fell (<see cref="PropFlags.Fallen"/> set; 0 = never or long ago): the client's fall
    /// animation runs from it, so a fallen tree that later burns keeps its pose. Display only: [NoSave], rebuilt by
    /// <see cref="AfterLoad"/>.</summary>
    [Persistence.NoSave] public int[] FallTick;

    /// <summary>(E4) Every spawn, change and free as (slot, id), in order, for the snapshot streams
    /// (<c>Snapshot/SnapshotStream.cs</c>: each consumer keeps its own cursor). Sequential writers only; capped (the oldest
    /// half is dropped, <see cref="StreamLogStart"/> moves on, a consumer behind it sends everything). [NoSave].</summary>
    [Persistence.NoSave] internal List<(int Slot, int Id)>? StreamLog;
    /// <summary>(E4) Position of <c>StreamLog[0]</c> in the sequence of all logged changes.</summary>
    [Persistence.NoSave] internal long StreamLogStart;
    /// <summary>(E4) Position after the last logged change.</summary>
    internal long StreamLogEnd => StreamLogStart + (StreamLog?.Count ?? 0);

    private void LogStream(int i)
    {
        var log = StreamLog ??= new List<(int, int)>();
        if (log.Count >= Math.Max(4096, Capacity))
        {
            int drop = log.Count / 2;
            log.RemoveRange(0, drop);
            StreamLogStart += drop;
        }
        log.Add((i, Id[i]));
    }

    /// <summary>The snapshot view of prop i (Pos.y = 0: the caller sets the terrain height).</summary>
    public Snapshot.PropView ViewOf(int i) => new()
    {
        Id = Id[i], Bp = BlueprintIndex[i], Pos = new System.Numerics.Vector3(Pos[i].X, 0, Pos[i].Y),
        Heading = Heading[i], Radius = Radius[i],
        Mass = Mass[i], MassMax = MassMax[i], Energy = Energy[i], EnergyMax = EnergyMax[i],
        Kind = Kind[i], Flags = Flags[i], Variant = Variant[i], FallHeading = FallHeading[i],
        StateTick = StateTick[i], BurnEnd = BurnEnd[i], Health = Health[i], HealthMax = HealthMax[i],
        FallTick = FallTick[i],
    };

    // Lazy cache of the live slots: [NoSave] because its stale tail (slots past _aliveCount) depends on WHEN it was last
    // rebuilt, i.e. on who read AliveList (state hash, sandbox, AI), not on the game: saved, it made a replay's end
    // state differ from the recorded game's (ReplayTests, wave 8a). After a load it is null/invalid and rebuilt on access.
    [Persistence.NoSave] private int[]? _aliveList;
    [Persistence.NoSave] private int _aliveCount;
    [Persistence.NoSave] private bool _aliveValid;
    private readonly Stack<int> _free;
    private int _nextId = 1;

    // Spatial grid (cells of GridCell world units): built on first query, then kept up to date by Spawn/Free.
    public const float GridCell = 4f;
    [Persistence.NoSave] private int[][]? _cells;
    [Persistence.NoSave] private int[]? _cellCount;
    [Persistence.NoSave] private int _gw, _gh;
    [Persistence.NoSave] private float _maxRadius;

    public PropStore(int capacity)
    {
        Capacity = capacity;
        Alive = new bool[capacity];
        Gen = new int[capacity];
        Id = new int[capacity];
        Pos = new Vector2[capacity];
        Heading = new float[capacity];
        Radius = new float[capacity];
        Mass = new float[capacity];
        Energy = new float[capacity];
        MassMax = new float[capacity];
        Health = new float[capacity];
        HealthMax = new float[capacity];
        EnergyMax = new float[capacity];
        BlueprintIndex = new int[capacity];
        Kind = new PropKind[capacity];
        Flags = new PropFlags[capacity];
        Variant = new byte[capacity];
        FallHeading = new float[capacity];
        StateTick = new int[capacity];
        FallTick = new int[capacity];
        BurnEnd = new int[capacity];
        _free = new Stack<int>(capacity);
        for (int i = capacity - 1; i >= 0; i--) _free.Push(i);
    }

    public int Count => Capacity - _free.Count;

    /// <summary>A save from before M3 has no wreck health: its wrecks stay indestructible (0 = none).</summary>
    public void OnMigrated(Persistence.SaveMigrationInfo info)
    {
        Health ??= new float[Capacity];
        HealthMax ??= new float[Capacity];
    }

    /// <summary>(M3) Bumped by every Spawn / Free: caches built from the live props (Combat/WreckCover) rebuild when it
    /// moves. [NoSave]: a loaded world starts with fresh caches.</summary>
    [Persistence.NoSave] public int Version;

    /// <summary>Live prop slots in ascending index order (deterministic). Rebuilt lazily after spawns/frees.</summary>
    public ReadOnlySpan<int> AliveList
    {
        get
        {
            if (!_aliveValid)
            {
                _aliveList ??= new int[Capacity];
                int n = 0;
                for (int i = 0; i < Capacity; i++) if (Alive[i]) _aliveList[n++] = i;
                _aliveCount = n;
                _aliveValid = true;
            }
            return _aliveList.AsSpan(0, _aliveCount);
        }
    }

    public UnitHandle HandleOf(int index) => new(index, Gen[index]);

    public bool IsActive(UnitHandle h) => (uint)h.Index < (uint)Capacity && Alive[h.Index] && Gen[h.Index] == h.Generation;

    /// <summary>Creates a wreck / generic prop. Returns the slot or -1 when the store is full (the prop is then simply not created).</summary>
    public int Spawn(Vector2 pos, float heading, int blueprintIndex, float radius, float mass, float energy)
    {
        if (_free.Count == 0) return -1;
        int i = _free.Pop();
        Alive[i] = true;
        Gen[i]++;
        Id[i] = _nextId++;
        Pos[i] = pos;
        Heading[i] = heading;
        Radius[i] = radius;
        Mass[i] = MassMax[i] = MathF.Max(0, mass);
        Energy[i] = EnergyMax[i] = MathF.Max(0, energy);
        Health[i] = HealthMax[i] = 0;
        BlueprintIndex[i] = blueprintIndex;
        Kind[i] = PropKind.Wreck;
        Flags[i] = PropFlags.None;
        Variant[i] = 0;
        FallHeading[i] = 0;
        StateTick[i] = 0;
        FallTick[i] = 0;
        BurnEnd[i] = 0;
        _aliveValid = false;
        Version++;
        GridAdd(i);
        ChangeLog?.Add(new Systems.PropChange { Slot = i, Id = Id[i], Kind = Systems.PropChangeKind.Spawned, Pre = ViewOf(i) });
        LogStream(i);
        return i;
    }

    /// <summary>Creates a tree or rock (map props). Returns the slot or -1 when full.</summary>
    public int SpawnNature(PropKind kind, Vector2 pos, float heading, byte variant, float radius, float mass, float energy)
    {
        int i = Spawn(pos, heading, -1, radius, mass, energy);
        if (i < 0) return -1;
        Kind[i] = kind;
        Variant[i] = variant;
        return i;
    }

    public void Free(int i)
    {
        if (!Alive[i]) return;
        ChangeLog?.Add(new Systems.PropChange { Slot = i, Id = Id[i], Kind = Systems.PropChangeKind.Freed, Pre = ViewOf(i) });
        LogStream(i);
        Alive[i] = false;
        _free.Push(i);
        _aliveValid = false;
        Version++;
        GridRemove(i);
    }

    /// <summary>Nearest live prop whose edge is within maxDist of pos, or -1. Ties: lowest index.</summary>
    public int FindNearest(Vector2 pos, float maxDist)
    {
        if (Count == 0) return -1;
        EnsureGrid();
        float reach = maxDist + _maxRadius;
        GridRange(pos, reach, out int x0, out int z0, out int x1, out int z1);
        int best = -1;
        float bestD = float.MaxValue;
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            int c = z * _gw + x;
            int n = _cellCount![c];
            if (n == 0) continue;
            var items = _cells![c];
            for (int k = 0; k < n; k++)
            {
                int i = items[k];
                float d = DMath.Distance(Pos[i], pos) - Radius[i];
                if (d <= maxDist && (d < bestD || (d == bestD && i < best))) { bestD = d; best = i; }
            }
        }
        return best;
    }

    /// <summary>Appends the live props whose CENTER is within radius of pos, in ascending index order.</summary>
    public void QueryRadius(Vector2 pos, float radius, List<int> result)
    {
        int start = result.Count;
        if (Count == 0) return;
        EnsureGrid();
        GridRange(pos, radius, out int x0, out int z0, out int x1, out int z1);
        float r2 = radius * radius;
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            int c = z * _gw + x;
            int n = _cellCount![c];
            var items = _cells![c];
            for (int k = 0; k < n; k++)
            {
                int i = items[k];
                if (DMath.DistanceSquared(Pos[i], pos) <= r2) result.Add(i);
            }
        }
        if (result.Count - start > 1) result.Sort(start, result.Count - start, null);
    }

    /// <summary>Read-only access for parallel code (call <see cref="EnsureGrid"/> in a sequential phase first):
    /// the slots in grid cell (cx, cz), unordered.</summary>
    public ReadOnlySpan<int> Cell(int cx, int cz)
    {
        if ((uint)cx >= (uint)_gw || (uint)cz >= (uint)_gh) return default;
        int c = cz * _gw + cx;
        return _cells![c] == null ? default : _cells[c].AsSpan(0, _cellCount![c]);
    }

    public int GridWidth => _gw;
    public int GridHeight => _gh;
    public float MaxRadius => _maxRadius;

    /// <summary>Builds the spatial grid if needed (sequential).</summary>
    public void EnsureGrid()
    {
        if (_cells != null) return;
        // The world size is not known here: size the grid from the props (positions are never negative).
        float maxX = 64, maxZ = 64;
        foreach (int i in AliveList) { maxX = MathF.Max(maxX, Pos[i].X); maxZ = MathF.Max(maxZ, Pos[i].Y); }
        _gw = (int)(MathF.Max(maxX, _boundsHint.X) / GridCell) + 2;
        _gh = (int)(MathF.Max(maxZ, _boundsHint.Y) / GridCell) + 2;
        _cells = new int[_gw * _gh][];
        _cellCount = new int[_gw * _gh];
        _maxRadius = 0;
        foreach (int i in AliveList) GridAdd(i);
    }

    private Vector2 _boundsHint;

    /// <summary>World size (sets the grid extent; props outside are clamped into the border cells).</summary>
    public void SetBounds(float width, float height)
    {
        _boundsHint = new Vector2(width, height);
        _cells = null;
    }

    private void GridRange(Vector2 pos, float r, out int x0, out int z0, out int x1, out int z1)
    {
        x0 = Math.Clamp((int)MathF.Floor((pos.X - r) / GridCell), 0, _gw - 1);
        z0 = Math.Clamp((int)MathF.Floor((pos.Y - r) / GridCell), 0, _gh - 1);
        x1 = Math.Clamp((int)MathF.Floor((pos.X + r) / GridCell), 0, _gw - 1);
        z1 = Math.Clamp((int)MathF.Floor((pos.Y + r) / GridCell), 0, _gh - 1);
    }

    private int CellOf(Vector2 p) =>
        Math.Clamp((int)MathF.Floor(p.Y / GridCell), 0, _gh - 1) * _gw + Math.Clamp((int)MathF.Floor(p.X / GridCell), 0, _gw - 1);

    private void GridAdd(int i)
    {
        if (_cells == null) return;
        _maxRadius = MathF.Max(_maxRadius, Radius[i]);
        int c = CellOf(Pos[i]);
        ref var items = ref _cells[c];
        items ??= new int[4];
        int n = _cellCount![c];
        if (n == items.Length) Array.Resize(ref items, n * 2);
        items[n] = i;
        _cellCount[c] = n + 1;
    }

    private void GridRemove(int i)
    {
        if (_cells == null) return;
        int c = CellOf(Pos[i]);
        var items = _cells[c];
        int n = _cellCount![c];
        for (int k = 0; k < n; k++)
            if (items[k] == i) { items[k] = items[n - 1]; _cellCount[c] = n - 1; return; }
    }

    /// <summary>(E4) Appends the live props of every grid cell the square pos ± r touches (a superset of the props within
    /// r: callers filter), in grid order. Snapshot streams (props of fog cells that came into view).</summary>
    internal void QueryCells(Vector2 pos, float r, List<int> result)
    {
        if (Count == 0) return;
        EnsureGrid();
        GridRange(pos, r, out int x0, out int z0, out int x1, out int z1);
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            int c = z * _gw + x;
            int n = _cellCount![c];
            var items = _cells![c];
            for (int k = 0; k < n; k++) result.Add(items[k]);
        }
    }

    /// <summary>Changes a tree's flags (sequential) and stamps <see cref="StateTick"/>.</summary>
    public void SetFlags(int i, PropFlags flags, int tick)
    {
        if (Flags[i] == flags) return;
        Touch(i);
        if ((flags & PropFlags.Fallen) != 0 && (Flags[i] & PropFlags.Fallen) == 0) FallTick[i] = tick; // (E4)
        Flags[i] = flags;
        StateTick[i] = tick;
    }
}
