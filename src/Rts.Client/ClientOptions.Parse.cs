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

public sealed partial class ClientOptions
{
    public static ClientOptions Parse(string[] args)
    {
        var o = new ClientOptions();
        StartScreen? screen = null;
        bool gameArg = false, playArg = false; // (I4) playArg = a game flag other than the capture ones
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException("missing value for " + a);
            // Window/audio/fog flags don't force a direct game (they also apply to games started from the menus).
            if (a is not ("--size" or "--gfx" or "--gpu" or "--lose-device" or "--lose-window" or "--validation" or "--novsync" or "--menu" or "--setup" or "--settings" or "--autostart" or "--flow-test"
                or "--nofog" or "--nosound" or "--sound" or "--volume" or "--sfx-volume" or "--music-volume" or "--nomusic" or "--name"
                or "--perf-log" or "--perf-plain" or "--fixed-clock" or "--hidden" or "--mouse" or "--terrain-lod" or "--settings-tab" or "--render-scale" or "--postfx"
                or "--terrain-shadows" or "--strata" or "--unit-lod" or "--sun-elevation" or "--minimap" or "--hud" or "--detail"
                or "--materials" or "--anim" or "--icons" or "--model-swap" or "--lights" or "--damage" or "--trails" or "--soft" or "--buildfx" or "--labfx" or "--watersky"
                or "--bind" or "--keys-capture" or "--ui-gallery" or "--ai-intent" or "--unit-db" or "--hitboxes"
                or "--cad" or "--cad-info" or "--cad-pose" or "--cad-clip" or "--cad-joints" or "--cad-dir" or "--cad-test")) { gameArg = true; playArg |= a is not ("--screenshot" or "--frames"); }
            switch (a)
            {
                case "--seed": o.Seed = int.Parse(Next()); break;
                case "--map": o.MapSize = int.Parse(Next()); o.MapSizeGiven = true; break;
                case "--players": o.Players = int.Parse(Next()); o.PlayersGiven = true; break;
                case "--faction": o.Faction = Next(); break;
                case "--factions": o.Factions = Next().Split(','); break;
                case "--options":
                    o.GameOptions = Next();
                    try { Rts.Sim.GameOptions.Parse(o.GameOptions); }
                    catch (FormatException e) { throw new ArgumentException(e.Message); }
                    break;
                case "--preset":
                    string pn = Next();
                    if (!MapPresets.TryParse(pn, out o.Preset)) throw new ArgumentException("unknown preset " + pn + " (plains, lakes, highlands, canyon, archipelago)");
                    o.PresetGiven = true;
                    break;
                case "--mapfile": o.MapFile = Next(); break;
                case "--biome": // (8b-3)
                    string bn = Next();
                    if (!Rts.Sim.Map.Biomes.TryParse(bn, out var biome)) throw new ArgumentException("unknown biome " + bn + " (temperate, desert, tundra, lava, tropical)");
                    o.Biome = biome;
                    break;
                case "--water": o.WaterAmount = float.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture); break;
                case "--menu": screen = StartScreen.MainMenu; break;
                case "--setup": screen = StartScreen.Setup; break;
                case "--settings": screen = StartScreen.Settings; break;
                case "--settings-tab": SettingsScreen.Tab = SettingsScreen.ParseTab(Next()); screen ??= StartScreen.Settings; break;
                case "--bind": o.Bind = Next(); break; // (10b-1)
                case "--keys-capture": KeyBindingsScreen.CaptureCli = Next(); SettingsScreen.Tab = SettingsScreen.ParseTab("keys"); screen ??= StartScreen.Settings; break;
                case "--pause-menu": o.PauseMenu = true; break;
                case "--autostart": o.AutoStart = true; break;
                case "--flow-test": o.FlowTest = o.AutoStart = true; break;
                case "--endscreen": o.EndScreen = true; break;
                case "--ui-gallery": o.UiGallery = Next(); break; // (I5)
                case "--demo": o.Demo = true; break;
                case "--size":
                    var wh = Next().Split('x');
                    o.Width = int.Parse(wh[0]); o.Height = int.Parse(wh[1]);
                    o.SizeGiven = true;
                    break;
                case "--screenshot": o.ScreenshotPath = Path.GetFullPath(Next()); break;
                case "--frames": o.Frames = int.Parse(Next()); break;
                case "--shot-views": o.ShotViews = Next(); break; // (V13) child of --shotlist (ShotCapture.cs)
                case "--shot-tick": o.ShotTick = int.Parse(Next()); break;
                case "--camera":
                    var c = Next().Split(',').Select(float.Parse).ToArray();
                    o.CameraXZD = new Vector3(c[0], c[1], c[2]);
                    if (c.Length > 3) RtsCamera.StartTilt = Math.Clamp(c[3], 5f, 89f) * MathF.PI / 180f; // (V9) tilt, degrees
                    break;
                case "--select": o.Select = Next().ToLowerInvariant(); break;
                case "--ui-demo": o.UiDemo = true; break;
                case "--tech-demo": o.TechDemo = true; break;
                case "--scene": o.Scene = Next().ToLowerInvariant(); break;
                case "--studio-views": ModelStudio.ViewsCli = Next(); break; // (owner session) ModelStudio.cs
                case "--studio-build": ModelStudio.BuildCli = Next().ToLowerInvariant(); break;
                case "--model-swap": UnitModels.ParseSwaps(Next()); break; // (owner session 2026-12-12) UnitModels.Swap.cs
                case "--labfx": Rendering.Fx.FxLibrary.Cli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // the effects of the owner's laboratory on|off
                case "--cad": Rendering.UnitRenderer.CadCli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (track C, C2) CAD models on|off
                case "--cad-dir": Rendering.Cad.CadAsset.ExtraRoot = ExistingDir(Next(), a); break; // (track C, G1) a second folder of CAD models
                case "--cad-test": o.CadTest = Next(); break; // (track C, G1b)
                case "--stage": o.Stage = Next(); break; // (track C, G1)
                case "--stage-video": o.StageVideo = Path.GetFullPath(Next()); break;
                case "--stage-fps": o.StageFps = Rendering.Cad.CadStage.ParseFps(Next()); break;
                case "--cad-pose": Rendering.Cad.CadDebug.Pose = Rendering.Cad.CadDebug.ParsePose(Next()); break; // (track C, C3) debug tools: CadDebug.cs
                case "--cad-clip": Rendering.Cad.CadDebug.Clip = Rendering.Cad.CadDebug.ParseClip(Next()); break;
                case "--cad-joints": Rendering.Cad.CadDebug.Joints = true; break;
                case "--studio-clip": ModelStudio.ClipCli = Next(); Rendering.Cad.CadDebug.ParseTimes(ModelStudio.ClipCli); break;
                case "--cad-info": UnitModels.CadInfo = true; break; // (track C, C2) print each CAD model's nodes when built
                case "--ui-place": o.UiPlace = Next(); break;
                case "--ui-formation": o.UiFormation = Next(); break;
                case "--ui-waypoints": o.UiWaypoints = Next(); break;
                case "--ui-pings": o.UiPings = Next(); break;
                case "--ui-orders": o.UiOrders = Next(); break; // (I3)
                case "--ui-groups": o.UiGroups = Next(); break; // (I1)
                case "--ui-stall": o.UiStall = Next(); break; // (I1)
                case "--ui-cursor": o.UiCursor = Next(); break; // (I3)
                case "--unit-card": o.UnitCard = Next(); break; // (I4)
                case "--unit-db": o.UnitDb = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : ""; break; // (I4)
                case "--mouse":
                    var mp = Next().Split(',').Select(float.Parse).ToArray();
                    o.MousePos = new Vector2(mp[0], mp[1]);
                    break;
                case "--stress": o.Stress = int.Parse(Next()); o.Demo = true; break;
                case "--fxtest": o.FxTest = true; break;
                case "--gallery": o.Gallery = true; break;
                case "--novsync": o.NoVsync = true; break;
                case "--gfx": // (VK4)
                    string gfx = Next();
                    o.Vulkan = gfx == "vk" || (gfx == "gl" ? false : throw new ArgumentException("--gfx " + gfx + ": gl or vk"));
                    break;
                case "--gpu":
                    o.Gpu = Next();
                    if (o.Gpu != "cpu" && !int.TryParse(o.Gpu, out _)) throw new ArgumentException("--gpu " + o.Gpu + ": a number or cpu");
                    break;
                case "--lose-device": o.LoseDevice = int.Parse(Next()); break; // (VK4)
                case "--lose-window": o.LoseWindow = int.Parse(Next()); break; // (VK8)
                case "--validation": o.Validation = true; break; // (VK8)
                case "--perf-log": Rendering.PerfLog.Enabled = true; break;
                case "--perf-plain": Rendering.PerfLog.Enabled = Rendering.PerfRun.Plain = true; break; // (R1)
                case "--terrain-lod": Rendering.TerrainRenderer.ForceLod = int.Parse(Next()); break;
                case "--render-scale": Rendering.PostFx.RenderScaleCli = float.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture); break; // (V1)
                case "--postfx": Rendering.PostFxMath.ParseSpec(Rendering.PostFx.SpecCli = Next(), default); break; // (V1) validated here, applied by GraphicsSettings
                case "--strata": Rendering.TerrainRenderer.StrataCli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (V2) terrain strata on|off
                case "--terrain-shadows": Rendering.TerrainRenderer.SelfShadowsCli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (9b-2)
                case "--detail": Rendering.DetailTextures.Enabled = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (owner session) unit detail atlas
                case "--materials": Rendering.UnitRenderer.MaterialsCli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (V3) unit materials on|off
                case "--anim": Rendering.UnitRenderer.AnimCli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (V5) unit parts and animation on|off
                case "--lights": Rendering.Lights.Cli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (V7) dynamic lights on|off
                case "--damage": Rendering.DamageFx.Cli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (V7) damage smoke / fire / char on|off
                case "--soft": Rendering.Lights.SoftCli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (V7) soft particles on|off
                case "--trails": Rendering.Ribbons.Cli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (V7) ribbon trails, contrails on|off
                case "--watersky": Rendering.WaterSky.Cli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (V9) water depth / refraction / reflection / foam, sky dome, clouds on|off
                case "--buildfx": Rendering.BuildFx.Cli = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (V6) build / reclaim / capture / weapon beam effects on|off
                case "--light-stress": Rendering.Lights.Stress = int.Parse(Next()); break; // (V7) N extra lights over the view (perf)
                case "--unit-lod": Rendering.UnitRenderer.LodCli = Rendering.UnitLod.ParseCli(Next()); break; // on|off|PIXELS
                case "--sun-elevation": Rendering.TerrainRenderer.SetSunElevation(float.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture)); break;
                case "--minimap": UI.MinimapView.ApplySpec(new AppSettings(), Menus.GraphicsSettings.MinimapCli = Next()); break; // validated here, applied at startup
                case "--hud": UI.UiLayout.ApplySpec(new AppSettings(), Menus.GraphicsSettings.HudCli = Next()); break; // (I5) same
                case "--nofog": o.NoFog = true; break;
                case "--ai-intent": o.AiIntent = true; break; // (A8)
                case "--hitboxes": Rendering.HitboxOverlay.On = true; break; // (owner session 2026-12-16) hitbox edges; in game Ctrl+F8
                case "--icons": Rendering.IconRenderer.Enabled = Rendering.UnitLod.ParseOnOff(Next(), a); break; // (owner session 2026-12-01) strategic icons; in game F2
                case "--sandbox": o.Sandbox = true; break;
                case "--exec": o.Exec = Next(); o.Sandbox = true; break;
                case "--debugwater": TerrainRenderer.DebugWaterLevel = float.Parse(Next()); break;
                case "--saves": screen = StartScreen.Saves; break;
                case "--replays": screen = StartScreen.Replays; break;
                case "--load": o.LoadPath = Next(); screen = StartScreen.LoadFile; break;
                case "--replay": o.ReplayPath = Next(); screen = StartScreen.ReplayFile; break;
                case "--cinematic": Rendering.CinematicCamera.StartOn = true; break; // (V11)
                case "--seek": o.SeekTick = int.Parse(Next()); break;
                case "--replay-speed": o.ReplaySpeed = float.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture); break;
                case "--save-at": o.SaveAt = int.Parse(Next()); break;
                case "--save-dialog": o.SaveDialog = o.PauseMenu = true; break;
                case "--write-replay": o.WriteReplay = true; break;
                case "--autosave-every": o.AutosaveEvery = int.Parse(Next()); break;
                case "--host":
                    o.HostPort = i + 1 < args.Length && int.TryParse(args[i + 1], out int hp) ? hp : Rts.Net.Session.NetSession.DefaultPort;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out _)) i++;
                    screen = StartScreen.Multiplayer;
                    break;
                case "--join": o.JoinAddress = Next(); screen = StartScreen.Multiplayer; break;
                case "--name": o.PlayerName = Next(); break;
                case "--observe": o.Observe = true; break;
                case "--net-vote-demo": o.NetVoteDemo = true; break;
                case "--net-lost-demo": o.NetLostDemo = true; break; // (12a-1)
                case "--load-mp": o.LoadMpSave = Next(); screen = StartScreen.Multiplayer; break; // (10a-3)
                case "--multiplayer": screen = StartScreen.Multiplayer; break;
                case "--help-overlay": o.HelpOverlay = true; gameArg = true; break;
                case "--diplomacy": o.Diplomacy = true; gameArg = true; break;
                case "--teams": o.Teams = Next().Split(',').Select(int.Parse).ToArray(); gameArg = true; break;
                default:
                    if (ParseScenarioArg(a, Next, o)) break; // (A2) ClientOptions.Scenario.cs
                    if (AudioSettings.ParseArg(a, Next, o.Audio))
                    {
                        if (a is "--volume" or "--sfx-volume" or "--music-volume" or "--nomusic") o.VolumeGiven = true;
                        break;
                    }
                    throw new ArgumentException("unknown argument " + a);
            }
        }
        if (o.Stage == null && (o.StageVideo != null || o.StageFps != null)) // (track C, G1) else it would start a game
            throw new Rendering.Cad.StageError("--stage-video and --stage-fps need --stage NAME|FOLDER|all");
        o.StartScreen = screen ?? (o.UnitDb != null && !playArg ? StartScreen.UnitDb : gameArg ? StartScreen.Game : StartScreen.MainMenu);
        if (o.CadTest != null && (!o.Sandbox || o.Stage != null || o.StartScreen != StartScreen.Game || o.Scenario != null)) // (track C, G1b)
            throw new Rendering.Cad.StageError("--cad-test NAME[,NAME...]|all needs --sandbox and a direct start: not a menu, a scenario, a saved game, a replay or --stage");
        ApplySceneDefaults(o); // ClientOptions.Scenes.cs
        if (o.ShotViews != null) o.Frames = 20000; // (V13) the capture ends the run (ShotCapture.Finished)
        return o;
    }

    private static string ExistingDir(string dir, string option) =>
        Directory.Exists(dir) ? Path.GetFullPath(dir) : throw new ArgumentException($"{option}: the folder '{dir}' does not exist");
}
