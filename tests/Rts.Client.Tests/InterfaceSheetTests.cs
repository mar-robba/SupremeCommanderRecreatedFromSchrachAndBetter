using System.Numerics;
using System.Runtime.CompilerServices;
using Rts.Client.UI;
using Rts.Gpu;
using Rts.Gpu.Tests;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client.Tests;

/// <summary>
/// (VK4) <see cref="VulkanDraw2D"/> on the processor-only driver, without a window. The sheet has every call of <see cref="Draw2D"/>, thin and thick, small and
/// large, at two scales of the card, against pictures kept in git: no pixel may differ. After looking at the new pictures:
/// <c>RTS_GPU_BLESS=1 dotnet test tests/Rts.Client.Tests --filter InterfaceSheet</c>.
/// </summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
public class InterfaceSheetTests
{
    private static readonly Colour Ground = new(24, 32, 44, 255), Ice = new(150, 205, 255, 255), Amber = new(255, 190, 70, 255), Red = new(230, 70, 60, 255), Glass = new(90, 200, 120, 110), Blue = new(0, 0, 255, 255);

    /// <summary>Opens a window that is only a size, runs the body and closes it. One message of the validation layer fails the test.</summary>
    internal static void Run(int width, int height, Action<VulkanFrame> body, float scale = 1, SizeOnlyWindow? window = null)
    {
        lock (UnitGpu.Alone) RunAlone(width, height, body, window ?? new SizeOnlyWindow { CardScale = scale });
    }

    private static void RunAlone(int width, int height, Action<VulkanFrame> body, SizeOnlyWindow size)
    {
        var faults = new List<string>();
        var (window, draw) = (GameWindow.Backend, Draw2D.Backend);
        var flat = new VulkanDraw2D();
        var options = new GpuOptions
        {
            Kind = GpuKind.Cpu, Validation = GpuValidation.Required, OnMessage = m => { if (m.Validation || m.Severity == GpuSeverity.Error || m.Text.Contains("made after loading")) lock (faults) faults.Add(m.Text); },
        };
        try
        {
            GameWindow.Backend = new VulkanWindow(size, options, flat);
            Draw2D.Backend = flat;
            GameWindow.Open(width, height, "");
            Rendering.ShadowMap.Frame += 3; // the clouds no longer follow the game clock that another test left (WaterSky.CloudTime)
            try { body(Gfx.Frame); }
            finally { GameWindow.Close(); }
        }
        finally { (GameWindow.Backend, Draw2D.Backend) = (window, draw); }
        Assert.True(faults.Count == 0, "messages of the validation layer:\n" + string.Join("\n", faults));
    }

    /// <summary>One frame, read at its end.</summary>
    internal static Picture Frame(VulkanFrame frame, Action draw)
    {
        GameWindow.BeginFrame();
        Draw2D.Clear(Ground);
        draw();
        var picture = frame.ReadScreen();
        GameWindow.EndFrame();
        return picture;
    }

    private static TrueTypeFont Font(string file) => TrueTypeFont.Load(File.ReadAllBytes(Path.Combine(Root(), "data", "fonts", file)))!;

    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
    private static string References => Path.Combine(Root(), "tests", "Rts.Client.Tests", "Fixtures", "interface");

