using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Client.Rendering;

namespace Rts.Client.Tests;

/// <summary>(VK4) The program with <c>--gfx vk --hidden</c>, as a process of its own, on the processor-only driver: no window, no card.</summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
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
    private static (HashSet<int> Mass, HashSet<int> Oil) Signs(byte[] rgba)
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

    /// <summary>(VK6) Water lies over its bed and ends at the shore; lava glows. Low has its cheap water without waves at the shore, and in the
    /// fog of war it is dark and gray. The same picture to the bit when it is drawn again.</summary>
    [Fact]
    public void WaterLiesOverItsBed()
    {
        string[] view = ["--preset", "archipelago", "--camera", "100,128,200"], open = [.. view, "--nofog"];
        byte[] water = Picture("water", open), lava = Picture("lava", [.. open, "--biome", "lava"]), low = Picture("water-low", [.. open, "--watersky", "off"]), fog = Picture("water-fog", [.. view, "--frames", "30"]);
        Assert.Equal(water, Picture("water-again", open));
        Vector3 At(byte[] picture) => Mean(picture, 280, 85, 20, 15); // deep, and no cloud or sun in it
        int waves = 0;
        for (int i = 0; i < water.Length; i += 4)
        {
            if (water[i] + water[i + 1] + water[i + 2] > low[i] + low[i + 1] + low[i + 2] + 30) waves++;
        }
        string counted = $"deep {At(water)}, lava {At(lava)}, low {At(low)}, fog {At(fog)}, waves at the shore {waves}";
        // deep 26 52 81, lava 255 110 23, low 26 52 80, fog 13 14 17, 6446 pixels
        Assert.True(At(water) is { X: < 45, Z: > 60 and < 120 } deep && deep.Z > deep.X * 2, counted);
        Vector3 shallow = Mean(water, 225, 90, 12, 8); // the bed through the water, less of its red than of its blue
        Assert.True(shallow.Y > shallow.X * 1.45f && shallow.Z > shallow.Y, $"shallow {shallow}"); // 58 94 102; 67 90 98 when every color passes alike
        Assert.True(At(low) is { X: < 45, Z: > 60 and < 120 }, counted);
        Assert.True(At(lava) is { X: > 200, Y: < 190, Z: < 70 }, counted);
        Assert.True(At(fog) is { X: < 20, Z: > 8 and < 25 }, counted + ": the fog of war shows water nobody has seen");
        Assert.True(waves is > 3000 and < 12000, counted);
    }

    /// <summary>(VK6) Lights shine on the water itself, not only on the bed that shows through it: counted where the water is deep.</summary>
    [Fact]
    public void LightsShineOnDeepWater()
    {
        string[] view = ["--nofog", "--preset", "archipelago", "--camera", "215,145,60", "--light-stress", "12", "--lights"];
        byte[] with = Picture("water-lights", [.. view, "on"]), without = Picture("water-no-lights", [.. view, "off"]);
        int deep = 0, lit = 0;
        for (int i = 0; i < with.Length; i += 4)
        {
            if (without[i] >= 45 || without[i + 2] <= 60 || without[i + 2] <= 2 * without[i]) continue;
            deep++;
            if (with[i] - without[i] > 9) lit++;
        }
        Assert.True(deep > 12000 && lit > 500, $"deep {deep}, lit {lit}"); // 17160 and 884
    }

    /// <summary>(VK6) The sky lies in the water the right way round: beside the plain sky of Low, the glow round the sun is seen where the sun is mirrored, on the left, and not in the deep water on the right.</summary>
    [Fact]
    public void TheWaterMirrorsTheSky()
    {
        string[] view = ["--nofog", "--preset", "archipelago", "--camera", "40,200,60", "--postfx", "high,bloom=off", "--watersky"];
        byte[] with = Picture("mirror-sky", [.. view, "on"]), plain = Picture("mirror-plain", [.. view, "off"]);
        float More(int x, int width) => Vector3.Dot(Mean(with, x, 80, width, 120) - Mean(plain, x, 80, width, 120), Vector3.One);
        float left = More(80, 40), right = More(240, 80);
        Assert.True(left > 7 && right is > -5 and < 15, $"more light than the plain sky: left {left}, right {right}"); // 12 and 4; turned round 0 and 34
    }

    /// <summary>A shipyard in the water: its pier ends in it, its slipway lies under it. The spawn needs a tick.</summary>
    private static readonly string[] Shipyard = ["--nofog", "--frames", "12", "--preset", "archipelago", "--postfx", "high,bloom=off", "--exec", "spawn uef_t1_naval_factory 1 at 168,128"];

    /// <summary>(VK6, R4) A tower that stands in the water is seen in it, as far down as it stands up and nowhere else: less blue there than with the plain water, which mirrors no thing.
    /// The same to the last row of the screen, also when the world is drawn smaller than an odd window (241 x 152 of 321 x 203).</summary>
    [Fact]
    public void TheWaterMirrorsWhatStandsInIt()
    {
        string[] whole = [.. Shipyard, "--camera", "168,134,9,12", "--watersky"];
        byte[] with = Picture("mirror-tower", [.. whole, "on"]), plain = Picture("mirror-tower-plain", [.. whole, "off"]);
        float Blue(int x, int y, int width, int height) => Mean(with, x, y, width, height).Z - Mean(plain, x, y, width, height).Z;
        // The tower goes from row 14 down to the pier's water line in row 80: mirrored it ends at about 124.
        float tower = Blue(58, 86, 18, 30), below = Blue(58, 130, 60, 20), beside = Blue(285, 86, 30, 30);
        Assert.True(tower < -35 && MathF.Abs(below) < 8 && MathF.Abs(beside) < 5, $"more blue than the plain water: in the mirrored tower {tower}, below it {below}, beside it {beside}"); // -56, 4 and 1

        string[] smaller = [.. Shipyard, "--camera", "163,125,12,8", "--size", "321x203", "--render-scale", "0.75", "--watersky"];
        with = Picture("mirror-odd", [.. smaller, "on"]);
        plain = Picture("mirror-odd-plain", [.. smaller, "off"]);
        float last = Mean(with, 180, 202, 80, 1, 321).Z - Mean(plain, 180, 202, 80, 1, 321).Z;
        Assert.True(last < -11, $"more blue than the plain water in the mirrored tower, last row: {last}"); // -26; 0 to -6 when the water reads beyond what was drawn
    }

    /// <summary>(VK6) The foam behind ships lies on the water as wide as it was laid and nowhere else, and in the fog of war it is as dark as the water round it.</summary>
    [Fact]
    public void FoamLiesOnTheWaterAndIsDarkInTheFogOfWar()
    {
        string[] view = ["--preset", "archipelago", "--camera", "215,145,60"], open = [.. view, "--nofog"], fog = [.. view, "--frames", "30"], wake = ["--wake", "215,145,8"];
        byte[] with = Picture("wake", [.. open, .. wake]), without = Picture("no-wake", open), dark = Picture("wake-fog", [.. fog, .. wake]), none = Picture("no-wake-fog", fog);
        static float More(byte[] a, byte[] b, int x) => (Mean(a, x, 75, 20, 20) - Mean(b, x, 75, 20, 20)).Y;
        string counted = $"foam {More(with, without, 150)}, beside it {More(with, without, 200)}, in the fog {More(dark, none, 150)}, beside it {More(dark, none, 200)}"; // 149, 0, 21, 0
        Assert.True(More(with, without, 150) > 100 && MathF.Abs(More(with, without, 200)) < 0.5f, counted);
        Assert.True(More(dark, none, 150) is > 8 and < 40 && MathF.Abs(More(dark, none, 200)) < 0.5f, counted);
    }

    /// <summary>(VK6 c) Foam shows no grid: from above, no row of the picture has many more edges than another. The cells of a single size of noise along the
    /// axes of the map have none on their borders and most between them.</summary>
    [Fact]
    public void FoamIsNoMosaicOfSquares()
    {
        byte[] foam = Picture("foam-above", "--preset", "archipelago", "--nofog", "--camera", "215,145,12,85", "--wake", "215,145,30");
        double[] edges = [.. Enumerable.Range(50, 100).Select(y => Enumerable.Range(20, 280).Average(x => (double)Math.Abs(foam[((y + 1) * 320 + x) * 4 + 1] - foam[((y - 1) * 320 + x) * 4 + 1])))];
        double mean = edges.Average(), spread = Math.Sqrt(edges.Average(e => (e - mean) * (e - mean))) / mean;
        Assert.True(mean > 2 && spread < 0.27, $"edges of a row {mean}, their spread {spread}");
    }

    /// <summary>(VK6 c) From so far above that every wave is finer than a pixel, the sun lies on the sea as a wide pale light, not as one white mirror from shore to shore.</summary>
    [Fact]
    public void TheSunOnTheSeaFromFarAboveIsNoSnow()
    {
        byte[] far = Picture("sun-far", "--preset", "archipelago", "--map", "1024", "--nofog", "--camera", "512,512,700");
        int white = 0;
        for (int i = 0; i < far.Length; i += 4) if (Math.Min(far[i], Math.Min(far[i + 1], far[i + 2])) > 235) white++;
        Vector3 sun = Mean(far, 8, 15, 12, 12), away = Mean(far, 205, 118, 12, 12);
        Assert.True(white < 20 && sun.X > away.X + 25, $"{white} white pixels, the sea in the sun {sun}, away from it {away}");
    }

    /// <summary>(VK6) The waves bend what lies under the water: the straight end of a slipway under it is not straight any more.</summary>
    [Fact]
    public void WavesBendWhatLiesUnderWater()
    {
        byte[] picture = Picture("bent", [.. Shipyard, "--camera", "172.8,128,5,85"]);
        const int From = 36, Rows = 134, Between = 170; // the slipway is dark, 95 in all, the bed beside it 230
        var edge = new float[Rows]; // where the slipway ends in each row, between two pixels
        for (int i = 0; i < Rows; i++)
        {
            int Light(int x) { int at = ((From + i) * 320 + x) * 4; return picture[at] + picture[at + 1] + picture[at + 2]; }
            int x = 140;
            while (x < 190 && !(Light(x) <= Between && Light(x + 1) > Between)) x++;
            Assert.True(x < 190, $"no edge in row {From + i}");
            edge[i] = x + (float)(Between - Light(x)) / (Light(x + 1) - Light(x));
        }
        float middle = (Rows - 1) / 2f, mean = edge.Average(), slope = edge.Select((x, i) => (i - middle) * (x - mean)).Sum() / edge.Select((_, i) => (i - middle) * (i - middle)).Sum();
        float most = edge.Select((x, i) => MathF.Abs(x - mean - slope * (i - middle))).Max();
        Assert.True(most is > 0.5f and < 3, $"at most {most} pixels beside the straight line"); // 1.0; 0.15 when nothing is bent
    }

    /// <summary>(VK6) What stands before the water is never seen in it, however the waves bend: from above, none of the pier's blue in the water beside its end.</summary>
    [Fact]
    public void WhatStandsBeforeTheWaterIsNotSeenInIt()
    {
        byte[] picture = Picture("before-water", [.. Shipyard, "--camera", "172,128,10,85"]);
        int Blue(int x, int y) { int at = (y * 320 + x) * 4; return picture[at + 2] - picture[at + 1]; }
        Assert.True(Blue(183, 20) > 20, "no pier there");
        int blue = 0;
        for (int x = 185; x < 190; x++) for (int y = 8; y < 36; y++) if (Blue(x, y) > 16) blue++;
        Assert.True(blue == 0, $"{blue} pixels of the pier in the water beside it"); // 22 without the check in Bent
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
    private static (int Glowing, int InTheDark) Glow(byte[] with, byte[] without)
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
    private static byte[] Picture(string name, params string[] args)
    {
        string file = Path.Combine(Path.GetTempPath(), $"rts-vk-{Environment.ProcessId}-{name}.png");
        try
        {
            Run(["--gfx", "vk", "--gpu", "cpu", "--hidden", "--bare", "--demo", "--seed", "42", "--fixed-clock", "--frames", "3", "--size", "320x200", "--screenshot", file, .. args]);
            return Png.Load(file).Rgba;
        }
        finally { File.Delete(file); }
    }

    private static Vector3 Mean(byte[] rgba, int x, int y, int width, int height, int across = 320)
    {
        Vector3 sum = default;
        for (int i = 0; i < width * height; i++) { int at = ((y + i / width) * across + x + i % width) * 4; sum += new Vector3(rgba[at], rgba[at + 1], rgba[at + 2]); }
        return sum / (width * height);
    }

    private static int Colours(byte[] rgba) => MemoryMarshal.Cast<byte, uint>(rgba).ToArray().Distinct().Count();

    /// <summary>Exit code 1 = also a message of the validation layer (Gfx.Say).</summary>
    private static string Run(params string[] args)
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
