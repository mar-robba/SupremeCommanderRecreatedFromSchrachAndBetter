using System.Numerics;
using Rts.Client.Rendering.Cad;
using Rts.Client.Sandbox;
using Rts.Sim.Data;
using Rts.Sim.Scenario;

namespace Rts.Client.Tests;

/// <summary>(Track C, C3) The specs of the CAD debug options (<c>--cad-pose</c>, <c>--cad-clip</c>, <c>--studio-clip</c>),
/// what is said of a joint or clip the model lacks, and the sandbox's clip requests. Only pure functions: the statics of
/// <see cref="CadDebug"/> belong to the command line.</summary>
public sealed class CadDebugTests
{
    private static CadAsset Asset(string name = "m", params string[] clips) => new()
    {
        Name = name,
        Nodes =
        [
            new CadNode(),
            new CadNode { Name = "turret/yaw", Parent = 0, Axis = Vector3.UnitZ, Min = -180, Max = 180 },
            new CadNode { Name = "turret/gun", Parent = 1, Axis = Vector3.UnitY, Min = -5, Max = 25 },
        ],
        Sheet = new KinematicSheet
        {
            Clips = clips.Select(c => new CadClipDef { Name = c, Duration = 8, Cyclic = true, Tracks = { ("turret/gun", [new(0, 1, CadInterp.Linear)]) } }).ToArray(),
        },
    };

    // ------------------------------------------------------------------ the options

    [Fact]
    public void PoseSpecsGiveJointsAndValues()
    {
        Assert.Equal([("turret/yaw", 20f), ("turret/gun", -2.5f)], CadDebug.ParsePose("turret/yaw=20, turret/gun=-2.5"));
        foreach (var bad in new[] { "", ",", "turret/yaw", "=3", "turret/yaw=", "turret/yaw=1x", "turret/yaw=NaN", "a=1,b" })
            Assert.Contains("--cad-pose", Assert.Throws<ArgumentException>(() => CadDebug.ParsePose(bad)).Message);
    }

    [Fact]
    public void ClipSpecsLoopOrHold()
    {
        Assert.Equal(new CadClipRequest("demo"), CadDebug.ParseClip("demo"));
        Assert.True(float.IsNaN(CadDebug.ParseClip("demo").Hold));
        Assert.Equal(new CadClipRequest("demo", 2.5f), CadDebug.ParseClip("demo@2.5"));
        foreach (var bad in new[] { "", "@2", "demo@", "demo@x", "demo@-1", "demo@2,5" })
            Assert.Contains("--cad-clip", Assert.Throws<ArgumentException>(() => CadDebug.ParseClip(bad)).Message);
    }

    [Fact]
    public void StudioClipSpecsListTimesOrARange()
    {
        var (clip, times) = CadDebug.ParseTimes("demo@2,4,6.5");
        Assert.Equal("demo", clip);
        Assert.Equal([2f, 4f, 6.5f], times);
        (clip, times) = CadDebug.ParseTimes("demo@1-2:4");
        Assert.Equal("demo", clip);
        Assert.Equal([1f, 1.25f, 1.5f, 1.75f, 2f], times);
        Assert.Equal(97, CadDebug.ParseTimes("demo@0-8:12").Times.Length);
        foreach (var bad in new[] { "", "demo", "@1", "demo@", "demo@a", "demo@1-2", "demo@2-1:4", "demo@1-2:0", "demo@1-2:x", "demo@-1" })
            Assert.Contains("--studio-clip", Assert.Throws<ArgumentException>(() => CadDebug.ParseTimes(bad)).Message);
    }

    [Fact]
    public void WhatTheModelLacksIsSaidWithWhatItHas()
    {
        var a = Asset("tank", "demo", "aim");
        Assert.Empty(CadDebug.Problems(a, [("turret/yaw", 200), ("turret/gun", 25)], new CadClipRequest("demo", 8))); // an all-round joint wraps
        Assert.Empty(CadDebug.Problems(a, [], CadClipRequest.None));
        Assert.Equal("tank has no joint 'turet/gun' (joints: turret/yaw, turret/gun)", Assert.Single(CadDebug.Problems(a, [("turet/gun", 3)], CadClipRequest.None)));
        Assert.Equal("tank: turret/gun=40 is outside -5..25, drawn at 25", Assert.Single(CadDebug.Problems(a, [("turret/gun", 40)], CadClipRequest.None)));
        Assert.Equal("tank has no clip 'dem' (clips: demo, aim)", Assert.Single(CadDebug.Problems(a, [], new CadClipRequest("dem"))));
        Assert.Equal("tank: demo@9.5 is past the clip's end, held at 8 s", Assert.Single(CadDebug.Problems(a, [], new CadClipRequest("demo", 9.5f))));
    }

