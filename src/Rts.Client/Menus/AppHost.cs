using Rts.Client.Audio;
using Rts.Sim.Data;

namespace Rts.Client.Menus;

/// <summary>A client state (main menu, setup, loading, in-game). Frame() updates and draws one frame.</summary>
public interface IScreen : IDisposable
{
    void Frame(float dt);
    /// <summary>Extra text printed after an automated screenshot.</summary>
    string ScreenshotInfo => "";
    /// <summary>(VK4) The card is lost: saves what would be autosaved, under the same rules, and gives the file (null: not saved). The world is
    /// taken before this returns, the answer has come when the pending writes are done; without a game to save it never comes. A screen that
    /// owns a paused game passes the call on. Returned: why a game was left out on purpose, a sentence for the player; else null.</summary>
    string? SaveAtTheEnd(Action<string?> done) => null;
}

/// <summary>
/// Owns the current <see cref="IScreen"/> and switches screens at the end of a frame (the old one is disposed).
/// Flow: MainMenu → (Settings) / SkirmishSetup → Loading → InGame (pause menu, end screen) → MainMenu.
/// </summary>
public sealed class AppHost : IDisposable
{
    public readonly BlueprintDb Db;
    /// <summary>(Track C, G1b) The database with the test units of <c>--cad-test</c>, for the direct game and its restart only
    /// (<see cref="GameConfig.CadTest"/>); null = none.</summary>
    public BlueprintDb? TestDb;
    public BlueprintDb DbFor(GameConfig cfg) => DbFor(cfg, Db, TestDb);
    public static BlueprintDb DbFor(GameConfig cfg, BlueprintDb db, BlueprintDb? testDb) => cfg.CadTest && testDb != null ? testDb : db;
    /// <summary>Command-line options (screenshot mode, debug flags).</summary>
    public readonly ClientOptions Options;
    /// <summary>App-wide audio (device, sound bank, music); volumes in <c>Audio.Settings</c>.</summary>
    public readonly AudioSystem Audio;
    public IScreen Current = null!;
    private IScreen? _next;
    private MenuBackdrop? _backdrop;
    public bool QuitRequested;
    /// <summary>The skirmish setup being edited (kept between visits of the setup screen).</summary>
    public GameConfig SetupConfig;
    private GameConfig? _sandboxConfig;

    /// <summary>Setup of the Sandbox entry (same map/slots as the skirmish setup at first, enemy AI off).</summary>
    public GameConfig SandboxConfig
    {
        get
        {
            if (_sandboxConfig == null)
            {
                _sandboxConfig = SetupConfig.Clone();
                _sandboxConfig.Sandbox = true;
            }
            return _sandboxConfig;
        }
    }

    public AppHost(BlueprintDb db, ClientOptions options, AudioSystem audio)
    {
        Db = db;
        Options = options;
        Audio = audio;
        UI.UiSkin.Use(options.Faction); // (I5) `--faction` = the menus' skin until a setup screen picks one
        var s = AppSettings.Current;
        SetupConfig = new GameConfig
        {
            MapSize = options.MapSizeGiven ? options.MapSize : s.MapSize,
            Preset = options.PresetGiven ? options.Preset : Rts.Sim.Map.MapPresets.TryParse(s.Preset, out var p) ? p : default,
            WaterAmount = options.PresetGiven || options.WaterAmount >= 0 ? options.WaterAmount : s.WaterAmount,
            Seed = options.Seed,
            MapFile = options.MapFile, // (8b-2) --setup --mapfile NAME
            Biome = options.Biome, // (8b-3) --setup --biome NAME
        };
        if (options.PlayersGiven)
            for (int i = 0; i < GameConfig.MaxSlots; i++)
                SetupConfig.Slots[i].Kind = i == 0 ? SlotKind.Human : i < options.Players ? SlotKind.AI : SlotKind.Closed;
        SetupConfig.ApplyFactionOptions(options);
        if (options.GameOptions != null) SetupConfig.Options = Rts.Sim.GameOptions.Parse(options.GameOptions); // --setup --options
    }

    /// <summary>Shared animated menu background (created on first use).</summary>
    public MenuBackdrop Backdrop => _backdrop ??= new MenuBackdrop();

    /// <summary>Switches to <paramref name="next"/> after this frame. The old screen is disposed unless
    /// <paramref name="keepOld"/> (the new one then owns it, e.g. the save list opened from the pause menu).</summary>
    public void Go(IScreen next, bool keepOld = false)
    {
        _next = next;
        _keepOld = keepOld;
    }

    private bool _keepOld;

    /// <summary>(VK4) <see cref="IScreen.SaveAtTheEnd"/> of the screen that holds the game: in the frame that goes back to it, that is the next one.</summary>
    public string? SaveAtTheEnd(Action<string?> done) => Current.SaveAtTheEnd(done) ?? (_keepOld ? null : _next?.SaveAtTheEnd(done));

    public void ToMainMenu() => Go(new MainMenuScreen(this));

    /// <summary>Options for games started from the menus: debug/audio/fog flags and the screenshot helpers
    /// (--select, --camera, --mouse only matter in automated runs, e.g. --setup --autostart --select commander).</summary>
    public ClientOptions MenuGameOptions() => new()
    {
        Select = Options.Select, CameraXZD = Options.CameraXZD, MousePos = Options.MousePos,
        FxTest = Options.FxTest, Gallery = Options.Gallery, ScreenshotPath = Options.ScreenshotPath,
        Frames = Options.Frames, PauseMenu = Options.PauseMenu, EndScreen = Options.EndScreen,
        FlowTest = Options.FlowTest, AutoStart = Options.AutoStart,
        Audio = Options.Audio, VolumeGiven = Options.VolumeGiven, NoFog = Options.NoFog, Exec = Options.Exec,
        NetVoteDemo = Options.NetVoteDemo, // (10a-2)
        SaveAt = Options.SaveAt, AutosaveEvery = Options.AutosaveEvery, // (10a-3) net games: --save-at, --autosave-every
    };

    public void StartGame(GameConfig cfg, ClientOptions opt) => Go(new LoadingScreen(this, cfg.Clone(), opt));

    /// <summary>Applies a pending screen switch. Call after GameWindow.EndFrame.</summary>
    public void EndFrame()
    {
        if (_next == null) return;
        var old = Current;
        Current = _next;
        _next = null;
        bool keep = _keepOld;
        _keepOld = false;
        if (!keep && !ReferenceEquals(old, Current)) old.Dispose();
    }

    public void Dispose()
    {
        Current.Dispose();
        _next?.Dispose();
        _backdrop?.Dispose();
    }
}
