using System.Collections.Concurrent;
using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Pathfinding;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// Pathfinding service (one per world).
///
/// <para><b>Algorithm (why hierarchical, not per-goal flow fields):</b> maps go up to 1024x1024 cells and most
/// orders are formation moves where every unit has its own slot, so a full-map flow field per goal would cost
/// ~1M cells per distinct goal. Instead:
/// <list type="number">
/// <item><see cref="NavGrid"/> per surface layer (Land, Hover, Amphibious, Water/Sub; Air needs none) stores a
///   clearance value per cell (terrain + structures), so unit size is respected by clearance class.</item>
/// <item><see cref="NavGraph"/> per (layer, clearance): HPA*-style 16x16 sectors split into connected regions,
///   linked by portals; connected components answer reachability in O(1). Structures only relabel the sectors
///   they touch (OccupancyGrid.Version is watched and diffed).</item>
/// <item><see cref="GoalField"/>: Dijkstra over the region graph from the goal region, cached and shared by all
///   units of the same layer/clearance heading to the same goal region ("region-level flow field").</item>
/// <item>Per unit: A* on cells restricted to a corridor (route regions dilated by one sector), then string pulling
///   with line-of-sight. Long routes are solved in windows (<see cref="PathSolver.MaxRouteRegions"/> regions);
///   PathSystem extends them as the unit approaches the window end. Unreachable goal -> nearest reachable cell.</item>
/// </list></para>
/// Threading: everything that mutates (nav updates, path assignment) runs in sequential phases; solves run in
/// parallel on read-only data with thread-local scratch; <see cref="CurrentWaypoint"/> is allocation-free and
/// only writes the caller's MoveState.
/// </summary>
public sealed partial class PathService : Persistence.IAfterLoad, Persistence.ISaveMigrated
{
    private readonly SimWorld _w;
    /// <summary>(11a-1) Grid per (layer grid index 0..4, slope class 0..SlopeSlots-1): slot = gi * SlopeSlots + si.</summary>
    /// <summary>(E2) Grids and graphs are not saved: pure functions of terrain + occupancy, rebuilt by
    /// <see cref="AfterLoad"/> (null right after a load).</summary>
    [Persistence.NoSave] private NavGrid?[] _grids = new NavGrid?[GridSlots];
    /// <summary>Graph per (grid slot, requirement): index = slot * GraphStride + req.</summary>
    [Persistence.NoSave] private NavGraph?[] _graphs = new NavGraph?[GridSlots * GraphStride];
    /// <summary>(E2) Saved: the nav data was built (EnsureGrids ran) and occupancy changes are logged since.</summary>
    private bool _navBuilt;
    /// <summary>(E2) Saved: <see cref="NavGrid.Version"/> per grid slot (units compare MoveState.PathNavVersion with
    /// it), written back onto the grids rebuilt after a load.</summary>
    private int[]? _gridVersion;
    [Persistence.NoSave] private bool _navReady;
    /// <summary>Scratch of the occupancy diff (cleared before each use).</summary>
    [Persistence.NoSave] private readonly Dictionary<int, (int x0, int z0, int x1, int z1)> _diffBoxes = new();
    [Persistence.NoSave] private readonly List<int> _diffOrder = new();
    [Persistence.NoSave] private readonly Dictionary<int, int> _firstOld = new();
    [Persistence.NoSave] private readonly List<int> _touched = new();
    private int _occVersion;
    /// <summary>Goal-field cache: not saved (a field is a pure function of its graph version + goal region, so the
    /// recomputed cache gives identical results; eviction only affects speed).</summary>
    [Persistence.NoSave] private readonly ConcurrentDictionary<long, Lazy<GoalField>> _fields = new();
    private int _nextGroup;

    // Per-unit path storage (indexed by unit slot; PathId == unit index when the unit has a path).
    private readonly Vector2[][] _pts;
    private readonly float[][] _suffix;
    private readonly int[] _count;

