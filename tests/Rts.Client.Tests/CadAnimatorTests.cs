using System.Numerics;
using Rts.Client.Rendering.Cad;

namespace Rts.Client.Tests;

/// <summary>(Track C, C3) The per-unit state and the time base of <see cref="CadAnimator"/>, on a small model of one
/// clamped and one all-round joint.</summary>
public sealed class CadAnimatorTests
{
    private static readonly CadPose Model = Make();
    private readonly CadAnimator _an = new();
    private readonly Matrix4x4[] _world = new Matrix4x4[3];

    private static CadPose Make()
    {
        var a = new CadAsset
        {
            Name = "m",
            Nodes =
            [
                new CadNode(),
                new CadNode { Name = "yaw", Parent = 0, Axis = Vector3.UnitZ, Rest = 5, Min = -20, Max = 20 },
                new CadNode { Name = "gun", Parent = 1, Axis = Vector3.UnitZ, Min = -180, Max = 180 },
            ],
            Sheet = new KinematicSheet
            {
                Clips =
                [
                    new CadClipDef { Name = "ramp", Duration = 4, Cyclic = true, Tracks = { ("yaw", [new(0, 0, CadInterp.Linear), new(4, 20, CadInterp.Linear)]) } },
                    new CadClipDef { Name = "still", Duration = 2, Cyclic = true, Tracks = { ("yaw", [new(0, 15, CadInterp.Linear)]) } },
                ],
            },
        };
        return new CadPose(a, 1f);
    }

    private CadUnitState At(double tick, int index = 7, int gen = 1)
    {
        _an.BeginFrame(tick);
        return _an.Animate(Model, index, gen, _world);
    }

    [Fact]
    public void WithoutAClipEveryJointIsAtRest()
    {
        Assert.Equal([0f, 5f, 0f], At(100).Values);
        Assert.All(_world, m => Assert.Equal(Matrix4x4.Identity, m));
    }

    [Fact]
    public void AClipFadesInAndOutOverAQuarterSecond()
    {
        At(100);
        _an.Play("m", new CadClipRequest("still"));
        Assert.Equal(5, At(100).Values[1], 4); // no time has passed
        Assert.Equal(9, At(101).Values[1], 3); // 0.1 s of 0.25: 5 + 0.4 · (15 − 5)
        Assert.Equal(13, At(102).Values[1], 3);
        Assert.Equal(15, At(103).Values[1], 3);
        _an.Play("m", CadClipRequest.None);
        Assert.Equal(11, At(104).Values[1], 3);
        Assert.Equal(5, At(107).Values[1], 4);
        Assert.Null(At(108).Clip);
    }

    [Fact]
    public void TheClipRunsOnGameTimeAndLoops()
    {
        _an.Play("m", new CadClipRequest("ramp"));
        Assert.Equal(0, At(100).Values[1], 4); // a new unit starts at its target, at full weight
        Assert.Equal(5, At(110).Values[1], 3); // 1 s of 4: 20 · 1/4
        for (int k = 0; k < 5; k++) Assert.Equal(5, At(110).Values[1], 3); // paused: the tick stands still
        Assert.Equal(5, At(109.6).Values[1], 3); // interpolation jitter
        Assert.Equal(10, At(120).Values[1], 3);
        At(130);
        At(140);
        Assert.Equal(4.5f, At(149).Values[1], 2); // 4.9 s = 0.9 s of the next turn
    }

    [Fact]
    public void ARewindAndAJumpSnapToTheTarget()
    {
        At(100);
        _an.Play("m", new CadClipRequest("still"));
        Assert.Equal(15, At(111).Values[1], 4); // 11 ticks: a seek, no ramp
        _an.Play("m", CadClipRequest.None);
        Assert.Equal(5, At(90).Values[1], 4);
        _an.Play("m", new CadClipRequest("still"));
        Assert.InRange(At(91).Values[1], 8, 10); // and time goes on from there
    }

    [Fact]
    public void UnitsUnseenForTwoSecondsAreForgottenTheirRequestIsNot()
    {
        At(100);
        At(100, index: 8);
        _an.Play(7, 1, new CadClipRequest("still"));
        for (int t = 101; t <= 140; t++) At(t, index: 8);
        Assert.Equal(1, _an.Units);
        Assert.Equal(15, At(141).Values[1], 4); // back in sight: at its target
        Assert.Equal(5, At(141, gen: 2).Values[1], 4); // another unit in the same slot
        Assert.Null(_an.StateOf(7, 1));
        Assert.Equal(CadClipRequest.None, _an.RequestOf("m", 7, 1));
    }

    [Fact]
    public void OneUnitOrAllOfThemHoldAndResume()
    {
        _an.Play("m", new CadClipRequest("ramp"));
        _an.Play(8, 1, CadClipRequest.None);
        At(100);
        Assert.Equal(5, At(100, index: 8).Values[1], 4);
        At(110);
        _an.Play("m", new CadClipRequest("ramp", CadClipRequest.Here));
        Assert.Equal(5, At(118).Values[1], 3); // held where it was
        Assert.InRange(At(118.1, index: 8).Values[1], 0, 5); // "all" replaced the unit's own request
        _an.Play("m", new CadClipRequest("ramp", 3));
        Assert.Equal(15, At(119).Values[1], 3);
        _an.Play("m", new CadClipRequest("ramp"));
        Assert.Equal(15.5, At(120).Values[1], 3);
    }

    [Fact]
    public void ForcedClipsAndHeldValuesWinAtOnce()
    {
        At(100);
        _an.Forced = new CadClipRequest("ramp", 2);
        Assert.Equal(10, At(100).Values[1], 4);
        _an.Held = [("yaw", 90), ("gun", 190), ("nothing", 1)]; // read when a unit appears
        var s = At(100, index: 9);
        Assert.Equal([0f, 20f, -170f], s.Values.Select(v => MathF.Round(v, 3)));
        _an.Forced = new CadClipRequest("no such clip");
        Assert.Equal(5, At(100).Values[1], 4);
    }
}
