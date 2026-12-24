using System.Numerics;
using Rts.Client.Audio;
using Rts.Client.Input;
using Rts.Client.Menus;
using Rts.Client.Persistence;
using Rts.Client.Rendering;
using Rts.Client.Sandbox;
using Rts.Client.UI;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Systems;

namespace Rts.Client;

/// <summary>
/// One running game: the simulation + runner thread and every per-game client object (camera, renderers, input,
/// HUD). Created on the main thread (GPU resources) from a <see cref="Simulation"/> that may have been built on
/// a background thread (<see cref="CreateSimulation"/>). <see cref="Frame"/> is the old in-game frame loop body:
/// update + draw between GameWindow.BeginFrame/EndFrame. Overlays (pause menu, end screen) are drawn by
/// <see cref="Menus.InGameScreen"/> on top.
/// To add a per-game client module: field + construct in the constructor + call in <see cref="Frame"/> + dispose.
/// Partial: lifetime here (fields, constructor, Outcome, Dispose); GameSession.Scenes.cs (CreateSimulation),
/// GameSession.Input.cs (Esc, cheat-tool keys), GameSession.Frame.cs (Frame).
/// </summary>
public sealed partial class GameSession : IDisposable
{
    public readonly BlueprintDb Db;
    public readonly Simulation Sim;
    public readonly GameConfig Config;
    public readonly SimRunner Runner;
    public readonly GameContext Ctx;
    public readonly int LocalArmy;
    /// <summary>Replay recording + saving of this game (null when watching a replay).</summary>
    public readonly GameRecording? Recording;
    /// <summary>Replay being watched (read-only session: commands are ignored, the command UI is hidden).</summary>
    public readonly ReplayPlayer? Replay;
    /// <summary>Optional: true if the mouse is over an extra overlay (e.g. replay controls) so the world ignores it.</summary>
    public Func<bool>? MouseOverExtraUi;
    /// <summary>Multiplayer (Menus/NetInGameScreen.cs): called instead of the debug keys (speed and pause are negotiated,
    /// no debug spawns, no fog reveal key).</summary>
    public Action? NetKeys;
    /// <summary>Set by the owner while a text line has the keyboard (multiplayer chat): game hotkeys are blocked.</summary>
    public bool KeyboardCaptured;
    private readonly SnapshotInterpolator _interp;
    private readonly RtsCamera _camera;
    // (VK4) null with --gfx vk, where nothing makes them: TerrainRenderer, UnitRenderer, EffectsRenderer, PropRenderer.
    private readonly TerrainRenderer _terrainR = null!;
    /// <summary>(VK5) Ground and fog on Vulkan; null on OpenGL.</summary>
    private readonly SceneMap? _sceneMap;
    private readonly UnitPass? _units; // (R4) the units on Vulkan
    private readonly UnitGallery? _gallery;
    private readonly UnitMarks? _marks; // (R6) their icons, ticks and dots
    private readonly UnitRenderer _unitR = null!;
    private readonly EffectsRenderer _fx = null!;
    private readonly FogRenderer _fog;
    private readonly PropRenderer _props = null!;
    private readonly ShieldRenderer _shields = null!;
    private readonly StrategicHud _stratHud;
    private readonly ExperimentalAlert _expAlert;
    private readonly AlertMonitor _alerts; // (7b) notifications: toasts, alert sounds, minimap flashes
    private readonly SelectionRangeOverlay _rangeRings = new(); // (10b-2) G20 range / intel rings
    private readonly GameAudio _audio;
    private readonly PerfOverlay _perf;
    private readonly AiIntentOverlay _aiIntent; // (A8) F11 / --ai-intent
    /// <summary>(Owner session) <c>--scene studio:ID</c>: scripted camera and captures (ModelStudio.cs), else null.</summary>
    private readonly ModelStudio? _studio;
    private readonly CrowdScene.CornerPan? _pan; // (R1) --scene crowd:corner
    /// <summary>(V13) Child of <c>--shotlist</c>: frozen tick and scripted cameras (ShotCapture.cs), else null.</summary>
    private readonly ShotCapture? _shot;
    private readonly FrameProfiler _prof = new(); // per-stage CPU ms (screenshot perf line, --perf-log)
    private readonly SelectionController _selection;
    private readonly Hud _hud;
    /// <summary>Sandbox panel/console/tools (null outside sandbox mode).</summary>
    private SandboxController? _sandbox; // (6b) also created later: cheat tools opened in a normal game (F9/F10)
    private readonly ClientOptions _opt;
    private readonly OrdersUiDemo? _ordersDemo; // (7b) --ui-formation / --ui-waypoints
    /// <summary>(6b) F9/F10 pressed in a cheats-on game: 1 = open the panel, 2 = the console, once the sim enabled the tools.</summary>
    private int _cheatToolsPending;
    private readonly SlotSet _selectedSet = new();
    private bool _disposed;
    private bool _faultLogged; // sim-thread fault written to the crash log once (CrashLog)

