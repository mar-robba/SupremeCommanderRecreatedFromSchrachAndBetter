using System.Runtime.CompilerServices;
using Rts.Gpu;
using Rts.GpuLab.Samples;
using Rts.Platform.Media;

namespace Rts.Gpu.Tests;

/// <summary>
/// The samples against small pictures kept in git: no pixel may differ. Another version of the driver may round otherwise:
/// the failure names both. After looking at the new pictures: <c>RTS_GPU_BLESS=1 dotnet test tests/Rts.Gpu.Tests</c>.
/// </summary>
public class PictureTests
{
    const int Side = 128;

    static string Folder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "References");

    [Theory]
    [InlineData("triangle")]
    [InlineData("instances")]
    [InlineData("compute")]
    [InlineData("proof")]
    public void ASampleDrawsItsReference(string sample)
    {
        string driver = "";
        byte[] Draw()
        {
            byte[] pixels = [];
            CpuDevice.Run(device =>
            {
                driver = $"{device.Adapter.Name}, {device.Adapter.Driver}";
                pixels = Sample.Render(device, sample, Side, Side, frame: 3);
            });
            return pixels;
        }

        byte[] first = Draw(), second = Draw();
        Assert.True(first.AsSpan().SequenceEqual(second), $"two runs of '{sample}' differ in {Different(first, second)} pixels");

        string reference = Path.Combine(Folder(), sample + ".png"), madeWith = Path.Combine(Folder(), "driver.txt");
        if (Environment.GetEnvironmentVariable("RTS_GPU_BLESS") == "1")
        {
            Directory.CreateDirectory(Folder());
            Png.Save(new Picture(Side, Side, first), reference);
            File.WriteAllText(madeWith, driver + "\n");
            Assert.Fail($"'{sample}' has a new reference: look at it, then run again without RTS_GPU_BLESS");
        }
        var picture = Png.Load(reference);
        Assert.Equal((Side, Side), (picture.Width, picture.Height));
        byte[] expected = picture.Rgba;
        if (first.AsSpan().SequenceEqual(expected)) return;
        string drawn = Path.Combine(AppContext.BaseDirectory, sample + "-drawn.png");
        Png.Save(new Picture(Side, Side, first), drawn);
        Assert.Fail($"'{sample}' differs from its reference in {Different(first, expected)} pixels: look at {drawn}. "
            + $"This driver: {driver}. The references were made with: {File.ReadAllText(madeWith).Trim()}.");
    }

    static int Different(byte[] a, byte[] b) => Enumerable.Range(0, a.Length / 4).Count(i => !a.AsSpan(i * 4, 4).SequenceEqual(b.AsSpan(i * 4, 4)));
}
