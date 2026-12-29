using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Sim.Data;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(Track C, G1b) The stage's last step, the simulation (<see cref="StageFight"/>): what it shows is the sim's, it repeats,
/// shots and drawing agree. No static switch is touched; every database is made here.</summary>
public class CadFightTests
{
    private static readonly string NoDir = Path.Combine(Path.GetTempPath(), "no-such-cad-folder");
    private static readonly Matrix4x4 Home = Matrix4x4.CreateRotationY(0.8f) * Matrix4x4.CreateTranslation(3, 0, -5);

    /// <summary>A box model by its corners (CAD frame, metres: x forward, y left, z up), without muzzles and drivers.</summary>
    private sealed record Box(Vector3 Min, Vector3 Max)
    {
        public UnitBlueprint Unit(string dir) => CadTestUnits.Make("box", Min, Max, Min, Max, dir, [], false, false);
        public StageFight Fight(string? dir = null, Func<UnitBlueprint, UnitBlueprint>? target = null, bool full = false, float? bearing = null)
        {
            var unit = Unit(dir ?? NoDir);
            var foe = target?.Invoke(unit) ?? CadTestUnits.TargetOf(unit);
            var db = full ? BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir, extra: [unit, foe]) : null;
            return new StageFight(unit, CadAsset.FitScale(unit.Visual.Size, Min, Max), CadAsset.LiftM(Min.Z), Home, foe, db, bearing);
        }
    }

    private static readonly Box Plain = new(new(-3.5f, -1.5f, 0), new(3.5f, 1.5f, 2));

    private static (StageProgram Program, CadPose Pose, StageHull Hull) Tank()
    {
        var a = CadAsset.Load("carro_hover");
        var pose = new CadPose(a, 1);
        return (new StageProgram(pose, 14.7f, StageFight.For(a, CadAsset.Dir("carro_hover"), alone: true)), pose, new StageHull(a, 1));
    }

    private static IEnumerable<StageFight.Moment> Moments(StageFight f, double dt = 0.1)
    {
        for (int i = 0; i * dt <= f.Seconds; i++) yield return f.At(i * dt, 40);
    }

    private static void Same(StageFight.Moment a, StageFight.Moment b)
    {
        Assert.Equal((a.Model, a.Target, a.Distance), (b.Model, b.Target, b.Distance));
        Assert.Equal(a.Shots, b.Shots);
        Assert.Equal(a.Hits, b.Hits);
        Assert.Equal(a.Signals.Aims.ToArray(), b.Signals.Aims.ToArray());
    }

    private static void InFolder(string? test, Action<string> run)
    {
        string dir = Directory.CreateTempSubdirectory("rts-cad-").FullName;
        try
        {
            if (test != null) File.WriteAllText(Path.Combine(dir, CadTestValues.FileName), test);
            run(dir);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void TheTanksProgramFightsLastRepeatsAndClosesAtRest()
    {
        var (program, pose, hull) = Tank();
        Assert.Equal([StageKind.Simulation, StageKind.Rest], program.Steps[^2..].Select(s => s.Kind));
        var step = program.Steps[^2];
        Assert.Equal(program.FightTick, step.Start * 10, 6);
        Assert.InRange(step.Show, step.Start, step.End);

        StagePlayer p = new(program, pose, hull);
        const double dt = 1 / 30.0;
        int some = (int)(step.Show / dt);
        Matrix4x4[]? then = null;
        (Vector3, Vector3)[] shots = [];
        float health = 0;
        int[] aerials = pose.Asset.Manifest.Drivers.Where(d => d.Rule.Primary.Kind == CadDriverKind.Sway).Select(d => pose.Asset.NodeIndex(d.Joint)).ToArray();
        Assert.NotEmpty(aerials);
        for (int i = 0; i * dt <= program.Duration; i++)
        {
            p.To(i * dt);
            // back at its start in no time: no blow to what swings
            if (i * dt >= program.Steps[^1].Start) foreach (int n in aerials) Assert.Equal(pose.Asset.Nodes[n].Rest, p.Values[n], 0.01f);
            if (i == some) (then, shots, health) = (p.World.ToArray(), p.Shots.ToArray(), p.Fight!.Model.Health);
            Assert.Equal(program.Steps[program.StepAt(i * dt)].Kind == StageKind.Simulation, p.Fight != null);
        }
        foreach (int n in program.Undriven) Assert.Equal(pose.Asset.Nodes[n].Rest, p.Values[n], 3); // a driven one may scan about when idle
        Assert.Equal((0f, 1f, false), (p.Signals.Speed, MathF.Round(p.Signals.Health, 4), p.Signals.Engaged));
        Assert.True(Vector3.Distance(p.Focus, program.Fight!.Home) < 1e-3f); // back where the fight began
        Assert.Empty(p.Shots);

        var q = new StagePlayer(program, pose, hull); // a jump: the window starts again and runs there (CadStage)
        for (int i = 0; i <= some; i++) q.To(i * dt);
        Assert.NotEmpty(shots);
        Assert.Equal(then, q.World);
        Assert.Equal(shots, q.Shots.ToArray());
        Assert.Equal(health, q.Fight!.Model.Health);

        var direct = new StagePlayer(program, pose, hull); // a direct mid-fight jump populates barrel offsets for in-flight shots
        direct.To(some * dt);
        Assert.Equal(shots.Length, direct.Shots.Count);
        foreach (var (expected, actual) in shots.Zip(direct.Shots))
        {
            // the jump samples a held shot's barrel once a tick, the playback at 30 a second: they differ by up to the recoil (0.65 m)
            Assert.True(Vector3.Distance(expected.Item1, actual.Tail) < 0.75f, $"tail mismatch: {expected.Item1} vs {actual.Tail}");
            Assert.True(Vector3.Distance(expected.Item2, actual.Head) < 0.75f, $"head mismatch: {expected.Item2} vs {actual.Head}");
        }
    }

    [Fact]
    public void FlashAndShotTickAlignWithHeldShots()
    {
        var (program, pose, hull) = Tank();
        var p = new StagePlayer(program, pose, hull);
        var step = program.Steps[^2];
        int checkedHeld = 0;
        for (double t = 0; t < step.End; t += 1 / 30.0)
        {
            p.To(t);
            if (p.Fight == null) continue;
            foreach (var s in p.Fight.Shots)
            {
                if (!s.Held || s.Weapon < 0) continue;
                var shot = p.Signals.Aims[s.Weapon].Shot;
                double age = p.Time * 10 - shot.Tick;
                Assert.True(shot.Count > 0, $"weapon {s.Weapon} shot held at t={t:F3} without AimChannel.Shot");
                Assert.True(age is >= -1e-6 and < 1.2, $"weapon {s.Weapon} shot held at t={t:F3} (tick {p.Time * 10:F2}), but Shot.Tick={shot.Tick} (age {age:F2})");
                checkedHeld++;
            }
        }
        Assert.True(checkedHeld > 4, $"expected >4 held ticks, got {checkedHeld}");
    }

    [Fact]
    public void AnyTimeGivesTheSamePictureWhateverWasShownBefore()
    {
        StageFight f = Plain.Fight(), g = Plain.Fight();
        Assert.Equal((f.Seconds, f.Show), (g.Seconds, g.Show));
        var straight = Moments(f, 0.07).ToArray();
        for (int i = straight.Length - 1; i >= 0; i--) Same(straight[i], g.At(i * 0.07, 40)); // backwards
    }

    [Fact]
    public void BothLoseHealthAndTheNumbersWrittenAreTheSims()
    {
        var f = Plain.Fight();
        foreach (var m in Moments(f))
        {
            Assert.Equal(m.Model.MaxHealth - m.Model.Health, m.Target.Dealt, 1f); // nothing mends: what one lost the other dealt
            Assert.Equal(m.Target.MaxHealth - m.Target.Health, m.Model.Dealt, 1f);
            var said = f.Lines(m).Take(2).Select(l => Regex.Matches(l, @"\d+").Select(d => float.Parse(d.Value, CultureInfo.InvariantCulture)).ToArray()).ToArray();
            Assert.Equal([MathF.Round(m.Model.Health), f.Unit.MaxHealth, MathF.Round(m.Model.Dealt)], said[0], (a, b) => MathF.Abs(a - b) <= 1);
            Assert.Equal([MathF.Round(m.Target.Health), f.Target.MaxHealth, MathF.Round(m.Target.Dealt)], said[1], (a, b) => MathF.Abs(a - b) <= 1);
        }
        var end = f.At(f.Seconds, 40);
        Assert.InRange(end.Model.Health / end.Model.MaxHealth, 0.01f, 1 - StageFight.Loss);
        Assert.InRange(end.Target.Health / end.Target.MaxHealth, 0.01f, 1 - StageFight.Loss);
        Assert.Equal(end.Model.Health / end.Model.MaxHealth, end.Signals.Health, 4);
    }

    /// <summary>A hull that turns a degree a second (a large walker), and a gun that does not turn all round: the target is not
    /// put so far round that the phase of fire ends before anything is shot.</summary>
    [Fact]
    public void ASlowHullStillShootsItsTarget() => InFolder("""{ "turnRate": 1 }""", dir =>
    {
        var unit = CadTestUnits.Make("box", Plain.Min, Plain.Max, Plain.Min, Plain.Max, dir, [], false, false, arcs: [(-150, 150)]);
        var f = new StageFight(unit, CadAsset.FitScale(unit.Visual.Size, Plain.Min, Plain.Max), 0, Home);
        Assert.True(f.At(f.Seconds, 40).Model.Dealt > 0);
    });

    [Fact]
    public void TheFullDatabaseGivesTheSameFight()
    {
        StageFight small = Plain.Fight(), full = Plain.Fight(full: true);
        Assert.Equal(2, small.Db.Count);
        Assert.True(full.Db.Count > 50);
        Assert.Equal((small.Seconds, small.Show), (full.Seconds, full.Show));
        foreach (var (a, b) in Moments(small).Zip(Moments(full))) Same(a, b);
    }

    /// <summary>What the target's shots strike is where the model is drawn: its own box, turned, lifted and in metres.</summary>
    [Theory]
    [InlineData(-3.5f, -1.5f, 0f, 3.5f, 1.5f, 2f)]
    [InlineData(-1f, -1f, 0f, 6f, 2f, 2f)] // origin off its centre, behind and to one side
    [InlineData(-0.4f, -0.5f, -2.8f, 0.5f, 0.5f, 0.3f)] // hangs under its origin
    public void AShotStrikesWhatIsDrawn(float x0, float y0, float z0, float x1, float y1, float z1)
    {
        var f = StruckWhereDrawn(new(new(x0, y0, z0), new(x1, y1, z1)), NoDir);
        Assert.True(f.At(f.Seconds, 40).Model.Dealt > 0);
    }

    /// <summary>A model that cannot turn is struck in its side: a hit box with left and right swapped fails one of the two.</summary>
    [Theory]
    [InlineData(-1f, 5f)]
    [InlineData(-5f, 1f)]
    public void AShotFromTheSideStrikesWhatIsDrawn(float right, float left) => InFolder("""{ "turnRate": 0 }""", dir =>
        StruckWhereDrawn(new(new(-3.5f, right, 0), new(3.5f, left, 2)), dir, MathF.PI / 2));

    private static StageFight StruckWhereDrawn(Box box, string dir, float bearing = MathF.PI)
    {
        var f = box.Fight(dir, bearing: bearing);
        Vector3 a = CadFrame.PointMm(box.Min * 1000, 1), b = CadFrame.PointMm(box.Max * 1000, 1), lo = Vector3.Min(a, b), hi = Vector3.Max(a, b);
        float near = 0.25f / f.Scale;
        int struck = 0;
        foreach (var m in Moments(f))
        {
            if (!m.Model.Struck) continue;
            Assert.True(Matrix4x4.Invert(m.Signals.Unit * Matrix4x4.CreateTranslation(0, f.Lift, 0), out var back));
            var at = m.Hits.Select(h => Vector3.Transform(h.At, back)).MinBy(p => Vector3.Distance(p, Vector3.Clamp(p, lo, hi)));
            Assert.True(Vector3.Distance(at, Vector3.Clamp(at, lo, hi)) < near, $"struck at {at}, drawn {lo} .. {hi}");
            struck++;
        }
        Assert.True(struck > 1, $"struck {struck} times in {f.Seconds} s, {f.At(f.Seconds, 40).Distance * f.Scale} u apart, range {f.Unit.Weapons[0].Range}");
        return f;
    }

    [Fact]
    public void AShotLeavesTheDrawnBarrel()
    {
        var (program, pose, hull) = Tank();
        var f = program.Fight!;
        var p = new StagePlayer(program, pose, hull);
        var tips = new List<CadTip>();
        var step = program.Steps[^2];
        int held = 0;
        for (double t = 0; t < step.End; t += 1 / 20.0)
        {
            p.To(t);
            if (p.Fight == null) continue;
            Assert.Equal(p.Fight.Shots.Count, p.Shots.Count);
            tips.Clear();
            program.Muzzles!.Record(p.World, p.Signals.Unit * Matrix4x4.CreateTranslation(0, p.Lift, 0), tips);
            foreach (var (s, drawn) in p.Fight.Shots.Zip(p.Shots))
            {
                Assert.True(Vector3.Distance(drawn.Tail, drawn.Head) <= s.Streak * 1.001f);
                if (!s.Held || s.Weapon < 0) continue;
                Assert.True(tips.Min(m => Vector3.Distance(m.Pos, drawn.Head)) < 1e-3f, $"weapon {s.Weapon} fires from beside its barrel");
                Assert.True(Vector3.Distance(s.Start, drawn.Head) < 0.25f * 14.7f, $"weapon {s.Weapon}: the sim's muzzle is {Vector3.Distance(s.Start, drawn.Head)} m from the drawn one");
                held++;
            }
        }
        Assert.True(held > 4 && f.At(f.Seconds, 0).Model.Dealt > 0);
    }

    /// <summary>(G6) The target stands behind where the model halts.</summary>
    [Fact]
    public void TheFightStartsWithTheTargetBehind()
    {
        var f = Plain.Fight();
        var m = f.At(0, 40);
        var fwd = new Vector3(MathF.Cos(f.Heading), 0, MathF.Sin(f.Heading));
        Assert.True(Vector3.Dot(Vector3.Normalize(m.Target.Pos - m.Model.Pos), fwd) < -0.99f);
    }

    /// <summary>Also a target that cannot reach the model: it must not walk to it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheTargetStaysWhereItIs(bool shortRange)
    {
        var f = Plain.Fight(target: u =>
        {
            var t = CadTestUnits.TargetOf(u);
            if (shortRange) t.Weapons[0].Range = 0.5f;
            return t;
        });
        var at = f.At(0, 40).Target.Pos;
        Assert.All(Moments(f), m => Assert.True(Vector3.Distance(at, m.Target.Pos) < 1e-3f));
        Assert.Equal(!shortRange, f.At(f.Seconds, 40).Target.Dealt > 0);
    }

    [Fact]
    public void ATargetThatDiesIsReplacedAndShootsBack() => InFolder("""{ "damage": 1e6 }""", dir =>
    {
        var f = Plain.Fight(dir);
        var all = Moments(f).ToArray();
        int dead = Array.FindIndex(all, m => m.Target.Health <= 0), again = Array.FindIndex(all, dead + 1, m => m.Target.Health > 0);
        Assert.True(dead > 0);
        Assert.InRange(again - dead, 8, 12);
        Assert.Equal(all[0].Target.Pos, all[again].Target.Pos);
        Assert.True(all[^1].Model.Dealt >= f.Target.MaxHealth);
        Assert.All(all, m => Assert.True(float.IsFinite(m.Distance + m.Model.Health + m.Target.Pos.X)));
    });

    /// <summary>What a <c>test.json</c> may ask at its edges: a model that dies, one without weapons, one that stands still.</summary>
    [Theory]
    [InlineData("""{ "health": 1 }""", true, true, true)]
    [InlineData("""{ "weapons": 0 }""", false, false, true)]
    [InlineData("""{ "speed": 0 }""", false, true, false)]
    public void TheEdgesOfTestJson(string json, bool dies, bool shoots, bool drives) => InFolder(json, dir =>
    {
        var f = Plain.Fight(dir);
        var all = Moments(f).ToArray();
        Assert.Equal(dies, all[^1].Model.Health <= 0);
        Assert.Equal(dies, !all[^1].Signals.Alive);
        Assert.Equal(shoots, all[^1].Model.Dealt > 0);
        Assert.Equal(drives, Vector3.Distance(all[0].Model.Pos, all[^1].Model.Pos) > 0.1f);
        Assert.True(all[^1].Target.Dealt > 0);
        Assert.All(all, m => Assert.True(float.IsFinite(m.Distance + m.Model.Health + m.Signals.Speed + m.Signals.Unit.M41)));
    });

    [Fact]
    public void AModelAmongSeveralMakesNoWorld()
    {
        var a = CadAsset.Load("carro_hover");
        Assert.Null(StageFight.For(a, CadAsset.Dir("carro_hover"), alone: false));
        var program = new StageProgram(new CadPose(a, 1), 14.7f, null);
        Assert.Null(program.Fight);
        Assert.Null(program.Muzzles);
        Assert.DoesNotContain(program.Steps, s => s.Kind == StageKind.Simulation);
    }

    /// <summary>A glb in millimetres, say: its map would take gigabytes. The stage says why and keeps the other steps.</summary>
    [Fact]
    public void AModelTooLargeForTheGroundIsRefused()
    {
        var e = Assert.Throws<InvalidDataException>(() => new Box(Plain.Min * 1000, Plain.Max * 1000).Fight());
        Assert.Contains("7000 m", e.Message);
    }

    [Fact]
    public void AWrongTestJsonIsOneLineAndStopsTheStage() => InFolder("""{ "helth": 5 }""", dir =>
    {
        var e = Assert.Throws<StageError>(() => StageFight.Of(CadAsset.Load("carro_hover"), dir, Home));
        Assert.Contains("helth", e.Message);
        Assert.DoesNotContain('\n', e.Message);
    });
}
