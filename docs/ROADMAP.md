# Roadmap: the current state

Only what is true now. The plan and the state of every module: [ROADMAP2.md](ROADMAP2.md) (waves 13-22, track C). What each module
delivered: [HISTORY.md](HISTORY.md). Where a running session stopped: its `.claude/handoff-<topic>.md` (local, the only place for resume notes).
The older text of this file (resume notes since October, the first plan phase by phase): `git show 261e829:docs/ROADMAP.md`.

## ▶ NEXT STEPS (2026-12-24)

> ⚑ **THE RESTART POINT IS PASSED (owner, 2026-12-24): other work may start again**, how: [ROADMAP2](ROADMAP2.md) section 5b. Vulkan draws the game and is its normal
> engine since 94c9eaa4; `--gfx gl` = OpenGL, kept. ⚠ **The engine has NOT finished being tested**: by the owner's word the switch went in without its review, its merge gate and the
> long tests. They must be done in future; the list: [track R](roadmap2/track-R-render-core.md), VK8 "Not tested yet". R7 to R13, D1 and OpenGL's deletion wait for the owner.

- ▶ **Wave 18** (Roadmap 2): merged M6, V9, I4, E6, E4. **A14** roster check merged 2026-12-29. Left, in order:
  the third part of **I6a** (templates, grid menu; drag shapes and hotbuild merged 2026-12-29), then **V14** the client at 40 and 81 km. **E3** sim throughput
  went to track R (owner, 2026-12-29; started, branch `worktree-agent-a503471695c2d6f35`). Then the wave closing
  (WORKFLOW "Lifecycle of a wave" step 6).
