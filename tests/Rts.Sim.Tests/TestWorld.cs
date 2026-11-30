using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Testing;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>
/// (A7) The fluent world of a sim test (DEV_GUIDE "Tests"): a skirmish map or a hand-made terrain with stamps, armies by
/// faction, spawns by faction role (<c>"uef:tank_t1"</c>) or blueprint id, ticks, coverage-event asserts and a save
/// round-trip any test can end with. The world is built lazily on first use, so terrain stamps and armies come first:
/// <code>
/// var tw = TestWorld.Flat(128).Army("uef").Army("cybran");
/// var tanks = tw.Spawn("uef:tank_t1", 10, new(40, 64));
/// tw.Spawn("cybran:tank_t1", 10, new(88, 64), army: 1);
/// tw.Order(tanks, Order.AttackMoveTo(new(88, 64)));
/// Assert.True(tw.RunUntil(w => tw.Alive(1) == 0, 1200) >= 0);
/// tw.AssertFired(CoverageEvent.FiredDirect).AssertSaveRoundTrip(100);
/// </code>
/// The old helpers (TestUtil, EconomyTestUtil, PathTestUtil, PersistenceTestUtil.WithThreads) forward here.
/// </summary>
public sealed class TestWorld
{
    private static BlueprintDb? _db, _navalDb;

    /// <summary>Blueprints from the repository data folder (loaded once).</summary>
    public static BlueprintDb Db => _db ??= BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    /// <summary>Repository blueprints plus a test frigate (naval, Water layer, radius 0.8 -> clearance 2).</summary>
    public static BlueprintDb NavalDb
    {
        get
        {
            if (_navalDb != null) return _navalDb;
            var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
            db.Add(new UnitBlueprint
            {
                Id = "test_frigate",
                Name = "Test Frigate",
                Categories = ["Mobile", "Naval"],
                MaxHealth = 1000,
                Radius = 0.8f,
                Movement = new MovementBlueprint { Layer = MotionLayer.Water, MaxSpeed = 3f, Acceleration = 2f, TurnRate = 70f },
            });
            db.FinalizeDb();
            return _navalDb = db;
        }
    }

    // ---- the world: either skirmish settings or a hand-made height field, built on first use
    private readonly SkirmishSettings? _skirmish;
    private readonly int _n;
    private readonly float[]? _heights;
    private readonly float _waterLevel;
    private readonly List<Army> _armies = [];
    private BlueprintDb _blueprints = Db;
    private ulong _seed = 1;
    private Simulation? _sim;

    private TestWorld(SkirmishSettings s) => _skirmish = s;

    private TestWorld(int n, Func<int, int, float> height, float waterLevel)
    {
        _n = n;
        _waterLevel = waterLevel;
        _heights = new float[(n + 1) * (n + 1)];
        for (int z = 0; z <= n; z++)
        for (int x = 0; x <= n; x++)
            _heights[z * (n + 1) + x] = height(x, z);
    }

    /// <summary>A generated skirmish map (GameSetup) without AI players; <paramref name="factions"/> per slot.</summary>
    public static TestWorld Skirmish(int seed = 42, int mapSize = 256, int players = 2, MapPreset preset = MapPreset.Plains, string[]? factions = null) =>
        new(new SkirmishSettings { Seed = seed, MapSize = mapSize, Players = players, AiPlayers = new bool[players], MapPreset = preset, Factions = factions });

    /// <summary>Any skirmish settings (AI players included); the AI difficulty of every AI slot is set when given.</summary>
    public static TestWorld Skirmish(SkirmishSettings s, AiDifficulty? ai = null)
    {
        var tw = new TestWorld(s);
        if (ai is { } d)
            for (int a = 0; a < s.AiPlayers.Length; a++)
                if (s.AiPlayers[a]) tw.W.Armies[a].AiDifficulty = d;
        return tw;
    }

    /// <summary>A flat n x n terrain at <paramref name="height"/> (water level <paramref name="waterLevel"/>), no props,
    /// no deposits; stamp water / cliffs, then add armies (two "uef" armies when none is added).</summary>
    public static TestWorld Flat(int n, float height = 10f, float waterLevel = 2f) => new(n, (_, _) => height, waterLevel);

    /// <summary>A terrain of n x n cells whose vertex heights come from height(x, z) (the PathTestUtil worlds).</summary>
    public static TestWorld Heights(int n, Func<int, int, float> height, float waterLevel = 2f) => new(n, height, waterLevel);