    // Movement scratch (owned by MovementSystem; snapshot of last tick's motion so parallel steps never read
    // state another thread is writing).
    internal readonly SepInfo[] Sep;
    internal readonly Dictionary<int, GroupPace> Groups = new();
    /// <summary>(E6) Moving formations (virtual leaders, MovementSystem.Formation.cs) in creation order. Saved; an old
    /// save has none (null after its load: <see cref="AfterLoad"/> gives an empty list), so its groups move as plain pace groups.</summary>
    internal List<Systems.FormationLeader> Formations = new();
    /// <summary>(E6) Per unit, this tick's formation slot target and leader velocity, valid when SlotTick[i] == Tick + 1;
    /// written by the sequential leader update of every movement step, read by the unit's own parallel step.</summary>
    [Persistence.NoSave] internal int[]? SlotTick;
    [Persistence.NoSave] internal Vector2[]? SlotTarget, SlotVel;
    /// <summary>(E6 perf) <see cref="Sep"/> positions in the spatial grid's entry order, rebuilt by every movement step
    /// before its parallel part: the neighbour query rejects far units from one contiguous array.</summary>
    [Persistence.NoSave] internal Vector2[]? SepPosByEntry;
    /// <summary>Largest radius of any mobile blueprint (bounds separation queries).</summary>
    internal readonly float MaxMobileRadius;

    /// <summary>Compact per-unit snapshot read by separation (cache friendly, never written during the parallel step).</summary>
    internal struct SepInfo
    {
        public Vector2 Pos;
        public Vector2 Vel;
        public float Radius;
        public int Team;
        /// <summary>0 = ignore (structure / under construction), 1 = surface unit, 2 = air unit.</summary>
        public byte Kind;
        /// <summary>1 if the unit has a movement goal (moving units push idle friends aside).</summary>
        public byte Moving;
        /// <summary>(E5) Unit facing (unit vector of its heading) of a moving surface unit, zero otherwise: crowd steering
        /// tells a friend going my way (follow / wait behind it) from an oncoming or crossing one, also before it moves.</summary>
        public Vector2 Dir;
    }

    internal struct GroupPace
    {
        public float Time;      // max over members of remaining distance / max speed
        public float MinSpeed;  // slowest member's max speed
    }

    /// <summary>Max unique path solves per tick (deterministic cap; remaining requests wait, oldest first).</summary>
    public int MaxSolvesPerTick = 128;
    /// <summary>(E2) Cell budget: no new batch of solves (<see cref="PathSystem.SolveBatch"/>) starts in a tick once
    /// its solves expanded this many cells (a solve expands at most 512 sectors = 131,072 cells; the standard bench
    /// peaks at ~250,000 per tick). The 128-solve cap stays as a second bound. 0 = <see cref="DefaultExpandedPerTick"/>:
    /// a [NoSave] field is not initialised by a load (it reads 0), so its default lives in <see cref="ExpandedBudget"/>.</summary>
    [Persistence.NoSave] public long MaxExpandedPerTick;
    public const long DefaultExpandedPerTick = 1_000_000;
    public long ExpandedBudget => MaxExpandedPerTick > 0 ? MaxExpandedPerTick : DefaultExpandedPerTick;
    /// <summary>Max cached goal fields.</summary>
    public int MaxGoalFields = 1024;
    /// <summary>(E2) Max bytes of cached goal fields (their Dist + Next arrays); 0 = 4 bytes per map cell, clamped to
    /// 16..64 MB (a field holds 8 bytes per region: ~240 KB on a 2048 map, so 1024 fields would be 245 MB).</summary>
    [Persistence.NoSave] public long MaxGoalFieldBytes;
    public long GoalFieldByteCap => MaxGoalFieldBytes > 0 ? MaxGoalFieldBytes
        : Math.Clamp((long)_w.Terrain.Width * _w.Terrain.Height * 4, 16L << 20, 64L << 20);
    /// <summary>(E2) Bytes of the cached goal fields (added by new fields in parallel solves, removed in sequential phases).</summary>
    [Persistence.NoSave] private long _fieldBytes;
    /// <summary>(E2) Bytes of the pooled field arrays (bounded by a quarter of <see cref="GoalFieldByteCap"/>).</summary>
    [Persistence.NoSave] private long _pooledBytes;

