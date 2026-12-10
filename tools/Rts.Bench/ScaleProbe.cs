using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Pathfinding;
using Rts.Sim.Persistence;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

/// <summary>
/// (E1) Scale probe: <c>Rts.Bench -- scale &lt;mapSize&gt; [players=8] [unitsPerArmy=600] [ticks=300] [threads] [seed=42]</c>.
/// Generates a Plains map, sets a skirmish up (stages timed), spawns one land army per player at its start that
/// attack-moves to the opposite start, runs the ticks (each followed by the army-0 snapshot, as the client), then
/// saves and loads. Prints one table: bytes per sim structure (all / saved part), setup time per stage, tick times,
/// snapshot bytes per tick, save and load. The game itself is built by <see cref="GameSetup.CreateSkirmish"/>, so the
/// numbers are those of a real skirmish; nothing here changes what the sim computes.
/// </summary>
public static class ScaleProbe
{
    public static int Run(string[] args)
    {
        var ci = CultureInfo.InvariantCulture;
        int size = args.Length > 0 ? int.Parse(args[0]) : 1024;
        int players = args.Length > 1 ? int.Parse(args[1]) : 8;
        int perArmy = args.Length > 2 ? int.Parse(args[2]) : 600;
        int ticks = args.Length > 3 ? int.Parse(args[3]) : 300;
        if (args.Length > 4 && int.Parse(args[4]) > 0) Par.MaxThreads = int.Parse(args[4]);
        int seed = args.Length > 5 ? int.Parse(args[5]) : 42;
        long cells = (long)size * size;
        var stages = new List<(string Name, double Ms, string Note)>();
        var sw = Stopwatch.StartNew();

        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var s = new SkirmishSettings
        {
            MapSize = size, Seed = seed, Players = players, MapPreset = MapPreset.Plains,
            UnitCapacity = Math.Max(16384, players * perArmy + 2000), AiPlayers = new bool[players],
        };
        long mem0 = GC.GetTotalMemory(true);
        Console.WriteLine($"scale probe: map {size} ({cells / 1e6:F2}M cells, {size / 51.2:F0} km), {players} armies x {perArmy} units, {ticks} ticks, threads {Par.MaxThreads}, seed {seed}, Plains");

        // 1. Generator (once: the game below reuses this terrain through a MapFile wrapper, same object = same game).
        Progress("1");
        sw.Restart();
        var terrain = MapGenerator.Generate(GameSetup.MapSettingsFor(s));
        stages.Add(("generator", sw.Elapsed.TotalMilliseconds, $"{terrain.Props.Length} props, {terrain.Deposits.Length} deposits"));
        long memTerrain = GC.GetTotalMemory(true) - mem0;

        // 2. Setup stages on a throwaway world built from the same public pieces as CreateSkirmish (timings only).
        Progress("2");
        {
            var factions = GameSetup.ResolveFactions(db, s);
            var armies = Enumerable.Range(0, players).Select(a => new Army { Index = a, Name = $"A{a}", Team = a, Faction = factions[a] }).ToArray();
            sw.Restart();
            var staged = new SimWorld(db, terrain, armies, (ulong)seed, s.UnitCapacity);
            stages.Add(("world (unit store, intel, occupancy, spatial grid)", sw.Elapsed.TotalMilliseconds, ""));
            sw.Restart();
            int props = MapProps.SpawnInto(staged);
            stages.Add(("props into the world", sw.Elapsed.TotalMilliseconds, $"{props} props"));
            sw.Restart();
            staged.Paths.EnsureGrids();
            stages.Add(("nav grids + setup graphs (EnsureGrids)", sw.Elapsed.TotalMilliseconds, ""));
        }
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();

        // 3. The real game: GameSetup.CreateSkirmish on the generated terrain.
        Progress("3");
        s.MapFile = new MapFile { Info = new MapFileInfo { Name = "scale", Players = terrain.StartPositions.Length, Width = size, Height = size }, Terrain = terrain };
        sw.Restart();
        var sim = GameSetup.CreateSkirmish(db, s);
        stages.Add(("CreateSkirmish total (no generator)", sw.Elapsed.TotalMilliseconds, "world + props + commanders + grids"));
        s.MapFile = null; // the save is that of a generated map (embeds its terrain)
        var w = sim.World;

        // 4. Armies: land T1 by faction role, a blob behind each start, attack-move to the opposite start.
        Progress("4");
        string[] roles = [FactionRoles.TankT1, FactionRoles.ArtilleryT1, FactionRoles.MobileAaT1, FactionRoles.TankT1];
        var center = new Vector2(size * 0.5f);
        var cmds = new List<Command>();
        int spawned = 0;
        sw.Restart();
        for (int a = 0; a < players; a++)
        {
            var sp = w.Terrain.StartPositions[a];
            var dir = Vector2.Normalize(center - sp);
            var side = new Vector2(-dir.Y, dir.X);
            int cols = Math.Max(1, (int)MathF.Sqrt(perArmy));
            var hs = new List<UnitHandle>(perArmy);
            for (int k = 0; k < perArmy; k++)
            {
                int bp = db.Factions.RoleBlueprint(w.Armies[a].Faction, roles[k % roles.Length]);
                if (bp < 0) continue;
                var p = sp + dir * 22 - dir * (k / cols * 1.6f) + side * ((k % cols - cols / 2) * 1.6f);
                p = Vector2.Clamp(p, new Vector2(2), new Vector2(size - 2));
                var h = w.SpawnUnit(bp, a, p, 0);
                if (!h.IsNone) hs.Add(h);
            }
            spawned += hs.Count;
            var target = w.Terrain.StartPositions[(a + players / 2) % players];
            cmds.Add(new IssueOrderCommand(a, hs.ToArray(), Order.AttackMoveTo(target), false));
        }
        stages.Add(("spawn armies", sw.Elapsed.TotalMilliseconds, $"{spawned} units"));
        sim.Step(cmds.ToArray());
        stages.Add(("first tick", sim.LastTickMs, StageStats.LastTick(sim)));

        // 5. Ticks, each followed by the client's snapshot of army 0.
        Progress("5");
        var times = new List<double>();
        var snapMs = new List<double>();
        long snapAlloc = 0;
        var snap = new SimSnapshot();
        var snapBytes = new Dictionary<string, long>();
        long snapTotalSum = 0, snapTotalMax = 0;
        // (E4) The client's path: the same snapshot through a SnapshotStream (props and fog as deltas, every one taken),
        // for army 0 and for an observer (view -1: every prop, no fog).
        StreamProbe[] streams = [new(0), new(-1)];
        var st = new StageStats();
        st.Start(sim);
        var total = Stopwatch.StartNew();
        for (int t = 0; t < ticks; t++)
        {
            sim.Step();
            st.Add(sim);
            times.Add(sim.LastTickMs);
            long a0 = GC.GetTotalAllocatedBytes(precise: true);
            sw.Restart();
            sim.WriteSnapshot(snap, 0);
            snapMs.Add(sw.Elapsed.TotalMilliseconds);
            snapAlloc += GC.GetTotalAllocatedBytes(precise: true) - a0;
            long sb = SnapshotBytes(snap, t == ticks - 1 ? snapBytes : null);
            snapTotalSum += sb;
            snapTotalMax = Math.Max(snapTotalMax, sb);
            foreach (var sp in streams) sp.Write(sim, t == 0, t == ticks - 1);
        }
        foreach (var sp in streams) sp.Resend(sim);
        double runS = total.Elapsed.TotalSeconds;
        string stageLine = st.Format(); // now: its KB/tick must not count the walk / save / load below
        ulong hash = sim.StateHash();
        long memGame = GC.GetTotalMemory(true) - mem0;

        // 6. Bytes per structure (all fields / the saved part), first reach wins, BlueprintDb never walked.
        Progress("6");
        var rows = Structures(sim);

        // 7. Save and load (as savebench): capture on the sim thread, encode off it, decode.
        Progress("7");
        var info = GameInfo.ForSkirmish(s, sim, localArmy: 0, sandbox: false);
        info.Name = "scale";
        SaveGame.Captured cap = null!;
        byte[] file = [];
        var capMs = new List<double>();
        var encMs = new List<double>();
        for (int i = 0; i < 3; i++)
        {
            sw.Restart();
            cap = SaveGame.Capture(sim, info, null, "scale");
            capMs.Add(sw.Elapsed.TotalMilliseconds);
            sw.Restart();
            file = SaveGame.Encode(cap);
            encMs.Add(sw.Elapsed.TotalMilliseconds);
        }
        long rawState = cap.State.Length;
        cap = null!;
        sw.Restart();
        var loaded = SaveGame.Decode(file, db);
        double loadMs = sw.Elapsed.TotalMilliseconds;
        bool same = loaded.Sim.StateHash() == hash;
        loaded = null!;
        sw.Restart();
        Progress("map file, region graph");
        var mapInfo = new MapFileInfo { Name = "scale", Players = terrain.StartPositions.Length };
        byte[] mapBytes = MapFile.Encode(terrain, mapInfo);
        double mapMs = sw.Elapsed.TotalMilliseconds;
        double graphMs = TimeNewGraph(w, out string graphName);
        long peak = Process.GetCurrentProcess().PeakWorkingSet64;

        // ---- the table
        double MB(long b) => b / 1048576.0;
        string Bpc(long b) => (b / (double)cells).ToString("F2", ci);
        Console.WriteLine($"| Structure ({size}, {players} armies) | MB | B/cell | saved MB | note |");
        Console.WriteLine("|---|---|---|---|---|");
        long sumAll = 0, sumSaved = 0;
        foreach (var r in rows)
        {
            sumAll += r.All; sumSaved += r.Saved;
            Console.WriteLine($"| {r.Name} | {MB(r.All):F2} | {Bpc(r.All)} | {MB(r.Saved):F2} | {r.Note} |");
        }
        Console.WriteLine($"| **sim total** (walk) | {MB(sumAll):F1} | {Bpc(sumAll)} | {MB(sumSaved):F1} | GC heap cross-check: terrain {MB(memTerrain):F0} MB, game {MB(memGame):F0} MB; peak working set {MB(peak):F0} MB |");
        var nav = rows.Where(r => r.Name.StartsWith("nav ") || r.Name.StartsWith("occupancy change log") || r.Name.StartsWith("goal-field")).ToList();
        Console.WriteLine($"| nav total (grids, graphs, change log, goal fields; in the sim total) | {MB(nav.Sum(r => r.All)):F1} | {Bpc(nav.Sum(r => r.All))} | {MB(nav.Sum(r => r.Saved)):F1} | E2 targets: < 100 MB at 2048, < 400 MB at 4096 |");
        Console.WriteLine($"| snapshot bytes per tick (army 0, used parts) | {MB(snapTotalSum / Math.Max(1, ticks)):F3} avg, {MB(snapTotalMax):F3} max | | | {string.Join(", ", snapBytes.OrderByDescending(kv => kv.Value).Where(kv => kv.Value >= 1024).Select(kv => $"{kv.Key} {kv.Value / 1024.0:F0} KB"))} |");
        foreach (var sp in streams)
        {
            int steady = Math.Max(1, sp.Ms.Count);
            Console.WriteLine($"| snapshot stream bytes per tick ({(sp.View < 0 ? "observer" : $"army {sp.View}")}, E4 deltas, every snapshot taken) | {MB(sp.Sum / steady):F3} avg, {MB(sp.Max):F3} max | | | props {sp.Props / steady / 1024.0:F1} KB, fog {sp.Fog / steady / 1024.0:F1} KB avg; full resend {MB(sp.ResendBytes):F3} MB (props {sp.ResendProps / 1024.0:F0} KB, fog {sp.ResendFog / 1024.0:F0} KB); {string.Join(", ", sp.Bytes.OrderByDescending(kv => kv.Value).Where(kv => kv.Value >= 1024).Select(kv => $"{kv.Key} {kv.Value / 1024.0:F0} KB"))} |");
        }
        Console.WriteLine($"| save state raw / file | {MB(rawState):F1} / {MB(file.Length):F2} | {Bpc(rawState)} | | capture {capMs[0]:F0} ms cold, {capMs.Skip(1).Average():F0} warm (sim thread); encode {encMs[0]:F0} / {encMs.Skip(1).Average():F0} ms; load {loadMs:F0} ms, hash {(same ? "identical" : "DIFFERENT")} |");
        Console.WriteLine($"| map file | {MB(mapBytes.Length):F2} | | | encode {mapMs:F0} ms (exact float heights) |");
        Console.WriteLine();
        Console.WriteLine($"| Time ({size}) | ms | note |");
        Console.WriteLine("|---|---|---|");
        foreach (var (name, ms, note) in stages) Console.WriteLine($"| {name} | {ms:F0} | {note} |");
        Console.WriteLine($"| tick avg / p95 / max | {Pct(times)} | {ticks} ticks, {runS:F1} s; units {w.Units.AliveCount}, projectiles {w.Projectiles.AliveCount} |");
        Console.WriteLine($"| snapshot write avg / p95 / max | {Pct(snapMs)} | not in the tick; allocates {snapAlloc / 1024.0 / Math.Max(1, ticks):F0} KB per call |");
        foreach (var sp in streams)
            Console.WriteLine($"| snapshot stream write avg / p95 / max ({(sp.View < 0 ? "observer" : $"army {sp.View}")}) | {Pct(sp.Ms)} | (E4) the client's path; first write {sp.FirstMs:F2} ms, full resend {sp.ResendMs:F2} ms |");
        Console.WriteLine($"| region graph built mid-game | {graphMs:F0} | {graphName} |");
        Console.WriteLine($"  {stageLine}");
        Console.WriteLine($"hash={hash:X16} goalFields={w.Paths.CachedGoalFields}");
        return same ? 0 : 1;
    }