    private static Picture Checks(int side, Colour a, Colour b)
    {
        var picture = new Picture(side, side);
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++) picture[x, y] = (x + y) % 2 == 0 ? a : b;
        return picture;
    }

    private static void Sheet(VulkanFrame frame)
    {
        var letters = new Dictionary<int, FlatLetters>();
        foreach (int size in new[] { 10, 13, 16 }) letters[size] = Draw2D.MakeLetters(FontAtlas.Coverage(Font(UiFont.RegularFile), size, UiFont.Codepoints));
        var builtIn = Draw2D.MakeLetters(FontAtlas.BuiltIn);
        var (regular, bold) = Draw2D.MakeDistanceLetters(
            FontAtlas.Distance(Font(UiFont.RegularFile), UiFont.SdfBaseSize, UiFont.Codepoints, UiFont.SdfAtlasPadding),
            FontAtlas.Distance(Font(UiFont.BoldFile), UiFont.SdfBaseSize, UiFont.Codepoints, UiFont.SdfAtlasPadding))!.Value;

        // Rectangles
        Draw2D.Rectangle(4, 4, 1, 20, Ice);
        Draw2D.Rectangle(8, 4, 2, 20, Ice);
        Draw2D.RectangleV(new Vector2(14.5f, 4.5f), new Vector2(10, 19), Glass);
        Draw2D.RectangleRec(new RectF(28, 4, 16.25f, 20), Amber);
        Draw2D.RectangleLinesEx(new RectF(48, 4, 24, 20), 1, Ice);
        Draw2D.RectangleLinesEx(new RectF(76, 4, 24, 20), 3, Glass);
        Draw2D.RectangleLinesEx(new RectF(104, 4, 6, 20), 9, Red);
        Draw2D.RectangleGradientV(114, 4, 24, 20, Ice, Red);
        Draw2D.RectangleGradientH(142, 4, 24, 20, Amber, Colour.Blank);
        Draw2D.Rectangles([new FlatRect(170, 4, 6, 6, Red), new FlatRect(178, 4, 6, 6, Amber), new FlatRect(174, 7, 6, 12, Glass)]);

        // Lines
        Draw2D.Line(4, 30, 40, 30, Ice);
        Draw2D.Line(4, 34, 4, 60, Ice);
        Draw2D.Line(8, 34, 40, 60, Ice);
        Draw2D.Line(40, 36, 10, 44, Amber);
        Draw2D.LineV(new Vector2(46.5f, 34), new Vector2(46.5f, 60), Ice);
        Draw2D.LineV(new Vector2(50, 60), new Vector2(62, 30), Ice);
        float at = 66;
        foreach (float thick in new[] { 0.5f, 1, 1.5f, 2, 3, 6 })
        {
            Draw2D.LineEx(new Vector2(at, 32), new Vector2(at + 14, 58), thick, thick < 3 ? Ice : Glass);
            Draw2D.LineEx(new Vector2(at + 5, 32), new Vector2(at + 18, 32), thick, Amber);
            at += 20;
        }
        Draw2D.LineEx(new Vector2(190, 32), new Vector2(190, 58), 2, Red);

        // Triangles, fans, polygons
        Draw2D.Triangle(new Vector2(14, 66), new Vector2(4, 86), new Vector2(26, 82), Ice);
        Draw2D.Triangle(new Vector2(14, 66), new Vector2(26, 82), new Vector2(4, 86), Red); // clockwise: nothing
        Draw2D.Triangle(new Vector2(32, 66), new Vector2(30, 71), new Vector2(35, 70), Amber);
        Draw2D.Triangle(new Vector2(52, 66), new Vector2(40, 86), new Vector2(52, 86), Glass);
        Draw2D.TriangleFan([new Vector2(68, 76), new Vector2(80, 76), new Vector2(76, 67), new Vector2(68, 64), new Vector2(60, 67), new Vector2(57, 76), new Vector2(68, 87)], 7, Glass);
        Draw2D.Poly(new Vector2(94, 76), 3, 10, -90, Ice);
        Draw2D.Poly(new Vector2(116, 76), 4, 10, 45, Amber);
        Draw2D.Poly(new Vector2(138, 76), 6, 10, 0, Glass);
        Draw2D.Poly(new Vector2(154, 76), 4, 3, 0, Red);
        Draw2D.Poly(new Vector2(176, 76), 8, 11, 22.5f, Ice);

        // Circles and rings
        at = 6;
        foreach (float radius in new[] { 0.5f, 1, 1.5f, 2, 3, 5, 10 })
        {
            Draw2D.CircleV(new Vector2(at, 102), radius, radius < 5 ? Ice : Glass);
            Draw2D.CircleLinesV(new Vector2(at, 122), radius, Amber);
            at += 2 * radius + 6;
        }
        Draw2D.Ring(new Vector2(104, 112), 14, 18, 0, 360, 32, Ice);
        Draw2D.Ring(new Vector2(104, 112), 8, 9, 0, 360, 32, Amber);
        Draw2D.Ring(new Vector2(142, 112), 10, 17, -90, 30, 32, Glass);
        Draw2D.Ring(new Vector2(142, 112), 6, 7.5f, 90, 360, 32, Red);
        Draw2D.Ring(new Vector2(142, 112), 0, 4, 200, 290, 32, Ice);
        Draw2D.Ring(new Vector2(176, 112), 12, 16, 300, 420, 32, Amber);
        Draw2D.Ring(new Vector2(176, 112), 12, 16, 270, 90, 32, Glass);

        // Pictures
        var checks = Checks(8, Ice, Red);
        var (nearest, smooth, small) = (Draw2D.MakeTexture(checks, Smoothing.None), Draw2D.MakeTexture(checks), Draw2D.MakeTexture(Checks(64, Colour.White, Colour.Blank), Smoothing.Mipmaps));
        Draw2D.Texture(nearest, nearest.Whole, new RectF(4, 138, 32, 32), Colour.White);
        Draw2D.Texture(smooth, smooth.Whole, new RectF(40, 138, 32, 32), Colour.White);
        Draw2D.Texture(smooth, new RectF(2, 2, 3, 4), new RectF(76, 138, 24, 32), Glass);
        Draw2D.Texture(smooth, smooth.Whole, new RectF(104, 138, 8, 8), Colour.White);
        Draw2D.Texture(small, small.Whole, new RectF(116, 138, 20, 20), Amber);
        Draw2D.Texture(small, new RectF(0, 0, 8, 8), new RectF(104, 150, 8, 8), Colour.White);
        Draw2D.Texture(default, default, new RectF(116, 160, 20, 20), Red); // none: nothing
        var fog = frame.Device.CreateTexture("test", "fog", 4, 4, GpuFormat.Rgba8, GpuTextureUse.Sampled);
        byte[] seen = new byte[64];
        for (int i = 0; i < 16; i++) seen[4 * i] = (byte)(i % 4 * 85);
        frame.Device.UploadTexture(fog, seen);
        Draw2D.Rectangle(140, 138, 48, 32, Amber);
        ((VulkanDraw2D)Draw2D.Backend).FogOfMinimap(frame.Device.NumberOf(fog), new RectF(140, 138, 48, 32));

        // Letters
        float down = 176;
        foreach (var (size, one) in letters) { Draw2D.Text(one, $"Mass +{size} àèìòù 100%", new Vector2(4, down), size, Colour.White); down += size + 3; }
        Draw2D.Text(builtIn, "No font: 0123 WASD", new Vector2(4, down), 10, Amber);
        Draw2D.Text(builtIn, "No font", new Vector2(110, down), 20, Amber);
        Draw2D.Text(regular, "Commander 20\nsecond line", new Vector2(4, 238), 20, Ice);
        Draw2D.Text(bold, "Bold 28", new Vector2(4, 284), 28, Colour.White);
        Draw2D.Text(regular, "48 px", new Vector2(130, 262), 48, Glass);
        Draw2D.Text(bold, "Ag", new Vector2(204, 176), 72, Amber);

        // Scissors: cut, empty, outside, and the order across them
        Draw2D.BeginScissor(204, 4, 40, 40);
        Draw2D.Rectangle(200, 0, 100, 100, new Colour(60, 80, 110, 255));
        Draw2D.CircleV(new Vector2(240, 40), 20, Ice);
        Draw2D.Text(letters[13], "cut here", new Vector2(208, 6), 13, Colour.White);
        Draw2D.EndScissor();
        Draw2D.BeginScissor(204, 50, 0, 30);
        Draw2D.Rectangle(200, 50, 50, 50, Red);
        Draw2D.EndScissor();
        Draw2D.BeginScissor(270, -10, 200, 40);
        Draw2D.Rectangle(260, -20, 200, 100, Glass);
        Draw2D.EndScissor();
        Draw2D.CircleV(new Vector2(244, 44), 6, Red);
        Draw2D.BeginBlend(Blend.Alpha);
        Draw2D.Rectangle(250, 60, 30, 30, Glass);
        Draw2D.EndBlend();
        Draw2D.Rectangle(265, 75, 30, 30, Glass);

        // Freed while this frame still draws them
        foreach (var texture in new[] { nearest, smooth, small }) Draw2D.Free(texture);
        foreach (var one in letters.Values.Concat([builtIn, regular, bold])) Draw2D.Free(one);
        frame.Device.Destroy(fog);
    }

    [Theory]
    [InlineData(1f, "sheet")]
    [InlineData(1.5f, "sheet-150")]
    public void EveryCallIsItsReference(float scale, string name)
    {
        Picture first = null!, second = null!;
        string driver = "";
        Run(300, 320, frame =>
        {
            driver = $"{frame.Device.Adapter.Name}, {frame.Device.Adapter.Driver}";
            int before = frame.Device.LiveResourceCount;
            first = Frame(frame, () => Sheet(frame));
            second = Frame(frame, () => Sheet(frame));
            Assert.Equal(before, frame.Device.LiveResourceCount);
        }, scale);
        Assert.Equal((int)(300 * scale), first.Width);
        Assert.True(Different(first, second) == 0, $"two frames differ in {Different(first, second)} pixels");

        string reference = Path.Combine(References, name + ".png"), madeWith = Path.Combine(References, "driver.txt");
        if (Environment.GetEnvironmentVariable("RTS_GPU_BLESS") == "1")
        {
            Directory.CreateDirectory(References);
            Png.Save(first, reference);
            File.WriteAllText(madeWith, driver + "\n");
            Assert.Fail($"'{name}' has a new reference: look at it, then run again without RTS_GPU_BLESS");
        }
        var expected = Png.Load(reference);
        Assert.Equal((expected.Width, expected.Height), (first.Width, first.Height));
        if (Different(first, expected) == 0) return;
        string drawn = Path.Combine(AppContext.BaseDirectory, name + "-drawn.png");
        Png.Save(first, drawn);
        Assert.Fail($"'{name}' differs from its reference in {Different(first, expected)} pixels: look at {drawn}. This driver: {driver}. The references were made with: {File.ReadAllText(madeWith).Trim()}.");
    }

    private static int Different(Picture a, Picture b) =>
        Enumerable.Range(0, a.Rgba.Length / 4).Count(i => !a.Rgba.AsSpan(i * 4, 4).SequenceEqual(b.Rgba.AsSpan(i * 4, 4)));

    /// <summary>More than the first room holds, in the order they come: each pixel is drawn red first and with its own colour after.</summary>
    [Fact]
    public void ManyShapesGrowTheRoomAndKeepTheirOrder() => Run(120, 100, frame =>
    {
        var picture = Frame(frame, () =>
        {
            for (int pass = 0; pass < 2; pass++)
                for (int y = 0; y < 100; y++)
                    for (int x = 0; x < 120; x++) Draw2D.Rectangle(x, y, 1, 1, pass == 0 ? Colour.Red : new Colour(x, y, 7, 255));
        });
        for (int y = 0; y < 100; y++)
            for (int x = 0; x < 120; x++) Assert.Equal(new Colour(x, y, 7, 255), picture[x, y]);
    });

    /// <summary>A panel that is too low for what it holds gives its last field a height below 0: such a box is not drawn, as on OpenGL, and does not cover what lies above it.</summary>
    [Fact]
    public void ABoxWithASideBelowZeroIsNotDrawn() => Run(32, 16, frame =>
    {
        var picture = Frame(frame, () =>
        {
            Draw2D.Rectangle(0, 0, 32, 16, Colour.Red);
            Draw2D.RectangleRec(new RectF(0, 12, 16, -8), Blue);
            Draw2D.RectangleGradientV(16, 12, 8, -8, Blue, Blue);
            Draw2D.RectangleGradientH(32, 0, -8, 12, Blue, Blue);
        });
        foreach (int x in (ReadOnlySpan<int>)[4, 20, 28]) Assert.Equal(Colour.Red, picture[x, 8]);
    });

    /// <summary>A texture freed in the frame that draws it keeps its place on the card; the one made after it gets our number again, not its picture.</summary>
    [Fact]
    public void ATextureFreedInItsFrameIsStillDrawn() => Run(32, 16, frame =>
    {
        var red = Draw2D.MakeTexture(new Picture(4, 4, Colour.Red));
        var picture = Frame(frame, () =>
        {
            Draw2D.Texture(red, red.Whole, new RectF(0, 0, 16, 16), Colour.White);
            Draw2D.Free(red);
            var blue = Draw2D.MakeTexture(new Picture(4, 4, Blue));
            Assert.Equal(red.Number, blue.Number);
            Draw2D.Texture(blue, blue.Whole, new RectF(16, 0, 16, 16), Colour.White);
            Draw2D.Free(blue);
        });
        Assert.Equal((Colour.Red, Blue), (picture[8, 8], picture[24, 8]));
    });

    /// <summary>A screenshot in the middle of a frame: what comes after it is drawn over the same picture, inside the scissor that was open.</summary>
    [Fact]
    public void AScreenshotInTheMiddleKeepsPictureAndScissor() => Run(40, 20, frame =>
    {
        var picture = Frame(frame, () =>
        {
            Draw2D.Rectangle(0, 0, 10, 20, Colour.Red);
            Draw2D.BeginScissor(10, 0, 10, 20);
            Assert.Equal((Colour.Red, Ground), (frame.ReadScreen() is var half ? half[5, 5] : default, half[15, 5]));
            Draw2D.Rectangle(0, 0, 40, 20, Blue);
            Draw2D.EndScissor();
        });
        Assert.Equal((Colour.Red, Blue, Ground), (picture[5, 5], picture[15, 5], picture[25, 5]));
    });

    /// <summary>(VK8) F12 writes what the player sees into the folder the game was started from, as raylib does; two presses are two files, and one
    /// that was there stays (raylib writes over it).</summary>
    [Fact]
    public void EachPressOfF12IsAPictureOfItsOwn()
    {
        using var keys = new FakeInput();
        string before = Directory.GetCurrentDirectory(), folder = Directory.CreateTempSubdirectory("rts-f12-").FullName;
        try
        {
            Directory.SetCurrentDirectory(folder);
            File.WriteAllText("screenshot000.png", "older");
            Run(40, 20, _ =>
            {
                foreach (var seen in new[] { Colour.Red, Blue })
                {
                    GameWindow.BeginFrame();
                    Draw2D.Rectangle(0, 0, 40, 20, seen);
                    keys.Press(Key.F12);
                    GameWindow.EndFrame();
                    keys.NextFrame();
                    GameWindow.BeginFrame(); // not pressed: no file
                    GameWindow.EndFrame();
                }
            });
            Assert.Equal(["screenshot000.png", "screenshot001.png", "screenshot002.png"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());
            Assert.Equal("older", File.ReadAllText("screenshot000.png"));
            Assert.Equal((Colour.Red, Blue), (Png.Read(File.ReadAllBytes("screenshot001.png"))[5, 5], Png.Read(File.ReadAllBytes("screenshot002.png"))[5, 5]));
        }
        finally { Directory.SetCurrentDirectory(before); Directory.Delete(folder, recursive: true); }
    }

    /// <summary>Sizes of letters that come and go while the game runs, and a map preview written at every frame: the device holds no more at the end.</summary>
    [Fact]
    public void FontsAndPicturesOfARunningGameLeaveNothing() => Run(64, 32, frame =>
    {
        var font = Font(UiFont.RegularFile);
        var map = Draw2D.MakeTexture(new Picture(16, 16, Colour.Black));
        int before = frame.Device.LiveResourceCount;
        for (int i = 0; i < 40; i++)
        {
            var shade = new Colour(6 * i, 10, 20, 255);
            var letters = Draw2D.MakeLetters(FontAtlas.Coverage(font, 8 + i % 12, UiFont.Codepoints));
            var picture = Frame(frame, () =>
            {
                Draw2D.WriteTexture(map, Enumerable.Repeat(shade, 256).ToArray());
                Draw2D.Texture(map, map.Whole, new RectF(0, 0, 32, 32), Colour.White);
                Draw2D.Text(letters, "W", new Vector2(40, 4), 8 + i % 12, Colour.White);
            });
            Draw2D.Free(letters);
            Assert.Equal(shade, picture[16, 16]);
            Assert.Contains(Enumerable.Range(0, 24 * 32), p => picture[40 + p % 24, p / 24].R > 150);
        }
        Assert.Equal(before, frame.Device.LiveResourceCount);
        long memory = frame.Device.MemoryByOwner().Single(m => m.Owner == "interface").Bytes;
        Assert.True(memory < 2 << 20, $"{memory} bytes");
    });

    [Fact]
    public void AFrameOfTheInterfaceAllocatesNothing() => Run(640, 360, frame =>
    {
        var letters = Draw2D.MakeLetters(FontAtlas.Coverage(Font(UiFont.RegularFile), 13, UiFont.Codepoints));
        void Draw()
        {
            for (int i = 0; i < 5000; i++) Draw2D.Rectangle(i % 600, i / 20, 8, 3, Glass);
            for (int i = 0; i < 50; i++) Draw2D.Text(letters, "forty letters of a line of the interface", new Vector2(4, 7 * i), 13, Colour.White);
            Draw2D.BeginScissor(0, 0, 10, 10);
            Draw2D.EndScissor();
        }
        void Whole()
        {
            GameWindow.BeginFrame();
            Draw2D.Clear(Ground);
            Draw();
            GameWindow.EndFrame();
        }
        for (int i = 0; i < 4; i++) Whole();
        GameWindow.BeginFrame();
        Draw2D.Clear(Ground);
        long bytes = Allocations.Of(() => { Draw2D.Clear(Ground); Draw(); });
        GameWindow.EndFrame();
        Assert.Equal(0, bytes);
    });

    [Fact]
    public void AWayToBlendItDoesNotHaveIsRefused() => Assert.Throws<NotSupportedException>(() => new VulkanDraw2D().BeginBlend(Blend.Additive));

    /// <summary>The structures of the game's own shaders; those of the laboratory: SharedStructTests in Rts.Gpu.Tests.</summary>
    [Fact]
    public void TheStructuresOfTheShadersAreTheirTwins()
    {
        var types = typeof(VulkanDraw2D).Assembly.GetTypes().Where(t => t.IsValueType).ToLookup(t => t.Name);
        var compared = new HashSet<string>();
        var (wrong, without) = (new List<string>(), new SortedSet<string>());
        foreach (var (shader, structure) in SpirvStructs.Shared(typeof(VulkanDraw2D).Assembly))
        {
            var named = types[structure.Name].ToList();
            if (named.Count > 1) named.RemoveAll(t => t.Namespace != typeof(ShaderData.View).Namespace); // the model studio has a View too
            if (named is not [var twin]) { without.Add(structure.Name); continue; }
            wrong.AddRange(SpirvStructs.Differences(structure, twin).Select(d => $"{shader}: {d}"));
            compared.Add(structure.Name);
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        string[] all = ["FlatShape", "FlatParameters", "View", "Sun", "Fog", "Sky", "Lights", "Ground", "GroundCorner", "GroundPiece", "Deposit", "GroundParameters", "DepositParameters", "SkyParameters", "WorldShape", "WorldShapeParameters",
            "BloomParameters", "CompositeParameters", "EffectRow", "EffectParameters", "ShieldRow", "ShieldParameters",
            "WakeGrid", "WakeStamp", "WakeParameters", "Water", "WaterTile", "WaterParameters", "BehindParameters", "MirrorParameters", "SkyPictureParameters", "PropRow", "PropCorner", "PropParameters",
            "StageScene", "StageCorner", "StageParameters", "WreckRow", "WreckParameters", "MarkLook", "MarkContact", "MarksParameters"];
        Assert.True(!all.Except(compared).Any(), "in no shader, or without one C# struct of their name: " + string.Join(" ", all.Except(compared)));
        without.Remove("Box"); // of the test's boxes: two more structs of C# have that name
        Assert.True(without.Count == 0, "structures of shaders without one C# struct of their name: " + string.Join(" ", without));
    }
}