    public readonly PathStats Stats = new();

    public PathService(SimWorld w)
    {
        _w = w;
        int cap = w.Units.Capacity;
        _pts = new Vector2[cap][];
        _suffix = new float[cap][];
        _count = new int[cap];
        Sep = new SepInfo[cap];
        foreach (var bp in w.Blueprints.All)
            if (bp.IsMobile) MaxMobileRadius = MathF.Max(MaxMobileRadius, bp.Radius);
    }

    // ------------------------------------------------------------------ nav data

    private static int GridIndex(MotionLayer layer) => layer switch
    {
        MotionLayer.Land => 1,
        MotionLayer.Hover => 2,
        MotionLayer.Amphibious => 3,
        MotionLayer.Water or MotionLayer.Sub => 4,
        _ => -1,
    };

    /// <summary>Builds the clearance grids (every layer at the default slope, plus the steeper slope classes some
    /// blueprint uses) on first use. SEQUENTIAL.</summary>
    public void EnsureGrids()
    {
        if (_navReady) return;
        _grids ??= new NavGrid?[GridSlots];
        _graphs ??= new NavGraph?[GridSlots * GraphStride];
        var occ = _w.Occupancy;
        // (E2) After a load: build from the cells as the nav data last saw them (the pending log undone), so the
        // next UpdateNav applies the pending changes exactly as the uninterrupted game does.
        int[]? current = null;
        if (_navBuilt && occ.TrackChanges && occ.HasPendingChanges)
        {
            current = (int[])occ.Cells.Clone();
            occ.UndoPendingChanges();
        }
        BuildNav();
        if (current != null) Array.Copy(current, occ.Cells, current.Length);
        if (_navBuilt && occ.TrackChanges && _gridVersion is { Length: GridSlots })
        {
            for (int s = 0; s < GridSlots; s++) if (_grids[s] != null) _grids[s]!.Version = _gridVersion[s];
        }
        else
        {
            occ.StartTracking();
            _occVersion = occ.Version;
        }
        _navBuilt = true;
        _navReady = true;
        SaveGridVersions();
    }

    private void SaveGridVersions()
    {
        if (_gridVersion is not { Length: GridSlots }) _gridVersion = new int[GridSlots];
        for (int s = 0; s < GridSlots; s++) _gridVersion[s] = _grids[s]?.Version ?? 0;
    }

    private void BuildNav()
    {
        var t = _w.Terrain;
        var classes = SlopeClasses;
        var used = SlopeGridsUsed;
        for (int gi = 1; gi <= 4; gi++)
        for (int si = 0; si < classes.Length; si++)
        {
            if (si > 0 && !used[gi * SlopeSlots + si]) continue;
            var layer = gi switch { 1 => MotionLayer.Land, 2 => MotionLayer.Hover, 3 => MotionLayer.Amphibious, _ => MotionLayer.Water };
            _grids[gi * SlopeSlots + si] = new NavGrid(t, _w.Occupancy, layer, classes[si], NavGrid.MaxClearance);
        }
        // (E2) Every region graph the game can ask for, now (in parallel, each its own output): none is built
        // mid-game, so no tick pays a whole-map labelling.
        BuildGraphs(NeededGraphs(), setup: true);
    }

