using System.Numerics;
using Rts.Client.Audio;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(R3) <see cref="UnitLists"/> against the conditions of the loops over all units that it replaced, copied here as they were: the
/// same units in the same order.</summary>
public class UnitListsTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private static bool Built(in UnitView v) => (v.Flags & UnitFlags.UnderConstruction) == 0;

    private static int IconLayer(UnitBlueprint bp) =>
        bp.Has(UnitCategory.Commander) || bp.Has(UnitCategory.Experimental) || bp.Visual.Icon == "scu" ? 3
        : bp.IsStructure ? 0
        : bp.Movement.Layer is MotionLayer.Air or MotionLayer.Orbital ? 2 : 1;

    private static bool Old(UnitList list, in UnitView v, SimSnapshot? prev)
    {
        var bp = Db[v.Bp];
        string shape = bp.Visual.Shape;
        switch (list)
        {
            case UnitList.Status: return v.Status != UnitStatus.None;
            case UnitList.Burning: return !(DamageRules.Stage(v.HealthFrac) == 0 || (v.Flags & UnitFlags.UnderConstruction) != 0 || (v.Status & UnitStatus.Cloaked) != 0);
            case UnitList.Builders:
                bool own = shape == "fatboy" || shape is "fa_kennel" or "fa_kennel3" or "cy_fa_hive" or "cy_fa_hive2" or "cy_fa_hive3";
                return v.WorkTarget != -1 && v.WorkTarget != v.Index && !own && Built(v);
            case UnitList.Fatboys: return shape == "fatboy" && Built(v);
            case UnitList.Teleporting: return !(v.TeleportFrac < 0);
            case UnitList.Aircraft: return bp.Movement.Layer == MotionLayer.Air && (v.Status & UnitStatus.Cloaked) == 0;
            case UnitList.Kennels: return shape is "fa_kennel" or "fa_kennel3" && Built(v);
            case UnitList.Upgrading: return v.UpgradeBp >= 0;
            case UnitList.Wakes: return bp.Movement.Layer is MotionLayer.Water or MotionLayer.Hover && Built(v);
            case UnitList.IconStructures: return IconLayer(bp) == 0;
            case UnitList.IconGround: return IconLayer(bp) == 1;
            case UnitList.IconAir: return IconLayer(bp) == 2;
            case UnitList.IconCommand: return IconLayer(bp) == 3;
            case UnitList.Hurt: return !(v.HealthFrac >= 0.999f && Built(v));
            case UnitList.Hit: return prev != null && !(!prev.TryGetUnit(v.Index, v.Gen, out var pv) || pv.HealthFrac - v.HealthFrac < 0.002f);
            case UnitList.Working: return !((v.Flags & UnitFlags.Building) == 0);
            case UnitList.MotionSounds:
                var kind = MotionSounds.KindOf(bp);
                return !(kind == LoopKind.None || (v.Flags & (UnitFlags.Dead | UnitFlags.UnderConstruction | UnitFlags.Carried | UnitFlags.RadarOnly)) != 0
                    || kind == LoopKind.Wake && bp.Movement.Layer == MotionLayer.Sub && (v.Flags & UnitFlags.Surfaced) == 0);
            case UnitList.Commanders: return bp.Has(UnitCategory.Commander);
            case UnitList.Experimentals: return bp.Has(UnitCategory.Experimental);
            case UnitList.IdleEngineers: return IdleEngineer(bp, v);
            case UnitList.IdleFactories:
                return !IdleEngineer(bp, v) && bp.Has(UnitCategory.Factory) && Built(v) && v.QueueCount == 0 && v.WorkProgress < 0 && v.UpgradeBp < 0;
            case UnitList.Ordered: return !(v.OrderCount == 0);
            case UnitList.Structures: return bp.IsStructure;
            case UnitList.Mobiles: return !bp.IsStructure;
            default: throw new ArgumentOutOfRangeException(nameof(list), list, "a new list: write what its loop asked");
        }
    }

    private static bool IdleEngineer(UnitBlueprint bp, in UnitView v) =>
        bp.Has(UnitCategory.Engineer) && !bp.Has(UnitCategory.Commander) && bp.IsMobile && Built(v) && v.OrderCount == 0 && v.WorkMode == BuilderMode.None;

    private static void SameAsTheOldLoops(SimSnapshot cur, SimSnapshot? prev, bool allFull)
    {
        using var table = new PoseTable(Db, null);
        table.Build(cur, prev);
        foreach (var list in Enum.GetValues<UnitList>())
        {
            var old = new List<int>();
            for (int k = 0; k < cur.UnitCount; k++)
                if (Old(list, in cur.Units[k], prev)) old.Add(cur.Units[k].Index);
            Assert.True(old.SequenceEqual(table.Lists[list].ToArray()), $"{list}: {old.Count} units before, {table.Lists[list].Length} now, or another order");
            if (allFull && (list != UnitList.Hit || prev != null)) Assert.True(old.Count > 0, $"{list}: the snapshot has none, nothing is proven");
        }
    }

    /// <summary>The bars of <see cref="HealthBars"/> at every zoom: the old loop asked each unit whether it is selected, hurt or building and
    /// looked its shield up.</summary>
    private static void SameBarsAsTheOldLoop(SimSnapshot cur, SimSnapshot? prev, int seed)
    {
        var rng = new Random(seed);
        var (handles, old) = (new List<UnitHandle>(), new HashSet<long>());
        for (int i = 0; i < 400; i++)
        {
            ref var v = ref cur.Units[rng.Next(cur.UnitCount)];
            handles.Add(new UnitHandle(v.Index, v.Gen + (i % 4 == 0 ? 1 : 0))); // a quarter died: another unit has the slot
        }
        handles.Add(new UnitHandle(cur.SlotToView.Length + 3, 1));
        foreach (var h in handles) old.Add(SelectionBrackets.Key(h.Index, h.Generation));
        var shieldOf = new Dictionary<long, int>();
        for (int i = 0; i < cur.ShieldCount; i++) shieldOf[SelectionBrackets.Key(cur.Shields[i].Unit, cur.Shields[i].Gen)] = i;

        using var table = new PoseTable(Db, null);
        table.Build(cur, prev);
        var (selected, visit) = (new SlotSet(), new SlotSet());
        selected.Add(1_000_000); // Fill forgets what was there
        selected.Fill(cur, handles);
        foreach (var zoom in Enum.GetValues<HealthBars.Zoom>())
            foreach (bool always in new[] { false, true })
            {
                List<int> before = [], now = [];
                for (int k = 0; k < cur.UnitCount; k++)
                {
                    ref var v = ref cur.Units[k];
                    long key = SelectionBrackets.Key(v.Index, v.Gen);
                    bool damaged = v.HealthFrac < 0.999f || shieldOf.TryGetValue(key, out int si) && (!cur.Shields[si].Up || cur.Shields[si].HpFrac < 0.999f);
                    Assert.Equal(old.Contains(key), selected.Contains(v.Index));
                    if (zoom != HealthBars.Zoom.Icon && (always || old.Contains(key) || zoom == HealthBars.Zoom.Close && (damaged || !Built(v)))) before.Add(v.Index);
                }
                HealthBars.Candidates(visit, table.Lists, cur, selected, zoom, always);
                for (int s = visit.Next(0); s >= 0; s = visit.Next(s + 1)) now.Add(s);
                Assert.True(before.SequenceEqual(now), $"{zoom}, always {always}: {before.Count} bars before, {now.Count} now, or another order");
                Assert.Equal(zoom == HealthBars.Zoom.Icon, before.Count == 0);
            }
    }

    /// <summary>Every blueprint, thirty times, each time with other values in the fields that the loops read.</summary>
    private static SimSnapshot Everything(int seed)
    {
        int n = Db.Count * 30;
        var rng = new Random(seed);
        var s = new SimSnapshot { Tick = seed, SlotToView = new int[n * 2], Units = new UnitView[n], Weapons = new WeaponView[n * UnitStore.MaxWeapons], UnitCount = n, Shields = new ShieldView[n] };
        Array.Fill(s.SlotToView, -1);
        T One<T>(params T[] of) => of[rng.Next(of.Length)];
        for (int k = 0; k < n; k++)
        {
            int slot = k * 2 + (rng.Next(9) == 0 ? 1 : 0);
            s.Units[k] = new UnitView
            {
                Index = slot, Gen = One(1, 1, 1, 2), Bp = k % Db.Count, Army = rng.Next(4), Pos = new Vector3(rng.Next(100), 1, rng.Next(100)),
                HealthFrac = One(0f, 0.1f, 0.249f, 0.4f, 0.5f, 0.9985f, 0.999f, 1f), BuildFrac = rng.NextSingle(),
                Flags = (UnitFlags)rng.Next(1 << 15) & ~One(UnitFlags.UnderConstruction, UnitFlags.None),
                Status = rng.Next(3) == 0 ? UnitStatus.None : (UnitStatus)rng.Next(32),
                WorkTarget = One(-1, UnitView.WorkOnProp, slot, 0, 7), WorkMode = One(Enum.GetValues<BuilderMode>()), WorkProgress = One(-1f, 0f, 0.5f),
                OrderCount = One(0, 0, 2), QueueCount = One(0, 0, 3), TeleportFrac = One(-1f, 0f, 0.7f), UpgradeBp = One(-1, 0, 5),
            };
            s.SlotToView[slot] = k;
            if (rng.Next(3) == 0) s.Shields[s.ShieldCount++] = new ShieldView { Unit = slot, Gen = s.Units[k].Gen, Up = rng.Next(4) != 0, HpFrac = One(0f, 0.5f, 0.999f, 1f, 1f, 1f) };
        }
        return s;
    }

    [Fact]
    public void EveryStatusIsFoundAsBefore()
    {
        SimSnapshot? prev = null;
        for (int seed = 1; seed <= 3; seed++)
        {
            var cur = Everything(seed);
            SameAsTheOldLoops(cur, prev, allFull: true);
            SameBarsAsTheOldLoop(cur, prev, seed);
            prev = cur;
        }
    }

    [Fact]
    public void ABigFightIsFoundAsBefore()
    {
        var cfg = GameConfig.FromOptions(ClientOptions.Parse(["--scene", "crowd:5k:fight"]));
        var sim = GameSession.CreateSimulation(Db, cfg, out _);
        for (int t = 0; t < 120; t++) sim.Step([]);
        var (a, b) = (new SimSnapshot(), new SimSnapshot());
        SnapshotWriter.Write(sim.World, a);
        for (int t = 0; t < 10; t++) sim.Step([]); // a second of fight between the two: hits enough
        SnapshotWriter.Write(sim.World, b);
        Assert.InRange(b.UnitCount, 3000, 5040);
        SameAsTheOldLoops(b, a, allFull: false);
        SameBarsAsTheOldLoop(b, a, 5);
        using var table = new PoseTable(Db, sim.World.Terrain);
        table.Build(b, a);
        foreach (var list in new[] { UnitList.Burning, UnitList.Hit })
            Assert.True(table.Lists[list].Length > 100, $"{list}: {table.Lists[list].Length} units: not a fight");
    }

    /// <summary>A list is of one snapshot: nothing stays from the one before, however long that one was.</summary>
    [Fact]
    public void AListIsWrittenAgainAtEveryTick()
    {
        using var table = new PoseTable(Db, null);
        table.Build(Everything(1), null);
        var small = Everything(2);
        for (int k = 40; k < small.UnitCount; k++) small.SlotToView[small.Units[k].Index] = -1;
        small.UnitCount = 40;
        table.Build(small, null);
        int icons = 0;
        for (var layer = UnitList.IconStructures; layer <= UnitList.IconCommand; layer++) icons += table.Lists[layer].Length;
        Assert.Equal(40, icons);
        foreach (int slot in table.Lists[UnitList.Status]) Assert.Equal(slot, small.At(slot).Index);
    }
}