    /// <param name="audio">App-wide audio (null = this game opens its own device from <c>opt.Audio</c>).</param>
    /// <param name="recording">Recording of a loaded game (null = a new recording of this game).</param>
    /// <param name="replay">Watch this replay instead (read-only; <paramref name="sim"/> = its simulation).</param>
    /// <param name="wrapHooks">Multiplayer: wraps the recording hooks (lockstep), before the runner starts.</param>
    /// <param name="observer">Multiplayer: whoever sits here has no army; <paramref name="localArmy"/> only says where the camera begins.</param>
    public GameSession(BlueprintDb db, Simulation sim, GameConfig cfg, int localArmy, ClientOptions opt, AudioSystem? audio = null,
        GameRecording? recording = null, ReplayPlayer? replay = null, Func<ITickHooks, ITickHooks>? wrapHooks = null, bool observer = false)
    {
        Db = db;
        Sim = sim;
        Config = cfg;
        LocalArmy = localArmy;
        var terrain = sim.World.Terrain;
        (Runner, _interp) = Watch(sim, localArmy, opt, replay != null, observer);
        // Replays: playback hooks. Games: replay recording (+ saving), see Rts.Client/Persistence.
        if (replay != null) Runner.Hooks = Replay = replay;
        else Runner.Hooks = Recording = recording ?? GameRecording.ForNewGame(cfg, sim, localArmy);
        if (wrapHooks != null) Runner.Hooks = wrapHooks(Runner.Hooks!);
        _wrapped = wrapHooks != null; // a network game, or a scenario
        _interp.Poses = new PoseTable(db, terrain); // (R3)
        _camera = new RtsCamera(terrain) { InputEnabled = opt.ScreenshotPath == null };
        if (!Gfx.Vulkan) _terrainR = new TerrainRenderer(terrain, cfg.EffectiveBiome); // (8b-3)
        else _sceneMap = Gfx.Frame.Scene.Load(terrain, cfg.EffectiveBiome); // (VK5)
        GpuMemory.Claim("ground+water"); // (R1)
        if (!Gfx.Vulkan) _unitR = new UnitRenderer(db, terrain);
        else
        {
            if (opt.Gallery) _gallery = new UnitGallery(terrain); // (VK7) here, on OpenGL in UnitRenderer
            if (opt.Gallery && PerfLog.Enabled) UnitGallery.PrintBuildTimes(db.All, bp => ModelMesh.Of(bp));
            _units = Gfx.Frame.Scene.LoadUnits(db, terrain, sim.World.Armies.Select(a => a.Faction).ToHashSet(), _gallery?.Blueprints); // (R4)
            _marks = Gfx.Frame.Scene.LoadMarks(db, _units.Table); // (R6)
            _sceneMap!.Wrecks = new SceneWrecks(Gfx.Frame.Device, _units.Pool, terrain) { DeathShows = (id, bp, place) => _fx.Deaths.WreckVisibility(id, bp, place) }; // (VK7)
        }
        GpuMemory.Claim("units"); // (R1)
        if (_units != null) _units.Bones.Joints.Preload(); else _unitR.PreloadCad(); // (track C, C2) CAD models load at session start, not at first sight
        UnitRenderer.Gallery = opt.Gallery;
        Ctx = new GameContext
        {
            Db = db, Terrain = terrain, Runner = Runner, Snapshots = _interp, Camera = _camera,
            TerrainRenderer = _terrainR, Biome = cfg.EffectiveBiome, Feedback = new FeedbackMarkers(), LocalArmy = localArmy,
            LobbyArmyColors = sim.World.Armies.Select(a => ColorUtil.FromRgba(a.Color)).ToArray(), // (I5) ArmyColors via the team palette
            ReadOnly = replay != null, CadAnim = _units?.Bones.Animator ?? _unitR.CadAnim,
        };
        Ctx.SyncTeamPalette(Menus.AppSettings.Current.TeamPalette);
        UI.UiSkin.Use((uint)localArmy < (uint)sim.World.Armies.Length ? sim.World.Armies[localArmy].Faction : null); // (I5) frames in the local faction's skin
        // Fog of war: the runner filters snapshots for the local (human) army; --nofog / F7 reveal all.
        _fog = new FogRenderer(Ctx, Runner.ViewArmy >= 0);
        GpuMemory.Claim("fog"); // (R1)
        Ctx.Fog = _fog;
        Ctx.Marks = _marks;
        Ctx.Objective = UI.TopBar.ObjectiveLine(sim.World.Options); // (I1) options are fixed for the game: read once here
        _fx = new EffectsRenderer(Ctx, opt.FxTest);
        if (_units != null) _units.Selection.WarpsIn = (unit, gen) => _fx.Deaths.WarpFrac(unit, gen, out _);
        GpuMemory.Claim("effects"); // (R1)
        _perf = new PerfOverlay();
        _aiIntent = new AiIntentOverlay(Ctx, opt.AiIntent);
        _selection = new SelectionController(Ctx);
        _hud = new Hud(Ctx, _selection);
        GpuMemory.Claim("interface"); // (R1)
        _hud.ApplyStartupOptions(opt);
        _ordersDemo = OrdersUiDemo.Create(Ctx, _selection, opt);
        Cursors.Configure(opt.ScreenshotPath != null, opt.UiCursor); // (I3)
        UnitCard.Configure(Ctx.Db, opt.UnitCard, worldHover: opt.ScreenshotPath == null); // (I4) --unit-card, the live hover
        _stratHud = new StrategicHud(Ctx, _selection);
        if (!Gfx.Vulkan) _props = new PropRenderer(Ctx, _fx.Particles);
        GpuMemory.Claim("props"); // (R1)
        _shields = new ShieldRenderer(Ctx);
        if (!Gfx.Vulkan) CpuMemory.Track(("map", terrain), ("blueprints", db), ("snapshots", _interp), ("ground+water", _terrainR), ("units", _unitR), ("props", _props), ("effects", _fx), ("fog", _fog)); // (R1)
        UiSounds.Drain(); // drop clicks queued by the menus
        _audio = audio != null ? new GameAudio(Ctx, audio) : new GameAudio(Ctx, opt.Audio, automated: opt.ScreenshotPath != null);
        _audio.Selection = _selection.Selected; // (I9) unit responses
        _audio.Biome = cfg.EffectiveBiome; // (I10) ambience bed
        _expAlert = new ExperimentalAlert(Ctx, _audio.PlayExperimentalAlert);
        _alerts = new AlertMonitor(Ctx.Db, _selection.Alerts);
        if (!Gfx.Vulkan)
        {
        _unitR.Fx = _props.DeathFx = _fx.Deaths; // (9b) death sequences + ACU warp-in: Rendering/DeathAnimator.cs
        _unitR.Drones = _fx.Drones; // (12b-2) Kennel drones: Rendering/StationDrones.cs
        _fx.Units = _unitR; // (V6) build beam emitters from the model parts
        }

        _opt = opt;
        if (cfg.Sandbox) _sandbox = new SandboxController(Ctx, _selection, opt);
        // (6b) F9/F10 outside sandbox open the cheat tools (cheats on) or nothing; the effect debug keys only with --fxtest.
        else EffectsRenderer.DebugKeysEnabled = opt.FxTest;
        // (6b) Locked game speed (option): single player sets it here; multiplayer gets it from the host (NetGame).
        if (replay == null && wrapHooks == null && sim.World.Options.LockedSpeed is float locked) Runner.Speed = locked;

        var start = terrain.StartPositions[localArmy % terrain.StartPositions.Length];
        if (opt.CameraXZD is Vector3 cxz) _camera.LookAt(cxz.X, cxz.Y, cxz.Z);
        else if (cfg.SceneCamera is Vector3 sc) _camera.LookAt(sc.X, sc.Y, sc.Z);
        else _camera.LookAt(start.X, start.Y, 70);
        _pan = CrowdScene.PanOf(cfg); // (R1)
        if (ModelStudio.Matches(cfg.Scene) && opt.ScreenshotPath != null) { _studio = new ModelStudio(db, cfg, terrain, opt.ScreenshotPath); _perf.Visible = false; }
        if (opt.ShotViews != null && opt.ScreenshotPath != null) { _shot = new ShotCapture(opt, new Vector2(_camera.Focus.X, _camera.Focus.Z)); _perf.Visible = false; } // (V13)

        StartRunner();
    }

