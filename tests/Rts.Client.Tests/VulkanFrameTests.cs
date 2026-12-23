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
    /// <summary>One colour while nothing draws: VK4 (b) changes this together with what it draws.</summary>
    [Theory]
    [InlineData("--menu", 14, 19, 26)]
    public void ThePictureComesWithoutAWindow(string screen, byte r, byte g, byte b)
    {
        string file = Path.Combine(Path.GetTempPath(), $"rts-vk-{Environment.ProcessId}{screen}.png");
        try
        {
            string output = Run("--gfx", "vk", "--gpu", "cpu", "--hidden", screen, "--frames", "3", "--size", "320x200", "--screenshot", file);
#if DEBUG
            Assert.True(output.Contains("validation on"), "the validation layer is missing: vulkan-validationlayers\n" + output);
#endif
            var picture = Png.Load(file);
            Assert.Equal((320, 200), (picture.Width, picture.Height));
            for (int i = 0; i < picture.Rgba.Length; i += 4)
                Assert.True(picture.Rgba[i] == r && picture.Rgba[i + 1] == g && picture.Rgba[i + 2] == b && picture.Rgba[i + 3] == 255, $"pixel {i / 4 % 320},{i / 4 / 320}: {string.Join(' ', picture.Rgba[i..(i + 4)])}");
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
        Assert.True(MemoryMarshal.Cast<byte, uint>(pictures[0]).ToArray().Distinct().Count() > 2000);
    }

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
