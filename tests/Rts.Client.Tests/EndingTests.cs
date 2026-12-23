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

    /// <summary>The whole way out in a running game: the save under the rules of the autosave (which only <c>--autosave-every</c> allows in a
    /// run with <c>--screenshot</c>), the report, exit code 1, and nothing else goes wrong. The save opens again.</summary>
    [Fact]
    public void ALostCardSavesTheGameAndLeavesAReport()
    {
        using var folder = new UserFolder();
        string[] game = ["--gfx", "vk", "--gpu", "cpu", "--hidden", "--size", "320x200", "--screenshot", Path.Combine(folder.Path, "no.png"), "--fixed-clock"];
        var (exit, output) = VulkanFrameTests.Start(folder.Environment, [.. game, "--demo", "--frames", "400", "--autosave-every", "3000", "--lose-device", "60"]);
        string save = Path.Combine(folder.Path, "saves", "autosave_1.rtssave"), report = Path.Combine(folder.Path, "graphics-lost.log");
        Assert.True(File.Exists(save) && File.Exists(report), output);
        Assert.Contains(save, output);
        Assert.Contains(report, output);
        Assert.Contains("GRAPHICS DEVICE LOST", File.ReadAllText(report));
        Assert.Equal(1, exit);
        Assert.False(File.Exists(Path.Combine(folder.Path, "crash.log")), output);
        Assert.Equal([save], Directory.GetFiles(Path.Combine(folder.Path, "saves"))); // no half-written file beside it

        (exit, output) = VulkanFrameTests.Start(folder.Environment, [.. game, "--load", save, "--frames", "30"]);
        Assert.True(exit == 0, output);
    }

    [Theory]
    [InlineData("--menu")]
    [InlineData("--demo")] // a --screenshot run autosaves only when told to: the rule holds here too
    public void WhereNothingIsAutosavedALostCardSavesNothing(string screen)
    {
        using var folder = new UserFolder();
        var (exit, output) = VulkanFrameTests.Start(folder.Environment, "--gfx", "vk", "--gpu", "cpu", "--hidden", screen, "--size", "320x200", "--frames", "60", "--screenshot",
            Path.Combine(folder.Path, "no.png"), "--lose-device", "5");
        Assert.Contains("No game was saved.", output);
        Assert.Equal(1, exit);
        Assert.False(Directory.Exists(Path.Combine(folder.Path, "saves")), output);
        Assert.False(File.Exists(Path.Combine(folder.Path, "crash.log")), output);
    }

    [Fact]
    public void OnlyVulkanLosesACard() =>
        Assert.Throws<ArgumentException>(() => Gfx.Choose(ClientOptions.Parse(["--lose-device", "5"])));

    /// <summary>A folder of the player's for one run (<c>RTS_USER_DIR</c>): saves, reports and the crash log go there.</summary>
    private sealed class UserFolder : IDisposable
    {
        public readonly string Path = Directory.CreateTempSubdirectory("rts-ending-").FullName;
        public (string, string)[] Environment => [("RTS_USER_DIR", Path)];
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
