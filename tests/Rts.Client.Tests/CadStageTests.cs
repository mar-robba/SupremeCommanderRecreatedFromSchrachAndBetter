using Rts.Platform;
using System.Numerics;
using Rts.Client.Rendering.Cad;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(Track C, G1) The choreography, the joint parade and the headless half of the stage.</summary>
public class CadStageTests
{
    private const double Dt = 1 / 60.0;

    private static CadAsset Tank()
    {
        Assert.True(CadAsset.TryGet("carro_hover", out var a, out string error), error);
        return a!;
    }

    private static CadNode Joint(string name, float min, float rest, float max, int parent = 0, CadJointKind kind = CadJointKind.Rotation) =>
        new() { Name = name, Parent = parent, Kind = kind, Axis = Vector3.UnitZ, Min = min, Rest = rest, Max = max };

    /// <summary>A model without a manifest and without pieces, from its joints alone.</summary>
    private static CadAsset Bare(params CadNode[] joints) => new() { Name = "bare", Glb = new GlbModel(), Sheet = new KinematicSheet(), Nodes = [new CadNode(), .. joints] };

    // ------------------------------------------------------------------ choreography

    [Theory]
    [InlineData(0.6f)]
    [InlineData(12f)]
    [InlineData(68f)]
    public void ChoreographyNeverJumps(float length)
    {
        var c = new Choreography(length, 2);
        float shortest = (float)c.Phases.Min(p => p.Length);
        float accel = c.TopSpeed * 1.9f / shortest; // the steepest slope of the ramp
        var a = c.At(0);
        float yawRate = 0, pitchRate = 0;
        for (int i = 1; i * Dt <= c.Duration; i++)
        {
            var b = c.At(i * Dt);
            var move = new Vector2(b.Unit.M41 - a.Unit.M41, b.Unit.M43 - a.Unit.M43);
            Assert.True(MathF.Abs(b.Speed - a.Speed) <= accel * Dt * 1.01, $"speed at {i * Dt}");
            Assert.InRange(move.Length() / (float)Dt, MathF.Min(a.Speed, b.Speed) * 0.98f - 0.01f, MathF.Max(a.Speed, b.Speed) * 1.02f + 0.01f);
            float turned = MathF.IEEERemainder(Heading(b) - Heading(a), 2 * MathF.PI);
            Assert.InRange(turned / (float)Dt, MathF.Min(a.Turn, b.Turn) - 0.04f, MathF.Max(a.Turn, b.Turn) + 0.04f); // the turn rate it tells is the one it makes
            float yaw = (b.Aims[0].Yaw - a.Aims[0].Yaw) / (float)Dt, pitch = (b.Aims[0].Pitch - a.Aims[0].Pitch) / (float)Dt;
            Assert.True(MathF.Abs(yaw - yawRate) < 0.6f && MathF.Abs(pitch - pitchRate) < 0.3f, $"aim rate at {i * Dt}: {yaw - yawRate}, {pitch - pitchRate}");
            Assert.True(MathF.Abs(b.Health - a.Health) < 0.05f);
            Assert.True(Vector3.Distance(Up(a), Up(b)) < 0.02f, $"tilt at {i * Dt}");
            (a, yawRate, pitchRate) = (b, yaw, pitch);
        }

        static float Heading(in MotionSignals s) => MathF.Atan2(s.Unit.M33, s.Unit.M31);
        static Vector3 Up(in MotionSignals s) => new(s.Unit.M21, s.Unit.M22, s.Unit.M23);
    }

    [Fact]
    public void ChoreographyStartsAndEndsAtRestAndRepeats()
    {
        var c = new Choreography(12, 3);
        var again = new Choreography(12, 3);
        Assert.Equal(Matrix4x4.Identity, Round(c.At(0).Unit));
        foreach (double t in new[] { 0, c.Duration, c.Duration + 5 })
        {
            var s = c.At(t);
            Assert.Equal((0f, 0f, 0f, 1f, true, false), (s.Speed, s.SpeedShare, s.Turn, MathF.Round(s.Health, 5), s.Alive, s.Engaged));
            Assert.Equal(0, s.Aims[1].Pitch, 5);
            Assert.Equal(1, s.Unit.M22, 5);
        }
        Assert.Equal(1, c.At(c.Phases[Choreography.Cruise].Show).SpeedShare, 5);
        Assert.Equal(Choreography.HealthLeft, c.At(c.Phases[Choreography.Damage].End).Health, 3);
        for (double t = 0; t < c.Duration; t += 0.37) Assert.True(Same(c.At(t), again.At(t)));

        static Matrix4x4 Round(Matrix4x4 m) => m with { M11 = MathF.Round(m.M11, 5), M13 = MathF.Round(m.M13, 5) + 0f, M31 = MathF.Round(m.M31, 5) + 0f, M33 = MathF.Round(m.M33, 5) };
        static bool Same(in MotionSignals a, in MotionSignals b) => a.Unit == b.Unit && a.Speed == b.Speed && a.Turn == b.Turn && a.Health == b.Health && a.Aims.SequenceEqual(b.Aims);
    }

