using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Testing;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(A14) The roster check (architecture/testing.md "Roster check"): a few drills; the whole roster and the
/// battle run in the bench (<c>roster</c>).</summary>
public class RosterCheckTests
{
    private static BlueprintDb Fresh() => BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    /// <summary>The first buildable, armed unit of a kind (picked from the data, no unit id).</summary>
    private static int First(BlueprintDb db, MotionLayer layer) => RosterCheck.List(db).First(b =>
        !db[b].IsStructure && db[b].Movement.Layer == layer && db[b].Weapons.Any(w => w.Damage > 0));

    private static int Turret(BlueprintDb db) =>
        RosterCheck.List(db).First(b => db[b].IsStructure && db[b].Weapons.Any(w => w.Damage > 0));

    [Fact]
    public void UnitsOfDifferentKindsPassAndTwoRunsAgree()
    {
        var db = TestWorld.Db;
        int[] list = [First(db, MotionLayer.Land), First(db, MotionLayer.Water), First(db, MotionLayer.Air), Turret(db)];
        var first = RosterCheck.RunAll(db, list);
        Assert.All(first, r => Assert.True(r.Step == null, $"{r.Id} {r.Step}: {r.Detail}"));
        Assert.Equal(first, RosterCheck.RunAll(db, list));
    }

    [Fact]
    public void HarmlessAndMotionlessUnitsAreNamedWithTheirStep()
    {
        var db = Fresh();
        int harmless = First(db, MotionLayer.Land);
        foreach (var w in db[harmless].Weapons) w.Damage = 0;
        int stuck = First(db, MotionLayer.Water);
        db[stuck].Movement.MaxSpeed = 0;
        var results = RosterCheck.RunAll(db, [harmless, stuck]);
        Assert.Equal((db[harmless].Id, RosterCheck.Shoots), (results[0].Id, results[0].Step));
        Assert.Equal((db[stuck].Id, RosterCheck.Moves), (results[1].Id, results[1].Step));
    }

    [Fact]
    public void GunsOfAUnitWithMissileDefenceAreFiredToo()
    {
        var db = Fresh();
        // the quickest to build of the units that have both
        int both = RosterCheck.List(db).Where(b => db[b].MissileDefense != null && db[b].Weapons.Any(w => w.Damage > 0))
            .MinBy(b => db[b].Economy.BuildTime);
        Assert.Null(RosterCheck.Drill(db, both).Step);
        foreach (var w in db[both].Weapons) w.Damage = 0;
        var result = RosterCheck.Drill(db, both);
        Assert.Equal((db[both].Id, RosterCheck.Shoots), (result.Id, result.Step));
    }

    [Fact]
    public void ListIsEveryBuildableBlueprint()
    {
        var db = TestWorld.Db;
        var sim = GameSetup.CreateSkirmish(db, new SkirmishSettings { MapSize = 128, AiPlayers = [false, false] });
        var totals = new CoverageTotals();
        totals.Add(SimCoverage.Of(sim.World), db);
        var want = totals.Buildable.Values.SelectMany(x => x).Order(StringComparer.Ordinal);
        Assert.Equal(want, RosterCheck.List(db).Select(b => db[b].Id).Order(StringComparer.Ordinal));
    }
}
