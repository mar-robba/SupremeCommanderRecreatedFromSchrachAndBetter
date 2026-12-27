using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Fx;
using Rts.Client.Rendering.Scene;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Map;

namespace Rts.Client.Tests;

/// <summary>(VK6) <see cref="EffectsDraw"/> over a small map on the processor-only driver, without a window: rows of the test itself, looked at where they must show.</summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
public class EffectsDrawTests
{
    internal const int Width = 320, Height = 200;
    internal const float Ground = 10;
    private static readonly Colour Black = new(0, 0, 0, 255), White = new(255, 255, 255, 255);

    /// <summary>64 x 64, flat but for a ridge 5 high across its middle.</summary>
    internal static float HeightAt(float x) => Ground + MathF.Max(0, 5 - MathF.Abs(x - 32));

    internal static void OnTheMap(Action<VulkanFrame, SceneMap> body) => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        float[] heights = new float[65 * 65];
        for (int i = 0; i < heights.Length; i++) heights[i] = HeightAt(i % 65);
        using SceneMap map = frame.Scene.Load(new Terrain(64, 64, heights, 0, [], [new Vector2(10, 10), new Vector2(54, 54)], 1), Biome.Temperate, deposits: false);
        body(frame, map);
    });

    internal static Camera3 From(Vector3 place, Vector3 to) => new(place, to, MathF.Abs(place.X - to.X) + MathF.Abs(place.Z - to.Z) < 0.1f ? -Vector3.UnitZ : Vector3.UnitY, 45, Projection.Perspective);
    internal static readonly Camera3 Slanted = From(new Vector3(32, 45, 62), new Vector3(32, Ground, 32));

    internal static Picture Frame(VulkanFrame frame, SceneMap map, Camera3 camera, EffectRows? cover, EffectRows? light, float near = 0.5f)
    {
        GameWindow.BeginFrame();
        FrameView.Of(camera, near, 5000, Width, Height);
        Atmosphere.Update(Vector3.Distance(camera.Position, camera.Target)); // the haze of this camera, not of the last test's
        if (cover != null || light != null) frame.Scene.EffectsDraw.Upload(cover != null ? [cover] : [], light != null ? [light] : []);
        frame.Scene.Record(frame, map, camera, near, 0);
        Picture picture = frame.ReadScreen();
        GameWindow.EndFrame();
        return picture;
    }

    internal static Vector3 At(Picture picture, Camera3 camera, Vector3 place)
    {
        Vector4 seen = Vector4.Transform(new Vector4(place, 1), Matrix4x4.CreateLookAt(camera.Position, camera.Target, camera.Up)
            * Matrix4x4.CreatePerspectiveFieldOfView(camera.FovY * MathF.PI / 180, (float)Width / Height, 0.5f, 5000));
        Colour c = picture[(int)((seen.X / seen.W + 1) / 2 * Width), (int)((1 - seen.Y / seen.W) / 2 * Height)];
        return new Vector3(c.R, c.G, c.B);
    }

    private static EffectRows Billboard(bool light, Vector3 place, float size, Colour color, float shape)
    {
        var rows = new EffectRows(light);
        rows.Billboard(place, size, 0, default, default, color, shape, 0);
        return rows;
    }

    [Fact]
    public void WhatCoversHidesWhatGlowsAddsAndTheGroundHidesBoth() => OnTheMap((frame, map) =>
    {
        Vector3 left = new(20, 14, 32), right = new(44, 14, 32), under = new(20, 5, 44);
        var cover = Billboard(false, left, 4, Black, PShape.Disk);
        cover.Billboard(under, 4, 0, default, default, Black, PShape.Disk, 0);
        var light = Billboard(true, right, 4, new Colour(60, 60, 60, 255), PShape.Disk);
        light.Billboard(left, 2, 0, default, default, new Colour(0, 0, 255, 255), PShape.Disk, 0);
        Picture without = Frame(frame, map, Slanted, null, null), with = Frame(frame, map, Slanted, cover, light), again = Frame(frame, map, Slanted, cover, light), after = Frame(frame, map, Slanted, null, null);
        Assert.Equal(with.Rgba, again.Rgba);
        Assert.Equal(without.Rgba, after.Rgba); // the rows of a frame are gone with it
        Vector3 blue = At(with, Slanted, left), black = At(with, Slanted, left + new Vector3(1.5f, 0, 0));
        Assert.True(black.Length() < 12, $"covered: {black}");
        Assert.True(blue.Z > 150 && blue.X < 60, $"light over what covers: {blue}");
        Vector3 brighter = At(with, Slanted, right) - At(without, Slanted, right);
        Assert.True(brighter is { X: > 10, Y: > 10, Z: > 10 }, $"light over the ground: {brighter}");
        Assert.Equal(At(without, Slanted, under), At(with, Slanted, under));
    });

    /// <summary>A square of four corners sinks into the ridge; its cells do not, small or large, and none lies outside the map.</summary>
    [Theory]
    [InlineData(9)]
    [InlineData(24)]
    public void WhatLiesFlatFollowsTheGround(float size) => OnTheMap((frame, map) =>
    {
        var rows = new EffectRows(addsLight: false);
        rows.Flat(new Vector3(29, HeightAt(29) + 0.05f, 32), size, 0.6f, Black, PShape.Disk, 0);
        Assert.Equal(size > 10 ? 1 : 0, rows.Nets.Length);
        var above = From(new Vector3(29, 80, 32), new Vector3(29, Ground, 32));
        Picture without = Frame(frame, map, above, null, null), with = Frame(frame, map, above, rows, null);
        for (int i = 0; i < 64; i++)
        {
            var (sin, cos) = MathF.SinCos(i);
            float far = size / 2 * (i % 8) / 10;
            var place = new Vector3(29 + cos * far, HeightAt(29 + cos * far), 32 + sin * far);
            Assert.True(At(with, above, place).Length() < 12, $"{far} from the middle at {place} the ground shows: {At(with, above, place)}");
            place = new Vector3(29 + cos * size * 0.56f, HeightAt(29 + cos * size * 0.56f), 32 + sin * size * 0.56f);
            Assert.True(Vector3.Distance(At(with, above, place), At(without, above, place)) < 3, $"outside at {place}");
        }
    });

    /// <summary>AheadOf of view.glsl gives the distance in units of the map: a glow 0.4 over the ground has half its light, whatever the camera's height and near plane.</summary>
    [Theory]
    [InlineData(20, 0.5f)]
    [InlineData(20, 5)]
    [InlineData(400, 0.5f)]
    [InlineData(400, 50)]
    public void ASoftEdgeIsAsWideInUnitsAtAnyDistance(float high, float near) => OnTheMap((frame, map) =>
    {
        var (on, soft) = (Lights.Cli, Lights.SoftCli);
        try
        {
            (Lights.Cli, Lights.SoftCli) = (true, true);
            var ground = new Vector3(12, Ground, 32);
            var above = From(ground + new Vector3(0, high, 0), ground);
            Vector3 Light(float over, byte alpha) =>
                At(Frame(frame, map, above, null, Billboard(true, ground + new Vector3(0, over, 0), high / 4, new Colour((byte)120, (byte)120, (byte)120, alpha), PShape.Glow), near), above, ground);
            Vector3 none = Light(-0.1f, 255), half = Light(0.4f, 255), expected = Light(2, 128), whole = Light(2, 255);
            Assert.True(Vector3.Distance(half, expected) < 4, $"0.4 over the ground {half}, half the light {expected}, none {none}, whole {whole}");
            Assert.True(whole.X - half.X > 15 && half.X - none.X > 15, $"none {none}, half {half}, whole {whole}");
        }
        finally { (Lights.Cli, Lights.SoftCli) = (on, soft); }
    });

    /// <summary>(VK6 c) Many fires in one place keep their color: the front ones hide a part of those behind. Added without end they were one white hole over half the screen when a fleet died.</summary>
    [Fact]
    public void ManyFiresInOnePlaceAreNotAWhiteHole() => OnTheMap((frame, map) =>
    {
        Vector3 place = new(20, 14, 32), side = place + new Vector3(3, 0, 0); // 0.6 of the way to the rim: beyond the hot core
        EffectRows Fires(int count)
        {
            var rows = new EffectRows(addsLight: true);
            for (int i = 0; i < count; i++) rows.Billboard(place, 10, 0, default, default, new Colour(255, 120, 40, 255), PShape.Glow, 0);
            return rows;
        }
        Vector3 none = At(Frame(frame, map, Slanted, null, null), Slanted, side), one = At(Frame(frame, map, Slanted, null, Fires(1)), Slanted, side), many = At(Frame(frame, map, Slanted, null, Fires(24)), Slanted, side);
        Assert.True(one.X > none.X + 10 && many.X > 240 && many.X - many.Z > 60, $"ground {none}, one fire {one}, many {many}");
    });

    /// <summary>(VK6 c) Debris is a broken piece, whole for most of its life: no square that the ground shows through.</summary>
    [Fact]
    public void DebrisIsNoPaleSquare() => OnTheMap((frame, map) =>
    {
        Vector3 place = new(16, 14, 32);
        var above = From(place + new Vector3(0, 40, 0), place);
        Picture without = Frame(frame, map, above, null, null);
        int empty = 0;
        for (int piece = 0; piece < 8; piece++)
        {
            var rows = new EffectRows(addsLight: false);
            rows.Billboard(place, 8, 0, default, default, new Colour(0, 0, 0, 110), PShape.Chunk, piece / 8f);
            Picture with = Frame(frame, map, above, rows, null);
            Assert.True(At(with, above, place).Length() < 12, $"piece {piece}: the ground shows through it, {At(with, above, place)}");
            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = place + new Vector3(i % 2 * 7 - 3.5f, 0, i / 2 * 7 - 3.5f);
                if (Vector3.Distance(At(with, above, corner), At(without, above, corner)) < 1) empty++;
            }
        }
        Assert.True(empty > 24, $"{empty} of 32 corners are empty");
    });

    /// <summary>With the laboratory's effects on: they need <see cref="Gfx.Vulkan"/>, which a test without a program does not set, and nothing another test left may turn them off.</summary>
    private static void WithBooks(Action<VulkanFrame, SceneMap> body)
    {
        bool? cli = FxLibrary.Cli;
        using var vulkan = new ShieldsDrawTests.OnVulkan();
        try { FxLibrary.Cli = true; Assert.True(FxLibrary.On); OnTheMap(body); }
        finally { FxLibrary.Cli = cli; }
    }

    private static EffectRows Page(Vector3 place, float size, float page, float heat, Vector3 army = default, bool mirrored = false)
    {
        var rows = new EffectRows(addsLight: false);
        rows.Book(place, size, 0, page, new Colour(90, 90, 90, 255), FxLibrary.Current.Books.IndexOf("esplosione"), mirrored, heat, army);
        return rows;
    }

    /// <summary>A fireball of the laboratory's book: fire while it is young, gone at its last page, the army's colour where a layer asks for it, and the other way round when mirrored.</summary>
    [Fact]
    public void APageOfABookBurnsAndIsGoneAtTheEnd() => WithBooks((frame, map) =>
    {
        Vector3 place = new(16, 16, 32);
        Picture Seen(EffectRows? rows) => Frame(frame, map, Slanted, rows, null);
        Picture without = Seen(null), young = Seen(Page(place, 12, 0.12f, 1));
        Vector3 fire = At(young, Slanted, place), blue = At(Seen(Page(place, 12, 0.12f, 1, new Vector3(0.1f, 0.3f, 1))), Slanted, place);
        Assert.True(fire.X > 180 && fire.X > fire.Z + 60, $"a young fireball: {fire}");
        Assert.True(blue.Z > blue.X, $"with the army's colour: {blue}");
        Vector3 cold = At(Seen(Page(place, 12, 0.12f, 0)), Slanted, place);
        Assert.True(cold.X < fire.X - 60, $"without heat only its smoke: {cold}, with it {fire}");
        Assert.Equal(without.Rgba, Seen(Page(place, 12, 1, 1)).Rgba);
        Assert.NotEqual(young.Rgba, Seen(Page(place, 12, 0.12f, 1, mirrored: true)).Rgba);
    });

    /// <summary>A ball that stands on the ground is not cut off at its middle: its lower half shows before the ground.</summary>
    [Fact]
    public void TheGroundDoesNotCutTheFootOffABook() => WithBooks((frame, map) =>
    {
        Vector3 place = new(16, Ground + 0.5f, 32);
        Picture without = Frame(frame, map, Slanted, null, null), with = Frame(frame, map, Slanted, Page(place, 12, 0.3f, 1), null);
        Vector3 foot = place + Vector3.Transform(new Vector3(0, -1.5f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.Atan2(35, 30)));
        Assert.True(Vector3.Distance(At(with, Slanted, foot), At(without, Slanted, foot)) > 20, $"{At(with, Slanted, foot)} at its foot, the ground {At(without, Slanted, foot)}");
    });

    [Fact]
    public void MoreThanTheRoomHoldsGrowsItOnceAndAllocatesNothingWarm() => OnTheMap((frame, map) =>
    {
        EffectRows cover = new(addsLight: false), light = new(addsLight: true);
        void Fill(int rows)
        {
            cover.Begin();
            light.Begin();
            for (int i = 0; i < rows; i++) cover.Billboard(new Vector3(i % 64, 14, i / 64 % 64), 0.2f, 0, default, default, Black, PShape.Disk, 0);
            for (int i = 0; i < 20; i++) { light.Flat(new Vector3(30, 12, 30), 12, 0, White, PShape.Ring, 0); light.Flat(new Vector3(30, 12, 30), 2, 0, White, PShape.Ring, 0); }
        }
        void Whole(bool measured)
        {
            GameWindow.BeginFrame();
            FrameView.Of(Slanted, 0.5f, 5000, Width, Height);
            long bytes = Allocations.Of(() => { Fill(20000); frame.Scene.EffectsDraw.Upload([cover], [light]); });
            frame.Scene.Record(frame, map, Slanted, 0.5f, 0);
            GameWindow.EndFrame();
            if (measured) Assert.Equal(0, bytes);
        }
        Frame(frame, map, Slanted, cover, light); // the targets of the scene and the books of the laboratory come with the first frame
        int before = frame.Device.LiveResourceCount;
        for (int i = 0; i < 4; i++) Whole(measured: false);
        Assert.Equal(before, frame.Device.LiveResourceCount);
        Whole(measured: true);
        cover.Begin();
        cover.Billboard(new Vector3(20, 14, 32), 4, 0, default, default, Black, PShape.Disk, 0);
        Assert.True(At(Frame(frame, map, Slanted, cover, null), Slanted, new Vector3(20, 14, 32)).Length() < 12);
    });
}