    // ------------------------------------------------------------------ the sandbox

    private static ParseResult Console(string line) =>
        SandboxConsoleParser.Parse(line, new ConsoleContext { Db = new BlueprintDb(), LocalArmy = 0, ArmyCount = 2 });

    [Fact]
    public void TheConsoleVerbListsPlaysHoldsAndStops()
    {
        Assert.IsType<CadListAction>(Console("cad").Action);
        Assert.Equal(new CadClipAction("dimostrazione", null), Console("cad clip Dimostrazione").Action);
        Assert.Equal(new CadClipAction("dimostrazione", 2.5f), Console("cad clip dimostrazione 2.5").Action);
        Assert.Equal(new CadClipAction("", null), Console("cad stop").Action);
        foreach (var bad in new[] { "cad clip", "cad clip demo x", "cad clip demo -1", "cad clip demo 1 2", "cad stop now", "cad play demo" })
            Assert.False(string.IsNullOrEmpty(Console(bad).Error), bad);
    }

    [Fact]
    public void AClipGoesToTheSelectedUnitsOrToAll()
    {
        var an = new CadAnimator();
        var tank = Asset("tank", "Demo", "aim");
        var ship = Asset("ship", "roll");
        (int, int, string)[] none = [], both = [(3, 1, "tank"), (4, 1, "ship")];

        Assert.Equal((true, "CAD: Demo on a loop, every tank"), SandboxController.RequestClip(an, [tank, ship], none, "demo", float.NaN));
        Assert.Equal(new CadClipRequest("Demo"), an.RequestOf("tank", 9, 1));
        Assert.Equal(CadClipRequest.None, an.RequestOf("ship", 9, 1));

        Assert.Equal((true, "CAD: aim held at 8 s, 1 selected unit"), SandboxController.RequestClip(an, [tank, ship], both, "aim", 99));
        Assert.Equal(new CadClipRequest("aim", 8), an.RequestOf("tank", 3, 1));
        Assert.Equal(new CadClipRequest("Demo"), an.RequestOf("tank", 9, 1));
        Assert.Equal(CadClipRequest.None, an.RequestOf("ship", 4, 1));

        Assert.True(SandboxController.RequestClip(an, [tank], [(3, 1, "tank")], "aim", CadClipRequest.Here).Ok);
        Assert.Equal(CadClipRequest.Here, an.RequestOf("tank", 3, 1).Hold);
        Assert.True(SandboxController.RequestClip(an, [tank, ship], both, "", float.NaN).Ok);
        Assert.Equal(CadClipRequest.None, an.RequestOf("tank", 3, 1)); // stopped, while the others go on
        Assert.Equal(new CadClipRequest("Demo"), an.RequestOf("tank", 9, 1));
        Assert.Equal((true, "CAD: at rest, every tank, ship"), SandboxController.RequestClip(an, [tank, ship], none, "", float.NaN));
        Assert.Equal(CadClipRequest.None, an.RequestOf("tank", 9, 1));
    }

    [Fact]
    public void AnUnknownClipIsRefusedWithTheListOfClips()
    {
        var an = new CadAnimator();
        var (ok, message) = SandboxController.RequestClip(an, [Asset("tank", "demo", "aim"), Asset("ship", "roll")], [], "x", float.NaN);
        Assert.False(ok);
        Assert.Equal("No clip 'x' (tank: demo, aim; ship: roll)", message);
        Assert.False(SandboxController.RequestClip(an, [Asset("tank", "demo"), Asset("ship", "roll")], [(4, 1, "ship")], "demo", float.NaN).Ok);
        Assert.Equal(CadClipRequest.None, an.RequestOf("tank", 9, 1)); // nothing changed
    }
}
