# BAR and Recoil index — where things are in the reference code

Companion of [INDEX.md](INDEX.md) (start there: topic → sources). This is a map of the local copy of **BAR** (Beyond All
Reason, the game, Lua) and **Recoil** (its engine, C++, ex-Spring), so an agent goes straight to the few files that answer
"how does a mature RTS do X" instead of searching 5 GB. What the projects are and the verdict on them: [EXTERNAL.md](EXTERNAL.md).

## Before you open anything

- **Where.** `/run/media/marco/RTSe3D/docs2RTS/BAR/Beyond-All-Reason/` (game, commit e6a51022 of 2026-11-14) and
  `/run/media/marco/RTSe3D/docs2RTS/BAR/RecoilEngine/` (engine, commit 084d53c of 2026-11-13). Shallow clones, outside this repo:
  never commit them here. Below, `game/` and `engine/` stand for these two folders.
- **Licences.** Code is GPL v2 (the three AIs too, their `LICENSE`; `streflop` is LGPL, its `LGPL.txt`): read it, learn,
  re-implement the idea in our own code and words; **never paste it** without asking the owner. Models, textures, animations, sounds, music, icons and unit pictures are CC-BY-NC-ND or have their own
  `license_*.txt`: **never copy them** into this project. Details: EXTERNAL.md "Licences".
- **Reading.** Search with `grep -rn` limited to a folder named here; skip `sounds/`, `music/`, `objects3d/`, `unitpics/`,
  `unittextures/`, `anims/` (assets, 4+ GB). Git on these clones needs `git -c safe.directory=<path>` (FUSE disk owned by root).
- **Differences that matter.** BAR is Total Annihilation-style (metal and energy, wreck reclaim, a commander with a "D-gun"
  manual weapon). The engine sim runs at 30 frames per second (`GAME_SPEED = 30` in `engine/rts/Sim/Misc/GlobalConstants.h`),
  ours at 10 ticks per second: per-frame numbers in the engine are not per-tick numbers here. Distances are `elmo`s
  (`SQUARE_SIZE = 8` elmos per heightmap square); a unit def's `speed` is elmos per second (`UnitDef.cpp`). Determinism uses
  `streflop` (software float maths, `engine/rts/lib/streflop`) and synced-variable checks; ours uses `DMath` and `StateHash`
  ([core](../architecture/core.md)).
