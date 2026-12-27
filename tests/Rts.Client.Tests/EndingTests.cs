using Rts.Client.Menus;
using Rts.Client.Persistence;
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
        Assert.True(Ending.Is(new GpuSurfaceLostException("no surface")));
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
        var (exit, output) = VulkanFrameTests.Start(environment, "--gpu", card, "--hidden", "--menu", "--frames", "2", "--screenshot", Path.Combine(folder.Path, "no.png"));
        Assert.Contains(expected, output);
        Assert.Contains("--gfx gl", output); // (VK8) the way back until OpenGL is deleted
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

    /// <summary>(VK8) The desktop takes the window's surface away and gives no other: the same way out, and the text does not speak of a window that cannot be
    /// opened. The window is a real one of SDL's, on its "offscreen" driver.</summary>
    [Fact]
    public void ALostWindowSavesTheGameToo()
    {
        using var folder = new UserFolder();
        string[] game = ["--gfx", "vk", "--gpu", "cpu", "--validation", "--nosound", "--size", "320x200", "--fixed-clock", "--screenshot", Path.Combine(folder.Path, "no.png")];
        var (exit, output) = VulkanFrameTests.Start([.. folder.Environment, ("SDL_VIDEO_DRIVER", "offscreen")], [.. game, "--demo", "--frames", "400", "--autosave-every", "3000", "--lose-window", "60"]);
        string save = Path.Combine(folder.Path, "saves", "autosave_1.rtssave");
        Assert.True(File.Exists(save), output);
        Assert.Contains("The desktop took the game's window away, and the game had to end.", output);
        Assert.Contains(save, output);
        Assert.DoesNotContain("cannot be opened", output);
        Assert.DoesNotContain("vulkan VALIDATION", output);
        Assert.Equal(1, exit);
        Assert.False(File.Exists(Path.Combine(folder.Path, "crash.log")), output);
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

    /// <summary>A card that fails at every start: the fourth start does not touch the three games saved before.</summary>
    [Fact]
    public void InTheFirstMinuteALostCardLeavesThreeAutosavesAlone()
    {
        using var folder = new UserFolder();
        string saves = Directory.CreateDirectory(Path.Combine(folder.Path, "saves")).FullName;
        for (int slot = 1; slot <= Autosave.Slots; slot++) File.WriteAllText(Path.Combine(saves, $"autosave_{slot}.rtssave"), "good " + slot);
        var (exit, output) = VulkanFrameTests.Start(folder.Environment, "--gfx", "vk", "--gpu", "cpu", "--hidden", "--demo", "--size", "320x200", "--frames", "400", "--screenshot",
            Path.Combine(folder.Path, "no.png"), "--fixed-clock", "--autosave-every", "3000", "--lose-device", "60");
        Assert.Contains("No game was saved. " + Autosave.LeftOutAtTheEnd, output);
        Assert.Equal(1, exit);
        Assert.Equal(["good 1", "good 2", "good 3"], Directory.GetFiles(saves).Order().Select(File.ReadAllText));
        Assert.False(File.Exists(Path.Combine(folder.Path, "crash.log")), output);
    }

    /// <summary>Settings and Load Game, opened from the pause menu, hold the only way to the game; it is asked once, wherever it is at that moment.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AScreenThatOwnsThePausedGamePassesTheSaveOn(bool settings)
    {
        var app = new AppHost(null!, new ClientOptions(), null!);
        var game = new PausedGame();
        int Asked()
        {
            game.Asked = 0;
            string? file = null;
            Assert.Equal("why", app.SaveAtTheEnd(path => file = path));
            Assert.Equal("file", file);
            return game.Asked;
        }
        app.Current = game;
        IScreen owner = settings ? new SettingsScreen(app, returnTo: game) : new SaveListScreen(app, replays: false, returnTo: game);
        app.Go(owner, keepOld: true);
        Assert.Equal(1, Asked()); // the frame of the click
        app.EndFrame();
        Assert.Same(owner, app.Current);
        Assert.Equal(1, Asked());
        if (owner is SettingsScreen s) s.Back(); else ((SaveListScreen)owner).Back();
        Assert.Null(owner.SaveAtTheEnd(_ => { }));
        Assert.Equal(1, Asked()); // the frame of Back: the game is the next screen
        app.EndFrame();
        Assert.Same(game, app.Current);
        Assert.Equal(1, Asked());
        Assert.False(game.Disposed);
    }

    private sealed class PausedGame : IScreen
    {
        public int Asked;
        public bool Disposed;
        public string? Why = "why";
        public void Frame(float dt) { }
        public void Dispose() => Disposed = true;
        public string? SaveAtTheEnd(Action<string?> done)
        {
            Asked++;
            done("file");
            return Why;
        }
    }

    /// <summary>A game that is saved gives no reason: the click that opens Settings must not make it save twice.</summary>
    [Fact]
    public void ASavedGameIsNotAskedAgainThroughTheNextScreen()
    {
        var app = new AppHost(null!, new ClientOptions(), null!);
        var game = new PausedGame { Why = null };
        app.Current = game;
        app.Go(new SettingsScreen(app, returnTo: game), keepOld: true);
        Assert.Null(app.SaveAtTheEnd(_ => { }));
        Assert.Equal(1, game.Asked);
    }

    [Fact]
    public void AFaultWhileClosingSkipsNoOtherPart()
    {
        var ran = new List<string>();
        void Part(string name, bool fails = false)
        {
            ran.Add(name);
            if (fails) throw new IOException(name);
        }
        var fault = Assert.Throws<IOException>(() => Ending.RunAll(() => Part("save"), () => Part("game", fails: true), () => Part("writes"), () => Part("sound", fails: true), () => Part("window")));
        Assert.Equal("game", fault.Message);
        Assert.Equal(["save", "game", "writes", "sound", "window"], ran);
    }

    [Fact]
    public void OnlyVulkanLosesACard()
    {
        foreach (string[] flag in (string[][])[["--lose-device", "5"], ["--lose-window", "5"], ["--validation"]])
            Assert.Throws<ArgumentException>(() => Gfx.Choose(ClientOptions.Parse(["--gfx", "gl", .. flag])));
    }

    /// <summary>(VK8) The settings and the resize of the window ask whether it is borderless: a full screen that was refused is none.</summary>
    [Fact]
    public void ARefusedFullScreenLeavesTheFlag()
    {
        var window = new SdlWindow(); // never opened: SDL refuses
        window.ToggleBorderless();
        Assert.False(window.HasFlag(WindowFlags.BorderlessWindowMode));
    }

    /// <summary>A folder of the player's for one run (<c>RTS_USER_DIR</c>): saves, reports and the crash log go there.</summary>
    private sealed class UserFolder : IDisposable
    {
        public readonly string Path = Directory.CreateTempSubdirectory("rts-ending-").FullName;
        public (string, string)[] Environment => [("RTS_USER_DIR", Path)];
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
