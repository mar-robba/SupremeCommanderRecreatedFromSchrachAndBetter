using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Testing;

/// <summary>
/// (E5) Crowd movement scenarios and their metrics (`Rts.Bench -- movebench`, the movement tests). Plain code setups:
/// the A2 scenario format names a map size or a map file and cannot carve a wall with a gap into the terrain.
/// Every scenario has a free-flow twin (the same units over the same distance, no obstacle) for the throughput ratio.
/// Walls are raised terrain (too steep for land), straits are land in a water map.
/// </summary>
public static class MoveBench
{
    public const int MapSize = 256;
    const float Ground = 10f, WallTop = 40f, Water = 5f, SeaBed = 0f;

    /// <summary>One scenario run: the simulation, the units measured and the "passed" test of each.</summary>
    public sealed class Run
    {
        public required Simulation Sim;
        public required List<UnitHandle> Units;
        /// <summary>Per measured unit (same order as <see cref="Units"/>): has it passed the obstacle line?</summary>
        public required Func<int, Vector2, bool> Passed;
        public int MaxTicks = 3000;
        /// <summary>Optional: per measured unit, is it inside the second choke? (counted once per unit: <see cref="Result.Alt"/>)</summary>
        public Func<int, Vector2, bool>? Alt;
        /// <summary>Ticks measured after 90 % passed (the box scenarios wait for every member's arrival).</summary>
        public int TailTicks = 50;
    }

    /// <summary>(E6) Formation metrics: <c>SlotErr</c> = mean distance of the members to their slots (cells) over the
    /// unfolded ticks from 5 s on (-1 = no formation); <c>Spread</c> = seconds between the first and the last arrival
    /// (-1 = not all arrived); <c>Reform</c> = seconds from the column unfolding to a mean slot error of at most 1.5 cells
    /// (-1 = never folded, 99 = never re-formed).</summary>
    public readonly record struct Result(string Name, int Units, int Passed, float T90, float OverlapSeconds, int Stuck3,
        int Repaths, bool Finished, int Alt = 0, float SlotErr = -1, float Spread = -1, float Reform = -1);

    public static readonly string[] Names =
        ["gap6_50", "gap6_200", "gap12_50", "gap12_200", "cross", "blob", "base_exit", "strait", "twogap_200", "box_open", "box_gap6"];

    /// <summary>Builds scenario <paramref name="name"/> (free = its free-flow twin).</summary>
    public static Run Build(BlueprintDb db, string name, bool free, int seed = 1)
    {
        int tank = db.Factions.RoleBlueprint("uef", FactionRoles.TankT1);
        switch (name)
        {
            case "gap6_50": return Gap(db, tank, 6, 50, free, seed);
            case "gap6_200": return Gap(db, tank, 6, 200, free, seed);
            case "gap12_50": return Gap(db, tank, 12, 50, free, seed);
            case "gap12_200": return Gap(db, tank, 12, 200, free, seed);
            case "cross": return Cross(db, tank, free, seed);
            case "blob": return Blob(db, tank, free, seed);
            case "base_exit": return BaseExit(db, tank, free, seed);
            case "strait": return Strait(db, free, seed);
            case "twogap_200": return TwoGap(db, tank, 200, free, seed);
            case "box_open": return Box(db, 0, free, seed);
            case "box_gap6": return Box(db, 6, free, seed);
            default: throw new ArgumentException($"unknown movebench scenario '{name}' (known: {string.Join(", ", Names)})");
        }
    }

    // ------------------------------------------------------------------ worlds

