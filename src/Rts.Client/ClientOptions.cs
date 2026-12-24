using System.Numerics;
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

/// <summary>Which client state the app starts in.</summary>
public enum StartScreen { Game, MainMenu, Setup, Settings, Saves, Replays, LoadFile, ReplayFile, Multiplayer, UnitDb }

/// <summary>Command-line options of the client. Partial: fields here, <see cref="Parse"/> in ClientOptions.Parse.cs,
/// the scene presets in ClientOptions.Scenes.cs.</summary>
public sealed partial class ClientOptions
{
    public int Seed = 42;
    public int MapSize = 256;
    public int Players = 2;
    public MapPreset Preset = MapPreset.Plains;
    /// <summary>(8b-2) --mapfile NAME: play on data/maps/NAME.rtsmap (or a path) instead of a generated map.</summary>
    public string? MapFile;
    /// <summary>0..1, negative = preset default.</summary>
    public float WaterAmount = -1;
    /// <summary>(8b-3) --biome NAME: visual biome (null = the map file's biome or Temperate). Also presets --setup.</summary>
    public Rts.Sim.Map.Biome? Biome;
    public bool MapSizeGiven, PresetGiven, PlayersGiven, SizeGiven;
    /// <summary>--faction ID: the local player's faction; --factions a,b,...: every slot in order ("random" allowed).</summary>
    public string? Faction;
    public string[]? Factions;
    /// <summary>--options SPEC: game options (<c>GameOptions.Parse</c>, e.g. "victory=supremacy,cap=500,cheats=off");
    /// null = CLI defaults <c>new GameOptions()</c> (cheats on). Also presets the --setup screen.</summary>
    public string? GameOptions;
    public bool Demo;
    /// <summary>--scene NAME: scripted visual test scene: "strategic[:shields|:tml|:nuke]" (StrategicScene), "naval" (NavalScene), "experimental[:mavor|:fog]" (ExperimentalScene) "transport" (TransportScene), "cybran[:land|:air|:naval|:structures|:experimental]" (CybranScene) or "units8a[:walls|:naval|:salem]" (Units8aScene); (12b-1) "fa[:air|:land|:megalith]" (FaScene); (9b) "deaths[:air|:naval|:structures|:big|:warp][:N]" (DeathScene); (R5) "looks[:fog|:deep]" (LooksScene).</summary>
    public string? Scene;
    public int Width = 1600;
    public int Height = 900;
    /// <summary>
    /// No arguments (or only window flags) → main menu; --menu / --setup / --settings → that screen; any game
    /// argument (--demo, --map, --seed, --screenshot, --ui-demo, --stress, ...) → straight into a game as before.
    /// </summary>
    public StartScreen StartScreen = StartScreen.MainMenu;
    /// <summary>Screenshot helpers: open the pause menu / end screen ~15 frames before the capture.</summary>
    public bool PauseMenu;
    public bool EndScreen;
    /// <summary>Screenshot helper: --help-overlay opens the F1 help overlay at the start of the game.</summary>
    public bool HelpOverlay;
    /// <summary>--diplomacy: open the F4 diplomacy panel at start (screenshots).</summary>
    public bool Diplomacy;
    /// <summary>--teams 1,1,2,2: team per army for CLI games (0 = none/FFA).</summary>
    public int[]? Teams;
    /// <summary>Screenshot helper: the skirmish setup screen starts the game as soon as the preview is ready.</summary>
    public bool AutoStart;
    /// <summary>Debug: scripted menu flow (game → Restart → Quit to Menu → Skirmish → autostart → …) to exercise
    /// screen switches and resource disposal.</summary>
    public bool FlowTest;
    /// <summary>If set: run Frames frames, save a PNG screenshot here and exit (for automated visual checks).</summary>
    public string? ScreenshotPath;
    public int Frames = 120;
    /// <summary>(V13) Child of <c>--shotlist</c> (ShotCapture.cs): <c>--shot-views zoom=spec;...</c> and
    /// <c>--shot-tick T</c> (-1 = no freeze).</summary>
    public string? ShotViews;
    public int ShotTick = -1;
    /// <summary>Optional camera override: x, z, distance.</summary>
    public Vector3? CameraXZD;
    /// <summary>UI test helpers (see UI/UiStartup.cs): --select commander|engineer|factory|army, --ui-demo,
    /// --ui-place &lt;blueprintId&gt;, --mouse x,y.</summary>
    public string? Select;
    public bool UiDemo;
    /// <summary>--tech-demo: T2/T3 structures/units and an upgrading factory + mex (UI/TechDemo.cs).</summary>
    public bool TechDemo;
    public string? UiPlace;
    public Vector2? MousePos;
    /// <summary>(7b) Screenshot hooks: --ui-formation x1,z1:x2,z2, --ui-waypoints x,z (Input/OrdersUiDemo.cs).</summary>
    public string? UiFormation, UiWaypoints, UiPings; // (7b) --ui-pings x,z
    /// <summary>(I3) --ui-orders x,z (Input/OrdersUiDemo.cs: queued orders, builds, rally), --ui-cursor KIND|all (UI/Cursors.cs).</summary>
    public string? UiOrders, UiCursor;
    /// <summary>(I4) --unit-card BP[,BP2]|live (UI/UnitCard.cs: a pinned card, a compare, the live card of the unit nearest the
    /// screen centre), --unit-db [BP] (Menus/UnitDatabaseScreen.cs: the screen at start, or with game flags the F12 overlay
    /// of the game ~15 frames before the capture; "" = no unit chosen).</summary>
    public string? UnitCard, UnitDb;
    /// <summary>(I1) --ui-groups 1=army,2=engineer: control groups set at start (UI/ControlGroupBar.cs).</summary>
    public string? UiGroups;
    /// <summary>(I1) <c>--ui-stall mass|energy</c>: the stall panel of that resource pinned open at start (screenshots).</summary>
    public string? UiStall;
    /// <summary>Extra mixed units per army spawned in the demo (performance testing).</summary>
    public int Stress;
    /// <summary>Client-side fake projectiles/effects for testing visuals (also toggled with F9).</summary>
    public bool FxTest;
    /// <summary>Debug: render one model of every unit shape near the player start.</summary>
    public bool Gallery;
    /// <summary>(I5) <c>--ui-gallery FILE.png</c>: render the interface contact sheet (UI/UiGallery.cs) and exit.</summary>
    public string? UiGallery;
    /// <summary>(Track C, G1) <c>--stage NAME|FOLDER|all</c>, <c>--stage-video FILE.mp4</c>, <c>--stage-fps N</c>: Rendering/Cad/CadStage.cs.</summary>
    public string? Stage, StageVideo;
    public int? StageFps; // null = CadStage's default
    /// <summary>(Track C, G1b) <c>--cad-test NAME[,NAME...]|all</c>: the sandbox gets test units made from CAD models (Rendering/Cad/CadTestUnits.cs).</summary>
    public string? CadTest;
    public bool NoVsync;
    /// <summary>(VK4) <c>--gfx vk|gl</c>: which library draws (Backend/Gfx.cs), Vulkan since VK8; <c>--gpu N|cpu</c>: the card by its number, or the processor-only driver.</summary>
    public bool Vulkan = true;
    public string? Gpu;
    /// <summary>(VK4) <c>--lose-device N</c>, only with Vulkan: at frame N the card answers as a lost one does (nothing is broken); -1 = never.</summary>
    public int LoseDevice = -1;
    /// <summary>(VK8) <c>--lose-window N</c>, only with Vulkan and a window: at frame N the desktop takes its surface away for good; -1 = never.</summary>
    public int LoseWindow = -1;
    /// <summary>(VK8) <c>--validation</c>: Vulkan's validation layer also in a Release build; a machine without it is an error. One message = exit code 1.</summary>
    public bool Validation;
    /// <summary>Audio options: --nosound, --sound (keep audio in screenshot runs), --volume F, --sfx-volume F,
    /// --music-volume F, --nomusic (see Audio/GameAudio.cs).</summary>
    public AudioSettings Audio = new();
    /// <summary>A volume option was given on the command line (overrides the saved settings for this run).</summary>
    public bool VolumeGiven;
    /// <summary>Disable the fog of war (reveal all; also toggled with F7).</summary>
    public bool NoFog;
    /// <summary>(A8) <c>--ai-intent</c>: the AI intent overlay on at start (F11 toggles it).</summary>
    public bool AiIntent;
    /// <summary>--sandbox: start (or set up) a sandbox game (Rts.Client/Sandbox).</summary>
    public bool Sandbox;
    /// <summary>--exec "cmd; cmd": sandbox console script run at the start of the game (implies --sandbox).</summary>
    public string? Exec;
    /// <summary>Save/load and replays (Rts.Client/Persistence): --saves / --replays open the lists, --load FILE / --replay FILE
    /// open a file (--seek TICK: replay start, (E13) --replay-speed X: replay speed 0.5..64), --save-at N quicksaves at
    /// frame N, --save-dialog opens the pause menu's save dialog (screenshots), --write-replay keeps the replay of a
    /// --screenshot run.</summary>
    public string? LoadPath, ReplayPath;
    public int SeekTick = -1, SaveAt = -1;
    public float ReplaySpeed;
    public bool SaveDialog, WriteReplay;
    /// <summary>--autosave-every TICKS: autosave interval for tests/screenshots (forces autosave on, also in --screenshot runs).</summary>
    public int AutosaveEvery = -1;
    /// <summary>(10b-1) --bind "Id=Spec,...": key bindings for this run, on top of the saved ones (e.g. screenshots).</summary>
    public string? Bind;
    /// <summary>Multiplayer (Menus/MultiplayerScreen.cs): --host [port] (0 = not hosting), --join address, --name.</summary>
    public int HostPort;
    public string? JoinAddress, PlayerName;
    /// <summary>(10a-3) --load-mp FILE: with --host, open the load lobby of that multiplayer save (a path, or a name in saves/).</summary>
    public string? LoadMpSave;
    /// <summary>(10a-2) --observe: join (--join) as an observer; --net-vote-demo: the in-game "Waiting for…" banner with
    /// the Drop button and a fake tally (screenshots).</summary>
    public bool Observe, NetVoteDemo;
    /// <summary>(12a-1) --net-lost-demo: the in-game "Connection lost" panel of a client (screenshots).</summary>
    public bool NetLostDemo;

    public ClientOptions Copy() => (ClientOptions)MemberwiseClone();
}
