using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Client.Rendering;

namespace Rts.Client.Tests;

/// <summary>(VK4) The program with <c>--gfx vk --hidden</c>, as a process of its own, on the processor-only driver: no window, no card.
/// No collection: a test here touches nothing shared, so this class and <see cref="VulkanWaterFrameTests"/> run beside each other and the rest.
/// What needs the doors is in <see cref="VulkanDoorTests"/>.</summary>
[Trait("Category", "picture")] // the gate line "picture tests" (tools/test/check.py)
public class VulkanFrameTests
{
    /// <summary>The interface over the menus' moving map and over a game's (VK5): the world in many colours, and in their places the letters of a
    /// button and of the clock, and the picture of the minimap. Every kind of shape by itself: <see cref="InterfaceSheetTests"/>.</summary>
    [Theory]
    [InlineData("--menu")]
    [InlineData("--setup")]
    [InlineData("--settings")]
    [InlineData("--demo")]
    public void ThePictureComesWithoutAWindow(string screen)
    {
        string file = Path.Combine(Path.GetTempPath(), $"rts-vk-{Environment.ProcessId}{screen}.png");
        try
        {
            string output = Run("--gfx", "vk", "--gpu", "cpu", "--hidden", screen, "--nofog", "--seed", "42", "--fixed-clock", "--frames", "3", "--size", "320x200", "--screenshot", file);
            Assert.Contains("validation on", output); // else an exit code of 0 says nothing
            var picture = Png.Load(file);
            Assert.Equal((320, 200), (picture.Width, picture.Height));
            Assert.True(Colours(picture.Rgba) > 2000, output);
            if (screen == "--menu") Assert.True(Letters(70, 25, 165, 13) > 250, $"UNIT DATABASE: {Letters(70, 25, 165, 13)} pixels of letters"); // 394
            else if (screen == "--setup") Assert.True(Letters(30, 26, 110, 16) > 300, $"SKIRMISH: {Letters(30, 26, 110, 16)} pixels of letters");
            else if (screen == "--settings") Assert.True(Letters(55, 8, 110, 16) > 300, $"SETTINGS: {Letters(55, 8, 110, 16)} pixels of letters");
            else
            {
                Assert.True(Letters(230, 2, 50, 14) > 45, $"the clock: {Letters(230, 2, 50, 14)} pixels of letters"); // 73
                int colours = Colours(Part(8, 100, 82, 70));
                Assert.True(colours > 1000, $"the minimap: {colours} colours"); // 2181; 73 with its signs alone
            }

            byte[] Part(int x, int y, int width, int height) =>
                Enumerable.Range(y, height).SelectMany(row => picture.Rgba.AsSpan((row * 320 + x) * 4, width * 4).ToArray()).ToArray();
            int Letters(int x, int y, int width, int height) => Part(x, y, width, height).Chunk(4).Count(p => p[0] > 170 && p[1] > 170 && p[2] > 170);
        }
        finally { File.Delete(file); }
    }

    /// <summary>(VK7) The program draws trees: trunks and the undersides of crowns are darker than any ground; and the picture is the same to the bit when it
    /// is drawn again. A tree beside no tree: <see cref="ScenePropsTests"/>.</summary>
    [Fact]
    public void TreesStandOnTheMapAndAreTheSameTwice()
    {
        const int width = 640, height = 360;
        var pictures = new byte[2][];
        for (int i = 0; i < 2; i++)
        {
            string file = Path.Combine(Path.GetTempPath(), $"rts-vk-{Environment.ProcessId}-trees{i}.png");
            try
            {
                Run("--gfx", "vk", "--gpu", "cpu", "--hidden", "--demo", "--nofog", "--seed", "42", "--fixed-clock", "--frames", "3", "--size", $"{width}x{height}", "--camera", "128,128,60", "--screenshot", file);
                pictures[i] = Png.Load(file).Rgba;
            }
            finally { File.Delete(file); }
        }
        Assert.Equal(pictures[0], pictures[1]);
        int trees = Dark(185, 45), ground = Dark(280, 110); // a group of eleven, and bare grass; both away from units, signs and panels
        Assert.True(trees > 50 && ground == 0, $"{trees} dark pixels where the trees are, {ground} on the grass"); // 98 and 0
        int Dark(int left, int top) => Enumerable.Range(0, 110 * 60).Select(i => ((top + i / 110) * width + left + i % 110) * 4).Count(at => pictures[0][at] + pictures[0][at + 1] + pictures[0][at + 2] < 130);
    }

