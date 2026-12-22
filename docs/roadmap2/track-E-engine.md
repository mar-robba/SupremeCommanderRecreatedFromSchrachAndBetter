# Roadmap 2 — track E: engine (scale, performance, path search and movement, maps, LAN, saves, code health)
> Part of [Roadmap 2](../ROADMAP2.md), the map of the plan: goal, the order of the modules in waves 13-22, who owns
> the points where two tracks meet, the decisions and the owner's questions. This file is the audit of the track and
> the specification of its modules: briefs are written from it. Where the two disagree on order or ownership,
> ROADMAP2 holds. Lines marked **Plan:** were added when the plan was assembled (2026-11-16).

Audit of main on 2026-11-16 by agent rm2-eng-3a8d-e1. Read-only; no bench was run (rules: no `dotnet`), so every new
number below is computed from the code's constants and the measured numbers in DEV_GUIDE / HISTORY, and is marked
"(not measured)" where it is an estimate.

## 1. Where the project is (evidence)
- **Maps** (architecture/map.md): sizes 256 / 512 / 1024 (CLAUDE.md `--map`), 1 world unit = 1 cell = 1 ogrid, so
  1024 = SupCom's 20 km. Generator: 5 presets, N-fold rotational symmetry only (`MapSymmetry`), connectivity repair,
  sea lanes for Archipelago, props (10,816 trees/rocks on 1024 4p Plains); 1024 generates in < 0.5 s. Map files v1
  (Brotli, gradient-predicted heights, bit-exact round trip, `MapChecks`); pack of 10 maps, 2,373 KB; 1024 files
  637-701 KB. HISTORY 11a-1: the pack no longer regenerates byte-equal (cause not found).
- **Sim core** (core.md, `World/SimWorld.cs`): SoA `UnitStore`, default capacity 16,384 units, 65,536 projectiles;
  `SpatialGrid` 8-unit cells rebuilt by counting sort every tick; `Par.For` worker pool; software `DMath` trig
  (bit-identical by design; the cross-OS golden test was written on Linux and never run elsewhere).
- **Measured speed** (DEV_GUIDE "Reference numbers", core.md): `Rts.Bench 2000 300` (4k units brawling) 1.7-2.1 ms/tick
  avg on 16 threads (2.06 after 11a-1); 1 thread 4.54 → 15 threads 1.76 ms, a speed-up of only 2.6× (Amdahl: about a
  third of the tick is serial or memory-bound). `700 400 0 1024 8` (4.6k units, 8 armies): avg 2.0-2.4, p95 3.8-4.9,
  max 8.5-16 ms. 8 AIs, 40 min on 1024: avg 0.96, p95 2.21, max 12.1 ms (one AI think), 10 KB/tick allocated. Intel
  < 0.4 ms with 8 armies on 1024. Snapshot build ~0.3 ms avg at ~3.3k units (ROADMAP 852). No number exists above 6k
  units or above 1024.
- **Path search** (pathing.md, `Pathfinding/PathService.cs` design notes): clearance grid per (layer, slope class),
  6 in use; HPA*-style 16×16 sectors split into regions, one graph per (grid, clearance requirement): 18 distinct
  combinations among today's 173 blueprints (counted from `data/blueprints/units`, code); region goal fields =
  Dijkstra over the whole component, cached (≤ 1,024 fields); corridor A* in windows of 40 regions + string pulling;
  formation followers splice a leader path; `MaxSolvesPerTick` = 128. Grids are built at load, graphs lazily on first
  use (a new graph mid-game ≈ 14 ms on 1024, HISTORY 5m). Grids, graphs and the occupancy diff snapshot are saved state.
- **Movement** (`Systems/MovementSystem.cs`, code): heading kinematics (turn rate, acceleration, braking at 2× accel,
  `v = sqrt(2ad)` arrival), speed scaled by facing (units turn on the spot), no reverse; separation = a soft push with
  SupCom priorities (movers push idle friends), no prediction; blocked → axis slide, stuck → repath (≤ 8), "crowded
  destination = arrived"; formation = a box of slots at the destination (spacing by the largest radius, slots by
  position, not by role) plus a shared pace (each member at remaining / T of the slowest), shape not held on the way;
  air = fly to the goal, then orbit it; bombers release by ballistic prediction during the orbit
  (`WeaponSystem.UpdateBomb`); only VTOL transports hover; ships: head-on channel rule (pass port to port, the higher
  index brakes), hulls still squeeze past each other in one-lane channels (HISTORY 11a-1).
- **LAN** (multiplayer.md): star lockstep over TCP, 8 slots + 16 observers, adaptive delay 1-30 ticks, `StateHash`
  every 10 ticks (desync = banner + replay dump), drop votes, reconnect and late join (12a-1), multiplayer save/load
  (10a-3), protocol 7, joining needs the same `Rts.Sim` MVID. The host's loss ends lockstep for everybody.
- **Saves/replays** (persistence.md): one graph serializer, field-level migration (11a-2), replays bound to the exact
  build; seek checkpoints every 600 ticks; save on 512, 25 min, 6,641 units: 1.8 MB (29.5 MB raw), capture 86 ms on the
  sim thread; `savebench 8 256 2`: 754 KB.
- **Code** (`find src tools/Rts.Bench -name "*.cs"`): 79.5k lines; no engine file above 653 lines (TransportSystem);
  the largest are the AI's (AiMilitary 1,344, track A). Commits touching a file since 2026-10-01: GameApp 47,
  GameSession 32, Hud 23, SnapshotWriter 19, SimSnapshot 19, AiMilitary 25, Simulation 18, CommandSystem 16,
  MovementSystem 15. 55 files still undocumented (`architecture/index/undocumented.txt`, docs). pathing.md, map.md,
  multiplayer.md and persistence.md are still wave sections ("11a-1", "8b-1/2/3", "10a-2", "12a-1") glued together.

### Scale against the original: what 2048 and 4096 cost (computed from the code, then measured by E1)
SupCom's 81 km map is 4096 ogrids = 4096 of our cells (16.8M cells; 2048 = 4.2M; 1024 = 1.05M). Bytes per cell of
sim state today (code): heights 4 (float per corner, not saved), `PassFlags` 1, `OccupancyGrid.Cells` 4 (int, saved),
`PathService._occSnapshot` 4 (int, saved), 6 `NavGrid`s × 2 (Clear + `_terrainOk`, saved) = 12, up to 18 `NavGraph`s
× 2 (`Local` ushort, saved) = 36, intel at 2-unit cells: 4 bitsets + fog byte = 0.375 per team, × 8 teams = 3.
Total ≈ 64 B/cell, 52 of them saved. The last column is **measured 2026-11-25** (E1) with
`Rts.Bench -- scale <size> 8 2000` (Plains, seed 42, 8 armies × 2,000 land T1 units attack-moving, 300 ticks, 15
threads; values 1024 / 2048 / 4096; the client values from `--map N --demo` screenshots, Debug, 1280×720).