    /// <summary>Blueprint set of a hand-made world (e.g. <see cref="NavalDb"/>).</summary>
    public TestWorld With(BlueprintDb db) { Unbuilt(); _blueprints = db; return this; }

    /// <summary>World seed of a hand-made world (skirmish worlds take theirs from the settings).</summary>
    public TestWorld Seed(ulong seed) { Unbuilt(); _seed = seed; return this; }

    /// <summary>Water stamp: the vertices of the rectangle sink to <paramref name="depth"/> below the water level.</summary>
    public TestWorld Water(int x0, int z0, int x1, int z1, float depth = 3f) => Stamp(x0, z0, x1, z1, _waterLevel - depth);

    /// <summary>Cliff stamp: the vertices of the rectangle rise to <paramref name="height"/> (one-cell walls = cliffs).</summary>
    public TestWorld Cliff(int x0, int z0, int x1, int z1, float height = 30f) => Stamp(x0, z0, x1, z1, height);

    private TestWorld Stamp(int x0, int z0, int x1, int z1, float h)
    {
        Unbuilt();
        if (_heights == null) throw new InvalidOperationException("terrain stamps need a hand-made world (Flat / Heights)");
        for (int z = Math.Max(0, z0); z <= Math.Min(_n, z1); z++)
        for (int x = Math.Max(0, x0); x <= Math.Min(_n, x1); x++)
            _heights[z * (_n + 1) + x] = h;
        return this;
    }

    /// <summary>Adds an army of the faction (hand-made worlds; team = its index unless given).</summary>
    public TestWorld Army(string faction, int team = -1)
    {
        Unbuilt();
        if (_heights == null) throw new InvalidOperationException("skirmish worlds take their factions from Skirmish(factions:)");
        _armies.Add(new Army { Name = ((char)('A' + _armies.Count)).ToString(), Team = team >= 0 ? team : _armies.Count, Faction = faction });
        return this;
    }

    private void Unbuilt()
    {
        if (_sim != null) throw new InvalidOperationException("the world is already built: stamps, armies, db and seed come first");
    }

    public Simulation Sim => _sim ??= Build();
    public SimWorld W => Sim.World;

    private Simulation Build()
    {
        if (_skirmish != null) return GameSetup.CreateSkirmish(_blueprints, _skirmish);
        if (_armies.Count == 0) { Army("uef"); Army("uef"); }
        var starts = new Vector2[_armies.Count];
        for (int a = 0; a < starts.Length; a++)
        {
            float f = starts.Length == 1 ? 0 : a / (float)(starts.Length - 1);
            starts[a] = Vector2.Lerp(new Vector2(8, 8), new Vector2(_n - 8, _n - 8), f);
        }
        var terrain = new Terrain(_n, _n, _heights!, _waterLevel, [], starts, 1);
        var world = new SimWorld(_blueprints, terrain, _armies.ToArray(), _seed, unitCapacity: 4096, projectileCapacity: 1024);
        return new Simulation(world);
    }

    // ---- blueprints by spec

    /// <summary>Blueprint index of a spec: <c>"faction:role"</c> (FactionRoles, e.g. "uef:tank_t1") or a blueprint id;
    /// throws on an unknown one.</summary>
    public static int Bp(string spec, BlueprintDb? db = null)
    {
        db ??= Db;
        int i = spec.Contains(':') ? db.Factions.RoleBlueprint(spec[..spec.IndexOf(':')], spec[(spec.IndexOf(':') + 1)..]) : db.IndexOf(spec);
        return i >= 0 ? i : throw new ArgumentException($"no blueprint for '{spec}' (faction:role or id)");
    }

    // ---- units

    /// <summary>Spawns one complete unit of the spec for <paramref name="army"/>.</summary>
    public UnitHandle Unit(string spec, Vector2 at, int army = 0, float heading = 0) =>
        W.SpawnUnit(Bp(spec, W.Blueprints), army, at, heading, complete: true);