    /// <summary>A progress line on stderr (the tables come at the end): names the step an out-of-memory stops in.</summary>
    private static void Progress(string step) => Console.Error.WriteLine(
        $"  [scale] step {step}: GC heap {GC.GetTotalMemory(false) / 1048576} MB, working set {Environment.WorkingSet / 1048576} MB");

    private static string Pct(List<double> l)
    {
        var c = l.ToList();
        c.Sort();
        return c.Count == 0 ? "-" : $"{c.Average():F2} / {c[(int)(c.Count * 0.95)]:F2} / {c[^1]:F2}";
    }

    // ------------------------------------------------------------------ structures

    private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static object? Field(object o, string name) =>
        o.GetType().GetField(name, Inst)?.GetValue(o) ?? throw new MissingFieldException(o.GetType().Name, name);

    private sealed record Row(string Name, long All, long Saved, string Note);

    /// <summary>Rows of (bytes reachable through all fields, through saved fields only), roots in a fixed order.</summary>
    private static List<Row> Structures(Simulation sim)
    {
        var w = sim.World;
        var paths = w.Paths;
        var intel = w.Intel;
        var grids = (Array)Field(paths, "_grids")!;
        var graphs = (Array)Field(paths, "_graphs")!;
        var teams = (Array)Field(intel, "Teams")!;
        object[] barriers = [w.Blueprints, sim, w, paths, intel, w.Terrain, w.Occupancy, w.Grid, w.Props, w.Units, w.Projectiles];
        var all = new MemWalker(false, barriers);
        var saved = new MemWalker(true, barriers);
        var rows = new List<Row>();
        // isSaved false: the root is not in saves (an external like the terrain, or held by a [NoSave] field)
        void Add(string name, object? root, bool force, string note = "", bool isSaved = true)
        {
            if (root == null) return;
            long a = all.Measure(root, force), sv = saved.Measure(root, force);
            rows.Add(new Row(name, a, isSaved ? sv : 0, note));
        }
        bool SavedField(object owner, string field) => !TypeLayout.IsNoSave(owner.GetType().GetField(field, Inst)!);
        // (E2) grids and graphs are [NoSave] (rebuilt at load): their "saved MB" is 0 unless a field says otherwise
        bool gridsSaved = SavedField(paths, "_grids"), graphsSaved = SavedField(paths, "_graphs");
        Add("terrain prop list (map data)", w.Terrain.Props, false, $"{w.Terrain.Props.Length} props", isSaved: false);
        Add("terrain (heights, pass flags, deposits)", w.Terrain, true, "not in the state: saves embed the map encoding (row map file)", isSaved: false);
        Add("occupancy grid", w.Occupancy, true);
        Add("spatial grid", w.Grid, true);
        for (int i = 0; i < grids.Length; i++)
            if (grids.GetValue(i) is NavGrid g) Add($"nav grid {g.Layer} slope {g.MaxSlope:0.##}", g, false, isSaved: gridsSaved);
        int stride = graphs.Length / grids.Length, built = 0;
        long graphAll = 0, graphSaved = 0, graphMax = 0, labelBytes = 0;
        int mixed = 0, uniform = 0;
        for (int k = 0; k < graphs.Length; k++)
        {
            if (graphs.GetValue(k) is not { } gr) continue;
            long a = all.Measure(gr, false), sv = graphsSaved ? saved.Measure(gr, false) : 0;
            graphAll += a; graphSaved += sv; graphMax = Math.Max(graphMax, a); built++;
            var (mx, un, lb) = ((NavGraph)gr).LabelStats();
            mixed += mx; uniform += un; labelBytes += lb;
            var g = grids.GetValue(k / stride) as NavGrid;
            rows.Add(new Row($"nav graph {g?.Layer} slope {g?.MaxSlope:0.##} req {k % stride}", a, sv, ""));
        }
        if (built > 0) rows[^1] = rows[^1] with { Note = $"{built} graphs built of {graphs.Length} slots, largest {graphMax / 1048576.0:F2} MB; " +
            $"sector labels: {mixed} mixed / {uniform} uniform sectors, {labelBytes / 1048576.0:F2} MB" };
        Add("occupancy change log (E2, replaces the snapshot)", w.Occupancy.ChangeOld, false, $"{w.Occupancy.ChangeOld?.Count ?? 0} logged cells");
        Add("goal-field cache", Field(paths, "_fields"), false, $"{paths.CachedGoalFields} fields (cap {paths.MaxGoalFields}), {paths.GoalFieldBytes / 1048576.0:F2} MB (cap {paths.GoalFieldByteCap / 1048576.0:F0} MB)", isSaved: SavedField(paths, "_fields"));
        Add("path service rest (per-unit paths, scratch)", paths, true);
        long tAll = 0, tSaved = 0;
        foreach (var t in teams) { tAll += all.Measure(t, false); tSaved += saved.Measure(t, false); }
        rows.Add(new Row($"intel, {teams.Length} teams", tAll, tSaved, $"per team {tAll / Math.Max(1, teams.Length) / 1048576.0:F2} MB, grid {intel.Cols}x{intel.Rows}"));
        Add("intel rest", intel, true);
        Add("prop store", w.Props, true);
        Add("unit store", w.Units, true, $"capacity {w.Units.Capacity}");
        Add("projectile store", w.Projectiles, true);
        long wAll = 0, wSaved = 0;
        var big = new List<(string, long)>();
        foreach (var tb in WorldState.Tables)
            if (tb.Get(w) is { } v) { long a = all.Measure(v, false); wAll += a; wSaved += saved.Measure(v, false); big.Add((tb.Key, a)); }
        rows.Add(new Row("per-world tables (WorldState.Tables)", wAll, wSaved,
            string.Join(", ", big.OrderByDescending(b => b.Item2).Take(3).Select(b => $"{b.Item1} {b.Item2 / 1048576.0:F1} MB"))));
        Add("rest of the world (armies, AI, events, ...)", w, true);
        rows.Add(new Row("simulation object", all.Measure(sim, true), saved.Measure(sim, true), ""));
        return rows;
    }