    /// <summary>(VK5) The empty map: ground in many colours, and the same picture to the bit when it is drawn again.</summary>
    [Fact]
    public void TheEmptyMapIsDrawnAndIsTheSameTwice()
    {
        var pictures = new byte[2][];
        for (int i = 0; i < 2; i++)
        {
            string file = Path.Combine(Path.GetTempPath(), $"rts-vk-{Environment.ProcessId}-map{i}.png");
            try
            {
                Run("--gfx", "vk", "--gpu", "cpu", "--hidden", "--bare", "--demo", "--nofog", "--seed", "42", "--fixed-clock", "--frames", "3", "--size", "320x200", "--camera", "128,128,40", "--screenshot", file);
                pictures[i] = Png.Load(file).Rgba;
            }
            finally { File.Delete(file); }
        }
        Assert.Equal(pictures[0], pictures[1]);
        Assert.True(Colours(pictures[0]) > 2000);
    }

    /// <summary>(VK5) Beside the own base the ground is dark and gray until something has seen it, and only there: the sight around the base is as without fog.</summary>
    [Fact]
    public void TheFogOfWarCoversWhatNothingSees()
    {
        var pictures = new byte[2][];
        for (int i = 0; i < 2; i++)
        {
            string file = Path.Combine(Path.GetTempPath(), $"rts-vk-{Environment.ProcessId}-fog{i}.png");
            try
            {
                Run(["--gfx", "vk", "--gpu", "cpu", "--hidden", "--bare", "--demo", "--seed", "42", "--fixed-clock", "--frames", "30", "--size", "320x200", "--camera", "128,128,300", "--screenshot", file, .. (string[])(i == 0 ? ["--nofog"] : [])]);
                pictures[i] = Png.Load(file).Rgba;
            }
            finally { File.Delete(file); }
        }
        int same = 0, dark = 0;
        for (int i = 0; i < pictures[0].Length; i += 4)
        {
            int open = pictures[0][i] + pictures[0][i + 1] + pictures[0][i + 2], covered = pictures[1][i] + pictures[1][i + 1] + pictures[1][i + 2];
            int x = i / 4 % 320, y = i / 4 / 320;
            if (Math.Abs(open - covered) <= 9) { if (x is >= 65 and < 150 && y is >= 10 and < 74) same++; } // the ground round the own base: the sky beside the map is always the same
            else if (covered < open * 0.6f) dark++;
        }
        Assert.True(same > 2500 && dark > 30000, $"in sight {same}, never seen {dark}"); // 2811 and 36849
    }

    /// <summary>(VK5) Round the map lies the biome's dark, not the black of an empty target; a low camera sees blue sky above the hills.</summary>
    [Fact]
    public void WhereNoGroundIsThereIsSky()
    {
        byte[] above = Picture("above", "--nofog", "--camera", "128,128,700"), low = Picture("low", "--nofog", "--camera", "128,128,40,8");
        Vector3 beside = Mean(above, 0, 60, 40, 80), middle = Mean(above, 130, 60, 60, 80), top = Mean(low, 0, 0, 320, 40), hills = Mean(low, 0, 150, 320, 50);
        Assert.True(beside.Z is > 25 and < 80 && beside.Z > beside.X, $"beside the map {beside}");
        Assert.True(middle.Y > middle.Z + 20, $"the map {middle}");
        Assert.True(top.Z > 150 && top.Z > top.X + 25, $"the sky {top}");
        Assert.True(hills.Y > hills.Z + 20, $"the hills {hills}");
    }

    /// <summary>(VK5) A cloud takes a part of the sun from the ground below it, the waves throw a net of light on the bed beside it; <c>--watersky off</c> has neither.</summary>
    [Fact]
    public void CloudsShadeTheGroundAndWavesLightTheBed()
    {
        string[] coast = ["--nofog", "--preset", "archipelago", "--camera", "30,230,60", "--postfx", "high,bloom=off", "--watersky"]; // the glow of the sun in the water, weaker under a cloud, reaches beyond the map
        byte[] with = Picture("clouds", [.. coast, "on"]), without = Picture("no-clouds", [.. coast, "off"]);
        int darker = 0, brighter = 0;
        for (int i = 0; i < with.Length; i += 4)
        {
            float part = (with[i] + with[i + 1] + with[i + 2]) / (without[i] + without[i + 1] + without[i + 2] + 1f);
            Assert.True(part > 0.6f, $"a cloud leaves {part} of the light: the sky's own stays");
            if (part < 0.95f) darker++;
            if (part > 1.05f) brighter++;
        }
        Assert.True(darker > 2500 && brighter > 10000, $"in the shade {darker}, in the net {brighter}"); // 3946 and 11711; without shade 0, without the net 8119: the rest is foam at the shore
    }