    /// <summary>Spawns <paramref name="count"/> complete units in a square grid centred on <paramref name="at"/>
    /// (spacing = 2 radii + 1 unless given); the handles in spawn order.</summary>
    public UnitHandle[] Spawn(string spec, int count, Vector2 at, int army = 0, float heading = 0, float spacing = 0)
    {
        int bp = Bp(spec, W.Blueprints);
        if (spacing <= 0) spacing = W.Blueprints[bp].Radius * 2 + 1;
        int side = (int)Math.Ceiling(Math.Sqrt(count));
        var res = new UnitHandle[count];
        for (int k = 0; k < count; k++)
        {
            var off = new Vector2(k % side - (side - 1) * 0.5f, k / side - (side - 1) * 0.5f) * spacing;
            res[k] = W.SpawnUnit(bp, army, at + off, heading, complete: true);
        }
        return res;
    }

    /// <summary>Alive (active) units of the army, optionally of one spec.</summary>
    public List<int> UnitsOf(int army, string? spec = null)
    {
        int bp = spec == null ? -1 : Bp(spec, W.Blueprints);
        var list = new List<int>();
        for (int i = 0; i < W.Units.Capacity; i++)
            if (W.Units.IsActive(i) && W.Units.Army[i] == army && (bp < 0 || W.Units.Bp[i] == bp)) list.Add(i);
        return list;
    }

    public int Alive(int army, string? spec = null) => UnitsOf(army, spec).Count;
    public bool IsAlive(UnitHandle h) => W.Units.IsActive(h);

    // ---- time

    /// <summary>Steps <paramref name="ticks"/> ticks; the commands go into the first one.</summary>
    public TestWorld Run(int ticks, params Command[] firstTickCommands)
    {
        Sim.Step(firstTickCommands);
        for (int t = 1; t < ticks; t++) Sim.Step();
        return this;
    }

    /// <summary>Steps until the world's tick reaches <paramref name="tick"/>, draining the cosmetic effect list each tick
    /// (long AI games: the snapshot writer does it in a game).</summary>
    public TestWorld RunTo(int tick)
    {
        while (W.Tick < tick)
        {
            Sim.Step();
            W.Events.Effects.Clear();
        }
        return this;
    }

    /// <summary>Sets the AI difficulty of an army (an AI slot of a skirmish).</summary>
    public TestWorld Ai(int army, AiDifficulty difficulty)
    {
        W.Armies[army].AiDifficulty = difficulty;
        return this;
    }

    /// <summary>Steps until <paramref name="until"/> holds (checked before each tick); returns the ticks it took, -1 when it
    /// did not hold within <paramref name="maxTicks"/>.</summary>
    public int RunUntil(Func<SimWorld, bool> until, int maxTicks)
    {
        for (int t = 0; t <= maxTicks; t++)
        {
            if (until(W)) return t;
            if (t < maxTicks) Sim.Step();
        }
        return -1;
    }

    /// <summary>Issues an order to the units (their army = the first unit's army) and steps one tick.</summary>
    public TestWorld Order(UnitHandle[] units, Order order, bool queue = false) =>
        Run(1, new IssueOrderCommand(W.Units.Army[units[0].Index], units, order, queue));

    // ---- events (A1 coverage counters: every hook the coverage gate counts)

    public int Events(CoverageEvent e) => SimCoverage.Of(W).Events[(int)e];

    public TestWorld AssertFired(CoverageEvent e, int atLeast = 1)
    {
        Assert.True(Events(e) >= atLeast, $"{e} fired {Events(e)} times, expected >= {atLeast}");
        return this;
    }

    public TestWorld AssertNotFired(CoverageEvent e)
    {
        Assert.True(Events(e) == 0, $"{e} fired {Events(e)} times, expected none");
        return this;
    }

    // ---- map props

    public TestWorld ClearProps() { ClearMapProps(W); return this; }

    /// <summary>Removes the generator's trees and rocks (tests that count wrecks).</summary>
    public static void ClearMapProps(SimWorld w)
    {
        foreach (int p in w.Props.AliveList.ToArray())
            if (w.Props.Kind[p] != PropKind.Wreck) w.Props.Free(p);
    }

    // ---- save round-trip

    /// <summary>Saves the world now, loads it (the reload must serialize to the same bytes), continues both copies
    /// <paramref name="ticks"/> ticks comparing StateHash every <paramref name="every"/> ticks and the full state at the
    /// end. Commands of the test must already be applied (both copies then run without input).</summary>
    public TestWorld AssertSaveRoundTrip(int ticks = 100, int every = 25) => ContinueBoth(SaveAndLoad(), ticks, every);