    [Fact]
    public void ChoreographyLooksWhereItSaysAndShootsOnTicks()
    {
        var c = new Choreography(12, 2);
        AimChannel Look(int phase) => c.At(c.Phases[phase].Show).Aims[0];
        // facing +z, the model's left is +x: a smaller yaw
        Assert.Equal(new Vector2(MathF.Sin(MathF.PI / 3), 0.5f), Flat(Look(Choreography.Left).Yaw), Near);
        Assert.Equal(new Vector2(-MathF.Sin(MathF.PI / 3), 0.5f), Flat(Look(Choreography.Right).Yaw), Near);
        Assert.True(Look(Choreography.Up).Pitch > 0.3f && Look(Choreography.Down).Pitch < -0.1f);
        for (int w = 0; w < 2; w++)
        {
            var shots = new HashSet<CadShot>();
            for (double t = 0; t < c.Duration; t += 0.01)
                if (c.At(t).Aims[w].Shot is { Count: > 0 } s) { shots.Add(s); Assert.True(s.Tick <= t * 10 + 1e-3); }
            Assert.Equal(Choreography.Shots, shots.Count);
            Assert.Equal([0, 1, 2, 3], shots.Select(s => s.First).Order());
            Assert.All(shots, s => Assert.InRange(s.Tick / 10.0, c.Phases[Choreography.Burst].Start, c.Phases[Choreography.Burst].End));
        }

        static Vector2 Flat(float yaw) => new(MathF.Cos(yaw), MathF.Sin(yaw));
        static bool Near(Vector2 a, Vector2 b) => Vector2.Distance(a, b) < 1e-3f;
    }

    [Fact]
    public void ChoreographyScalesWithTheModel()
    {
        Choreography small = new(1, 1), tank = new(12, 1), big = new(68, 1);
        Assert.Equal(0.4 * Math.Sqrt(9.81 * 12), tank.TopSpeed, 3);
        Assert.Equal(1.6, tank.Phases[Choreography.Start].Length, 6);
        Assert.Equal(1.6 * 0.7, small.Phases[Choreography.Start].Length, 6);
        Assert.Equal(1.6 * 1.5, big.Phases[Choreography.Start].Length, 6);
        Assert.InRange(tank.Duration, 18, 26);
        Assert.All(new[] { small, tank, big }, c => Assert.True(c.Phases[^1].Length > CadMotion.HatchAfter + CadMotion.HatchSpread));
    }

    // ------------------------------------------------------------------ parade

    [Theory]
    [InlineData("v3/zampa_sx/femore", "v7/zampa_dx/femore", true)]
    [InlineData("spina/4/beccheggio", "spina/11/beccheggio", true)]
    [InlineData("carrello_ant_sx/cingolo_dx/rullo_inf_1", "carrello_pos_dx/cingolo_sx/rullo_sup_0", true)]
    [InlineData("torretta/brandeggio", "remota_sinistra/brandeggio", false)]
    [InlineData("v3/zampa_sx/femore", "v3/zampa_sx/coxa", false)]
    public void CopiesGoTogether(string a, string b, bool together) => Assert.Equal(together, JointParade.Key(a) == JointParade.Key(b));

    [Fact]
    public void ManyCopiesAreFewGroups()
    {
        string[] parts = ["coxa", "femore", "ginocchio", "caviglia"];
        var joints = (from v in Enumerable.Range(0, 20) from side in new[] { "sx", "dx" } from part in parts select Joint($"v{v}/zampa_{side}/{part}", -40, 0, 60)).ToArray();
        var a = Bare(joints);
        var groups = JointParade.Groups(a, _ => true);
        Assert.Equal(4, groups.Length);
        Assert.All(groups, g => Assert.Equal(40, g.Nodes.Length));
        Assert.True(groups.Sum(g => g.Seconds) < 30);
        Assert.Equal(Enumerable.Range(1, joints.Length), groups.SelectMany(g => g.Nodes).Order());
    }

