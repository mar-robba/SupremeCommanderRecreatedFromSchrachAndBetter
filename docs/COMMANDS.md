# Commands and flags

Every command and command-line flag, run from the repo root. Do not read it whole: `command grep -n '^## ' docs/COMMANDS.md`,
then the section, or grep the flag. The commands of every day are in [CLAUDE.md](../CLAUDE.md). A new option adds its line here.

## Build, tests, gates
- Build all: `dotnet build Rts.slnx`
- Tests: `dotnet test tests/Rts.Sim.Tests`, `dotnet test tests/Rts.Client.Tests` and `dotnet test tests/Rts.Net.Tests` (headless, must stay green)
- Test tiers (DEV_GUIDE "Tests"): `python3 -I tools/test/check.py merge|medium|mega [--only LINE] [--record]` (budgets: merge 4 min = the merge gate, `tools/agents/merge-check.sh <log>` wraps it; medium 15 min, every 6 merges; mega no limit, end of a track and before a push; exit 1 = a line failed); `merge` runs the main tests of what changed (in main after a merge `--base HEAD^1`); a green run notes its tree, which the git hooks ask for on a merge into main and a push
- (R1) Client logs: `python3 -I tools/test/client_log.py LOG | REF HEAD [--force]` (numbers of a `--perf-log` run, or two compared; refused when the GPU clocks differ by more than 10 % or the power states differ: mains / battery, profile)
- Perf history (A5, DEV_GUIDE "Perf check", `docs/perf/README.md`): `python3 -I tools/test/perf.py [--base main] [--runs 3] [--loads units2000,armies8,ai8] [--client] [--record] [--plot]`
  (~4 min with `--base`: three bench loads interleaved with a main copy, median per stage, flagged stages first (> +10 % and > a floor); exit 1 = flagged, 2 = machine busy / on battery / nothing to compare; orchestrator after each merge: `--record --plot`)
- Architecture docs (hard rule 11, DEV_GUIDE "Architecture docs gate"): `python3 -I tools/arch/arch.py check` (also a
  test in every suite) | `sync` (regenerate the indexes after adding/renaming files, types, enum values) | `where FILE`
  (which doc describes it) | `review [main] [branch]` (a branch against its docs, before a merge)
- (VK1) raylib's names into the client's doors: `python3 -I tools/client/doors.py [ROOT] [--dry]` (default: this checkout; a second run changes nothing; exit 1 = the list of what it
  could not convert). For a branch opened before VK1 the order of the merges matters: head of the script. Tests: `python3 -I tools/test/test_doors.py`
- Replay corpus (A6, architecture/testing.md "Replay corpus"): `python3 -I tools/test/rebless.py [--check] [--only NAME,...]` (re-simulates the 12 golden entries of `tests/Rts.Sim.Tests/Fixtures/replays`, a table of what moved: facts old -> new, systems by sub-hash; without `--check` rewrites them: a module that moves the reference values runs it in its re-baseline commit; bench `corpus check|record`)

## Benches and headless games
- Benchmark (headless sim, Release): `dotnet run -c Release --project tools/Rts.Bench -- <unitsPerSide> <ticks> [threads] [mapSize] [armies]`
  (env `BENCH_WARMUP=1` = JIT warm-up first, `BENCH_ALLOC=1` = allocations per stage; DEV_GUIDE "Profiling")
- Scale probe (E1, architecture/tools.md): `dotnet run -c Release --project tools/Rts.Bench -- scale <mapSize> [players=8] [unitsPerArmy=600] [ticks=300]` (bytes per structure, setup stages, ticks, snapshot bytes, save / load of one game at that size; 4096 needs ~5.5 GB: run it alone)
- Unit duels (balance, AI_TUNING "Unit balance"): `dotnet run -c Release --project tools/Rts.Bench -- duel <unitA> <unitB> [mass=2000] [seed] [mapSize]`
  (unit = blueprint id or `faction:role`, e.g. `uef:tank_t1`); grids: `... -- duelmatrix <factionA> [factionB] [masses=600,2000,6000] [seeds=3]`
- Crowd movement (E5, architecture/pathing.md "Tests"): `dotnet run -c Release --project tools/Rts.Bench -- movebench <scenario|all> [--seed N] [--diag]`
  (gap 6 / 12 x 50 / 200 tanks, crossing groups, a blob, a base exit, a strait, two gaps, each vs a free-flow twin: t90, ratio, overlap-s, stuck > 3 s, repaths; < 3 s; exit 1 = a target missed: today gap6_200 overlap / stuck and twogap_200 alt, open; `--diag` = where the overlap and the stuck units are)
- Unit numbers vs FAF 3810 (docs/balance/README.md): `python3 -I tools/balance/fidelity.py [--unit X] [--role R|CLASS] [--field F] [--csv]`
  (drift per unit / field, medians; `BalanceSheetTests` = cost bands, dominated units, the "Exceptions" list)