    /// <summary>Times the build of one region graph nobody used yet (Land, the smallest unused requirement): the
    /// mid-game cost when a new unit size first moves. After the save, so the saved state above is untouched.</summary>
    private static double TimeNewGraph(SimWorld w, out string name)
    {
        var graphs = (Array)Field(w.Paths, "_graphs")!;
        for (int req = 1; req <= NavGrid.MaxClearance; req++)
        {
            if (graphs.GetValue(req + LandGraphBase(w)) != null) continue;
            var sw = Stopwatch.StartNew();
            w.Paths.GraphFor(MotionLayer.Land, req);
            name = $"Land req {req}";
            return sw.Elapsed.TotalMilliseconds;
        }
        name = "every Land graph already built";
        return 0;
    }

    /// <summary>Index of the Land default-slope graph with requirement 0 (PathService.GraphIndex, internal).</summary>
    private static int LandGraphBase(SimWorld w)
    {
        var m = w.Paths.GetType().GetMethod("GraphIndex", BindingFlags.Static | BindingFlags.NonPublic)!;
        return (int)m.Invoke(null, [MotionLayer.Land, 0])!;
    }

    // ------------------------------------------------------------------ snapshot

    /// <summary>Bytes of the snapshot's arrays in use (Count fields: Units → UnitCount, Ferries → FerryCount, ...;
    /// arrays without a count = whole length). Fills <paramref name="by"/> per field when given.</summary>
    private static long SnapshotBytes(SimSnapshot s, Dictionary<string, long>? by)
    {
        long sum = 0;
        foreach (var (f, count, elem) in SnapFields)
        {
            if (f.Name is nameof(SimSnapshot.Props) or nameof(SimSnapshot.PropRemoved) or nameof(SimSnapshot.Fog)
                or nameof(SimSnapshot.FogRects) or nameof(SimSnapshot.FogDelta)) continue; // sent bytes: StreamPart
            if (f.GetValue(s) is not Array a) continue;
            long n = count != null ? Math.Min(a.Length, (int)count.GetValue(s)!) : a.Length;
            long b = n * elem;
            sum += b;
            if (by != null) by[f.Name] = b;
        }
        var (pb, fb) = StreamPart(s);
        if (by != null) { by["Props"] = pb; by["Fog"] = fb; }
        return sum + pb + fb;
    }