    /// <summary>The runner of a game and what the client reads from it, from the first snapshot on through the right eyes: a player has those of the own
    /// army; a replay, an observer of a network game and a game without fog of war show everything (<see cref="SimRunner.ViewArmy"/> -1). The filter comes
    /// before the interpolator takes that snapshot: what remembers from it (the arriving commanders, <see cref="DeathAnimator"/>) would tell where the enemy stands.</summary>
    public static (SimRunner Runner, SnapshotInterpolator Snapshots) Watch(Simulation sim, int localArmy, ClientOptions opt, bool replay, bool observer)
    {
        var runner = new SimRunner(sim);
        if (!opt.NoFog && sim.World.Options.Fog != FogMode.None && !replay && !observer) // (6b) fog option None = no fog
        {
            runner.ViewArmy = localArmy;
            runner.ReplaceSimulation(sim); // publishes again: the runner's own first snapshot is unfiltered
        }
        return (runner, new SnapshotInterpolator(runner));
    }

    private readonly bool _wrapped;

    /// <summary>The sim thread, or (R1, <c>--fixed-clock</c>) a pump in the frame. A network game always has the thread: its turns
    /// arrive in real time.</summary>
    public void StartRunner()
    {
        if (FrameClock.Fixed && (!_wrapped || _opt.Scenario != null)) _interp.Pump ??= new FixedPump(Runner);
        else Runner.Start();
    }