| Structure | 1024 | 2048 | 4096 | Breaks? | Measured 2026-11-25: 1024 / 2048 / 4096 |
|---|---|---|---|---|---|
| Sim per-cell state (≈ 64 B/cell) | 67 MB | 268 MB | 1.07 GB | 4096: memory beside the client on a 16 GB laptop | whole sim walked 82 / 208 / 709 MB (52 / 44 B/cell at 2048 / 4096: 6 nav grids only 12 B, 1 region graph 3.6 B, intel 3.3-4.2 B); peak RSS of the probe 0.85 / 2.9 / 5.3 GB |
| Saved per-cell part (≈ 52 B/cell, before Brotli) | 55 MB raw | 218 MB raw | 870 MB raw | **first to break**: capture on the sim thread (86 ms at 29.5 MB raw today) → ~0.6 s / ~2.5 s per autosave or MP save | raw 56.7 / 136 / 453 MB, file 4.4 / 11.0 / 35.7 MB; capture cold / warm 322 / 86, 521 / 235, 1,753 / 476 ms (sim thread); later encodes 82 / 220 / 653 ms, but the **first encode 0.5 / 3.7 / 27 s** (it encodes the embedded map, Brotli q9); load 0.3 / 0.6 / 1.8 s |
| Region graph built mid-game (14 ms on 1024, linear in cells) | 14 ms | ~56 ms | ~225 ms | a lockstep hitch for every peer at 2048 | 2 / 15 / 58 ms (Land, requirement 2) |
| Nav setup at load (518 ms on 1024) | 0.5 s | ~2 s | ~8 s | acceptable at 2048 | clearance grids 50 / 162 / 478 ms (cold); whole `CreateSkirmish` 55 / 180 / 451 ms (warm); first tick 160 / 196 / 298 ms (Path 52 / 73 / 148) |
| Goal field (Dist + Next ints per region; regions ≈ sectors × 1.2) | ~40 KB | ~160 KB | ~640 KB | cache capped by count (1,024): up to 650 MB at 4096 | 39 / 133 / 500 KB per field (cache 10 / 35 / 134 MB for ~260 fields, not saved) |
| Goal field build (Dijkstra over the whole component) | < 1 ms | ~2 ms | ~5-10 ms | many new goals in one tick at 4096 | Path stage avg 0.20 / 0.34 / 0.83 ms, max 9.7 / 20.9 / 71.5 (first ticks); tick avg / p95 / max 4.5 / 7.0 / 16, 5.0 / 7.3 / 39, 8.5 / 12.9 / 90 ms (Intel 0.60 / 0.84 / 2.22 avg) |
| Spatial grid (8-unit cells) | 16k cells | 66k | 262k (1 MB) | fine | 0.20 / 0.39 / 1.14 MB |
| Props (density × area) | 10.8k | ~43k | ~173k | **snapshot sends every prop every tick** (~1.4 / 5.5 MB per tick at ~32 B per view) | 7.8k / 32k / 132k props (prop store 2.7 / 7.2 / 25 MB); snapshot Props 456 KB / 1.9 MB / 7.8 MB per tick (60 B per view) |
| Intel fog per team for the client (2-unit cells) | 262 KB | 1 MB | 4.2 MB | per-tick copy to the snapshot / fog texture (needs track V) | snapshot Fog 256 KB / 1 MB / 4 MB per tick; whole snapshot 1.06 / 3.2 / 11.9 MB per tick, write 1.0 / 2.6 / 9.0 ms avg (client side) |
| Map file (heights dominate) | 0.7 MB | ~3 MB | ~11-14 MB | fine (64 MB cap); LAN transfer of 14 MB ≈ 1-2 s at 100 Mbit | 2.0 / 7.3 / 28.7 MB (exact float heights), encode 0.4 / 3.3 / 28 s |
| Generator (< 0.5 s on 1024, mostly linear) | 0.5 s | ~2 s | ~8 s+ | fine at 2048; 4096 needs a progress bar | 0.21 / 0.65 / 1.8 s (`mapexport --scan 2048 8 plains 1 5`: 5 / 5 pass) |
| Client: terrain mesh at stride 1 (4097² vertices), LOD chunks, shadow bake (~30 ms on 1025²), fog texture, minimap | — | ×4 | ×16 (~0.5 s bake, hundreds of MB of meshes) | **needs track V** (CDLOD / streamed chunks) | starts and plays at 60 fps (63 units); shadow bake 0.27 / 1.14 s, strata weights 0.8 / 2.5 s, first frame 5.5 / 19 s, RSS 1.4 / 4.5 GB (2048 / 4096) |

**Measured (E1):** memory is below the estimate (only the region graphs in use are built: 44-52 B/cell, 709 MB
walked at 4096) and the sim tick follows the units more than the cells (16k units: 4.5 → 5.0 → 8.5 ms avg). What
breaks first at 4096: (1) the **first save encode** (27 s: the embedded map, Brotli quality 9 over exact float
heights; 3.7 s at 2048) and the map file encode (28 s): encode the map once at game start in the background or at a
lower quality (E2 / E16); (2) the **snapshot**: 11.9 MB and 9 ms per tick on the client side, 7.8 MB of it props
(every prop every tick) and 4 MB fog (E4); (3) the first-tick Path spike (71 ms) and a 58 ms region graph mid-game
(E2); (4) the client: 19 s to the first frame, 4.5 GB RSS (V14). 2048 is playable as measured.
Follow-ups of E1 (report, HISTORY "Wave 14"): deposits per player stop growing above 1024 (`MapBuilder.Deposits.cs:59-61` caps each player at 7 clusters and 8 single deposits; raising it changes 1024 2-player maps, so it needs a size > 1024 guard: E16); the setup screen's map preview takes seconds at 2048 / 4096 (V14); the 4096 probe needs about 5.3 GB: run it alone, with `DOTNET_GCHeapHardLimit=0x160000000` when the GC would cap it lower.

**Plan:** the owner decided on 2026-11-16 that 81 km maps must exist ("le mappe anche 80*80 devono essere"): 4096 is
a full size of the game, not a probe. The client side ("needs track V" in the table) is module V14 (track V, wave 18);
the sim side beyond E1, E2 and E4 is module E16 (wave 19). The verdict below is the audit's, before that answer.

