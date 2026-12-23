# Client shell: app, session, screens, settings

The application around a game: options and window, the screen loop, one running game (`GameSession`), the
camera, the menus, the settings, user folders and release builds. Rendering, input / UI and audio have their own files.

**Contracts of this area**
- The client reads `SimSnapshot`s and writes `Command`s. It never touches `SimWorld` while the runner runs
  (CLAUDE.md hard rule 3); `Terrain` and `BlueprintDb` are immutable and may be read.
- The client speaks to the machine (window, keys, pointer, clipboard, simple shapes) through the doors: [platform.md](platform.md).
- Per-game client modules live in `GameSession`: a field, the constructor, `Frame`, `Dispose`.
- Screens are `IScreen`s run by `AppHost`.
- A setting's missing field means its default, which is the behavior before the setting existed.

Files and top-level types of this area: [index/client.txt](index/client.txt) (generated).

## Client (`Rts.Client`)
- `GameApp`: options + window + screen loop (`Menus/AppHost`, `IScreen`): `MainMenuScreen` → `SettingsScreen` /
  `SkirmishSetupScreen` (slots, map settings: size 256…4096 from `GameConfig.MapSizes`, live `MapPreview`) → `LoadingScreen` (sim built on a worker thread) →
  `InGameScreen` (pause menu on Esc, end screen with `ArmyStats`). CLI game arguments still start a game directly.
  (I4) `Menus/UnitDatabaseScreen.cs` (main menu "Unit Database", `StartScreen.UnitDb` = `--unit-db [BP]`): every unit
  of every faction with its card and matchups; in a game the same `UnitDatabaseView` is the F12 overlay (input-ui.md
  "Unit card and unit database").
  `Menus/EndScreen.cs` (opened by `InGameScreen` / `NetInGameScreen`, `--endscreen`): result title, game time, one row
  per army with bars and the `ScoreGraph`; built only while the sim thread is stopped (copies from `SimWorld`);
  `Action` = Continue / Restart (off in multiplayer) / MainMenu. `Menus/MenuBackdrop.cs` (owned by `AppHost`): the
  animated menu background, a Highlands map generated on a worker thread under an orbiting camera.
  Partial files: `GameApp.cs` (`Run`: settings, window, start screen, screen loop), `GameApp.Demo.cs` (`SpawnDemo`,
  `--stress` units, `DebugKeys`). Selection marks and health bars are `UI/SelectionBrackets.cs` and `UI/HealthBars.cs`
  (input-ui.md "In-world feedback").
- `ClientOptions` (command line, `StartScreen`) is partial too: `ClientOptions.cs` (the fields, `Copy`),
  `ClientOptions.Parse.cs` (`Parse`: the switch over the arguments), `ClientOptions.Scenes.cs` (each `--scene`'s
  `ApplyDefaults`), `ClientOptions.Scenario.cs` ((A2) `--scenario NAME`, `--at TICK`, `--live TICKS`). Render switches that are not game
  options set their renderer's static directly in `Parse` (e.g. `--strata`, owner session 2026-12-01 `--icons on|off`
  = `IconRenderer.Enabled`, rendering.md).
- (R1) `CrowdScene`: `--scene crowd[:5k|:16k][:march|:fight|:corner]`, the fixed crowds the renderer is measured and compared on: same
  places, orders and seed each time, fog off, commanders hold fire. With `--fixed-clock` two runs give the same pixels; for times leave it
  out (the sim tick then runs inside the frame).