- AI vs AI match (headless): `dotnet run -c Release --project tools/Rts.Bench -- ai [maxMinutes] [mapSize] [seed] [normal,hard] [threads] [players] [preset] [factions] [options]`
  (`options` = a game options spec as `--options` below, e.g. `victory=supremacy,prebuilt=on,cap=250`)
- AI matrix (A8, architecture/tools.md "AI matrix", AI_TUNING "Standard matrices"): `... -- aimatrix <quick|nvn|hvn|hvh|evn|cvu|ffa|archipelago|2v2> [--minutes M] [--seeds LIST] [--par N] [--games] | --list`
  (a named set of AI matches, one child process each, a fixed 10-line summary: finished, mean end, win shares ± noise, lopsided / stalled, roster use, AI ms/tick p95; the acceptance check of every AI module)
- Mechanic coverage (architecture/testing.md): `... -- ai ... --coverage [file.json]` prints which events / orders / commands fired and which blueprints were never built;
  gate: `... -- coverage [standard|quick] --require [--json FILE]` (fixed AI matrix, exit 1 = a key of `tools/coverage/required.txt` never fired)
- Fuzz (A3, architecture/testing.md "Fuzz run"): `dotnet run -c Release --project tools/Rts.Bench -- fuzz <seed> <ticks> [players] [map] [threads] [mixed|plausible|invalid] [--coverage]`
  (random valid and invalid commands of every type, invariants every 50 ticks, save/load and replay hash checks; exit 1 = crash / broken invariant / mismatch, with a replay in `/tmp/rts-fuzz/`);
  `... -- fuzz replay FILE [threads] [--trace UNIT[@TICK]]` re-simulates it with the invariants; `ai ... --invariants` checks them in an AI match
- Roster check (A14, architecture/testing.md "Roster check"): `dotnet run -c Release --project tools/Rts.Bench -- roster [uef|cybran] [--only ID]` (every buildable unit is built, moves, shoots, dies; without filters also the battle; exit 1 = a failure)
- Scenarios (A2, architecture/scenario.md; files `data/scenarios/*.txt` = header, `at T: ...` lines, `expect ...`): `dotnet run -c Release --project tools/Rts.Bench -- scenario <name|file|all> [--notes]` (exit 1 = a failed expectation, or with `all` a scenario-only coverage key that never fired);
  client scene `dotnet run --project src/Rts.Client -- --scenario NAME [--at TICK] [--live TICKS] --screenshot screenshots/<name>.png` (plays the file to TICK and holds there; `--live` = the last ticks played in the client, default 10: 80+ to see shots, recoil, dust)

## Map files
- Map files (architecture/map.md "Map files"): `dotnet run -c Release --project tools/Rts.Bench -- mapexport <out.rtsmap> <mapSize> <seed> <players> [preset] [name] [--water X] [--exact] [--desc T] [--biome B]`;
  the pack: `... -- mapexport --pack tools/maps/pack.txt data/maps`; which seeds pass the checks: `... -- mapexport --scan <size> <players> <preset> <seed0> <count>`

## Play and client flags
- Play: `dotnet run --project src/Rts.Client` (main menu), or straight into a game:
  `dotnet run --project src/Rts.Client -- [--demo] [--map 256|512|1024|2048|4096] [--seed N] [--players N] [--preset plains|lakes|highlands|canyon|archipelago] [--water 0..1]`
