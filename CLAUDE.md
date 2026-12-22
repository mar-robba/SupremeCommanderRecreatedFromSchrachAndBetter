# RTS — a Supreme Commander 1–like game (C# / .NET 10 / raylib)

The owner does not write code: AI agents build everything. Talk to the owner in **Italian**.
Before changing code read `docs/ARCHITECTURE.md` (the map, one page) and the `docs/architecture/<area>.md` files of
the code you change; `docs/ROADMAP.md` says what is done / in progress.
Docs index: `docs/README.md` (orchestrators: `docs/WORKFLOW.md`); technical documentation (papers, BAR / Recoil code) for
something new: `docs/research/INDEX.md`. All durable knowledge (design, decisions, lessons,
numbers, plans) goes in `docs/`, organized as that index says, never only in private agent memory or scratch files.

## Commands (run from repo root)
- Build all: `dotnet build Rts.slnx`
- Tests: `dotnet test tests/Rts.Sim.Tests`, `dotnet test tests/Rts.Client.Tests` and `dotnet test tests/Rts.Net.Tests` (headless, must stay green)
- Test tiers (DEV_GUIDE "Tests"): `python3 -I tools/test/check.py fast|merge|nightly [--only LINE] [--record]` (~1 / ~3-4 / ~12 min on 16 threads, a 20-30 line summary, exit 1 = a line failed; `merge` = the merge gate, `tools/agents/merge-check.sh <log>` wraps it)
- Perf history (A5, DEV_GUIDE "Perf check", `docs/perf/README.md`): `python3 -I tools/test/perf.py [--base main] [--runs 3] [--loads units2000,armies8,ai8] [--client] [--record] [--plot]`
  (~4 min with `--base`: three bench loads interleaved with a main copy, median per stage, flagged stages first (> +10 % and > a floor); exit 1 = flagged, 2 = machine busy / nothing to compare; orchestrator after each merge: `--record --plot`)
- Architecture docs (hard rule 11, DEV_GUIDE "Architecture docs gate"): `python3 -I tools/arch/arch.py check` (also a
  test in every suite) | `sync` (regenerate the indexes after adding/renaming files, types, enum values) | `where FILE`
  (which doc describes it) | `review [main] [branch]` (a branch against its docs, before a merge)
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
- Scenarios (A2, architecture/scenario.md; files `data/scenarios/*.txt` = header, `at T: ...` lines, `expect ...`): `dotnet run -c Release --project tools/Rts.Bench -- scenario <name|file|all> [--notes]` (exit 1 = a failed expectation);
  client scene `dotnet run --project src/Rts.Client -- --scenario NAME [--at TICK] [--live TICKS] --screenshot screenshots/<name>.png` (plays the file to TICK and holds there; `--live` = the last ticks played in the client, default 10: 80+ to see shots, recoil, dust)
- Replay corpus (A6, architecture/testing.md "Replay corpus"): `python3 -I tools/test/rebless.py [--check] [--only NAME,...]` (re-simulates the 12 golden entries of `tests/Rts.Sim.Tests/Fixtures/replays`, a table of what moved: facts old -> new, systems by sub-hash; without `--check` rewrites them: a module that moves the reference values runs it in its re-baseline commit; bench `corpus check|record`)
- Map files (architecture/map.md "Map files"): `dotnet run -c Release --project tools/Rts.Bench -- mapexport <out.rtsmap> <mapSize> <seed> <players> [preset] [name] [--water X] [--exact] [--desc T] [--biome B]`;
  the pack: `... -- mapexport --pack tools/maps/pack.txt data/maps`; which seeds pass the checks: `... -- mapexport --scan <size> <players> <preset> <seed0> <count>`