    /// <summary>(E4) One stream consumer of the probe: per-tick write time and bytes, then a forced full resend.</summary>
    private sealed class StreamProbe(int view)
    {
        public readonly int View = view;
        public readonly SimSnapshot S = new();
        public readonly SnapshotStream Stream = new();
        public readonly List<double> Ms = new();
        public readonly Dictionary<string, long> Bytes = new();
        public long Sum, Max, Props, Fog, ResendBytes, ResendProps, ResendFog;
        public double FirstMs, ResendMs;

        public void Write(Simulation sim, bool first, bool last)
        {
            var sw = Stopwatch.StartNew();
            sim.WriteSnapshot(S, View, Stream);
            double ms = sw.Elapsed.TotalMilliseconds;
            Stream.Taken(S.StreamSeq);
            if (first) { FirstMs = ms; return; } // the first write of a stream sends everything
            Ms.Add(ms);
            long b = SnapshotBytes(S, last ? Bytes : null);
            Sum += b;
            Max = Math.Max(Max, b);
            var (pb, fb) = StreamPart(S);
            Props += pb;
            Fog += fb;
        }

        /// <summary>A full resend (load, seek, view switch, a mirror out of step).</summary>
        public void Resend(Simulation sim)
        {
            Stream.RequestFull();
            var sw = Stopwatch.StartNew();
            sim.WriteSnapshot(S, View, Stream);
            ResendMs = sw.Elapsed.TotalMilliseconds;
            (ResendProps, ResendFog) = StreamPart(S);
            ResendBytes = SnapshotBytes(S, null);
        }
    }

