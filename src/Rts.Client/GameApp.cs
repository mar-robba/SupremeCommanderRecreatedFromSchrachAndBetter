using System.Numerics;
using Rts.Gpu;
using Rts.Platform;
using Rts.Client.Audio;
using Rts.Client.Input;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Client;

/// <summary>
/// Application shell: window, settings and the screen loop (<see cref="AppHost"/>: main menu → skirmish setup →
/// loading → in-game with pause menu and end screen). The in-game frame lives in <see cref="GameSession.Frame"/>.
/// Command-line game arguments still go straight into a game (automated screenshots rely on it).
/// </summary>
public static partial class GameApp
{
    public static void Run(ClientOptions opt)
    {
        Gfx.Choose(opt); // (VK4) before any door is used
        if (opt.Stage != null) { Rendering.Cad.CadStage.Run(opt); return; } // (track C, G1) a model alone, no game
        FrameClock.Fixed = opt.FixedClock; // (R1)
        if (opt.MousePos is Vector2 mouse) FrameClock.FixedMouse = mouse;
        AppSettings.Persist = opt.ScreenshotPath == null;
        MenuUi.Automated = opt.ScreenshotPath != null;
        Persistence.GameRecording.AutoWriteReplays = opt.ScreenshotPath == null || opt.WriteReplay;
        var settings = AppSettings.Load();
        if (opt.Bind != null && Input.Hotkeys.ApplyBindings(opt.Bind, out var badBinds) >= 0 && badBinds.Count > 0)
            Console.Error.WriteLine("--bind: ignored " + string.Join(", ", badBinds));
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        SimWarmup.Start(db); // JIT warm-up of the sim on a background thread while the menu/loading shows (wave 5m)

        var gameDb = opt.CadTest == null ? db : Rendering.Cad.CadTestUnits.Database(DataPaths.UnitBlueprintDir, opt.CadTest); // (track C, G1b) the menus keep the plain one

        // Direct game (CLI): the simulation is created before the window, exactly as before the menus existed.
        GameConfig? directCfg = null;
        Simulation? directSim = null;
        int directLocal = 0;
        Persistence.GameRecording? directRec = null; // (A2) --scenario: the scenario's recording and live hooks
        Func<Rts.Sim.Persistence.ITickHooks, Rts.Sim.Persistence.ITickHooks>? directHooks = null;
        if (opt.StartScreen == StartScreen.Game && opt.Scenario != null)
            directSim = ScenarioScene.Start(db, opt, out directCfg, out directRec, out directHooks);
        else if (opt.StartScreen == StartScreen.Game)
        {
            directCfg = GameConfig.FromOptions(opt);
            if (directCfg.FactionProblem(db.Factions) is string bad) throw new ArgumentException(bad);
            directSim = GameSession.CreateSimulation(gameDb, directCfg, out directLocal);
        }

        int width = opt.SizeGiven || opt.ScreenshotPath != null ? opt.Width : settings.Width;
        int height = opt.SizeGiven || opt.ScreenshotPath != null ? opt.Height : settings.Height;
        // (V1) the window is multisampled only for the no-post-fx path (Low): the HDR scene target has its own MSAA.
        GameWindow.SetFlagsBeforeOpen((GraphicsSettings.WindowMsaa(settings) ? WindowFlags.Msaa4xHint : 0) | WindowFlags.ResizableWindow | (opt.Hidden && (opt.ScreenshotPath ?? opt.UiGallery) != null ? WindowFlags.HiddenWindow : 0) | (opt.NoVsync ? 0 : WindowFlags.VSyncHint));
        Rendering.FrameProfiler.GpuEnabled = !Gfx.Vulkan && (opt.ScreenshotPath != null || Rendering.PerfLog.Enabled); // GPU stage timings
        GameWindow.WarningsOnly();
        GameWindow.Open(width, height, "RTS - Supreme Commander-like");
        if (Rendering.FrameProfiler.GpuEnabled) Rendering.PerfRun.Start(); // (R1) before anybody loads a GL function
        AppIcon.SetWindowIcon();
        GraphicsSettings.Init(settings, opt); // shadows, particles, terrain detail, UI scale, VSync, FPS cap, camera (CLI wins)
        Rendering.PerfRun.PrintHeader("postfx=" + settings.PostFxQuality); // (R1)
        UserInput.SetExitKey(Key.Null);
        Draw3D.ClipPlanes(CameraZoomMath.DefaultNear, CameraZoomMath.Far);
        if (opt.ScreenshotPath == null && settings.Fullscreen) settings.ApplyFullscreen();
        // Saved volumes, unless given on the command line; one audio device for the whole app (menus + games).
        if (!opt.VolumeGiven) settings.ApplyVolume(opt.Audio);
        else settings.ApplyVoice(opt.Audio); // (11b-1)
        if (opt.UiGallery != null) // (I5) interface contact sheet, then exit
        {
            UI.UiGallery.Render(opt.UiGallery, db.Factions.All.Select(f => f.Id).ToList());
            GameWindow.Close();
            return;
        }
        var audio = new AudioSystem(opt.Audio, automated: opt.ScreenshotPath != null);

        var app = new AppHost(db, opt, audio) { TestDb = opt.CadTest == null ? null : gameDb };
        app.Current = opt.StartScreen switch
        {
            StartScreen.Game => new InGameScreen(app, new GameSession(gameDb, directSim!, directCfg!, directLocal, opt, audio, directRec, wrapHooks: directHooks), opt),
            StartScreen.Setup => new SkirmishSetupScreen(app, opt.Sandbox),
            StartScreen.Settings => new SettingsScreen(app),
            StartScreen.Saves => new SaveListScreen(app, replays: false),
            StartScreen.Replays => new SaveListScreen(app, replays: true),
            StartScreen.LoadFile => new FileLoadingScreen(app, opt.LoadPath!, replay: false, opt),
            StartScreen.ReplayFile => new FileLoadingScreen(app, opt.ReplayPath!, replay: true, opt),
            StartScreen.Multiplayer => new MultiplayerScreen(app),
            StartScreen.UnitDb => new UnitDatabaseScreen(app, opt.UnitDb), // (I4)
            _ => new MainMenuScreen(app),
        };

        Action[] closing =
        [
            app.Dispose,
            () => Persistence.GameRecording.WaitForPendingWrites(TimeSpan.FromSeconds(15)), // replay/save files still being written
            audio.Dispose,
            GameWindow.Close,
        ];
        int frame = 0;
        try // (VK4) a lost card or window ends the loop: the catch below
        {
        while (!GameWindow.ShouldClose() && !app.QuitRequested)
        {
            FrameClock.NextFrame();
            float dt = FrameClock.Dt;
            if (frame == opt.LoseDevice) Gfx.Frame.Device.SimulateLoss(); // (VK4)
            if (frame == opt.LoseWindow) Gfx.Frame.SimulateLostWindow(); // (VK8)
            GameWindow.BeginFrame();
            app.Current.Frame(dt);
            bool shot = opt.ScreenshotPath != null && (frame + 1 >= opt.Frames || ShotCapture.Finished); // (V13) shot list child ends itself
            bool saved = false;
            if (shot) Rendering.PerfRun.Outside(() => saved = ShotCapture.SaveScreen(opt.ScreenshotPath!)); // (R1) before the swap, never after
            Rendering.PerfRun.BeforeSwap(); // (R1)
            GameWindow.EndFrame();
            Rendering.PerfRun.AfterSwap();
            if (app.Current is not (InGameScreen or NetInGameScreen)) audio.MenuUpdate(dt); // in game GameAudio drives the device

            frame++;
            if (shot)
            {
                if (saved) Console.WriteLine($"Screenshot saved: {opt.ScreenshotPath} {app.Current.ScreenshotInfo}");
                break;
            }
            app.EndFrame();
        }
        }
        catch (GpuException e) when (e is GpuDeviceLostException or GpuSurfaceLostException)
        {
            string? save = null, notSaved = null;
            try { Ending.RunAll([() => notSaved = app.SaveAtTheEnd(path => save = path), .. closing]); }
            catch (Exception second) { CrashLog.Record(second, "closing after a lost card or window", fatal: false); }
            Ending.Tell(e, save, notSaved);
            return;
        }
        if (opt.ScreenshotPath == null && Rendering.PerfRun.On) Console.WriteLine("perf-log: end of the run" + Rendering.PerfRun.Summary()); // (R1)
        Ending.RunAll(closing);
    }
}
