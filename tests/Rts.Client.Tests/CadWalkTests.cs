using System.Numerics;
using Rts.Client.Rendering.Cad;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(Track C, G3) The gait's place in the animator and on the stage, on synthetic walkers.</summary>
public class CadWalkTests
{
    private const double TickStep = 1 / 3.0; // 30 pictures a second

    private static CadAsset Walking(int legs = 4) => LegTestModels.CreateAsset($"walk_{legs}", legs, 4, withSpine: false, explicitManifest: true);

    /// <summary>One unit walking forward along +z, frame by frame.</summary>
    private sealed class Run
    {
        public readonly CadAsset Asset;
        public readonly CadPose Pose;
        public readonly CadAnimator Animator = new();
        public readonly Matrix4x4[] World;
        public double Tick;
        public float Z;

        public Run(CadAsset a)
        {
            Asset = a;
            Pose = new CadPose(a, 1);
            World = new Matrix4x4[a.Nodes.Length];
        }

        public CadUnitState Draw(int gen = 1)
        {
            Animator.BeginFrame(Tick);
            return Animator.Animate(Pose, 0, gen, MotionSignals.Still(Matrix4x4.CreateTranslation(0, 0, Z)), World);
        }

        public CadUnitState Walk(int frames)
        {
            var s = Draw();
            for (int i = 0; i < frames; i++)
            {
                Tick += TickStep;
                Z += 0.5f * Pose.Locomotion!.MaxWalkSpeed / 30;
                s = Draw();
            }
            return s;
        }

        public float Asked(CadUnitState s, int leg, int joint) => s.Walk!.LegQSpan(leg)[joint];
        public int Node(int leg, int joint) => Pose.Locomotion!.Legs[leg].Nodes[joint];
    }

    [Fact]
    public void LayersAreDriverThenRigThenRestWithClipsAndHeldValuesOnTop()
    {
        var a = Walking();
        var legs = new CadPose(a, 1).Locomotion!.Legs;
        string Name(int leg, int joint) => a.Nodes[legs[leg].Nodes[joint]].Name;
        float Value(int leg, int joint, float over) => a.Nodes[legs[leg].Nodes[joint]].Rest + over;
        a.Manifest.Drivers.Add((Name(0, 1), new CadDriverRule(new CadDriver(CadDriverKind.Fixed, A: Value(0, 1, 10)), null)));
        a.Manifest.Drivers.Add((Name(0, 2), new CadDriverRule(new CadDriver(CadDriverKind.Fixed, A: Value(0, 2, 10)), null)));
        a.Sheet.Clips = [new CadClipDef { Name = "c", Duration = 1, Cyclic = true, Tracks = [(Name(0, 2), [new CadKey(0, Value(0, 2, 5), CadInterp.Linear)])] }];
        var run = new Run(a);
        run.Animator.Forced = new CadClipRequest("c");
        run.Animator.Held = [(Name(0, 3), Value(0, 3, 7))];
        var s = run.Walk(90);

        Assert.Equal(Value(0, 1, 10), s.Values[run.Node(0, 1)], 4); // driver over rig
        Assert.Equal(Value(0, 2, 5), s.Values[run.Node(0, 2)], 4);  // clip over driver
        Assert.Equal(Value(0, 3, 7), s.Values[run.Node(0, 3)], 4);  // held over rig
        float away = 0;
        for (int leg = 1; leg < legs.Length; leg++)
            for (int j = 0; j < legs[leg].Nodes.Length; j++)
            {
                Assert.Equal(run.Asked(s, leg, j), s.Values[run.Node(leg, j)], 4); // rig over rest
                away = MathF.Max(away, MathF.Abs(s.Values[run.Node(leg, j)] - a.Nodes[run.Node(leg, j)].Rest));
            }
        Assert.True(away > 1, $"the legs stayed at rest ({away})");
        var check = new Matrix4x4[a.Nodes.Length];
        run.Pose.Compute(s.Values, check);
        Assert.Equal(check, run.World); // parents before children
    }