    private static readonly int PropViewBytes = MemWalker.SizeOf(typeof(PropView));
    private static readonly int FogRectBytes = MemWalker.SizeOf(typeof(FogRect));

    /// <summary>(E4) Bytes of the props and the fog a snapshot carries: whole (no stream, or a full write of one) or
    /// the delta (changed props + removed ids; changed fog rectangles + their cells).</summary>
    private static (long Props, long Fog) StreamPart(SimSnapshot s)
    {
        long props = (long)s.PropCount * PropViewBytes + (s.PropsFull ? 0 : 4L * s.PropRemovedCount);
        long fog;
        if (s.FogFull) fog = s.Fog.Length;
        else
        {
            fog = (long)s.FogRectCount * FogRectBytes;
            for (int i = 0; i < s.FogRectCount; i++) fog += (long)s.FogRects[i].W * s.FogRects[i].H;
        }
        return (props, fog);
    }

    private static readonly (FieldInfo F, FieldInfo? Count, int Elem)[] SnapFields = typeof(SimSnapshot)
        .GetFields(BindingFlags.Instance | BindingFlags.Public).Where(f => f.FieldType.IsArray)
        .Select(f =>
        {
            string n = f.Name;
            string[] cands = [n + "Count", n.TrimEnd('s') + "Count", n.EndsWith("ies") ? n[..^3] + "yCount" : "", n.EndsWith("es") ? n[..^2] + "Count" : ""];
            var c = cands.Where(x => x != "").Select(x => typeof(SimSnapshot).GetField(x, BindingFlags.Instance | BindingFlags.Public))
                .FirstOrDefault(x => x != null && x.FieldType == typeof(int));
            return (f, c, MemWalker.SizeOf(f.FieldType.GetElementType()!));
        }).ToArray();
}