    public SelectionController Selection => _selection;
    public SnapshotInterpolator Snapshots => _interp;
    public FogRenderer Fog => _fog;
    /// <summary>(R4) What draws the units on Vulkan; null on OpenGL.</summary>
    public UnitPass? Units => _units;
    /// <summary>(VK7) The wrecks on Vulkan; null on OpenGL.</summary>
    public SceneWrecks? Wrecks => _sceneMap?.Wrecks;
    /// <summary>True in sandbox mode (snapshots carry <c>Sandbox</c> status).</summary>
    public bool IsSandbox => _sandbox != null;

    /// <summary>Game over for the local player: (true, won) once the game has a winner or the local army is defeated.</summary>
    public (bool over, bool won) Outcome()
    {
        var snap = _interp.Current;
        if ((uint)LocalArmy >= (uint)snap.Armies.Length) return (false, false);
        var me = snap.Armies[LocalArmy];
        if (snap.WinningTeam >= 0) return (true, me.Team == snap.WinningTeam);
        if (me.Defeated) return (true, false);
        return (false, false);
    }

    /// <summary>Line printed after an automated screenshot.</summary>
    public string ScreenshotInfo()
    {
        var cur = _interp.Current;
        var s = $"(tick {cur.Tick}, units {cur.UnitCount}, sim {cur.TickDurationMs:F2} ms)\n{_perf.Summary()}\n{_prof.Summary()}\n{Lights.GridInfo()}{PerfRun.Summary()}";
        if (_interp.Pump != null) s += $"\nstate hash {Runner.Simulation.StateHash():x16}"; // (R1) no sim thread: two pictures that differ with one hash = the client's fault
        if (Runner.Fault != null) s += "\nSIM FAULT: " + Runner.Fault;
        return s;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Cursors.Reset(); // (I3) the OS cursor back for the menus
        Runner.Stop();
        Recording?.Finish(Runner);
        _sandbox?.Dispose();
        _audio.Dispose();
        _hud.Dispose();
        _props?.Dispose();
        _shields?.Dispose();
        _fx?.Dispose();
        _fog.Dispose();
        _unitR?.Dispose();
        _interp.Poses?.Dispose();
        _terrainR?.Dispose();
        _marks?.Dispose();
        _units?.Dispose();
        _sceneMap?.Dispose();
    }
}
