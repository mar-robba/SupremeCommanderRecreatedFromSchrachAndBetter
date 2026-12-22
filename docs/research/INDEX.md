# Technical documentation index — for agents

The project's **technical documentation** is the outside knowledge collected for it: the 35 papers and book chapters in
`papers/` and the source code of BAR (Beyond All Reason) and its Recoil engine on the owner's disk. This page is the way in
for an AI agent or the orchestrator that is about to design or build **something new**: it says, per topic, which pages to
read and which files to open, so nothing has to be searched from scratch. (The documentation of *our* code is a different
thing: [ARCHITECTURE.md](../ARCHITECTURE.md).)

| File | What it gives |
|---|---|
| this page | Topic → paper pages + BAR / Recoil files + our area doc. |
| [PAPERS_INDEX.md](PAPERS_INDEX.md) | Every PDF: authors, length, key terms, and each section with its PDF page. |
| [BAR_INDEX.md](BAR_INDEX.md) | Map of the BAR game (Lua) and Recoil engine (C++) folders and the files that matter, licences, grep recipes. |
| [README.md](README.md) | The paper catalogue for people: what each document is and why it matters here, links not downloaded. |
| [EXTERNAL.md](EXTERNAL.md) | Reference projects (BAR, Recoil, FAF, OpenRA), tools and skills, with verdicts. |

## How to use it

1. Find your topic in the table below (the topics follow our areas in ARCHITECTURE "Areas").
2. **Papers**: read only the pages named, from `docs/research/`:
   `pdftotext -f FIRST -l LAST -layout papers/FILE.pdf -` (a page is about 600 tokens). PAPERS_INDEX has the rest of each
   paper's outline when the named pages are not enough.
3. **Code**: open the BAR / Recoil files named (paths: `game/` = `/run/media/marco/RTSe3D/docs2RTS/BAR/Beyond-All-Reason/`,
   `engine/` = `/run/media/marco/RTSe3D/docs2RTS/BAR/RecoilEngine/`). Read and re-implement; **never paste GPL code or copy any
   asset** (BAR_INDEX "Before you open anything").
4. Say in the brief or the report which sources you used, what you took (an idea, a number, a structure) and where our design
   differs. Nothing here is binding: the owner's decisions (WORKFLOW) and our contracts (ARCHITECTURE) win.
5. Found a page wrong, a better file, a new paper? Fix the line here, in PAPERS_INDEX or in BAR_INDEX.

Nothing here is required reading: it is there when a new design would profit from it (WORKFLOW "Lifecycle of a wave" step 1).
The papers were checked by their headings, not read in full (PAPERS_INDEX "How this was made").

## Topic → sources

Paper names are short. `GAPn-cc` = Game AI Pro *n* chapter *cc*, the file `papers/game-ai-pro/GameAIPro{,2,3}_Chapter<cc>_*.pdf`
(`GAP1-` files have no number: `GameAIPro_Chapter17_...`). The others, in `papers/`: `Emerson` =
`pathfinding-flow-field-tiles-emerson-2013.pdf` · `DHPA-Kring` = `pathfinding-dhpa-shpa-kring-2010.pdf` · `Jansen-Buro` =
`pathfinding-hpa-enhancements-jansen-buro-2007.pdf` · `Treuille` = `crowds-continuum-crowds-treuille-2006.pdf` ·
`ORCA-vandenberg` = `collision-avoidance-orca-vandenberg-2011.pdf` · `AoE-1500-archers` =
`network-lockstep-aoe-1500-archers-2001.pdf` · `Mieschke` = `network-deterministic-lockstep-mieschke.pdf` · `Frontier` =
`determinism-cross-platform-frontier-gdc2024.pdf` (slides) · `Churchill` = `rts-combat-model-based-heuristic-search-churchill-2017.pdf`
· `Clark` = `rts-combat-fast-random-genetic-search-clark-2017.pdf` · `CDLOD-Strugar` = `rendering-cdlod-terrain-strugar-2010.pdf`.
`p4-7` = PDF pages 4 to 7.

### Movement and pathing ([pathing](../architecture/pathing.md), [orders](../architecture/orders.md), [naval](../architecture/naval.md))