    [Fact]
    public void TheWalkStateGoesWithTheUnitStopsInAPauseAndStartsAgainAfterASnap()
    {
        var run = new Run(Walking());
        var rig = run.Pose.Locomotion!;
        var s = run.Walk(70);
        var walk = s.Walk!;
        Assert.True(walk.Cycle != rig.StartCycle);

        var values = (float[])s.Values.Clone();
        float cycle = walk.Cycle;
        for (int i = 0; i < 20; i++) run.Draw(); // paused: the same tick, the same place
        Assert.Equal(values, s.Values);
        Assert.Equal(cycle, walk.Cycle);

        run.Tick += CadAnimator.JumpTicks + 1; // a seek
        run.Draw();
        Assert.Same(walk, s.Walk);
        Assert.Equal(rig.StartCycle, walk.Cycle);
        Assert.All(walk.Legs, l => Assert.False(l.Swinging));

        run.Tick += CadAnimator.PruneTicks * 2;
        run.Animator.BeginFrame(run.Tick);
        Assert.Null(run.Animator.StateOf(0, 1));
        Assert.NotSame(walk, run.Draw().Walk);
    }

    [Fact]
    public void TheGroundMovesTheFeet()
    {
        var flat = new Run(Walking());
        var raised = new Run(Walking());
        raised.Animator.Ground = (_, _) => 0.1f;
        var a = flat.Draw();
        var b = raised.Draw();
        Assert.Contains(Enumerable.Range(0, a.Values.Length), n => MathF.Abs(a.Values[n] - b.Values[n]) > 0.5f);
    }

    [Fact]
    public void NoAllocationAfterTheFirstFrames()
    {
        var run = new Run(Walking(6));
        run.Walk(60);
        Assert.Equal(0, Allocations.Of(() => // every pass walks on: the same work each time
        {
            for (int i = 0; i < 100; i++)
            {
                run.Tick += TickStep;
                run.Z += 0.5f * run.Pose.Locomotion!.MaxWalkSpeed / 30;
                run.Draw();
            }
        }));
    }

    [Fact]
    public void AModelWithoutLegsHasNoWalk()
    {
        Assert.True(CadAsset.TryGet("carro_hover", out var a, out string error), error);
        var run = new Run(a!);
        run.Animator.Ground = (_, _) => 5;
        Assert.Null(run.Pose.Locomotion);
        Assert.Null(run.Draw().Walk);
    }

    [Fact]
    public void TheStagePlaysTheChoreographyForLegsAloneAndTheBodyDoesNotHop()
    {
        var a = Walking();
        Assert.Empty(a.Manifest.Drivers);
        var pose = new CadPose(a, 1);
        const float length = 3;
        var program = new StageProgram(pose, length);
        var script = program.Script!;
        float free = new Choreography(length, 0).TopSpeed;
        Assert.Equal(MathF.Min(free, pose.Locomotion!.MaxWalkSpeed), script.TopSpeed);
        Assert.Equal(Choreography.Cruise, program.Best);

        var player = new StagePlayer(program, pose, new StageHull(a, 1));
        float stand = player.Lift, moved = 0;
        for (int i = 0; i / 30.0 <= program.Duration; i++)
        {
            player.To(i / 30.0);
            var kind = program.Steps[program.StepAt(i / 30.0)].Kind;
            if (kind is StageKind.Choreography or StageKind.Rest) Assert.Equal(stand, player.Lift);
            for (int leg = 0; leg < pose.Locomotion.Legs.Length; leg++)
                foreach (int n in pose.Locomotion.Legs[leg].Nodes)
                    if (kind == StageKind.Choreography) moved = MathF.Max(moved, MathF.Abs(player.Values[n] - a.Nodes[n].Rest));
        }
        Assert.True(moved > 1, $"the legs stayed at rest ({moved})");
    }

    [Fact]
    public void TheLimitOnSpeedOnlyLowersIt()
    {
        float free = new Choreography(12, 2).TopSpeed;
        Assert.Equal(0.4f * MathF.Sqrt(Choreography.Gravity * 12), free);
        Assert.Equal(free, new Choreography(12, 2, free * 2).TopSpeed);
        Assert.Equal(free / 2, new Choreography(12, 2, free / 2).TopSpeed);
    }
}