Verdict: 2048 (40 km, SupCom's largest commonly played size class) is worth planning now: nav data out of saves,
graphs at load, props and fog as deltas, then measure. 4096 (81 km) only after E1 + E2 + E4 have measured 2048 and
track V has a streamed terrain: in SupCom such maps were rare and slow; plan it as "loads and plays", not as a
headline. Steps: E1 (probe and setup at 2048) → E2 (nav data) → E4 (snapshot streams) → E3 (throughput) → 4096 probe.

## 2. Gaps against Supreme Commander / Forged Alliance
| # | Gap | Source | What exists now (evidence) | Module | Prio |
|---|---|---|---|---|---|
| 1 | Bombers fly attack runs (approach, drop, overshoot, turn back); fighters fight in passes; gunships hover and circle the target | SC1 | every aircraft flies to the goal and orbits it; bombs fall when the orbit crosses the predicted impact (`StepAir`, `UpdateBomb`) — code | E8 | 1 |
| 2 | Formation moves keep their shape on the way and move at the slowest member's speed | SC1 | box slots only at the destination; members path separately; shared pace by remaining time (`FormationOffsets`, `ComputeGroupPace`) — code | E6 | 1 |
| 3 | 100-200 units pass a chokepoint as a stream, without shuffling and bumping | SC1 (SupCom was weak here) | soft separation push, no prediction, stuck → repath ≤ 8; no chokepoint test exists (`tests/`) — code | E5 | 1 |
| 4 | Late game with 8 players and many units keeps the game speed | SC1 slowed (weakness) | no measurement above 6k units; serial share ~1/3 of the tick (1 → 15 threads = 2.6×) — docs | E3 | 1 |
| 5 | Mixed OS LAN games stay in sync | SC1 (one OS) | DMath software trig; golden test never run on Windows / ARM64; `Vector2/3` intrinsic paths unverified (ROADMAP 541) — docs | E12 | 1 |
| 6 | Saves of generated maps survive generator changes | FAF | the terrain is regenerated from the settings; a generator change refuses old saves (core.md) — docs | E13 | 1 |
| 7 | Formation slots by role: direct-fire units in front, artillery / AA / shields inside or behind | SC1 (verify) | slots by position only — code | E6 | 2 |
| 8 | Air groups fly together (spacing, slowest speed) | SC1 | `Groupable` excludes Air from groups — code | E8 | 2 |
| 9 | Ships turn in circles (no turning on the spot), long hulls collide as hulls, one ship backs out in a one-lane channel | SC1 | facing gate lets ships turn on the spot; round separation; channel squeeze with overlap (HISTORY 11a-1) — code | E7 | 2 |
| 10 | Big units shove small ones aside; small ones yield to experimentals | SC1 | weights by moving / idle only, not by size or mass; crush exists for experimentals (commander.md) — code | E7 | 2 |
| 11 | Hover units drift, amphibious units change speed at the shore, vehicles slow on slopes | SC1 (verify slope speed) | hover uses the land step; no slope or shore speed term — code | E7 | 2 |
| 12 | Map sizes 40 km and 81 km | SC1 | 256-1024 only (CLAUDE.md) — docs | E1, E2, E4 | 2 |
| 13 | Mirror-symmetric and team-layout maps (2v2 sides, 3v3 lines), not only rotations | SC1/FAF maps | `MapSymmetry` N-fold rotation only — docs | E9 | 2 |
| 14 | Maps with reclaim fields (wrecks, rock fields), expansion sites, plateaus with ramps, naval lanes, chokepoints by design | SC1 maps | presets carve relief from noise; rocks yes, wreck fields no (map.md) — docs | E9 | 2 |
| 15 | Map markers the AI and the HUD can use (expansions, rally points, naval areas, chokepoints) | SC1 (AI markers in .scmap, verify) | map header = name, description, players, size, origin (map.md) — docs | E10 | 2 |
| 16 | The game survives the host leaving | SC1 (peer-to-peer, verify) | star topology; host lost = clients continue offline (multiplayer.md) — docs | E11 | 2 |
| 17 | No hitch when the first unit of a new size class appears | — | graph built lazily mid-game, 14 ms on 1024 (HISTORY 5m; `PathService.GraphFor`) — code | E2 | 2 |
| 18 | Desync names its cause | FAF (weak) | hash every 10 ticks + replay dump; no per-system hash, no field diff — docs | E12 | 2 |
| 19 | Replays: seek back instantly, play at high speed, no hitch | FAF (seek is slow) | checkpoints every 600 ticks captured on the sim thread (hitch every 60 s, ROADMAP 867); speed ≤ 16× — docs | E13 | 3 |
| 20 | A load tells what was migrated | — | `LoadedGame.Migration` exists, no UI (ROADMAP 870) — docs | E13 | 3 |
| 21 | Map pack regenerates byte-equal | — | pack files differ from a fresh export, cause unknown (HISTORY 11a-1) — docs | E10 | 3 |
| 22 | Crash reports a player can send | FAF (logs) | `crash.log` in the user dir only (CLAUDE.md) — docs | E15 | 3 |
| 23 | Path budget that holds under load | — | a fixed 128 solves per tick, whatever their size (`MaxSolvesPerTick`) — code | E2 | 3 |
| 24 | Big wrecks block movement | SC1: wrecks do not block movement (verify) | props never block (map.md contract) | not planned: SupCom does not do it, and each wreck would dirty nav sectors; track M3's shot blocking is enough | — |
| 25 | Terrain deformation | not in SC1 | none | not planned (track M agrees: invalidates nav, saves, LOS) | — |

## 3. Where we can do better than Supreme Commander
Judged candidates (keep / change / reject) and our own additions:
- **Full speed late game: keep → E3.** SupCom's sim is mostly single-threaded and late 8-player games ran at a
  fraction of real time (verify the usual sim-speed figures). Ours is parallel already. Target (on the 8840U
  reference laptop): 8 armies × 2,000 units = 16k units on a 2048 map at 10 ticks/s with avg ≤ 12 ms and p99 ≤ 30 ms
  per tick, so the game holds +2 speed live and a 5k-unit replay plays at ≥ 10×. Needs: the serial third of the
  tick cut (E3), per-cell work out of the tick (E2), snapshots as deltas (E4).
- **Crowd movement through chokepoints: change.** Full flow-field tiles (Emerson) for every goal: rejected — our
  region goal fields + corridor A* already share the route search; the shuffle happens in the local steering, not in
  the route. ORCA (GAP3-19): rejected for now — a linear program per unit per tick, and its float-heavy solver is a
  determinism and cost risk at 16k units. Instead → E5: anticipatory time-to-collision steering (GAP2-19) on the
  existing separation snapshot, lane keeping through gaps (units follow the leader's corridor in lanes), and
  congestion-aware routes (GAP2-17: last tick's density raises region-edge costs, so a second choke is used). Goal:
  200 tanks through a 6-cell gap at ≥ 80 % of free-flow throughput with no unit stuck > 3 s (measured by `movebench`).
- **Formations that keep their shape and arrive together: keep → E6.** SupCom keeps shape but jams at chokes and
  re-forms slowly; ours: a virtual leader on the shared path (GAP2-20), slots relative to it, roles inside, the shape
  folds into a column through a gap and unfolds after it.
- **Host migration and reconnect: keep, but it is parity, not better → E11.** SupCom was peer-to-peer (verify), so a
  leaving host did not end the game; our star topology made the host a single point of failure. Reconnect (12a-1) is
  already better than SupCom (which had none).
- **Replays with instant backward seek and very high speed: keep → E13.** Checkpoints every 100 ticks made by a shadow
  sim on a worker (no hitch for the viewer), backward seek ≤ 0.3 s, play at 64× when the sim allows.
- **A generator that makes fair competitive maps scored by numbers: keep → E9 + E10.** SupCom had only hand-made maps;
  FAF's generator is good but its fairness is judged by players. Ours scores every map (start distance equality, path
  length to the nearest expansions, choke count and width, reclaim per start, naval access) and refuses bad seeds.
- **Unit counts beyond SupCom's cap: change.** SupCom's cap is 500-1,000 per army (FAF up to 1,500, verify). We keep
  the store at 16,384 units and target 8 × 2,000; going further only after E3's numbers (the client draws 4.8k units
  at 4.4 ms GPU today; 16k needs track V's LOD work). No module raises the cap.
- **Cross-machine determinism that is tested: keep → E12.** A golden test on Windows (owner question 2) plus a
  per-system state hash so a desync names the system and the first differing field.
- **Own: nav data that never stalls and never bloats saves → E2.** Every graph a game can need is built at load in
  parallel and rebuilt after a load (it is a pure function of terrain + occupancy), so saves drop ~52 B per cell and
  the 14 ms mid-game build disappears.
- **Own: saves that survive every generator change → E13.** Generated-map saves embed the terrain as map-file bytes
  (~0.7 MB on 1024), which frees the generator work (E9, V12) from breaking every old save.
- **Own: one-click bug report → E15.** A crash or a desync writes a bundle (log, replay, settings, build id) the owner
  can hand to an agent, which SupCom never had.

## 4. Modules

### E1 Scale probe and 2048 maps in the sim (S, prio 1)
- Goal: a developer sees, in one bench run, what a 1024 / 2048 / 4096 game costs in memory and time per structure;
  the generator, map files and skirmish setup accept 2048.
- Must-haves: `Rts.Bench -- scale <mapSize> [players] [unitsPerArmy]`: generate, set up, spawn armies, run N ticks,
  save, load; print bytes per structure (terrain, occupancy, each nav grid and graph, goal-field cache, intel per
  team, props, snapshot bytes per tick, save raw / compressed), setup time per stage, first tick, avg / p95 / max
  tick, capture and encode ms. Generator and `MapChecks` at 2048 (and 4096 behind the bench only), any size limit
  in `MapGenSettings` / `GameConfig` / menus raised to 2048; `--map 2048` in the client (rendering limits reported to
  track V, not fixed here). The measured table goes to DEV_GUIDE "Reference numbers" and replaces section 1's
  estimates in core.md.
- Owns: `tools/Rts.Bench/ScaleProbe.cs` (new), `Map/MapGenerator.cs` / `MapBuilder*.cs` size guards, client size list
  (one line in `Menus/SkirmishSetupScreen.cs`). Shared: `tools/Rts.Bench/Program.cs` (one case).
- Depends on: nothing. Research: INDEX "Performance at scale" (`GAP3-34` p3-8) only for what to report.
- Checks: `scale 1024 8 600`, `scale 2048 8 2000` print complete tables; `MapGeneratorTests` gets a 2048 case
  (connected starts, flat starts, < 3 s); `mapexport --scan 2048 8 plains 1 5` passes.
- Risks: none for hashes (no sim change); RAM on the machine (run 4096 alone, never beside builds).
- **Plan:** after the owner's answer of 2026-11-16 the limits are raised to 4096 as well (generator, map files, setup,
  `--map 4096`), and the 4096 column of the probe is part of this module's table; the rendering limits go to V14.

### E2 Nav data for big maps: built at load, not saved, compact (M, prio 1)
- Goal: no mid-game path-graph hitch, saves without nav data, nav memory at 2048 under 100 MB.
- Must-haves: (1) every (grid, requirement) graph a game can need (blueprints of the factions in play, incl.
  variants) built at setup in parallel; `GraphFor` never builds mid-game (a test asserts it). (2) Grids, graphs and
  the occupancy diff are `[NoSave]`, rebuilt in `IAfterLoad` from terrain + occupancy (contract "pure functions"
  already holds; `IncrementalNavUpdateMatchesFullRebuild` proves it), `NavFormat` bumped, old saves migrate.
  (3) The occupancy diff from a dirty-rectangle log written by `OccupancyGrid.Stamp/Unstamp` instead of the int
  snapshot of every cell. (4) Region labels per sector: uniform sectors store nothing, mixed ones a byte per cell
  (`NavGraph.Local` ushort per cell today); `_terrainOk` folded into `Clear`. (5) Goal-field cache bounded by bytes
  (e.g. 64 MB), eviction order unchanged (deterministic). (6) Path budget counted in expanded cells (deterministic)
  instead of 128 solves, with the oldest-first rule kept.
- Owns: `src/Rts.Sim/Pathfinding/*`, `World/OccupancyGrid.cs`, `GameSetup` nav call. Shared: none beyond those.
- Depends on: E1 (the probe measures it). Research: INDEX "Path search on a big grid" (`Jansen-Buro` p1-3, `GAP1-17`
  p2-10), "Paths when buildings appear or die" (`DHPA-Kring` p2-5; Recoil QTPFS `PathManager::TerrainChange`).
- Checks: `PathfindingTests`, `PathClearanceTests`, `PersistenceTests`, `SaveFixtureTests` green; `GoldenStateHash`
  unchanged (same paths); `scale 2048`: nav bytes, save size (target −50 % on 1024 `savebench 8 256 2`), setup ms;
  bench `2000 300` within 10 %.
- Risks: a path that differs after load if any graph state is not a pure function (the test catches it); merge
  conflicts with E5 (both in pathing: run E2 first).
- **Plan:** every target of this module is also measured at 4096 (nav memory under 400 MB there); what is left
  after it at that size is E16's.

### E3 Sim throughput at 16k units (M, prio 1)
- **Plan:** (2026-12-22, from the owner's session on the render core) two ideas on memory, to try only once it is known which
  stages wait for it: the ceiling test of E3's branch (random reads over 64 MB, 4.8× at 15 threads) measures the PC, not a stage.
  (1) `MoveState` is 116 B a unit; the aircraft and factory-exit fields are 34 B, 40 with their padding, so without them 76 B
  are left. The gain is probably small: 16k units take 1.9 MB, already inside the 16 MB of L3, and a whole element goes from
  2.75 cache lines to 2.1 on average (64 B would be one line only in an array that starts on a line, which .NET does not
  promise). (2) Units sorted by place: the neighbour search has it already, rebuilt every tick (`SpatialGrid`,
  `PathService.SepPosByEntry`, E6). Not for the store itself: its slot numbers are identities in saves, hashes and snapshots.
- Goal: 16k units fighting on 2048 at avg ≤ 12 ms, p99 ≤ 30 ms per tick on the reference laptop; 1 → 16 threads
  speed-up ≥ 5× (today 2.6×).
- Must-haves: bench loads `2000 300 0 2048 8` (16k units) and `ai 40 2048 42 hard 0 8`; per-stage serial vs parallel
  time (`SimProfile` laps split into serial and `Par.For` parts); then cut the top serial costs found: likely the
  movement pre/post loops and `ComputeGroupPace` (a Dictionary per tick), `Grid.Rebuild`, `DamageSystem` apply,
  `EconomySystem` per army, `CleanupSystem`; work LOD where it is safe and deterministic: idle units re-acquire
  targets every k ticks staggered by unit index, separation skipped for idle units in idle clusters, sleeping
  projectiles out of the hit loop. Allocation per tick ≤ 2 KB in the 16k load. The AI's share is printed (track A
  owns AI think spikes).
- Owns: `src/Rts.Sim/Systems/*` and `Core/` of the stages touched, `Core/SimProfile.cs`, `tools/Rts.Bench/StageStats.cs`.
  Shared: `Simulation.cs` (profile laps only), `SimWorld.cs` / `UnitStore.cs` (minimal).
- Depends on: E1, E2. Research: INDEX "Performance at scale" (`GAP3-34` p3-8, `GAP1-14` p4-14 LOD trader,
  `engine/coding-agents/ENGINE_PERFORMANCE.md`, `ThreadPool.cpp`, `QuadField.cpp`).
- Checks: `SimulationIsDeterministicAcrossThreadCounts`; golden hashes unchanged unless a LOD rule changes results
  (then updated on purpose, said in the commit); the 16k load numbers in DEV_GUIDE; track A's A5 adds the load.
- Risks: work LOD changes game results (hash change, AI tests on fixed seeds: track A7); conflicts with every system
  owner (one stage per commit, small diffs).

### E4 Snapshot streams at scale: props and fog as deltas (S, prio 2)
- Goal: the snapshot cost does not grow with the map: 43k props on 2048 cost nothing when nothing changes.
- Must-haves: props sent once (full set on the first snapshot and after a load or a view change), then only changed
  props (fall, burn, reclaim, new wreck) with a sequence number; the client keeps a mirror (rendering reads the
  mirror, track V informed). Fog per team as dirty rectangles of the intel grid. A `FallTick` field so a burning
  fallen tree does not replay its fall (V leftover). Snapshot write ms and bytes printed by `scale`.
- Owns: `src/Rts.Sim/Snapshot/SnapshotWriter.cs`, `World/PropStore.cs`, `Intel/IntelSnapshotWriter.cs`; client mirror
  in `Rts.Client/Rendering/PropRenderer*.cs` (one reader change). Shared: `SimSnapshot.cs` (additive).
- Depends on: E1. Research: none.
- Checks: a test that a client mirror built from deltas equals the full prop list after 2,000 ticks with fires and
  reclaim; replay seek and observer view switch rebuild the mirror; `--scene props:fire` screenshot unchanged.
- Risks: snapshot pooling bugs (stale mirror after `ReplaceSimulation`); conflicts with track V prop rendering.

### E5 Crowd movement: chokepoints, jams, anticipation (M, prio 1)
- Goal: 200 tanks ordered through a gap stream through it in lanes, without the SupCom shuffle; jams clear on their
  own; a second choke gets used when the first is packed.
- Must-haves: `Rts.Bench -- movebench <scenario>` with fixed scenarios (gap 6 / 12 cells with 50, 200 units; two
  groups crossing; a column meeting an idle blob; a base exit between factories; ships in a strait) and metrics:
  time until 90 % passed, throughput vs free flow, overlap-seconds, units stuck > 3 s, repaths. Then:
  time-to-collision anticipatory steering for surface units (GAP2-19) inside the separation visitor (reads only the
  `Sep` snapshot, deterministic), lane keeping (followers offset laterally within the corridor), wait-instead-of-push
  for a mover behind a moving friend going the same way, congestion cost (unit density per region from last tick,
  computed sequentially, added to region-edge costs for new solves; GAP2-17). The SupCom priority rules stay.
- Owns: `Systems/MovementSystem.cs` (separation part; split it into `MovementSystem.Steering.cs`),
  `Pathfinding/PathSolver.cs` (edge cost), `tools/Rts.Bench/MoveBench.cs` (new). Movement scenarios use track A's A2
  scenario format when it exists, else plain code setups.
- Depends on: E2 (same area, run after). Research: INDEX "Crowd collision avoidance" (`GAP3-19` p2-12 to judge ORCA,
  `GAP2-19` p2-8), "Traffic jams" (`GAP2-17` p3-6, `Treuille` p5-6; HAPFS `PathHeatMap.cpp`), Recoil
  `GroundMoveType.cpp` `UpdateObstacleAvoidance`, `HandleUnitCollisions`.
- Checks: movebench targets (gap 6, 200 tanks: ≥ 80 % of free-flow throughput, 0 stuck > 3 s, overlap-seconds −50 %
  vs main); `MovementTests` + new tests per behaviour; bench `2000 300` within 10 %; screenshots of a sandbox choke
  (`--exec` spawn + move) at 3 moments.
- Risks: every AI game changes (golden hashes and fixed-seed AI tests: track A7); cost of the wider neighbour query.

### E6 Formations that hold (M, prio 1)
- Goal: a group moved as a formation keeps its shape on the way, moves at the slowest speed, folds into a column
  through a choke, unfolds after it, arrives together and faces the order direction.
- Must-haves: a virtual leader per group on the shared leader path (GAP2-20 "virtual entity"), slot targets =
  leader pose + slot offset, members steer to their slot (E5 steering), the leader waits for stragglers; slots by
  role from blueprint categories (direct fire front, artillery / AA / shields / engineers inside or behind; no unit
  ids); width limited by the corridor clearance (column in a gap); arrival facing for every formation move (today only
  the line formation); attack-move formations stop and engage, then re-form; the box spacing by each row's own radius,
  not the largest. Mixed land + hover + amphibious groups split per layer with one pace.
- Owns: `Systems/CommandSystem.cs` `FormationOffsets` (moved to `Orders/Formations.cs`), `Pathfinding/PathSystem.cs`
  group parts, `MovementSystem` group pace. Shared: `World/Components.cs` (group fields, additive).
- Depends on: E5. Research: INDEX "Formations" (`GAP2-20` p4-13, `GAP1-21` p1-6; BAR `cmd_customformations2.lua`,
  Recoil `SelectedUnitsAI.cpp` `MakeFormationFrontOrder`).
- Checks: movebench formation scenarios: shape error (mean slot distance) on open ground ≤ 1.5 cells, arrival spread
  ≤ 2 s, column through a gap 6 then shape restored within 10 s; screenshots at 3 moments; save/load mid-move.
- Risks: saved group state (migration of `MoveState`); the line formation input (track I) must keep working.

### E7 Ground and naval handling (M, prio 2)
- Goal: vehicles, hovers and ships feel like SupCom: ships turn in arcs, long hulls collide as hulls, big units shove
  small ones, hovers drift, units slow on slopes and at shores, short moves backwards reverse (verify which SupCom
  units reverse; FAF/BAR practice).
- Must-haves: per-blueprint `Deceleration` and `MinTurnSpeed` (ships keep moving while turning: turning circle);
  optional reverse for short moves behind (`MaxReverseSpeed`, 0 = never); slope speed factor; shore transition speed
  for amphibious / hover; hover inertia over water (velocity eases, not snaps); oriented capsule separation for hulls
  with `HullLength` (track U10's data) incl. structure collision; size/mass-weighted push (an experimental shoves T1,
  T1 yields to it); one-lane channel: the lower-priority ship backs out to a passing place.
- Owns: `Systems/MovementSystem.cs` (handling part, `MovementSystem.Handling.cs`), `Naval/NavalMotion.cs`,
  `Data/UnitBlueprint.cs` (movement fields, additive). Data values with track U (U10).
- Depends on: E5 (same file), track U's U4 + U10 for the values. Research: INDEX "Turning, acceleration" (`GAP1-21`
  p1-5; Recoil `GroundMoveType.cpp` `ChangeHeading`, `ChangeSpeed`, `WantReverse`, `UpdateSkid`; BAR `movedefs.lua`,
  `unit_reverse_move.lua`), "Big ships colliding" (`GAP2-19` p2-8).