- **Sub-projects (git submodules).** Fetched on 2026-11-15, shallow, at the commits the two parents pin (so they match the
  game and engine above): `engine/AI/Skirmish/BARb` (the C++ skirmish AI BAR ships, f4a6ca3 of 2026-08-31),
  `engine/AI/Skirmish/CampaignAI` (f837370 of 2026-11-12), `engine/AI/Skirmish/CircuitAI` (e51ba92 of 2026-06-04),
  `engine/rts/lib/streflop` (570f86f) and `game/recoil-lua-library` (1839974); about 35 MB in all. Left empty on purpose:
  the other `engine/rts/lib/` folders (tracy, entt, cereal, RmlUi, lunasvg, fastgltf, simdjson, nowide, fmt, mimalloc,
  sse2neon, monocypher, gflags: outside libraries, not BAR's work) and `engine/tools/` (pr-downloader, pyunitsync). One
  more, if ever needed: `git -c safe.directory='*' -C <parent> submodule update --init --depth 1 -- <path>`.

## The game (`game/`, Lua)

How it fits together: the engine reads **defs** (tables of numbers) at load; **gadgets** (`luarules/gadgets/`) are synced game
rules that run in the simulation on every machine; **widgets** (`luaui/Widgets/`) are unsynced UI that only sees and orders.
That is the same split as our sim (`Rts.Sim`) and client (`Rts.Client`), and gadgets play the role of our sim systems.

| Folder / file | Holds | Compare with |
|---|---|---|
| `units/<Faction><Kind>/[T2/]<id>.lua` | One unit def per file (971). Factions `Arm*`, `Cor*`, `Legion/`, `Scavengers/`, `other/` (raptors, critters). Kinds: `Aircraft`, `Bots`, `Vehicles`, `Hovercraft`, `Ships`, `Seaplanes`, `Gantry` (T3 factories), `Buildings/{LandEconomy,LandFactories,LandDefenceOffence,LandUtil,Sea*}`. Fields: `health`, `metalcost`, `energycost`, `buildtime`, `speed`, `maxacc`, `maxdec`, `turnrate`, `maxslope`, `maxwaterdepth`, `movementclass`, `footprintx/z`, `sightdistance`, `collisionvolume*`, `corpse` + `featuredefs` (wreck → heap, reclaimable metal), `customparams`, weapons. Example: `units/ArmVehicles/armart.lua`. | `data/blueprints/units/*.json`, [factions](../architecture/factions.md) |
| `unitbasedefs/` | Shared base tables that unit defs start from. | blueprint defaults |
| `weapons/` | Weapon defs shared by several units (32 files). | weapons in blueprints, [combat](../architecture/combat.md) |
| `gamedata/movedefs.lua` | Move classes: tables `CRUSH`, `DEPTH`, `SLOPE`, depth modifiers, then `moveDatas` (one entry per class: footprint, max slope, max water depth, crush strength), `setMaxSlope`. | slope classes and clearance, [pathing](../architecture/pathing.md) |
| `gamedata/armordefs.lua` | Armour classes: which damage multiplier each unit category takes. | [combat](../architecture/combat.md) |
| `gamedata/modrules.lua` | Engine rules, one table each: `construction`, `reclaim`, `repair`, `resurrect`, `capture`, `sensors` / `los`, `movement`, `transportability`, `paralyze`, `experience`, `damage`, `guard`. | [economy](../architecture/economy.md), [combat](../architecture/combat.md) |
| `gamedata/alldefs_post.lua`, `unitdefs_post.lua`, `weapondefs_post.lua` | Post-processing of every def after load (balance passes, derived values). | blueprint loading in `Rts.Sim/Data/` |
| `gamedata/resources.lua`, `resource_types.lua`, `explosions_*.lua`, `featuredefs*.lua`, `icontypes.lua` | Resources, explosion defs, map features (trees, rocks, wrecks), strategic icons per unit. | [economy](../architecture/economy.md), [map](../architecture/map.md) props, strategic icons in [rendering](../architecture/rendering.md) |
| `modoptions.lua` | Every lobby game option (2,785 lines): victory, resources, sharing, unit limits... | [game-options](../architecture/game-options.md) |
| `luarules/gadgets/` (312) | Synced rules; the prefix says the kind: `unit_` (unit behaviour), `game_` (match rules), `cmd_` (commands), `gfx_` (synced effects), `map_`, `snd_`, `ai_`, `api_`, `dbg_`, `pve_` / `raptor_` / `scav_` (PvE modes). Notable ones below. | sim systems |
| `luarules/configs/` | Data for gadgets: `collisionvolumes.lua`, `map_biomes.lua`, `quick_start_build_defs.lua`, spawn tables. | |
| `luaui/Widgets/` (331) | UI widgets; prefixes `gui_` (panels), `cmd_` (order helpers), `unit_` (selection and automation), `camera_`, `gfx_` (screen effects), `map_`, `snd_`, `dbg_`. Notable ones below. | [input-ui](../architecture/input-ui.md), [client](../architecture/client.md) |
| `luaui/configs/` | `keyboard_layouts.lua`, `gridmenu_config.lua` / `gridmenu_layouts.lua`, `buildmenu_sorting.lua`, light configs. | hotkeys, build menu |
| `effects/` | Explosion / particle effect defs (CEG, 70 files). | effects in [rendering](../architecture/rendering.md) |
| `scripts/` | Unit animation scripts (COB / Lua): piece movement, aiming, firing points. | unit models and weapon muzzles |
| `common/` | Shared Lua helpers: `traversability_grid.lua`, `lib_startpoint_guesser.lua`, `wind_functions.lua`, `unitBlocking.lua`. | |
| `modules/` | Game modules: `transport/`, `commands.lua`, `customcommands.lua`, `custom_firestate_defs.lua`, `unit_idle_states.lua`. | [transport](../architecture/transport.md), [orders](../architecture/orders.md) |
| `singleplayer/` | Scenarios and missions. | (campaign cut by the owner) |
| `spec/` | Lua tests (`busted`): `builder_specs/`, `luarules/`, `luaui/`, `fixtures/`. | our test projects |
| `mapgenerator/`, `language/`, `doc/` | Map generator template, translations, a few dev docs. | |
| `recoil-lua-library/library/` | The whole `Spring.*` Lua API as typed stubs (Lua Language Server annotations, 63 files, 19k lines), generated from `engine/rts/Lua/*.cpp`: `generated/rts/Lua/LuaSyncedRead.cpp.lua` (what a gadget can read), `LuaSyncedCtrl.cpp.lua` (what it can change), `LuaUnsyncedRead` / `LuaUnsyncedCtrl` (widgets), `LuaHandle.cpp.lua` (call-ins such as `UnitCreated`), `LuaConstCMD.cpp.lua` (order ids), `Types.lua`. The quickest way to learn what a `Spring.X` call in a gadget or widget takes and returns. | |
| `luarules/configs/BARb/stable/` | BAR's own settings and scripts for the C++ AI, read instead of the AI's `data/` (see "The skirmish AI"). | [ai](../architecture/ai.md) `AiConfig` |

**Gadgets worth knowing** (each file's `desc` line says what it does): `unit_shield_behaviour` (overrides engine shields) ·
`unit_interceptors` (anti-nukes ignore missiles flying over) · `unit_stockpile_limit` (missile stockpiles) ·
`unit_carrier_spawner` (drone carriers, 2,354 lines) · `unit_dgun_behaviour` (commander's D-gun: ground-hugging, volumetric
damage) · `unit_evolution` (units that turn into other units) · `game_energy_conversion` (energy → metal converters) ·
`game_quick_start` (instant base from starting resources) · `game_end` (deaths and game over) · `game_team_resources` ·
`unit_cloak` · `unit_paralyze_damage_limit` / `unit_paralyze_damage_multiplier` / `unit_stun_control` (EMP) ·
`unit_capture_decay` · `unit_reactive_armor` · `unit_sinking_ship` / `unit_crashing_aircraft` / `unit_death_animations` (deaths) ·
`unit_collision_damage_behavior` · `unit_target_on_the_move` (priority attack target while moving) · `unit_areaattack` ·
`unit_reverse_move` · `unit_factory_quota` (factory queue mode) · `unit_air_plants` · `unit_airunitsturnradius` ·
`cmd_area_mex` (build extractors in an area) · `ai_simpleai` (simple Lua AI) · `dbg_synctest` (sync test spawning every unit
kind) · `gfx_reclaim_fx`, `gfx_tree_feller`, `gfx_watersplash`.

**Widgets worth knowing**: `cmd_customformations2` (draw a formation line, 1,648 lines) · `gui_minimap` · `gui_buildmenu`,
`gui_gridmenu` (build menus) · `gui_ordermenu` (command card) · `gui_top_bar` (resource bar) · `gui_ecostats` ·
`gui_tooltip` · `gui_unit_stats` · `gui_healthbars_gl4` · `gui_attackrange_gl4`, `gui_defenserange_gl4`,
`gui_sensor_ranges_*` (range rings) · `gui_selectionbox`, `unit_smart_select` (drag selection filters) · `unit_auto_group` ·
`gui_show_orders` · `gui_build_eta` · `gui_pregame_build` (queue buildings before the start) · `gui_reclaim_field_highlight`
· `gui_mapmarks_fx` (pings) · `snd_notifications` (voice and text notifications, 1,136 lines) · `camera_player_tv`
(automatic spectator camera) · `cmd_bar_hotkeys` · `gui_options` (settings screen) · `map_grass_gl4`, `gfx_decals_gl4`,
`gfx_ssao`, `gfx_volumetric_clouds` (rendering effects).

## The engine (`engine/`, C++)

Read first: `engine/AGENTS.md` (the engine's own guide for coding agents: layout, build, tests) and
`engine/coding-agents/ENGINE_PERFORMANCE.md` (scale target, sim / draw / update frames, profiler buckets, multi-threading).
Engine docs as Markdown: `engine/doc/site/content/` — `docs/weapondefs.md`, `docs/synced-commands.md`,
`docs/unsynced-commands.md`, `docs/guides/getting-started/{unit-types-basics,glossary,headless-and-dedicated,widgets-and-gadgets}.md`,
`docs/guides/yardmaps/` (building footprints), `docs/guides/select-command.md`, `development/profiling-with-tracy.md`.

| Folder | Files to start from (lines) | Holds | Compare with |
|---|---|---|---|
| `rts/Sim/Path/QTPFS/` | `PathManager.cpp` (2,042), `PathSearch.cpp` (2,752), `Node.cpp`, `NodeLayer.cpp`, `PathCache.cpp`, `PathThreads.h` | The default pathfinder: quad-tree of the map per move class, A* over quad nodes, threaded searches, shared paths for groups (`AddToPathShares`), partial / repair paths, `SmoothPath`, `TerrainChange` updates. Wiki: https://springrts.com/wiki/QTPFS | [pathing](../architecture/pathing.md) `PathService` |
| `rts/Sim/Path/HAPFS/` | `PathManager.cpp` (1,078), `PathEstimator.cpp`, `PathFinder.cpp`, `PathFlowMap.cpp`, `PathHeatMap.cpp`, `PathCache.cpp` | The older hierarchical pathfinder: estimator over blocks, then a fine search; flow map and heat map (crowd costs). | [pathing](../architecture/pathing.md) |
| `rts/Sim/MoveTypes/` | `GroundMoveType.cpp` (3,738), `MoveDefHandler.cpp`, `HoverAirMoveType.cpp` (gunships / VTOL), `StrafeAirMoveType.cpp` (fighters, bombers), `StaticMoveType.cpp`, `ScriptMoveType.cpp` | How units move. Ground: `FollowPath`, `SetNextWayPoint`, `UpdateObstacleAvoidance`, `ChangeHeading`, `ChangeSpeed`, `HandleUnitCollisions`, `HandleStaticObjectCollision`, `HandleFeatureCollisions`, `UpdateSkid`, `WantReverse`, `OnSlope`, `ReRequestPath`. | [pathing](../architecture/pathing.md) `MovementSystem`, `MovementSystem.Vtol.cs` |
| `rts/Sim/Units/CommandAI/` | `CommandAI.cpp` (1,885), `MobileCAI.cpp` (2,126), `BuilderCAI.cpp` (1,783), `FactoryCAI.cpp`, `AirCAI.cpp`, `CommandQueue`, `BuilderCaches` | Per-unit order queues: move / attack / patrol / guard / fight, builders (build, repair, reclaim, assist, capture), factory queues. | [orders](../architecture/orders.md), [economy](../architecture/economy.md) |
| `rts/Sim/Units/` | `Unit.cpp` (3,071), `UnitHandler.cpp`, `UnitDef.cpp`, `UnitTypes/{Builder,Factory,Building,ExtractorBuilding}.cpp`, `Scripts/` (COB virtual machine and Lua unit scripts) | Unit state, damage, experience, build progress, unit scripts (aim / fire callbacks). | `UnitStore`, [core](../architecture/core.md) |
| `rts/Sim/Weapons/` | `Weapon.cpp` (1,737), `WeaponDef.cpp`, `Cannon`, `MissileLauncher`, `StarburstLauncher` (vertical-launch missiles), `BeamLaser`, `LightningCannon`, `TorpedoLauncher`, `BombDropper`, `DGunWeapon`, `PlasmaRepulser` (shields), `WeaponTarget` | Aiming, target checks, firing, leading. | [combat](../architecture/combat.md), [strategic](../architecture/strategic.md) shields |
| `rts/Sim/Projectiles/` | `ProjectileHandler.cpp`, `Projectile`, `ExplosionGenerator`, `PieceProjectile` (flying debris) | Projectile flight and explosions. | [combat](../architecture/combat.md) |
| `rts/Sim/Misc/` | `QuadField.cpp` (spatial index), `LosHandler.cpp` + `LosMap.cpp` (sight and radar with terrain height), `CollisionHandler.cpp`, `CollisionVolume`, `InterceptHandler.cpp` (anti-missile / shield interception), `GroundBlockingObjectMap`, `BuildingMaskMap`, `Team.cpp`, `TeamHandler`, `AllyTeam`, `ResourceHandler`, `ResourceMapAnalyzer` (finds metal spots), `Wind`, `SmoothHeightMesh` (smoothed terrain for air units), `DamageArray` | Shared sim services. | `SpatialGrid` [core](../architecture/core.md), [intel](../architecture/intel.md), [economy](../architecture/economy.md) |
| `rts/Sim/Features/`, `rts/Sim/Ecs/` | `FeatureHandler` (wrecks, trees, rocks), entt-based components and their save/load | | [map](../architecture/map.md) props, [persistence](../architecture/persistence.md) |
| `rts/System/Sync/` | `SyncChecker.cpp`, `SyncDebugger.cpp`, `SyncedPrimitive.h`, `SyncedFloat3.h`, `FPUCheck.cpp`, `DumpState.cpp` (905: dumps the whole sim state to diff two machines after a desync) | Determinism tooling. | [core](../architecture/core.md) determinism, [multiplayer](../architecture/multiplayer.md) desync checks |
| `rts/System/` | `GlobalRNG.h` (synced random numbers), `Threading/ThreadPool.cpp`, `LoadSave/` (save games), `FastMath.h`, `float3.h` | | `DetRandom`, `Par.For`, [persistence](../architecture/persistence.md) |
| `rts/lib/streflop/` | `README.txt` (why floats differ between machines: x87 extended precision, compiler flags, `libm`; and the cure), `streflop.h`, `SMath.h` (the maths functions, re-implemented), `FPUSettings.h` (fixes the processor's rounding and precision), `libm/` (portable maths library), `softfloat/` (software floats), `Random.cpp` (Mersenne Twister) | Recoil's copy of the "standalone reproducible floating-point" library that keeps the sim identical on every machine. | `DMath`, [core](../architecture/core.md) determinism |
| `rts/Net/` | `GameServer.cpp` (3,185), `NetCommands.cpp`, `Protocol/`, `AutohostInterface` | The host that orders and relays the players' commands each frame, pause and speed votes, desync reports. | [multiplayer](../architecture/multiplayer.md) |
| `rts/Game/` | `Game.cpp` (2,262), `GameHelper.cpp` (area queries, explosions), `SelectedUnitsHandler.cpp`, `SelectedUnitsAI.cpp` (group orders: `MakeFormationFrontOrder` spreads a selection along a dragged front in columns; the group moves at its slowest member's speed), `TraceRay.cpp`, `InMapDraw*` (map pings and drawing), `Camera*` | The game loop, selection, line traces. | [client](../architecture/client.md), [input-ui](../architecture/input-ui.md), formations in [orders](../architecture/orders.md) |
| `rts/Map/` | `ReadMap.cpp`, `Ground.cpp` (height and slope queries), `MetalMap.cpp`, `BasicMapDamage` (craters deform the terrain), `SMF/` (map file format, `ROAM/` and `Basic/` terrain mesh drawers) | Heightmap, map files, terrain LOD. | [map](../architecture/map.md), [rendering](../architecture/rendering.md) terrain |
| `rts/Rendering/` | `ShadowHandler.cpp`, `Env/` (water kinds, sky, `SunLighting`, `GrassDrawer`, `Decals/GroundDecalHandler.cpp`, `Particles/`), `Units/`, `Models/`, `IconHandler`, `QTPFSPathDrawer` / `HAPFSPathDrawer` (debug draw of paths) | | [rendering](../architecture/rendering.md) |
| `rts/Lua/` | The Lua API the game calls (`Spring.*`): what a gadget or widget can read and order. | | |
| `rts/ExternalAI/`, `AI/Interfaces/C/`, `AI/Wrappers/`, `AI/Skirmish/NullAI`, `CppTestAI` | `EngineOutHandler.cpp` (590: engine events sent to every AI), `AICallback.cpp` (1,835: what an AI may ask and order), `AICheats.cpp`, `SkirmishAIWrapper.cpp` | The interface a skirmish AI plugs into: events in (unit created / idle / damaged, enemy seen...), orders and queries out, the AI seeing what its team sees; `NullAI` and `CppTestAI` are empty examples. The real AIs: next section. | [ai](../architecture/ai.md) |
| `test/` | Engine unit tests (C++). | |

## The skirmish AI (`engine/AI/Skirmish/BARb/`, C++ and AngelScript)

**BARb** ("BARbarIAn") is the AI a BAR player picks in the lobby: **Circuit AI** by rlcevg, branch `barbarian` of
https://github.com/rlcevg/CircuitAI. Our own code is in `src/Rts.Sim/AI/` ([ai](../architecture/ai.md)); the AI is back
in the plan since 2026-11-16 (ROADMAP2 track A, modules A8-A13), so this is the reference for those modules.

How it fits together:

- The engine loads it as a native library, one `CCircuitAI` per AI team (`src/circuit/CircuitAI.cpp`, 1,855 lines:
  `HandleEvent` turns every engine event into `UnitCreated`, `UnitIdle`, `UnitDamaged`, `EnemyEnterLOS`... and `Update`).
  It plays like a player: it sees what its team sees (AI option `cheating` gives it full sight) and gives orders.
- Four **managers** in `module/` (`CEconomyManager`, `CBuilderManager`, `CFactoryManager`, `CMilitaryManager`) are task
  modules: each unit belongs to one manager and holds one **task** (`task/UnitTask.h`: `IUnitTask` with `Start`, `Update`,
  `OnUnitIdle`, `OnUnitDamaged`, `OnUnitDestroyed`; types `IDLE`, `RETREAT`, `BUILDER`, `FACTORY`, `FIGHTER`...). A task
  moves its units through **actions** (`unit/action/`: move, travel, fight, D-gun, capture, rearm).
- The decisions that change between difficulty levels are **AngelScript** scripts (`script/`, the language is embedded in
  `src/lib/angelscript/`): each manager asks its script (`AiMakeTask`, `AiGetFactoryToBuild`, `AiIsSwitchTime`,
  `AiMakeDefence`, `AiUpdateEconomy`) and falls back to its C++ `DefaultMakeTask`. Numbers come from JSON files. **BAR keeps its
  own scripts and JSON in the game**, `game/luarules/configs/BARb/stable/` (option `game_config`, `ScriptManager.cpp` and
  `SetupManager::ReadConfig`), with four profiles `easy`, `medium`, `hard`, `hard_aggressive`; `doc/Profile.md` says how a
  profile's files override the defaults.
- Heavy work runs on worker threads (`scheduler/Scheduler.h`: `GameJob` on the game thread, `WorkJob` / `PathJob` on
  workers, `RunJobEvery`, `RunPriorityJob`). The threat map, the influence map and the enemy groups are **double-buffered**:
  `EnqueueUpdate` → `Update` on a worker → `Apply` + `SwapBuffers` on the game thread, so readers always see a whole map.
  Timing: engine at 30 frames per second, threat map every 10 frames (`THREAT_UPDATE_RATE`), script `Update` every 30 frames.
- AIs on the same team share a `CAllyTeam` (`unit/ally/AllyTeam.cpp`): metal spot claims, defence points, terrain areas,
  so two allied AIs do not build on the same spot (option `comm_merge` merges allied AIs whose commanders start close).

| Folder (`src/circuit/`) | Files to start from (lines) | Holds | Compare with |
|---|---|---|---|
| `module/` | `EconomyManager.cpp` (2,210), `BuilderManager.cpp` (1,730), `FactoryManager.cpp` (1,822), `MilitaryManager.cpp` (1,845), `TaskModule.cpp` | Economy: income and pull (`UpdateResourceIncome`, `GetMetalPull`, `IsEnoughEnergy`), what to build next (`UpdateMetalTasks`, `UpdateEnergyTasks`, `UpdateFactoryTasks`, `UpdateStorageTasks`, `PickNextFactory`), extractor upgrades. Builders: task lists and assignment (`AssignTask`, `CreateBuilderTask`, `GetBuildChain`, `GetRepairTask`, `GetReclaimFeatureTask`, `MakeCommTask`). Factories: which factory and tier (`GetFactoryToBuild`, `IsSwitchTime`, `NeedUpgrade`, `GetFacTierProbs`), which unit by role (`GetFacRoleDef`, `RequiredFireDef`), assist builders. Military: role mix against the enemy (`AddResponse`, `RoleProbability`), base defence (`MakeDefence`, `MakeBaseDefence`), scouting points, front and safe positions (`FillFrontPos`, `FillSafePos`), superweapons (`IsNeedBigGun`, `DiceBigGun`). | `AiEconomy*.cs`, `AiMilitary*.cs`, `AiBrain.cs` |
| `task/builder/` | `BuilderTask.cpp` (944), `MexTask`, `MexUpTask`, `EnergyTask`, `FactoryTask`, `DefenceTask`, `GeoTask`, `NanoTask` (assist turrets), `ReclaimTask`, `ResurrectTask`, `RepairTask`, `TerraformTask`, `BigGunTask`, `BuildChain` | One task per kind of construction: claim a site, walk there, build, hand over. `BuildChain` adds follow-up buildings (a defence next to a new extractor, radar next to energy). | `AiEconomy`, `AiPlacement.cs` |
| `task/fighter/` | `SquadTask.cpp` (488), `AttackTask` (430), `RaidTask` (453), `DefendTask` (412), `AntiHeavyTask` (503), `AntiAirTask` (470), `ArtilleryTask`, `BombTask`, `ScoutTask`, `SupportTask`, `RallyTask`, `GuardTask` | One task per army job; a squad gathers, picks a target on the threat map, moves along a threat-aware path, retreats. `task/RetreatTask.cpp` (432) brings damaged units home to repair. | `AiMilitary*.cs`, `AiScouting.cs` |
| `task/static/`, `task/common/` | `RecruitTask` (a factory's production), `SuperTask` (superweapon firing), repair / reclaim / patrol for static builders | | `AiStrategic.cs` |
| `map/` | `ThreatMap.cpp` (866), `InfluenceMap.cpp` (601), `MapManager.cpp` | Threat map: per enemy role, four layers (air, surface, amphibious, under water) plus cloak detectors and shields; `GetThreatAt`, `GetBuilderThreatAt`. Influence map: ally and enemy influence, their difference (`GetInfluenceAt`), for fronts and defence. | `AiPerception.cs` |
| `map/GridAnalyzer.cpp` (859) | | Map areas and "altitude" (distance from blocked ground), seas versus lakes: adapted from BWEM (Brood War map analyser, MIT licence); used by `terrain/TerrainData.cpp`. | `GAP2-31` chokepoints |
| `terrain/` | `TerrainManager.cpp` (2,167), `TerrainData.cpp` (1,148), `BlockingMap`, `BlockMask` / `BlockCircle` / `BlockRectangle` | Where to build: `FindBuildSite` with a blocking map and spacing per building class (`block_map.json`), "bus paths" (lanes kept free in front of factories, `AddBusPath`), reachability per move class (`CanReachAt`, `CanMobileReachAt`, areas and sectors in `TerrainData`). | `AiPlacement.cs`, [pathing](../architecture/pathing.md) regions |
| `terrain/path/` | `PathFinder.cpp` (950), `MicroPather.cpp` (1,319), `QueryPathSingle` / `QueryPathMulti` / `QueryPathWide`, `QueryCostMap`, `QueryLineMap` | The AI's own A* on a coarse grid (MicroPather), with the threat map in the cost (`minThreat`, `maxThreat`), run on worker threads; the engine's pathfinder still moves the units. | `PathService` |
| `resource/` | `MetalData.cpp` (761), `MetalManager.cpp`, `EnergyGrid.cpp` (739) | Metal spots grouped into clusters (`CHierarchCluster`), clusters linked by a triangulated graph (`TriangulateGraph`, `BuildClusterGraph`): which expansion is next. `EnergyGrid` is Zero-K's pylon network, of little use in BAR. | `AiEconomy` expansion |
| `unit/` | `CircuitDef.cpp` (845), `CircuitUnit.cpp` (672), `enemy/EnemyManager.cpp` (619), `enemy/EnemyUnit.cpp`, `ally/AllyTeam.cpp` | `CircuitDef`: the AI's view of a unit def, with roles (`BUILDER`, `SCOUT`, `RAIDER`, `RIOT`, `ASSAULT`, `SKIRM`, `ARTY`, `AA`, `AS`, `AH`, `BOMBER`, `SUPPORT`, `MINE`, `TRANS`, `AIR`, `SUB`, `STATIC`, `HEAVY`, `SUPER`, `COMM`) and attributes from `behaviour.json`. `EnemyManager`: last known enemies, their cost per role, enemy groups by k-means (`KMeansIteration`, `GetMaxGroupThreat`). | `AiRoster.cs`, faction roles in [factions](../architecture/factions.md) |
| `setup/` | `SetupManager.cpp` (749), `DefenceData.cpp` | Start position choice (`PickStartPos`, `CalcStartPos`, `CalcLanePos`), commander choice, config loading and overrides. | `AiBrain` start |
| `script/` | `InitScript.cpp` (1,032: what the scripts can call), `ScriptManager.cpp`, `*Script.cpp` (one per manager) | The bridge between C++ and AngelScript. | `AiConfig.cs` |
| `util/math/` | `KMeansCluster`, `HierarchCluster`, `ConvexHull`, `EncloseCircle`, `QuadField` (610), `Region`, `RayBox` | Small geometry and clustering helpers. | |
| `src/lib/` | `angelscript/`, `asbind20/`, `json/`, `kdtree/`, `lemon/` (graph library), `triangulate/` | Outside libraries bundled with the AI (about 200k of its 256k lines): skip. | |

**BAR's settings** (`game/luarules/configs/BARb/stable/`; read the `hard` profile first). `config/<profile>/` has JSON (with
comments) per part, and a `_leg` twin for the Legion faction: `behaviour.json` (1,870 lines: `quota` (how many scouts,
raiders, attackers), `retreat` (health range at which builders and fighters go home for repair), `defence`, and per unit
(298) its `role`, `limit`, `threat` multipliers against roles, `attribute`, `retreat`, `build_speed`), `factory.json` (per
factory its units and, for land, water and air maps, one weight per unit for each income tier, `income_tier` being metal
income thresholds; `select`: how the first factory is chosen from the map), `economy.json` (which energy plants and how many
as income grows, extractors and their upgrades `mex` / `mex_up`, `buildpower`, `assist`, `excess`), `build_chain.json`
(`porcupine`: which defences in which order around the base; `build_chain`: what follows a new energy plant, geothermal,
factory, extractor or radar, e.g. defences round a new extractor), `response.json` (per enemy role which own roles answer it,
with `vs`, `ratio` and `importance`), `commander.json` (per commander: `importance`, when to hide from threat, how many
factory assists), `block_map.json` (footprint and free space, `yard`, per building class). `script/<profile>/`: `init.as`
(which JSON parts the profile uses), `main.as` (`AiMain`, `AiUpdate`), `manager/{builder,economy,factory,military}.as` (the
`Ai*` hooks above), `misc/commander.as` (the opening build order per commander, `Opener::GetOpenInfo`); shared `common.as`,
`task.as` (task constructors), `unit.as` (role and attribute names). The AI's own copy of all this, with a `dev` profile:
`engine/AI/Skirmish/BARb/data/`; its lobby options (sight cheat, merging, disabled units): `data/AIOptions.lua`.

**The two siblings** (same code base, read BARb first):

- `engine/AI/Skirmish/CampaignAI/` — a fork of BARb for BAR's scripted missions (78 files differ). It adds orders from a
  mission's Lua gadgets through `game/luarules/gadgets/api_campaign_ai.lua` → `data/script/lua_msg.as` (switch the AI on and
  off, enable unit defs, take control of units, cap extractors) and build zones per map region (`src/circuit/terrain/GridRegion`,
  `BuilderManager::AddBuildZone`). The owner cut the campaign, so it matters only for "an AI driven by a scenario".
- `engine/AI/Skirmish/CircuitAI/` — branch `zk`, the same AI for Zero-K at an older stage (version 0.10.1, 288 files differ):
  no per-manager scripts, no `GridAnalyzer`, a single `util/Scheduler`. BARb has grown past it; read it only to see how the
  code base looked before.

## Grep recipes

- A unit by name or role: `grep -rln 'ARTILLERY\|artillery' game/units/ArmVehicles/` · all costs of one kind:
  `grep -rn 'metalcost' game/units/ArmVehicles/*.lua`.
- A def field, everywhere it is used by rules: `grep -rn 'customparams.paralyzemultiplier' game/luarules/`.
- What the engine does with a def field: `grep -rn 'maxslope\|maxSlope' engine/rts/Sim/MoveTypes/ engine/rts/Sim/Path/`.
- A gadget's purpose: `grep -m1 -n 'desc' game/luarules/gadgets/<file>.lua`.
- A `Spring.*` call's arguments: `grep -rn -B12 'function Spring.GiveOrderToUnit(' game/recoil-lua-library/library/` (the `---@param` lines come
  before the function; synced and unsynced versions are in different files).
- What BAR's AI does with a unit: `grep -rn -A8 '"armflash"' game/luarules/configs/BARb/stable/config/hard/` · a C++ AI
  method: `grep -rn 'CMilitaryManager::MakeDefence' engine/AI/Skirmish/BARb/src/circuit/` · who calls a script hook:
  `grep -rn 'AiMakeTask' engine/AI/Skirmish/BARb/src/circuit/script/`.