/// <summary>
/// (E1) Managed bytes reachable from a root: arrays exact (24 + Length x element size), other objects 16 + their
/// fields. One visited set across calls (an object shared by two roots counts for the first); barrier objects are
/// only walked when passed as a root with force. Delegates, reflection objects and threads are not followed.
/// <c>savedOnly</c>: [NoSave] fields are not followed (= what a save holds, before its encoding).
/// </summary>
public sealed class MemWalker(bool savedOnly, object[] barriers)
{
    private readonly HashSet<object> _seen = new(barriers, ReferenceEqualityComparer.Instance);
    private readonly Stack<object> _stack = new();
    private readonly Dictionary<Type, FieldInfo[]> _fields = new();
    private static readonly Dictionary<Type, int> Sizes = new();
    private static readonly Dictionary<Type, bool> Refs = new();

    public long Measure(object root, bool force)
    {
        if (!force && !_seen.Add(root)) return 0;
        long total = 0;
        _stack.Push(root);
        while (_stack.Count > 0) total += Shallow(_stack.Pop());
        return total;
    }

    private void Visit(object? o)
    {
        if (o == null || Skip(o.GetType()) || !_seen.Add(o)) return;
        _stack.Push(o);
    }

    private static bool Skip(Type t) => typeof(Delegate).IsAssignableFrom(t) || typeof(MemberInfo).IsAssignableFrom(t)
        || typeof(Thread).IsAssignableFrom(t) || t.IsPointer || t == typeof(System.Reflection.Pointer);

