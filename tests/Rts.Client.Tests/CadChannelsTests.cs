using System.Numerics;
using Rts.Client.Rendering.Cad;

namespace Rts.Client.Tests;

/// <summary>(Track C, S2) The channels: the launcher's clip is the answer key, a belt made here has its axis turned round.</summary>
public sealed partial class CadSkeletonTests
{
    /// <summary>A belt of two wheels' radius 1 m on the hull, in the x-z plane of the CAD frame, its points from the bottom run forward.</summary>
    static CadBelt Belt(string name) => new()
    {
        Name = name, Ahead = Vector3.UnitX, Up = Vector3.UnitZ, Min = -1000, Max = 1000,
        Path = [new(-2000, -1000), new(2000, -1000), new(2000, 1000), new(-2000, 1000)],
    };

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void AWheelTurnsWithItsBeltTheWayOfItsAxis(float way)
    {
        const float half = 0.70710678f;
        // a box stands for the wheel: 1 m from its axis at the corners, across the belt's plane; CAD (x, y, z) is model (y, z, x)
        var a = Made([Box("wheel", new(-0.3f, -half, -half), new(0.3f, half, half))], Joint("w", 0, default, Vector3.UnitX * way, 0));
        a.Sheet = new KinematicSheet { Belts = [Belt("band")] };
        CadChannel channel = Assert.Single(CadChannels.Of(a));
        CadMember m = Assert.Single(channel.Members);
        // model X is CAD +y: a positive turn about it takes the lowest point backwards, as positive travel takes the bottom run
        Assert.Equal(way * 180 / (MathF.PI * 1000), m.Ratio, 6);
        var values = new float[a.Nodes.Length];
        long bytes = Allocations.Of(() => channel.Spread(1000 * MathF.PI, values));
        Assert.Equal(0, bytes);
        Assert.Equal(way * 180, values[1], 3);
    }

    [Fact]
    public void AJointThatCannotTurnAllRoundIsNoWheel()
    {
        const float half = 0.70710678f;
        GlbPiece Reaching(string material) => Box(material, new(-0.3f, -half, -half), new(0.3f, half, half));
        // two joints alike in all but their limits, both reaching the belt: an arm of +-30 degrees and a wheel
        CadNode arm = Joint("arm", 0, default, Vector3.UnitX, 0);
        (arm.Min, arm.Max) = (-30, 30);
        var a = Made([Reaching("arm"), Reaching("wheel")], arm, Joint("wheel", 0, default, Vector3.UnitX, 1));
        a.Sheet = new KinematicSheet { Belts = [Belt("band")] };
        Assert.Equal(2, Assert.Single(Assert.Single(CadChannels.Of(a)).Members).Node);
    }

    [Fact]
    public void TheLaunchersWheelsReproduceItsClip()
    {
        const string name = "propulsione_lanciatore";
        if (!LabNames.Contains(name)) return;
        CadAsset a = CadAsset.Load(name, Path.Combine(Lab, name));
        CadChannel[] channels = CadChannels.Of(a);
        Assert.Equal(12, channels.Length);
        CadClipDef clip = a.Sheet.Clip("dimostrazione")!;
        var values = new float[a.Nodes.Length];
        float worst = 0;
        int members = 0;
        foreach (CadChannel channel in channels)
        {
            float end = clip.BeltTracks.Single(t => t.Belt == channel.Name).Keys[^1].Value;
            channel.Spread(end, values);
            foreach (CadMember m in channel.Members)
            {
                float wanted = clip.Tracks.Single(t => t.Joint == a.Nodes[m.Node].Name).Keys[^1].Value;
                worst = MathF.Max(worst, MathF.Abs(values[m.Node] - wanted) / MathF.Abs(wanted));
                members++;
            }
        }
        // every joint of the clip that the sheet puts under a belt's own name is a member of it
        string[] wheels = [.. clip.Tracks.Select(t => t.Joint).Where(j => channels.Any(c => j.StartsWith(c.Name[..(c.Name.LastIndexOf('/') + 1)], StringComparison.Ordinal)))];
        output.WriteLine($"{name}: {channels.Length} channels, {members} members (of {wheels.Length} wheels and rollers), largest error {100 * worst:F5} %");
        foreach (CadChannel c in channels.Take(2))
            output.WriteLine($"  {c.Name}: {string.Join(", ", c.Members.Select(m => $"{a.Nodes[m.Node].Name[(a.Nodes[m.Node].Name.LastIndexOf('/') + 1)..]} {m.Ratio:F5}"))}");
        Assert.Equal(wheels.Length, members);
        Assert.InRange(worst, 0, 1e-4f);
    }
}
