# Rendering

Everything drawn in the 3D view: terrain, water and sky, units and their models, effects and particles, fog of war,
wrecks and nature props, shadows, LOD, death sequences, biomes, range rings.

**Contracts of this area**
- Renderers draw from snapshots, blueprints and the terrain only; none of this changes the sim.
- A signature takes `Colour` and `RectF`, never raylib's colour and rectangle: the callers do not name raylib for them. Which renderers still
  speak to the card through raylib, and the module that moves each to Vulkan: `tools/client/raylib_files.txt` (platform.md).
- raylib matrices are built with System.Numerics and transposed before `DrawMesh` (CLAUDE.md hard rule 5).
- **Where a unit stands comes from one table** (R3), `PoseTable` (`Rendering/Core/PoseTable.cs`, in `SnapshotInterpolator.Poses`): a `UnitRow` per
  sim slot for the previous and one for the current snapshot, written when a snapshot arrives, on a pool of the client's own (`ParPool`, never
  `Par`: that one is the sim's). A frame asks `At(slot, alpha)` / `PlaceAt` / `HeadingAt`, only for units of the current snapshot, and never mixes
  two `UnitView`s by itself. How a unit leans is in `PoseRules` (`Rendering/Core/PoseRules.cs`), in two halves: per tick and in the row (ground
  tilt, bank, flight pitch), and per frame for what is drawn (bob, waves). Also of the frame, not in the table: a near walker's stand on the
  ground, the Salem's lift and legs, recoil, warp-in, death. `UnitRow.Built` and `Damage` are drawn with the current row's value, not mixed.
- **The models on the card for Vulkan** (R4): `Rendering/Core/ModelMesh.cs` (levels, turret copied per pivot, skins, sphere) and `Rendering/Core/MeshPool.cs`; the poses of every tick: `Rendering/Core/UnitTable.cs`; who is in view: `Rendering/Core/UnitSelection.cs`; the draw: `Rendering/Core/UnitPass.cs`; the detail atlas and the surface classes: `Rendering/Core/UnitSkins.cs`; [gpu.md](gpu.md) "Units".
- **Icons and health ticks on Vulkan** (R6): `Rendering/Core/UnitMarks.cs`, `marks.vert` / `.frag`: one instance a unit from the poses on the card, a list of slots sent once a tick, drawn
  inside the interface's pass at its place in the order (`VulkanDraw2D.Insert`). The list names only units of the current snapshot and its last-seen structures. gl keeps `IconRenderer`.
  Bars near the camera (`UnitMarks.Bars.cs`): one instance a bar or row of rank marks, the dark edge and the empty part made in the pixel; who has which follows `HealthBars.Candidates`, written
  again when the tick, the selection, the zoom band or the option changes. In 2D calls the option "always" cost 1.4 to 1.6 ms a frame with 16,000 units (camera 90 and 130, load average 6); on the
  card the same stage takes about 0.2 ms, measured only on a much busier machine (load average 44), so an upper bound and no factor between the two.
  Dots of the minimap and radar contacts (`UnitMarks.Dots.cs`): the dots are the list of the icons drawn again at `map corner + place x pixels a map unit`, once a turn: structures and mobile
  units, with the shapes of teams their fills, then the selected, so what must be found lies on top; nothing more is sent. The contacts are rows after the last-seen structures, sent once a tick;
  the card moves them along their velocity.
  Dots of wrecks (`UnitMarks.Wrecks.cs`), under the icons: one for every wreck in `WreckRows`, also a sunk one, since its mass is still there; listed when `WreckRows.Changes` moves, sent only when the
  list is another. A wreck that is gone is not in `WreckRows.Changed`: ask `IsHeld`. `Minimap.Draw` and `FogRenderer.DrawBlips` keep the 2D calls for gl (`GameContext.Marks` is null there).
