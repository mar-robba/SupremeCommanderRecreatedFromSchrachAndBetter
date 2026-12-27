using System.Numerics;
using Raylib_cs;
using Rts.Client.Rendering;
using Rts.Platform;

namespace Rts.Client.Tests;

/// <summary>(VK5) The view made from the camera alone is the one that raylib makes, and <c>--bare</c> leaves out what it says.</summary>
[Collection("HotkeyTable")] // FrameView.Current is shared by the whole process
public class FrameViewTests
{
    private const float Near = 0.5f, Far = 4000f, W = 1280, H = 720;

    public static TheoryData<float, float, float> Places => new() { { 128, 128, 40 }, { 20, 240, 200 }, { 900, 1000, 700 }, { 60, 60, 3 } };

    private static Camera3 Camera(float x, float z, float distance) =>
        new(new Vector3(x + 0.2f * distance, 5 + 0.8f * distance, z + 0.55f * distance), new Vector3(x, 5, z), Vector3.UnitY, 45, Rts.Platform.Projection.Perspective);

    [Theory, MemberData(nameof(Places))]
    public void TheMatricesAreRaylibs(float x, float z, float distance)
    {
        var camera = Camera(x, z, distance);
        var view = FrameView.Of(camera, Near, Far, W, H);
        var look = Matrix4x4.Transpose(Raymath.MatrixLookAt(camera.Position, camera.Target, camera.Up));
        var project = Matrix4x4.Transpose(Raymath.MatrixPerspective(camera.FovY * MathF.PI / 180, W / H, Near, Far));
        Same(look, view.View, 1e-6f * (1 + camera.Position.Length()));
        Same(project, view.Proj, 1e-5f);
    }

    private static void Same(Matrix4x4 a, Matrix4x4 b, float tolerance)
    {
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 4; c++) Assert.True(MathF.Abs(a[r, c] - b[r, c]) <= tolerance, $"row {r} column {c}: {a[r, c]} and {b[r, c]}");
    }

    [Theory, MemberData(nameof(Places))]
    public void ARayMeetsThePointThatTheScreenShows(float x, float z, float distance)
    {
        var view = FrameView.Of(Camera(x, z, distance), Near, Far, W, H);
        foreach (var (px, py) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f), (0f, 0f), (0.3f, -0.7f) })
        {
            Assert.True(view.WorldToScreen(view.CamPos + view.Ray(px, py) * distance, out var at));
            Assert.True(Vector2.Distance(at, new Vector2((px + 1) / 2 * W, (1 - py) / 2 * H)) < 0.1f, $"{px},{py}: {at}");
        }
    }

    [Fact]
    public void BareLeavesOutWhatVulkanDoesNotDraw()
    {
        bool before = BareScene.On;
        try
        {
            BareScene.On = false;
            foreach (var part in Enum.GetValues<ScenePart>()) Assert.True(BareScene.Shows(part), $"{part}: nothing is missing without the flag");
            var options = ClientOptions.Parse(["--demo", "--bare"]);
            Assert.True(BareScene.On);
            Assert.NotNull(options);
            foreach (var part in (ScenePart[])[ScenePart.Units, ScenePart.Props, ScenePart.Water, ScenePart.Effects, ScenePart.Shields, ScenePart.Overlays]) Assert.True(BareScene.Shows(part), $"{part} is on Vulkan");
            foreach (var part in (ScenePart[])[ScenePart.Flat]) Assert.False(BareScene.Shows(part), $"{part} is not on Vulkan yet: who brings it moves it up");
        }
        finally { BareScene.On = before; }
    }
}
