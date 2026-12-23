using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client.Tests;

/// <summary>(VK4) The program with <c>--gfx vk --hidden</c>, as a process of its own, on the processor-only driver: no window, no card.</summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
public class VulkanFrameTests
{
    /// <summary>The menus' moving map (VK5) without its texts: VK4 (b) changes this together with what it draws.</summary>
    [Fact]
    public void ThePictureComesWithoutAWindow()
    {
        string file = Path.Combine(Path.GetTempPath(), $"rts-vk-{Environment.ProcessId}-menu.png");
        try
        {
            string output = Run("--gfx", "vk", "--gpu", "cpu", "--hidden", "--menu", "--fixed-clock", "--frames", "3", "--size", "320x200", "--screenshot", file);
#if DEBUG
            Assert.True(output.Contains("validation on"), "the validation layer is missing: vulkan-validationlayers\n" + output);
#endif
            var picture = Png.Load(file);
            Assert.Equal((320, 200), (picture.Width, picture.Height));
            Assert.True(Colours(picture.Rgba) > 2000, output);
        }
        finally { File.Delete(file); }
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

    /// <summary>(VK5) The boxes of <c>--shadow-boxes</c> shade the ground on the side away from the sun and not the other; without shadows neither.</summary>
    [Fact]
    public void ABoxShadesTheGroundBehindIt()
    {
        var (with, without) = (Boxes("on"), Boxes("off"));
        int shaded = 0, changed = 0;
        for (int i = 0; i < with.Length; i += 4)
        {
            int before = without[i] + without[i + 1] + without[i + 2], after = with[i] + with[i + 1] + with[i + 2];
            Assert.True(after <= before + 6, "a shadow never brightens");
            if (after < before - 6) changed++;
            if (after < before * 0.8f) shaded++;
        }
        Assert.InRange(shaded, 1500, 3000); // 2296, the driver's rounding aside
        Assert.True(changed < 4000, "2551 and the 3047 of the boxes' tops: something shades itself");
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
            if (Math.Abs(open - covered) <= 9) same++;
            else if (covered < open * 0.6f) dark++;
        }
        Assert.True(same > 1500 && dark > 15000, $"in sight {same}, never seen {dark}");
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
        string[] coast = ["--nofog", "--preset", "archipelago", "--camera", "30,230,60", "--watersky"];
        byte[] with = Picture("clouds", [.. coast, "on"]), without = Picture("no-clouds", [.. coast, "off"]);
        int darker = 0, brighter = 0;
        for (int i = 0; i < with.Length; i += 4)
        {
            float part = (with[i] + with[i + 1] + with[i + 2]) / (without[i] + without[i + 1] + without[i + 2] + 1f);
            Assert.True(part > 0.6f, $"a cloud leaves {part} of the light: the sky's own stays");
            if (part < 0.95f) darker++;
            if (part > 1.05f) brighter++;
        }
        Assert.True(darker > 6000 && brighter > 4000, $"in the shade {darker}, in the net {brighter}"); // 11576 and 8412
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

    private static Vector3 Mean(byte[] rgba, int x, int y, int width, int height)
    {
        Vector3 sum = default;
        for (int i = 0; i < width * height; i++) { int at = ((y + i / width) * 320 + x + i % width) * 4; sum += new Vector3(rgba[at], rgba[at + 1], rgba[at + 2]); }
        return sum / (width * height);
    }

    private static byte[] Boxes(string shadows)
    {
        string file = Path.Combine(Path.GetTempPath(), $"rts-vk-{Environment.ProcessId}-boxes-{shadows}.png");
        try
        {
            Run("--gfx", "vk", "--gpu", "cpu", "--hidden", "--bare", "--demo", "--nofog", "--shadow-boxes", shadows, "--seed", "42", "--fixed-clock", "--frames", "3", "--size", "320x200", "--camera", "128,128,40", "--screenshot", file);
            return Png.Load(file).Rgba;
        }
        finally { File.Delete(file); }
    }

    private static int Colours(byte[] rgba) => MemoryMarshal.Cast<byte, uint>(rgba).ToArray().Distinct().Count();

    /// <summary>Exit code 1 = also a message of the validation layer (Gfx.Say).</summary>
    private static string Run(params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Rts.Client.dll"));
        foreach (string a in args) start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(120_000)) { process.Kill(); Assert.Fail("no end after two minutes"); }
        string all = output.Result + errors.Result;
        Assert.True(process.ExitCode == 0, $"exit code {process.ExitCode}\n{all}");
        return all;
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
