using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.Sandbox;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Persistence;
using Rts.Sim.World;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(Track C, G1b) Test units made from CAD models: the rule of the defaults, <c>test.json</c>, the blueprint in the
/// database, a fight, the saves, the flag. No static switch is touched: every database is built here.</summary>
public class CadTestUnitTests
{
    private static readonly string NoDir = Path.Combine(Path.GetTempPath(), "no-such-cad-folder");

    /// <summary>A box model <paramref name="metres"/> long, half as wide, a third as high, on the ground.</summary>
    private static UnitBlueprint Box(string name, float metres, bool drivers = false, string? dir = null)
    {
        var half = new Vector3(metres / 2, metres / 4, 0);
        var min = -half;
        var max = half with { Z = metres / 3 };
        return CadTestUnits.Make(name, min, max, min, max, dir ?? NoDir, [], drivers, false);
    }

    private static BlueprintDb Db(params UnitBlueprint[] extra) => BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir, extra: extra);

    [Fact]
    public void DefaultsFollowTheSize()
    {
        CadTestValues? was = null;
        foreach (float l in new[] { 0.3f, 1.5f, 2.7f, 7f, 15f, 60f })
        {
            var v = CadTestValues.Default(new Vector3(l / 2, l / 3, l), 1);
            foreach (float x in new[] { v.Health, v.Damage, v.Range, v.Reload, v.Speed, v.TurnRate }) Assert.True(float.IsFinite(x) && x > 0);
            if (was != null)
            {
                Assert.True(v.Health > was.Health && v.Damage > was.Damage && v.Range > was.Range && v.Reload > was.Reload);
                Assert.True(v.Speed < was.Speed && v.TurnRate < was.TurnRate);
            }
            was = v;
        }
        UnitBlueprint small = Box("a", 1), big = Box("b", 68);
        Assert.Equal(CadTestUnits.MinLength, small.Hitboxes[0].Size.Z, 3);          // never too small to see
        Assert.Equal(68 * CadTestUnits.UnitsPerMetre, big.Hitboxes[0].Size.Z, 3);   // else the one scale
        Assert.True(big.MaxHealth > small.MaxHealth && big.Radius <= 3.5f);
    }

    [Fact]
    public void TestJsonOverridesOnlyWhatItNames()
    {
        var box = new Vector3(1, 1, 2);
        var d = CadTestValues.Default(box, 2);
        var v = CadTestValues.Parse("""{ "health": 50, "reload": 0.5, "weapons": 3, }""", "test.json", box, 1);
        Assert.Equal((50f, 0.5f, 3), (v.Health, v.Reload, v.Weapons));
        Assert.Equal((d.Range, d.Speed, d.TurnRate), (v.Range, v.Speed, v.TurnRate));
        Assert.Equal(d.Damage * 2 / 3, v.Damage, 3); // the default fire is shared by the weapons
    }

    [Theory]
    [InlineData("""{ "helth": 5 }""", "helth")]
    [InlineData("""{ "damage": -1 }""", "damage")]
    [InlineData("""{ "range": 1e999 }""", "range")]
    [InlineData("""{ "speed": "fast" }""", "speed")]
    [InlineData("""{ "health": 0 }""", "health")]
    [InlineData("""{ "weapons": 9 }""", "weapons")]
    [InlineData("""{ "weapons": 1.5 }""", "weapons")]
    [InlineData("""{ "speed": 1, "speed": 2 }""", "speed")]
    [InlineData("[]", "JSON")]
    public void TestJsonRefusalsNameFileAndKey(string json, string key)
    {
        var e = Assert.Throws<CadFormatException>(() => CadTestValues.Parse(json, "x/test.json", Vector3.One, 1));
        Assert.Equal("x/test.json", e.FileName);
        Assert.Equal(key, e.Where);
    }

    [Fact]
    public void TheDatabaseTakesTheUnitAndIsUntouchedWithoutIt()
    {
        BlueprintDb plain = Db(), with = Db(Box("due pezzi", 5, drivers: true));
        Assert.Equal(GameInfo.BlueprintHashOf(BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir)), GameInfo.BlueprintHashOf(plain));
        Assert.False(CadTestUnits.In(plain));
        Assert.True(CadTestUnits.In(with));
        Assert.True(with.TryGet("cadtest_due_pezzi", out var bp));
        Assert.Equal(plain.Count + 1, with.Count);
        Assert.Equal("cad:due pezzi", bp.Visual.Shape);
        Assert.Null(with.Factions.Get(bp.Faction)); // no faction, so no role, no army and no AI has it
        Assert.DoesNotContain(with.All, b => b.BuildIndices.Contains(bp.Index)); // nothing builds it
        for (int i = 0; i < plain.Count; i++) // the others are what they were
        {
            Assert.True(with.TryGet(plain[i].Id, out var same));
            Assert.Equal(plain[i].BuildIndices.Select(k => plain[k].Id), same.BuildIndices.Select(k => with[k].Id));
        }
    }

    [Fact]
    public void AModelWithoutDriversAimsWithItsHull()
    {
        Assert.All(Box("a", 5).Weapons, w => Assert.True(w.HullAimed));
        Assert.All(Box("a", 5, drivers: true).Weapons, w => Assert.False(w.HullAimed));
    }

    /// <summary>A model whose origin is not under it (the hip of a leg) is raised to stand on the ground; one drawn above it hovers.</summary>
    [Theory]
    [InlineData(-2.75f, 0)]
    [InlineData(0, 0)]
    [InlineData(0.5f, 0.5f)]
    public void AModelNeverStandsInTheGround(float minZ, float bottom)
    {
        Vector3 lo = new(-1, -2, minZ), hi = new(9, 2, minZ + 3);
        var bp = CadTestUnits.Make("a", lo, hi, lo, hi, NoDir, [[new Vector3(9000, 0, minZ * 1000)]], true, false);
        Assert.Equal(bottom * CadTestUnits.UnitsPerMetre, bp.Hitboxes[0].Offset.Y - bp.Hitboxes[0].Size.Y / 2, 3);
        Assert.Equal(bottom * CadTestUnits.UnitsPerMetre, bp.Weapons[0].Muzzles[0].Y, 3); // a gun at the bottom of the box
    }

    private static Simulation Fight(BlueprintDb db)
    {
        var heights = new float[65 * 65];
        Array.Fill(heights, 10f);
        var terrain = new Terrain(64, 64, heights, 0f, [], [new Vector2(10, 10), new Vector2(54, 54)], 1);
        var armies = new[] { new Army { Index = 0, Team = 0 }, new Army { Index = 1, Team = 1 } };
        var sim = new Simulation(new SimWorld(db, terrain, armies, 7, unitCapacity: 256, projectileCapacity: 1024));
        sim.World.SpawnUnit(db.IndexOf("cadtest_a"), 0, new Vector2(24, 32), 1.5f);
        sim.World.SpawnUnit(db.IndexOf("cadtest_b"), 1, new Vector2(36, 32), 0);
        return sim;
    }

    [Fact]
    public void TwoTestUnitsFightUntilOneDies()
    {
        var sim = Fight(Db(Box("a", 12), Box("b", 5, drivers: true)));
        sim.Step([]); // AliveCount is the count of the last RebuildAlive: 0 until the first step
        Assert.Equal(2, sim.World.Units.AliveCount);
        int t = 1;
        while (sim.World.Units.AliveCount == 2 && t++ < 1200) sim.Step([]);
        Assert.Equal(1, sim.World.Units.AliveCount);
        Assert.InRange(t, 10, 1200);
        float left = sim.World.Units.Health[0]; // the big one won, and was hit
        Assert.True(left > 0 && left < sim.World.Blueprints[sim.World.Units.Bp[0]].MaxHealth);
    }

    [Fact]
    public void ASaveWithATestUnitIsRefusedWithoutItAndNeverReadAsAnotherUnit()
    {
        BlueprintDb plain = Db(), with = Db(Box("a", 12), Box("b", 5));
        var sim = Fight(with);
        for (int i = 0; i < 5; i++) sim.Step([]);
        var e = Assert.Throws<IncompatibleSaveException>(() => WorldState.Restore(WorldState.Capture(sim), plain, sim.World.Terrain));
        Assert.Contains("cadtest_", e.Message);
    }

    [Fact]
    public void ASaveWithoutTestUnitsLoadsWhereTheyExist()
    {
        BlueprintDb plain = Db(), with = Db(Box("a", 12));
        var terrain = Fight(Db(Box("a", 12), Box("b", 5))).World.Terrain;
        var sim = new Simulation(new SimWorld(plain, terrain, [new Army { Index = 0 }], 7, unitCapacity: 256, projectileCapacity: 1024));
        string id = plain.All.Last(b => b.IsMobile && b.Movement.Layer == MotionLayer.Land).Id; // an index the extra unit may shift
        sim.World.SpawnUnit(plain.IndexOf(id), 0, new Vector2(24, 32), 0);
        var back = WorldState.Restore(WorldState.Capture(sim), with, terrain);
        Assert.Equal(id, with[back.World.Units.Bp[back.World.Units.AliveList[0]]].Id);
    }

    [Theory]
    [InlineData("--cad-test", "all")]
    [InlineData("--sandbox", "--setup", "--cad-test", "all")]
    [InlineData("--sandbox", "--load", "x.rtssave", "--cad-test", "all")]
    [InlineData("--sandbox", "--stage", "a", "--cad-test", "all")]
    public void TheFlagNeedsASandboxStartedDirectly(params string[] args) => Assert.Throws<StageError>(() => ClientOptions.Parse(args));

    [Fact]
    public void TheFlagIsTakenBySandboxAndExec()
    {
        Assert.Equal("zampa", ClientOptions.Parse(["--sandbox", "--cad-test", "zampa"]).CadTest);
        Assert.Equal("zampa", ClientOptions.Parse(["--cad-test", "zampa", "--exec", "spawn cadtest_zampa 1"]).CadTest);
        Assert.Null(ClientOptions.Parse(["--sandbox"]).CadTest);
    }

    /// <summary>Exactly, not nearly: a model has the same values listed or loaded, with or without a <c>model.json</c>. The tank has
    /// 53 turned pieces of 148; the box of their turned boxes is 9 % wider than the tank.</summary>
    [Fact]
    public void TheHeaderOfAGlbGivesTheBoxOfItsPieces()
    {
        string file = Path.Combine(CadAsset.Root, "carro_hover", "carro_hover.glb");
        GlbModel boxes = GlbReader.ReadBoxes(file), whole = GlbReader.Read(file);
        Assert.Equal(whole.Pieces.Select(p => (p.Path, p.BoundsCad())), boxes.Pieces.Select(p => (p.Path, p.BoundsCad())));
        Assert.True(boxes.Pieces.Sum(p => p.VertexCount) < whole.Vertices / 10); // points of the boxes, not the vertices
        var (a, b) = whole.BoundsCad();
        var (c, d) = boxes.BoundsCad();
        Assert.Equal((a, b), (c, d));
        CadTestValues of(Vector3 lo, Vector3 hi) => CadTestValues.Default(hi - lo, 1);
        Assert.Equal(of(a, b), of(c, d));
    }
}
