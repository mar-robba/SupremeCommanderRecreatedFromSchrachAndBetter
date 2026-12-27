using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Scene;
using Rts.Platform;
using Rts.Platform.Media;
using static Rts.Client.Tests.EffectsDrawTests;

namespace Rts.Client.Tests;

/// <summary>(VK6) <see cref="WorldShapes"/> on the processor-only driver, without a window: what the whole frames of <see cref="VulkanFrameTests"/> do not see.</summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
public class ShapesDrawTests
{
    private static readonly Colour Red = new(255, 0, 0, 255);
    private static readonly Vector3 Middle = new(12, Ground + 5, 32);
    private static readonly Camera3 Above = From(Middle + new Vector3(0, 30, 0), Middle);

    private static Picture Frame(VulkanFrame frame, SceneMap map, Action<VulkanDraw3D> shapes)
    {
        GameWindow.BeginFrame();
        FrameView.Of(Above, 0.5f, 5000, Width, Height);
        Atmosphere.Update(30);
        shapes(frame.Solid);
        frame.Scene.Record(frame, map, Above, 0.5f, 0);
        Picture picture = frame.ReadScreen();
        GameWindow.EndFrame();
        return picture;
    }

    /// <summary>The buffer of the rows is made anew in the frame that has more of them than room (4096 at the start): that frame shows the last row too.</summary>
    [Fact]
    public void TheFrameInWhichTheBufferGrowsLosesNoShape() => OnTheMap((frame, map) =>
    {
        void Crowd(VulkanDraw3D draw)
        {
            for (int i = 0; i < 5000; i++) draw.Line(Middle, Middle + Vector3.UnitX, Red);
            draw.Sphere(Middle + new Vector3(0, 0, 5), 2, Red);
        }
        Frame(frame, map, draw => draw.Line(Middle, Middle + Vector3.UnitX, Red));
        Picture grows = Frame(frame, map, Crowd), after = Frame(frame, map, Crowd);
        Vector3 last = At(grows, Above, Middle + new Vector3(0, 0, 5));
        Assert.True(last.X > 150 && last.Y < 80, $"the last shape: {last}");
        Assert.Equal(after.Rgba, grows.Rgba);
    });
}