    [Fact]
    public void ParadeStaysInsideTheLimitsAndEndsAtRest()
    {
        CadNode[] joints =
        [
            Joint("a", -40, 0, 60), Joint("b", 0, 0, 90), Joint("c", -90, 0, 0), Joint("d", -180, 0, 180), Joint("e", 0, 0, 360),
            Joint("f", 0, 0, 480, kind: CadJointKind.Translation), Joint("g", 10, 35, 40), Joint("fixed", 5, 5, 5),
        ];
        var a = Bare(joints);
        var groups = JointParade.Groups(a, _ => true);
        Assert.Equal(7, groups.Length); // the one that cannot move has no turn
        foreach (var g in groups)
        {
            var n = a.Nodes[g.Nodes[0]];
            float last = n.Rest, rate = 0, lo = n.Rest, hi = n.Rest, range = n.Max - n.Min;
            for (int i = 0; i <= 600; i++)
            {
                float v = JointParade.Value(n, i / 600.0), r = v - last;
                Assert.InRange(v, n.Min, n.Max);
                Assert.True(MathF.Abs(r - rate) < range * 0.002f, $"{n.Name} at {i}: {r - rate}");
                (last, rate, lo, hi) = (v, r, MathF.Min(lo, v), MathF.Max(hi, v));
                Assert.InRange(JointParade.Together(n, i / 600.0), n.Min, n.Max);
            }
            Assert.Equal((n.Rest, n.Rest, n.Rest), (JointParade.Value(n, 0), JointParade.Value(n, 1), JointParade.Together(n, 1)));
            Assert.True(lo <= n.Min + range * 0.01f && hi >= n.Max - range * 0.01f, $"{n.Name}: {lo}..{hi}");
            float shown = MathF.Abs(JointParade.Value(n, g.Show / g.Seconds) - n.Rest);
            Assert.True(shown >= MathF.Min(range / 2, 85), $"{n.Name}: its tile shows it {shown} from rest");
        }
    }

    // ------------------------------------------------------------------ program and player

    [Fact]
    public void StageMovesTheTankThroughItsDriversAndEveryOtherJointByTheParade()
    {
        var a = Tank();
        var pose = new CadPose(a, 1);
        var hull = new StageHull(a, 1);
        var program = new StageProgram(pose, 14.7f);
        Assert.NotNull(program.Script);
        Assert.Equal(program.Script!.Phases.Length, program.Steps.Count(s => s.Kind == StageKind.Choreography));
        Assert.Equal(a.Sheet.Clips.Length, program.Steps.Count(s => s.Kind == StageKind.Clip));
        Assert.All(program.Steps, s => Assert.InRange(s.Show, s.Start, s.End));
        Assert.All(program.Undriven, n => Assert.DoesNotContain(a.Manifest.Drivers, d => a.NodeIndex(d.Joint) == n));

        StagePlayer p = new(program, pose, hull), q = new(program, pose, hull);
        var least = a.Nodes.Select(n => n.Rest).ToArray();
        var most = least.ToArray();
        for (int i = 0; i / 30.0 <= program.Duration; i++)
        {
            p.To(i / 30.0);
            q.To(i / 30.0);
            Assert.Equal(p.World, q.World);
            Assert.True(p.Bounds().Min.Y > -1e-3f, $"under the ground at {i / 30.0}");
            for (int n = 1; n < a.Nodes.Length; n++)
            {
                Assert.InRange(p.Values[n], a.Nodes[n].Min - 1e-3f, a.Nodes[n].Max + 1e-3f);
                (least[n], most[n]) = (MathF.Min(least[n], p.Values[n]), MathF.Max(most[n], p.Values[n]));
            }
        }
        for (int n = 1; n < a.Nodes.Length; n++)
            Assert.True(most[n] > least[n] || a.Nodes[n].Max <= a.Nodes[n].Min || a.Manifest.Drivers.Any(d => a.NodeIndex(d.Joint) == n && d.Rule.Primary.Kind is CadDriverKind.Rest or CadDriverKind.Fixed), $"{a.Nodes[n].Name} never moves");
        foreach (int n in program.Undriven) Assert.Equal(a.Nodes[n].Rest, p.Values[n], 3);
    }

    [Fact]
    public void ModelWithoutDriversRestsThenParades()
    {
        var pose = new CadPose(Bare(Joint("coxa", -30, 0, 30), Joint("femore", -60, 0, 20, 1)), 1);
        var program = new StageProgram(pose, 3);
        Assert.Null(program.Script);
        Assert.Equal([StageKind.Rest, StageKind.Joints, StageKind.Joints, StageKind.Together, StageKind.Rest], program.Steps.Select(s => s.Kind));
        Assert.Equal(StageKind.Together, program.Steps[program.Best].Kind);
    }

    [Theory]
    [InlineData(-2.75f, 0.31f, 2.75f)] // hangs from its origin: stood up
    [InlineData(0.5f, 6f, 0f)] // hovers: keeps its gap
    [InlineData(-0.01f, 6f, 0f)]
    [InlineData(4f, 5f, -4f)] // far above the ground: brought down
    public void ModelStandsOnTheGround(float low, float high, float lift) =>
        Assert.Equal(lift, StagePlayer.Stand((new Vector3(-0.4f, low, -0.3f), new Vector3(0.4f, high, 0.3f))));