    /// <summary>(E2) The (grid slot, requirement) graphs a game can ask for: for every mobile surface blueprint of a
    /// faction in play (every blueprint when no army has a faction; blueprints without a faction always) its own
    /// (slot, requirement) and the same requirement at its layer's default slope (the AI asks by layer + radius),
    /// plus the AI's fixed questions: Land radius 0.6 (AiBrain / AiTransport), Amphibious radius 0.5 (AiEconomy),
    /// Water requirement 2 (AiNavy.FleetReq). A graph outside this set is still built on demand (counted in
    /// <see cref="PathStats.MidGameGraphBuilds"/>). Membership only: the order of the set never matters.</summary>
    internal bool[] NeededGraphs()
    {
        var needed = new bool[GridSlots * GraphStride];
        var factions = new HashSet<string>();
        foreach (var a in _w.Armies) if (!string.IsNullOrEmpty(a.Faction)) factions.Add(a.Faction);
        foreach (var bp in _w.Blueprints.All)
        {
            if (!bp.IsMobile) continue;
            if (factions.Count > 0 && bp.Faction.Length > 0 && !factions.Contains(bp.Faction)) continue;
            int slot = GridSlotOf(bp);
            if (slot < 0) continue;
            int req = ClearanceOf(bp);
            needed[slot * GraphStride + req] = true;
            needed[GraphIndex(bp.Movement.Layer, req)] = true;
        }
        needed[GraphIndex(MotionLayer.Land, NavGrid.ClearanceFor(0.6f))] = true;
        needed[GraphIndex(MotionLayer.Amphibious, NavGrid.ClearanceFor(0.5f))] = true;
        needed[GraphIndex(MotionLayer.Water, 2)] = true;
        return needed;
    }

    /// <summary>Clearance grid of a surface layer at the default slope (null for Air/None). Grids exist after the
    /// first PathSystem run.</summary>
    public NavGrid? GridFor(MotionLayer layer)
    {
        int gi = GridIndex(layer);
        return gi < 0 ? null : _grids[gi * SlopeSlots];
    }

    /// <summary>(11a-1) The grid a unit of this blueprint moves on (its layer and slope class).</summary>
    public NavGrid? GridFor(UnitBlueprint bp)
    {
        int slot = GridSlotOf(bp);
        return slot < 0 ? null : _grids[slot];
    }

    internal static int GraphIndex(MotionLayer layer, int req) => GridIndex(layer) * SlopeSlots * GraphStride + req;

    /// <summary>Graph index of a unit of this blueprint (its grid slot and requirement).</summary>
    internal int GraphIndexOf(UnitBlueprint bp) => GridSlotOf(bp) * GraphStride + ClearanceOf(bp);

    /// <summary>Region graph for a layer (default slope) and clearance requirement, built on first use. SEQUENTIAL.</summary>
    public NavGraph? GraphFor(MotionLayer layer, int req)
    {
        int gi = GridIndex(layer);
        if (gi < 0) return null;
        EnsureGrids();
        int k = GraphIndex(layer, Math.Clamp(req, 1, NavGrid.MaxClearance));
        EnsureGraph(k);
        return _graphs[k];
    }

    /// <summary>(11a-1) Region graph a unit of this blueprint paths on, built on first use. SEQUENTIAL.</summary>
    public NavGraph? GraphFor(UnitBlueprint bp)
    {
        if (GridSlotOf(bp) < 0) return null;
        EnsureGrids();
        int k = GraphIndexOf(bp);
        EnsureGraph(k);
        return _graphs[k];
    }

    internal NavGraph GraphByIndex(int k) => _graphs[k]!;

    /// <summary>Builds the missing graphs among the needed ones; several at once are built in parallel (each is a
    /// pure function of its grid, so the result does not depend on the order). SEQUENTIAL caller.</summary>
    internal void EnsureGraphs(bool[] needed) => BuildGraphs(needed, setup: false);

    /// <summary>Builds the missing graphs among the needed ones; after setup each one counts as a mid-game build.</summary>
    private void BuildGraphs(bool[] needed, bool setup)
    {
        int missing = 0, last = -1;
        for (int g = 0; g < needed.Length; g++)
            if (needed[g] && _graphs[g] == null) { missing++; last = g; }
        if (missing == 0) return;
        if (!setup) Stats.MidGameGraphBuilds += missing;
        if (missing == 1) { _graphs[last] = new NavGraph(_grids[last / GraphStride]!, last % GraphStride) { Slot = last }; return; } // one graph: its own build is parallel inside
        var todo = new int[missing];
        for (int g = 0, n = 0; g < needed.Length; g++)
            if (needed[g] && _graphs[g] == null) todo[n++] = g;
        var built = new NavGraph[missing];
        Par.ForEach(missing, i =>
        {
            int k = todo[i];
            built[i] = new NavGraph(_grids[k / GraphStride]!, k % GraphStride) { Slot = k };
        });
        for (int i = 0; i < missing; i++) _graphs[todo[i]] = built[i];
    }

