using Rts.Client.Rendering.Cad;

namespace Rts.Client.Tests;

/// <summary>(Track C, C3) Clip sampling (<see cref="CadClip"/>): the segment modes, the ends and looping. The owner's
/// clips themselves are compared with his library in <see cref="CadPoseTests"/>.</summary>
public sealed class CadClipTests
{
    private static readonly CadKey[] Keys =
        [new(1, 10, CadInterp.Smooth), new(3, 30, CadInterp.Linear), new(4, 0, CadInterp.Smooth), new(6, 0, CadInterp.Linear)];

    [Theory]
    [InlineData(0, 10)] // before the first key: its value
    [InlineData(1, 10)]
    [InlineData(1.5, 13.125)] // smoothstep(0.25) = 0.15625
    [InlineData(2, 20)]
    [InlineData(3, 30)]
    [InlineData(3.25, 22.5)] // the mode of the key at the segment's start: linear
    [InlineData(4, 0)]
    [InlineData(5, 0)]
    [InlineData(9, 0)] // after the last key: its value
    public void ASegmentFollowsTheModeOfItsFirstKey(double t, float want) => Assert.Equal(want, CadClip.Sample(Keys, t), 4);

    [Fact]
    public void OnlyTheTimeLoops()
    {
        var a = new CadAsset { Nodes = [new CadNode(), new CadNode { Name = "j", Parent = 0 }] };
        CadClip Clip(bool cyclic) => new(a, new CadClipDef { Name = "c", Duration = 6, Cyclic = cyclic, Tracks = { ("j", Keys) } });
        Assert.Equal([1], Clip(true).Nodes);
        Assert.Equal(2, Clip(true).TimeAt(14), 9);
        Assert.Equal(6, Clip(false).TimeAt(14), 9);
        Assert.Equal(2, Clip(false).TimeAt(14, loop: true), 9);
        Assert.Equal(0, Clip(true).TimeAt(-1));
        Assert.Equal(20, Clip(true).Value(0, Clip(true).TimeAt(8)), 4);
    }
}