- `ScenarioScene` ((A2), [scenario.md](scenario.md) "Client scene"): `--scenario` plays the scenario file headless to
  `LiveTicks` (10) before TICK (default the file's `shot`, else its end), then starts a sandbox session on that world
  (the run's `GameRecording`, `ScenarioHooks` wrapping the session's tick hooks) that keeps playing the file live and
  holds at TICK; camera from the file's `camera` unless `--camera`, no fog, sandbox panel hidden (F9).
- `GameSession`: one running game (runner, camera, renderers incl. fog/wrecks, input, HUD, cursor hints,
  `GameAudio`); `Frame()` is the in-game frame. Add per-game client modules there (field + constructor + `Frame` +
  `Dispose`). `GameSession.CreateSimulation(cfg)`: `GameConfig` slots → `SkirmishSettings` (AI slots set
  `Army.IsAI` + `AiDifficulty`, so the in-sim skirmish AI drives them); fog `ViewArmy` = the human slot's army.
  Partial files: `GameSession.cs` (fields, constructor, `Outcome`, `ScreenshotInfo`, `Dispose`), `GameSession.Scenes.cs`
  (`CreateSimulation` with the demo and the `--scene` setups), `GameSession.Input.cs` (`HandleEscapeForPause`, the
  cheat-tool keys F9 / F10), `GameSession.Frame.cs` (`Frame`: update and draw order of the in-game frame).
- `RtsCamera` (`RtsCamera.cs`) · `SnapshotInterpolator`. Wheel zoom (V11, owner 2026-12-01),
  `CameraSettings.ZoomToCursor` (`ZoomToCursorMode`, append-only; Settings → Gameplay "Wheel zoom", saved as
  `AppSettings.ZoomMode`):
  - **Bar** (default; BAR's spring camera, Recoil SpringController.cpp): a wheel-in picks the ground point under the
    cursor and moves the camera along the ray through it (a homothety about the point: focus and distance scale
    together, so the point keeps its pixel), down to `MinDistance` (`CameraZoomMath.MinZoomDistance` 0.2 u, owner session
    2026-12-17: was 8; a view ~0.17 u high). Close-ups: `GameSession.Frame` sets the near clip plane per frame,
    `NearPlane` = a fifth of the distance, 0.03 .. 0.5 (0.5 from 2.5 u up, as before; `GameApp` starts with
    `DefaultNear` / `Far` 6000, `MenuBackdrop` puts them back); the camera keeps `GroundClearance` over the ground
    (2 u from 8 u up, a quarter of the distance below, at least 0.05 u); a zoom step arrives within a hundredth of
    the target under 1 u (`Arrived`, no snap). A wheel-out scales about the screen centre and
    stops at `MaxDistance`. Each step eases in ~0.25 s (`CameraZoomMath.BarBegin` sets the target from the current
    state, `BarEase` keeps every frame on the same homothety, so steps accumulate without jumps); a pan during a
    step carries it along. The pitch is the free `Tilt` (Ctrl + wheel, 5° near ground level .. 89° top-down,
    End = `Hotkeys.ResetTilt` back to 1.09 rad), not tied to the distance. Strategic far view: zoom out and tilt
    to top-down (no automatic top-down in this mode, by the owner's "tilt does not change with the zoom").
    Automated screenshot runs (`InputEnabled` false) keep the distance pitch, so `--camera` views and the shot list
    do not change.
  - **Recentre**: a wheel-in picks the ground point under the cursor (clamped to the map; kept while the mouse
    stays within 3 px) and the focus eases onto it with the distance's easing (pure `CameraZoomMath.Step`, rate
    11/s), the point ends at the centre; wheel-out keeps the centre; any pan cancels the recentre.
  - **KeepUnderCursor**: pre-V11 (the point under the cursor stays under it).
  In Recentre / KeepUnderCursor the pitch follows the distance (about 40° close, nearly top-down in the strategic
  view).
  - **Free look** (owner session 2026-12-01, Supreme Commander's Space + mouse; Space stays the pause): hold
    `Hotkeys.FreeLook` (W) and move the mouse: right / left turns like Alt + middle drag (0.006 rad/px), up lowers
    the camera down to ground level (`MinTilt` 5°, the horizon and the sky in view), down raises it to top-down
    (0.005 rad/px, `CameraZoomMath.FreeLook`); in Bar mode it moves the same `Tilt` as Ctrl + wheel, in the other
    two modes it only rotates. The cursor is hidden and moves freely (no warp per frame: under XWayland a warp drops
    the motion events that follow it); within 40 px of the window edge (`CameraZoomMath.NearEdge`) and on release
    it goes back where the look started; the view stays (Home / End reset). The wheel keeps zooming, aimed at that
    point. Off while typing (`KeysEnabled`, set by `CameraFrame`) and under the cinematic camera (`EndFreeLook`). Tests: `CameraZoomMathTests`, `CameraBarZoomTests`. `GameSession.Camera.cs` (`CameraFrame`) runs, each
  frame, the cinematic camera when on ([rendering.md](rendering.md) "Cinematic camera"), else `CameraFollow`
  (Ctrl+F, [input-ui.md](input-ui.md)) and `RtsCamera.Update`.
- (owner session 2026-11-17) `ModelStudio`: `--scene studio:ID [--studio-views yaw:pitch:dist[:fwd:up],...]
  [--studio-build ID]`, a photo studio for one unit model. `Setup` spawns the unit (any blueprint id, variants with
  '+') for army 0 on the flattest dry spot near the centre of a 256 plains map, away from deposits, props cleared,
  facing 30° left of the sun's azimuth (three-quarter key light on the front-left); `--studio-build` makes a factory
  unit build (infinite resources). In the session `Frame` turns input and HUD off and skips the shield bubbles; the
  camera goes round the unit through the views (`RtsCamera.PitchOverride` and `LookAtPoint`, close-ups below
  `MinDistance`) and `AfterFrame` saves each one, `OUT_1.png .. OUT_N.png`, and a contact sheet `OUT_sheet.png` next
  to `--screenshot OUT.png` (default `screenshots/studio.png`; `OUT.png` itself = the last view). (Owner session 2026-12-12)
  `--model-swap BP=SHAPE` puts a shape no blueprint uses yet on BP (rendering.md "Nitrous model and model swaps"). (Owner session
  2026-12-16) `--export-hitboxes [FILE]` (Program.cs, before any window: fits `data/hitboxes.json`, then exits) and
  `--hitboxes` (ClientOptions: the hitbox overlay on at start), rendering.md "Hitboxes from the models".
  (Track C, C2) `--cad on|off` (`UnitRenderer.CadCli`, wins over the Graphics preset) and `--cad-info`
  (`UnitModels.CadInfo`: a table per CAD model built), both game args of `ClientOptions.Parse`; the studio draws a
  `cad:` shape (or a `--model-swap BP=cad:NAME`) like a game: rendering.md "CAD models". (Track C, C3) The debug options
  `--cad-pose JOINT=V[,...]`, `--cad-clip NAME[@T]`, `--cad-joints` set the statics of `CadDebug`; `--studio-clip
  NAME@T[,T...]` or `NAME@FROM-TO:FPS` (`ModelStudio.ClipCli`) shoots every view at every clip time (views × times; past 24
  shots only the numbered PNGs, no sheet). `AfterFrame` flushes raylib's 2D batch before it reads the pixels.
  `GameContext.CadAnim` = the renderer's animator, for the sandbox.
- (V13) Shot list, the visual regression set (rendering.md "Art direction"): `--shotlist [FILE] [--shot-size WxH]
  [--out DIR] [--only a,b] [--tile W]` (defaults `data/visual/shotlist.txt`, 1920x1080, `screenshots/shotlist`, tile
  640). `ShotList` (`ShotList.cs`, pure, tested: the file format `name | client arguments | tick | zoom=x,z,dist |
  zoom=dist ...`, the hidden child argument `--shot-views`, the `SHOT` result line, the sheet layout and labels;
  types `ShotScene`, `ShotView`, `ShotResult`) and its driver `ShotList.Run.cs` (`TryRun`, called by `Program` after
  the cross-OS verify): one child client per scene (`Environment.ProcessPath`, plus the entry dll under `dotnet`)
  with the scene's arguments and `--screenshot OUT/scene.png --size --nosound --novsync --shot-tick T --shot-views`,
  then `OUT/sheet.png` (one row per scene, one column per view, label = name, zoom, GPU ms) through a hidden raylib
  window and `OUT/shots.txt` (the `SHOT` lines, per-stage GPU ms, the scenes' printed positions); exit 1 = a view
  gave no image. `ShotCapture` (child side; `GameSession._shot`, hooks in `GameSession.Frame.cs`, the loop of
  `GameApp` ends on `ShotCapture.Finished`): the sim runs at 8x to the tick and freezes there exactly
  (`SimRunner.BeforeTick`), per view the camera looks at the point (or the scene's own target) from its distance,
  20 frames settle, 30 are measured (`FrameProfiler.GpuWindowMs`), the PNG `NAME_zoom.png` is saved; no HUD, no
  input, the strategic / experimental banners skipped. 30 shots take 80-120 s.
- **The clock of everything drawn** (R1, `FrameClock.cs`): code that draws, animates or reads the pointer asks `FrameClock.Time` /
  `Dt` / `Mouse`, never the doors behind it (`GameWindow.Time` / `FrameTime`, `UserInput.MousePosition`), and a screen that waits for a background
  `Task` calls `FrameClock.Await` before it looks at it. With `--fixed-clock` a frame is then 1/60 s, `FixedPump` steps the sim
  from the frame (no sim thread, a tick every 6 frames at speed 1) and two runs of a command give the same pixels, on a
  loaded machine too. The shot list always uses it. A network game keeps its thread, so it does not repeat. Test: `FixedPumpTests`.
- (A6) Thumbnail check of the shot list: `--shotlist ... --compare [DIR]` / `--bless [DIR]` (default
  `tests/Rts.Client.Tests/Fixtures/shots`). After the shots, `ShotList.Thumbs.cs` (raylib CPU image calls only:
  `LoadThumb`, `SaveThumb`, `CompareThumbsOfRun`) turns every view's PNG into a 240x135 RGB thumbnail (an 8x8 box
  filter of 1920x1080, 5 bits per channel) and compares it with the stored `scene_zoom.png`; one `THUMB scene zoom
  verdict` line per view, then `shotlist compare|bless: N views, F failed, ...`. The pure part `ShotList.Compare.cs`
  (tested in `ShotListCompareTests`): `Downscale`, `Quantize`, `Luma`, `CompareThumbs` -> `ThumbCompare` /
  `ThumbVerdict` (Pass, New = no stored thumbnail, Missing = no image or its client failed, Blank = mean luma < 12 or luma spread < 3,
  Changed = mean absolute channel difference > 18, > 25 % of the pixels off by more than 48, or more than 3 hot
  blocks: `HotBlockCount`, 15 px blocks whose mean difference is > 12; a view marked `loose` in the shot list, e.g.
  `close=30 loose`, is judged by whole-frame numbers only, > 45 or > 50 %; none is now), `ThumbTag`, and
  `EncodePng` (its own PNG writer, per-row filter + zlib smallest: raylib's writer made 1.7x larger files). Compare
  writes the new thumbnails to `OUT/thumbs/` and exits 1 on a Missing / Blank / Changed view, or when every view is New; bless overwrites the
  stored ones except a blank or missing view. Failing tiles get a red frame and their verdict on `sheet.png`; every
  label shows `thumb ok D`. All 30 thumbnails take 758 KB in git (budget 1 MB). Why blocks: with the unit shader
  broken the units vanish, 2-6 % of a frame, under any whole-frame tolerance; the blocks fail 6 of the 30 views (5-28 hot
  blocks: the four battle close views, cybran_lineup close / mid)
  while two runs of the same code give the same pixels in all 30 views (R1: fixed clock, picture read before the swap; two whole
  lists taken at the same time, each the other's load), fire, smoke and waves included. So a view that fails has changed; a view
  that does not repeat is a fault to find, not a mark to set. The stored thumbnails belong to a hidden window, really 1920x1080
  (DEV_GUIDE "Visual checks"). check.py nightly line `shot thumbs`; an intended look change re-blesses (`--shotlist --bless`) in
  the same commit.

- Pause menu "Load Game": `AppHost.Go(next, keepOld: true)` keeps the paused `InGameScreen` alive; `SaveListScreen`
  (`returnTo`) owns it: Back returns to it, loading a save disposes it.

- User folders & release builds (wave 7a; DEV_GUIDE "Packaging"): `Rts.Sim/Persistence/UserDirs` resolves the folders once
  at startup (`UserDirs.Apply()` in Program.cs → `SaveStore.SavesDir/ReplaysDir`). Rule: a `release.txt` marker next to
  the executable (written by `tools/package/package.sh`) = release mode → saves/replays/screenshots in
  `$XDG_DATA_HOME/RtsGame` (`%APPDATA%\RtsGame`); otherwise (dotnet run, tests, Bench) relative to the cwd as before;
  `RTS_USER_DIR` overrides. Settings always `$XDG_CONFIG_HOME/RtsGame/settings.json`; `data/` found by walking up from
  the exe. `CrashLog` (user data dir `crash.log`, main thread + unhandled + first sim-thread fault), `AppVersion.Label`
  (main menu), `AppIcon` (procedural window icon, `--export-icon`).

- Settings (wave 7a): `Menus/SettingsScreen` has three tabs (Audio & Display / Graphics / Gameplay; `--settings-tab
  audio|graphics|gameplay`), also opened from the pause menu (`returnTo` = the paused game, like the save list; not in
  multiplayer, where leaving `NetInGameScreen` would stall the lockstep turns). `AppSettings` fields: `Shadows`,
  `ParticleQuality` (0..2 → 0.35/0.65/1), `TerrainDetail` (-1 auto, 0..3 forced LOD), `VSync`, `FpsCap` (0/30/60/120/144),
  `UiScale` (0.8..1.5), `EdgeScroll`, `PanSpeed`/`ZoomSpeed` (0.5..2), `Autosave` (read by the autosave), (V1) `PostFxQuality` (0 Low ..
  3 Ultra, default 2) and `RenderScale` (0 = the preset's), applied as `PostFx` switches (rendering.md "Frame pipeline"), (I5)
  `HudLayout` / `HudCentreBand` / `HudHide` / `TeamPalette` (input-ui.md "Interface look"), (I9) `UnitResponses` (row "Unit
  responses" beside the voice rows, `AudioSettings.UnitResponses`, audio.md "Sound identity"). `LoadFrom`
  clamps (`Normalize`); missing fields = defaults = the behavior before the settings existed. `Menus/GraphicsSettings`
  (`Init` after `GameWindow.Open`, `Apply` on every change, all live) writes static switches read by the renderers:
  `ShadowMap.Enabled` (skips the unit depth pass, `shadowOn = 0`), `ParticleSystem.Quality` (folded into `Lod`),
  `TerrainRenderer.ForceLod`, `Ui.UserScale` (× automatic `Ui.S`), `CameraSettings` (read by `RtsCamera`), plus
  VSync (`GameWindow.AddFlag` / `RemoveFlag`) and `GameWindow.SetTargetFps` (only called once a cap is chosen). Precedence:
  `--novsync` and `--terrain-lod` win for that run (the screen shows a note); `--screenshot` runs use defaults.

The other bullets of the old "Client" section are in [rendering.md](rendering.md), [input-ui.md](input-ui.md) and
[audio.md](audio.md).