| Topic | Papers (pages) | BAR / Recoil | Ours |
|---|---|---|---|
| Path search on a big grid, hierarchy | `GAP1-18` p1-5 (grid vs graph vs navmesh); `Jansen-Buro` HPA* p1-3; `GAP1-17` p2-10 (optimisations, bad ideas); `GAP2-14` JPS+ p2-12; `GAP3-22` goal bounding p3-7 | `engine/rts/Sim/Path/QTPFS/PathSearch.cpp`, `PathManager.cpp` (`RequestPath`, `QueueSearch`, `ExecuteQueuedSearches`); `engine/rts/Sim/Path/HAPFS/PathEstimator.cpp` | `PathService`, `NavGrid` |
| Paths when buildings appear or die | `DHPA-Kring` p2-5; `Emerson` p7-8 (dynamic environments, cost stamps) | QTPFS `PathManager::TerrainChange`, `UpdateNodeLayer`, `LoadRepairPath` | region graph updates |
| Flow fields, goal fields, many units to one goal | `Emerson` p2-7 (cost, integration, flow fields; the integrator), p9 (steering on flow fields, island fields); `GAP3-23` p3-6 (canonical Dijkstra); `Treuille` p3-6 | HAPFS `PathFlowMap.cpp`; QTPFS path sharing (`AddToPathShares`) | cached region goal fields |
| Crowd collision avoidance, separation | `GAP3-19` RVO/ORCA p2-12 (read first); `ORCA-vandenberg` p4-12; `GAP2-19` anticipatory p2-8; `GAP2-18` context steering p4-7 | `engine/rts/Sim/MoveTypes/GroundMoveType.cpp` `UpdateObstacleAvoidance`, `HandleUnitCollisions`, `HandleStaticObjectCollision`, `HandleFeatureCollisions` | `MovementSystem` priority push |
| Traffic jams, crowd density | `GAP2-17` congestion maps p3-6; `Treuille` p5-6 (density, unit cost) | HAPFS `PathHeatMap.cpp` | |
| Formations, group moves | `GAP2-20` p4-13 (pipeline, leader vs virtual entity, slots, formation following, group avoidance); `GAP1-21` p1-6 (turning-radius paths) | `game/luaui/Widgets/cmd_customformations2.lua` (drawn formation line); `engine/rts/Game/SelectedUnitsAI.cpp` `MakeFormationFrontOrder` | formation members splice a leader path |
| Turning, acceleration, slopes, reversing, skids | `GAP1-21` p1-5 | `GroundMoveType.cpp` `ChangeHeading`, `ChangeSpeed`, `OnSlope`, `WantReverse`, `UpdateSkid`; `game/gamedata/movedefs.lua` (move classes: slope, depth, crush); `game/luarules/gadgets/unit_reverse_move.lua` | slope classes, clearance |
| Aircraft movement | — | `engine/rts/Sim/MoveTypes/HoverAirMoveType.cpp` (gunships, VTOL), `StrafeAirMoveType.cpp` (fighters, bombers); `game/luarules/gadgets/unit_airunitsturnradius.lua` | `MovementSystem.Vtol.cs`, air orbiting |
| Big ships colliding | `GAP2-19` p2-8 (time to collision); `GAP1-21` | `GroundMoveType.cpp` collision handlers; ship classes in `movedefs.lua` | owner's notes (`docs2RTS/appunti.org`) |

### Simulation core, multiplayer, saves ([core](../architecture/core.md), [multiplayer](../architecture/multiplayer.md), [persistence](../architecture/persistence.md))

| Topic | Papers (pages) | BAR / Recoil | Ours |
|---|---|---|---|
| Lockstep turns, latency, speed control | `AoE-1500-archers` p3-8; `Mieschke` p2-7; `Frontier` slides 41-45 (latency, redundant retransmission, command buffer) | `engine/rts/Net/GameServer.cpp`, `NetCommands.cpp` | `src/Rts.Net/Lockstep/LockstepHooks.cs`, lobby |
| Reconnect, hot join | `Mieschke` p6 | `GameServer.cpp` (rejoin); `game/luaui/Widgets/gui_rejoinprogress.lua` | G37 (wave 12) |
| Determinism, floats, desync hunting | `Frontier` slides 24-39 (parallel schedule, random numbers, floating point, evaluation order, padding bytes, desync detector); `AoE-1500-archers` p6-7, p16-17 (checksums, sync logging) | `engine/rts/System/Sync/` (`SyncChecker`, `SyncDebugger`, `DumpState.cpp`, `FPUCheck`, `SyncedPrimitive.h`); `engine/rts/System/GlobalRNG.h`; `engine/rts/lib/streflop/README.txt` (why floats differ between machines) and `SMath.h`; `game/luarules/gadgets/dbg_synctest.lua` | `DMath`, `DetRandom`, `StateHash`, `GoldenStateHash` |
| Replays, saves | `AoE-1500-archers` p3 (send commands, not state); `Frontier` slide 8 | `engine/rts/System/LoadSave/`, `engine/rts/Sim/Ecs/SaveLoadUtils` | save / load, replays |
| Performance at scale, threads, LOD of work | `GAP3-34` p3-8; `GAP1-14` LOD trader p4-14; `GAP1-17` | `engine/coding-agents/ENGINE_PERFORMANCE.md`; `engine/rts/System/Threading/ThreadPool.cpp`; `engine/rts/Sim/Misc/QuadField.cpp` (spatial index); `engine/doc/site/content/development/profiling-with-tracy.md` | `Par.For`, `SpatialGrid`, `Rts.Bench` |

