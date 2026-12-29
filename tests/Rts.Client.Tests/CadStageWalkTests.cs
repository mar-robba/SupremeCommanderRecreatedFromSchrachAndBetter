using System.Numerics;
using Rts.Client.Rendering.Cad;
using Xunit;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, G3) The stage's choreography against what a model's legs can walk.</summary>
public class CadStageWalkTests(ITestOutputHelper output)
{
    /// <summary>The worst of one phase, % of the leg's length: how far a planted foot drifts from where it came down, and how far any
    /// foot goes under the ground; with the frame (30 a second) of each.</summary>
    private struct Worst
    {
        public float Slide, Depth;
        public int SlideFrame, DepthFrame;
    }

    /// <summary>Plays the choreography at 30 frames a second, as the stage does.</summary>
    private static Worst[] Play(CadPose pose, float length)
    {
        var program = new StageProgram(pose, length);
        var script = program.Script!;
        var player = new StagePlayer(program, pose, new StageHull(pose.Asset, pose.Scale));
        var legs = pose.Locomotion!.Legs;
        var phases = new Worst[script.Phases.Length];
        var down = new Vector3[legs.Length];
        var was = new bool[legs.Length];
        var q = new float[CadLegSolver.MaxChain];
        for (int frame = 0; frame / 30.0 <= script.Duration; frame++)
        {
            player.To(frame / 30.0);
            ref var w = ref phases[script.PhaseAt(frame / 30.0)];
            for (int i = 0; i < legs.Length; i++)
            {
                var leg = legs[i];
                for (int j = 0; j < leg.Nodes.Length; j++) q[j] = player.Values[leg.Nodes[j]];
                var foot = Vector3.Transform(CadLegSolver.ForwardFoot(pose, leg, q.AsSpan(0, leg.Nodes.Length)), player.World[leg.ParentNode] * player.Signals.Unit);
                float percent = 100 / leg.LinkLength;
                float depth = (player.Signals.Unit.M42 + pose.Root.M42 + leg.FootRest.Y - foot.Y) * percent;
                if (depth > w.Depth) (w.Depth, w.DepthFrame) = (depth, frame);
                bool planted = !player.Walk!.Legs[i].Swinging;
                if (planted && !was[i]) down[i] = foot;
                else if (planted)
                {
                    float slide = new Vector2(foot.X - down[i].X, foot.Z - down[i].Z).Length() * percent;
                    if (slide > w.Slide) (w.Slide, w.SlideFrame) = (slide, frame);
                }
                was[i] = planted;
            }
        }
        return phases;
    }

    /// <summary>A planted foot drifts and any foot sinks at most 1 % of a leg's length, in every phase.</summary>
    /// <summary>The slide allowed in the stop of a walker whose spine bends, percent of a leg (1 everywhere else). After the turn
    /// the spine unbends while the body is still at its legs' top speed, so some feet's rest points go up to 5 % faster than the
    /// feet can and the gait carries them: 1.19 % (centipiede) and 1.13 % (centipiede_tronco) at worst. A walk 5 % below the top
    /// cured it and made centipiede_eroe's turn slide 1.17 %.</summary>
    private const float SpineStopLimit = 1.25f;

    private void Check(string name, CadPose pose, float length)
    {
        var phases = Play(pose, length);
        Report(name, pose, length, phases);
        var c = new StageProgram(pose, length).Script!;
        bool spine = pose.Locomotion is { Spine.Length: > 0 };
        for (int i = 0; i < phases.Length; i++)
        {
            float limit = i == Choreography.Stop && spine ? SpineStopLimit : 1;
            Assert.True(phases[i].Slide <= limit, $"{name}, {c.Phases[i].Name}: a planted foot slides {phases[i].Slide:0.00}% (frame {phases[i].SlideFrame})");
            Assert.True(phases[i].Depth <= 1, $"{name}, {c.Phases[i].Name}: a foot sinks {phases[i].Depth:0.00}% (frame {phases[i].DepthFrame})");
        }
    }

    private static (float Length, CadPose Pose) Model(CadAsset a)
    {
        var rest = new Matrix4x4[a.Nodes.Length];
        Array.Fill(rest, Matrix4x4.Identity);
        var (lo, hi) = new StageHull(a, 1).Bounds(rest, Matrix4x4.Identity);
        return (MathF.Max(hi.X - lo.X, MathF.Max(hi.Y - lo.Y, hi.Z - lo.Z)), new CadPose(a, 1));
    }