- Play: `dotnet run --project src/Rts.Client` (main menu), or straight into a game:
  `dotnet run --project src/Rts.Client -- [--demo] [--map 256|512|1024|2048|4096] [--seed N] [--players N] [--preset plains|lakes|highlands|canyon|archipelago] [--water 0..1]`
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
  (`--menu` / `--setup` / `--settings` open a menu screen, e.g. for screenshots; `--settings-tab audio|graphics|gameplay|minimap|keys`; (10b-1) `--keys-capture ID` (Keys tab with the capture prompt for that entry), `--bind "Stop=F11,Patrol=Ctrl+G"` (key bindings for this run, ids = `Hotkeys` field names); `--pause-menu` / `--endscreen` / `--help-overlay` (F1) show overlays;
  `--autostart` with `--setup` starts the game when the preview is ready; `--nofog`, `--nosound` see `Program.cs`; perf: `--perf-log` (fps, frame stages, allocations, sim tick once per second), `--terrain-lod 0..3` (force a terrain LOD), `--novsync`;
  (V1) `--postfx on|off|low|medium|high|ultra[,msaa=on|off,fxaa=..,bloom=..,grading=..,fp16=..,scale=X,sharpen=X]` (HDR frame pipeline preset / switches; off = the old path), `--render-scale 0.5..1`;
  (V2) `--strata on|off` (terrain strata: generated textures, height blend, triplanar cliffs; off = Low's pre-strata shader),
  (V9) `--watersky on|off` (water depth, refraction, screen-space reflections, shore waves, wakes and foam, a sky dome with clouds and cloud shadows; off = Low's pre-V9 water and sky),
  (V3) `--materials on|off` (unit materials: automatic detail layers on every model, baked AO, PBR-lite with sky light; off = Low's pre-V3 unit path; `--gallery --perf-log` prints the model build time),
  (V5) `--anim on|off` (unit parts: walking legs with ground IK, barrel pitch + recoil, tread scroll, rotors, factory arms + build lights, mex pistons, within 110 u of the camera; off = Low's rigid path; `--perf-log` prints the unit draw calls),
  (V7) `--lights on|off` (dynamic point lights of explosions / flashes / projectiles / fires on terrain, units, water, props; off = Low's path), `--light-stress N` (N extra lights over the view, perf check), `--damage on|off` (damaged units smoke / burn, panel char; off = Low's path), `--trails on|off` (missile ribbons, aircraft contrails), `--soft on|off` (soft smoke edges, High+),
  (V6) `--buildfx on|off` (builder and beam effects: UEF build beams with a scanning hit point, Cybran nanite streams, reclaim matter blobs, capture pulses, layered weapon beams from muzzle to target; Medium+; off = Low's pre-V6 path),
  (9b-2) `--terrain-shadows on|off`, `--unit-lod on|off|PIXELS` (a number = LOD below that projected radius, shows LOD meshes up close), `--sun-elevation DEG` (testing),
  `--minimap size=1.5,zoom=3,resources=off,units=on,trees=on,buttons=on` (any subset; minimap wheel = zoom, hover buttons);
  (I5) `--hud layout=supcom|compact|right,band=on|off,hide=minimap+info+idle|none,scale=0.8..1.5,palette=lobby|cvd` (HUD layout, 16:9 centre band, hidden panels, UI scale, colour-blind team colours for this run); `--ui-gallery FILE.png` = a contact sheet of the HUD frames (3 layouts × faction skins) at `--size`, then exit;
  (7b) order-UI hooks: `--ui-formation x1,z1:x2,z2`, `--ui-waypoints x,z`, `--ui-pings x,z` (pings + an off-screen attack toast);
  (I3) `--ui-orders x,z` (queued orders of tanks / engineers / a factory rally, drawn as with Shift held), `--ui-cursor KIND|all` (a context cursor at the centre, `all` = a sheet of every cursor);
  (I4) `--unit-card BP[,BP2]|live` (a unit card pinned at the centre, a compare of two, or the live card of the unit nearest the centre), `--unit-db [BP]` (the unit database screen at that unit; with game flags, e.g. `--demo`, the F12 in-game overlay);
  (I1) top bar hooks: `--ui-groups 1=army,2=engineer` (control groups set at start, `--select` matchers), `--ui-stall mass|energy` (the stall panel pinned open); `--hud hide=` also takes `commander|groups|players`; F8 = perf overlay (fps, tick, sim ms; hidden by default);
  (10b-2) `--select commander|engineer|factory|army|everything|<bp id>[@N]` selects at start (`@N` waits for N matches,
  e.g. after `--exec` spawns; `everything` = units + structures); I = range/intel rings, Ctrl+= / Ctrl+- = minimap zoom;
  keys: hold W + move the mouse = free camera look down to ground level, F2 = strategic icons on / off (`--icons on|off`) (owner session 2026-12-01), (V11) Ctrl + wheel = tilt 5-89°, End = reset tilt, Ctrl+F = follow the selection, F3 / `--cinematic` = cinematic camera (e.g. `--replay FILE --cinematic`), Alt+left/right / Alt+Shift+left = map pings, Y = alert ping, Backspace = last alert, Ctrl+C = commander, Alt+1-5 bookmarks;
  visual test scenes: `--tech-demo`, `--scene strategic[:shields|:tml|:nuke]`, `--scene experimental[:mavor|:fog]` (Fatboy, Mavor, gateway+SCUs, enhanced commanders), `--scene transport` (C-6/C-14 loading, ferry, air staging, Atlantis), `--scene cybran[:land|:air|:naval|:structures1|:structures2|:structures3|:experimental]` (every Cybran unit laid out by group), `--scene units8a[:land|:walls|:naval|:salem]` (wave 8a units: Mech Marine, stealth field gen, missile subs, Cybran carrier with docked aircraft, T3 sonars, wall lines under fire, Salem on land), `--scene fa[:air|:land|:megalith|:stations|:novax]` (12b-1 Forged Alliance units: Broadsword, Wailer, loaded Continental; Hoplite, Brick; Megalith beside a Monkeylord; 12b-2 Kennel/Hive stations at work, Novax satellite firing), `--scene props[:fire|:rocks]` (8b map props: densest forest with fallen/burning/burnt trees and a tank column, rock field), `--scene deaths[:air|:naval|:structures|:big|:acu|:warp][:N]` (9b death sequences and ACU warp-in; pauses N ticks after the kill) (scene positions are printed; aim with `--camera`))
- Voice announcer (11b-1, Italian, architecture/audio.md): `dotnet run --project src/Rts.Client -- --voice-test [--voice-only id,id] [--nosound]`
  plays every line (id + text printed) and exits; change a wording in `data/audio/voice/lines.json`, then `python3 -I tools/voice/generate.py` (DEV_GUIDE "Voice announcer")
- Audio checks (I9, architecture/audio.md "Sound identity"): `dotnet run --project src/Rts.Client -- --audio-dump DIR [--audio-only id,id|loops|music|beds|layers]`
  (no window: synthesis time, a metrics table + `metrics.csv`, a WAV per sound / loop, `spectrograms.png`; exit 1 = a buffer breaks a rule)
- Sandbox (spawn anything, cheats, nukes; panel F9, console F10): `dotnet run --project src/Rts.Client -- --sandbox [--exec "spawn tank 100 enemy at 140,128; wait 30; nuke 140,128"]`
  (`--exec` runs console commands at start and implies `--sandbox`; combine with the screenshot options below;
  `nuke x,z` fires a real strategic missile (anti-nukes can intercept it), `nuke instant x,z` = the blast at once;
  `overcharge [army|all] [on|off]` arms ACU Overcharge, `kill [radius] at x,z` kills an area, `teleport [army|all] x,z`
  jumps teleporter ACUs (spawn `uef_commander+PersonalTeleporter`); keys: O = Overcharge, J = teleport mode;
  multi-word unit names use `_`, e.g. `spawn strategic_missile_launcher me at 100,128`;
  (12c-1) panel tabs Units | Groups | Tools; `group <id> [faction] [army] [at x,z] [mirror]` places a ready-made group
  of `data/sandbox/groups.json` (no `at` = click to place), `groups` lists them, `panel units|groups|tools|cad` opens a tab;
  (track C, C2) tab CAD = the owner's CAD models of `data/models/cad/` (a click places the blueprint drawn with one), console `cad` lists them; (C3) clip buttons under each model (loop, Hold, Stop), console `cad clip NAME [T]` / `cad stop`: on the selected ones, on all when none is)
- Multiplayer (lockstep, architecture/multiplayer.md): main menu → Multiplayer, or `dotnet run --project src/Rts.Client --
  --host [port] | --join ip[:port] [--name N] [--autostart] [--observe]` (default port 47624; (10a-2) `--observe` = join as an observer, `--net-vote-demo` = the in-game drop-vote banner for screenshots; (12a-1) `--join` also enters a running game: the name of a dropped player rejoins as that player, any other name observes; `--net-lost-demo` = the client's "Connection lost" panel; (10a-3) `--host [port] --load-mp FILE` = open the load lobby of a multiplayer save (path or name in saves/; F5 / Esc → Save Game in a net game save for everybody); `--autostart`: clients Ready, host
  starts with 2+ humans or with `--players N` AI slots). Headless self-test: `dotnet run -c Release --project
  tools/Rts.Bench -- mp [peers] [ticks] [mapSize] [aiSlots] [threads] [drop] [map=ID] [biome=X] [obs=N]` (exit 1 = desync; `obs=N` = N observers; (12a-1) `rejoin=TICK` = a client drops at TICK and rejoins, `late=N` = N observers join the running game;
  `map=` = on a map file; (10a-3) `save=TICK` = save at TICK, reload in a new session, compare). Map transfer by hand (env `RTS_MAP_UPLOAD_KBPS`): DEV_GUIDE "Multiplayer checks".
- Saves & replays (folders `saves/`, `replays/`; every game is recorded; F5 quicksave, F6 quickload, Esc → Save Game):
  `dotnet run --project src/Rts.Client -- --saves | --replays | --load FILE | --replay FILE [--seek TICK] [--replay-speed 0.5..64]`
  (`--save-at N` quicksaves at frame N, `--save-dialog` opens the save dialog; `--screenshot` runs write no replay unless `--write-replay`;
  autosave = `autosave_1..3` every 5 min of game time, `--autosave-every TICKS` forces/shortens it for tests).
  Headless replay check (exit 1 = desync): `dotnet run -c Release --project tools/Rts.Bench -- replay <file>`;
  (E12) desync dumps (`desync_*_t<tick>_<name>.rtssave`, written by every peer after a multiplayer desync, next to the replays):
  `... -- desync <a.rtssave> <b.rtssave> [maxLines] [perArray]` prints the differing systems and the first differing field paths (exit 1 = different);
  (E12) cross-OS check from a packaged build, no window: `Rts.Client --verify-golden` and/or `--verify-replay FILE [--threads N]` (prints `VERIFY: in sync`, exit 0 / 1 differs / 2 cannot run; Windows + Wine commands: DEV_GUIDE "Multiplayer checks"); `mp ... replay=FILE` writes the host's replay, `mp` ends with soak stats (input delay, stalls, KB/s);
  save/load timings: `... -- savebench [minutes] [mapSize] [players] [preset] [seed] [extraUnitsPerArmy] [threads]`
- Release package (DEV_GUIDE "Packaging"): `bash tools/package/package.sh [linux|win|all] [-o OUTDIR]` → `release/RtsGame-<ver>-linux-x64.tar.gz`
  (+ `-win-x64.zip`; self-contained, ~4 min; `release.txt` next to the exe = release mode: saves/replays in `~/.local/share/RtsGame`);
  `--export-icon FILE.png` writes the procedural game icon and exits; crashes are logged to `~/.local/share/RtsGame/crash.log`.
- Model photo studio (owner session 2026-11-17, architecture/client.md): `dotnet run --project src/Rts.Client -- --scene studio:<bp id> --screenshot screenshots/<name>.png`
  → `<name>_1..6.png` round the unit + `<name>_sheet.png`; `--studio-views yaw:pitch:dist[:fwd:up],...` (close-ups), `--studio-build <bp id>` (a factory at work); (owner session 2026-12-12) `--model-swap BP=SHAPE[,...]` = draw blueprint BP with another model shape (client only, also in a game / sandbox); how to make a model: DEV_GUIDE "Making a unit model"; (owner session 2026-12-16) `--export-hitboxes [FILE]` = fit every unit's hitboxes to its model → `data/hitboxes.json` (no window, re-run after a model change), `--hitboxes` / Ctrl+F8 / sandbox Tools → VIEW Hitbox = draw the boxes shots hit (combat.md "Hitboxes")
- CAD models (track C, architecture/rendering.md "CAD models"): a blueprint shape `cad:NAME` (or `--model-swap BP=cad:NAME`) draws the owner's
  jointed model `data/models/cad/NAME/` (its fallback shape when the asset is broken or the switch is off); `--cad on|off` (Graphics preset: on from Medium),
  `--cad-info` (per CAD model drawn: glb, sheet, fit box, fallback, stand-in, one line per pose node with pieces / vertices / chunks, team share, proxy); e.g. `--model-swap uef_t2_amphibious_tank=cad:carro_hover --scene studio:uef_t2_amphibious_tank --screenshot screenshots/cad/studio.png`;
  (C3) joints: `--cad-pose JOINT=V[,...]` (hold values, degrees / mm), `--cad-clip NAME[@T]` (every CAD unit loops the clip, or holds it at T s), `--cad-joints` (pivots, axes, names and values over the model),
  studio `--studio-clip NAME@T[,T...]` or `NAME@FROM-TO:FPS` (every view at every clip time); golden values: `python3 -I tools/models/cad_golden.py [--check]`
- Shot list (V13, visual regression set, architecture/rendering.md "Art direction"): `dotnet build -c Release src/Rts.Client` then `dotnet run -c Release --no-build --project src/Rts.Client -- --shotlist [data/visual/shotlist.txt] [--shot-size 1920x1080] [--out screenshots/shotlist] [--only a,b] [--tile 640] [--compare|--bless [DIR]]` (~2 min: every scene × close / mid / far at fixed seeds, ticks, cameras → `OUT/sheet.png` labelled with GPU ms + `OUT/shots.txt`; Read only the sheet; every wave closing runs it; (A6) `--compare` = thumbnail check against `tests/Rts.Client.Tests/Fixtures/shots`, exit 1 = a blank / missing / changed view, framed red on the sheet; `--bless` rewrites the thumbnails after an intended look change; nightly line `shot thumbs`)
- **Visual check (agents must use this after client changes):**
  `dotnet run --project src/Rts.Client -- --demo --screenshot screenshots/<name>.png --frames 120 --size 1280x720 [--camera x,z,dist]`
  then Read the PNG to look at it. A display is available (X11/XWayland).

## Projects
- `src/Rts.Sim` — deterministic simulation, NO rendering deps. Systems in `Systems/`, data model in `World/`, `Data/`, `Map/`.
- `src/Rts.Client` — raylib renderer/UI/input (Raylib-cs 8.1 = raylib 6.0, OpenGL 3.3+ core, GLSL 330).
- `src/Rts.Net` — lockstep multiplayer (TCP lobby/turns, LAN discovery, headless peer); no raylib. Tests: `tests/Rts.Net.Tests`.
- `tests/Rts.Sim.Tests` — xUnit (test parallelization disabled because `Par.MaxThreads` is global).
- `tools/Rts.Bench` — perf benchmark.
- `data/blueprints/units/*.json` — unit definitions (like SupCom .bp). Add units here, not in code.

## Hard rules
1. **Determinism**: sim code never uses `System.Random`, `DateTime`, `Dictionary` iteration order, `HashSet` order,
   or float reductions whose order depends on threads. Use `DetRandom` (`world.RandomFor(unit, salt)` in parallel code).
   The test `SimulationIsDeterministicAcrossThreadCounts` must pass.
2. **Threading**: the sim runs on its own thread (`SimRunner`). Parallel systems use `Par.For` over `Units.AliveList`
   and may only write the data of the unit they iterate; cross-unit effects go to `ChunkedBuffer<T>` and are merged in
   chunk order, or happen in a sequential phase. Spawning/killing units only in sequential code.
3. **Client never touches `SimWorld`** while the runner is running: read `SimSnapshot`s, write `Command`s.
   (Terrain and BlueprintDb are immutable and may be read.)
4. Coordinates: sim uses `Vector2(x, z)` on the ground plane; 3D is `(x, y-up, z)`. Heading `h` points along
   `(cos h, sin h)`. 1 world unit ≈ 1 SupCom ogrid. Sim tick = 0.1 s (10 Hz). Rates are per second.
5. raylib matrices: build with System.Numerics then **`Matrix4x4.Transpose`** before passing to `DrawMesh`.
6. Keep each module in its own files; when several agents work in parallel only edit files of your area,
   and keep edits to shared files (`GameApp.cs`, `SimWorld.cs`, `UnitStore.cs`, `Components.cs`,
   `SimSnapshot.cs`, `Simulation.cs`) minimal and additive.
7. Every feature: build, run tests, add tests for sim logic, screenshot for visuals. Update `docs/ROADMAP.md`.
8. **Installing software** (owner, 2026-11-18): agents may decide themselves to install packages, tools or
   toolchains a task needs (NuGet, pip, a portable program, ...). Write what was installed and why in DEV_GUIDE "Tools".
9. **Saveable state** (save/load + replays, see architecture/persistence.md): sim state = plain fields, arrays,
   List/Dictionary/HashSet, per-world `ConditionalWeakTable<SimWorld,T>`; no static mutable state, no stored lambdas/delegates.
   Caches/timings get `[NoSave]` (rebuild lazily or in `IAfterLoad`). `SaveCoverageTests` + `PersistenceTests` must pass.
10. **Factions**: sim/AI code never hard-codes unit ids (`"uef_..."`); use faction roles
   (`db.Factions.RoleBlueprint(army.Faction, FactionRoles.X)`, -1 = none). Contract: architecture/factions.md.
11. **Architecture docs match the code** (owner, 2026-11-15; ARCHITECTURE "Keeping these docs true"): a code change
   that alters what the architecture docs describe updates them in the same commit; a code commit that alters nothing
   they describe says so in a line `Arch: <area> - <why the docs still hold>`. A git hook refuses other commits
   (`WIP` ones pass and are checked at the merge) and `ArchitectureDocsTests` is red while the docs are stale. Never
   `--no-verify`, `git commit -n` or a change of `core.hooksPath`.