- Checks: `NavalChannelTests` (closest centers ≥ the hull sum, one ship backs out), turning-circle test per ship
  class, reverse test, push test (experimental through T1 blob); `--scene units8a:naval` screenshots.
- Risks: blueprint data changes shift every game (hash); the separation query must stay bounded (`Radius` ≤ 3 rule:
  capsules use length, not a bigger radius).

### E8 Aircraft flight (M, prio 1)
- Goal: bombers fly runs, fighters fight in passes, gunships hover and circle their target, air groups fly together.
- Must-haves: air movement modes from the blueprint (`AirRole` Fighter / Bomber / Gunship / Transport, or derived from
  categories): Bomber = approach on a line, drop when the impact prediction fits, fly on past, turn on its circle,
  come back (no orbit over the target); Fighter = intercept course with lead, overshoot and turn (minimum turn radius
  from speed and turn rate, BAR `unit_airunitsturnradius`); Gunship = slow hover at a standoff radius, circling while
  firing (Recoil HoverAir), the VTOL hover code reused; idle = patrol orbit as today; air groups in a loose formation at
  the slowest speed; altitude layers (fighters above bombers) so they do not merge into one dot; landing on pads and
  carriers stays in the transport area.
- Owns: `Systems/MovementSystem.cs` air part (move to `MovementSystem.Air.cs`), `Systems/IdleAirEngage.cs`,
  `Combat/WeaponSystem.cs` `UpdateBomb` release rule. Shared: `Data/UnitBlueprint.cs` (one field).