    [Theory]
    [InlineData(0.6f)]
    [InlineData(68f)]
    public void CameraFillsThePictureWithAnySize(float length)
    {
        Vector3 lo = new(-length * 0.2f, 0, -length * 0.5f), hi = new(length * 0.2f, length * 0.3f, length * 0.5f);
        var vp = StageCamera.Fit(lo, hi, StageCamera.Toward(), 4 / 3f).ViewProjection;
        float widest = 0;
        for (int c = 0; c < 8; c++)
        {
            var p = Vector4.Transform(new Vector4((c & 1) == 0 ? lo.X : hi.X, (c & 2) == 0 ? lo.Y : hi.Y, (c & 4) == 0 ? lo.Z : hi.Z, 1), vp);
            Assert.InRange(p.Z / p.W, -1, 1);
            widest = MathF.Max(widest, MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y)) / p.W);
        }
        Assert.Equal(StageCamera.Margin, widest, 3);
        Assert.InRange(StageCamera.GridStep(length), length / 12, length / 3);
    }

    [Fact]
    public void StageFindsNamesAndFoldersAndRefusesTheRest()
    {
        string root = CadAsset.Root, tank = Path.Combine(root, "carro_hover");
        Assert.Contains(("carro_hover", tank), CadStage.Find("all", root, null));
        Assert.Equal([("carro_hover", tank)], CadStage.Find("carro_hover", root, null));
        Assert.Equal([("carro_hover", Path.GetFullPath(tank))], CadStage.Find(tank + "/", root, null));
        Assert.Contains("carro_hover", Assert.Throws<StageError>(() => CadStage.Find("nothing", root, null)).Message);
        Assert.Throws<StageError>(() => CadStage.Find(" , ", root, null));
        Assert.Contains("out put.mp4", CadStage.VideoArguments("out put.mp4", 30, 1280, 720)); // one argument, no shell
    }

    /// <summary>Without --stage these started a normal game and were ignored; the default value given by hand counts too.</summary>
    [Theory]
    [InlineData("--stage-video", "a.mp4")]
    [InlineData("--stage-fps", "30")]
    [InlineData("--stage-fps", "24", "--demo")]
    [InlineData("--stage", "zampa", "--stage-fps", "0")]
    [InlineData("--stage", "zampa", "--stage-fps", "241")]
    [InlineData("--stage", "zampa", "--stage-fps", "many")]
    public void StageOptionsThatMakeNoSenseAreRefused(params string[] args) => Assert.Throws<StageError>(() => ClientOptions.Parse(args));

    [Fact]
    public void StageOptionsAreRead()
    {
        var o = ClientOptions.Parse(["--stage-fps", "24", "--stage-video", "a.mp4", "--stage", "zampa"]); // any order
        Assert.Equal(("zampa", 24, Path.GetFullPath("a.mp4")), (o.Stage, o.StageFps, o.StageVideo));
        Assert.Null(ClientOptions.Parse(["--stage", "zampa"]).StageFps);
    }

    [Fact]
    public void OnlyFilesThatFailAreErrorsOfTheUser()
    {
        Assert.True(CadStage.IsFileError(new CadFormatException("a.glb", "header", "short")));
        Assert.True(CadStage.IsFileError(new FileNotFoundException()));
        Assert.True(CadStage.IsFileError(new UnauthorizedAccessException()));
        Assert.False(CadStage.IsFileError(new ArgumentException()));
        Assert.False(CadStage.IsFileError(new NullReferenceException()));
        Assert.False(CadStage.IsFileError(new InvalidOperationException()));
    }

    [Theory]
    [InlineData("+++", 1, 1, 1, "1")]
    [InlineData("+-+", 1, 1, 2, "12")]
    [InlineData("+-+", 1, -1, 0, "10")]
    [InlineData("+--", 1, 1, 0, "120")]   // round the end
    [InlineData("--+", 1, -1, 2, "102")]  // round the start
    [InlineData("---", 2, 1, -1, "201")]  // each tried once
    [InlineData("-", 0, 1, -1, "0")]
    public void WindowGoesOnToTheNextModelThatLoads(string loads, int at, int go, int expected, string tried)
    {
        string seen = "";
        Assert.Equal(expected, CadStage.FirstThatLoads(at, go, loads.Length, k => { seen += k; return loads[k] == '+'; }));
        Assert.Equal(tried, seen);
    }

    /// <summary>The flash ball (raylib's GenMeshSphere) has no index buffer: drawn as an indexed mesh it crashed the driver at the first shot.</summary>
    [Fact]
    public void MeshWithoutIndicesIsNotDrawnAsIndexed()
    {
        var mesh = new Raylib_cs.Mesh(3, 1);
        Assert.False(new Rts.Client.Rendering.InstancedMesh(mesh).Indexed);
        mesh.AllocIndices();
        Assert.True(new Rts.Client.Rendering.InstancedMesh(mesh).Indexed);
    }
}