- ⛔ **AI development is not to be done** (owner, 2026-12-24): A9-A13 stay in the plan, marked. **Orchestrator and agents work on Sonnet at medium effort** (WORKFLOW "Lifecycle of a wave" step 3).
- ⏸ **Track C** (CAD models, its own session): C1-C4 merged (2026-12-22); the owner corrected the goal (a general method that gives motion to any model, no playable unit: plan section 0a), C5 cancelled; G1 part a merged (neutral signals, the stage `--stage`: any model folder shown moving). G1 part b merged (`--cad-test`: any model folder as a unit that fights in the sandbox). **G1 complete, merged 2026-12-27** (2d0455ae: the stage ends with a small simulation). S1 (the shell tool, `tools/models/simplify_cad.py`: a light copy of a model) merged 2026-12-27. **G2 merged 2026-12-27** (00be9c47: `CadRecognize` and headless `--cad-recognize` CLI classify joints and draft `model.json`). **S2 merged 2026-12-28** (39410a94: the game skeleton, one channel a belt, `--cad-skeleton`). **G3 merged 2026-12-28** (fe6d7668: legs walk, spines bend). In progress: G6 and S3. Next: G4 (tracks, wheels, spinning barrels, torso); G6 (added 2026-12-28: a shot waits until the barrel points at the enemy). Simplification planned 2026-12-22 (S1 shell per joint, S2 game bones, S3 LODs, S4 checks in RTS; L1 declarations in modelli3dRTS, only after the owner's yes): [track-C-simplify.md](roadmap2/track-C-simplify.md).
  **Textures: T1-T5 on hold and under discussion (owner, 2026-12-29)** ([track-C-textures.md](roadmap2/track-C-textures.md)); TX1 done, merged 2026-12-29: the game shows a finished model of the laboratory with its images.
- ▶ **Track R** (render core **on Vulkan**, owner's decision of 2026-12-22; its own session): **R1 (a)** merged 2026-12-23 (reference pictures, instruments;
  the ground now takes the light of explosions), **VK2** merged 2026-12-23 (the Vulkan layer `src/Rts.Gpu`; the game does not use it yet). **R1 (b)** merged 2026-12-23 (the
  numbers every later module must beat), **VK3** merged 2026-12-23 (shaders, passes, the proof scene), **VK1** merged 2026-12-23 (the doors: raylib
  stands behind interfaces of the game), **R3** merged 2026-12-23 (poses and unit lists once per tick), **VK4** merged 2026-12-23
  (`--gfx vk`: window, input and interface on Vulkan), **VK5** merged 2026-12-24 (the empty map: ground, shadow, fog, sky, lights),
  **VK6** merged 2026-12-24 (effects, projectiles, shields; water). **R4** merged 2026-12-24 (units from tables). **VK7 (a)** trees, rocks and wrecks, **R6** (strategic zoom), **R5 (a)** (special looks of a unit) and **VK6 (c)** (what is near the water) merged 2026-12-24. **VK7 (b)** (gallery, studio, CAD stage, every option) and **VK8's sound** (through SDL3) merged 2026-12-24. **R5 (b)** (moving parts) and **VK8's switch** (Vulkan is the default) merged 2026-12-24, the switch not tested to the end. Jointed CAD models on Vulkan merged 2026-12-27: [track-R-render-core.md](roadmap2/track-R-render-core.md).
- ⏸ **Owner session "tests that use the cores"**: paused, `owner/test-parallel`, nothing committed.
- Owed: `perf.py --record --plot` on a quiet machine (no row since E6).

## Waves at a glance

A **wave** is a batch of modules built by agents and merged before the next one (WORKFLOW "Waves").

| Wave | Modules | State |
|---|---|---|
| Foundation | Solution, deterministic sim core, threaded runner, blueprints, map generator, orders, movement, basic client | ✅ 2026-10-10 |
| 1 | Combat, economy & construction, pathfinding & movement, client visuals, UI | ✅ 2026-10-10 |
| 2 ("Phase 2 work", never numbered at the time) | Fog of war & radar, first skirmish AI, map presets, menus / setup / end screens, audio | ✅ 2026-10-11 |
| 3 | (a) T2/T3 tech + upgrades, (b) shields & strategic weapons, (c) naval, (d) skirmish AI, (e) sandbox | ✅ 2026-10-12 |
| 4 | (d) AI finish, (f) SupCom polish, (g) experimentals + commander enhancements + SCUs, (h) transports, (i) save/load + replays | ✅ 2026-10-14 |
| 5 | (j) faction infrastructure, (m) scale/perf, (n) UX polish, (o) lockstep multiplayer, (l) Cybran faction, (k) AI uses everything + (k-navy) | ✅ 2026-10-16 → 10-24 |
| 6 | (6a) commander & engineers, (6b) game options & team play | ✅ 2026-10-24 |
| 7 | (7a) release package + settings + autosave, (7b) orders & selection UX | ✅ 2026-10-24 (7a), 2026-11-11 (7b) |
| 8 | (8a) missing units & walls, (8b-1) map props, (8b-2) map files + map pack + map picker, (8b-3) maps in multiplayer + biomes | ✅ 2026-11-11 (8a), 2026-11-12 (8b) |
| 9 | (9b-1) death animations + ACU warp-in, (9b-2) terrain self-shadows + unit LOD + minimap options; (9a) AI tuning removed by the owner 2026-11-11 | ✅ 2026-11-12 |
| 10 | (10a-1) deterministic math ✅, (10b-1) keybinding editor ✅, (10b-2) selection overlays + client leftovers ✅, (10a-2) observers + vote to drop + lobby pings + chat sounds ✅ (all 2026-11-12), (10a-3) multiplayer save/load ✅ 2026-11-13 | ✅ 2026-11-13 |
| 11 | Planned after the owner's answers of 2026-11-13 ("Questions for the owner"): pathing (G12) + save migration (G41) as one pair, voice announcer (G24); modules (11a-1) pathing ✅ 2026-11-13, (11a-2) save migration ✅ 2026-11-14, (11b-1) voice announcer ✅ 2026-11-13, briefs in HISTORY "Wave 11". Cut: campaign, map editor, Italian localization, online outside the LAN, tutorial, mod support, split screen. Yes, owner 2026-11-14, planned and not started: FA units (G13), reconnect (G37) | ✅ 2026-11-14 |
| 12 | Reconnect (G37) and FA units (G13), owner yes 2026-11-14: modules (12a-1) reconnect to a running game, (12b-1) FA units: gunships, transport, bots, Megalith, then (12b-2) FA units: engineering stations + Novax; briefs in HISTORY "Wave 12" | ✅ 2026-11-17: (12b-1) ✅ 2026-11-15 (ef2dfd7); (12a-1) ✅ 2026-11-15 (6eb4a07); (12c-1) sandbox unit catalog + unit groups, asked by the owner 2026-11-16: ✅ 2026-11-16 (5c190fd); (12b-2) ✅ 2026-11-17 (ed4545d) |
| 13-22 | The second plan (owner, 2026-11-16; adapted 2026-12-22 and 12-24), 75 modules in six tracks, 6 of them (the AI) not to be done: the state of every module is in the wave tables of [ROADMAP2.md](ROADMAP2.md) | waves 13-17 ✅, 18 may start again (restart point passed 2026-12-24) |

## Later (open items left by the waves 1-12)

As written when each module closed; some were done since by Roadmap 2 modules, so check the code before starting one. A module that leaves
something out adds its line here; who does one deletes it.

**Review findings left open** (WORKFLOW "Lifecycle of a wave" step 6; one line each: `file:line`, the defect, the module reviewed. Before
writing a brief, search here for the files it touches)

- `src/Rts.Client/Rendering/Cad/CadCheck.cs:130`, a Fallback `spin` also raises the cap, so aim / clip jumps of 720-2700 deg/s pass on such a joint (track C, rotor and recoil).
- `src/Rts.Client/Rendering/Cad/CadDrivers.cs:119`, no test covers the recoil kick in `CadDrivers.Add` for negative travel (track C, rotor and recoil).
- `src/Rts.Sim/Systems/DamageSystem.cs:31`, area damage is measured from the unit's centre while projectiles hit the long hull: a frigate firing at a ship bow-on does no damage (A14; moves the reference values).
- `src/Rts.Sim/Systems/MovementSystem.Air.cs:95`, an aircraft given a move point inside its turning circle orbits for ever and the order never finishes (A14).
- `ConstructionSystem.RemoveUnitSilently` is counted as `Died` by the coverage (A14).
- `src/Rts.Client/Input/Hotkeys.Bindings.cs:173`, one own binding on one slot key empties the whole BuildSlots row of the other scheme, with no message (I6a hotbuild).
- `src/Rts.Client/Input/Hotkeys.Bindings.cs:232`, a BuildGap emptied only by a Hotbuild family binding is exported as `None` and reloads as the player's own (I6a hotbuild).
- `tests/Rts.Client.Tests/HotbuildTests.cs`, nothing exercises `BuildMenu.HandleHotkeys` / `ChooseFamily` / `Badge`; `CommitLine` is covered only through the pure `LineOrders` (I6a).
- `docs/architecture/input-ui.md` near line 102, Reset still says "to the default"; it is the scheme's base (I6a hotbuild).
- Ships attack-moving as a group to a point on land end up on top of each other (A14).
- `tools/Rts.Bench/Roster.cs`, "at most 10 exceptions" is not enforced; an unknown or malformed line is ignored (A14).
- `src/Rts.Sim/Testing/RosterCheck.cs`: `Move()` lets a plane pass when its order queue is just empty; `Shoot()` drills only the first damaging gun and only the missile of a silo unit; `RosterCheck.Battle.cs` counts spawn commands, not units (A14).
- `tools/coverage/ignored.txt`, `CongestionReplan` names `CongestionTests`, which asserts the detour only (A14).
- `data/scenarios/player_keys.txt`: a command key fires on receipt, so a command with no effect still counts (A14).
- `src/Rts.Gpu/GpuDevice.Pipelines.cs:51`, the file of pipelines never drops those of changed shaders and grows (VK3, plausible; for VK5).
- `tools/Rts.GpuLab/ProofRun.cs:54`, `--frames 0` ends in an exception (VK3; whoever edits it next).
- `src/Rts.Client/Backend/Draw3D.cs:38`, `WorldToScreenEx` has no caller but tests (VK1; for VK5).
- `src/Rts.Client/Rendering/Particles.cs:58` and `EffectsRenderer.Naval.cs:48` pass raylib's `Shader` on without naming raylib: `RaylibFilesTests` does not see them (VK1; for VK8, which deletes them).
- `tests/Rts.Client.Tests/Allocations.cs`, an allocation made only in the first pass is not found by any test (VK1; whoever edits it next).
- `src/Rts.Gpu/GpuCommands.cs`, `SetPipeline`: `_pushed` is reset only when a pass begins: in one pass a forgotten `Push` after `SetPipeline` draws with the parameters of the draw before (VK5; whoever edits it next).
- `data/visual/bare.txt`, no shot with shadow boxes or a map that is not square (VK5; whoever edits it next).
- `tests/Rts.Client.Tests/SceneUnitsTests.cs`, `AUnitShadesTheGroundBesideIt` counts darker pixels, not on which side they lie: a mirrored shadow passes (VK5, R4; whoever edits it next).
- `AlertMonitor.Poll` 128, `FeedbackMarkers.Draw` 88, `GameAudio.DrawOverlay` 88, `CadDebug.DrawJoints` 88 bytes a frame on both engines: delegates and closures made at the call; `GamesInARowTests` allows exactly them (VK6; whoever edits one of them).
- `src/Rts.Client/Rendering/ShieldRenderer.cs:246`, OpenGL's shield shader takes `pow` of a negative number: a black dot in a dome is possible (VK6; leaves at VK8).
- `src/Rts.Client/Shaders/water.frag`, no test for the guard of `Moved` at the nearest zoom, the bounds of the two `pow`, the steeper waves in a wake (VK6; whoever edits it next).
- `tests/Rts.Client.Tests/GamesInARowTests.cs`, a leak of the pictures of letters would not be seen: they are left out of the count (VK6; whoever edits it next).
- `src/Rts.Client/Rendering/Scene/PropRows.cs`, `Follow`: a change of a prop is lost when a second snapshot without one is applied before the next `Follow`; not reachable while a frame takes one snapshot. The same rule in `PropRenderer.Nature.cs` and `WreckFogMemory.cs` (VK7; whoever edits it next).
- `tests/Rts.Client.Tests/PropRowsTests.cs`, the list of visible cells is checked with the sphere of `Choose` itself: one too small stays green; and a tall tree felled outward at a cell's corner may lose its tip at the screen's edge (VK7, plausible; for R9).
- `wrecks-shadow.vert`: a wreck that fades in throws its whole shadow from 1 % on (VK7; for VK8).
- Wrecks, no test for: the smoke and light of `SceneWrecks.Smoulder`, the far models, the real link to `DeathAnimator`, a change of the player shown (VK7; for VK8).
- `src/Rts.Client/Shaders/units-lit.glsl:60` with `UnitRig.TreadPhase`: the run wraps at 256, no multiple of the wide links (0.9 x `trackMiddle`): they jump by part of a link every 256 units and when the run crosses 0, for one frame (R5 b; R7).
- `src/Rts.Client/Rendering/Core/UnitSelection.cs`, `SetLevels`: near or small is chosen with a sphere that holds `Slack`, against the comment of `ModelRow.Slack`: walkers and the Salem stay longer in the dearer pipeline (R5 b; R7).
- `docs/architecture/gpu.md`, "Units": the push block has 8 bytes free, not 16; `Shaders/UnitTables.cs`, header of `BoneRow`: there is one table, of the frame (R5 b; whoever edits them next).
- A Salem that dies ashore begins its wreck 1.7 map units under the hull, on both engines (R5 b, by reading; R7). `--perf-log`: "unit tris" are OpenGL's counters, 0 on Vulkan (R5 b, by reading; for VK8).
- R5 (b)'s review did not read `SceneUnitsTests`, `UnitTableTests` nor whether both sides of a compare in `UnitBonesTests` use one function; nor whether two snapshots may lie more than a tick apart at speed 10, where recoil and step assume one (R7).
- `tests/Rts.Client.Tests/TerrainStrataTests.cs`: calls only the C# `HeightAlpha` with its own 0.19 / 0.81: green when the same numbers in `ground.glsl` move; take the limits from the shader's text (VK6; R11 or whoever touches `ground.glsl`).
- `src/Rts.Client/Shaders/effects.frag`, `hides` also covers what stands in front (rows are not sorted by depth): a fire behind a smoke column takes up to 0.4 of the smoke before it; how much it shows is not judged (VK6; R7).
- `EffectsDrawTests`: `hides` is tested for `Glow` only, debris at one alpha only (a plain disc would pass); `VulkanFrameTests` measures the foam along rows only (VK6; for VK8).
- 4096 map from 700 up: the pale patches of the grass repeat in a regular pattern; not compared with OpenGL (VK6; R11).
- `src/Rts.Client/Rendering/Scene/SceneWrecks.cs`, `Choose`: at the strategic zoom it still makes and sends the camera's list, though no wreck is drawn as a model (VK7; R9).
- `src/Rts.Client/UI/ResourceBar.cs`, `barW`: 120 are kept behind the bar, but the two rates and "STALL" need about 145: the energy icon covers the end of the mass bar's "STALL"; on both engines, older than track R (the next interface module).
- `AlertMonitor`, no test says that "EXPERIMENTAL DETECTED" comes at the sighting and not before; seen by hand (VK6; whoever edits it next).
- `src/Rts.Client/Rendering/MeshBuilder.cs:314`, the colours are copied before `BakeAo` applies the faction palette: bodies and turrets never get it, the near body of
  units with moving parts does (V13; OpenGL only: Vulkan has the right colours, approved by the owner 2026-12-24; not repaired on its own, it goes with OpenGL in VK8).
- `tests/Rts.Client.Tests/UnitLoopsTests.cs`, does not see `IconRenderer.Draw` walk every unit through the four icon lists (a list chosen by a variable), nor a `for (` split over lines (R3; `IconRenderer` leaves at VK8).
- `tests/Rts.Client.Tests/UnitLookTests.cs`, the step of the colour from the full model to a far level is covered by no test (R4; for R7).
- Pass "world" is 1 to 3 ms longer by its own time stamps when the shadow pass before it is short, seen with one and the same build; cause not known (R4; R7).
- `src/Rts.Client/Rendering/Core/PoseTable.cs`, without vsync the sim's tick at 16k units is about 4 ms longer than before R3 (19 -> 23 ms), with vsync it is not: the laptop's power
  budget or the client's 3 workers, not proven (R3; measure again at VK8, with 2 and 4 workers).
- `src/Rts.Gpu`, the validation layer does not know `syncval_load_op_after_store_op_validation`: that extra check probably does not run here (VK4; for VK8).
- Not verified by anyone: input with a second window, `GpuSwapchain`'s lost surface and resize (VK4; for VK8); the sound of `--gfx vk` on real loudspeakers (VK8's sound: the owner's ear).
- `src/Rts.Client/Backend/Vulkan/VulkanDraw2D.Pictures.cs`, `Free`: a number without a generation: a second `Free` throws, or frees the texture that took the number; `Minimap` and `FogRenderer` keep theirs after `Dispose` (VK4; for VK5).
- `tools/test/check.py`, a test host ended from outside is shown as "0 failed": it should say that the host died, and print the free memory at the start (VK4's gate; whoever edits it next).
- `src/Rts.Client/Rendering/PerfOverlay.cs:64`: `TerrainRenderer.TrianglesDrawn` is set only by OpenGL: on Vulkan it always reads "terrain 0k tris" (VK7; for VK8).
- `docs/COMMANDS.md`, `--hidden`: says that `--ui-gallery` is hidden only with `--gfx vk`; `GameApp.cs:60` hides it on OpenGL too (VK7; for VK8).
- `src/Rts.Platform/Media/OutputMixer.cs:37,64,108`: `Math.Clamp` lets NaN through: a NaN volume, pan or sample reaches the device, and a voice keeps it until its next `SetVolume` / `SetPan`; no caller seen that makes one (VK8's sound; for VK8).
- `src/Rts.Client/Audio/Mixer.cs`: one callback of 13 ms at the bank's load, longer than a block: one click is possible while the game loads (7-8 ms with raylib; VK8's sound; whoever edits it next).
- `src/Rts.Platform/Sdl/SdlWindow.cs:49`: when `SDL_CreateWindow` fails, `Close` returns early and SDL is never ended; harmless while the game ends there (VK8's sound, older; for VK8).
- `tests/Rts.Client.Tests/SdlSoundOutTests.cs:49`: green with up to 14 of 29 callbacks allocating; `VoiceTest.cs:24`: raylib's INFO lines may mix with the list of voice lines on OpenGL (VK8's sound; whoever edits it next).

**Wave 6+ plan (audit 2026-10-23)**

- (7b): G20 range/intel overlays for the selection (done in 10b-2); bookmarks are per session (not saved) with no on-screen list; class filters (Ctrl+Shift+L/A/N/E) have no "add" variant; Ctrl+A/Z/C, Alt+1-5, Backspace, Y and Alt+click pings were tested by unit tests and screenshot hooks only, not by hand in a game window (a desktop may grab Alt+digit / Alt+click); "structure lost" also fires on self-destruct (fixed in 10b-2); wall-sized structures toast "×N".
- (8a): wall sections are separate 1×1 blocks (no joined corner/segment meshes); walls stop only direct shots of ENEMY armies and only up to their box height (arcing shells and tall far shots pass); the Salem's legs are client-only (no gait sound, far lower legs look like masts in steep top views); Shift-drag wall lines were checked in code, not by hand in a game window.
- (12a-1): the LAN beacon could list the dropped player names (the list shows "rejoin / observe" for any running game; the host decides); the host cannot rejoin its own game; a second joiner waits for the first capture to finish; chat lines that arrive during the catch-up are not shown; Reconnect is offered even when the host closed the game on purpose.
- (12b-2): the skirmish AI builds none of the stations or the Novax; Kennel drones are not drawn on fog ghosts; Hive beams end at the target's centre (they cross big meshes); not checked by hand: sandbox `kill` on a satellite, capture of a Novax center, engineers assisting the center (Hives tested only by roster tests).

**Wave 9: visual polish**

- a sound/particle for wrecks settling after a ship sinks in shallow water; death sequences for units dying inside transports; per-model break-apart (parts flying off).
- the sun is fixed (a moving or per-map sun needs a re-bake: ~30 ms on 1024 maps in Release); trees, rocks and wrecks are not darkened by terrain shadows (props have their own shader); LOD meshes are built lazily on a model's first far frame (a small hitch the first time); a hotkey for minimap zoom.

**Wave 10: multiplayer robustness + keybindings (in progress)**

- run the sim tests (golden test) and `Rts.Bench -- replay` of one Linux-made file on Windows and on ARM64; `Vector2/3` dot/length intrinsic paths are still unverified across ISAs (could be written out like Lerp); old saves on generated maps cannot load (would need the old MathF generator or the terrain embedded in saves).
- host migration (the host can't be dropped by vote; its loss still ends the game for everybody); observers joining a game already running (needs G37 catch-up); an observer that loads late only catches up at the normal sim speed (no fast-forward); dedicated sounds for chat/join (today the click/confirm/error UI cues).
- in the load lobby the map panel and game options still look editable for the host (the net layer ignores the changes: show them read-only); a GUI client joining a load lobby, a save on a map file and a save while a peer resigned are tested headless only or not at all; a save from another build of `Rts.Sim.dll` can't be resumed (by design, no migration: 11a-2).
- bind a second (alternative) key per entry from the editor; a warning when Shift+K is bound while K is another entry's key (Shift is free for most keys, both would fire); a search field in the Keys tab; ReplayScreen keys ignore modifiers.
- (10b-2): camera bookmarks saved per map/seed + on-screen list; "add" variants of the class filters (Shift is taken by Ctrl+Shift+L/A/N/E: needs another modifier); sandbox F9 "select own only" option (enemies are already selectable there); joined wall corner/segment meshes; crush animation; the snapshot still carries every wreck / deposit (fog memory is client-side only, a modified client sees them); fog memory is not saved (after a load, fogged wrecks reappear when seen); the enhancement chain queue is client-side and not saved (a load stops after the current step); ~22 KB/frame left with 500 selected (input + placement ghosts walk the selection).

**Phase 1 — Core gameplay (wave 1, parallel agents)**

- terrain blocking direct fire (EnergyPerShot: wave 4g; veterancy, idle aircraft engage: wave 4f)
- reclaim energy from units (capture, pause, adjacency, factory drive-out: wave 4f)
- exact unit clearance, per-unit MaxSlope, air landing/refuel, async nav build (first tick ~180 ms on 1024)
- terrain shadows, effects scaled by game speed, wreck (PropView) rendering
- kills in snapshot, structure rotation in sim, drag-to-place lines, custom font

**Phase 2 — A playable skirmish**

- fog wrecks/deposits, drop Attack orders on targets lost in fog, intel cost < 1 ms on 1024
- Highlands/Canyon NvN stalemates (equal armies trading), Hard vs Hard ends only ~69 %; T1 artillery looks too cost-efficient (balance); AI uses T2/T3, navy, strategic weapons, experimentals, transports (navy + drops done 2026-10-23, k-navy: Archipelago 256 NvN ends 2/6 by 30 min, was 0/6; k-navy 3: LZ and landed objectives avoid the enemy commander: 7/24 by 30 min after the land balance pass, 4/24 without)
- (k-navy): island drops still lose to big home armies on small islands (synchronized waves, pausing contested LZs and LZ freezing were tried and hurt, AI_TUNING "Navy and transports"); Hard builds few land units on islands (drops 3x fewer than Normal, loses 7 of 8 finished games to Normal); drops on land maps with cliffs. Engineer ferries not needed (engineers are amphibious).
- a human listening pass on the sounds (volume settings: menus branch)
- select enemy units for the actions (box-select only picks own units)

**Phase 3 — SupCom depth**

- Monkeylord/Czar-like experimentals (2nd faction), crush animation, shield HP kept on enhancement swap, Mavor's low arc can hit hills at short range (higher/medium arc), Mavor target priority (it shoots any visible enemy)
- Stop cancels the enhancement, replace an occupied slot in one click, mobile TML moves into range
- UEF Engineering Drones (C-D1/C-D2 ACU enhancement), UEF SCU Radar Jammer enhancement (rest of G7)
- Overcharge reload/charge in the snapshot (button shows ready from stored energy only); patrol test for the unreachable-target cooldown (needs a cliff map)
- share-until-death / full share of a defeated ally's units (SupCom "share conditions"), alliances changed during the game (today teams are fixed by the lobby), gifting units beyond the receiver's cap
- save field migrations for the new 6b fields (`SimWorld.Options`, `Army.UnitCap/StartBank*`, `ArmyStats` gifts + `History`) so pre-6b saves load (header `GameInfo.Options = null` = defaults), allies-only chat in the lobby and in single player (AI allies), score graph hover/values, frame-timing text overlaps the diplomacy header in screenshot mode
- install the desktop shortcut on the owner's machine (ask first); F12 screenshots go to the cwd (raylib built-in capture; the launcher sets `Path=` to the user screenshots folder); Settings and autosave in multiplayer (needs an in-screen overlay: leaving NetInGameScreen stalls lockstep); live effect of shadows/particles/UI scale only unit-tested (screenshot runs use defaults); signed/AppImage/Flatpak builds
- staging repair cost, T3 heavy transport, emergency drop, gunship VTOL hover
- the Fatboy drops units at its back without a drive-out (done in wave 5n: factory exits skip sides with parked units; fire states, captured targets held)
- trees cast no shadows (the shadow pass is in UnitRenderer); a fallen tree that ignites replays its fall animation (needs a FallTick field); trees on the minimap; old saves/replays refused (layout change)
- saves of a map loaded from a path outside data/maps reload only if the file is copied there; map files in the lobby / multiplayer (8b-3); a user maps folder (release mode); a map editor
- resume a broken download (it restarts from zero); biomes for the pack maps (all Temperate now); a lobby map browser with thumbnails; a client-side cache limit for `downloaded_maps`

**Phase 4 — Scale and polish**

- a region graph built mid-game (first unit of a new layer/size) costs ~14 ms on 1024; low-poly unit LOD (units:gather 0.8 ms + GPU 1.8 ms at 3.3k units drawn); snapshot build ~0.3 ms avg
- seek checkpoints cost a short hitch every 60 s of game time; multiplayer reuse (autosave: done wave 7a)
- (11a-2) saves made before 11a-2 (state format 1, no blueprint table) keep the strict blueprint rule: any blueprint change refuses them; replays stay bound to the exact build (a migrated save restarts its replay log)
- (11a-2) blueprint indices are still plain ints kept in a central field table (`BlueprintIndexFields`) guarded by a name heuristic; a typed `BlueprintId` would make a missed field a compile error. A removed blueprint id used by the save refuses it (no replacement mapping); no UI shows the migration report (only `LoadedGame.Migration`)
- software trig in `DMath` (cross-OS games can desync: libm vs UCRT), reconnecting, observers, host migration, saving/loading MP games, lobby pings per player, chat sounds, NAT traversal/relay server (today: port forwarding), "Waiting for X" → vote to drop
- voice lines for victory / defeat, own commander lost, allied pings; a second language (the layout is per language: add `text.<lang>` + `languages`, regenerate, pick the language in settings); a nicer voice (espeak only; mbrola voices are listed but the mbrola binary is not installed)