    /// <summary>(VK5) Signs lie where something was explored and nowhere else, green for mass and yellow for hydrocarbon.</summary>
    [Fact]
    public void DepositsShowOnlyWhereSomethingWasExplored()
    {
        string[] view = ["--frames", "30", "--camera", "128,128,300"];
        byte[] open = Picture("signs", [.. view, "--nofog"]), fog = Picture("signs-fog", view);
        var (mass, oil) = Signs(open);
        var (massInFog, oilInFog) = Signs(fog);
        Assert.True(mass.Count > 150 && oil.Count > 60, $"mass {mass.Count}, hydrocarbon {oil.Count}"); // 246 and 109
        Assert.InRange(massInFog.Count, 25, mass.Count / 2); // 59
        Assert.InRange(oilInFog.Count, 10, oil.Count / 2); // 29
        Assert.True(massInFog.IsSubsetOf(mass) && oilInFog.IsSubsetOf(oil), "the fog moves or colours no sign");
    }

    /// <summary>The pixels of a mass sign's green and of a hydrocarbon's yellow.</summary>
    internal static (HashSet<int> Mass, HashSet<int> Oil) Signs(byte[] rgba)
    {
        var (mass, oil) = (new HashSet<int>(), new HashSet<int>());
        for (int i = 0; i < rgba.Length; i += 4)
        {
            int r = rgba[i], g = rgba[i + 1], b = rgba[i + 2];
            if (g > 170 && g > r + 70 && g > b + 50) mass.Add(i);
            else if (r > 190 && g > 140 && b < g - 70) oil.Add(i);
        }
        return (mass, oil);
    }

    /// <summary>(VK5) Lights brighten the ground round their places in their own warm colour and leave the rest as it was.</summary>
    [Fact]
    public void LightsBrightenTheGroundRoundThem()
    {
        string[] view = ["--nofog", "--camera", "128,128,60", "--light-stress", "12", "--lights"];
        byte[] with = Picture("lights", [.. view, "on"]), without = Picture("no-lights", [.. view, "off"]);
        int lit = 0, same = 0;
        Vector3 more = default;
        for (int i = 0; i < with.Length; i += 4)
        {
            var d = new Vector3(with[i] - without[i], with[i + 1] - without[i + 1], with[i + 2] - without[i + 2]);
            Assert.True(d.X >= -3 && d.Y >= -3 && d.Z >= -3, $"a light never darkens: {d}");
            if (d.X > 12) { lit++; more += d; }
            else if (d.X <= 3) same++;
        }
        Assert.True(lit > 9000 && same > 25000, $"lit {lit}, as before {same}"); // 17263 and 38658
        Assert.True(more.X > more.Y * 1.2f && more.Y > more.Z * 1.2f, $"the colour of the light: {more / lit}");
    }

    /// <summary>(VK5) What is brighter than the screen can show glows on what lies round it; the ground at noon alone does not.</summary>
    [Fact]
    public void OnlyWhatIsBrightGlows()
    {
        string[] view = ["--nofog", "--camera", "128,128,60", "--postfx"], lights = ["--light-stress", "120"];
        var noon = Glow(Picture("noon", [.. view, "high", "--biome", "desert"]), Picture("noon-plain", [.. view, "high,bloom=off", "--biome", "desert"])); // the brightest ground
        Assert.True(noon.Glowing < 1200, $"at noon {noon} pixels glow"); // 456; 5106 when the threshold begins at one half
        var bright = Glow(Picture("glow", [.. view, "high", .. lights]), Picture("glow-off", [.. view, "high,bloom=off", .. lights]));
        Assert.True(bright.Glowing > 4000 && bright.InTheDark > 1000, $"{bright}"); // 6774 and 1892
    }

