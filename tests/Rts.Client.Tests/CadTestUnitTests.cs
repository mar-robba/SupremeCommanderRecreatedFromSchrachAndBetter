using System.Numerics;
using System.Text.Json.Nodes;
using Rts.Client.Menus;
using Rts.Client.Persistence;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.Sandbox;
using Rts.Sim;
using Rts.Sim.Combat;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Systems;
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
    public void AModelWithoutAYawJointAimsWithItsHull() // (G6) drivers or not: a box has no joints
    {
        foreach (bool drivers in new[] { false, true })
            Assert.All(Box("a", 5, drivers).Weapons, w => Assert.True(w.HullAimed && w.YawMin == 0 && w.YawMax == 0));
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

    /// <summary>A model off centre sideways: the hit box is where the model is drawn, and the shots leave the drawn muzzle. Blueprint hit boxes
    /// and muzzles have opposite X (combat.md "Hitboxes"), which a box symmetric in CAD Y cannot show.</summary>
    [Theory]
    [InlineData(0.6f)]
    [InlineData(2.4f)]
    public void AModelOffCentreIsHitAndShootsWhereItIsDrawn(float heading)
    {
        Vector3 lo = new(-2, 1, 0), hi = new(6, 4, 2), muzzle = new(6, 3.5f, 1.5f); // CAD metres, all on one side
        var bp = CadTestUnits.Make("a", lo, hi, lo, hi, NoDir, [[muzzle * 1000]], true, false);
        float s = CadTestUnits.UnitsPerMetre;
        var pos = new Vector2(30, 20);
        // UnitRenderer.AddUnit on flat ground: model Z = forward, model X = up x forward
        Vector3 fwd = new(MathF.Cos(heading), 0, MathF.Sin(heading)), side = Vector3.Cross(Vector3.UnitY, fwd);
        Vector3 Drawn(Vector3 cad) { var m = CadFrame.PointM(cad, s); return new Vector3(pos.X, 0, pos.Y) + m.X * side + m.Y * Vector3.UnitY + m.Z * fwd; }

        var box = Assert.Single(Hitbox.Compile(bp));
        var (c, sn) = Hitbox.Heading(heading);
        for (int k = 0; k < 8; k++)
        {
            Vector3 Pick(Vector3 a, Vector3 b) => new((k & 1) == 0 ? a.X : b.X, (k & 2) == 0 ? a.Y : b.Y, (k & 4) == 0 ? a.Z : b.Z);
            var local = Hitbox.ToLocal(Drawn(Pick(lo, hi)), pos, 0, c, sn); // every drawn corner is a corner of the box
            Assert.True(Vector3.Distance(local, Vector3.Clamp(local, box.Min, box.Max)) < 1e-3f, $"corner {k} {local} outside {box.Min}..{box.Max}");
        }
        Assert.Equal(CadFrame.PointM(hi - lo, s).Length(), (box.Max - box.Min).Length(), 3); // and the box is no larger
        Assert.True(Vector3.Distance(Drawn(muzzle), WeaponSystem.MuzzleWorld(pos, 0, heading, bp.Weapons[0].Muzzles[0])) < 1e-3f);
    }

    /// <summary>A 10 m mast on a base of 0.4 m: the renderer draws no fit box under 0.1 units, so the whole model is larger than at the
    /// common scale, and hit box and muzzles with it.</summary>
    [Fact]
    public void HitBoxAndMuzzlesHaveTheScaleTheModelIsDrawnAt()
    {
        Vector3 lo = new(-0.2f, -0.2f, 0), hi = new(3, 0.2f, 10), baseHi = new(0.2f, 0.2f, 1);
        var bp = CadTestUnits.Make("mast", lo, hi, lo, baseHi, NoDir, [[new Vector3(3000, 0, 9000)]], true, false);
        float drawn = CadAsset.FitScale(bp.Visual.Size, lo, baseHi);
        Assert.Equal(0.25f, drawn, 4);
        Assert.Equal(10 * drawn, bp.Hitboxes[0].Size.Y, 3);
        Assert.Equal(new Vector3(0, 9, 3) * drawn, bp.Weapons[0].Muzzles[0], (a, b) => Vector3.Distance(a, b) < 1e-3f);
    }

    /// <summary>Folders that differ only in what an id cannot hold.</summary>
    [Theory]
    [InlineData("Zampa", "zampa")]
    [InlineData("a-b", "a_b")]
    public void TwoFoldersWithOneIdAreNamed(string first, string second)
    {
        var e = Assert.Throws<StageError>(() => CadTestUnits.Units([first, second], false, n => Box(n, 5)));
        Assert.Contains($"'{first}'", e.Message);
        Assert.Contains($"--cad-test {second}:", e.Message);
        Assert.DoesNotContain("\n", e.Message);
        var kept = CadTestUnits.Units([first, second, "c"], true, n => Box(n, 5));
        Assert.Equal(["cad:" + first, "cad:c"], kept.Select(b => b.Visual.Shape));
        Assert.True(CadTestUnits.In(Db(kept.ToArray())));
        // a first folder that cannot be used leaves the id free
        kept = CadTestUnits.Units([first, second], true, n => n == first ? throw new CadFormatException(n, "x", "broken") : Box(n, 5));
        Assert.Equal("cad:" + second, Assert.Single(kept).Visual.Shape);
    }

    /// <summary>The test units belong to the game started directly and to its restarts, not to a sandbox of the menu.</summary>
    [Fact]
    public void OnlyTheDirectGameAndItsRestartHaveTheTestUnits()
    {
        BlueprintDb plain = Db(), with = Db(Box("a", 5));
        var direct = GameConfig.FromOptions(ClientOptions.Parse(["--sandbox", "--cad-test", "a"]));
        Assert.Same(with, AppHost.DbFor(direct, plain, with));
        Assert.Same(with, AppHost.DbFor(direct.Clone().Clone(), plain, with)); // AppHost.StartGame restarts a clone
        Assert.Same(plain, AppHost.DbFor(new GameConfig { Sandbox = true }, plain, with));
        Assert.Same(plain, AppHost.DbFor(ClientGameData.From(direct).ToConfig(), plain, with)); // a loaded save
        Assert.Same(plain, AppHost.DbFor(GameConfig.FromOptions(ClientOptions.Parse(["--sandbox"])), plain, null));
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

    /// <summary>With or without drivers, sent behind its back: it turns, gets there and faced where it went.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATestUnitGoesWhereItIsSent(bool drivers)
    {
        var sim = Fight(Db(Box("a", 7, drivers), Box("b", 5)));
        var u = sim.World.Units;
        Vector2 from = u.Pos[0], to = new(12, 14);
        sim.Step([new IssueOrderCommand(0, [new UnitHandle(0, u.Gen[0])], Order.MoveTo(to), false)]);
        float along = -1;
        for (int t = 0; t < 400 && Vector2.Distance(u.Pos[0], to) > 1.5f; t++)
        {
            sim.Step([]);
            if (Vector2.Distance(u.Pos[0], from) > 8) along = Vector2.Dot(new Vector2(MathF.Cos(u.Heading[0]), MathF.Sin(u.Heading[0])), Vector2.Normalize(to - from));
        }
        Assert.True(Vector2.Distance(u.Pos[0], to) <= 1.5f, $"at {u.Pos[0]}");
        Assert.True(along > 0.9f, $"faced {along}");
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

    private static void BothReaders(byte[] glb, Action<GlbModel, GlbModel> check)
    {
        string file = Path.Combine(Path.GetTempPath(), $"rts-boxes-{Guid.NewGuid():N}.glb");
        File.WriteAllBytes(file, glb);
        try { check(GlbReader.Read(file), GlbReader.ReadBoxes(file)); }
        finally { File.Delete(file); }
    }

    /// <summary>A triangle (0,0,0) (1,0,0) (0,1,0) placed by its node; its accessor declares its box, so only a turned piece needs its positions.</summary>
    [Theory]
    [InlineData("straight", 1f, 1f)]
    [InlineData("quarter", 1f, 1f)]
    [InlineData("turned", 1.41421f, 0.70711f)] // 45 degrees; its turned box would be 1.414 both ways
    [InlineData("scaled", 2f, 3f)]
    [InlineData("scaledTurned", 3.53553f, 2.12132f)]
    public void BoxesOfPlacedPieces(string how, float x, float y)
    {
        var glb = SyntheticGlb.Build(j =>
        {
            j["accessors"]![0]!["min"] = new JsonArray(0, 0, 0);
            j["accessors"]![0]!["max"] = new JsonArray(1, 1, 0);
            var node = j["nodes"]![1]!;
            float half = how == "quarter" ? MathF.PI / 4 : MathF.PI / 8;
            if (how is not ("straight" or "scaled")) node["rotation"] = new JsonArray(0, 0, MathF.Sin(half), MathF.Cos(half));
            if (how.StartsWith("scaled")) node["scale"] = new JsonArray(2, 3, 1);
        });
        BothReaders(glb, (whole, boxes) =>
        {
            Assert.Equal(whole.BoundsCad(), boxes.BoundsCad());
            var (lo, hi) = boxes.BoundsCad();
            Assert.Equal((x, y, 0f), (MathF.Round(hi.X - lo.X, 5), MathF.Round(hi.Y - lo.Y, 5), hi.Z - lo.Z));
            Assert.Empty(boxes.Pieces[0].Indices);
        });
    }

    /// <summary>Positions and normals interleaved in one buffer view, 24 bytes a vertex: read with the stride, turned or without a declared box.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(0.4f)]
    public void BoxesOfAStridedBufferView(float half)
    {
        var glb = SyntheticGlb.Build(j =>
        {
            j["bufferViews"]![0]!["byteLength"] = 72;
            j["bufferViews"]![0]!["byteStride"] = 24;
            j["nodes"]![1]!["rotation"] = new JsonArray(0, 0, MathF.Sin(half), MathF.Cos(half));
        });
        // the file's order is P0 P1 P2 N0 N1 N2, so a stride of 24 reads P0, P2, N1
        BothReaders(glb, (whole, boxes) =>
        {
            Assert.Equal([Vector3.Zero, Vector3.UnitY, Vector3.UnitZ], whole.Pieces[0].Positions);
            Assert.Equal(whole.BoundsCad(), boxes.BoundsCad());
        });
    }

    [Theory]
    [InlineData(10)]
    [InlineData(40)]
    [InlineData(-8)]
    public void ATruncatedGlbIsRefusedByName(int keep)
    {
        var glb = SyntheticGlb.Build();
        string file = Path.Combine(Path.GetTempPath(), $"rts-boxes-{Guid.NewGuid():N}.glb");
        File.WriteAllBytes(file, glb[..(keep < 0 ? glb.Length + keep : keep)]);
        try
        {
            var e = Assert.Throws<CadFormatException>(() => GlbReader.ReadBoxes(file));
            Assert.Equal((Path.GetFileName(file), "header"), (e.FileName, e.Where));
        }
        finally { File.Delete(file); }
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