    internal void EnsureGraph(int k)
    {
        if (_graphs[k] != null) return;
        Stats.MidGameGraphBuilds++; // (E2) outside NeededGraphs (setup builds those)
        _graphs[k] = new NavGraph(_grids[k / GraphStride]!, k % GraphStride) { Slot = k };
    }

    /// <summary>Clearance requirement of a unit blueprint (1..NavGrid.MaxClearance, <see cref="NavGrid.ClearanceFor"/>).</summary>
    public static int ClearanceOf(UnitBlueprint bp) => Math.Min(NavGrid.MaxClearance, NavGrid.ClearanceFor(bp.Radius));

    /// <summary>True if a unit of this layer may stand at p (terrain + structures). Air: always. Thread-safe.</summary>
    public bool CanStand(MotionLayer layer, Vector2 p)
    {
        if (layer is MotionLayer.Air or MotionLayer.Orbital) return true;
        var g = GridFor(layer);
        return g != null && g.CanStand(p);
    }

    /// <summary>True if a unit of this layer/radius can walk from 'from' to 'to'. SEQUENTIAL (may build a graph).</summary>
    public bool CanReach(MotionLayer layer, float radius, Vector2 from, Vector2 to)
    {
        if (layer is MotionLayer.Air or MotionLayer.Orbital) return true;
        var g = GraphFor(layer, NavGrid.ClearanceFor(radius));
        if (g == null) return false;
        int a = g.ComponentOfCell(g.Grid.CellOf(from)), b = g.ComponentOfCell(g.Grid.CellOf(to));
        return a >= 0 && a == b;
    }