    /// <summary>(VK5) What <see cref="Draw3D"/> draws lies over the world: hills hide a part of the range rings, nothing hides the yellow boxes of the hits.</summary>
    [Fact]
    public void ShapesLieOverTheWorld()
    {
        string[] view = ["--nofog", "--frames", "12", "--camera", "100,100,60,8"];
        byte[] plain = Picture("shapes-none", view), with = Picture("shapes", [.. view, "--hitboxes", "--select", "everything"]);
        int yellow = 0, red = 0, blue = 0, same = 0;
        for (int i = 0; i < with.Length; i += 4)
        {
            var d = new Vector3(with[i] - plain[i], with[i + 1] - plain[i + 1], with[i + 2] - plain[i + 2]);
            if (d.Length() < 3) same++;
            else if (d.X > 20 && d.Y > 20) yellow++;
            else if (d.X > 20 && d.Y < 0) red++;
            else if (d.Z > 20 && d.Z > d.X) blue++;
        }
        string counted = $"yellow {yellow}, red {red}, blue {blue}, as before {same}"; // 366, 399, 294, 62350
        Assert.True(yellow > 330, counted + ": the ground hides boxes"); // 296 then
        Assert.True(red > 250 && blue is > 200 and < 500, counted + ": rings missing, or seen through the hills"); // blue 776 then
        Assert.True(same > 61000, counted);
    }

    /// <summary>(VK5) More shapes in a frame than <see cref="WorldShapes"/> has room for at the start (4096): the 12 edges of 626 units are all there.</summary>
    [Fact]
    public void ACrowdedFrameLosesNoShape()
    {
        string[] view = ["--nofog", "--frames", "12", "--camera", "128,128,150", "--exec", "spawn tank 500 me at 128,128"];
        byte[] plain = Picture("crowd-none", view), with = Picture("crowd", [.. view, "--hitboxes"]);
        int yellow = 0;
        for (int i = 0; i < with.Length; i += 4) yellow += with[i] - plain[i] > 20 && with[i + 1] - plain[i + 1] > 20 ? 1 : 0;
        Assert.True(yellow > 3300, $"yellow {yellow}"); // 3645; 1222 when only the first 4096 are drawn
    }

    /// <summary>Pixels that a glow makes brighter, and those of them that are not bright themselves.</summary>
    internal static (int Glowing, int InTheDark) Glow(byte[] with, byte[] without)
    {
        int glowing = 0, dark = 0;
        for (int i = 0; i < with.Length; i += 4)
        {
            int more = with[i] + with[i + 1] + with[i + 2] - without[i] - without[i + 1] - without[i + 2], most = Math.Max(without[i], Math.Max(without[i + 1], without[i + 2]));
            Assert.True(more >= -2 || most >= 230, $"a glow never darkens: {more}"); // above that the tone map turns the hue instead
            if (more <= 9) continue;
            glowing++;
            if (most < 200) dark++;
        }
        return (glowing, dark);
    }

    /// <summary>The empty map at 320 x 200 on the processor-only driver, always at the same time of the game.</summary>
    internal static byte[] Picture(string name, params string[] args)
    {
        string file = Path.Combine(Path.GetTempPath(), $"rts-vk-{Environment.ProcessId}-{name}.png");
        try
        {
            Run(["--gfx", "vk", "--gpu", "cpu", "--hidden", "--bare", "--demo", "--seed", "42", "--fixed-clock", "--frames", "3", "--size", "320x200", "--screenshot", file, .. args]);
            return Png.Load(file).Rgba;
        }
        finally { File.Delete(file); }
    }

    internal static Vector3 Mean(byte[] rgba, int x, int y, int width, int height, int across = 320)
    {
        Vector3 sum = default;
        for (int i = 0; i < width * height; i++) { int at = ((y + i / width) * across + x + i % width) * 4; sum += new Vector3(rgba[at], rgba[at + 1], rgba[at + 2]); }
        return sum / (width * height);
    }

    internal static int Colours(byte[] rgba) => MemoryMarshal.Cast<byte, uint>(rgba).ToArray().Distinct().Count();

    /// <summary>Exit code 1 = also a message of the validation layer (Gfx.Say).</summary>
    internal static string Run(params string[] args)
    {
        var (exit, output) = Start([], [.. args, "--validation"]); // also in a Release build; without the layer the program ends and names the package
        Assert.True(exit == 0, $"exit code {exit}\n{output}");
        return output;
    }

    internal static (int Exit, string Output) Start((string Name, string Value)[] environment, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Rts.Client.dll"));
        foreach (string a in args) start.ArgumentList.Add(a);
        foreach (var (name, value) in environment) start.Environment[name] = value;
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(120_000)) { process.Kill(); Assert.Fail("no end after two minutes"); }
        return (process.ExitCode, output.Result + errors.Result);
    }
}