    /// <summary>A 256 x 256 two-army world (army 0 = team 0, army 1 = team 1) with the given heights; no intel.</summary>
    public static Simulation World(BlueprintDb db, int seed, Func<int, int, float> height, float water, int units)
    {
        int n = MapSize;
        var heights = new float[(n + 1) * (n + 1)];
        for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++) heights[z * (n + 1) + x] = height(x, z);
        var terrain = new Terrain(n, n, heights, water, [], [new Vector2(40, 128), new Vector2(216, 128)], seed);
        var armies = new Army[2];
        for (int s = 0; s < 2; s++) armies[s] = new Army { Index = s, Team = s, Name = s == 0 ? "A" : "B", Faction = "uef" };
        var w = new SimWorld(db, terrain, armies, (ulong)seed, unitCapacity: Math.Max(1024, units + 256), projectileCapacity: 1024);
        w.Intel.Enabled = false;
        return new Simulation(w);
    }

    /// <summary>A block of <paramref name="n"/> units centred at <paramref name="c"/>, rows across z, facing +x.</summary>
    static List<UnitHandle> Block(SimWorld w, int bp, int n, Vector2 c, int seed, float heading = 0f, int[]? mix = null)
    {
        float r = w.Blueprints[bp].Radius;
        if (mix != null) foreach (int m in mix) r = MathF.Max(r, w.Blueprints[m].Radius);
        float spacing = MathF.Max(2f * r + 0.8f, 1.6f);
        int cols = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(n * 1.5f)));
        int rows = (n + cols - 1) / cols;
        var rng = DetRandom.For((ulong)seed, 0, n, 0xE5);
        var list = new List<UnitHandle>(n);
        var fwd = DMath.Dir(heading);
        var side = new Vector2(-fwd.Y, fwd.X);
        for (int k = 0; k < n; k++)
        {
            int row = k / cols, col = k % cols;
            float a = (row - (rows - 1) * 0.5f) * spacing + rng.Range(-0.2f, 0.2f);
            float s = (col - (cols - 1) * 0.5f) * spacing + rng.Range(-0.2f, 0.2f);
            var h = w.SpawnUnit(mix != null ? mix[k % mix.Length] : bp, 0, c - fwd * a + side * s, heading, complete: true);
            if (!h.IsNone) list.Add(h);
        }
        return list;
    }

    static void Order(Simulation sim, List<UnitHandle> units, Vector2 goal) =>
        sim.Step([new IssueOrderCommand(0, units.ToArray(), Orders.Order.MoveTo(goal), false)]);

    /// <summary>A wall across x = 127..129 with a gap of <paramref name="gap"/> cells centred on z = 128.</summary>
    static Run Gap(BlueprintDb db, int tank, int gap, int n, bool free, int seed)
    {
        int g0 = 128 - gap / 2, g1 = g0 + gap;
        var sim = World(db, seed, (x, z) => !free && x >= 126 && x <= 130 && (z <= g0 || z >= g1) ? WallTop : Ground, 0f, n);
        var units = Block(sim.World, tank, n, new Vector2(128 - 30 - MathF.Sqrt(n) * 0.9f, 128), seed);
        sim.Step();
        Order(sim, units, new Vector2(170, 128));
        return new Run { Sim = sim, Units = units, Passed = (_, p) => p.X > 133f };
    }

    /// <summary>(Congestion) A wall with two 6-cell gaps, one on the straight line (z = 128), one 24 cells aside
    /// (z = 152, a ~13-cell detour): a packed first choke should send later solves through the second
    /// (<see cref="Result.Alt"/> = units that went through it). Free twin: no wall.</summary>
    static Run TwoGap(BlueprintDb db, int tank, int n, bool free, int seed)
    {
        static bool Open(int z) => z > 125 && z < 131 || z > 149 && z < 155;
        var sim = World(db, seed, (x, z) => !free && x >= 126 && x <= 130 && !Open(z) ? WallTop : Ground, 0f, n);
        var units = Block(sim.World, tank, n, new Vector2(128 - 30 - MathF.Sqrt(n) * 0.9f, 128), seed);
        sim.Step();
        Order(sim, units, new Vector2(170, 128));
        return new Run { Sim = sim, Units = units, Passed = (_, p) => p.X > 133f,
            Alt = free ? null : (_, p) => p.X > 125f && p.X < 131f && p.Y > 146f };
    }

    /// <summary>(E6) A mixed box of 40 (UEF roles, interleaved in the start block so the layout has to sort them: tanks,
    /// artillery, mobile AA, engineers) moved 100 cells over open ground (<paramref name="gap"/> = 0) or through a wall
    /// with a gap of that many cells. Free twin: no wall. Every member's arrival is measured (spread, slot error).</summary>
    static Run Box(BlueprintDb db, int gap, bool free, int seed)
    {
        int Role(string r) => db.Factions.RoleBlueprint("uef", r);
        int tank = Role(FactionRoles.TankT1), arty = Role(FactionRoles.ArtilleryT1), aa = Role(FactionRoles.MobileAaT1),
            eng = Role(FactionRoles.EngineerT1);
        int[] mix = [tank, arty, tank, aa, tank, eng, tank, arty, tank, aa];
        int g0 = 128 - gap / 2, g1 = g0 + gap;
        var sim = World(db, seed, (x, z) => gap > 0 && !free && x >= 126 && x <= 130 && (z <= g0 || z >= g1) ? WallTop : Ground, 0f, 40);
        var units = Block(sim.World, tank, 40, new Vector2(70, 128), seed, 0f, mix);
        sim.Step();
        Order(sim, units, new Vector2(170, 128));
        return new Run { Sim = sim, Units = units, Passed = (_, p) => p.X > 160f, TailTicks = 200 };
    }

    /// <summary>Two groups of 50 crossing at right angles (free: the second group crosses far away).</summary>
    static Run Cross(BlueprintDb db, int tank, bool free, int seed)
    {
        var sim = World(db, seed, (_, _) => Ground, 0f, 100);
        var a = Block(sim.World, tank, 50, new Vector2(88, 128), seed);
        float bx = free ? 200 : 128;
        var b = Block(sim.World, tank, 50, new Vector2(bx, 88), seed + 1, MathF.PI * 0.5f);
        sim.Step();
        sim.Step([new IssueOrderCommand(0, a.ToArray(), Orders.Order.MoveTo(new Vector2(168, 128)), false),
                  new IssueOrderCommand(0, b.ToArray(), Orders.Order.MoveTo(new Vector2(bx, 168)), false)]);
        int na = a.Count;
        a.AddRange(b);
        return new Run { Sim = sim, Units = a, Passed = (k, p) => k < na ? p.X > 150f : p.Y > 150f };
    }

    /// <summary>A column of 50 drives through an idle blob of 100 friends (free: no blob).</summary>
    static Run Blob(BlueprintDb db, int tank, bool free, int seed)
    {
        var sim = World(db, seed, (_, _) => Ground, 0f, 150);
        if (!free) Block(sim.World, tank, 100, new Vector2(128, 128), seed + 7);
        var col = Block(sim.World, tank, 50, new Vector2(80, 128), seed);
        sim.Step();
        Order(sim, col, new Vector2(176, 128));
        return new Run { Sim = sim, Units = col, Passed = (_, p) => p.X > 150f };
    }

    /// <summary>Tanks leave a base through the gaps of a row of land factories (free: no factories).</summary>
    static Run BaseExit(BlueprintDb db, int tank, bool free, int seed)
    {
        var sim = World(db, seed, (_, _) => Ground, 0f, 80);
        var w = sim.World;
        if (!free)
        {
            int fac = db.Factions.RoleBlueprint("uef", FactionRoles.LandFactoryT1);
            float fs = Math.Max(db[fac].FootprintX, db[fac].FootprintZ);
            for (int k = -3; k <= 3; k++) w.SpawnUnit(fac, 0, new Vector2(110, 128 + k * (fs + 3f)), 0f, complete: true);
        }
        var units = Block(w, tank, 60, new Vector2(88, 128), seed);
        sim.Step();
        Order(sim, units, new Vector2(160, 128));
        return new Run { Sim = sim, Units = units, Passed = (_, p) => p.X > 125f };
    }

    /// <summary>Ships through a 12-cell strait in a land bar at x = 124..132 (free: open water).</summary>
    static Run Strait(BlueprintDb db, bool free, int seed)
    {
        var sim = World(db, seed, (x, z) => !free && x >= 124 && x <= 132 && (z <= 122 || z >= 134) ? Ground : SeaBed, Water, 30);
        var w = sim.World;
        int fr = db.Factions.RoleBlueprint("uef", FactionRoles.FrigateT1), de = db.Factions.RoleBlueprint("uef", FactionRoles.DestroyerT2);
        var ships = Block(w, fr, 16, new Vector2(84, 128), seed);
        ships.AddRange(Block(w, de, 8, new Vector2(66, 128), seed + 1));
        sim.Step();
        Order(sim, ships, new Vector2(176, 128));
        return new Run { Sim = sim, Units = ships, Passed = (_, p) => p.X > 138f, MaxTicks = 4000 };
    }

    // ------------------------------------------------------------------ metrics

    /// <summary>Runs until 90 % of the units passed (+ 5 s) or <see cref="Run.MaxTicks"/>; measures as it goes.</summary>
    public static Result Measure(string name, Run run)
    {
        var w = run.Sim.World;
        var u = w.Units;
        int n = run.Units.Count;
        var passed = new bool[n];
        var lastProgress = new int[n];
        var bestDist = new float[n];
        var stuck = new bool[n];
        var alt = new bool[n];
        for (int k = 0; k < n; k++) bestDist[k] = float.MaxValue;
        int nPassed = 0, t90 = -1, need = (int)MathF.Ceiling(0.9f * n);
        long overlapTicks = 0;
        var arrivedAt = new int[n];
        double errSum = 0;
        long errN = 0;
        bool folded = false;
        int unfoldTick = -1, reformTick = -1;
        int tick = 0;
        for (; tick < run.MaxTicks; tick++)
        {
            run.Sim.Step();
            for (int k = 0; k < n; k++)
            {
                int i = run.Units[k].Index;
                var p = u.Pos[i];
                if (!passed[k] && run.Passed(k, p)) { passed[k] = true; nPassed++; }
                if (run.Alt != null && run.Alt(k, p)) alt[k] = true;
                ref var mv = ref u.Move[i];
                // (E6) a unit steering to its formation slot (within reach of it) waits for the formation, it is not stuck
                if (passed[k] || !mv.HasGoal || Systems.MovementSystem.FormationSlot(w, i, out var slot)
                    && DMath.DistanceSquared(slot, p) < Systems.MovementSystem.SlotFollowRange * Systems.MovementSystem.SlotFollowRange)
                { lastProgress[k] = tick; continue; }
                float d = DMath.Distance(p, mv.Goal);
                if (d < bestDist[k] - 0.5f) { bestDist[k] = d; lastProgress[k] = tick; }
                else if (tick - lastProgress[k] > 30) stuck[k] = true;
            }
            overlapTicks += OverlapPairs(w, run.Units);
            if (t90 < 0 && nPassed >= need) t90 = tick + 1;
            // (E6) formation metrics: arrivals, slot error while unfolded, unfold -> re-formed
            var (forms, nFolded) = Systems.MovementSystem.FormationStats(w);
            if (nFolded > 0) folded = true;
            if (folded && unfoldTick < 0 && forms > 0 && nFolded == 0) unfoldTick = tick;
            double tickErr = 0;
            int tickN = 0;
            for (int k = 0; k < n; k++)
            {
                int i = run.Units[k].Index;
                if (arrivedAt[k] == 0 && !u.Move[i].HasGoal) arrivedAt[k] = tick + 1;
                if (nFolded == 0 && Systems.MovementSystem.FormationSlot(w, i, out var sl)) { tickErr += DMath.Distance(sl, u.Pos[i]); tickN++; }
            }
            if (tickN > 0 && tick >= 50) { errSum += tickErr; errN += tickN; }
            if (unfoldTick >= 0 && reformTick < 0 && tickN > 0 && tickErr / tickN <= 1.5) reformTick = tick;
            if (t90 >= 0 && tick + 1 >= t90 + run.TailTicks) break;
        }
        int repaths = 0, nStuck = 0, nAlt = 0;
        for (int k = 0; k < n; k++)
        {
            repaths += u.Move[run.Units[k].Index].StuckRepaths;
            if (stuck[k]) nStuck++;
            if (alt[k]) nAlt++;
        }
        int first = int.MaxValue, last = 0;
        foreach (int a in arrivedAt) { first = Math.Min(first, a); last = Math.Max(last, a); }
        bool allArrived = n > 0 && Array.IndexOf(arrivedAt, 0) < 0;
        return new Result(name, n, nPassed, t90 < 0 ? run.MaxTicks * SimWorld.Dt : t90 * SimWorld.Dt,
            overlapTicks * SimWorld.Dt, nStuck, repaths, t90 >= 0, nAlt,
            errN > 0 ? (float)(errSum / errN) : -1, allArrived ? (last - first) * SimWorld.Dt : -1,
            !folded ? -1 : reformTick < 0 || unfoldTick < 0 ? 99 : (reformTick - unfoldTick) * SimWorld.Dt);
    }

    /// <summary>Pairs of measured units closer than 0.8 x the sum of their radii (brute force: scenarios are small).</summary>
    public static int OverlapPairs(SimWorld w, List<UnitHandle> units)
    {
        var u = w.Units;
        int pairs = 0;
        for (int a = 0; a < units.Count; a++)
        {
            int i = units[a].Index;
            float ri = w.BpOf(i).Radius;
            for (int b = a + 1; b < units.Count; b++)
            {
                int j = units[b].Index;
                float r = 0.8f * (ri + w.BpOf(j).Radius);
                if (DMath.DistanceSquared(u.Pos[i], u.Pos[j]) < r * r) pairs++;
            }
        }
        return pairs;
    }
}
