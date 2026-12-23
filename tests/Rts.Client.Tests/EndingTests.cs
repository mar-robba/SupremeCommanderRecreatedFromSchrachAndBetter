using Rts.Gpu;
using Rts.Platform;

namespace Rts.Client.Tests;

/// <summary>(VK4) The ends that are no fault of the game's code: one message, exit code 1, no crash log.</summary>
public class EndingTests
{
    [Fact]
    public void OnlyTheWindowAndTheCardAreEndings()
    {
        Assert.True(Ending.Is(new WindowException("no desktop")));
        Assert.True(Ending.Is(new GpuUnavailableException("no card")));
        Assert.False(Ending.Is(new GpuException("a call failed")));
        Assert.False(Ending.Is(new InvalidOperationException()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(true, "--gfx", "vk", "--demo")]
    [InlineData(false, "--demo", "--screenshot", "a.png")]
    [InlineData(false, "--gfx", "vk", "--hidden")]
    [InlineData(false, "--menu", "--frames", "3")]
    public void AWindowThatWaitsNeedsAPlayer(bool player, params string[] args) => Assert.Equal(player, Ending.IsForAPlayer(args));

    /// <summary>A test is an automatic run too: nothing has called <see cref="Ending.Start"/> here.</summary>
    [Fact]
    public void ATestHasNoPlayer() => Assert.False(Ending.PlayerIsThere);

    [Theory]
    [InlineData("99", null, "There is no graphics card number 99.")]
    [InlineData("0", "/nonexistent.json", "its driver is missing: install mesa-vulkan-drivers")]
    public void WithoutACardThePlayerReadsWhy(string card, string? drivers, string expected)
    {
        using var folder = new UserFolder();
        var environment = folder.Environment.Concat(drivers == null ? [] : [("VK_DRIVER_FILES", drivers)]).ToArray();
        var (exit, output) = VulkanFrameTests.Start(environment, "--gfx", "vk", "--gpu", card, "--hidden", "--menu", "--frames", "2", "--screenshot", Path.Combine(folder.Path, "no.png"));
        Assert.Contains(expected, output);
        Assert.Equal(1, exit);
        Assert.False(File.Exists(Path.Combine(folder.Path, "crash.log")), "a crash log");
    }

    /// <summary>A folder of the player's for one run (<c>RTS_USER_DIR</c>): saves, reports and the crash log go there.</summary>
    private sealed class UserFolder : IDisposable
    {
        public readonly string Path = Directory.CreateTempSubdirectory("rts-ending-").FullName;
        public (string, string)[] Environment => [("RTS_USER_DIR", Path)];
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
