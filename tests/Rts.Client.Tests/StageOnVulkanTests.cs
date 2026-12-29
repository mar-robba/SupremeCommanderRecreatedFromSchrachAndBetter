using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Platform;
using Rts.Platform.Media;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(VK7) The CAD stage on the processor-only driver: every part of its picture lies where the camera's own matrix, OpenGL's, says.</summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
public class StageOnVulkanTests
{
    private const int W = 400, H = 300;

    /// <summary>The tank's pose with two boxes for its shape: a red one on the hull, a green one on the node that has moved most.</summary>
    [Fact]
    public void ModelShadowFlashesAndTextLieWhereTheCameraSaysTheyDo() => InterfaceSheetTests.Run(320, 240, frame =>
    {
        using var m = new StageModel("carro_hover", CadAsset.Dir("carro_hover", CadAsset.Root, null), keep: true);
        using var stage = new StageVulkan(frame);
        double show = m.Program.Steps.First(s => s.Label == "look left").Show;
        for (int i = 0; i / 30.0 <= show; i++) m.Player.To(i / 30.0);

        float l = m.Length;
        Vector3 red = new(0.3f * l, 0.1f * l, 0), green = new(0, 0.4f * l, 0.3f * l);
        int moved = Enumerable.Range(1, m.Mesh.Asset.Nodes.Length - 1).MaxBy(n => Vector3.Distance(Vector3.Transform(green, m.Player.Node(n)), Vector3.Transform(green, m.Player.Node(0))));
        CadChunkData Box(int node, Vector3 at, Colour colour)
        {
            var b = MeshBuilder.Unskinned();
            b.Box(at, new Vector3(0.08f * l), colour);
            return new CadChunkData(node, b, []);
        }
        m.Mesh.Kept = [Box(0, red, Mat.M(255, 0, 0)), Box(moved, green, Mat.M(0, 255, 0))];
        (m.Mesh.Vertices, m.Mesh.Triangles) = (m.Mesh.Kept.Sum(c => c.Builder.VertexCount), m.Mesh.Kept.Sum(c => c.Builder.TriangleCount));
        Assert.True(Vector3.Distance(Vector3.Transform(green, m.Player.Node(moved)), green) > 0.1f * l, "the pose moves nothing");
        (red, green) = (Vector3.Transform(red, m.Player.Node(0)), Vector3.Transform(green, m.Player.Node(moved)));

        var at = new Vector3(m.Player.Signals.Unit.M41, 0, m.Player.Signals.Unit.M43);
        var camera = StageCamera.Fit(at - new Vector3(l / 2, 0, l / 2), at + new Vector3(l / 2), StageCamera.Toward(), W / (float)H);
        Vector2 Pixel(Vector3 place)
        {
            var c = Vector4.Transform(place, camera.ViewProjection);
            return new Vector2((c.X / c.W + 1) * W / 2, (1 - c.Y / c.W) * H / 2);
        }
        var flash = at + new Vector3(-0.35f * l, 0.45f * l, 0);
        var behind = red + Vector3.Normalize(red - camera.Eye) * 0.2f * l; // the red box hides it
        List<StageMark> flashes = [.. new[] { flash, behind }.Select(p => new StageMark(Matrix4x4.CreateScale(0.02f * l) * Matrix4x4.CreateTranslation(p), new Vector4(1, 0.86f, 0.42f, 1)))];
        stage.Draw(m, new StageView(W, H, camera, at, StageCamera.GridStep(l)), flashes, box: null, () => Draw2D.Rectangle(0, 0, 30, 10, Colour.Black));
        var picture = stage.Read();

        Assert.Equal((W, H), (picture.Width, picture.Height)); // the tile's size, not the one the window was opened with
        void Lies(string what, Vector3 place, Func<Colour, bool> its)
        {
            var (sum, count) = (Vector2.Zero, 0);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (its(At(picture, x, y))) (sum, count) = (sum + new Vector2(x + 0.5f, y + 0.5f), count + 1);
            Assert.True(count > 20, $"{what}: {count} pixels");
            Assert.True(Vector2.Distance(sum / count, Pixel(place)) < 2.5f, $"{what} at {sum / count}, not at {Pixel(place)}");
        }
        Lies("the hull's box", red, c => c.R > c.G + 60 && c.R > c.B + 60);
        Lies("the moved node's box", green, c => c.G > c.R + 60 && c.G > c.B + 60);
        Lies("the flash", flash, c => c is { R: > 252, G: > 216 and < 222, B: > 104 and < 110 });
        int Light(Vector3 ground) => Pixel(ground) is var p && At(picture, (int)p.X, (int)p.Y) is var c ? (c.R + c.G + c.B) / 3 : 0;
        var shadow = green - CadStage.Sun * (green.Y / CadStage.Sun.Y);
        Assert.InRange(Light(shadow), 40, 95);
        Assert.InRange(Light(shadow + new Vector3(0, 0, 0.15f * l)), 105, 200);
        Assert.Equal((0, 0, 0), (At(picture, 5, 5).R, At(picture, 5, 5).G, At(picture, 5, 5).B));
        Assert.True(At(picture, 5, H - 5).R > 60, "the text is upside down");
    });

    private static Colour At(Picture p, int x, int y) => new(p.Rgba[4 * (y * p.Width + x)], p.Rgba[4 * (y * p.Width + x) + 1], p.Rgba[4 * (y * p.Width + x) + 2], (byte)255);
}
