using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Client.Rendering;
using static Rts.Client.Tests.VulkanFrameTests;

namespace Rts.Client.Tests;

/// <summary>(VK6) Water and foam in the pictures of the program as a process of its own; a class beside <see cref="VulkanFrameTests"/> so that the two run
/// at the same time.</summary>
[Trait("Category", "picture")] // the gate line "picture tests" (tools/test/check.py)
public class VulkanWaterFrameTests
{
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
}