    /// <summary>
    /// Applies structure changes (OccupancyGrid.Version) to the grids and graphs: diff against the last snapshot,
    /// recompute clearance around changed cells, relabel affected sectors. SEQUENTIAL.
    /// </summary>
    internal void UpdateNav()
    {
        EnsureGrids();
        var occ = _w.Occupancy;
        if (occ.Version == _occVersion) return;
        _occVersion = occ.Version;
        int w = occ.Width;
        const int B = NavGraph.S;
        int bx = (w + B - 1) / B;
        var boxes = _diffBoxes;
        var order = _diffOrder;
        boxes.Clear();
        order.Clear();
        // (E2) The changed cells from the dirty-rectangle log: a cell changed iff its value now differs from its
        // value before the first logged write since the last update (exactly the cells a full-map diff against a
        // snapshot finds), so the per-sector boxes and the Version bumps are the same as before E2.
        var first = _firstOld;
        var touched = _touched;
        first.Clear();
        touched.Clear();
        var rects = occ.ChangeRects;
        var olds = occ.ChangeOld;
        if (rects != null && olds != null)
        {
            int o = 0;
            for (int q = 0; q < rects.Count; q += 4)
            {
                int x0 = rects[q], z0 = rects[q + 1], x1 = rects[q + 2], z1 = rects[q + 3];
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int c = z * w + x;
                    if (first.TryAdd(c, olds[o])) touched.Add(c);
                    o++;
                }
            }
        }
        foreach (int c in touched)
        {
            if (occ.Cells[c] == first[c]) continue;
            int x = c % w, z = c / w;
            int b = (z / B) * bx + x / B;
            if (boxes.TryGetValue(b, out var r)) boxes[b] = (Math.Min(r.x0, x), Math.Min(r.z0, z), Math.Max(r.x1, x), Math.Max(r.z1, z));
            else { boxes[b] = (x, z, x, z); order.Add(b); }
        }
        occ.StartTracking();
        order.Sort();
        foreach (int b in order)
        {
            var r = boxes[b];
            for (int slot = 0; slot < _grids.Length; slot++)
            {
                var grid = _grids[slot];
                if (grid == null) continue;
                var ch = grid.RecomputeAround(r.x0, r.z0, r.x1, r.z1);
                if (ch.x0 > ch.x1) continue;
                for (int req = 1; req <= NavGrid.MaxClearance; req++)
                    _graphs[slot * GraphStride + req]?.MarkDirty(ch.x0, ch.z0, ch.x1, ch.z1);
            }
        }
        foreach (var g in _graphs) g?.CommitDirty();
        SaveGridVersions();
        // Drop goal fields of graphs that changed (results stay deterministic: fields are pure functions of the graph).
        foreach (var kv in _fields)
        {
            var f = kv.Value.Value;
            if (f.GraphVersion != _graphs[(int)(kv.Key >> 32)]!.Version && _fields.TryRemove(kv.Key, out _)) RecycleField(f);
        }
    }

    /// <summary>Dist/Next arrays of evicted goal fields, by capacity (multiple of 1024), reused by new fields: a field
    /// on a 1024 map is ~80 KB and every structure placed invalidates the fields of the graphs it touches. Fields are
    /// only read during the solves of one tick and evicted in sequential phases, so a recycled array is never in use;
    /// a new field overwrites its arrays entirely, so which array it gets does not matter.</summary>
    [Persistence.NoSave] private readonly ConcurrentDictionary<int, ConcurrentStack<int[]>> _fieldArrays = new();
    private const int MaxPooledFieldArrays = 64;

    internal int[] RentFieldArray(int n)
    {
        int cap = (n + 1023) & ~1023;
        if (_fieldArrays.TryGetValue(cap, out var st) && st.TryPop(out var a))
        {
            Interlocked.Add(ref _pooledBytes, -4L * a.Length);
            return a;
        }
        return new int[Math.Max(cap, 1024)];
    }

    /// <summary>(E2) A new field's bytes (called by its constructor, possibly in parallel).</summary>
    internal void CountField(GoalField f) => Interlocked.Add(ref _fieldBytes, f.Bytes);

    /// <summary>(E2) Bytes of the cached goal fields.</summary>
    public long GoalFieldBytes => Interlocked.Read(ref _fieldBytes);

    /// <summary>A field left the cache: its arrays go to the pool unless the pool is full. SEQUENTIAL.</summary>
    private void RecycleField(GoalField f)
    {
        _fieldBytes -= f.Bytes;
        var st = _fieldArrays.GetOrAdd(f.Dist.Length, static _ => new ConcurrentStack<int[]>());
        if (st.Count >= MaxPooledFieldArrays || _pooledBytes + f.Bytes > GoalFieldByteCap / 4) return;
        _pooledBytes += f.Bytes;
        st.Push(f.Dist);
        st.Push(f.Next);
    }

    internal GoalField GetField(NavGraph g, int goalRegion)
    {
        long key = ((long)g.Slot << 32) | (uint)goalRegion;
        var lazy = _fields.GetOrAdd(key, static (_, arg) => new Lazy<GoalField>(() => new GoalField(arg.g, arg.r, arg.svc)), (g, r: goalRegion, svc: this));
        var f = lazy.Value;
        f.LastUsedTick = _w.Tick;
        return f;
    }

    /// <summary>(E2) True when the cached fields exceed <see cref="GoalFieldByteCap"/> (PathSystem then trims at once).</summary>
    internal bool FieldBytesOver => _fieldBytes > GoalFieldByteCap;

    /// <summary>Evicts least recently used goal fields (order (last used tick, key), oldest first) beyond MaxGoalFields
    /// or <see cref="GoalFieldByteCap"/>, down to 3/4 of both. SEQUENTIAL. Cache-only: no effect on results.</summary>
    internal void TrimFields()
    {
        long cap = GoalFieldByteCap;
        if (_fields.Count <= MaxGoalFields && _fieldBytes <= cap) return;
        var all = new List<(int tick, long key)>();
        foreach (var kv in _fields) all.Add((kv.Value.Value.LastUsedTick, kv.Key));
        all.Sort();
        int keep = MaxGoalFields * 3 / 4;
        long keepBytes = cap * 3 / 4;
        for (int k = 0; k < all.Count && (all.Count - k > keep || _fieldBytes > keepBytes); k++)
            if (_fields.TryRemove(all[k].key, out var lazy)) RecycleField(lazy.Value);
    }

    public int CachedGoalFields => _fields.Count;

    // ------------------------------------------------------------------ per-unit paths

    /// <summary>Goal drift tolerated before a path is recomputed (lets units follow slowly moving goals).</summary>
    public static float GoalTolerance(Vector2 pos, Vector2 goal) => MathF.Max(1.5f, 0.2f * DMath.Distance(pos, goal));

    /// <summary>True if the unit's stored path was computed for (approximately) its current goal.</summary>
    public bool HasValidPath(in MoveState mv, Vector2 pos)
    {
        if (mv.PathId < 0) return false;
        float tol = GoalTolerance(pos, mv.Goal);
        return DMath.DistanceSquared(mv.Goal, mv.PathGoal) <= tol * tol;
    }

    /// <summary>The unit's current path points (empty if none). Valid until the next PathSystem run.</summary>
    public ReadOnlySpan<Vector2> PathOf(int unit) =>
        _pts[unit] == null || _w.Units.Move[unit].PathId < 0 ? default : _pts[unit].AsSpan(0, _count[unit]);

    /// <summary>(E6) A formation member steering to its slot: skips the waypoints it has passed (behind it along the
    /// path's next leg, with that leg's end in line of sight), so on leaving its slot it follows its path onwards instead
    /// of driving back to a corner near its start. Parallel-safe: writes only the given MoveState.</summary>
    internal void SkipPassedWaypoints(int unit, ref MoveState mv, Vector2 pos, NavGrid grid, int req)
    {
        if (!HasValidPath(mv, pos)) return;
        var pts = _pts[unit];
        int n = _count[unit];
        int k = Math.Min(mv.PathIndex, n - 1);
        while (k < n - 1 && DMath.Dot(pts[k] - pos, pts[k + 1] - pts[k]) <= 0)
        {
            if (grid.LineOfSight(pos, pts[k + 1], req)) { k++; continue; }
            // The next leg's end is hidden: move the passed corner up the leg to abreast of the unit (its own path).
            var leg = pts[k + 1] - pts[k];
            float len2 = DMath.LengthSquared(leg);
            if (len2 < 1e-6f) break;
            var q = pts[k] + leg * Math.Clamp(DMath.Dot(pos - pts[k], leg) / len2, 0f, 1f);
            if (grid.LineOfSight(pos, q, req))
            {
                pts[k] = q;
                _suffix[unit][k] = _suffix[unit][k + 1] + DMath.Distance(q, pts[k + 1]);
            }
            break;
        }
        mv.PathIndex = k;
    }

    /// <summary>
    /// Next point the unit should steer towards; advances PathIndex past reached waypoints (corner lookahead
    /// proportional to speed) and periodically skips a waypoint when the following one is in line of sight.
    /// Called from parallel MovementSystem: thread-safe, allocation-free, only writes the given MoveState.
    /// </summary>
    public Vector2 CurrentWaypoint(int unit, ref MoveState mv, Vector2 pos)
    {
        if (!HasValidPath(mv, pos)) return mv.Goal;
        var pts = _pts[unit];
        int n = _count[unit];
        int k = Math.Min(mv.PathIndex, n - 1);
        float adv = MathF.Max(1.0f, mv.Speed * 0.6f);
        while (k < n - 1 && DMath.DistanceSquared(pos, pts[k]) <= adv * adv) k++;
        if (k < n - 1 && ((_w.Tick + unit) & 3) == 0)
        {
            var bp = _w.BpOf(unit);
            var grid = GridFor(bp);
            if (grid != null && grid.LineOfSight(pos, pts[k + 1], ClearanceOf(bp))) k++;
        }
        mv.PathIndex = k;
        if (k == n - 1 && !mv.PathPartial && !mv.PathToNearest) return mv.Goal;
        return pts[k];
    }

    /// <summary>Remaining travel distance along the path (straight distance to the goal without a path).</summary>
    public float RemainingDistance(int unit, in MoveState mv, Vector2 pos)
    {
        if (!HasValidPath(mv, pos)) return DMath.Distance(pos, mv.Goal);
        int n = _count[unit];
        int k = Math.Min(mv.PathIndex, n - 1);
        float d = DMath.Distance(pos, _pts[unit][k]) + _suffix[unit][k];
        if (mv.PathPartial) d += DMath.Distance(_pts[unit][n - 1], mv.Goal);
        return d;
    }

    /// <summary>Where the unit will stop: the goal, or the nearest reachable point when the goal is unreachable.</summary>
    public Vector2 PathEnd(int unit, in MoveState mv, Vector2 pos) =>
        mv.PathToNearest && HasValidPath(mv, pos) ? _pts[unit][_count[unit] - 1] : mv.Goal;

    internal void AssignPath(int unit, ref MoveState mv, PathResult res, Vector2 goal)
    {
        int n = Math.Max(1, res.Count);
        var pts = _pts[unit];
        if (pts == null || pts.Length < n)
        {
            int cap = Math.Max(16, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)n)); // fewer regrowths
            _pts[unit] = pts = new Vector2[cap];
            _suffix[unit] = new float[cap];
        }
        if (res.Count == 0) pts[0] = goal; // failed (boxed in): steer straight
        else Array.Copy(res.Points, pts, n);
        var suf = _suffix[unit];
        suf[n - 1] = 0;
        for (int k = n - 2; k >= 0; k--) suf[k] = suf[k + 1] + DMath.Distance(pts[k], pts[k + 1]);
        _count[unit] = n;
        if (DMath.DistanceSquared(mv.PathGoal, goal) > 1f) mv.StuckRepaths = 0;
        mv.PathId = unit;
        mv.PathIndex = 0;
        mv.PathGoal = goal;
        mv.PathPartial = res.Partial;
        mv.PathToNearest = res.ToNearest;
        mv.PathNavVersion = res.NavVersion;
        mv.PathRequestTick = 0;
        mv.RepathRequested = false;
        mv.PathNoShare = false;
    }

    /// <summary>
    /// Re-checks the remaining path after structures changed: line of sight from the unit to its waypoint and
    /// along every remaining segment. Thread-safe (read-only).
    /// </summary>
    internal bool RemainingPathClear(int unit, in MoveState mv, Vector2 pos, NavGrid grid, int req)
    {
        var pts = _pts[unit];
        int n = _count[unit];
        int k = Math.Min(mv.PathIndex, n - 1);
        if (!grid.LineOfSight(pos, pts[k], req)) return false;
        for (int j = k; j < n - 1; j++)
            if (!grid.LineOfSight(pts[j], pts[j + 1], req)) return false;
        return true;
    }

    internal int PathCount(int unit) => _count[unit];
    internal Vector2 PathPoint(int unit, int k) => _pts[unit][k];

    /// <summary>New formation group id (CommandSystem, sequential).</summary>
    public int NewGroupId() => ++_nextGroup;
}

/// <summary>Timing/throughput counters (informational only, never feed back into the simulation).</summary>
public sealed class PathStats
{
    [Persistence.NoSave] public double LastPathMs; // wall clock: not saved
    [Persistence.NoSave] public double LastMoveMs;
    [Persistence.NoSave] public double TotalPathMs;
    [Persistence.NoSave] public double TotalMoveMs;
    public int LastRequests;
    public int LastSolves;
    public int LastSplices;
    public long TotalSolves;
    public long TotalSplices;
    public long TotalExpanded;
    public int Ticks;
    /// <summary>(E2) Diagnostics (not saved): most solves / expanded cells in one tick, ticks where the budget left
    /// requests waiting, region graphs built after setup (0 in a normal game: every graph is built by EnsureGrids).</summary>
    [Persistence.NoSave] public int PeakSolves;
    [Persistence.NoSave] public long PeakExpanded;
    [Persistence.NoSave] public int BudgetTicks;
    [Persistence.NoSave] public int MidGameGraphBuilds;
    /// <summary>(E2) Ticks whose solves stopped at the cell budget (<see cref="PathService.MaxExpandedPerTick"/>).</summary>
    [Persistence.NoSave] public int CellBudgetTicks;
}
