using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Client.Rendering;

namespace Rts.Client.Tests;

/// <summary>(VK4) The frame's lights and the camera of the Vulkan side in this process, through the shared doors.</summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
public class VulkanDoorTests
{
    /// <summary>(VK5) What the shaders read of the frame's lights: under each light its cell names it, with its place and strength; a light out of
    /// view takes no row.</summary>
    [Fact]
    public void TheCellUnderALightNamesIt()
    {
        var (terrain, size, on) = (Lights.Terrain, Lights.MapSize, Lights.Cli);
        try
        {
            Lights.Clear();
            (Lights.Terrain, Lights.MapSize, Lights.Cli) = (null, new Vector2(256, 200), true);
            FrameView.Of(new Camera3(new Vector3(130, 60, 140), new Vector3(120, 0, 100), Vector3.UnitY, 45, Projection.Perspective), 0.5f, 4000, 1280, 720);
            Atmosphere.Update(73);
            PointLight[] lights = [new(new(120, 2, 100), 9, new(1, 0.6f, 0.3f)), new(new(96, 1, 81), 5, new(0.2f, 0.4f, 2)), new(new(121, 2, 180), 6, new(3, 3, 3))];
            foreach (var l in lights) Lights.AddFrame(l.Pos, l.Radius, l.Color);
            var block = new ShaderData.Lights();
            Assert.True(Lights.Fill(ref block));
            for (int i = 0; i < 2; i++)
            {
                Vector2 at = (new Vector2(lights[i].Pos.X, lights[i].Pos.Z) - block.Corner) * block.CellsPerUnit; // as lights.glsl
                Assert.InRange(at.X, 0, 31.99f);
                Assert.InRange(at.Y, 0, 31.99f);
                var row = block.Rows[(int)block.Cells[((int)at.Y * 32 + (int)at.X) * 8]];
                Assert.Equal((new Vector4(lights[i].Pos, lights[i].Radius), new Vector4(lights[i].Color, 0)), (row.PlaceAndRadius, row.Color));
            }
            Assert.Equal(2, Lights.ActiveCount);
            Assert.False(Lights.Fill(ref block)); // a light of one frame
            Assert.Equal(0, block.CellsPerUnit.X);
        }
        finally { Lights.Clear(); (Lights.Terrain, Lights.MapSize, Lights.Cli) = (terrain, size, on); }
    }

    private static readonly Camera3 Camera = new(new Vector3(40, 55, 90), new Vector3(60, 3, 30), Vector3.UnitY, 45, Projection.Perspective);

    [Fact]
    public void WorldAndScreenAreRaylibs()
    {
        var (ours, raylibs) = (new VulkanDraw3D(), new RaylibDraw3D());
        for (int i = 0; i < 60; i++)
        {
            var at = new Vector3(20 + i * 1.7f, i % 7, 60 - i * 1.3f);
            Assert.True(Vector2.Distance(ours.WorldToScreenEx(at, Camera, 1280, 720), raylibs.WorldToScreenEx(at, Camera, 1280, 720)) < 0.05f, $"{at}");
        }
    }

    [Fact]
    public void ARayGoesThroughThePointOfItsPixel()
    {
        var before = GameWindow.Backend;
        var window = new SizeOnlyWindow();
        window.Open(1280, 720, "");
        GameWindow.Backend = window;
        try
        {
            var draw = new VulkanDraw3D();
            var at = new Vector3(71, 4, 22);
            var ray = draw.ScreenToWorldRay(draw.WorldToScreen(at, Camera), Camera);
            float along = Vector3.Dot(at - ray.Position, ray.Direction);
            Assert.True(Vector3.Distance(ray.Position + ray.Direction * along, at) < 0.01f);
        }
        finally { GameWindow.Backend = before; }
    }
}