- **What a frame looks for among all units is found once per tick** (R3): `UnitLists` (`Rendering/Core/UnitLists.cs`, in `PoseTable.Lists`), one
  `UnitList` per question (burning, builders, wakes, the four icon layers, ...), as sim slots in slot order; `snapshot.At(slot)` gives the view.
  A list knows only what the tick decides: in view, selected, submerged, whose units they are stay with the reader. No new loop over
  `SimSnapshot.Units` in the frame path: a new question is a new list, with its old condition in `UnitListsTests`.
  `UnitLoopsTests` counts the loops that stay, each file with its reason (the card's instances, the minimap, once per tick, on a click).
  "Is this unit selected?" and "these or those, nobody twice" are a `SlotSet` (same file): one bit per slot of the units of ONE snapshot, read
  in slot order with `Next`; never ask `Selected.Contains` for each unit.
- Units are GPU-instanced, one draw per blueprint mesh. Vertex colour alpha is a material tag (255 metal, 0 team
  colour, 128 glow); skinned faces also carry detail-atlas data ("Unit detail textures").
- A new unit model goes in a new partial file, with one `case` line in `UnitModels` (a shared file).
- Effects and wreck animations run in game time (`EffectsRenderer.GameDt`): frozen while paused.
- (V5) Unit part names are a contract (U1's `Mount` / `Muzzles` use them): lowercase `<role><n>`, n from 0 in the
  order of the model's turret pivots / weapons (left before right, front before back): `turret<n>` (yaw of weapon n),
  `barrel<n>` (child of `turret<n>`: pitch and recoil of weapon n), `muzzle<n>` (the tip point of `barrel<n>`),
  `leg_l<n>` / `leg_r<n>` (front to back, segments `.upper` / `.lower`), `rotor<n>`, `arm<n>`, `light<n>`, `piston<n>`,
  `tread_l` / `tread_r`. Channels and the rig: "Unit parts and animation".

Files and top-level types of this area: [index/rendering.txt](index/rendering.txt) (generated).

## Renderers (from "Client")

- `Rendering/`: `TerrainRenderer` (chunk meshes + per-pixel terrain shader (the strata, "Terrain strata" below), sky and water ("Water and sky" below), picking),
  `UnitRenderer` (GPU-instanced procedural models from `UnitModels`/`MeshBuilder`, one draw per blueprint mesh,
  team color per instance, turrets, construction holograms, sun `ShadowMap`), `EffectsRenderer` (projectiles +
  pooled `ParticleSystem` for `EffectEvent`s; the door to the card is `EffectQuads`, see "The effects' door"), `IconRenderer` + `IconAtlas` (procedural
  strategic icons, crossfade with meshes; owner session 2026-12-01: F2 = `Hotkeys.StrategicIcons` / `--icons on|off`
  toggles `IconRenderer.Enabled`: off = no icons nor wreck dots, unit meshes at any distance (`MeshesVisible`,
  `UnitRenderer.UnitMeshFade`), props keep `MeshFade`), `Shaders` (GLSL 330 sources, one partial file per area in `Rendering/Shaders/`: `Shaders.Common.cs` (shared chunks),
  `Shaders.Units.cs`, `Shaders.World.cs` (terrain, the pre-V9 water and sky), `Shaders.Water.cs` / `Shaders.Sky.cs` (V9 water, reflections, wakes, sky dome), `Shaders.Strata.cs` (the terrain strata shader), `Shaders.Particles.cs` (particles, icons), `Shaders.Lit.cs`, `Shaders.Lights.cs` (V7: the `lights` chunk, "Lights, smoke and damage states" below), `Shaders.Ui.cs` (I5: `UiTextFs`, the one text shader of `UI/Ui`: raylib's default
  fragment shader plus a signed-distance-field branch for the SDF font atlas, input-ui.md "Interface look");
  `ShaderSource.Assemble` puts `#version 330` first and resolves `#include common|shadow|fogofwar|terrainshadow|skylight|lights` lines, each
  chunk once; new shaders use it, older renderers still prepend `"#version 330\n" + Shaders.CommonFs`), `ShaderProgram`
  (uniform cache), `Atmosphere` (lighting/haze, `Rendering/Shaders/Atmosphere.cs`),
  `FrameView` (per-frame matrices, frustum culling), `PerfOverlay` (frame time, F8).
  Unit model vertex colors: rgb = albedo, alpha = material tag (255 metal, 0 team color, 128 glow).
  Debug: `--gallery` (all shapes), `--fxtest`/F9 (fake battle effects), F10 (explosion), `--stress N`.
  `PropRenderer` (wrecks from the snapshot mirror's props (E4, `SnapshotInterpolator.Mirror`; ages tracked only when
  the wreck list changes): the unit's model with a burnt-metal shader, sunk/tilted, embers +
  smoke when fresh, sinking while reclaimed; gray dots in the strategic view). Effects/wreck animations run in game
  time (`EffectsRenderer.GameDt`: frozen while paused, faster at 2x).
- Building blocks: `Rendering/InstancedMesh.cs` (a static mesh + a growable per-instance vertex buffer on its VAO:
  `InstanceData` = model matrix + a free vec4; `Add` each frame, then `Draw` with an instancing shader; a mesh with or
  without an index buffer), used by
  `UnitRenderer` and `PropRenderer`. `Rendering/OrderMarkers.cs` (called by `GameSession` in the 3D and the 2D pass):
  waypoint markers with hover / drag ghost and the right-drag formation preview of `WaypointEditor` / `FormationDrag`;
  its ground lines sample the terrain like `Rendering/OrderOverlay.cs` (`OrderOverlay.Subdivisions`), which draws the
  order-queue lines, glyphs, build footprints and rally lines of the selection in the 2D pass (input-ui.md "In-world feedback").
- Model partials of `UnitModels` by family: `UnitModels.Tech.cs` (the T2/T3 shapes, more mass and detail per tier,
  dispatched from `Build` by `Visual.Shape`), `UnitModels.Strategic.cs` (shield generators, mobile shield, missile
  silos, TMD / anti-nuke, artillery installations), `UnitModels.Teleport.cs` (the Personal Teleporter back-pack part of
  UEF and Cybran ACUs). `EffectsRenderer.Overcharge.cs`: the Overcharge muzzle burst, glowing shot
  (`ProjectileFlags.Overcharge`) and impact ring, and the commander death blast (a nuke effect whose blueprint has a
  `DeathBlast`) as a shorter `NukeFx` variant with a cyan burst.
- Profiling: `Rendering/GpuTimer.cs` (GL timer queries read `Frames` = 4 frames later, for the `FrameProfiler`
  stages; each mark flushes the 2D batch), `Rendering/PerfLog.cs` (`--perf-log`: once per second fps, stage
  breakdown, allocations, sim tick; `Tick` from `GameSession.Frame`).
- (R1) Instruments, on with `--perf-log` and in every `--screenshot` run, all off otherwise (a timer that is off costs about 2 ns): `PerfRun.cs` (the `perf-run:` line with the
  conditions of the run, the summary at exit), `FrameTimes.cs` (p50 / p95 / p99 and the worst frame with its stage), `LoopTimer.cs` (one
  `UnitLoop` per loop over all units; a new loop of that kind gets a value and one `using` line), `DriverTimer.cs` (time inside OpenGL
  calls: the function pointers of raylib's library are replaced by timed ones), `MachineProbe.cs` (GPU clock, driver threads, clock of the main
  thread's core, temperature, from `/sys` and `/proc`), `MachineState.cs` (mains or battery and power profile, at both ends of a run), `GpuMemory.cs` / `CpuMemory.cs` (MB by owner, and the memory of the process). Limits: with Mesa's glthread the driver time is only
  the queueing, the work is on the line `driver threads`; the sim world is not walked (hard rule 3), so it is in `rest`. The wrappers
  cost time themselves: `--perf-plain` leaves them and the loop timers out. Reading and comparing the logs: `tools/test/client_log.py`.
- (R1) The unit passes share the meshes' instance lists: opaque (`Draw`), then submerged and cloaked. A pass that gathers units starts with
  `UnitRenderer.ClearActive`, never with a clear of its own, and every mesh of a model is listed in `UnitModel.MeshAt`: a mesh left full
  is drawn again by the next pass. CAD models have their own list, emptied by frame number.

## Comparing pictures (R1: `Rendering/AbCompare.cs`, `ShotList.Reference.cs`, `data/visual/reference.txt`)

- What the present renderer draws is the measure of the new one (track R): same command = same pixels, so the allowed difference is
  0 unless a tolerance is asked for. `AbCompare` is the pure comparison (two pictures in memory, no raylib); `ShotList.Reference.cs`
  runs the clients and reads the files; flags in COMMANDS.md.
- A picture repeats only when all of these hold: `--fixed-clock` (client.md "The clock of everything drawn"), the same window size
  and interface scale, the same settings (a run with `--screenshot` starts from the defaults and never opens the player's file), and a read of the
  screen before the buffer swap: `ShotCapture.ReadScreen` is the only place that reads it (test in `FixedPumpTests`).
- A picture that is missing, has another size or comes from a client that failed counts as different: a comparison of nothing never
  passes. An unknown `--scene` is an error for the same reason, and `--reference` names the lines that drew one and the same picture
  (`same picture: A = B`): a hook that does nothing repeats perfectly. A new line of the list is looked at once by eye.
- `reference.txt` holds the shots, scenes, menus, panels, interface hooks and crowds. What cannot repeat is not in it, with its
  reason at the top of the file. The `state hash` line after a fixed-clock picture tells the sim from the client: equal hashes and
  different pixels = the fault is in the drawing.

## The scene on Vulkan (VK5: `Rendering/Scene/`)

- `Scene/ScenePasses.cs` (as long as the device) and `Scene/SceneMap.cs` (as long as the session): the world on Vulkan. `ScenePasses.Record` is
  the order of the passes: "sun shadow" (when something casts), the foam of ships, "world" (what is solid, then the sky; 4 samples or 1, color and depth resolved in the pass),
  what the water mirrors and shows (only with water in sight, "Water" below), "blended" (over it, below), "bloom", then "composite" (tone map, grading, soft edges or enlargement) into the frame's picture. The ground has no meshes: `ground.vert` reads a row per corner of the map, all pieces of 64 x 64 cells
  share one index list per level. The picture of the world is `R11G11B10F` at every quality level (`Rgba16F` cost 0.5 ms more at 1080p with 4 samples, so
  the `fp16` switch means nothing here): **what draws something solid into it ends with `ToWorld` of `world.glsl`**, whose grain hides the format's coarse
  steps. The menus' moving map is a `SceneMap` of its own (`MenuBackdrop`). What depends only on the place is `GroundAt` in `ground.glsl` (R11); it reads only the
  layers that can show, between two limits of weight (0.19, 0.81) that follow from `HeightStrength` and `BlendDepth` of `TerrainStrataRules`: who changes those changes these (`TerrainStrataTests` holds them). The light of the biome's sky is integrated once per
  map (`SceneSky.Light`).
- "blended" (VK6, `ScenePasses.Blended`): one sample, into the resolved picture. Order: water, holograms and the cloaked (`UnitPass.DrawOver`), what lies under the water, effects, shields, last what `Draw3D` collected.
  `_solidDepth` hides what is behind it and may be read in the same pass (`AheadOf` in `view.glsl` makes map units of it); nobody writes depth there. Edges are made soft by
  the shader. Its pipelines are premultiplied, 1 sample, and never end with `ToWorld`: the card rounds again after blending.
  **Who adds to it** fills its own two functions, `Declare...` (what it reads, before `Begin`) and the draw, with a pipeline of its own. The water (`DeclareWater`,
  `Water`) draws first, over what is solid. It leaves no depth, so what stands in it asks the water's level itself: a dome's wall, a flat square of the effects. What is under water is a list
  of the effects (`EffectQuads`) and is drawn over the water, as smoke is. The clock of the waves is set by `EffectsRenderer.Collect`, once a frame, which also
  leaves the stamps of the foam.
- Bloom (passes "bloom", `scene-bloom.frag`): five halvings of what is above 1 in linear light (softly from 0.75 on: sand at noon must not glow), then up again
  into targets of their own, each the level of its size plus the smaller one enlarged: nothing is blended and no picture is written from compute. The composite
  adds it at `PostFx.BloomStrength` before the tone map.
- Point lights: `Lights.Fill` puts what `LightGrid.Select` and `Bin` choose into one buffer (`lights.glsl`), once per frame in `ScenePasses.Record`; a shader
  gets its address and multiplies `LightsOn` by its own color. Lights that effects add for a frame must be there before `Record`; who brings the effects (VK6)
  calls `Lights.Update` for the timed ones. On the ground 256 of them with full cells cost about 1.8 ms of "world" at 1080p with 4 samples (Radeon 780M at 1050
  MHz, under load), and 0.4 ms of the main thread to choose.
- The sky (`Scene/SceneSky.cs`, `sky.glsl`) is the last thing in "world", at depth 0 with `GpuPipeline.DepthKept` (tests depth, writes none), so only where no
  ground is. One sky at every quality level, also below the horizon, where it is what lies round the map: from the haze to the biome's dark `Abyss`.
- Deposits (`deposits.vert/.frag`, the list in `SceneMap`): one instance each, a net of 6 x 6 cells that takes its heights from the ground's corners, so it
  lies on slopes too. Never smaller than 5 (mass) or 10 pixels (hydrocarbon). The vertex shader reads the fog grid and drops what was never explored.
- Water (VK6): `Scene/WaterMap.cs` holds what belongs to a map (null on a dry one), `Scene/WaterPasses.cs` the passes. `WaterMap.OnScreen` answers first, on the
  processor, whether water can show at all and in which rectangle of the screen: from the wet part of each square of 64 x 64 cells. The foam of ships
  (`wake.glsl`) is a grid of cells that hold **the moment at which their foam is gone**: nothing fades it, a stamp only moves that moment forward
  (the greater wins, so the order does not matter), and a frame without stamps has no pass. OpenGL fades a texture 20 times a second instead, and blurs it. The stamps
  and their clock are those of `WaterSky`; `EffectsRenderer.Collect` queues them before `ScenePasses.Record`, `WaterPasses.Wakes` takes them there. Two cells a map unit, at
  most 2048 on a side.
- The surface (`water.vert/.frag`) is the first draw of the pass "blended", one instanced draw of whole squares, and none when `OnScreen` finds nothing. How far
  the light goes through the water comes from the depth behind the pixel (`_solidDepth`), at every distance; its color and where it ends from the ground's corners, softened
  over one pixel by the shader because the pass has one sample. It covers what lies behind (alpha 1) and shows it again from a copy, bent by the waves and tinted for each color: the pass "behind the water"
  (`WaterPasses.Copy`, only the rectangle of `OnScreen`). Haze and fog of war fall on its own light only, the picture behind has had them. The reflected sky is read with a third
  of the waves' slope (with all of it the clouds tear into spots); waves finer than a pixel fade out, and what they would have done to the sun's light widens its glitter and makes it weaker (`Glitter`):
  without it a lake seen from far above was one mirror, white as snow from shore to shore. All foam is torn by one pattern (`Torn`): three sizes of noise that
  lie turned to each other, read only where there is foam. One size along the axes of the map drew a mosaic of squares, taken at first for the cells of the foam's grid. Lava and the plain water of Low (`--watersky off`) are branches
  of the same shader: a two-color sky, no wakes, no waves at the shore.
- The sky for what mirrors it (`Scene/SkyPicture.cs`, pass "sky by direction"): the sky's own function for the upper half, by direction (`sky.glsl`), 128 x 128, without the
  sun's disc, drawn only in a frame with water in sight that mirrors (`WaterPasses.Mirrors`): 0.02 ms, and about 0.12 ms less in the water at 1080p than the function in each pixel. All of it is seen from one place, the camera's focus: when the camera
  moves, the clouds in the water move on the screen as they would with a place of their own for each pixel. It belongs to the scene: the metals of the units (R4) may read it.
- What stands beside the water shows in it (`WaterPasses.Mirror`, `water-mirror.frag`, pass "water mirror"): a picture half the size, found by following the mirrored
  ray of the still surface over `_picture` and `_solidDepth`, 16 steps up to `WaterMap.Highest` and then halved; its alpha says where something was found, and the waves move
  the place where `water.frag` reads it. Only what the screen shows can be in it, and only what is solid: elsewhere the water keeps the sky. All pixels take the same steps: a different
  start for each made a comb of the upper edges and cost half as much again, because neighbours no longer read neighbouring depths. Its price is the reading of the depth; a quarter of its pixels
  still took 0.6 of the time. `--wake x,z,radius` lays foam by hand, for the pictures of the tests.
- What the water costs, card ms at 1080p on the Radeon 780M (archipelago, `--bare`, Release, 2026-12-24, mains, profile `performance`, quiet machine, two or three runs within 0.12). The
  water of Vulkan is cheaper than OpenGL's near and far, and so is its ground since it reads only the layers that show (before: "world" 5.51 and 3.84):

  | camera | Vulkan | OpenGL |
  |---|---|---|
  | 40 | 5.2: world 3.09, blended (the surface) 0.96, water mirror 0.48, composite 0.30, bloom 0.22, behind the water 0.16 | 6.83: ground 3.89, water with its copy and mirror 2.20, resolve 0.27, post effects with bloom 0.41, sky 0.07 |
  | 200 | 4.95: world 3.40, blended 0.61, composite 0.31, bloom 0.23, water mirror 0.22, behind the water 0.16 | 5.75: ground 2.61, water 2.07, sky 0.35, resolve 0.30 |
- Fog of war: `FogRenderer.Update` fills the two grids on both paths with the same dirty strips; `Fill` puts their numbers into the frame's block, and
  `VulkanFogNumber` is the current one for whoever draws flat (the minimap).
- The sun's shadow (`Scene/SunShadowFit.cs`: which square of ground, and the matrix into it, summed in double so that the texels lie still on an 81 km map):
  pass "sun shadow", 2048 x 2048 depth, before "world", and only when something can cast (units, that is a game nearer than the icons' distance): else there is no pass and shaders get number 0. The bias is in map units, taken from the texel's size (`Sun.Direction.W`, `Sun.Color.W`), so it
  does not move with the camera's height.
- What `Draw3D` draws (range rings, order markers, ferry routes, building ghosts, hit boxes): `VulkanDraw3D` collects one `WorldShape` a line, disc or triangle,
  `VulkanFrame.Begin` empties the list, `Scene/WorldShapes.cs` draws it in one instanced draw. So every `DrawWorld` of the frame comes **before**
  `ScenePasses.Record`, and what comes after it does not show. It is the last draw of the pass "blended", over sky, water and effects; it tests
  depth and writes none. "Without depth test" is a bit of the row, not a state, so the order of the calls stays the order on the screen.
  Lines are 1.5 pixels wide at 1080 lines, never under one. Range rings are cut every 3 map units on Vulkan, so that they follow the ground. A circle has only the pieces that
  the camera of `FrameView.Current` can tell from an arc (12 to 256).
- Units (R4): `GameSession` holds a `UnitPass` (`ScenePasses.LoadUnits`: the models of the game's factions), `FrameVulkan` brings it to the tick, `ScenePasses.Record` chooses who is seen with
  the frame's own `View` and shadow matrix and draws them before the sky; the menus pass none. **Fog of war: only `SimSnapshot.Units` is drawn**, which the runner has filtered for the
  player; the table on the card keeps old rows of units that went out of sight, and no list may name them (`SceneUnitsTests`). What is not in that list of units or not solid (last-seen
  structures, cargo, the dying, building sites, the cloaked: R5) comes from the same snapshot by `SpecialUnits`. Parts that move near the camera: gpu.md "Moving parts". Jointed CAD models (`UnitLook.Cad`: no unit of the game has one, only a model swap; `Rendering/Core/JointedModels.cs`, `Rendering/Core/UnitBones.Jointed.cs`): gpu.md "Jointed CAD models". `--gallery` (`UnitGallery`, one list for both engines) adds rows of the frame too, with models that `MeshPool` takes beside those of the blueprints (`extra`).
  Contract, tables, levels, numbers and what R5 finds ready: gpu.md "Units". Unlike gl, an aircraft beside the picture throws its shadow into it (gl casts only what is in the picture), and
  what is small on the screen is drawn by a shorter pipeline, chosen by map units a pixel and not by the level of detail.
- Trees and rocks (VK7): `Scene/PropRow.cs` is one row of 48 bytes, `Scene/PropRows.cs` gives each prop of the `SnapshotMirror` a row for
  as long as it exists and says after `Follow` which runs of rows changed; only those go to the card. A fall, a fire and its embers are functions of the time from the
  tick of the fall and the tick at which the fire ends, so a tree that burns out changes nothing in its row unless its mass does. The rule stands twice, `PropRow.At` and
  `props.glsl`, and `PropRowsTests` compares them. After a full snapshot or a replay that jumps every prop is compared,
  and still only what differs is sent. The cells of 32 units hold numbers of rows, grouped by mesh; `Choose` lists those of the visible cells, near or far by the middle of the cell.
  `SceneProps.cs` (one per map, `SceneMap.Props`; none in the menus) holds the buffers and the 16 meshes and is updated by the session **before** `EffectsRenderer.Collect`: burning trees give
  their light, flames and smoke there, for the same frame. It draws the time between the two snapshots, as the units do. `PropPass.cs` draws in "world" before the sky, at most 16 draws. The place of a corner is a
  function of its own in `props.glsl` (`Placed`), for a second view as the sun's. Being solid there, they stand in the water's mirror and are seen through it with no line of their own. Trees cast no shadow (V10).
  Measured (2026-12-24, 1080p, Release, beside other work, so only a hint): choosing and drawing take the processor 0.01 ms a frame on maps of 1024 and 4096 (9,600 and 167,000 props), gl 0.1 to 0.7;
  the card's part is 0.1 to 0.3 ms, on gl 0 to 0.4, hardly more than the scatter of the runs. Nothing is sent when nothing changes. A snapshot that changes more than 64 separate runs sends everything from the first to the last:
  100 burning trees at once cost up to 256 KB (1024) or 1 MB (4096), 20 at once 1 KB. The comparison of every prop takes
  7 ms on the full 4096 map, once; else only what a snapshot names is looked at, and a frame takes at most one snapshot. All 16 meshes of every biome are closed and wound outward, so they are drawn with the fronts alone (`GpuPipeline.FrontOnly`): through the holes of a burning crown
  one sees what stands behind the tree, not the crown from within.
- **Wrecks (VK7)**, `WreckRows.cs` (no card), `SceneWrecks.cs` (buffers, `WreckPass`), `wrecks*.glsl|vert|frag`; they hang on `SceneMap.Wrecks`, made by the game after its units.
  - A row (`WreckRow`, 48 bytes) is written when the wreck appears or changes and never otherwise: place, heading, four numbers of its id, the mass left, the tick it appeared. How it leans, sinks, cools and fades is a function of row and time in the shader (`PoseOf`, `Lie`); C# has only `WreckRow.At`.
  - **Who is known**: only what is in the `SnapshotMirror` has a row (the simulation filters by the fog of war), in the state last seen. **Who is seen**: `Settle` asks `DeathAnimator.WreckVisibility`, once a frame and only for the young.
  - Order in a frame: `SceneWrecks.Update` before `EffectsRenderer.Collect` (smoke and light), `Choose` (with `Settle`) after it: `WreckVisibility` remembers "no sequence" for ever when it is asked before the sequence began, so a new row is hidden until `Settle`.
  - What a loaded game, a replay that jumped or a change of the player shown (`SnapshotMirror.ViewArmy`) brings is old (`LongAgo`): it does not glow or sink again.
  - Embers light the ground with at most about 120 lights of the frame's 256 (`SceneWrecks.LightShare`): of a field of 1,000 fresh wrecks the first 256 took all, in patches.
  - The models are the units' (`MeshPool`, all levels, chosen by size on the screen); rubble is the model behind the last blueprint. A list for the camera and one for the sun's shadow, sent only when another; one indirect call in each of the two passes. A list entry: the row, and in the upper 8 bits how much of it the death sequence hides.
- **Who adds to "world"** (units, trees and rocks: what is solid): each kind of thing sets its own pipeline and pushes again, before the sky. What is blended (water, effects, domes) goes into
  "blended" and cannot end with `ToWorld`: the grain is for solid things; the shapes of `Draw3D` stay the last draw there.
- `BareScene.cs`: `--bare` leaves out of both paths the parts that Vulkan does not draw yet, named in one constant (`NotOnVulkan`): the module that
  brings a part takes it out there, and out of the list by hand in `FrameViewTests`. Without the flag OpenGL draws everything. No scene of the game is empty by itself, hence the flag and not a mask.
- `FrameView` is the same on both paths: OpenGL takes the matrices from raylib, Vulkan makes them from the camera (`FrameView.Of`, once, at the start of the
  frame); a point of the screen becomes a direction only through `FrameView.Ray`, which needs no far plane.

## Frame pipeline (V1: `Rendering/PostFx.cs`, `Rendering/PostFxMath.cs`, `Rendering/Shaders/Shaders.PostFx.cs`, client only)

- Order in `GameSession.Frame`: `Draw2D.Clear` → `PostFx.BeginScene` (binds the scene target and clears it) → the 3D
  pass (terrain … effects, shields), then the 3D overlays `Hud.Draw3D` (placement + queued build ghosts) and
  `SandboxController.DrawTool3D` still inside the target → `PostFx.EndScene` (stage `postfx`) → the 2D in window pixels:
  `NukeFx` flash overlay, icons, health bars, HUD, cursor, `--screenshot`. Nothing 3D draws after the composite: the
  window gets no scene depth. The shadow pass (`ShadowMap.End`) rebinds the target with `PostFx.RebindAfterOffscreen`.
  Menus and `MenuBackdrop` draw straight into the window (old path).
- Scene target (own FBOs by raw GL through raylib's glad pointers, like `GpuTimer`): colour R11G11B10F (RGBA16F with
  `Fp16`) + 24-bit depth renderbuffer, at `RenderScale` of the window; with `Msaa` 4x multisampled renderbuffers,
  resolved by a colour-only `glBlitFramebuffer`. Shaders cannot read that depth: `PostFx.CopyDepth` (V7, soft
  particles) blits it into a depth texture on demand ("Lights, smoke and damage states"). No float MSAA → falls back to no MSAA (FXAA). The window is created
  with `Msaa4xHint` only when post-fx is off at start-up (`GraphicsSettings.WindowMsaa`, a window flag, not live).
- Colour convention: world shaders keep their LDR tuning and write display-encoded colour; values above 1 survive
  (emissive). Linear light exists only inside the composite (decode pow 2.2). A limit, not a choice per shader: raylib
  default-shader overlays (lines, circles, ghosts) cannot be converted, so a linear-light scene would need every
  overlay rewritten. Emissive: common-include uniform `emissive` / `emis()` = `PostFx.EmissiveNow` (`Emissive` 1.6
  while the target is bound, else 1, so Low looks as before), set by `Atmosphere.Apply`, `EffectsRenderer`,
  `ParticleInstances`; used by the unit glow strips and the particle hot cores (shapes 0, 3, 6).
- `EndScene`: resolve → bloom (prefilter: linear × exposure, soft threshold `BloomThreshold` 1, 4 bilinear taps into
  mip 0 = half resolution; 4 more dual-filter down mips, then 8-tap up passes added onto the larger mip) → one composite
  pass into the window: upscale (edge-aware bilinear + RCAS-style sharpen clamped to the neighbour min / max) when
  scaled, else FXAA-lite when there is no MSAA, else one fetch; × exposure + bloom × `BloomStrength`; tone map =
  identity up to knee 0.9 then a rational shoulder on the max channel (hue kept), mixing toward white far above 1
  (ACES was tried and dropped: it re-grades every LDR-tuned colour brighter and yellower); 16³ RGB8 3D LUT; dither.
- `PostFxMath` (pure, `PostFxMathTests`): `QuantizeScale` (0.5..1 in 0.05 steps), `SceneSize`, `BloomMipSizes`,
  `GradeFor(biome)` (exposure + saturation / lift / gamma / gain; Temperate = exposure 1 and an identity LUT; the other
  biomes' values: "Art direction"), `BuildLut` (rebuilt when `Atmosphere.Biome` changes), `Switches`, `Preset(0..3)`, `ParseSpec`.
- Switches (`PostFx` statics, live, written by `GraphicsSettings.Apply` from `PostFxSwitches(settings)` = preset
  `AppSettings.PostFxQuality` (default 2), then `AppSettings.RenderScale` (0 = the preset's), then CLI):
  Low = off (today's path and cost, window MSAA); Medium = HDR + bloom + LUT, no MSAA (FXAA), scale 0.75 + upscale /
  sharpen; High = MSAA 4x, scale 1; Ultra = High + RGBA16F + sharpen 0.5. CLI `--postfx on|off|low|medium|high|ultra`
  plus `msaa|fxaa|bloom|grading|fp16=on|off`, `scale=X`, `sharpen=X` items, `--render-scale X`. The settings screen
  has no rows for them yet (track I).
- GPU stages (`--perf-log`): `postfx:resolve`, `postfx:bloomdown`, `postfx:bloomup`, `postfx` (composite); numbers in
  DEV_GUIDE "Reference numbers".

## Fog of war on the client (from "Client")

- `Rendering/FogRenderer`: fog of war on the client. Keeps the mirror's fog grid (E4, `SnapshotMirror.Fog`) in two R8
  textures (previous/current tick, bilinear): each texture has a `Rendering/FogDirtyRows` (pure: per 16-row band one
  column span) fed by the mirror's `FogChanged` rectangles (both textures, whole on `FogReplaced` or a version gap); on
  a tick change the textures swap and only the current one's dirty strips are uploaded (`UpdateTextureRec`; 2048 map:
  a few KB per tick instead of 1 MB), sampled by terrain/water/unit shaders via `Shaders.FogOfWarFs` (unexplored dark, explored
  dimmed/desaturated, 5-tap soft edges, blended by the interpolation alpha); radar blips as army-colored ring sprites;
  minimap fog/ghosts/blips; ghost structures are drawn greyed by `UnitRenderer`/`IconRenderer`. F7 / `--nofog`: reveal
  all. Picking/selection need no special code: unseen enemies are simply not in the snapshot.

## Cybran models and status visuals (from "Cybran faction & stealth/EMP", wave 5l)

**Client.** Models in `Rendering/UnitModels.Cybran*.cs` (`Cybran.cs` = shape dispatch `IsCybranShape`/`CybranShape`,
`BaseShape` maps `cy_air_staging`/naval shapes to the UEF names that cargo, icons and naval code check; `CybranAir`,
`CybranNaval`, `CybranStructures`, `CybranDefense`, `CybranExperimental`); one `case` line in `UnitModels.Build`.
Status visuals (`Rendering/StatusFx.cs` = pure logic, `UnitRenderer.Status.cs` = `DrawStatus`, called after
`DrawSubmerged`) from `UnitView.Status`: cloaked units skip the opaque pass and are drawn with a translucent fresnel
shimmer (no depth writes, no shadow; a cloaked unit under water stays a normal submerged unit); stunned units get
blue-white spark bolts; a stealth field shows a violet terrain-following ring at `bp.Intel.StealthFieldRadius`
(enhancements are blueprint variants, so `UnitView.Bp` carries their radius). Radar/sonar stealth alone has no visual.
`--scene cybran[:land|:air|:naval|:structures1..3|:experimental]` (`CybranScene.cs`) lays out every Cybran blueprint.
Tests: `CybranModelTests`, `CybranSceneTests`, `StatusFxTests`.

## Models of the 8a units, walking Salem (from "Missing units & walls", 8a)

- **Client**: models in `UnitModels.Units8a.cs` (UEF) and `UnitModels.CybranUnits8a.cs` (Cybran, incl. carrier deck
  spots `CyCarrierSpot`, used by `UnitRenderer.Cargo` for shape `cy_carrier`: `BaseShape` keeps that name). Walking
  Salem (`UnitRenderer.WalkingShip.cs`, from snapshot + blueprint + terrain only): on dry ground the hull is lifted by
  its draft (`WalkingShipY` = max(snapshot Y, ground − model MinY + 0.35 h)) and 4 spider legs step with a diagonal
  gait, amplitude = speed / (MaxSpeed × LandSpeedFactor); `WalkingShipRenderTests`. Wall lines use the existing
  Shift-drag line placement (`Input/PlacementLine.Layout`: one 1×1 section per cell, diagonal drags give
  corner-touching sections, which still block paths and shots). Visual test scene `--scene units8a[:land|:walls|:naval|:salem]`
  (`Units8aScene.cs`).
- **Forged Alliance units (12b-1)**: models in `UnitModels.Fa.cs` (UEF `fa_broadsword` with a chin plasma turret,
  `fa_continental`) and `UnitModels.FaCybran.cs` (`cy_fa_wailer`, `cy_fa_hoplite`, `cy_fa_brick`, `cy_fa_megalith`),
  one `case` line each in `UnitModels.Build` before the generic Cybran dispatch; the Megalith's legs and cannons reach
  outside Visual.Size, so `CybranCullRadius` covers it like the Monkeylord. LOD, death sequences and the Continental's
  hanging cargo use the generic rules. A shielded aircraft keeps its air icon label (`UnitIcons`: "M-SHLD" only for
  non-air units). Visual test scene `--scene fa[:air|:land|:megalith|:stations|:novax]` (`FaScene.cs`, placement
  helpers of `Units8aScene`; `:stations` = the five engineering stations around a Novax center under construction, a
  damaged Megalith and engineers, all at work; `:novax` = a Novax center with its satellite in orbit over enemy tanks
  on hold fire and enemy flak).
- **Engineering stations and the Novax (12b-2)**: models in `UnitModels.FaStations.cs`: `fa_kennel` / `fa_kennel3`
  (UEF Kennel T2 / T3: plated deck, hangar tower, 2 / 4 round drone pads), `cy_fa_hive` / `cy_fa_hive2` /
  `cy_fa_hive3` (Cybran Hive T1-T3: hex body, a column with one ring of three nanolathe arms per tier, red tips; also
  in `UnitModels.CybranMeshStats`), `fa_novax_center` (pad on a pedestal at `NovaxCenter.PadHeight`, clamp arms),
  `fa_novax_satellite` (Visual.Size X = wing span) and `KennelDrone()` (the drone mesh); one `case` line each in
  `UnitModels.Build`. The satellite is an air model drawn at its orbital snapshot height (38); Orbital counts as Air
  for the death animation (`DeathAnim`), the death particles and water splash (`EffectsRenderer`,
  `EffectsRenderer.Naval.cs`), the death sound (`GameAudio`) and the icon layer (`IconRenderer`); icons
  `eng_station` / `air_satellite` in `IconAtlas`.
  Station work, from `SimSnapshot.StationJobs` (`StationJobView`: station, work point, `BuilderMode`), client only:
  `EffectsRenderer.Beams.cs` draws a Hive's beams (one per tier, from the arm tips closest to the work point; tips
  computed like the model's) and the Kennel drones' beams and thruster glows; `StationDrones.cs` keeps the drones'
  flight (per Kennel: progress 0..1 pad → work point in 1.3 s game time, a smoothed hover point, drones circling above
  the job, flying back when it ends; resting on the pads otherwise; idempotent `Update` per snapshot + alpha, owned
  by `EffectsRenderer.Drones`, handed to `UnitRenderer.Drones` by `GameSession`); `UnitRenderer.Drones.cs` draws the
  drone meshes (x1.4, team colour, pitched while flying). Beam colours: build / assist / upgrade = Hive red or Kennel
  gold, repair green, reclaim violet. Weapon beams (the satellite's included) come from the sim's
  `EffectKind.Beam` event and are drawn by `EffectsRenderer.Beam.cs` (section "Build, reclaim and beam visuals");
  `DrawShotBeam` here is their look with that switch off.

## Fatboy model and its effects (owner sessions 2026-11-17 and 2026-12-01, outside the plan; client only)
- `Rendering/UnitModels.Fatboy.cs` (`Fatboy`, one `case` line in `UnitModels.Build`): since 2026-12-01 the UEF Fatboy
  is the owner's mesh `data/models/fatboy.stl` (one welded mesh of 18,584 triangles, no colours; it replaced the
  procedural "land dreadnought" of 2026-11-17). Front = the file's +Y end (`FbFrontIsMinusY` false; the narrow
  ramp-like end is the stern). Scaled uniformly to the design length 8.5 (`FatboyDesignSize`, about 7.3 wide and
  1.94 high), then by Visual.Size / `FatboyDesignSize` like before. The guns are welded to the hull: no turning
  turret, no turret pivots. Materials per triangle (`FbColour`): undersides `FbGraphite`, faces under y 0.35
  `FbTread`, upward faces `FbSteelTop` except the tops of the four side crawler pods (|x| 2.0..2.8) in the team
  colour, the rest `FbSteel`; `FbSkins` maps them to detail layers (`panels_large`, `octa_panels`, `track_links`,
  `paint_wear`).
- `Rendering/StlMesh.cs` (`StlMesh`): reads a binary STL (`ReadBinary`; ASCII STL is refused), turns it from Z-up to
  the model frame (x = up × forward, y up, z forward; a rotation, so the winding holds), centres it on x/z, stands it
  on y = 0, scales it to a length, optionally turns it 180°; `Load` caches per file and arguments, `PathOf(name)` = the
  file `name` under `data/models/`. `Rendering/MeshBuilder.Triangles.cs` (`MeshBuilder.Triangle`): one triangle in its own
  winding, through `Transform` and the skins (the convex parts guess their facing from a centroid; an imported mesh
  must not). Zero-area slivers (about 1,240 of the file's triangles) drop out in `Face`.
- Budget: the body stays under the 16-bit vertex limit (about 52,000 vertices, 17,300 triangles). `FatboyModelTests`
  (through the upload-free `UnitModels.FatboyMeshStats`) checks vertices, the triangles kept, ground contact, height,
  and that a truncated STL is refused.
- `Rendering/EffectsRenderer.Fatboy.cs` (`FatboyFrame`, called after `BeamsFrame`): build beams from
  `UnitModels.FatboyEmitters` to the unit being built and smoke from `FatboyStackTops`; both lists are empty since the
  STL model (the unit being built rides at the model origin, inside the hull; the mesh has no funnels), so the frame
  draws nothing until points are given. Points follow the land-unit terrain tilt of `UnitRenderer`.
- Photo studio for models: `--scene studio:ID` ([client.md](client.md)).

## Nitrous model and model swaps (owner session 2026-12-12, outside the plan; client only)
- `Rendering/UnitModels.Nitrous.cs` (`Nitrous`, one `case` line in `UnitModels.Build`): shape `nitrous`, the blockout
  of the owner's technical drawings ("3D volumetric blockout", sheet 01 = hull & chassis, sheet 02 = turret & weapons
  with the owner's corrections of its numbers; sheet 03 not given yet, so no running gear: the hull floats 0.75 m up).
  Built in metres from `LoftRings` solids (hull: skirt, core with the 18° glacis, two hexagonal sponsons with the team
  colour outside, the rear deck; turret: turntable Ø 3.6, a faceted hexagonal core 4.5 wide, the tapered bustle with
  team-coloured sides, the breech block, the remote turret, cupola and sensor pod) and scaled uniformly to the
  footprint, `s = min(w / 5.4, l / 12.2)`. The turret turns about `NitrousTurretZ` on the core's top; both railgun
  barrels are one part `barrel0` (Pitch about the breech's front, recoil 0.5 m); they reach 9.2 m in front of the
  axis, so `UnitModels.Build` widens the cull radius to `NitrousRadius`. Plain faces (`MeshBuilder.Plain`, below):
  the owner asked for no metal texture on it. No blueprint uses the shape yet. `NitrousModelTests` (upload-free
  `NitrousBuilders` / `NitrousMeshStats`): the drawings' dimensions, the uniform scale, the barrels part, the cull
  radius, no detail layer under the automatic skins.
- `Rendering/UnitModels.Swap.cs` (`ShapeSwaps`, `ShapeOf(bp)`, `ParseSwaps`): `--model-swap BP=SHAPE[,...]` draws
  blueprint BP with another shape in every `UnitModels.Build` (units, holograms, wrecks, the studio), at BP's
  Visual.Size. Client only: the sim, balance and rosters do not change. How to make a model: DEV_GUIDE "Making a unit
  model".

## CAD models (track C, owner session 2026-12-16, outside the waves: `Rendering/Cad/*.cs`, `tools/models/import_cad.py`, client only)
- What: models the owner builds in their CAD library (the folder modelli3dRTS beside this repository, without
  git, never written by agents) enter the game as data: a glTF of rigid pieces + a kinematic sheet of joints
  and clips, read at run time and (C3-C4) animated on their joints. Plan, decisions and modules C1-C8:
  [roadmap2/track-C-cad-models.md](../roadmap2/track-C-cad-models.md). Done: C1 (read and validate, headless)
  C2 (drawn at rest) and C3 (joint poses, clips, debug tools): the bullets "(C2)" and "(C3)" below.
- Folder `data/models/cad/<name>/`: `<name>.glb` and `<name>.cinematica.txt` copied byte for byte from the
  library's `uscite/<name>/`, `source.txt` (tab-separated: source folder, quality, import time, per file name, size,
  SHA-256, source mtime) and, for a model the game draws, the hand-written `model.json` (optional: "(G1)" below).
  `*.glb binary` in the root `.gitattributes`.
  `python3 -I tools/models/import_cad.py SRC_DIR NAME [--dest data/models/cad] [--quality fine] [--check]` (stdlib):
  validates both files with the same refusals as the C# reader (the reader stays the authority), prints the stats
  (pieces, vertices, triangles, per joint, bounds, materials), copies, re-hashes the copy, writes `source.txt`;
  `--check` = the copies still match `source.txt` and the source (a re-export shows). It refuses a destination
  inside the library's `uscite` folder; it never runs the library's own CLI.
- (TX1) Two forms of glb (`GlbReader`). The exporter's: generator "Open CASCADE", or one mesh-less root with the −90° X and
  meshes `material__NNNN__path` numbered 0..N−1; only the first is then held to that naming when a name is wrong. Every other
  file is **general**: unique free object names, any hierarchy, glTF material names, node transforms baked into the
  vertices (mirrored ones turn the winding), glTF Y-up → CAD Z-up, so the model faces Blender +X; pieces are numbered in file
  order and `Path` = the object's name. Its materials need no palette entry. The sheet's line `oggetto<TAB>NAME<TAB>JOINT`
  binds an object and those below it (an object's own `oggetto` wins over its parent's; with a `pezzo` line for it = refused).
  Only the glb is obligatory: no sheet = a still model, no `model.json` = the default manifest.
- (TX1) Images (`CadSurface`, one per glTF material, both forms): base colour, normal, metallic-roughness, occlusion and
  emissive, **PNG inside the glb**, 8 bits a channel, not interlaced, no palette (the game's own `Png`: it runs
  without raylib; a JPEG is refused), square, side ≤ 2048, `TEXCOORD_0`
  where a material has images; no texture transform, no second UV set. `CadAsset.Load` (and each level of detail, from its
  own glb) decodes them with `Png.Read` and makes the smaller sizes on the CPU (colour and own light averaged in
  linear light; occlusion, roughness and metal merged into one image).
- (TX1) Drawing, Vulkan only (the Vulkan side: gpu.md "Jointed CAD models"). Read per pixel: a material with images, and every material of a general glb that
  `model.json` gives no palette name (its own factors count); the CAD exporter's plain materials stay corner colours. Images are sampled gamma encoded, like
  every colour of the game (factors are encoded to match). The normal map
  needs no tangents: its frame comes from the screen (`cad-read.glsl`). Base alpha and the sampler's wrap modes are ignored (repeat). Where the stand-in is
  drawn (and on OpenGL) there are no images: one colour a piece, the base factor times the mean of the base image. `CadMaterialPool.cs` holds the images and
  material rows of a game's (or the stage's) models. An object with more vertices than one mesh's 16-bit indices reach is cut by triangles (`CadMesh`).
- **No team colour on CAD models for now** (owner, 2026-12-29): a CAD or laboratory model is drawn as it is defined, no army colour and nothing that
  assigns one; it comes back once textured, playable models exist. `CadAsset.TeamColour` (false) is the one switch: the manifest's `team` and the levels'
  `_squadra` names are still read and checked. Ordinary units keep their army colour.
- (G1) Any library folder loads: without `model.json` the manifest is `CadManifest.Default` (for the exporter's form a palette by material name, unknown
  materials = `hull`, no drivers, no team pieces; a material that is not a library slot takes its shade from its name
  family, `CadManifest.FamilyPalette`: `corazza_uef` is armour, `carica_emp` energy; a general glb's own materials get no entry, so they keep their own colours). `CadAsset.ExtraRoot` is a second folder of models, after `data/models/cad/`: null in
  every normal run (a game never lists the library), `--cad-dir DIR`, or the stage's own `<repo>/cadlab/` (gitignored, filled by
  `import_cad.py --all`).
- (G1) Signals: everything that moves a model reads one plain value, `MotionSignals` (matrix, speed, turn, health, up to
  `UnitStore.MaxWeapons` aim channels with their latest shot), and nothing of the game. Sources: `GameSignals.Of` (two snapshots → a unit)
  and `Choreography.At(t)` (a script, sizes from the model's longest side). A new source fills the struct; no driver changes.
- (G1b) Test units: `--cad-test NAME[,NAME]|all` (a sandbox started directly and its restart, nothing else: `GameConfig.CadTest`) makes one blueprint `cadtest_NAME` per model in
  memory (`CadTestUnits`) and gives them to the session's own `BlueprintDb` (`LoadDirectory`'s `extra`); menus, skirmish, multiplayer and
  bench keep the plain database. No faction has the prefix, so no role, army, AI or builder has the unit. Two folders that give one id: an error, with `all` the second is left out. A session with one writes
  no save, autosave or replay (`GameRecording.NoFiles`): no later run has the blueprint; a save asked for shows an error toast.
- (G1b) Its values are `CadTestValues`: one rule on the size of the box as drawn, for every model (the numbers: the header of `Default`), each
  replaced by the same key of an optional `test.json` beside the glb. That file is apart from `model.json` because it says how to try a
  model, not what the model is. A model without drivers aims with its hull (`HullAimed`), its joints stay at rest.
- (G6) Aim before fire: a test unit's yaw arc is what the `weapon:k:yaw` joints between the muzzle and the hull allow
  (`CadTestUnits.YawArc`, limits of the sheet, turned by the rests of the vertical joints that do not aim; an intersection over the barrels).
  A part may be modelled turned (a spine curved at rest): a yaw value counts from the parent's ahead (`CadDrivers.RestHeading`), and a barrel
  is modelled along the axis it spins about, else along the rests (`CadDrivers.ModelledBarrel`), not along +Z. Less than all round = `HullAimed`, no
  such joint = arc 0/0, only the hull aims (also a model without `model.json`). So no shot leaves a barrel that does not point
  at the enemy in yaw. Elevation limits come the same way from the `weapon:k:pitch` joints (`PitchArc`; no joint = no limit). A weapon with no yaw
  joint of its own whose muzzles sit on another weapon's (`YawMount`) rides that mount (`RidesWeapon`, combat.md) and takes its arc.
  A barrel with its own idle scan may be away from the simulation's angle at a new target: its weapon gets `AimDelay`
  (`CadTestUnits.AimDelay`, the longest way at the drawn speed; combat.md), so its shot waits until it is there.
- (G1b) `GlbReader.ReadBoxes` sizes a model without loading it, exactly: straight pieces from the glb's JSON, turned ones from their
  positions (the box of a turned box was 9 % too wide on the hover tank). So a model has the same values listed or loaded, and ten models list
  in about 2 s (Debug) with none in memory. At most `CadTestUnits.PreloadMax` load at the start, the others at the first click or sight.
- (G1b) `CadAsset.LiftM`: the game raises a model that reaches below its own origin until it stands on the ground (a leg is drawn from its hip);
  it never lowers one (a model drawn above its origin hovers there; the hover tank reaches 0.022 m below it and is raised by that) and never centres it sideways. Proxy, jointed model (`CadPose.Root`), hit box and muzzles
  use the same lift, and so does the stage in its simulation (in its other steps the stage has its own rule, `StagePlayer.Lift`: no pose under the ground). Hit box and muzzles take the scale of the drawing too (`CadAsset.FitScale`, the one rule).
- (G1b) `CadAsset.TryGet` may be called from any thread: one load at a time, one per model; `TryPeek` never waits for a load.
- (G1) Caterpillar tracks (`CadBelt`, sheet records of a belt and its pads) are kept as data; their pads stand still on the belt's
  parent joint, said once in the log, until G4.
- (S1) Light models: `tools/models/simplify_cad.py FOLDER...` (offline Python: `cad_shell.py` = geometry, `cad_files.py` = formats) writes the same three
  files with far fewer triangles into `cadlight/NAME` (gitignored; never into a source folder or `data/`) plus a report, `semplificazione.txt`. Per rigid part (joint,
  static hull, virtual joint, belt pad): solids → details under 1 % of the longest side dropped → exact union with the material as identity → enclosed voids
  dropped → simplified → exact distance both ways (p99 of samples ≤ tolerance, true largest ≤ 2 ×, else a finer try). A solid's tolerance is at most its thickness / 12; where that is finer
  than the model's it is a shell of its own. An open solid, or a failed union's, is kept as it is and reported. Same input = same bytes (glb, sheet, manifest; not the report).
  It replaces only a folder whose report lists every file with the same hash, and only after the new one passed the rules of `CadManifest.Check` (kept in step by hand in
  `cad_files.check`: a new refusal there goes here too). What `team`, `effects`, `markers` name and glowing materials are never dropped as details; a piece named only by a pivot may be.
  Contract: joints, clips, belts and every pad's place are the source's lines; only `pezzo` and `pattino` piece indices are new. Pieces are
  `<joint>/guscio`, `..._squadra` (team), `<joint>/effetto_<effect>_<NNNN>` (one per effect piece, own matrix: `CadJetSet` reads its axes), `<belt>/pattino_<k>/guscio`; the manifest's
  markers become `at:` and its pivots literals, because the pieces they named are gone. `CadLightModelTests` compares
  the small pair in `Fixtures/cad/{sources,light}` and every light model it finds with its original.
- (S3) Levels of detail, offline: `simplify_cad.py --levels` (`cad_levels.py`) writes beside a light model `NAME.lod2.glb`, `lod3`…
  (pieces `[<node>/|<belt>/pattino_K/]guscio[_squadra]`, root = `guscio`; no sheet or manifest per level; effect pieces are merged into their material)
  and `NAME.livelli.txt`, tab separated: `livello N FILE TRIANGLES BONES ERROR_MM OUTLINE_MM` (level 1 = the light model, first), `fermo N JOINT_OR_BELT`.
  The error bounds the distance from the original in every pose: measured both ways, part by part, from samples of what can be seen (14 views; sampled, not the
  exact search of level 1), each sample's distance at rest plus the motions of all the frozen joints and belts above it, added up (a joint's motion counts what
  the joints below it carry further out), plus level 1's own deviation. The outline (rest pose) is the farthest pixel of one silhouette from the other. Joints and belts
  are frozen, those that move least first, while the frozen motions above any point add up to no more than the level's tolerance. Materials: the
  team's, the glowing ones and those with at least 0.5 % of level 1's visible surface keep about that share on every level (0.8-1.25 asked; a large triangle is
  cut into a patch and a ring), the largest one takes what is left, the others may vanish. A glow is painted only where
  level 1 shows it (the whole patch within the level's tolerance, at most 1 % of the longest side): a lamp
  whose share has no such place comes back as its own collapsed solid where it sits on the level; what is still missing is lost, not moved. Read by `CadLevels` (`CadFormatException` on a breach; no table = no levels). Tests: `CadLevelsTests`, `test_simplify_cad.py`.
- (S3) Levels of detail, drawn (Vulkan only; OpenGL draws the model in full): the levels are more `LevelRow`s of the jointed model (gpu.md), up to 6, each with
  `ErrorMm` x scale as its error, so the unit is chosen by the rule of every model (`UnitSelection.LevelAt`): the coarsest level whose error covers less than one
  pixel, with a band of `UnitLod.Band` so that a unit at a threshold keeps its level; the sun's shadow may take a coarser one (error under a texel). `--unit-lod off`
  draws level 1. The sheet, manifest, animator, muzzles and jets are level 1's: a level only brings pieces, put on its nodes by their names
  (`CadAsset.WithPieces`; a level of a general glb names its objects freely and is bound as the model is, by the object's and its parents' names:
  a piece of the model of that name, else an `oggetto` line, else the root). One row of bones a unit serves all levels (`CadMesh.NodeOfBone`: the skeleton's, then the nodes that only a coarse level has pieces on).
  A model without a table is drawn as before; a table that is broken or made from another glb (level 1's triangles differ) gives one warning and no levels.
  The stage chooses by the same rule from the size in its picture, without the band (a picture depends on its time alone). The console prints at load from which
  distance each level is drawn at 1080 lines; `--perf-log` shows the CAD triangles drawn. `CadProxy` still makes the stand-in of all that is not built and solid
  (holograms, wrecks, cargo, hit boxes' muzzles), from level 1.
  Where the light model is found: it is not in `data/`; a `--cad-dir` folder that alone has a table for the name wins over the folder of that name in `data/models/cad/`
  (`CadAsset.Dir`). Tests: `CadLevelDrawTests`.
- (G1) Stage (`--stage`, started by `GameApp.Run` before any unit blueprint or map is read): folder → `CadAsset.Load` (not the session cache: one
  model at a time, freed before the next; with several, one that cannot load is left out with a warning) → `StageProgram`
  (choreography when the manifest has drivers; `JointParade` of the joints without
  one, copies together by name; all of them together; each clip; one model alone: the simulation, below) → `StagePlayer` (the game's own `CadAnimator`, then the parade) →
  `CadStage` (sheet, video through `ffmpeg`, window). A still frames the pose it shows and the rest pose; a running picture frames all that
  its step sweeps, so its camera stands still. Fixed time steps, so a run repeats to the pixel. Who draws a picture stands behind `IStagePicture`: `StageGl` (twice the size, then smaller) or `StageVulkan` (4 samples;
  a tile's size is the window's, which for a file is only a size; the whole model one draw, each corner with its node's number; `CadMesh.Build` keeps the chunks
  for it instead of making raylib's meshes). A picture is read top row first on both. Its shader (`StageShader`, `Shaders/stage.*`) is its own:
  no terrain, shadow map or fog, so the stage judges shape and motion, not the game's look. Limits: thrusters and lights have no effect
  there, health only darkens the paint (below half of it, `DamageRules.Damage`), nothing drives a joint by itself before G2 (a model without `model.json` shows its parade).
  What the user got wrong (arguments, files, `ffmpeg`) is a `StageError`: `Program.cs` prints its line and exits 1, no crash log; any
  other exception is a crash.
- (G1b) The stage's last step, only for one model alone (`all` and `A,B` make no world): `StageFight` runs a real, tiny `SimWorld` (flat ground, fixed
  seed) once, when the program is made: the model's test unit drives a short way, halts with the cube behind it (G6: the turret and the hull come round before the first shot; a hull that would need more than
  `ComeSeconds` of turning has the cube less far round, a large walker turns a degree a second), shoots at the cube until that has lost a third of its health, then the
  cube shoots back. What stays is one `SimSnapshot` per tick; a picture reads the two about its time through `GameSignals`, as the game does, so
  any time gives the same picture in any order. Its ticks fall on whole ticks of the program's clock, by which the animator counts shots. The database holds
  the two units and `armor.json`, no unit file; a test holds that the full database gives the same fight. The sim flies a shot from the blueprint's muzzle,
  the stage draws it from the DRAWN barrel by the game's own rule (`MuzzleMath`, as `EffectsRenderer.Muzzle.cs`). Distance between centres: 2.25 x
  the longest side, at most 0.8 of the shorter range, never touching (the way is shortened so the model does not drive over the target); a unit halts a little before the place it is sent to, so the real one, which picture and console give, is some percent more. The target has no order: with one it would walk when out of range. Limits:
  units aim at the target's ORIGIN, as in the game, so of a drawing whose origin is outside its own box nobody hits, both phases of fire run their full
  15 s and the console line says who missed; a model that can make no unit, or is too long for the simulation's ground (about 400 m: a glb in millimetres), keeps its other steps, with a line that says why; a wrong `test.json` stops the stage.
- (G2) Joint role recognition (`CadRecognize.cs`, `CadRecognize.Rules.cs`): pure, headless, deterministic analysis of a model's glb and kinematic sheet (no hard-coded model names; geometry and kinematics lead, materials confirm, Italian/English path tokens disambiguate). Assigns every joint a `CadJointRole` with score, `CadConfidence` band, reason and optional note (`TurretYaw`, `RemoteYaw`, `GunPitch`, `MissilePitch`, `Recoil`, `BarrelSpin`, `SensorYaw`, `Hatch`, `AntennaSway`, `MountYaw`, `TorsoYaw`, `HeadYaw`, `ArmPitch`, `ArmElbow`, `LegCoxa`/`LegFemur`/`LegKnee`/`LegAnkle`, `SpineYaw`/`SpinePitch`, `Wheel`, `Steering`, `Suspension`, `GimbalYaw`/`GimbalPitch`), proposes virtual recoil joints (axis from the parent pitch joint's rest elevation, travel ~10 % of barrel length rounded to 50 mm, min 150 mm above 750 mm) and 2-axis antenna sway joints (`molla`/`spring` under a slender whip), weapon markers (`w0`..`w3`), team/thruster globs, and drafts a plain-JSON `model.json` validated through `CadManifest.Parse` + `CadManifest.Check`. Roles whose drivers wait for G3 (legs, spine) or G4 (wheels, belts, steering, suspension, torso/head/arms) are reported with notes and left undriven. `--cad-recognize NAME|all [--cad-dir DIR] [--out DIR] [--compare FILE] [--write]` runs headless from `Program.cs` (no window or GPU); `CadRecognize.Compare` checks a draft against a hand-written answer key (`carro_hover/model.json`: 20/20 drivers exact, 9/9 virtual joints, 4/4 marker weapons, 1/1 effects, 1/1 team). Tests: `CadRecognizeTests`.
  Rules of look and weapons. **Barrel** = material `canna`; a model without it says so by name (a metal piece called
  canne / canna / barrel / cannone, long along forward). Not a barrel: what a slide pushes further out from its parent
  (boom, rod), and what turns round and round about an axis across the model (a wheel hub; a spinning gun turns about
  forward). A pitch hinge whose child slides a missile out is a launch ramp, a weapon. **Team colour**: paired side
  panels when the model names them; else accents (`insegna`, red armour), then armour, biggest visible first,
  mirrored and numbered twins together, until 15-25 % of the visible surface.
- (G5) Motion checks (`CadCheck.cs`, `CadCheck.Pivots.cs`, `--cad-check`; what they ask and their limits:
  [CAD_MOTION.md](../CAD_MOTION.md)): headless, on the stage's scale, through the game's own `CadAnimator` and the stage's `Choreography`,
  so a change to the animator is checked by running them. They are not part of the gate: the models of the library are not in git.
- (G3) Automatic walk, any number of legs, no clip and no `model.json` needed: `CadPose.Locomotion` = a `CadLocomotionRig` per (asset, scale), from
  the manifest's `locomotion` roles or else from recognition at load; null = no usable legs or spine. The legs are solved by damped least squares on
  their true axes and limits (`CadLegSolver`), the gait is `CadGait` (header): one cycle for the body advanced by the distance its feet's rest
  points cover, a fixed share per leg, a planted foot keeps its world point. With three pairs or more the walk is a wave, but it cannot start as one
  (some legs would get their first turn long after they are out of reach): it starts as two alternating groups and each leg's turns come a little
  sooner until the wave is formed (`CadLegDef.StartOffset` / `JoinShift`, at most `JoinRate` per cycle; a long body takes about 10 cycles). Limit: `MaxWalkSpeed` is measured per rig (the joint rate cap against
  the fastest joint and the shortest FORWARD stride of all legs, at least `MinHalfStrideShare`: what a leg reaches sideways adds no speed); faster,
  the cycle holds its top rate and the planted feet slip evenly by the excess. Recognized legs (`CadRecognize.Legs.cs`): pitch axes may be tilted
  well off the ground plane, and a side linkage (a strut with its rod, ending off the ground) is a fork, not the end of the leg; it is not
  driven, it rides on the link it hangs from, so its two ends can part as the leg moves.
  A leg's stride is what it can walk without a break, not only reach point by point from rest: one where the solver would change pose on the way
  (error, or a joint turning far more per unit of travel than at the start of the stride) is cut short at load.
  Every threshold of the rig scales with the model (`NearAnchorM` x scale): the stage builds it at scale 1, the game at the unit's fit
  scale, and both get the same legs and spine. Client only, no drawing code. Limit: a biped whose legs have no coxa cannot keep a planted
  foot still in any turn (its legs only move in their own planes).
- (G3) Slopes: the unit matrix carries the game's lean (`PoseRules.Lean`, 85 % of the tilt), so a long body's end feet sit higher or lower than it
  holds them (`CadLegState.Raise`). The rig measures the stride left at those heights (`CadLegDef.HeightShareZ/X`); the gait shortens strides,
  steps up to `SlopeRateShare` faster and lowers the lift. A long body's spine brings the raise down (below). Beyond what a leg folds (end
  legs, roughly raise 0.14 of its length) feet slip and miss their points.
- (G3) Place in the animator: a leg joint's base value (L0) is what the gait asks instead of rest, so an explicit driver of the manifest wins over
  it and clips and held values go on top. Order: the nodes not below a leg (parents first), `CadGait.Step`, then the legs and what hangs from them
  (`AfterLegs`). The unit's `CadLocomotionState` lives and is pruned with its `CadUnitState`, stops in a pause and is set again on a seek.
  `CadAnimator.Ground` = the ground's height, null = flat at the unit's own. Spine joints take their L0 from `CadSpine` in the first pass, so
  the legs hang from the bent body; a rig with a spine and no legs bends too.
- (G3) On the stage legs alone are enough for the choreography and the standing height is constant in it and in the rests (a height taken
  from each pose would make the body hop). The script is paced for the legs, so planted feet hold: top speed no more than `MaxWalkSpeed`, start
  and stop twice as long, no lean in either or in the turn, and a turn only as fast as `CadTurnPace` allows (the body slows in it, it lasts
  longer, a long walker turns by less than a quarter). A model without legs has the script unchanged. Limit: after its turn a bending body
  unbends at top speed and some rest points outrun the feet for a moment: up to 1.2 % of a leg's slide in the stop
  (`CadStageWalkTests.SpineStopLimit` 1.25, everywhere else 1).
- (G3) Spine (`CadSpine`), bent before the legs are solved. Yaw: segments behind the middle one take the heading the body had
  there (history against distance covered: same at any frame rate), those ahead bend as the path turns; a body that stands keeps
  its bend, and so does one that turns in place (it turns as it is: the yaw arc of the simulation is the body's as drawn); the bend moves the tip no faster than the walk. Pitch: each segment's far end is held at its straight height over the
  ground. Straight yaw is measured (a model may be modelled curled). Known limit: a long body's joints turn a few degrees a second at most,
  so it looks stiff. Known limit: on 30 % slopes a long body slides or sinks a foot
  up to 2.14 % of the leg (test `StraightSlopesUnderALeaningBody`).
- (G3) Terrain in the game: both renderers (`UnitBones.Jointed`, `UnitRenderer.Cad`) set `CadAnimator.Ground` to the map's height for a land unit
  (`PoseKind.Ground`); any other kind, and the stage, stand on the flat of their own height.
- (G3) Speed in the game: the legs walk no faster than `MaxWalkSpeed`, so a test unit with legs takes its speed (`WalkSpeedShare` of it,
  0.30-0.65 u/s for the four lab models) and its turn rate (`CadTurnPace`) from the rig (`CadTestUnits.Legs`). The owner accepted on
  2026-12-28 that long bodies turn very slowly (centipiede_eroe 0.8 deg/s). Limit: nothing paces another unit drawn with such a model
  (`--model-swap`), whose planted feet are dragged; nor the start and stop of a test unit in the sim.
- Frame (`CadFrame`): CAD +X forward, +Y left, +Z up (glb in metres, sheet in mm and degrees) → model frame
  (x, y, z) = (Y, Z, X) (`ToModel`, the permutation `P`, det +1): model +X = the unit's left, +Y up, +Z forward.
  The glb root's −90° X rotation (CAD Z-up → glTF Y-up) is checked (`IsExpectedRoot`) and then ignored; a piece's
  matrix = node transform (relative to the root) · P · S(s) (`PieceToModel`, row vectors: transpose for raylib).
  Scale (track C decision D9): `FitScale` = min(Visual.Size X / fit box width, Size Z / fit box length), the fit box
  = the pieces of no joint (`fitBox: static`) or all pieces (`all`).
- Kinematic sheet (`KinematicSheet`): tab-separated UTF-8 lines, `#` = a comment (the first one = `Title`), numbers
  with a decimal point read with the invariant culture: `giunto NAME PARENT|- rotazione|traslazione "PX PY PZ"
  "DX DY DZ" REST MIN MAX` (pivot and axis = one field of three numbers), `pezzo INDEX JOINT`, `clip NAME DURATION
  0|1`, `chiave CLIP JOINT TIME VALUE lineare|morbida`. Joints come out parents first (`ParentIndex`), axes
  normalised, keys sorted by time per (clip, joint) as `Tracks`; pieces without a `pezzo` line are the static hull.
  Refused with the line number: an unknown record, kind, interpolation or cyclic flag, a wrong field count, a number
  that does not parse (a comma) or is not finite, a name with spaces round it, a zero axis, MIN > MAX, REST outside,
  a duplicate joint / piece / clip, a piece index outside the glb, an unknown or cyclic parent, a piece of an unknown
  joint, a key of an unknown clip or joint, a key time outside [0, DURATION], two keys at one time.
- glb subset (`GlbReader`, pure C#): glTF 2.0 binary, one JSON chunk + an optional BIN chunk, one buffer = the BIN
  chunk, one root node (the scene's, or the only unreferenced node) without a mesh, nodes with TRS or `matrix`, a
  mesh node per piece named `<material>__<NNNN>__<path>` (`GlbPiece`: index, material, path, node transform,
  positions + normals + int indices, `FaceVertexStart` / `FaceIndexStart` per primitive = per B-rep face); triangle
  primitives with float VEC3 POSITION + NORMAL (TEXCOORD_0 ignored), indices UNSIGNED_BYTE / SHORT / INT or none, any
  byteStride. Refused (a `CadFormatException`, an `IOException` whose message reads `file: where: what`): bad magic,
  version ≠ 2, a wrong length, more chunks, `extensionsRequired`, an external or second buffer, sparse accessors,
  non-triangle modes, no NORMAL, unknown component types, an accessor past its view, an index past its primitive,
  not whole triangles, a non-finite number, a cycle in the node tree, a name that does not parse, piece indices not
  0..N−1 once each, a root rotation other than −90° X. The file is read once (28 MB) and the JSON parsed in place.
- Manifest (`CadManifest`, `model.json`, format 1; plain JSON in the sheet's language: names, CAD frame, mm, degrees):
  `name`, `fitBox`, `fallbackShape` (the procedural shape drawn when the asset cannot load), `materials` (sheet
  material → palette entry: `hull`, `hull_dark`, `dark`, `metal_light`, `barrel`, `black`, `hazard`, `glow_warm`,
  `glow_energy`, `glass`), `team` (path globs in team colour), `virtualJoints` (extra joints the sheet lacks: recoil,
  antenna sway; a piece moves to one only from a joint the new parent descends from), `markers` (`w0`..`w3` = the
  blueprint's weapons: `top:PIECE`, `tip:±x|±y|±z:PIECE`, `tips:...`, (S1) `at:X Y Z:JOINT` = a point already measured, mm, that moves with that
  joint, virtual ones too, `-` = the static hull), `drivers` (joint → `weapon:N:yaw|pitch`,
  `weapon:N:recoil:B`, `scan:PERIOD:AMPLITUDE[:PHASE]`, `state:hatch[:OPEN]`, `sway:A`, `spin:RATE`, `fixed:V`,
  `rest`, `clip:NAME`; `A | B` = B while weapon aim A is inactive, one level), `effects` (`thrusters`, `lights` →
  globs), `clips` (`onBuilt` → a sheet clip). Globs: `*` = within one path segment, `**` = whole segments, any
  number. `Parse` refuses unknown or repeated keys at every level and bad values; `Check(glb, sheet)` refuses a used
  material without a palette entry, a material key neither used nor a library slot, a glob that matches nothing, a
  marker on a missing piece (exact paths), a virtual joint whose name is taken or whose parent is unknown (or
  declared later), a driver of an unknown joint, an unknown clip. `CadAsset.Load(name)` reads the files of
  `data/models/cad/<name>/` and checks them together (also the name in `model.json`, when there is one, against the folder).
- The hover tank `carro_hover` (imported 2026-12-16, OCCT 8.0, quality `fine`): 148 pieces, 694,156 vertices,
  739,500 triangles, 11,727 primitives, 8 materials used, 28.0 MB read in ~0.3 s; 11 joints, 98 piece lines, 3
  clips, 55 keys; static hull 12.2 × 8.23 m → 0.2187 u/m for Size [1.8, 1.0, 2.7]; the first `model.json` has the
  materials, the team glob `*/sponsone` (C2; C1 also had `torretta/bustle`: 29.9 % visible), fit box `static`, fallback
  `nitrous`, `standIn` `uef_t2_amphibious_tank`, drivers `weapon:0:yaw` / `weapon:0:pitch` of the turret and barrels (C2).
- Tests: `CadReaderTests` (the real asset's numbers and names, the frame: left remote at +X, the main barrels past
  the hull's nose at +Z, the hull bottom at 0.525 m × s; a synthetic one-triangle glb in TRS / matrix / no-index /
  UINT forms; each refusal), `CadSheetTests` (the tank's sheet, parents first, the same numbers under a
  decimal-comma culture: the solution runs with `InvariantGlobalization`, so a cloned culture stands in for it-IT;
  each refusal with its line), `CadManifestTests` (the tank's manifest checks, globs, points and driver strings, each
  refusal of `Parse` and `Check`).
- (C2) Drawn at rest. `CadAsset` (`CadAsset.cs`, moved out of `CadManifest.cs`): the three files + the pose tree
  (`CadNode`: 0 = the static hull, then the sheet joints, then the virtual joints; `NodeOfPiece`, `TeamPiece`),
  `FitScale`, the session cache `TryGet` (one warning per failed folder, `Warnings`), `FallbackOf` (lenient
  `fallbackShape`), `Names()`, `VisibleShare` (software depth buffer from top + 4 sides: the team share; `*/sponsone`
  = 22.2 %). `CadMesh` (`CadChunkData` / `CadChunk`): per node whole pieces packed greedily into chunks <= 65,535
  vertices (by faces past that), `MeshBuilder.Unskinned` (`MeshBuilder.Indexed.cs`: Plain, no skin, no AO; `AddIndexed`,
  `AddVertices`, `ColorAt`, `NormalAt`), uploaded once per (folder, scale) in
  a static cache; `World[node]` = identity at rest (C3 fills it per unit). `CadProxy` (`CadProxyResult`): grid clustering keyed
  (group, colour, normal axis, cell) at the finest cell whose total fits 65,535 (the bounds kept by snapping to the
  group planes), body / turret (node driven by `weapon:0:yaw`, turret space) / `barrel0` on Pitch (node of
  `weapon:0:pitch`). `UnitModels.Cad.cs`: shape `cad:NAME`, `DrawnShape` (switch off or a failed asset = the fallback,
  the switch off never reads the asset), `Builders` = the proxy, `UnitModel.Jointed`, `CadRadius` (a bound at every
  pose: each node's pivot chain + its farthest vertex), `CadPalette`, `--cad-info`. `UnitRenderer.Cad.cs`: `CadFor`
  (live built units of the snapshot only: ghosts, cargo, deaths, holograms draw the proxy), `AddCad` (one instance per
  node and unit, `World[n] * unit matrix`), `DrawCad` in the shadow and lit passes, `PreloadCad` (GameSession), a swap
  (`UnitModels.SwapVersion`, `SetSwap`) or switch change rebuilds the touched models; `--cad on|off` (`CadPresetOn`:
  Medium+), perf-log `cad Nk (N cad units)`. All of `UnitRenderer.Cad.cs` is gl's path; on Vulkan the same model is one of
  `MeshPool` with the bones of its `CadSkeleton` (gpu.md "Jointed CAD models"). Tests: `CadModelTests` (chunks, nodes, team share, proxy bounds and
  parts, `Builders`, the model faces +Z like every unit model, fallback). Cost, printed not gated until C7: 739k
  triangles and 21 draw calls a model; 1 / 10 / 50 units at 1920x1080 = 183 / 84 / 27 fps (GPU bound; gl). Vulkan is bound by the vertices too and
  slower on them: 30 of the hover tank at 1920x1080 = 20 fps against gl's 33 (2026-12-27, one run each, shared machine; the processor 1.6 ms against 2.6).
- (S2) **Game skeleton** (`CadSkeleton`, made once an asset; `--cad-skeleton`): the animator poses every node, and a node's matrix holds its
  parents', so a bone is a node chosen. A node without pieces has none (two joints on one pivot, the inner one empty, are one bone). A rotation
  joint whose pieces are round about its axis is welded to its parent's bone (`CadRoundness`: turned surface within 0.5 mm, twice the chord error
  of the library's "fine" export, normals within 15°, each material and team paint apart). Muzzles, jets, markers and `CadDebug` read all nodes.
  Limits: the tolerance is absolute, 0.5 mm in CAD units, so on a model a few centimetres large a detail of that size is welded too. On the
  ten models nothing is welded (spokes, holes) and every joint has pieces, so bones = nodes there. Tests: `CadSkeletonTests`.
- (S2) **Belt channels** (`CadChannels`): derived from geometry, one a belt; only joints that turn all round are
  wheels; a wheel's ratio is 180 / (π R) with R its own radius, since the sheet's path cuts inside the wheel's circle with its straight runs. The contract with G4: roadmap2/track-C-simplify.md section 4.
  Tests: `CadChannelsTests.cs` (part of `CadSkeletonTests`).
- (C3) Poses, clips and the debug tools. `CadPose` (pure maths of a model at a scale): `Pivots` / `Axes` per node in the
  model frame; `Compute(values, world)` = per node, parents first, the joint's motion about its rest pivot (value − rest:
  a rotation round the axis, or mm along it) · the parent's matrix, so rest = identity; `Limit` clamps to MIN..MAX, an
  all-round joint (a range ≥ 360°, `Wraps`) wraps into it; `Blend` goes the short way round on an all-round joint; `Point` = a CAD
  point (mm) of a node in this pose. `CadClip` = a sheet clip bound to the nodes, sampled like the library's
  `Traccia.valore` (the mode of the key at a segment's start; smoothstep or linear; tracks never wrap, `TimeAt` loops).
  `CadMarkers` / `CadMarker`: the manifest's points → mm + the node they move with: a literal, `at:` (S1: a literal bound to a joint's node), `top:` / `tip:` (the box
  centre of the rest vertices within `BandMm` 10 mm of the extreme, at the extreme), `tips:` = the same per connected solid
  of the piece, then split into groups of triangles that overlap across the axis: one round mouth = one tip (w1, the
  tilted launcher: 6; w3, the roof launcher: 4); `CadNode.PivotMm` of a virtual joint resolves through it. Nothing uses the weapon markers yet (C4).
  `CadAnimator` (`UnitRenderer.CadAnim`, headless, main thread) gives the joint values of a unit each frame, in layers: L0 rest;
  L1 / L2 = C4's place (drivers, recoil, sway: the marked line of `Animate`); L3 the clip asked for (`CadClipRequest`: a
  loop, held at T s, `Here` = held where it is), over the joints it keys, its weight ramping over `BlendSeconds` 0.25 s;
  the values held by `--cad-pose`; the limits. Requests: per unit (`Play(index, gen, r)`), or per model
  (`Play(model, r)`: units to come included, single requests forgotten); `Forced` (`--cad-clip`, the studio) wins over both at full
  weight, without a ramp. Another clip starts once the one playing has faded out; loop ↔ hold of one clip does not ramp.
  State (`CadUnitState`) per unit index + generation, dropped 20 ticks unseen (`PruneTicks`). Time base = the interpolated snapshot
  tick (`UnitRenderer.CadTick`: across the whole gap of two snapshots, 0.1 s a tick), so a pause freezes the joints and a
  replay's speed carries them; a first sight, a rewind or a jump of more than 10 ticks (`JumpTicks`) starts at the target. Cost, printed not
  gated: the pose of the tank (12 nodes, 11 tracks) 1.6 us per unit and frame in Release, no allocation
  (gated, `APoseIsCheapAndAllocatesNothing`). In a game the drivers of the next point move the joints.
  `CadDebug`: the specs of `--cad-pose JOINT=V[,...]`, `--cad-clip NAME[@T]`, `--studio-clip`; `Problems` (an unknown joint or clip
  with the names the model has, a value outside the limits: `cad: WARNING ...` when the model loads); `--cad-joints` (pivot
  dots, positive axes, a column of "name value" right of each of the first 4 units, virtual joints in pink).
  Proof: `tools/models/cad_golden.py` asks the owner's library itself for 409 clip values and 128 points of 8 pieces in
  4 poses (`Fixtures/cad/carro_hover.golden.txt`; largest errors 1.9e-6 and 0.0007 mm, tolerance 0.005 mm). Tests:
  `CadPoseTests`, `CadClipTests`, `CadAnimatorTests`, `CadDebugTests` (specs, problems, console verb, clip requests).
- **Drivers, aim, posed muzzles and secondary motion** (C4): `CadDrivers.cs` evaluates the manifest's `drivers` per joint: `weapon:N:yaw|pitch`,
  `weapon:N:raise:V` (V while weapon N is engaged: missile weapons report a flat pitch), `scan:PERIOD:AMP[:PHASE]` (plus a share per unit, so a
  group does not scan in step), `spin`, `fixed`, `rest`, `clip`; `A | B` = A while its weapon is engaged (`WeaponView.Engaged`), else B; a weapon the
  blueprint lacks = the fallback, or rest. `CadAim` turns a weapon's world yaw / pitch into a
  joint value in the frame of the joint's parent of this frame (stacked joints, hull tilt); the value is the angle from ahead, the rest is not subtracted; a
  pitch joint takes the elevation, not a projection, or it would go over the vertical while its mount still turns. `CadAnimator.Animate` works
  joint by joint, parents first: rest, L1 (`CadDrivers.Step`: at the driver's rate, 90 / 60 / 40 °/s, after a change of source or while the angle is
  outside the limits, then exact), L2 (`CadDrivers.Add`: what a recoil or a sway adds), the clip, held values, limits, matrix. `CadMuzzles.cs` records the marker tips (`markers` w0..w3) of every
  CAD unit while it is added, `UnitRenderer.TryMuzzle` returns them ("Shots leave the barrel tip"). `CadMotion.cs` (pure) is the secondary
  motion, on virtual joints of the manifest: `weapon:N:recoil:B` slides barrel B back by `UnitRig.Recoil` (0.05 s out, 0.45 s home; 650 mm the
  main barrels, 150 the remotes; toward the limit farther from rest, above or below, `CadDrivers.RecoilTravel`) at the shots whose turn it is, by the effects' own counter; each joint keeps its last two shots, so a fast gun
  fires one barrel while the other returns. `sway:AMP`, one driver per sway joint: an exact damped spring (1.5 Hz, ratio 0.25) kicked by the
  change of velocity of the antenna's foot in the world (hull, turret and tilt in one), on its own clock (`MinStep` 1 ms). `state:hatch:OPEN`:
  open after 4 s (+ up to 1.5 s per unit) still and without a target, shut at once else and after a seek. `clips.onBuilt` plays once on
  a unit seen under construction (`SeenBuilding`; the tank has none). `effects.thrusters`: `CadJets.cs` records emitters, `EffectsRenderer.Cad.cs`
  draws a glow, its light on the ground (camera < 220 u) and puffs of dust, mist over water (< 120 u), stronger with speed; it counts the ticks
  drawn, not frame time, so nothing puffs in a pause or a hold. The tank: 21 nodes, 27 unit draw calls. Tests: `CadDriverTests`, `CadMotionTests`.

## Hitboxes from the models (owner session 2026-12-16, outside the plan: `Rendering/HitboxFit.cs`, `Rendering/HitboxOverlay.cs`)
- `HitboxFit` makes `data/hitboxes.json`, the boxes the sim's shots hit (combat.md "Hitboxes"):
  `dotnet run --project src/Rts.Client -- --export-hitboxes [FILE]` (no window, ~4 s, 180 base units, 35 with 2-3
  boxes). Per unit: the triangles of `UnitModels.Builders(bp)` (body + turret at every pivot; barrel parts =
  `RigChannel.Pitch` / `Recoil` left out, a barrel is no target; untagged barrels (ArtilleryTurret, Mavor,
  uef_t3_mobile_artillery) are cut by the trim), above y = 0 (ground / waterline), sampled onto a grid of 32 cells
  along the longest side, each XZ column filled from its lowest to its highest cell. One box round the cells, trimmed
  at each end but the bottom while the end slab holds < 12 % of the fullest slab (antennas, masts, untagged barrels),
  at most 4 % of the part's cells per end. A unit ≥ 5 long or wide tries splits along Y, Z, X (least summed volume,
  each part ≥ 10 % of the cells) and keeps one that fills ≤ 80 % of the volume it replaces, up to 3 boxes; a split
  half never trims at its seam (else the slab past the seam would be in neither box). Final faces close on the
  sample points; a face on a cell plane (seam or trim) reaches `SeamOverlap` = 2 cm past it, so the file's 0.01
  rounding never opens a gap. Our models are ~1.5-2× FAF's SizeX / Z (the game's scale): the boxes follow the drawn
  models. Known: the Monkeylord is one box round its whole leg span (the legs reach the full extent at the bottom).
- `HitboxFitTests` fails while the file differs from what the models give: after a model change re-run the export
  (DEV_GUIDE "Making a unit model").
- `HitboxOverlay`: the edges of every unit's boxes through the models (no depth test), in the sim's frame (snapshot
  position, elevation, hull heading; no tilt or bobbing); main box yellow, others orange, a cross at the aim point.
  On with `--hitboxes`, Ctrl+F8 (`Hotkeys.Hitboxes`) or the sandbox Tools tab's VIEW → Hitbox button.

## Shots leave the barrel tip (owner session 2026-12-15, outside the plan; client only but two cosmetic sim fields)
The owner saw shots start "from a random point" instead of the barrel tip. Two causes: a projectile fired in tick T
stands at the sim muzzle in snapshot T, and the plain interpolation `Pos - Vel · (1 - alpha) · tick` drew it a whole
tick of flight *behind* it (behind the tank, under the ground for arcs); and the sim muzzle (unit centre at
`CombatCatalog.MuzzleHeight`, flash a little forward) knows nothing of the model's barrels.
- `Rendering/MuzzleTips.cs`: `MuzzleTip(Tip, Pivot, Pitches)` in turret space; `MuzzleTips.Find(MeshBuilder turret)`
  takes the turret's `barrel*` parts on the Pitch / Recoil channel (else the whole turret mesh), the faces within 3 %
  of the z extent from the front, grouped by overlapping x spans (one round barrel = one tip, twin barrels = two;
  ≤ `MaxTips` 8, sorted by x); `World(tip, turret, pitch, pitched)` (turret = the turret's world matrix) raises a Pitch part's tip like the rig.
  `UnitModels.Builders(bp)` (upload-free; `Build` = materials scope + `Builders` + upload + `Rig`) finds them
  **before** `FinishModel`, so enhancement attachments on a commander's turret are no barrels → `UnitModel.Muzzles`
  (empty = no weapon turret: the effects keep the sim muzzle). `MeshBuilder.Indices` exposes the triangles.
- `Rendering/UnitRenderer.Muzzle.cs`: `AddUnit` records, per slot, the pose each drawn weapon turret had this frame
  (`RecordMuzzlePose`: generation, body matrix, turret basis, near = drawn with parts); `TryMuzzle(cur, src, weapon,
  barrel, out tip)` = that pose + the weapon's pitch (as `AddTurretParts` draws it) → a world tip; false when the unit
  was not drawn (culled, submerged, cloaked, icons), has no tips, or the weapon aims more than `MuzzleYawTolerance`
  (0.35 rad) away from the drawn turret. Poses live from `UnitRenderer.Draw` to `EndMuzzleFrame` (the effects draw
  after the units in `GameSession.Frame.cs`).
- `Rendering/EffectsRenderer.Muzzle.cs`: `BeginShots` (fresh shots = ids above every id of the previous snapshot,
  only when ticks are consecutive; a rewind clears), `AtMuzzle` (MuzzleFlash / Overcharge / Beam events with a
  `Source` move to the tip), `ShotPos` (a fresh shot is held at the tip for its spawn tick; then it flies on the sim
  path plus the offset tip − sim muzzle, faded out over `MuzzleMath.FadeLength` of flight = 6 × the offset, 2 u ..
  half the range, smooth step `OffsetShare`), `EndShots`. Barrels take turns per (unit, weapon)
  (`MuzzleMath.TakeBarrel`: each projectile or instant beam takes the next barrel, a flash or a continuous beam pulse
  the barrel of its tick's first shot); `MuzzleMath.Fired` peeks that turn for the recoil of the CAD barrels (`UnitRenderer.LastShot`,
  never a second counter; the weapon's `ShotTick` stands in only for shots the effects missed). **Streak cap:** `QuadBatch.Streak` draws behind the head, so a shot at the tip
  would streak back through the barrel and turret: `DrawProjectile(..., tail)` caps every streak at the way flown from
  the tip (`MinTail` 0.25 at the tip; free from `TailFree` 8 u). `MuzzleMath.FromBarrel`: torpedoes, bombs, tactical
  and strategic missiles and interceptors keep the sim muzzle (tubes, bays, silos).
- Determinism: the sim only fills `EffectEvent.Source` / `ProjectileView.Source` (not saved, not hashed); all the
  rest is client drawing. Tests `MuzzleTipsTests` (T1 tank one pitching tip, the Nitrous two, every weapon turret of
  the db has tips, commander variants = the plain commander, `World`, barrel turns, fade, `FromBarrel`). Visual check:
  `--sandbox --exec "fog off; spawn tank 1 me at 140,56; spawn uef_t1_power_generator 1 enemy at 150,56" --camera
  147,56,12` (flat open ground of the default sandbox map), optionally `--model-swap uef_t1_tank=nitrous` (twin barrels).

## Unit detail textures and materials (owner session 2026-11-17, V3; client only)
- Images and algorithms on model surfaces: hand skins, opt-in per face (the Fatboy), and with unit materials on an
  automatic skin on every other face, baked AO and PBR-lite lighting with the biome's sky light. With `--detail off`
  and `--materials off` a unit model is drawn exactly as before both.
- `Rendering/MeshBuilder.Skin.cs`: `Skin` (detail layer + 1, tile size in world units, rotation, anchored at the
  face's corner, paint mode) and the skinned-face path of `MeshBuilder` (`Skin` = default skin, `MapSkin(colour, skin)`
  = a palette becomes materials). (Owner session 2026-12-12) `MeshBuilder.Plain` = a builder whose faces take no automatic
  skin (smooth painted faces; AO, tone and hand skins still apply): a model's choice, the Nitrous. A skinned face uploads per vertex `texcoord` = planar UV on the face (world units),
  `texcoord2` = (layer + 1, ±1 / tile, negative = paint mode), `tangent` = distances to up to four edges of the face
  polygon (linear on the face, so the interpolated value is exact). Bigger polygons are split into fan triangles that
  each keep the four edges they can be near (`MeshBuilderSkinTests`). Meshes without skinned faces upload none of these arrays.
- `Rendering/DetailTextures.cs`: `DetailLayers` (pure: the layers of `data/textures/units/detail.json`, `Index(name)`
  for skins, shader mode of each layer's alpha, bump depth by class) and `DetailTextures` (the atlas
  `data/textures/units/detail.png`, 512 × 512 layers stacked vertically, as one GL_TEXTURE_2D_ARRAY with mipmaps and
  8x anisotropy on texture slot 8, by raw GL like `PostFx`; `Bind` sets `detailTex`, `detailOn`, `layerMode[]`,
  `layerBump[]`, `layerRivet[]`, `wearLayer`, `grimeLayer`). CLI `--detail on|off`. The atlas and its tools:
  DEV_GUIDE "Texture library and detail atlas".
- Atlas channels: R = albedo detail (mean 0.5), G = height, B = cavity, A = a mask whose meaning is the layer's
  `alpha`: wear (bare steel shows, strongest on team paint), emissive (on glow faces only the mask glows), decal (cut
  out below 0.5), or, in paint mode, the face colour over near black (hazard stripes).
- Unit shader (`Shaders.Units.cs`, `applyDetail`, only for faces with a skin while `detailOn`): albedo detail and
  cavity; bump from the height channel and fake bevels from the edge distance, both through the surface gradient
  (Mikkelsen 2010, screen derivatives: no tangents stored); rivet rows 0.1 inside the nearest edge of quad faces of
  `panels_large` layers (the neighbouring edge's distance is the coordinate along it); worn bright edges and chipped
  paint; grime streaks on walls and dirt toward the ground; a lower specular weight. Bevels and rivets fade out below
  about a pixel, so far units do not shimmer.
- Unit materials switch: `UnitRenderer.MaterialsOn` (`UnitRenderer.Materials.cs`): CLI `--materials on|off` wins over the
  preset (`UnitMaterials.PresetOn`: Medium and up on; Low = the pre-materials path at today's cost); a change drops the
  built models, they rebuild lazily. The file also sets the material uniforms (`matRough[]`, `matMetal[]`, `matStyle`,
  `autoScale`).
- `Rendering/Materials/UnitMaterials.cs` (pure, `UnitMaterialsTests`): `MaterialStyle` (Uef, Cybran) of a model,
  `MaterialKind` of a vertex colour (Metal, DarkMetal, Team, Glow, Glass, Tread: the material tag in alpha, with the
  appended tags `TagDark` 200, `TagGlass` 210, `TagTread` 220, then the colour value), `Facing` (top / side / bottom)
  and `For(style, kind, facing, area, maxDim)` = the face's `AutoSkin` (layer, fallback layer, tile in world units,
  surface class): big metal faces `heavy_plates` (UEF) / `angular_plates` (Cybran), small ones `panels_fine` /
  `octa_panels`, team colour `paint_wear` in big clean shapes, dark metal `louvres` / `ribbed`, treads `track_links`,
  Cybran glow `circuit`, bottoms `metal_grain`, glass none; tiles scale with the model's longest side (`PanelTile`,
  `PlateTile`, `DetailScale`). `Surface(class)` = roughness and metalness of the class.
- Automatic skins (`MeshBuilder.Skin.cs`): builders created inside `BeginAuto(style, maxDim)` (`UnitModels.Build` with
  materials on) give every face without a hand skin texcoord2 = (-(layer + 1), 1 / tile) and, when wider than
  `AutoEdgeMinWidth`, edge distances. The shader projects them in object space (`vObj` / `vObjN`: triplanar, three
  `textureGrad` fetches, weights under 0.02 skipped) and runs `applyDetail` with the model's `autoScale`, plus a
  crease line inside the fake bevel (edge darkening). Hand skins keep priority and their planar path.
- Baked AO (`Rendering/Materials/UnitAo.cs`, pure, `UnitLightTests`): `MeshBuilder.BakeAo` (called by `Upload`,
  materials on only) rasterises the builder's triangles into a voxel grid (32 cells along the longest side) and marches
  32 fixed cosine rays per unique (half-cell position, normal) vertex up to `RadiusFor(maxDim)`, in parallel chunks;
  the occlusion rides in the fraction of texcoord2.x (`Pack` / `Unpack`: |x| = code + 0.25 + 0.5 × occlusion, a
  fraction under 0.2 = none). Cached with the model (349 models: 0.85 ms each in Release).
- PBR-lite (materials on; off runs the old lighting code verbatim): diffuse albedo × (1 - 0.75 metal), GGX sun with
  Schlick Fresnel from the class's roughness / metalness, worn edges turn to bare steel (metal 0.85, rough 0.32), AO on
  ambient and specular; ambient = the biome sky's SH9 irradiance, reflections = a 6 × 32² prefiltered sky cube
  (6 mips, roughness = mip / 5). `Rendering/Materials/SkyLight.cs` (pure: analytic sky radiance from the biome's sun
  and ambients, `Project` to SH9, `ToIrradiance`, `Prefiltered`, `BuildCube`); `SkyLightGpu.cs` rebuilds the SH and
  the RGBA16F cube when the `Atmosphere` sun or ambients change and binds them on texture slot 11 in
  `Atmosphere.Apply`. The `skylight` chunk (`Shaders.Lit.cs`: `skyIrradiance`, `skySpecular`, `skyAmbient`, `ggxSun`,
  `materialKind`) is included by the unit, wreck (`PropRenderer`), cloak and submerged shaders, so every lit unit
  surface reads one per-biome sun and sky. Glow faces feed the frame pipeline's bloom.
- Far path: beyond ~110 u (dithered 100-120) automatic skins take one fetch on the dominant axis (no bevels) and
  reflections come from the SH only; LOD meshes (no texcoord2) take the PBR lighting without detail or AO.

## Unit parts and animation (V5, client only: `Rendering/UnitRig.cs`, `MeshBuilder.Parts.cs`, `UnitModels.Rigs.cs`, `UnitRenderer.Parts.cs`)
- Parts: a model builder marks the faces of a moving piece with `MeshBuilder.Part(name, v0, channel, pivot, amount)`
  (`MeshBuilder.Parts.cs`: `PartMark` = the vertex range [v0, VertexCount) + channel, pivot, amount, knee / foot of a
  leg). At the end of `UnitModels.Build`, after the full meshes are uploaded (the far and LOD path, AO baked on the
  whole model), `UnitModels.Rig` (`UnitModels.Rigs.cs`) splits the marked triangles off (`SplitOff`) into one
  `InstancedMesh` per `UnitPart` (`UnitModel.Parts`: name, mesh, channel, pivot, amount, `OnTurret`, leg bones) and
  uploads the rest as `UnitModel.BodyNear` / `TurretNear`: near and far looks match at rest. A model without marks has
  no rig and keeps its meshes and cost. Legs and treads of structures and ships are not split (they never move).
- Families (marked once in the shared builders, never model by model): tank turrets (`TankTurret`: `barrel0`
  Pitch, recoil 0.07 l), legged units (`MechLegs`, `CyLeg`, `CyMonkeyLeg` via `MarkLeg` / `NameLegs`: `leg_l<n>` /
  `leg_r<n>`, gait shares, `UnitModel.LegCycle`), aircraft rotors (`UnitModels.Rotor`: gunship, transports),
  tracked units (`UnitModels.Tread` on `Tracks` / `CyTracks`: `tread_l` / `tread_r`, faces of tag
  `UnitMaterials.TagTread` 220 = the `track_links` layer), factories (`FamilyPart`: `arm<n>` = the UEF roof crane or
  the Cybran nanolathe arms, `light<n>` = the UEF tower lights) and mass extractors (`FamilyPart`: `piston<n>` = the
  UEF corner pistons, the Cybran core column).
- Channels (`RigChannel`, append only): Yaw (turret yaw of a weapon), Pitch (barrel elevation), Recoil (slide back
  after a shot), Spin (rotors), Leg (gait + ground IK), Tread (a shader phase from the distance travelled), Work
  (factory arm: slides ±amount along z while the factory builds), Blink (build light: flashes while it builds), Pump
  (mex piston: lifts by up to amount while not paused; the pivot's bearing sets each piston's phase). Every channel is
  driven from snapshot data only: `SimSnapshot.Weapons` (core.md "Snapshot": yaw, pitch, `ShotTick`), positions and
  headings of two snapshots, `WorkMode` / `WorkProgress` / `UnitFlags.Paused`, the terrain height, the game time.
- `UnitRig` (pure, `UnitRigTests`): `SinceShot`, `Recoil` (kick back in `RecoilKick` 0.05 s, eased return in
  `RecoilReturn` 0.45 s), `LerpAngle`, `Spin`, `GaitPhase` (one cycle per stride of distance walked, so feet do not
  slide), `Foot` / `FootGround` (stance on the ground, a foot on a bump stays below its hip), `Knee` / `LegPose`
  (two-bone IK, bones rigid), `GroundPlane` (a walker stands on the plane of 4 samples a foot span away, not on bumps
  under its body), `ClimbPitch` / `HoverTilt` (aircraft), `TreadPhase` (distance wrapped at `TreadWrap`),
  `WorkSlide` / `LightOn` / `PumpLift` / `PartPhase` (structures), `About` (a part matrix about its pivot, then the
  parent's).
- Drawing (`UnitRenderer.Parts.cs`): a unit is near when anim is on, its model has parts, it is not a hologram / LOD
  and the camera is within `AnimNearDistance` 110 u; a near unit draws `BodyNear` / `TurretNear` + each part's
  instance (per-slot `Motion` keeps the distance travelled for the gait and the treads; `FitWalker` tilts a walker
  onto `GroundPlane`); everything else takes the rigid path unchanged (the LOD path included). Draw calls grow by
  the part meshes in use (one per part per model, instanced); `--perf-log` prints the average unit draw calls. `--gfx vk`
  draws the same rigs by the same rules from one buffer of bones, no draw more: gpu.md "Moving parts".
- Tread scroll: tread parts are wide meshes (`InstancedMesh(mesh, wide: true)`, `InstanceDataWide`: + `Data2` at
  attribute location 15, stride 96 bytes; other meshes leave location 15 disabled = (0,0,0,1)). `Data2` = (phase,
  1, half track height, 0); the unit vertex shader passes it as `vTread`, the fragment shader shifts the object
  position along z (upper run +, lower run -) for the detail texture (`gTreadFace`: a side projection turned along
  the track) and draws link grooves (pitch 0.9 × half the track height) that scroll with it. Low = no wide data.
- Switch: `UnitRenderer.AnimOn`: CLI `--anim on|off` wins over the preset (`AnimPresetOn`: Medium and up on, as the
  materials); off (Low) = the rigid path at today's cost.

## Death animations & ACU warp-in (9b-1: `Rts.Client/Rendering/DeathAnim.cs`, `DeathAnimator*.cs`, client only)
- The client reads `EffectKind.UnitDeath` (Pos = death point = wreck point, except a crashing aircraft's wreck,
  which lands at the sim's impact point, see AirCrash below; Army, BlueprintIndex) and
  matches each one to the unit of the previous snapshot missing from the current one (same blueprint and army,
  nearest, < 6 u; `DeathAnimator.Sync`, idempotent per snapshot, called by every renderer that needs it because the
  frame order is audio → units → props → effects). Reclaimed / cancelled units (`RemoveUnitSilently`) raise no event,
  so they never animate. A replay seek (tick backwards or > 50 ticks ahead) clears everything.
- `DeathAnim` (pure, `DeathAnimTests`): `Choose` picks the kind per unit: AirCrash (aircraft ≥ `MinAirDrop` 1.5 u
  over the surface; (M3) when the current snapshot has its crash body (`SimSnapshot.Crashes`, `CrashView`, matched
  by index + generation in `DeathAnimator.FollowCrash`), the fall follows the sim: the same pure steps
  (`Combat/AirCrash.FallTicks` from the body's position and velocity) give the impact tick and point, the plan
  (`DeathStart.Follow`, `CrashVel`, `CrashAt`, `CrashTicks`) ends there and the hidden wreck (`DeathXZ`) appears there
  with the sim's impact blast; without a body (an old replay, a unit under `AirCrash.MinDrop`) the old spiral: one
  descending loop of shrinking radius, lerped from the last drawn position to the death point so it ends ON its
  wreck, 1.5-3.2 s, ×1.6 for experimentals), ShipSink (surface ships/surfaced subs over water: lists, then sinks
  bow up, char + dither fade; deep water (≥ 1 u) as long as the wreck's own sinking in `PropRenderer.Naval`),
  Collapse (structures: shake, squash, sink into the wreck), BigFall (land experimentals: stagger until the death
  blast after `Experimental.DeathDelay`, then topple), CommanderFall (kneel with an overloading core until the
  `DeathBlast.Delay` nuke), None (land units, submerged subs: the regular explosion and the wreck at once).
  `WreckVisibility` hides / fades in the wreck (`PropRenderer.DeathFx.cs`) while the sequence plays.
- Limits that keep big battles cheap: at most `MaxActive` = 64 sequences in a fixed array, none for deaths off-screen
  or under fog (those get the wreck at once). Dying units go into the same instanced draws as the living
  (`UnitRenderer.Death.cs`): the unit shader's instance w packs fade (integer part, 16 dither levels) and char
  (fraction) with `DeathAnim.PackShaderW`; living units send 0, so they render exactly as before.
- Particles and sounds per kind in `DeathAnimator.Fx.cs`; sounds go through the fixed queue `Audio/UnitFxSounds`
  (drained by `GameAudio.Death.cs`, recipes `SoundBank.Death.cs`: AircraftFall, AircraftCrash, ShipSink,
  StructureCrumble, WarpIn). An animated aircraft gets a smaller mid-air burst (`EffectsRenderer.Death.cs`).
- ACU warp-in (`DeathAnimator.WarpIn.cs`): only when the first snapshot the client sees is at tick ≤ 5
  (`WarpsAtStart`; never after a load or a seek): flash, light column, expanding rings, sparks, sound, and the model
  rises bottom-up as a hologram (`WarpFrac` read by `UnitRenderer`) over 0.35 + 1.5 s.
- Test scene `--scene deaths[:air|:naval|:structures|:big|:acu|:warp][:N]` (`DeathScene.cs`): army 1 groups killed
  together by a sandbox Kill 1.2 s after start, the run pauses N ticks later (defaults per group) for screenshots.

## Lights, smoke and damage states (V7, client only: `Rendering/LightGrid.cs`, `Rendering/Lights.cs`, `Rendering/DamageFx.cs`, `Rendering/Ribbons.cs`, `Shaders/Shaders.Lights.cs`)
- **Dynamic point lights.** `LightGrid` is the pure maths (`LightGridTests`): struct `PointLight` (position, radius
  where the light reaches 0, colour premultiplied by intensity), `Fade` (fast rise over 8 % of the life, quadratic fall),
  `ViewBounds` (the ground rectangle under the four screen-corner rays, cut at two heights round the camera target; from the camera itself when it is lower than the upper one,
  clamped to the map + 40 u), `Select` (the `MaxLights` = 256 strongest touching it, strength = luminance × radius,
  ties in input order) and `Bin` (32 × 32 world-XZ cells over the rectangle, at most `PerCell` = 8 lights per cell,
  those that give the most light inside the cell: a cap by global strength showed the cells' edges on lit ground, R1; in a crowd a faint edge still shows, `Lights.GridInfo` after a screenshot measures it; sizes tried: table below). `Lights` (static) holds the sources: timed lights `Add(pos, r, colour, life)` age in game time in
  `Update(dt)` (frozen while paused) and fade with `Fade`; frame lights `AddFrame` (projectiles, fires) live one built
  frame and are re-added by their source. The first `Atmosphere.Apply` of a frame (stamp `ShadowMap.Frame`) builds the
  grid and uploads two RGBA32F textures through raylib's glad pointers: `lightData` 256 × 2 (row 0 position + radius,
  row 1 colour) on texture slot 16, `lightIndex` 64 × 32 (8 indices per cell, -1 = none) on slot 17 (not under 16: the
  strata of the ground take 9-14 after the lights are bound; `LightSlotTests`). Lights added
  while effects draw light the next frame. Sources: muzzle flashes, impacts, explosions (a white flash light + a
  longer orange fireball light), flak, build completion (`Particles.cs`); laser / missile / shell projectiles, nukes and
  ACU blasts (`EffectsRenderer.cs`); ember wrecks (`PropRenderer.cs`), burning trees (`PropRenderer.Nature.cs`),
  burning units (`DamageFx`). `--light-stress N` adds N flickering lights over the view (perf check).
- **Size of the light grid** (R1; one constant, `LightGrid.CellsText` / `PerCellText`, also for the shader). Measured on the
  integrated GPU, Release, 1920x1080, three runs in turn, medians; GPU = `terrain:chunks` + `units`, more than 32 × 8:

  | cells × lights | fight (`--fxtest`): GPU, binning | 256 lights (`--light-stress 256`): GPU, binning | largest / mean step at a cell border, fight |
  |---|---|---|---|
  | **32 × 8** (in use) | 2.18 ms, 0.06 ms | 2.78 ms, 0.87 ms | 1.163 / 0.230 |
  | 32 × 16 | +0.09, +0.01 | +0.51, +0.03 | 0.648 / 0.118 |
  | 64 × 12 | +0.34, +0.13 | +0.70, +2.13 | not noted at this frame |

  The limit was +0.3 ms GPU and +0.2 ms CPU in both scenes, so 32 × 8 stays; 32 × 16 passes in the fight alone.
- **The `lights` chunk** (`Shaders.LightsFs`, `#include lights`): `dynLights(wpos, n)` walks the fragment's cell
  (≤ 8 `texelFetch` pairs, stops at the first -1), window falloff (1 - d²/r²)² and a wrapped Lambert term;
  `dynLightsFlat(wpos)` has no normal term. It returns light to multiply by the albedo, added after the sun / sky
  terms by the terrain, strata, unit (both lit branches), wreck, nature and water shaders (water: × (0.22 + 0.5
  Fresnel)). Uniform `lightsOn` 0 = the shaders add nothing.
- **Damage states.** `DamageRules` (pure, `DamageFxTests`): one generic rule by size, never per model (owner decision
  2026-11-28). Below 50 % health a unit smokes and its panels char; below 25 % it also burns, throws sparks and
  carries a flickering frame light. 1 / 2 / 3 emitter spots for footprints < 5 / < 12 / larger, at a hash of the unit
  index on the upper part of its `Visual.Size` box (always the same spots); smoke rate grows with damage and size;
  aircraft leave thinner, shorter-lived smoke (a trail as they fly). `DamageFx.Update` (called by
  `EffectsRenderer.Collect`) is stateless: a Poisson draw per frame from the rates, scaled by the particle LOD (capacity
  unchanged); skips units under construction, cloaked, submerged or past 320 u. The char is the unit shader's: the
  team colour's instance w carries `DamageRules.ShaderW` = -damage (0 at half health, -1 dead), **negative** so it
  never collides with the death sequence's packed w (`DeathAnim.PackShaderW`, ≥ 0); the shader reads
  `dmgW = max(-w, 0)` and darkens object-space noise patches that spread with it (less glow and specular there).
- **Lit smoke.** The particle shader (`Shaders.Particles.cs`, both the quad batch and the instanced program) includes
  `lights`; with `smokeLit` 1 the smoke puff (shape 1) gets a normal from its quad position + noise (a ball facing the
  camera), a wrapped sun term (× 0.58 .. 1.18) and the dynamic lights scaled by the smoke's own brightness (dark smoke
  only tints near fires). `Lights.ApplyParticles` sets the camera basis, `sunDir`, `smokeLit` (= `Lights.On`) and the
  light textures for both programs.
- **The effects' door** (VK6). The rules (`EffectsRenderer.Collect`: spawn, age, lights, clock of the water) write quads into `EffectQuads` lists: decals, under
  water, alpha, additive, projectiles and beams. Behind them stands `QuadBatch` on OpenGL (four corners a quad; pool particles go to `ParticleInstances`) or `EffectRows`
  on Vulkan: a row of 48 bytes a quad (`EffectRow`), the vertex shader makes the corners. A row has no camera and no free corners: `Billboard` / `Streak` always face the
  frame's camera, and the nuke's draped squares are rows of their own (`EffectRows.Net`, cells and lift; heights in the shader). `EffectsRenderer.Draw` is OpenGL's half only.
  Vulkan's is `EffectsRenderer.Upload` -> `Scene/EffectsDraw`: all lists in one buffer, one premultiplied pipeline (`effects.vert` / `.frag`), rows that add light write alpha 0 (fire and glow 0.4 of their strength: added without end, a dying fleet was one white hole),
  so smoke and glow are one draw. Order: what lies on the ground among the covering lists, every standing quad (covering lists, then light), what lies on the ground and adds light.
  What lies flat has cells that take the ground's height (`HeightAt` in `ground.glsl`, or the water's), so a scorch never sinks into a hill: `EffectRows.Flats` 4 x 4 in one draw,
  a square over 10 units is a draw of its own among the `Nets`. Smoke, fire and glow fade over 0.35 of their size (at most 1.5 / 0.8 units) where they meet `_solidDepth`.
  `Collect` runs before `ScenePasses.Record` (it sets lights and clock), `Upload` between the two; a frame forgets its rows once drawn, so a menu's map shows none.
- **Shield domes** (VK6). `ShieldRenderer.Collect` holds the rules for both paths (comes up, collapses, hits, order far to near) and leaves `Rows` (`ShieldRow`, one a dome);
  `ShieldRenderer.Draw` is OpenGL's half, `Scene/ShieldsDraw` Vulkan's: one instanced draw in the pass `blended`, after the effects. There is no mesh: `shields.vert` makes the smallest
  upright square of the screen that holds the dome, `shields.frag` finds where the ray of the pixel enters it and leaves it, so both walls come in the right order in one draw, the
  outline is round and smooth without samples, and the camera may stand inside. A wall fades over 0.7 units before `_solidDepth` or the water's level (water leaves no depth), and with the
  fog of war (`Visibility`, as on OpenGL). A row carries `ShieldRow.Hits` = 6 ripples; `shields.glsl` and `shields.frag` have the 6 written out.
- **Soft particles.** `EffectsRenderer.Draw` calls `Lights.CaptureDepth` once a frame after the opaque pass and the
  water, before the particles: `PostFx.CopyDepth` blits the scene depth (a renderbuffer, MSAA or not) into a
  DEPTH_COMPONENT24 texture of the scene size (its own FBO, `_color` as a never-written colour attachment for GL 3.3
  completeness; made lazily, freed with the targets) and binds the scene target again. `ApplyParticles` binds it on
  texture slot 14 (`sceneDepth`, `softParams` = 1 / size, near, far) with `softOn`; the particle shader linearises
  both depths and fades smoke (shape 1) over 1.5 u and fire (shape 6) over 0.8 u before they meet terrain, hulls or
  water. Switch `Lights.Soft` = `--soft on|off` or the preset (High and up: the MSAA depth blit costs ~0.4 ms GPU at
  1080p, the fetch ~0.04); off with it, the lights or the frame pipeline (no copy, `softOn` 0).
- **Ribbon trails.** `Ribbons` (one per `EffectsRenderer`): a thin smoke ribbon behind missiles (`Missile(id, pos)` from
  the projectile pass, life 0.9 s) and two white wingtip contrails behind aircraft (`Movement.Layer` Air, not cloaked,
  within 420 u) with strength `RibbonRules.ContrailStrength` (height above ground / water 15 → 21 u, speed 3 → 8 u/s
  from the two snapshots; fighters and bombers cruise at 18-38, gunships and transports at 12-14 draw none; life
  2.6 s). `RibbonTrail` (pure) is a ring of 24 points with their game time: the head point follows the object until it
  is `spacing` from the previous one, then a new point is fixed; points older than the life expire; a jump > 40 u
  restarts it. `Frame` (after `ParticleSystem.Build`) ages every trail and adds one camera-facing streak per segment
  to the alpha batch (shape 8 `PShape.Ribbon`: soft across, even along), opacity `RibbonRules.Fade` (quadratic) and
  width × 1 → 3.5 with age; a trail whose object is gone fades out, an empty one returns to the pool (cap 768 trails).
  `RibbonTests` cover the rules and the ring. The smoke puffs of missile trails stay (Low draws them alone).
- **Switches.** `Lights.On` = `--lights on|off` or the preset (Medium and up, like strata / materials; also lit smoke
  and soft particles); `DamageFx.On` = `--damage on|off` and `Ribbons.On` = `--trails on|off`, or the same preset.
  Low = all off = no light texture bound, no depth copy, no damage smoke, no ribbons, w = 0: Low draws as before V7. Cost (1920 × 1080, `--demo --fxtest`, Release, all V7 off → on back to back, 2026-12-02): GPU total
  5.3 → 6.5 ms = lights + lit smoke +0.68, soft particles +0.5 (the MSAA depth blit 0.4), damage + trails ≈ 0;
  `--demo` 5.05 → 5.5-5.7. Agent 1 measured the lights alone at +0.33 with 256 stress lights on a faster GPU state
  (budget 0.5).

## Build, reclaim and beam visuals (V6, client only: `Rendering/BuildFxMath.cs`, `Rendering/EffectsRenderer.Build.cs`, `Rendering/EffectsRenderer.Beam.cs`)
- Switch `BuildFx.On` ("Builder and beam effects"): `BuildFx.Preset` set by `GraphicsSettings.Apply` (Medium and up,
  like the V7 lights; `--postfx off` = off), `--buildfx on|off` wins. Off (Low) = the look before V6: no builder
  effects here, weapon beams only for `ProjectileVisual "beam"` with the old `DrawShotBeam`; the station and Fatboy
  beams (`EffectsRenderer.Beams.cs`, `EffectsRenderer.Fatboy.cs`) draw in both states.
- Inputs: `UnitView.WorkTarget` / `WorkPos` (what the build power works on, filled for every visible unit, enemies
  too) and the `EffectKind.Beam` event (Pos = muzzle, `Pos2` = end, Size = pulse interval or 0; combat.md).
- Builders (`BuildFrame`, after `FatboyFrame`): every unit with a work target except the Fatboy and the stations.
  Emitters = the model's `arm*` parts (V5 contract names; up to 3, closest to the target, for structures), else the
  model top. The hit point sweeps the target's footprint (`BuildFxMath.ScanPoint`, a Lissajous path) at the hologram's
  build front (`BuildFront`, the cut of `UnitRenderer`), at mid height for repair / reclaim / capture. Style by model:
  UEF / non-Cybran = nanolathe beams (`DrawWorkBeam`), Cybran = nanite motes on curl noise (`NanoMote`), stateless
  quads in the additive projectile batch, at most `BuildFxMath.ParticleBudget` (3,000) per frame for all builders
  (`MotesPerBuilder`). Reclaim = matter blobs arcing from the target to the emitter (`ReclaimBlob`; green from a prop,
  orange from a unit); capture = gold pulses down the beam and a ring round the target (`CapturePulse`). A working
  factory blinks two amber bay lamps. Each hit point / lamp is a V7 frame light, at most `MaxBuilderLights` (16).
- Weapon beams (`SpawnBeam` before any culling, `BeamWeaponsFrame`): at most 64; the pulses of a continuous `Beam`
  weapon (same army, blueprint, weapon, muzzle within 3 u) re-aim one beam whose life (`BeamLife`) outlasts the
  pulse interval, so it reads as one beam; instant shots each get their own (0.35 s, `BeamFade`). Layers: a
  wobbling glow ribbon (`RibbonSegments` / `RibbonPoint`), a mid layer and a white-hot core (widths from damage,
  `BeamWidths`), flares at both ends, a scorch where the end meets the ground, sparks at a continuous beam's end, a
  V7 frame light at each end. Colour: cyan for `"beam"`, the army tint otherwise.
- Cost (1920x1080): the effects stage +0.04 ms on 50 builders; with lights on any builder light turns on V7's light
  pass (~1 ms in that scene, the same whatever the light count). Tests: `BuildFxMathTests` (client),
  `BeamEffectTests` (sim).

## Effects of the laboratory (owner session 2026-12-25, client only: `Rendering/Fx/*.cs`, `EffectsRenderer.Lab.cs`, `Particles.Lab.cs`, `tools/effects/`, `data/effects/`)
Shots, beams, hits, explosions and deaths designed in the owner's effects laboratory (the folder modelli3dRTS/effetti-speciali beside the game's), not in the game's code. A new look
is a new export and an import, no build. The format of a sheet and of a book, and the rules of birth, are the laboratory's: its
docs/contratto_effetto.md. Only what the game does with them is here.
- **The way of a file.** The laboratory writes `uscite/`; `tools/effects/import_fx.py` copies it byte for byte into `data/effects/sheets` and `books` and writes
  `source.txt` (sizes and hashes; `--check` finds a new export and a copy changed by hand; `.gitattributes` turns line conversion off there). `Fx/FxSheet.cs` reads a
  sheet strictly (an unknown key, a missing one or a value out of range refuses the sheet), `Fx/FxEffect.cs` holds the result (layers of particles with their curves
  as 32 samples, bodies, strips of a beam, lights), `Fx/FxLibrary.cs` all of them, the atlas of the books and the bindings.
- **Which weapon uses what** is `data/effects/bindings.json`, by hand, never written by the import: by `ProjectileVisual`, then by damage a shot (`maxDamage`); explosions and deaths
  without a weapon by size. No unit ids. **The game's own recipe stays** wherever nothing is bound, the bound sheet is broken (one warning, the rest works), the switch is off,
  or the event is not covered (below): `EffectsRenderer.SpawnLab`, `LabOf` and `ParticleSystem.LabBurst` answer "not mine" and the old code runs.
- **Switch** `FxLibrary.On`: only on Vulkan, `Preset` from `GraphicsSettings.Apply` (Medium and up, as `BuildFx`; `--postfx off` = off), `--labfx on|off` wins. OpenGL keeps the old recipes: only the
  Vulkan shader draws books. A test without a program must set `Gfx.Vulkan` (`ShieldsDrawTests.OnVulkan`), or the switch is off without a word.
- **In a frame.** `EffectsRenderer.Lab.cs`: the flash along the barrel (from the snapshot's yaw and pitch), the shot with its bodies, light and trail, the hit, the beam in the
  widths of `BuildFxMath.BeamWidths`. A trail is laid by the way flown (`AlongTheWay`), so it is as dense at any frame rate. An area hit takes the weapon's `burst` only when the event's size is the
  weapon's `DamageRadius`: wrecks and reactors send `Explosion` with their own blueprint too. `Particles.Lab.cs`: their particles live in the ordinary pool with `Particle.Lab`
  set, the same `Update` moves them, size and colour come from the layer's curves. Pages of books cover what is behind them, so they alone are sorted, far to near, after the other rows of the alpha list.
- **Birth is a contract with the laboratory** (`nucleo/moto.py`): one number for how many, then 14 for every particle, always all and in the same order, from the same xorshift32
  (`FxParticles.Birth`). A change on one side is made on the other, then `tools/effects/fx_golden.py` writes the fixture again (the laboratory computes it) and `FxGoldenTests` compares birth, motion and curves.
- **A book** is 64 pages of 128 x 128 (light from above, heat, light from the sides, cover): shape `PShape.Book` in `effects.vert` / `.frag`, two pages mixed, lit by the sun's side and the dynamic
  lights. The atlas (1024 x 1024 a book, at most 8, five levels) goes to the card with the first effects. A standing page is drawn as near as the front of its ball, or the ground would cut off its foot.
- **The colour of fire is one formula in two places**: the function FromBook of `effects.frag` and the function brace of the laboratory's src/effetti/anteprima/forme.py; they change together, or the
  previews lie. Its hue is written out because the picture's tone map keeps the hue of what is too bright: a strong red would stay red (pink) and never turn yellow.
- **Not taken over**: nukes and strategic missiles, building and reclaiming, torpedoes and all of naval, the teleporter, Overcharge. They keep their recipes.
- To look at them: `--scene effects[:NAME]` (`FxScene`). Tests: `FxLibraryTests` (the shipped data, refusals, bindings, trail), `FxGoldenTests`, `EffectRowsTests`, `EffectsDrawTests` (pixels of a page).

## Biome visuals (from "Maps in multiplayer and biomes", 8b-3)

- Biome visuals (client only): `BiomePalettes.For(biome)` (`TerrainRenderer.Biome.cs`, record `BiomePalette`: 8
  ground colours bound as terrain shader uniforms, shore glow (lava), water shallow/deep/foam/glow (lava water = dark
  drifting crust over a molten glow, nearly opaque), atmosphere sun/sky/fog colours set on `Atmosphere`'s static
  fields in `ApplyBiome()`, called every Draw so the Temperate menu backdrop resets them); `BiomePalettes.Minimap(b)`
  for the minimap and previews. Props (`PropRenderer.Biome.cs`): `NatureLook` (rock colours, moss, crack glow) and
  `BuildBiomeTree`: desert saguaros / dry shrubs / dead trees, tundra snowy conifers / birches, lava charred conifers /
  dead and ash trees, tropical palms / jungle trees; meshes rebuild when the biome changes. Temperate = the pre-8b-3
  constants (`BiomeVisualsTests`). Each palette also names its sun (`BiomePalette.Sun`, `SunDirection`; zero = the
  Temperate sun): `ApplyBiome()` sets `TerrainRenderer.SunDir` before the self-shadow bake, so lights, the unit shadow
  map and the terrain shadows follow the biome (Temperate ~55° as before, desert ~60° from the west, tundra ~30°, lava ~44° from the
  north-east, tropical ~65°); `--sun-elevation` keeps the biome's azimuth (`WithElevation`). No map-file field.

## Water and sky (V9, client only: `Rendering/TerrainRenderer.Water.cs`, `TerrainRenderer.Sky.cs`, `WaterSky.cs`, `WaterSkyMath.cs`, `Shaders/Shaders.Water.cs`, `Shaders/Shaders.Sky.cs`)

- Switch `WaterSky.On` = `--watersky on|off` or the preset (`GraphicsSettings`: Medium and up, `WaterSky.PresetOn`). Off
  (Low) = the pre-V9 translucent water (`DrawWaterOld`, `Shaders.World.cs`) and the background gradient
  (`DrawSkyGradient`, before the terrain), drawn exactly as before. The V9 water also needs the frame pipeline
  (`PostFx.Active`) and a water palette: lava keeps its glowing crust (the old shader); menus and the backdrop too. A
  failed GL setup (`FailV9`: a target that is not complete) falls back to the old water.
- `DrawWater` (after the opaque scene, before the submerged units and the effects): (1) the wake texture update; (2)
  `PostFx.CopyColorDepth` blits the scene drawn so far, colour (resolved, scene format, bilinear) and depth (V7's depth
  copy texture), in one blit; (3) the half-resolution reflection pass `Shaders.WaterSsr` (16 steps along the mirrored
  view ray in screen space, jittered `SsrSampleT`, length `SsrMaxDistance`, rgb + a confidence faded at the screen
  edges `SsrEdgeFade` and towards the end of the march `SsrDistanceFade`; no planar reflection); (4) the surface
  `Shaders.WaterV9`: true depth = scene depth − surface depth (the sea bed and units under water), refraction = the
  colour copy offset by the wave normal, depth colour shallow → deep from the biome palette (the sea bed shows through
  the shallows), reflection = SSR over V3's prefiltered sky cube by confidence, Fresnel, sun glitter, shore wave bands,
  wake foam, contact foam where the water is thin, V7 lights, fog of war.
- LODs on `Atmosphere.CameraDistance`: reflections fade out 300 → 450 u (`SsrLodFade`); beyond 450 u no copy and no
  reflection pass: the depth comes from the heightmap and the surface writes `own × (1 − wR)` plus a second output
  `tint × wR` blended with dual-source blending (GL_ONE, GL_SRC1_COLOR): the same mix without the refraction offset.
  Caustics fade 140 → 260 u (`CausticsLodFade`).
- Shore field: `WaterSkyMath.ShoreDistance` (exact distance transform of the water / land mask of the heightmap at
  `ShoreStride`, capped at `ShoreRange` 32 u) baked once at load into an R8 texture (`ShoreBytes`); it drives the
  shore wave bands (two rotated octaves of break-up noise) and the foam along the coast.
- Wakes: `WaterSky.Stamp(pos, radius, strength)` queues foam discs (at most `MaxStamps` 2048 a frame):
  `EffectsRenderer.Naval` stamps bow, hull and stern of moving ships and hovers over water (every 0.08 s, at any zoom;
  the wake particles keep their 300 u cutoff) and every splash (torpedo hits, shells and wrecks in the water). The
  water draw consumes them in a ping-pong R16 texture over the map (`WakeSize`): a decay pass every 0.05 game seconds
  (`WakeDecay`: down to `WakeFloor` 2 % over `WakeLife` 20 s, a slight blur), then the stamps with MAX blending. The
  stamp pass sets its ortho matrices with `Rlgl.SetMatrixProjection` / `SetMatrixModelView` and restores them:
  never `rlPushMatrix` / `rlPopMatrix` of both modes inside `Draw3D.Begin` (rlgl has one stack and a modelview push
  redirects to its CPU transform: the pops came back swapped and the rest of the frame's raylib-MVP draws vanished).
  Clock: `WaterSky.SyncClock(tick, alpha)` from `EffectsRenderer.BeginNaval` = `WaterSkyMath.GameClock`, the drawn
  snapshot's game time (tick and render alpha, never the frame rate: a held shot-list tick draws the same clouds and
  waves every run; still while paused); it drives the clouds, the V9 surface's waves (`time` overridden; the old water
  keeps the wall clock) and the wake decay; `CloudTime` falls back to `Atmosphere.Time` where no effects renderer runs
  (menus).
- Sky: with the switch on, `DrawSkyDome` (`Shaders.SkyDome`) draws after the terrain with the depth test and no depth
  writes (only the uncovered pixels pay): sun disc and glow, two fbm cloud layers drifting with the wind (`CloudUv`,
  `CloudScale`, `CloudSpeed`, `Wind`), the biome's `SkyLook` (cloud cover and colour, wind, cloud-shadow strength, sun
  disc size, glow, tint; one per biome: temperate, desert, tundra, lava, tropical). The menu backdrop draws the same.
- The `watersky` shader chunk (terrain, strata, sky and water shaders; `BindWaterSky`; `wsOn` = 0 with the switch off,
  the terms vanish): cloud shadows on the ground (the cloud layer projected along the sun, `ShadowXz` / `DomeXz`: the
  same in every view, no sim effect), caustics on the sea bed under water (depth- and distance-faded), and its noise:
  one baked 256² RGBA8 lattice (`WaterSkyMath.NoiseLattice`, texture slot 15; `tnoise` = four value noises in one
  fetch; `NoiseAt` = its CPU twin for the tests); the wave normals keep an ALU noise.
- Texture slots: 1 scene colour, 2 scene depth, 3 SSR, 9 shore, 10 wake, 15 noise (4 shadow map, 7 terrain
  self-shadow, 8 detail, 11 sky cube, 16-17 lights, 14 soft-particle depth; the ground's own shader: 9-14 strata). Two
  textures may share a slot only if no shader reads both and each is bound again before its draw. Profiler stages `water:wake`,
  `water:copy`, `water:ssr`, `water:surface`, `sky`. Screenshot hook: `--camera x,z,dist,tiltDeg` (the fourth value
  = the tilt, `RtsCamera`). Tests: `WaterSkyTests` (shore distance vs brute force, wake decay, SSR steps and fades,
  cloud UVs, `SkyLook` per biome, presets, the noise lattice).
- GPU cost (Radeon 780M, 1920×1080, Release, `--perf-log`, switch off → on): archipelago 512 seen whole
  (far path) water 0.47 → 0.50 ms + sky 0.29 (total 2.32 → 2.42 lights off, 2.96 → 3.16 lights on); `--scene naval`
  (near path) water 0.64 → 2.21 ms (surface 0.96, copy 0.72, SSR 0.51), total 5.85 → 8.04 lights off, 8.96 → 10.35 on.

## Terrain strata (client only: `Rendering/Materials/TerrainTextures.cs`, `TerrainNoise.cs`, `TerrainStrataGpu.cs`, `TerrainStrataRules.cs`, `TerrainRenderer.Strata.cs`, `Shaders/Shaders.Strata.cs`)

- Strata textures: `TerrainTextures.Generate(biome, palette)` (pure) makes 8 strata of 512² per biome in palette
  order (grass1, grass2, dry, dirt, rock1, rock2, sand, wet), each a `StrataKind` pattern (grass, snow, ash, sand
  ripples, gravel, dirt, cracked plates, mud, layered rock with horizontal sediment bands, rough rock) from the
  periodic value / fBm / ridged / Worley noise of `TerrainNoise` (tileable, deterministic seed per biome and layer):
  albedo + height and tangent normal + roughness. One tile = 8 world units (64 texels per unit). `TerrainStrataGpu`
  uploads them as two `GL_TEXTURE_2D_ARRAY`s with mipmaps (raw GL, texture slots 9 / 10), once per biome.
- Where each stratum lies (`TerrainStrataRules`, pure): 7 masks over the base stratum (grass2 by noise, dry by
  height, dirt by noise and concave ground, sand at the beach, wet at the water line, rock2 / rock1 by slope and
  convexity) computed once per map at the height vertices into two map-wide RGBA8 weight textures (slots 11 / 12,
  B.a = slope); a 1025² macro breakup mask (slot 13: brightness patches, tint, grain) and the far LOD colour of the
  whole map (slot 14, 1-4 texels per unit, mipmapped: the strata layered with the same masks, box-filtered to the
  far texel density). The strata live in textures, not in vertex attributes: the chunk meshes carry only AO (R) and
  the self-shadow lit factor (G), so another terrain geometry can reuse the strata as they are.
- Shader (`TerrainStrataFs`): near the camera (< 320 units High, 220 Medium) the strata layered in mask order with
  `HeightAlpha` (the higher texel of a pair shows first; C# twin tested), only layers with a mask > 0.01 fetched
  (`textureGrad`, derivatives taken outside the branches); rock on slopes > ~0.4 also projected on the two vertical
  planes (triplanar, High only: cliffs show horizontal rock bands, not stretched stripes); the strata normals perturb
  the ground normal; roughness gives a mild sun highlight. Farther: one fetch of the far colour (faded in over the
  last 40 % of the near range). Shadows, terrain self-shadows, fog of war, lava shores, the outside-map darkening and
  the haze are those of the pre-strata shader `Shaders.Terrain`.
- Switch: `TerrainRenderer.StrataLevel` from the graphics preset (`TerrainStrataRules.PresetLevel`: Low 0 = the
  pre-strata shader and cost, nothing built; Medium 1 = no triplanar, shorter near range; High / Ultra 2 = full; a
  `--postfx` preset name or `off` wins over the saved one), CLI `--strata on|off` wins over both. Built lazily on the
  first strata draw (printed: ~230 ms on a 256 map, ~380 ms on a 1024 map; budget 400 ms, no disk cache).
- Cracked ground per biome: `TerrainStrataRules.Crack(biome)` → record `CrackLook` (Worley cells per tile, crack
  width, crack contrast and depth, per-cell brightness and tint spread), passed to `TerrainTextures.Sample`; the
  desert's dried mud has 16 cells, thin soft cracks (contrast 0.16) and little per-cell variation (it read as a tiled
  floor from the default camera); every other biome uses `CrackLook.Default` = the pre-V13 look (lava).

## Art direction (V13, client only: rules, not per-model or per-map tuning; owner decision 2026-11-28)

- One look across factions and biomes, judged on the shot-list contact sheet. Every look change is a rule for a
  family (a faction, a biome, a stratum), never one model or one map; a member of a family that does not fit is a
  follow-up for the next V13 pass, not an exception in code.
- Faction palettes: `UnitMaterials.Tone(style, r, g, b, a)` (pure, `UnitMaterialsTests`) recolours every vertex
  colour of a model when `MeshBuilder.BakeAo` runs on the materials-on path (Low keeps its colours and cost). By the
  tone's luminance, part of its chroma kept: UEF metal = navy-grey hulls, its light metal tones (luminance from
  `UefPanelLum` 142) white panels; Cybran metal = gunmetal; Cybran glows = the red emissive family at their own
  brightness; UEF glows, glass, treads and the team faces are kept. The team colour stays where V3 puts it: only on
  the faces tagged by the alpha mask (the unit shader's `vColor.a < 0.25` branch). Strategic icons and the minimap
  colours are untouched.
  On OpenGL bodies and turrets do not show this palette: `MeshBuilder.Build` copies the colours before `BakeAo` tones them. Vulkan tones first (`ModelMesh.ToneFirst`, R4): UEF bodies are
  steel blue and not warm grey, Cybran ones hardly differ, and the white panels (the commander's top too) are white on both.
- Biome presets, set together: exposure and grade (`PostFxMath.GradeFor(biome)`, frame pipeline on; Low has no
  grading), the sun direction, sun colour and ambients (`BiomePalettes`, every preset). Temperate = identity grade.
  Desert: saturation 0.80, neutral gain, exposure 0.94, a less orange sun (1.08, 0.99, 0.86) and ground bounce.
  Tundra: exposure 0.87 and mid gamma 0.96 (the snow washed units out). Lava: exposure 1.14 and a brighter sky
  ambient (army colours read on the basalt). Tropical: saturation 0.95 (less acid green). Sun elevations stay V2's
  (desert ~60°, tundra ~30°, lava ~44°, tropical ~65°). `PostFxMathTests.BiomeGradesFollowTheArtDirection` pins the
  rules (ranges, desert least saturated, tundra snow under white, lava exposed up).
- Shot list (the visual regression set; client.md "Shot list"): `data/visual/shotlist.txt` = 10 scenes × close /
  mid / far at fixed seeds, ticks and cameras: the same demo battle (seed 42, tick 500, map centre) on the five
  biomes, the Cybran land line-up, a naval fight, the experimentals, a burning base (structure deaths) and a
  strategic nuke, all `--nofog`. `--shotlist` renders it into `screenshots/shotlist/sheet.png` (labels: name, zoom,
  GPU ms at 1920x1080) and `shots.txt` (per-stage GPU ms). Every wave closing runs the same command and compares the
  sheet with the previous one (looks, and no shot over the track V frame budget); A6 (wave 17) adds a thumbnail
  compare on the same shots. A new scene is a line in the file, never code.

## Terrain self-shadows, unit LOD, minimap options (9b-2, client only)
- Terrain self-shadows: `TerrainShadowBake` (pure, tests in `TerrainShadowLodMinimapTests`) marches each height
  vertex towards `TerrainRenderer.SunDir` (the unit shadow map's sun) and stores the shadow line S = max(h(p + t·sun)
  − t·tan(elev)), first sample at `FirstStep` 0.75 (closer samples see only the vertex's own slope; flat ground under
  a low sun stays lit), then `Blur` (3×3, 2 passes) softens the stair steps. `Lit(y, S)` = 1 − smoothstep(0, 1.2, S −
  y) (`Softness` 0.6; the edge starts AT the line). Baked once per game in the `TerrainRenderer` constructor (always,
  even with the setting off; 1025²: ~30 ms Release, ~150 ms Debug; printed as `terrain shadows: baked`).
- Ground: `GroundLit` per vertex goes into the terrain LOD chunk meshes as vertex colour G (R/B = cavity AO); a
  stride-s vertex takes `BoxMean` over its (s+1)² footprint (like a mip level: no aliasing or pop on LOD changes).
  The terrain shader uses `terrainShadowGround(vColor.g)`: no texture fetch (a per-pixel fetch cost +0.55 ms GPU at a
  full-map view on 1024 maps). Units and aircraft (not props: own shader): S in an R32F texture (slot 7, bilinear, no mips: unit meshes are
  drawn only up to camera 260) compared with the fragment height (`terrainShadowAt`), so a tank in a valley's shadow
  darkens and an aircraft above it stays lit. Toggle: uniform `terrainShadowOn` (`TerrainRenderer.SelfShadows`,
  setting "Terrain shadows", `--terrain-shadows on|off`), no rebuild. `--sun-elevation DEG` moves the sun (testing).
  The renderer side (bake call, lit factor into the LOD meshes, the R32F texture) is `TerrainRenderer.Shadow.cs`.
- Unit LOD: `MeshLod.Simplify` (vertex clustering: cells of extent/N, vertices split by cell + normal bucket +
  material tag so flat shading, team colour and glow tags survive) builds `UnitModel.LodBody/LodTurret` on first use;
  used only if it has at most a set fraction of the full triangles (tank 296 → 82). `UnitLod.UseLod`: projected
  bounding-sphere radius < `PixelRadius` 7 px, hysteresis ±12 % per unit index (switch distance ∝ screen height:
  ~106 u for a tank at 540p). Only the opaque shadow + lit passes use LOD meshes (`UnitRenderer.Lod.cs`, same
  instance data incl. death fade); hologram, cloak, submerged and cargo passes keep full meshes. Setting "Unit detail
  LOD", `--unit-lod on|off|PIXELS` (a number = threshold radius, shows LOD up close); `--perf-log` prints LOD units
  and triangles.

The minimap options of that section are in [input-ui.md](input-ui.md).

## Selection overlays (10b-2, client only: `Rendering/RangeRingSet.cs`, `SelectionRangeOverlay.cs`, `WreckFogMemory.cs`, `UI/EnhancementChain.cs`)
- **Range / intel rings** (G20): for the selected own units and structures, `RangeRingSet` (pure) collects weapon
  max / min range, radar / sonar / omni, shield radius, stealth / jammer field. Equal rings merge by kind + radius
  (0.5 steps) + a cell of radius/3, so 500 tanks give a few outlines, not 500 circles; at most 128 rings
  (`DefaultCap`), kept by priority (source, then kind rank, then count). Rings of one (kind, radius) group are drawn
  as their union outline (arcs inside another ring of the group are skipped). `SelectionRangeOverlay` draws them with
  Rlgl lines following the terrain; hold Shift = also own + allied structures in view (dimmer). Toggle: key I
  (`Hotkeys.RangeRings`), setting `AppSettings.RangeRings` (Gameplay tab). No per-frame allocation (lists reused; a
  test asserts < 1 KB). Profiler lap "rings".
- **Fog memory of wrecks and deposits** (G11; M7): the sim filters props by the team's fog memory (intel.md "Fog
  memory of props": explored cells only, last-seen state). `WreckFogMemory` (pure) only picks the wrecks of the
  mirror's props, incrementally per apply (`ChangedId`; rebuild on a replace or a version gap); `PropRenderer` draws them (dim under the fog: the wreck shader binds `FogRenderer`).
  Deposits in never-explored cells are hidden on the terrain and the minimap (`WreckFogMemory.FogAt` over the mirror).

The enhancement chain and the leftovers of that section are in [input-ui.md](input-ui.md).

## Cinematic camera (V11, client only: `Rendering/CinematicMath.cs`, `Rendering/CinematicCamera.cs`, `GameSession.Camera.cs`)
- For replays and observers (works in any session): F3 (`Hotkeys.Cinematic`) toggles, `--cinematic` starts on
  (`CinematicCamera.StartOn`). While on, `GameSession.CameraFrame` skips the player's camera input and the HUD;
  letterbox bars give 2.39:1 (`CinematicLetterbox`).
- `ActionScorer` (pure): 96-unit cells of the map, each effect event of the frame (`SnapshotInterpolator.NewEffects`)
  adds `CinematicMath.Weight(kind)` (nuke 60, death 4, explosion 1.5, muzzle flash 0.1, ...), scores halve every 6 s.
- `CinematicDirector` (pure): holds a shot at least 6 s, then cuts to the best cell when it beats the current one
  by 1.6×, at once when it scores over max(40, 2× current) (a nuke), and after 14 s to any other best cell.
- A cut flies the focus there in 2.5 s with smoothstep, the distance lifting mid-flight (an arc), to 110 u at a fixed
  pitch 0.62 rad (`RtsCamera.PitchOverride`), then orbits at 0.06 rad/s. With no action yet it tours the camera
  bookmarks (two or more) along a looped Catmull-Rom path (`CinematicMath.Path`, control points (x, distance, z)).
- Tests: `CinematicMathTests` (spline through the points, scorer decay, director cuts, letterbox). No depth of field.