    /// <summary>Saves the world now and loads a copy (asserting that the copy serializes to the same bytes).</summary>
    public Simulation SaveAndLoad()
    {
        var saved = WorldState.Capture(Sim);
        var b = WorldState.Restore(saved, W.Blueprints, W.Terrain);
        Assert.True(saved.AsSpan().SequenceEqual(WorldState.Capture(b)), $"reload serializes differently (tick {W.Tick})");
        return b;
    }

    /// <summary>Steps this world and <paramref name="copy"/> <paramref name="ticks"/> ticks without input, comparing
    /// StateHash every <paramref name="every"/> ticks and at the end, then the serialized state. <paramref name="step"/>
    /// (sim, t = 1..ticks) replaces the plain Step of both copies (a test that tops up energy each tick);
    /// <paramref name="eachTick"/> (this world, the copy) runs a test's own comparison after every tick. The cosmetic
    /// effect list is drained each tick (the snapshot writer does it in a game).</summary>
    public TestWorld ContinueBoth(Simulation copy, int ticks, int every = 25, Action<Simulation, int>? step = null,
        Action<SimWorld, SimWorld>? eachTick = null)
    {
        for (int t = 1; t <= ticks; t++)
        {
            foreach (var s in (ReadOnlySpan<Simulation>)[Sim, copy])
            {
                if (step != null) step(s, t); else s.Step();
                s.World.Events.Effects.Clear();
            }
            eachTick?.Invoke(W, copy.World);
            if (t % every == 0 || t == ticks)
                Assert.True(Sim.StateHash() == copy.StateHash(), $"StateHash differs {t} ticks after the save at tick {W.Tick - t}");
        }
        Assert.True(WorldState.Capture(Sim).AsSpan().SequenceEqual(WorldState.Capture(copy)), "serialized state differs at the end");
        return this;
    }

    /// <summary>Wraps a world a test built some other way (GameSetup, the rich persistence scenario).</summary>
    public static TestWorld Of(Simulation sim) => new(new SkirmishSettings()) { _sim = sim };

    // ---- shared statics (economy / construction / path helpers)

    public static Vector2 NearestDeposit(SimWorld w, Vector2 p, DepositType type)
    {
        var best = Vector2.Zero;
        float bd = float.MaxValue;
        foreach (var d in w.Terrain.Deposits)
        {
            if (d.Type != type) continue;
            float d2 = Vector2.DistanceSquared(d.Pos, p);
            if (d2 < bd) { bd = d2; best = d.Pos; }
        }
        return best;
    }

    /// <summary>A valid (CanPlace) snapped site for the structure within maxDist of `near`, not touching any unit
    /// or deposit, scanning outward deterministically.</summary>
    public static Vector2 FindSite(SimWorld w, string bpSpec, Vector2 near, float minDist = 0, float maxDist = 30)
    {
        var bp = w.Blueprints[Bp(bpSpec, w.Blueprints)];
        float half = MathF.Max(bp.FootprintX, bp.FootprintZ) * 0.5f;
        for (float r = minDist; r <= maxDist; r += 1f)
        for (int a = 0; a < 16; a++)
        {
            var p = OccupancyGrid.SnapStructure(bp, near + DMath.Dir(a * DMath.TwoPi / 16) * r);
            if (Vector2.Distance(p, near) < minDist || Vector2.Distance(p, near) > maxDist) continue;
            if (!w.Occupancy.CanPlace(bp, p, w.Terrain)) continue;
            bool clear = true;
            for (int i = 0; i < w.Units.Capacity && clear; i++)
                if (w.Units.IsActive(i) && Vector2.Distance(w.Units.Pos[i], p) < half + w.BpOf(i).Radius + 1.5f) clear = false;
            foreach (var d in w.Terrain.Deposits)
                if (Vector2.Distance(d.Pos, p) < half + 2.5f) clear = false;
            if (clear) return p;
        }
        throw new InvalidOperationException($"no site for {bpSpec} near {near}");
    }

    public static Vector2 CommanderPos(SimWorld w, int army = 0) => w.Units.Pos[w.Armies[army].Commander.Index];

    /// <summary>Runs <paramref name="f"/> with Par.MaxThreads = <paramref name="threads"/> (restored afterwards).</summary>
    public static T WithThreads<T>(int threads, Func<T> f)
    {
        int old = Par.MaxThreads;
        Par.MaxThreads = threads;
        try { return f(); }
        finally { Par.MaxThreads = old; }
    }
}