### Combat and units ([combat](../architecture/combat.md), [strategic](../architecture/strategic.md), [commander](../architecture/commander.md), [transport](../architecture/transport.md), [factions](../architecture/factions.md))

| Topic | Papers (pages) | BAR / Recoil | Ours |
|---|---|---|---|
| Weapons, aiming, projectiles, damage | — | `engine/rts/Sim/Weapons/Weapon.cpp`, `WeaponTarget`, `Cannon.cpp`, `MissileLauncher.cpp`, `BeamLaser`; `engine/rts/Sim/Projectiles/ProjectileHandler.cpp`; `engine/doc/site/content/docs/weapondefs.md`; `game/weapons/`, `game/gamedata/armordefs.lua` | Targeting, Weapon, Projectile, Damage systems |
| Shields, nukes, anti-missiles, stockpiles | — | `engine/rts/Sim/Weapons/PlasmaRepulser.cpp`, `StarburstLauncher.cpp`, `engine/rts/Sim/Misc/InterceptHandler.cpp`; gadgets `unit_shield_behaviour`, `unit_interceptors`, `unit_stockpile_limit` | `StrategicSystem` |
| EMP and stun | — | gadgets `unit_paralyze_damage_limit`, `unit_paralyze_damage_multiplier`, `unit_stun_control`; `modrules.lua` `paralyze` | `EmpStun` |
| Commander weapon, evolution, carriers, transports | — | gadgets `unit_dgun_behaviour`, `unit_evolution`, `unit_carrier_spawner`; `game/modules/transport/`; `modrules.lua` `transportability` | Overcharge, enhancements, `TransportSystem` |
| Unit stats, roles, balance | `GAP3-25` p3-6 (Lanchester models, strength values) | `game/units/` (971 defs), `game/unitbasedefs/`, `game/gamedata/alldefs_post.lua`; FAF unit database (EXTERNAL) | blueprints, `Rts.Bench -- duel` |
| Unit deaths (sinking, crashing) | — | gadgets `unit_sinking_ship`, `unit_crashing_aircraft`, `unit_death_animations` | death sequences (9b) |

### Economy, intel, map, game rules ([economy](../architecture/economy.md), [intel](../architecture/intel.md), [map](../architecture/map.md), [game-options](../architecture/game-options.md))

