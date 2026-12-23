using System.Numerics;
using Rts.Client.Menus;
using Rts.Client.Rendering;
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

    private static bool Old(UnitList list, in UnitView v)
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
            default: throw new ArgumentOutOfRangeException(nameof(list), list, "a new list: write what its loop asked");
        }
    }

    private static void SameAsTheOldLoops(SimSnapshot cur, SimSnapshot? prev, bool allFull)
    {
        using var table = new PoseTable(Db, null);
        table.Build(cur, prev);
        foreach (var list in Enum.GetValues<UnitList>())
        {
            var old = new List<int>();
            for (int k = 0; k < cur.UnitCount; k++)
                if (Old(list, in cur.Units[k])) old.Add(cur.Units[k].Index);
            Assert.True(old.SequenceEqual(table.Lists[list].ToArray()), $"{list}: {old.Count} units before, {table.Lists[list].Length} now, or another order");
            if (allFull) Assert.True(old.Count > 0, $"{list}: the snapshot has none, nothing is proven");
        }
    }

    /// <summary>Every blueprint, thirty times, each time with other values in the fields that the loops read.</summary>
    private static SimSnapshot Everything(int seed)
    {
        int n = Db.Count * 30;
        var rng = new Random(seed);
        var s = new SimSnapshot { Tick = seed, SlotToView = new int[n * 2], Units = new UnitView[n], Weapons = new WeaponView[n * UnitStore.MaxWeapons], UnitCount = n };
        Array.Fill(s.SlotToView, -1);
        T One<T>(params T[] of) => of[rng.Next(of.Length)];
        for (int k = 0; k < n; k++)
        {
            int slot = k * 2 + rng.Next(2);
            s.Units[k] = new UnitView
            {
                Index = slot, Gen = 1, Bp = k % Db.Count, Army = rng.Next(4), Pos = new Vector3(rng.Next(100), 1, rng.Next(100)),
                HealthFrac = One(0f, 0.1f, 0.249f, 0.4f, 0.5f, 0.9985f, 0.999f, 1f), BuildFrac = rng.NextSingle(),
                Flags = (UnitFlags)rng.Next(1 << 15) & ~One(UnitFlags.UnderConstruction, UnitFlags.None),
                Status = rng.Next(3) == 0 ? UnitStatus.None : (UnitStatus)rng.Next(32),
                WorkTarget = One(-1, UnitView.WorkOnProp, slot, 0, 7), WorkMode = One(Enum.GetValues<BuilderMode>()), WorkProgress = One(-1f, 0f, 0.5f),
                OrderCount = One(0, 0, 2), QueueCount = One(0, 0, 3), TeleportFrac = One(-1f, 0f, 0.7f), UpgradeBp = One(-1, 0, 5),
            };
            s.SlotToView[slot] = k;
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
        sim.Step([]);
        SnapshotWriter.Write(sim.World, b);
        Assert.InRange(b.UnitCount, 3000, 5040);
        SameAsTheOldLoops(b, a, allFull: false);
        using var table = new PoseTable(Db, sim.World.Terrain);
        table.Build(b, a);
        Assert.True(table.Lists[UnitList.Burning].Length > 100, $"{table.Lists[UnitList.Burning].Length} units burn: not a fight");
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