- The engine is Vulkan (1.3) since VK8; `--gfx gl` = the old one (raylib, OpenGL), until it is deleted. A machine without Vulkan gets a message that names the flag, never the other engine by itself. What was never tested on Vulkan: `roadmap2/track-R-render-core.md`, VK8 "Not tested yet".
  More about playing:
  (`--mapfile NAME` = play on the map file `data/maps/NAME.rtsmap` (or a path) instead of a generated map; also presets `--setup`)
  (`--biome temperate|desert|tundra|lava|tropical` = visual biome (terrain/water/sky/trees, no sim effect; default = the map file's or temperate); also presets `--setup`)
  (`--faction ID` = local player's faction, `--factions a,b,...` = per slot in order, `random` allowed; ids = `data/factions/*.json`;
  both also preset `--setup`)
  (`--options SPEC` = game options, keys `victory=assassination|supremacy|annihilation|sandbox`, `cap=1..16384`,
  `resources=normal|low|high`, `fog=normal|explored|none`, `speed=adjustable|normal|fast`, `cheats=on|off`, `prebuilt=on|off`,
  (M8 lobby rules, game-options.md) `share=full|untildeath`, `restrict=noair+not3+nonukes+...|none`, `aires=X`, `aibuild=X` (AI income / build x0.1..10), `norush=MIN`, `norushradius=R`,
  e.g. `--options victory=supremacy,cap=500,cheats=off`; also presets `--setup` and `--host`; `--teams 1,1,2,2` = team per slot
  (0 = none); `--diplomacy` opens the F4 diplomacy panel at start; in-game chat Shift+Enter = to allies (multiplayer))
  (A8) `--ai-intent` = the AI intent overlay (F11) at start: per AI army the plan, objective + strength ratio, eco state, last decisions; observer / replay / sandbox / cheats on only;
  (`--menu` / `--setup` / `--settings` open a menu screen, e.g. for screenshots; `--settings-tab audio|graphics|gameplay|minimap|keys`; (10b-1) `--keys-capture ID` (Keys tab with the capture prompt for that entry), `--bind "Stop=F11,Patrol=Ctrl+G"` (key bindings for this run, ids = `Hotkeys` field names; `scheme=Hotbuild` picks the Hotbuild key scheme); `--pause-menu` / `--endscreen` / `--help-overlay` (F1) show overlays;
  `--hidden --screenshot F.png` (VK4): the frame drawn by Vulkan, without a window or a desktop (with `--gfx gl` a window nobody sees, which needs a desktop); `--gpu N|cpu` = the card by its number, or the processor-only driver;
  every menu, panel, `--hud` / `--ui-*` hook, `--ui-gallery` and `--stage` works with it; behind the interface there is the ground with its light, fog of war, sky (VK5), water, effects and shields (VK6), units (R4, R5), trees, rocks and wrecks (VK7), the strategic zoom (R6); what is not there yet: "Play" above;
  `--validation` (VK8, only with Vulkan): the validation layer also in a Release build (a Debug build has it when it is installed); a machine without it is an error, one message = exit code 1;
  `--lose-window N` (VK8, only with Vulkan and a window): at frame N the desktop takes the window's surface away for good: autosave, message, exit code 1;
  a window without a desktop (tests, long runs): `SDL_VIDEO_DRIVER=offscreen`, without `--hidden`;
  `--lose-device N` (VK4, only with Vulkan): from frame N the card answers as a lost one does: autosave, report, message, exit code 1; nothing real is broken;
  `--bare` (VK5): both paths leave out icons, text and panels (the shapes of `Draw3D` stay), so `--reference data/visual/bare.txt --a "--gfx gl" --b "--gfx vk" --out DIR` gives the empty maps of both paths, to look at side by side;
  `--wake x,z,radius` (VK6, only with Vulkan): foam on the water there, laid again at each frame, to look at it without a ship;
  `--autostart` with `--setup` starts the game when the preview is ready; `--nofog`, `--nosound` see `Program.cs`; perf: `--perf-log` (fps, frame stages, allocations, sim tick once per second; on Vulkan the GPU times are those of the passes), `--terrain-lod 0..3` (force a terrain LOD), `--novsync`; (R1) `--perf-plain` (`--perf-log` without the driver and unit loop timers: what the instruments cost); (R1) `--fixed-clock` (a frame is always 1/60 s and steps the sim: the same command gives the same pixels; the pointer is off the window unless `--mouse x,y`);
  (V1) `--postfx on|off|low|medium|high|ultra[,msaa=on|off,fxaa=..,bloom=..,grading=..,fp16=..,scale=X,sharpen=X]` (HDR frame pipeline preset / switches; off = the old path), `--render-scale 0.5..1`;
  (V2) `--strata on|off` (terrain strata: generated textures, height blend, triplanar cliffs; off = Low's pre-strata shader),
  (V9) `--watersky on|off` (water depth, refraction, screen-space reflections, shore waves, wakes and foam, a sky dome with clouds and cloud shadows; off = Low's pre-V9 water and sky),
  (V3) `--materials on|off` (unit materials: automatic detail layers on every model, baked AO, PBR-lite with sky light; off = Low's pre-V3 unit path; `--gallery --perf-log` prints the model build time),
  (V5) `--anim on|off` (unit parts: walking legs with ground IK, barrel pitch + recoil, tread scroll, rotors, factory arms + build lights, mex pistons, within 110 u of the camera; off = Low's rigid path; `--perf-log` prints the unit draw calls, with `--gfx vk` also how many parts moved in a frame),
  (V7) `--lights on|off` (dynamic point lights of explosions / flashes / projectiles / fires on terrain, units, water, props; off = Low's path), `--light-stress N` (N extra lights over the view, perf check), `--damage on|off` (damaged units smoke / burn, panel char; off = Low's path), `--trails on|off` (missile ribbons, aircraft contrails), `--soft on|off` (soft smoke edges, High+),
  (V6) `--buildfx on|off` (builder and beam effects: UEF build beams with a scanning hit point, Cybran nanite streams, reclaim matter blobs, capture pulses, layered weapon beams from muzzle to target; Medium+; off = Low's pre-V6 path),
  `--labfx on|off` (shots, beams, hits, explosions and deaths of the owner's effects laboratory, architecture/rendering.md "Effects of the laboratory"; Vulkan only, Medium+; off = the game's own recipes),
  (9b-2) `--terrain-shadows on|off`, `--unit-lod on|off|PIXELS` (a number = LOD below that projected radius, shows LOD meshes up close), `--sun-elevation DEG` (testing),
  `--minimap size=1.5,zoom=3,resources=off,units=on,trees=on,buttons=on` (any subset; minimap wheel = zoom, hover buttons);
  (I5) `--hud layout=supcom|compact|right,band=on|off,hide=minimap+info+idle|none,scale=0.8..1.5,palette=lobby|cvd` (HUD layout, 16:9 centre band, hidden panels, UI scale, colour-blind team colours for this run); `--ui-gallery FILE.png` = a contact sheet of the HUD frames (3 layouts × faction skins) at `--size`, then exit;
  (I6a) `--ui-place id@x,z[,rect|gap|wall]` = a placement ghost for that builder structure at the cursor (with `--mouse x,y`), or a drag held from the world point to the cursor: line, or rectangle / rectangle with gap 1 / wall;
  (7b) order-UI hooks: `--ui-formation x1,z1:x2,z2`, `--ui-waypoints x,z`, `--ui-pings x,z` (pings + an off-screen attack toast);
  (I3) `--ui-orders x,z` (queued orders of tanks / engineers / a factory rally, drawn as with Shift held), `--ui-cursor KIND|all` (a context cursor at the centre, `all` = a sheet of every cursor);
  (I4) `--unit-card BP[,BP2]|live` (a unit card pinned at the centre, a compare of two, or the live card of the unit nearest the centre), `--unit-db [BP]` (the unit database screen at that unit; with game flags, e.g. `--demo`, the F12 in-game overlay);
  (I1) top bar hooks: `--ui-groups 1=army,2=engineer` (control groups set at start, `--select` matchers), `--ui-stall mass|energy` (the stall panel pinned open); `--hud hide=` also takes `commander|groups|players`; F8 = perf overlay (fps, tick, sim ms; hidden by default);
  (10b-2) `--select commander|engineer|factory|army|everything|<bp id>[@N]` selects at start (`@N` waits for N matches,
  e.g. after `--exec` spawns; `everything` = units + structures); I = range/intel rings, Ctrl+= / Ctrl+- = minimap zoom;
  keys: hold W + move the mouse = free camera look down to ground level, F2 = strategic icons on / off (`--icons on|off`) (owner session 2026-12-01), (V11) Ctrl + wheel = tilt 5-89°, End = reset tilt, Ctrl+F = follow the selection, F3 / `--cinematic` = cinematic camera (e.g. `--replay FILE --cinematic`), Alt+left/right / Alt+Shift+left = map pings, Y = alert ping, Backspace = last alert, Ctrl+C = commander, Alt+1-5 bookmarks;
  (R1) `--scene crowd[:5k|:16k][:march|:fight|:corner]` (fixed crowds; the map's centre is `--camera 256,256,D` at 5k, `512,512,D` at 16k, `2048,2048,D` with `--map 4096`; do not add `--demo`),
  visual test scenes: `--tech-demo`, `--scene strategic[:shields|:tml|:nuke]`, `--scene experimental[:mavor|:fog]` (Fatboy, Mavor, gateway+SCUs, enhanced commanders), `--scene transport` (C-6/C-14 loading, ferry, air staging, Atlantis), `--scene cybran[:land|:air|:naval|:structures1|:structures2|:structures3|:experimental]` (every Cybran unit laid out by group), `--scene units8a[:land|:walls|:naval|:salem]` (wave 8a units: Mech Marine, stealth field gen, missile subs, Cybran carrier with docked aircraft, T3 sonars, wall lines under fire, Salem on land), `--scene fa[:air|:land|:megalith|:stations|:novax]` (12b-1 Forged Alliance units: Broadsword, Wailer, loaded Continental; Hoplite, Brick; Megalith beside a Monkeylord; 12b-2 Kennel/Hive stations at work, Novax satellite firing), `--scene props[:fire|:rocks]` (8b map props: densest forest with fallen/burning/burnt trees and a tank column, rock field), `--scene deaths[:air|:naval|:structures|:big|:acu|:warp][:N]` (9b death sequences and ACU warp-in; pauses N ticks after the kill), `--scene looks[:fog|:deep]` (R5: half built, upgrades, cloaked, cargo in the air; structures seen once; tanks on the sea bed; all stand still), `--scene effects[:NAME]` (the laboratory's effects, all side by side or one at three sizes, NAME = a sheet of `data/effects/sheets`; each starts again every 3 s, so choose `--frames`: at 150 only scorches are left) (scene positions are printed; aim with `--camera`))

## Audio and voice
- Sound without loudspeakers (SDL3; not with `--gfx gl`): `SDL_AUDIO_DRIVER=dummy`, or `SDL_AUDIO_DRIVER=disk SDL_AUDIO_DISK_OUTPUT_FILE=F.raw` = what the device would get (32-bit float, stereo, 44,100)
- Voice announcer (11b-1, Italian, architecture/audio.md): `dotnet run --project src/Rts.Client -- --voice-test [--voice-only id,id] [--nosound] [--gfx gl]`
  plays every line (id + text printed) and exits; change a wording in `data/audio/voice/lines.json`, then `python3 -I tools/voice/generate.py` (DEV_GUIDE "Voice announcer")
- Audio checks (I9, architecture/audio.md "Sound identity"): `dotnet run --project src/Rts.Client -- --audio-dump DIR [--audio-only id,id|loops|music|beds|layers]`
  (no window: synthesis time, a metrics table + `metrics.csv`, a WAV per sound / loop, `spectrograms.png`; exit 1 = a buffer breaks a rule)

## Sandbox
- Sandbox (spawn anything, cheats, nukes; panel F9, console F10): `dotnet run --project src/Rts.Client -- --sandbox [--exec "spawn tank 100 enemy at 140,128; wait 30; nuke 140,128"]`
  (`--exec` runs console commands at start and implies `--sandbox`; combine with the screenshot options below;
  `nuke x,z` fires a real strategic missile (anti-nukes can intercept it), `nuke instant x,z` = the blast at once;
  `overcharge [army|all] [on|off]` arms ACU Overcharge, `kill [radius] at x,z` kills an area, `teleport [army|all] x,z`
  jumps teleporter ACUs (spawn `uef_commander+PersonalTeleporter`); keys: O = Overcharge, J = teleport mode;
  multi-word unit names use `_`, e.g. `spawn strategic_missile_launcher me at 100,128`;
  (12c-1) panel tabs Units | Groups | Tools; `group <id> [faction] [army] [at x,z] [mirror]` places a ready-made group
  of `data/sandbox/groups.json` (no `at` = click to place), `groups` lists them, `panel units|groups|tools|cad` opens a tab;
  (track C, C2) tab CAD = the owner's CAD models of `data/models/cad/` (a click places the blueprint drawn with one), console `cad` lists them; (C3) clip buttons under each model (loop, Hold, Stop), console `cad clip NAME [T]` / `cad stop`: on the selected ones, on all when none is)

## Multiplayer
- Multiplayer (lockstep, architecture/multiplayer.md): main menu → Multiplayer, or `dotnet run --project src/Rts.Client --
  --host [port] | --join ip[:port] [--name N] [--autostart] [--observe]` (default port 47624; (10a-2) `--observe` = join as an observer, `--net-vote-demo` = the in-game drop-vote banner for screenshots; (12a-1) `--join` also enters a running game: the name of a dropped player rejoins as that player, any other name observes; `--net-lost-demo` = the client's "Connection lost" panel; (10a-3) `--host [port] --load-mp FILE` = open the load lobby of a multiplayer save (path or name in saves/; F5 / Esc → Save Game in a net game save for everybody); `--autostart`: clients Ready, host
  starts with 2+ humans or with `--players N` AI slots). Headless self-test: `dotnet run -c Release --project
  tools/Rts.Bench -- mp [peers] [ticks] [mapSize] [aiSlots] [threads] [drop] [map=ID] [biome=X] [obs=N]` (exit 1 = desync; `obs=N` = N observers; (12a-1) `rejoin=TICK` = a client drops at TICK and rejoins, `late=N` = N observers join the running game;
  `map=` = on a map file; (10a-3) `save=TICK` = save at TICK, reload in a new session, compare). Map transfer by hand (env `RTS_MAP_UPLOAD_KBPS`): DEV_GUIDE "Multiplayer checks".

## Saves and replays
- Saves & replays (folders `saves/`, `replays/`; every game is recorded; F5 quicksave, F6 quickload, Esc → Save Game):
  `dotnet run --project src/Rts.Client -- --saves | --replays | --load FILE | --replay FILE [--seek TICK] [--replay-speed 0.5..64]`
  (`--save-at N` quicksaves at frame N, `--save-dialog` opens the save dialog; `--screenshot` runs write no replay unless `--write-replay`;
  autosave = `autosave_1..3` every 5 min of game time, `--autosave-every TICKS` forces/shortens it for tests).
  Headless replay check (exit 1 = desync): `dotnet run -c Release --project tools/Rts.Bench -- replay <file>`;
  (E12) desync dumps (`desync_*_t<tick>_<name>.rtssave`, written by every peer after a multiplayer desync, next to the replays):
  `... -- desync <a.rtssave> <b.rtssave> [maxLines] [perArray]` prints the differing systems and the first differing field paths (exit 1 = different);
  (E12) cross-OS check from a packaged build, no window: `Rts.Client --verify-golden` and/or `--verify-replay FILE [--threads N]` (prints `VERIFY: in sync`, exit 0 / 1 differs / 2 cannot run; Windows + Wine commands: DEV_GUIDE "Multiplayer checks"); `mp ... replay=FILE` writes the host's replay, `mp` ends with soak stats (input delay, stalls, KB/s);
  save/load timings: `... -- savebench [minutes] [mapSize] [players] [preset] [seed] [extraUnitsPerArmy] [threads]`

## Release package
- Release package (DEV_GUIDE "Packaging"): `bash tools/package/package.sh [linux|win|all] [-o OUTDIR]` → `release/RtsGame-<ver>-linux-x64.tar.gz`
  (+ `-win-x64.zip`; self-contained, ~4 min; `release.txt` next to the exe = release mode: saves/replays in `~/.local/share/RtsGame`);
  `--export-icon FILE.png` writes the procedural game icon and exits; crashes are logged to `~/.local/share/RtsGame/crash.log`.

## Models: studio, CAD
- Model photo studio (owner session 2026-11-17, architecture/client.md): `dotnet run --project src/Rts.Client -- --scene studio:<bp id> --screenshot screenshots/<name>.png`
  → `<name>_1..6.png` round the unit + `<name>_sheet.png`; `--studio-views yaw:pitch:dist[:fwd:up],...` (close-ups; the camera looks at the ground, and an aircraft flies 12 up: `35:30:12:0:12`), `--studio-build <bp id>` (a factory at work); (owner session 2026-12-12) `--model-swap BP=SHAPE[,...]` = draw blueprint BP with another model shape (client only, also in a game / sandbox); how to make a model: DEV_GUIDE "Making a unit model"; (owner session 2026-12-16) `--export-hitboxes [FILE]` = fit every unit's hitboxes to its model → `data/hitboxes.json` (no window, re-run after a model change), `--hitboxes` / Ctrl+F8 / sandbox Tools → VIEW Hitbox = draw the boxes shots hit (combat.md "Hitboxes")
- **The stage** (track C, G1; rendering.md "CAD models"): any model folder shown moving, alone, no game, no `model.json` needed.
  `dotnet run --project src/Rts.Client -- --stage NAME|FOLDER|all` = a window (drag = orbit, wheel = zoom, left / right = model, up / down = step,
  space = pause, Esc = close); `--screenshot FILE.png` = a contact sheet 1920 wide (one model: a tile per step, the last one a small simulation: it drives, shoots at a cube, is shot at, health and damage written on the picture; `all` or `A,B,C`: a tile per
  model, no simulation); `--stage-video FILE.mp4 [--size 1280x720]` (needs `ffmpeg`); `--stage-fps N` (default 30: the time step of sheet and video). Names are
  looked up in `data/models/cad/`, then in `--cad-dir DIR`, default `<repo>/cadlab/`; fill that with
  `python3 -I tools/models/import_cad.py --all LIBRARY/uscite --dest cadlab`. The simulation uses the model's `test.json` too (`--cad-test`, below); a wrong one ends the program with one line, exit 1.
- **Light models** (track C, S1): `tools/models/.venv/bin/python -I tools/models/simplify_cad.py data/models/cad/carro_hover [cadlab/zampa ...] [--dest cadlight]
  [--tolerance 0.1] [--detail 1] [--levels] [--jobs N]` (several folders are worked on at once, one process each: up to N, default the core
  count, but only while free memory holds the estimates made from the glb sizes; the largest first; output printed per model as it ends; a killed
  one is run again alone; exit 1 if any failed; same files as `--jobs 1`, which runs one after another) (% of the longest side; 4-70 s a model, with `--levels` up to ~300 s and 8 GB of memory (propulsione_lanciatore); an existing folder is replaced only when the tool made it) → `cadlight/NAME/` + `semplificazione.txt` (`--levels`, S3: also `NAME.lod2.glb`… + `NAME.livelli.txt`, rendering.md "CAD models"); the one-time set-up is in DEV_GUIDE "Tools". Look:
  `--stage cadlight/NAME` (the FOLDER: a bare name finds the original in `data/` first). Tests: `tools/models/.venv/bin/python -I tools/models/test_simplify_cad.py` (skipped
  without the libraries; `--fixture` writes again the small pair the C# tests read, after a wanted change); same motion as the originals: `dotnet test tests/Rts.Client.Tests --filter CadLightModel` (the pair in `Fixtures/cad`, then
  `cadlight/` or `RTS_CAD_LIGHT` when it is there).
- `--cad-dir DIR` = a second folder of CAD models for a game or a sandbox too (`cad:NAME` finds them). A model of DIR that has levels of detail wins over
  one of `data/` without (S3): `--sandbox --cad-dir cadlight --cad-test carro_hover` draws the light hover tank with its levels (made by `simplify_cad.py --levels`,
  above); `--unit-lod off` = level 1 at every distance, `--perf-log` shows the CAD triangles drawn.
- **Try a model of the laboratory, with its images** (TX1): put `NAME.glb` (plus, if wanted, `NAME.cinematica.txt`, `model.json`, `test.json`) in a folder `DIR/NAME/`. Turntable and joints:
  `--stage DIR/NAME`. In the game: `-- --sandbox --cad-dir DIR --cad-test NAME --exec "spawn cadtest_NAME 2 at 128,128" --camera 128,128,10` (`... 1 enemy at ...` for the other army's colour).
  Images are PNG inside the glb, drawn under Vulkan only; what the glb may hold: rendering.md "CAD models".
- `--cad-test NAME[,NAME...]|all` (track C, G1b; with `--sandbox`, direct start only) = test units made from CAD models: they move, aim, shoot, are hit
  and die. Place them from the sandbox's CAD tab (F9) or by console: `-- --sandbox --cad-dir cadlab --cad-test zampa,carro_hover
  --exec "spawn cadtest_zampa 1 at 126,128; spawn cadtest_carro_hover 1 enemy at 134,128" --camera 130,128,12`; to see them drive, give them to the enemy AI:
  `--exec "ai enemy on; spawn cadtest_carro_hover 3 enemy at 128,128"`. Such a session cannot be saved. Values come
  from the model's size; an optional `test.json` in the model's folder replaces any of `health`, `damage` (per shot of a weapon), `range`, `reload`
  (seconds), `speed` (units a second), `turnRate` (degrees a second), `weapons` (0 to 4), e.g. `{ "health": 500, "reload": 2 }`. A model with legs
  never drives or turns faster than they walk: `speed` and `turnRate` above that are lowered (rendering.md "Speed in the game").
- CAD models (track C, architecture/rendering.md "CAD models"): a blueprint shape `cad:NAME` (or `--model-swap BP=cad:NAME`) draws the owner's
  jointed model `data/models/cad/NAME/` (its fallback shape when the asset is broken or the switch is off); `--cad on|off` (Graphics preset: on from Medium),
  `--cad-info` (per CAD model drawn: glb, sheet, fit box, fallback, stand-in, one line per pose node with pieces / vertices / chunks, team share, proxy); e.g. `--model-swap uef_t2_amphibious_tank=cad:carro_hover --scene studio:uef_t2_amphibious_tank --screenshot screenshots/cad/studio.png`;
  (C3) joints: `--cad-pose JOINT=V[,...]` (hold values, degrees / mm), `--cad-clip NAME[@T]` (every CAD unit loops the clip, or holds it at T s), `--cad-joints` (pivots, axes, names and values over the model),
  studio `--studio-clip NAME@T[,T...]` or `NAME@FROM-TO:FPS` (every view at every clip time); golden values: `python3 -I tools/models/cad_golden.py [--check]`
- **CAD motion checks** (track C, G5; [CAD_MOTION.md](CAD_MOTION.md)): `dotnet run --project src/Rts.Client -- --cad-check NAME|FOLDER|all [--cad-dir DIR]` (headless): limits, jumps, planted feet, pivots; one line per check and the worst faults under a `FAIL`; exit 1 = a failed check or a model that cannot load.
- **CAD game skeleton** (track C, S2; rendering.md "CAD models"): `dotnet run --project src/Rts.Client -- --cad-skeleton NAME|all [--cad-dir DIR]` (headless): each joint's bone and reason, then the channels of its belts.
- **CAD joint recognition** (track C, G2; rendering.md "CAD models"): `dotnet run --project src/Rts.Client -- --cad-recognize NAME|all [--cad-dir DIR] [--out DIR] [--compare FILE] [--write]` (headless, no window or GPU): analyzes joints, axes, limits, materials and piece names, prints a TSV report with role, confidence, score and reason per joint, optionally compares against a hand-written `model.json` (`--compare`), and with `--write` emits the validated draft `model.json` + `recognition.txt` (`--out DIR` writes to `DIR/NAME/` instead of the model folder).

## Effects of the owner's laboratory
- `python3 -I tools/effects/import_fx.py [NAME ...] [--source DIR] [--dest data/effects] [--check]`: the laboratory's exported sheets and books into `data/effects/` (`bindings.json` stays as it is); `--check` writes nothing, exit 1 when copies and laboratory differ.
- `python3 -I tools/effects/fx_golden.py [--check] [--library DIR]`: after an import, the laboratory computes the values of `FxGoldenTests` again (needs `uv` and the laboratory's environment; reads it only).

## GPU laboratory
`src/Rts.Gpu` on its own ([gpu.md](architecture/gpu.md)); below, LAB = `dotnet run --project tools/Rts.GpuLab --`.
- Tests: `dotnet test tests/Rts.Gpu.Tests` (no window, no card; needs Ubuntu's `vulkan-validationlayers`, `mesa-vulkan-drivers`). `RTS_GPU_BLESS=1` remakes the reference pictures (here and in the `InterfaceSheet` tests of the client) and ends red: look at them, then run again without it. A picture whose
  pixels did not change is written with other bytes: `git checkout` it.
- `LAB list` (the cards) · `LAB triangle|instances|compute|textures [--out F.png] [--size WxH] [--frame N]` (no window) · `LAB lost` (report of a simulated loss) · all: `[--gpu N] [--no-validation]`
- `LAB proof [--frames N] [--row table|matrix] [--tank 300|60] [--size WxH] [--out F.png]`: the proof scene without a window, with the processor's time a frame, the waits and the card's time by pass. Measure in Release
  (`dotnet run -c Release ...`) with `--no-validation`; 660 frames, the first tenth not counted. With `--row matrix` the processor's work on the matrices is printed apart.
- `--like F.png` (samples and proof): compares with a picture made by another driver (`--gpu 1` = the processor-only one here) or by Wine; exit 1 when more than 1 % of the pixels differ by more than 8 of 255. Same `--size` and `--frame(s)`.
- Wine, no window: `dotnet publish tools/Rts.GpuLab -c Release -r win-x64 --self-contained -o DIR`, then in an own `WINEPREFIX` (DEV_GUIDE "Multiplayer", Wine) `env -u DISPLAY -u WAYLAND_DISPLAY wine DIR/Rts.GpuLab.exe proof --frames 20 --out F.png --like LINUX.png`
  (without a screen Wine can open no window, not even its own at the first `wineboot -i`). Wine has no validation layer.
- `LAB window [SAMPLE] [--seconds N]` · `LAB resize [--events N]`: 200 window events in a row; both `[--system x11|wayland]`. **`resize` takes the whole screen for a moment**: never several in a row on a desktop in use.
- On a screen of its own (GNOME 50): in a private `XDG_RUNTIME_DIR` and `HOME`, `dbus-run-session -- gnome-shell --headless --wayland-display lab --virtual-monitor 1280x720 --virtual-monitor 1024x600`;
  give LAB that `XDG_RUNTIME_DIR`, `WAYLAND_DISPLAY=lab`, and for X11 the `DISPLAY` its log names with `XAUTHORITY` = `.mutter-Xwaylandauth.*` there. Wayland also needs something that keeps drawing beside it (`vkcube --wsi wayland`, or without it an actor of the shell's own turned by a `Clutter.Timeline`,
  by `org.gnome.Shell.Eval` with `--unsafe-mode`), see the limits in gpu.md: without it a window looks as if it took no keys.
- A Debug `LAB window` reloads the shaders it draws with when their files change. Compiled pipelines are kept in `pipelines/` beside the program: delete it for a first start.
- Shaders: compiled by the build ([gpu.md](architecture/gpu.md) "Shaders"); by hand `dotnet run --project tools/Rts.ShaderBuild -- --out DIR [--include DIR]... FILE...`.

## Visual checks
- `--hidden` (R1, with `--screenshot`; on Vulkan with `--ui-gallery` too): no window on the desktop, same pixels, same times; `--ab` / `--reference` / `--shotlist` runs always use it. **Every automatic run in a loop uses it**: windows that open and close disturb whoever works at the machine.
- Comparing pictures (R1, exit 1 = different, missing or another size; 2 = wrong arguments): `Rts.Client --ab A B [--tolerance 0-255] [--share 0-1] [--out DIR]` (two PNGs or two folders); `--reference [data/visual/reference.txt] [--only a,b*] [--line "name | args | tick | view"] [--list] [--out DIR]` takes the reference set and names the lines that draw one and the same picture (`same picture: A = B`: a hook of the list that does nothing?), `--against DIR` compares it with an earlier one, `--a "ARGS" --b "ARGS"` takes each picture with both sets of extra arguments ("" = none) and compares them; differences are drawn in `OUT/diff`.
- Shot list (V13, visual regression set, architecture/rendering.md "Art direction"): `dotnet build -c Release src/Rts.Client` then `dotnet run -c Release --no-build --project src/Rts.Client -- --shotlist [data/visual/shotlist.txt] [--shot-size 1920x1080] [--out screenshots/shotlist] [--only a,b] [--tile 640] [--compare|--bless [DIR]]` (~2 min: every scene × close / mid / far at fixed seeds, ticks, cameras → `OUT/sheet.png` labelled with GPU ms + `OUT/shots.txt`; Read only the sheet; every wave closing runs it; (A6) `--compare` = thumbnail check against `tests/Rts.Client.Tests/Fixtures/shots`, exit 1 = a blank / missing / changed view, framed red on the sheet; `--bless` rewrites the thumbnails after an intended look change; nightly line `shot thumbs`)
- `--gfx gl` and `--gpu N|cpu` beside `--shotlist` or `--reference` are those of the clients that take the pictures (VK7). The stored thumbnails are still OpenGL's: `--compare` needs `--gfx gl` until they are taken anew.
- Every drawing option on both engines (VK7): `python3 -I tools/test/gfx_options.py [--only a,b*] [--out DIR] [--jobs 3] [--cadlab DIR] [--replay FILE] [--save FILE]`: a hidden run a line on each, a table (exit code; how much of the picture the switch changes on
  each engine: a switch that moves only OpenGL's does nothing on Vulkan) and contact sheets. Lines `replay*`, `cinematic`, `load` need the two files, the stage a `cadlab/`; about 10 minutes.
- **Visual check (agents must use this after client changes):**
  `dotnet run --project src/Rts.Client -- --demo --screenshot screenshots/<name>.png --frames 120 --size 1280x720 [--camera x,z,dist]`
  then Read the PNG to look at it. A display is available (X11/XWayland).