| Topic | Papers (pages) | BAR / Recoil | Ours |
|---|---|---|---|
| Build, repair, reclaim, capture, converters | — | `engine/rts/Sim/Units/CommandAI/BuilderCAI.cpp`, `FactoryCAI.cpp`, `engine/rts/Sim/Units/UnitTypes/Builder.cpp`, `Factory.cpp`; `game/gamedata/modrules.lua`; gadgets `game_energy_conversion`, `unit_capture_decay`, `game_quick_start` | `ConstructionSystem`, `FactorySystem` |
| Resources, metal spots | — | `engine/rts/Sim/Misc/ResourceHandler.cpp`, `ResourceMapAnalyzer.cpp`; `game/gamedata/resources.lua` | `EconomySystem` |
| Sight, radar, sonar, cloak | — | `engine/rts/Sim/Misc/LosHandler.cpp`, `LosMap.cpp`; gadget `unit_cloak`; `modrules.lua` `sensors` | `IntelSystem` |
| Terrain, map files, deformation, props | `GAP2-31` p9-11 (chokepoints, cul-de-sacs) | `engine/rts/Map/` (`ReadMap.cpp`, `Ground.cpp`, `BasicMapDamage`, `SMF/`); `engine/rts/Sim/Features/`; `game/gamedata/featuredefs.lua`; `game/mapgenerator/` | generator, map files, `PropSystem` |
| Game options, victory, teams | — | `game/modoptions.lua`; gadgets `game_end`, `game_team_resources`; `engine/rts/Sim/Misc/Team.cpp`, `AllyTeam` | `GameOptions`, `CleanupSystem` |
| Skirmish AI structure: managers, tasks, build orders, unit mix (the AI is back in the plan since 2026-11-16: ROADMAP2 track A, modules A8-A13) | `GAP2-30` p2-20, `GAP2-31` p5-22, `GAP3-25`, `GAP3-30`, `GAP3-28`, `GAP2-25`, `GAP1-09`, `GAP3-13`, `GAP1-12`, `GAP1-13`, `Churchill`, `Clark` | The C++ AI BAR ships, `engine/AI/Skirmish/BARb/src/circuit/` (BAR_INDEX "The skirmish AI"): `module/{Economy,Builder,Factory,Military}Manager.cpp`, `task/UnitTask.h`, `task/fighter/SquadTask.cpp`, `task/RetreatTask.cpp`; its tuning per difficulty in `game/luarules/configs/BARb/stable/` (`config/hard/*.json`, `script/hard/`); the simple Lua AI `game/luarules/gadgets/ai_simpleai.lua` | [ai](../architecture/ai.md) |
| AI map knowledge: threat and influence maps, expansions, build sites, safe paths | `GAP2-30` p2-20 (modular influence maps: propagation, base and working maps, safer spot, nearest battlefront); `GAP2-29` p4-10 (point-based influence); `GAP2-31` p3-9 (regions, path caching, chokepoints), p11-17 (influence, force estimates, borders) | BARb `map/ThreatMap.cpp` (layers per role, double-buffered on a worker thread), `map/InfluenceMap.cpp`, `unit/enemy/EnemyManager.cpp` (enemy groups by k-means), `resource/MetalData.cpp` (metal spot clusters and their graph), `terrain/TerrainManager.cpp` (`FindBuildSite`, factory lanes), `terrain/path/PathFinder.cpp` (threat-weighted A*), `map/GridAnalyzer.cpp` (map areas, from BWEM) | `AiPerception`, `AiPlacement`, `AiScouting` |

### Client ([rendering](../architecture/rendering.md), [input-ui](../architecture/input-ui.md), [client](../architecture/client.md), [audio](../architecture/audio.md))

| Topic | Papers (pages) | BAR / Recoil | Ours |
|---|---|---|---|
| Terrain LOD | `CDLOD-Strugar` p2-8 (LOD function, morph, quadtree selection), p9-13 (settings, memory, timings) | `engine/rts/Map/SMF/ROAM/`, `Basic/` | `--terrain-lod` |
| Drawing very many units and props; ground shaded once and reused | talks, links only: README.md "Drawing very large scenes"; free engine code: EXTERNAL.md section 6 | `engine/rts/Rendering/Common/ModelDrawerData.h`, `engine/rts/Rendering/Models/3DModelVAO.cpp`, `engine/cont/base/springcontent/shaders/GLSL/ModelVertProgGL4.glsl` | track R (plan) |
| Shadows, water, sky, grass, decals, effects | — | `engine/rts/Rendering/ShadowHandler.cpp`, `engine/rts/Rendering/Env/` (water kinds, `SunLighting`, `GrassDrawer`, `Decals/`); `engine/rts/Sim/Projectiles/ExplosionGenerator`; `game/effects/`; widgets `gfx_ssao`, `gfx_decals_gl4`, `map_grass_gl4` | renderer |
| Selection, orders input, command card, hotkeys | — | `engine/rts/Game/SelectedUnitsHandler.cpp`; widgets `gui_selectionbox`, `unit_smart_select`, `gui_ordermenu`, `cmd_bar_hotkeys`, `gui_show_orders`; `game/luaui/configs/keyboard_layouts.lua` | input, hotkeys |
| HUD: resources bar, build menu, tooltips, range rings, minimap, pings | — | widgets `gui_top_bar`, `gui_buildmenu`, `gui_gridmenu`, `gui_tooltip`, `gui_unit_stats`, `gui_attackrange_gl4`, `gui_sensor_ranges_*`, `gui_minimap`, `gui_mapmarks_fx`; `engine/rts/Game/InMapDraw*` | HUD, minimap, alerts |
| Voice and text notifications | — | widget `snd_notifications`; `game/gamedata/soundsVoice.lua` (sounds are not reusable) | voice announcer |
| Spectator camera, settings screen | — | widgets `camera_player_tv`, `gui_options` | settings, observers |