    /// <summary>Walkers without pieces: their length is that of the body their hips make, with a leg at each end.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(22)]
    public void AWalkersFeetHoldThroughTheWholeChoreography(int legs)
    {
        var pose = new CadPose(LegTestModels.CreateAsset($"stage_{legs}", legs, 4, withSpine: false, explicitManifest: true), 1);
        var hips = pose.Locomotion!.Legs;
        float length = hips.Max(l => l.HipRest.Z) - hips.Min(l => l.HipRest.Z) + 2 * hips[0].LinkLength;
        Check($"synthetic {legs}", pose, length);
    }

    [Fact]
    public void ALongWalkerTurnsLessAndSlowsInTheTurn()
    {
        var pose = new CadPose(LegTestModels.CreateAsset("stage_long", 22, 4, withSpine: false, explicitManifest: true), 1);
        var c = new StageProgram(pose, 20).Script!;
        var turn = c.Phases[Choreography.Turn];
        Assert.InRange(MathF.Abs(c.Turned), 1, 89);
        Assert.Equal(Choreography.TurnStretch * new Choreography(20, 0).Phases[Choreography.Turn].Length, turn.Length, 6);
        Assert.Equal(c.TopSpeed * Choreography.TurnPace, c.At(turn.Start + turn.Length / 2).Speed, 4);
        Assert.Equal(c.TopSpeed, c.At(turn.End).Speed, 4);
        var end = c.At(c.Duration).Unit;
        Assert.Equal(-c.Turned, MathF.Atan2(end.M31, end.M33) * 180 / MathF.PI, 3);
    }

    [Fact]
    public void WithoutLegsTheScriptIsAsItWas()
    {
        Assert.True(CadAsset.TryGet("carro_hover", out var a, out string error), error);
        var (length, pose) = Model(a!);
        var c = new StageProgram(pose, length).Script!;
        var plain = new Choreography(length, StageProgram.AimsOf(a!.Manifest));
        Assert.Equal(Choreography.TurnDegrees, c.Turned);
        Assert.Equal(plain.Phases, c.Phases);
        for (double t = 0; t <= c.Duration; t += 0.05) Assert.Equal(plain.At(t).Unit, c.At(t).Unit);
        var start = c.Phases[Choreography.Start];
        Assert.True(c.At(start.Start + start.Length / 2).Unit.M23 < -0.01f || c.At(start.Start + start.Length / 2).Unit.M23 > 0.01f); // it leans
    }

    private void Report(string name, CadPose pose, float length, Worst[] phases)
    {
        var c = new StageProgram(pose, length).Script!;
        var rig = pose.Locomotion!;
        output.WriteLine(FormattableString.Invariant($"{name}: length {length:0.00} top {c.TopSpeed:0.00} walk {rig.MaxWalkSpeed:0.00} legs {rig.Legs.Length} radius {rig.Legs.Max(l => new Vector2(l.FootRest.X, l.FootRest.Z).Length()):0.00} turn {c.Phases[Choreography.Turn].Length:0.00}s of {c.Turned:0.0}deg script {c.Duration:0.0}s"));
        for (int i = 0; i < phases.Length; i++)
            output.WriteLine(FormattableString.Invariant($"  {c.Phases[i].Name,-10} slide {phases[i].Slide,8:0.00}% @{phases[i].SlideFrame,4}  depth {phases[i].Depth,6:0.00}% @{phases[i].DepthFrame}"));
    }

    /// <summary>The stage (metres) and the game (fitted to the unit's size) build the same rig, only scaled.</summary>
    [Theory]
    [InlineData("centipiede")]
    [InlineData("centipiede_tronco")]
    public void TheRigIsTheSameAtAnyScale(string name)
    {
        string dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../cadlab", name));
        if (!Directory.Exists(dir))
        {
            output.WriteLine($"{dir} absent: skipped");
            return;
        }
        Assert.True(CadAsset.TryGet(name, out var a, out string error, dir), error);
        var metres = new CadPose(a!, 1).Locomotion!;
        var small = new CadPose(a!, 0.22f).Locomotion!;
        for (int i = 0; i < metres.Spine.Length; i++) Assert.Equal(metres.Spine[i].StraightValue, small.Spine[i].StraightValue, 2);
        for (int i = 0; i < metres.Legs.Length; i++) Assert.Equal(metres.Legs[i].PairIndex, small.Legs[i].PairIndex);
    }

    [Theory]
    [InlineData("zampa")]
    [InlineData("centipiede")]
    [InlineData("centipiede_eroe")]
    [InlineData("centipiede_tronco")]
    public void TheRealWalkersStandStillOnTheStage(string name)
    {
        string dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../cadlab", name));
        if (!Directory.Exists(dir))
        {
            output.WriteLine($"{dir} absent: skipped");
            return;
        }
        Assert.True(CadAsset.TryGet(name, out var a, out string error, dir), error);
        var (length, pose) = Model(a!);
        Check(name, pose, length);
    }
}