- Depends on: nothing (other files than E5-E7; can run beside E5). Research: INDEX "Aircraft movement" (Recoil
  `HoverAirMoveType.cpp`, `StrafeAirMoveType.cpp`; BAR `unit_airunitsturnradius.lua`).
- Checks: tests: a bomber makes ≥ 2 separate passes on a structure and hits; a gunship stays within its standoff
  ring for 20 s; two fighter groups exchange passes; duels (`Rts.Bench -- duel`) for bombers and gunships within the
  balance band of track U; `--scene fa:air` and `transport` screenshots.
- Risks: air balance moves (duel numbers, AI air use: tell track A); air units are the most visible movement: judge by
  screenshots in sequence.

### E9 Generator: competitive layouts and erosion (M, prio 2; takes track V's V12)
- Goal: generated maps that play like good hand-made SupCom maps: mirror or rotational symmetry chosen for the team
  layout, plateaus with ramps, chokepoints by design, expansion sites, reclaim fields, naval lanes, eroded relief.
- Must-haves: symmetry modes (point, axis mirror, diagonal mirror, N-fold rotation) with team-aware start placement
  (2v2 sides, 3v3 / 4v4 lines); a layout stage that places start zones, expansion sites (mass clusters + a flat build
  pad), 1-3 lanes between bases with designed chokes and ramps, before the noise relief; reclaim fields (rock fields,
  pre-placed wreck fields of faction-neutral wreck props) with a mass budget per start; V12 erosion (deterministic
  droplet + thermal pass with `DetRandom`, ≤ 1.5 s on 1025², a flow mask for track V's strata through the map data);
  a generator version number written in map files and saves (old version kept as a code path only if E13 has not
  landed; with E13 saves embed the terrain).
- Owns: `src/Rts.Sim/Map/MapBuilder*.cs`, `MapSymmetry.cs`, `MapErosion.cs` (new), `MapLayout.cs` (new), `MapProps.cs`.
- Depends on: E13's terrain embedding (else every old save of a generated map is refused), E10's scorer to judge
  the result (can be built together). Research: INDEX "Terrain, map files" (`GAP2-31` p9-11 chokepoints; BAR
  `game/mapgenerator/`).
- Checks: `MapGeneratorTests`, `MapScaleTests` (symmetry and fairness per mode), E10's score per preset not lower
  than today's, `mapexport --scan` pass rate not lower; golden terrain hash updated on purpose; 6 screenshots
  (one per preset + one mirror 2v2) from the strategic zoom.
- Risks: every generated map changes (golden hashes, map pack, AI tests on fixed seeds: track A7); AI behaviour on new
  layouts (track A).
- **Plan:** wave 20, after the whole of E10 (wave 19); E9 ends by regenerating the pack and re-scoring it with E10's
  scorer, and A9 runs after it.

### E10 Map scoring, metadata and the pack (M, prio 2)
- Goal: every map has a fairness score with its reasons, carries markers the AI and the HUD can use, and the pack
  rebuilds byte-equal.
- Must-haves: `MapScore` (sim, pure): per start the ground distance to each enemy, to the nearest 4 / 8 mass, to
  expansions, choke count and narrowest width on the main lanes (region graph cut), reclaim mass within 60, naval
  access; a score and the worst imbalance; `mapexport --score` prints it, `--scan` ranks seeds by it and refuses
  maps above a threshold. Map file v2 (new decode branch): a metadata block with expansion sites, chokepoints, lanes,
  start zones, naval areas, generator version and score (read by `AiPerception` / `AiPlacement` through track A, by
  the HUD map panel through track I). Find and fix why the pack no longer regenerates byte-equal (11a-1 note);
  regenerate the pack with metadata and biomes per map; a user maps folder in release mode; resume a broken map
  download; a size cap for `downloaded_maps`.
- Owns: `Map/MapScore.cs` (new), `Map/MapFile.cs` (v2), `Map/MapLibrary.cs`, `tools/Rts.Bench/MapExport.cs`,
  `data/maps`, `tools/maps/pack.txt`; `Rts.Net/Session/*Maps.cs` (resume).
- Depends on: E9 for the new layouts (scorer can land first and score today's maps). Research: INDEX "AI map
  knowledge" (`GAP2-31` p3-9 regions and chokepoints; BARb `map/GridAnalyzer.cpp`, `resource/MetalData.cpp`),
  Recoil `ResourceMapAnalyzer.cpp`.
- Checks: `MapFileTests` (v1 files still load, v2 round trip bit-exact), a pack test that a fresh export equals the
  committed bytes, score tests on hand-built unfair maps; `MapTransferTests` resume case.
- Risks: pack hashes change (saves on old pack files refused unless E13 embeds terrain for them too).

### E11 Host migration and the reconnect leftovers (M, prio 2)
- Goal: the host can leave or crash and the game goes on for everybody else on the LAN.
- Must-haves: a successor order known to all peers (lowest live turn-player id); on host loss every client connects
  to the successor (address list sent at Go), the successor collects each peer's highest held turn and re-sends what
  each lacks (turns are already held on every peer), takes over delay / speed / pause / votes / saves / joiners;
  the old host may rejoin as a turn player (today it cannot); the LAN beacon lists dropped names; a second joiner is
  queued with a visible state; chat lines during catch-up are shown after it; "Reconnect" not offered after a
  deliberate game close; load lobby shows map panel and options read-only. Tests: host killed at tick T in a 4-peer
  loopback game → identical hashes after; MP save on a map file, save while a peer resigned, MP autosave.
- Owns: `src/Rts.Net/**`, `Menus/Net*.cs`, `Menus/Lobby*.cs`, `tools/Rts.Bench/MpSelfTest*.cs` (`hostdrop=TICK`).
- Depends on: nothing (E12 in parallel touches other files). Research: INDEX "Lockstep turns" (`Mieschke` p2-7,
  `Frontier` slides 41-45), "Reconnect, hot join" (`Mieschke` p6; Recoil `GameServer.cpp`).
- Checks: `Rts.Net.Tests` new `HostMigrationTests`; `Rts.Bench -- mp 4 900 256 1 0 hostdrop=300` exit 0 with the
  replays of every peer re-simulated; `--net-lost-demo` screenshot of the migration banner.
- Risks: protocol bump (old builds refused, as today); races in the session gate (the most complex net code).

### E12 Desync tooling, cross-OS proof, 8-player soak (S, prio 1)
- Goal: a desync names the system and the first differing field; Linux ↔ Windows games are proven in sync; 8 humans
  + observers run an hour on the LAN without a stall.
- Must-haves: per-system sub-hashes (units, projectiles, economy, intel, paths, AI, props) in the Hash message on
  mismatch; on a desync both sides dump the state at the next 10-tick boundary and `Rts.Bench -- desync a b` prints
  the first differing field paths (the reflection walk of DEV_GUIDE "Sim pitfalls", made a tool); `Vector2/3` dot /
  length written out like `DMath.Lerp` (or proven equal on x64 and ARM64) and a grep test; a Windows run of
  `CrossOsDeterminismTests` + `Rts.Bench -- replay` on a Linux-made replay from the packaged win-x64 build (owner
  question 2); `mp 8 36000 1024 0 0 obs=4` soak with input-delay, stall and bandwidth stats printed (KB/s per peer).
- Owns: `Rts.Net/Lockstep/*` hash parts, `tools/Rts.Bench/DesyncDiff.cs` (new), `Core/DMath*.cs` (vector helpers),
  `tests/Rts.Sim.Tests/CrossOsDeterminismTests.cs`.
- Depends on: nothing. Research: INDEX "Determinism, floats, desync hunting" (`Frontier` slides 24-39,
  `AoE-1500-archers` p6-7 and p16-17; Recoil `System/Sync/SyncDebugger`, `DumpState.cpp`, streflop README).
- Checks: a test that injects a one-field change in one peer and expects the tool to name that field; the Windows run
  recorded in DEV_GUIDE; soak numbers in DEV_GUIDE "Multiplayer checks".
- Risks: `Vector2` rewrite changes nothing if done right (golden hashes must not move); the Windows run needs a
  machine the agents cannot reach.
- **Done 2026-11-25 (a374adf)**, report HISTORY "Wave 14". Follow-ups: ~~the run on a real Windows PC~~ (parked by the
  owner 2026-11-25, WORKFLOW "Owner decisions"; the DEV_GUIDE "Multiplayer checks" block stays for later), ARM64 and macOS runs, one hour on a real 8-PC LAN, an `mp` mode
  paced at game speed (today's soak is unpaced, so its waits measure CPU contention, not LAN stalls).

### E13 Saves and replays: durable saves, instant seek (M, prio 2; the terrain part prio 1)
- Goal: a save never dies because the generator changed; the replay viewer seeks back instantly with no hitch and
  plays fast; a migrated load says what changed.
- Must-haves: saves (and MP saves) of generated maps embed the terrain as map-file bytes (`MapFile` encoding,
  quantized as stored; ~0.7 MB on 1024 before E2's savings) and load it instead of regenerating; replays keep the
  settings (they are build-bound anyway). Replay viewer: a shadow `ReplayPlayer` on a worker runs ahead and stores
  compressed checkpoints every 100 ticks (memory budget, e.g. 256 MB, oldest thinned), so the view thread never
  captures; backward seek = nearest checkpoint + ≤ 99 ticks; speeds up to 64× (`ReplayPlayer` steps unthrottled as
  far as the sim allows, the HUD shows the real rate). The migration report shown on load (a message box listing
  renames, dropped / defaulted fields, clamps: client part small, track I styles it). A `SaveRenames`-like
  blueprint rename table so a renamed blueprint id migrates instead of refusing the save. Save sizes at 2048
  measured after E2.
- Not done: a typed `BlueprintId` (the central index table + name test hold, and the wrapper would touch 34 fields in
  ten areas); saves made before 11a-2 (state format 1: dev saves only); replays across builds (stay strict).
- Owns: `src/Rts.Sim/Persistence/*`, `src/Rts.Client/Persistence/*`, `Menus/ReplayScreen.cs`, `Menus/MessageBox.cs` use.
- Depends on: nothing; must land before E9 / V12 (generator changes). Research: INDEX "Replays, saves" (Recoil
  `System/LoadSave/`, `Frontier` slide 8).
- Checks: a test that changes the generator seed mapping (or a fake generator version) and still loads an old save;
  `PersistenceTests`, `SaveMigrationTests`, `ReplayTests`; seek test: 10 random backward seeks on a 40-min replay,
  each ≤ 0.3 s and the same hash as a straight run; `savebench` sizes before / after.
- Risks: save size +0.7 MB per generated-map save (less after E2); memory of the checkpoint ring.
- **Plan:** E13 owns the migration report on load (I8 only restyles it).

### E14 Docs and shared-file health (M, prio 2)
- Goal: the engine area docs read as systems, not waves; no undocumented file; fewer merge conflicts on the hot files.
- Must-haves: rewrite pathing.md, map.md, multiplayer.md, persistence.md, core.md and tools.md by system ("Clearance
  grids", "Region graphs", "Goal fields", "Movement step", ...; history moves to HISTORY), keeping every named file
  and identifier the gate checks; describe the 55 files in `architecture/index/undocumented.txt` in their area docs
  (the list goes to zero; other tracks' areas included, docs only); split the hot shared files where one agent's
  change conflicts with another's: `SnapshotWriter` / `SimSnapshot` into partial files per area (19 commits each),
  `GameApp.cs` (47) and `GameSession.cs` (32) into partials per screen or service, with a short rule in DEV_GUIDE
  "where a new snapshot field / screen goes"; read the structural LESSONS entries (`grep -n "^\*\* " LESSONS.org`,
  not read by this audit) and turn the recurring ones into DEV_GUIDE pitfalls or arch checks.
- Owns: `docs/architecture/*.md` of the engine areas, `undocumented.txt`, the split files (pure moves). Shared:
  `GameApp.cs`, `GameSession.cs`, `SnapshotWriter.cs`, `SimSnapshot.cs` (moves only, one commit each).
- Depends on: run it in a quiet window (no other module open on the split files). Research: none.
- Checks: `python3 -I tools/arch/arch.py check` green with an empty undocumented list; all suites green; golden
  hashes unchanged (moves only).
- Risks: merge conflicts if anything else is open on the split files: schedule it between waves.
- **Plan:** the first module of wave 13, with nothing else open on the split files (before A1 and V1 start).

### E15 Release packaging and crash reports (S, prio 3)
- Goal: a player (the owner) can hand a broken game to an agent in one step.
- Must-haves: on a crash, a desync or a menu click "Report a problem", write a zip next to `crash.log` with the log, the
  last replay (or the current game's replay so far), settings, the build id and OS; `--report FILE` in the bench
  re-runs the replay headless and prints where it diverged or crashed; the package script runs a headless smoke test
  of the packaged build (`--version`, a 300-tick headless game) before it reports success.
- Owns: `tools/package/*`, `Rts.Client/CrashReport*.cs` (new), one menu entry (track I places it).
- Depends on: E12's desync dump (for desync bundles). Research: none.
- Checks: a test writes and reads a bundle; the package smoke test runs in `package.sh linux`.
- Risks: none for the sim.

### E16 81 km maps in the sim (M, prio 1)
- **Plan:** added on 2026-11-16 after the owner's answer: 4096 maps are a full size of the game.
- Goal: an 8-player game on a 4096 map (81 km, SupCom's largest) sets up, plays at 10 ticks per second with 16k
  units, saves, loads, replays and runs on the LAN.
- Must-haves: whatever E1's 4096 table still shows after E2, E3 and E4, fixed. Expected from the scale table of
  section 1: goal fields (a Dijkstra over about 80k regions per new goal: a second level of the hierarchy, or builds
  sliced over ticks inside E2's cell budget, deterministic); intel grids (4.2 MB per team: bands updated on the
  staggered schedule, compact storage of never-seen areas); about 173k props (fire, reclaim and wreck scans by
  chunk); saves (the terrain E13 embeds is 11-14 MB at this size: pack maps stored by content hash, generated maps
  as bytes, capture off the sim thread); setup with a progress report per stage, parallel where the stages allow;
  the AI's perception and threat maps at a reduced resolution (track A's budget, A9); LAN transfer of a 14 MB map
  file with progress; the `mp` self-test and one AI soak at 4096; one 81 km map in the pack; the bench loads `scale
  4096 8 2000` and `ai 40 4096 42 hard 0 8` added to A5's set; `--map 4096` in CLAUDE.md.
- Owns: `src/Rts.Sim/Pathfinding/*` (goal fields), `Map/` (progress, limits), `Intel/` (storage), `GameSetup`; shared:
  `Persistence/` (terrain by content hash, small), `tools/maps/pack.txt`.
- Depends on: E1, E2, E3, E4, E13; not beside E10 on the map files. Research: INDEX "Path search on a big grid"
  (`Jansen-Buro` p1-3, `GAP1-17` p2-10), "Performance at scale" (`GAP3-34` p3-8).
- Checks (provisional numbers: fixed from E1's measured table before the start): sim state ≤ 700 MB at 4096 with 8
  armies; 16k units: tick avg ≤ 15 ms, p99 ≤ 40 ms; no tick above 100 ms from a path or graph build; setup ≤ 30 s;
  save capture ≤ 0.3 s on the sim thread; a path across the whole map found inside the budget (test); `mp` at 4096
  in sync; sim and client together (V14's numbers) inside 8 GB.
- Risks: memory beside the client on a 16 GB machine (one table in DEV_GUIDE with both sides); long setups in the
  test suites (4096 cases run in the nightly tier only).

**Plan:** waves (ROADMAP2 section 6): E14 wave 13; E13, E12, E1 wave 14; E2 wave 15; E8 wave 16; E5 wave 17; E6, E3,
E4 wave 18; E7, E10, E16 wave 19; E9 wave 20; E11, E15 wave 21.

**Order inside the track.** E13's terrain embedding first (it unblocks E9 / V12 and costs little), with E1 and E12 in
parallel (other files). Then E2 (needs E1's probe), then E4 and E3 (E3 after E2; E4 beside E3, different files). Movement:
E5 → E6 → E7 in that order (same files); E8 can run beside E5 (air part split into its own file first). Maps: E10's
scorer, then E9, then E10's pack and metadata. E11 any time (only `Rts.Net`). E14 between waves; E15 last.
Parallel pairs that do not collide: E1 ∥ E12 ∥ E13; E3 ∥ E4; E5 ∥ E8 ∥ E11; E9 ∥ E7. A 4096 probe (E1 run at 4096)
after E2 + E4 and track V's streamed terrain; plan more 4096 work only from those numbers.

**Needs from other tracks, homed here:** V12 eroded terrain → E9 (taken: it changes generator hashes and the pack, and
needs E13 first; V2 reads its mask). Fallen tree `FallTick` (V leftover) → E4. Full-speed late game (track M) → E3.
Wreck health and big wrecks blocking shots (M3) → paths: not blocked (row 24). U10 capsule separation and structure
collision → E7. Map metadata for the AI → E10 (track A consumes it in A9). Fixed-seed AI tests after movement changes →
track A's A7. Bench loads at 2048 / 16k units → track A's A5 adds them.

## 5. Leftovers of the first plan in this track
| Leftover (source line) | Still open? (evidence) | Module or "drop: why" |
|---|---|---|
| Region graph built mid-game costs ~14 ms on 1024 (ROADMAP 852, HISTORY 508) | open: graphs built lazily in `PathService.GraphFor` / `EnsureGraphs` (code) | E2 |
| Async nav build, first tick ~180 ms on 1024 (ROADMAP 649) | partly done: grids at load (5m); graphs still lazy (code) | E2 |
| Snapshot build ~0.3 ms avg (ROADMAP 852) | open at scale: every prop every tick (map.md) | E4 |
| Golden test and `replay` on Windows / ARM64; `Vector2/3` intrinsics unverified (ROADMAP 541, HISTORY 1306) | partly done in E12: vector maths written out, golden and replays in sync under Wine; a real Windows PC parked by the owner (2026-11-25), ARM64 and macOS open | E12 follow-up (below) |
| Old saves on generated maps cannot load after a generator change (ROADMAP 541, core.md) | open (docs) | E13 |
| Host migration; the host cannot be voted out (ROADMAP 550, multiplayer.md "Limits") | open (docs) | E11 |
| Observers joining a running game; late observer catch-up at normal speed (ROADMAP 550) | done in 12a-1 (`late=N`, runner speed 1000; multiplayer.md) | drop: done |
| Dedicated chat / join sounds (ROADMAP 550) | open | track I (**Plan:** I9) |
| (12a-1) beacon lacks dropped names; host cannot rejoin; second joiner waits; chat during catch-up hidden; Reconnect after a deliberate close (ROADMAP 468) | open (multiplayer.md "Limits") | E11 |
| Load lobby map panel / options look editable; GUI client into a load lobby, MP save on a map file, save while a peer resigned untested; MP autosave untested (ROADMAP 558, HISTORY 1410) | open (docs) | E11 |
| Saves of a map loaded from a path outside data/maps; user maps folder in release (ROADMAP 833) | open (docs) | E10 |
| Map editor (ROADMAP 833) | — | drop: owner cut |
| Resume a broken map download; `downloaded_maps` cache limit (ROADMAP 842) | open (multiplayer.md: "starts again from zero") | E10 |
| Biomes for the pack maps (ROADMAP 842) | open (all Temperate, map.md) | E10 |
| Lobby map browser with thumbnails (ROADMAP 842) | open | drop here: track I |
| Seek checkpoints cost a hitch every 60 s (ROADMAP 867) | open (persistence.md: checkpoints every 600 ticks on the sim thread) | E13 |
| Migration report shown nowhere; removed blueprint has no replacement mapping (ROADMAP 870, HISTORY 1621) | open (docs) | E13 |
| Typed `BlueprintId` instead of the central table (ROADMAP 870) | open | drop: the table + `EveryBlueprintIndexFieldIsRemapped` hold; 34 fields in ten areas for no player value |
| Pre-11a-2 saves keep the strict blueprint rule (ROADMAP 868) | open | drop: dev saves of before 2026-11-14 only |
| Replays bound to the exact build (ROADMAP 868) | by design (persistence.md contract) | drop: kept strict (owner question 4) |
| A fallen tree that ignites replays its fall (ROADMAP 825, V leftover) | open (`StateTick` = last flag change, map.md) | E4 |
| Pack files no longer regenerate byte-equal (HISTORY 1557) | open, cause unknown (docs) | E10 |
| One-lane channels: ships squeeze with overlapping hulls, nobody backs out (HISTORY 1557) | open (`NavalMotion.HeadOn` brakes only, code) | E7 |
| Fixed-seed AI tests break on movement changes (HISTORY 1557) | open | drop here: track A (A7) |
| Gunship VTOL hover (ROADMAP 795) | open (`IsVtol` = transports only, code) | E8 |
| NAT traversal / relay server (ROADMAP 884) | — | drop: owner cut (LAN only) |

## 6. Questions for the owner
1. **Map sizes.** Plan 2048 (40 km) as a full size now, and 4096 (81 km) only after the 2048 numbers and track V's
   streamed terrain show it fits in memory? Recommendation: yes; SupCom's 81 km maps were rare and slow, 40 km covers
   the big 8-player games.
2. **A Windows machine for the cross-OS proof.** Mixed Linux / Windows LAN games are only proven in sync if someone
   runs the packaged Windows build once (a golden test and one replay check, ~10 minutes, instructions written by
   E12). Is there a Windows PC (or a friend's) for that, once per wave that changes the sim? Recommendation: yes;
   without it, say in the release notes that mixed-OS LAN games are unverified. (Wine was ruled out by the old hard
   rule 8 on installs, lifted on 2026-11-18.)
3. **Unit count target.** Keep the cap at 16,384 units per game (8 armies × 2,000) and spend the effort on holding full
   speed there, rather than raising the cap? Recommendation: yes; SupCom's cap was lower and the client draws 4.8k
   units today.
4. **Replays across builds.** Replays stay playable only on the build that recorded them (saves already migrate).
   Recommendation: keep it strict; a converter would need an old copy of the sim per build.
5. **Movement feel changes the AI games.** E5-E8 change every game's outcome (hashes, fixed-seed AI tests). Accept a
   one-time re-baseline of the golden numbers per module? Recommendation: yes, each module says why in its commit.

**Plan:** question 1 was answered by the owner on 2026-11-16: 40 km and 81 km are both full sizes (V14, E16);
questions 3, 4 and 5 are decided under the owner's rule (ROADMAP2 section 13, item 9, and section 4, principle 7);
question 2 is owner question 4 of ROADMAP2 section 14
(answered on 2026-11-16: the defaults stand).