    private long Shallow(object o)
    {
        if (o is string str) return 22 + 2L * str.Length;
        var t = o.GetType();
        if (o is Array a)
        {
            var et = t.GetElementType()!;
            if (!et.IsValueType)
            {
                foreach (var e in a) Visit(e);
                return 24 + 8L * a.Length;
            }
            if (ContainsRefs(et)) foreach (var e in a) WalkStruct(e, et);
            return 24 + (long)a.Length * SizeOf(et);
        }
        long size = 16;
        foreach (var f in FieldsOf(t))
        {
            var ft = f.FieldType;
            if (!ft.IsValueType) { size += 8; Visit(f.GetValue(o)); continue; }
            size += SizeOf(ft);
            if (ContainsRefs(ft)) WalkStruct(f.GetValue(o), ft);
        }
        return size;
    }

    private void WalkStruct(object? boxed, Type t)
    {
        if (boxed == null) return;
        foreach (var f in FieldsOf(t))
        {
            var ft = f.FieldType;
            if (!ft.IsValueType) Visit(f.GetValue(boxed));
            else if (ContainsRefs(ft)) WalkStruct(f.GetValue(boxed), ft);
        }
    }

    private FieldInfo[] FieldsOf(Type t)
    {
        if (_fields.TryGetValue(t, out var fs)) return fs;
        var list = new List<FieldInfo>();
        for (var c = t; c != null && c != typeof(object); c = c.BaseType)
            foreach (var f in c.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (!f.FieldType.IsPointer && !f.FieldType.IsByRef && !(savedOnly && TypeLayout.IsNoSave(f))) list.Add(f);
        return _fields[t] = list.ToArray();
    }

    public static int SizeOf(Type t)
    {
        if (!t.IsValueType) return 8;
        lock (Sizes)
        {
            if (Sizes.TryGetValue(t, out int n)) return n;
            n = (int)typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!.MakeGenericMethod(t).Invoke(null, null)!;
            return Sizes[t] = n;
        }
    }

    private static bool ContainsRefs(Type t)
    {
        lock (Refs)
        {
            if (Refs.TryGetValue(t, out bool r)) return r;
            r = (bool)typeof(RuntimeHelpers).GetMethod(nameof(RuntimeHelpers.IsReferenceOrContainsReferences))!.MakeGenericMethod(t).Invoke(null, null)!;
            return Refs[t] = r;
        }
    }
}
