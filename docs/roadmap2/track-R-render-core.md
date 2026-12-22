# Roadmap 2 — track R: render core (the drawing part of the custom engine)
> Part of [Roadmap 2](../ROADMAP2.md), the map of the plan, but **outside its waves**: asked by the owner on 2026-12-22. This file is
> the audit of the drawing code and the specification of the modules: briefs are written from it. Where the two disagree on order or
> ownership, ROADMAP2 holds. **Plan only: no code of this track exists yet.**

Written 2026-12-22 on main 4df6a01, revised the same evening after an outside review. The code was read, nothing was run. A number marked (est.) is a
calculation or a proportion, never measured; the others were measured by the module named. Outside sources: engine code in
[research/EXTERNAL.md](../research/EXTERNAL.md) section 6, talks in [research/README.md](../research/README.md) "Drawing very large scenes".

## 0. The request and the answer
**The owner's words (2026-12-22)**: "dobbiamo fare un motore custom che si debba avvicinare il più possibile ai tecnicismi e ottimizzazioni di unreal
engine o unity ma che sia fatto su misura per realizzare l'RTS su larghissima scala [...] fortemente orientata a prendere spunto dalle idee [di
Unreal] o anche unity o quello più adatta (non reinventare la ruota [...])"; then "allora dobbiamo fare la roadmap molto grande e ragionata per la
realizzazione di questo miglioramento al motore custo".

**The answer.**
- The project already has a custom engine, and most of it stays: simulation, network, saves, interface, audio, and also the models, the effects and
  most shaders. The drawing folder holds 28,800 of the game's 112,500 lines, and the files this track rewrites about 4,200 of them. What is replaced
  is the way units, parts, props, icons and ground reach the graphics card.
- The game is **not slow today**: every shot of the shot list takes 2.9-9.8 ms of GPU at 1080p. The track buys room for 16,384 units on screen, 81 km
  maps, crowds of CAD models, and richer graphics at the same cost.
- At that scale **the CPU gives in first, not the GPU** (est., section 1.5), so the order starts from the CPU work per unit.
- 13 modules, about 14,500 lines, with three decision points where the plan may shrink (section 7). About 11,800 lines if neither of the two
  conditional modules (R10, R12) is needed.
- No Unreal, no Vulkan, no Nanite now. Each has a written condition that reopens the question (section 9).

## 1. Where the project is (evidence)
Paths are under `src/Rts.Client/`; `R/` = `Rendering/`.

### 1.1 What the CPU does every frame, unit by unit
- **The unit loop** (`R/UnitRenderer.cs:129`, main thread): model by dictionary, a copy of the previous `UnitView` (about 156 bytes, counted by hand),
  interpolation, angles, and only then the frustum test (`:149`). For each visible unit it builds a matrix, reads the ground normal, adds bob and
  bank, and `R/InstancedMesh.cs` uploads 80 bytes per mesh again, every frame. Measured: 2.0 ms for 4,794 units on one thread (V5).
- **17 loops visit all units in the frame path**: `R/UnitRenderer.cs:129`, `R/UnitRenderer.Status.cs:40`, `R/DamageFx.cs:87`, `R/Ribbons.cs:159`,
  `R/ShieldRenderer.cs:71` (when a shield exists), `R/StationDrones.cs:119`, `R/EffectsRenderer.Teleport.cs:122`, `R/EffectsRenderer.Build.cs:54`,
  `R/EffectsRenderer.Fatboy.cs:31`, `R/IconRenderer.cs:72`, `UI/HealthBars.cs:90` or `:142`, `R/UpgradeOverlay.cs:19`, `UI/Minimap.cs:151`,
  `Audio/GameAudio.Motion.cs:41`, `Audio/GameAudio.cs:332`, `UI/Avatars.cs:86`, `UI/ExperimentalAlert.cs:50`. One more runs every 0.08 s
  (`R/EffectsRenderer.Naval.cs:331`), two once per tick (`Audio/GameAudio.Music.cs:32`, `UI/AlertMonitor.cs:63`), two while Shift is held
  (`R/OrderOverlay.cs:109`, `R/SelectionRangeOverlay.cs:66`). Most look for a handful of units (one Fatboy, a few builders) among thousands.
- **Picking**: with a selection, `Input/SelectionController.cs:87` evaluates the context order every frame, and `PickUnit` (`:345`) makes three native
  `GetWorldToScreen` calls per unit: about 49,000 a frame at 16k units. LESSONS_INDEX already has it: "Una chiamata nativa per unità non regge 500
  unità". The pure projector that replaces it exists (`R/OrderOverlay.cs:29`).
- **The sim moves at 10 Hz, the frame at 60**: five poses out of six are recomputed from the same two snapshots.
- **The strategic zoom is all CPU.** Meshes are drawn up to camera distance 260 (`IconRenderer.MeshesVisible`); beyond it 16k units are icons, bars
  and minimap dots, each projected and written on the CPU, every frame. It is the most common view of a large battle.
- `Par` cannot serve the client: a call from a second thread runs inline while the pool is busy, or takes the pool from the sim
  (`src/Rts.Sim/Core/Par.cs:15-17`). Its pool class, `ParPool`, is internal to the sim today.

### 1.2 Special cases of a unit
Drawn beside or inside the loop, each with its own code: construction and upgrade holograms, commander warp-in, submerged, cloaked, stunned, damage
char, cargo, Kennel drones, dying, fog ghosts, the walking Salem, the gallery, jointed CAD models (one instanced draw per moving node), and the V5
part rigs (legs with ground contact, barrels, rotors, treads, arms), only within 110 units of the camera.

### 1.3 Ground, props, particles
- Ground (`R/TerrainRenderer.Lod.cs`): 64 × 64 chunks, four ready meshes each, 28 bytes per vertex: about 1.07 GB at 4096 (est.), and raylib keeps a
  CPU copy, so about 2.1 of the 4.5 GB measured by E1. V14 replaces them.
- The strata shader reads up to 28 textures per pixel in the near path, plus shadow, fog and lights (`R/Shaders/Shaders.Strata.cs`). Albedo, normal
  and roughness depend only on the place, so they could be kept; shadow, fog, lights and caustics cannot.
- The ground is drawn first (`GameSession.Frame.cs:71-76`): every ground pixel later covered by a unit or a tree is shaded for nothing.
- Props (`R/PropRenderer.Nature.cs:147`): every frame visits all 32-unit cells (16,384 at 4096) and writes a matrix per visible tree, though almost
  none ever moves. E4 already delivers only the changes.
- Particles: on the CPU, at most 60,000.

### 1.4 OpenGL
- The game asks for at least 3.3 core; this driver gives **4.6 core** (Mesa 26.2.4, radeonsi). It is the latest OpenGL there is: it dates from 2017,
  and new work goes into Vulkan (section 9). raylib exports the calls for compute shaders, storage buffers and indirect draws; it does not export
  bindless textures or indirect draws with a count from a buffer, and neither is wanted (section 9).
- The raw entry points are loaded in six places with the same line: `R/GpuTimer.cs:31`, `R/DetailTextures.cs:109`, `R/Lights.cs:234`,
  `R/PostFx.cs:82`, `R/Materials/SkyLightGpu.cs:45`, `R/Materials/TerrainStrataGpu.cs:49`.
- Texture slots 0-15 are all taken, chosen file by file. That is not a limit of the hardware: this driver accepts slot numbers up to 159 and 32
  textures in one fragment shader (read 2026-12-22); GL 3.3 guarantees 48 and 16.

### 1.5 Numbers (Ryzen 7 8840U, Radeon 780M; 1080p, High, Release, no vsync unless said)
| What | Value | Source |
|---|---|---|
| `--demo` | 2.7-3.0 ms GPU: ground 1.81, post 0.6-0.9 | V2, V13 |
| 4,800 tanks, camera 110 | 7.1 ms GPU: units 3.6 (**2.0 without V3's materials**), ground 2.25, post 1.1, unit shadows 0.28 | V3, V5 |
| the same, camera 200 (4,794 low-poly units, 393k triangles) | units 1.7-1.9 ms GPU; CPU gather 2.0 ms; whole CPU frame 4.2 ms (at 960×540) | V3, V5, 9b-2 |
| **16,384 units on screen** | gather about 7 ms, whole CPU frame up to about 14 ms, units about 6 ms GPU: **(est.) by proportion** | — |
| Shot list, 30 shots | 2.9-8.9 ms GPU; at wave 16 naval close 9.8, burning base 9.2 | V13, wave 16 |
| Ground with Low's old shader | 3.1-3.4 ms against High's 2.25: **Low pays more than High** | V2 |
| CAD tank, 739,500 triangles | 1 / 10 / 50 units = 183 / 84 / 27 fps: about 0.87 ms per million triangles, its shadow pass included | track C, C2 |
| **The price of small triangles** | 1.25 ms per million, lit pass alone: full mesh against low mesh, 4,794 tanks at camera 200, 960×540, before V3's materials. 4.7 with everything inside, at 1080p with V3's materials. So a cost worked out from a big model is **several times too low** for small units: each of their triangles covers about one pixel, and the card shades pixels in blocks of 2 × 2 | derived from 9b-2, V5 |
| 4096 map, client, Debug build | first frame 19 s, 4.5 GB (2048: 5.5 s, 1.4 GB) | E1 |
| Sim, 16k marching units | 4.5 / 5.0 / 8.5 ms a tick at 1024 / 2048 / 4096 | E1 |

### 1.6 A probable fault found while reading: the ground does not receive the dynamic lights
`TerrainRenderer.Draw` binds the light textures on slots 12 and 13 (`R/TerrainRenderer.cs:126` → `R/Shaders/Atmosphere.cs:45` → `R/Lights.cs:22,
96-101`), then `BindStrata` puts two strata textures on the same slots (`R/TerrainRenderer.cs:133`, `R/TerrainRenderer.Strata.cs:18, 82-83`). From
Medium up both are on. The ground shader then reads terrain masks as if they were lights: it finds no light, and never meets the "no more lights" mark
that ends its loop.
- It would explain two old observations: the light cost of about 1 ms is the same with 16 or 48 lights (HISTORY, V6 report), and the grass beside the
  fireballs is not lit in `screenshots/v7/v7_final_fxtest_1280x720.png` (owner's disk, not in git).
- Expected remedy: two slot numbers of 16 or more, in `R/Lights.cs:22`. Explosions would light the ground, probably for less than today.
- **Not confirmed by a run.** First item of R1.

### 1.7 Verdict
The simulation is ready for the scale; the drawing code is a good renderer for about 5,000 units that asks the CPU about each of them again at every
frame. The pictures, the shaders and the effects are worth keeping. What must change is underneath: where unit data lives, how often it is computed,
and how much geometry a small unit costs.

## 2. The three costs, and what removes each
| Cost at 16k units | Today | Removed by |
|---|---|---|
| Work per unit per frame (pose, copy, matrix, 17 loops, picking) | grows with units × frames | R3 (once per tick, lists), R4 (tables), R5, R6 |
| Triangles and shader cost of small units | one low-poly level; full materials at every size | R7 (levels down to 60-100 triangles, lighter material when small), R8 (parts only where visible) |
| Things that do not change, sent or computed again | trees, wrecks, ground shading, per-frame uploads | R9, R12 |

## 3. Unreal and Unity: what we take, what we leave
Names and purposes from their public documentation; their source was not read (Unreal's needs a licence, Unity's forbids this use). What was read is
open code and published talks: the two pages named at the top.

| Technique | There | Here |
|---|---|---|
| All object data in GPU buffers, instances referred to by number | Unreal GPUScene; Unity BatchRendererGroup, GPU Resident Drawer | **Take**: R4, the heart of the track |
| Data-oriented entities | Unreal Mass; Unity DOTS | The sim has it (`UnitStore`); the client gets it in **R3** |
| The GPU chooses what is visible | Unreal instance culling; Unity GPU culling | **Take if the numbers ask**: R10 (section 4, rule 3) |
| Detail chosen by the error in pixels, made automatically | Nanite's rule; Unreal auto LOD, Unity Mesh LOD | **Take the rule**, with at most six levels per model: R7 |
| Clusters of 128 triangles, software rasteriser | Nanite | Leave. It serves close, enormous meshes; an RTS is made of tiny ones, which Nanite's authors call a problem and hand to impostors |
| Animation spent where it is seen | Unreal Significance Manager, Animation Budget Allocator | **Take**: R8, R13 |
| Ground shaded once and reused | Unreal Runtime Virtual Texture | **Prototype, then decide**: R11, R12 |
| World loaded in pieces | Unreal World Partition; Unity terrain streaming | V14 (wave 18), already planned |
| Shaders prepared before the game | Unreal PSO precaching | **Take**: R2 |
| Resolution that follows the load | both | **Take**: R13 |
| Profiler with named GPU stages | Unreal Insights; Unity Profiler | Exists (`--perf-log`); completed by R1, R2 |
| Render graph | Unreal RDG; Unity Render Graph | Leave: about 15 fixed passes, and OpenGL handles the barriers |
| Virtual shadow maps, Lumen, GPU particles, temporal upscaling | Unreal; Unity has partial equals | Leave, each with a condition: section 9 |
| Visual editors for materials and scenes | both | Leave: agents work on text and automatic tests |

## 4. Design: eight rules
1. **A pose is computed once per tick.** Position, tilt, bank, turret angles: C#, one pure function, once per snapshot. A frame only interpolates
   between two poses, with a rule of about ten lines that exists twice, in C# and in GLSL, and is compared by a test. Picking, bars, effects and
   barrel tips use the C# one. So the logic has no twin on the GPU.
2. **One table, many readers.** Units, parts, CAD models, props, icons, bars and minimap dots read the same rows. A new feature adds a column or a
   flag, not a loop over all units.
3. **The CPU version first, and it may be enough.** On compact tables, testing 16k spheres against the view and choosing their level is a small job:
   0.2-0.4 ms on one thread (est.). Total War: Three Kingdoms shipped that way. The GPU version (R10) is built only if R4's measured numbers ask for
   it. Then the CPU one stays as the reference and the fallback.
4. **One path.** The old loop is deleted at the end of R5, not kept for old hardware: tables can be read with plain GL 3.3 (`samplerBuffer`); only
   compute needs 4.3. "Low" is a look, not another renderer. Two renderers would make every later visual module pay twice.
5. **Each step proves that the picture did not change.** The same frozen frame, drawn by the old and the new way in one process, compared pixel by
   pixel (R1's tool). GPU code also has a self-test against the C# rule.
6. **What stands still is sent once.** Models, props, ground: only changes travel.
7. **Detail follows the size on screen**, with one rule for every model: the error in pixels. Triangles, material, animation rate and shadow detail
   all read it.
8. **Every stage has a budget, and the game holds it**: the governor (R13) trades resolution and detail before frames are lost.

```
sim tick (10 Hz)                       client, once per tick                        client, every frame
snapshot ──────────────► poses + lists (R3, client pool) ─► unit rows, bone rows ─► choose what is visible (R4 CPU / R10 GPU)
E4 changes ────────────► changed props only (R9) ──────────► prop rows              draw: camera, shadows, icons, bars, dots
                                                             (previous + current)   the vertex shader interpolates
```

## 5. The contract (draft)
Shared with track C (S2, S3). **Whoever starts first, S2 or R4, turns it into code as its first commit** (`R/Core/UnitRows.cs` + one GLSL include + a
test of sizes and offsets); the other one uses it. A change after that needs both sessions.

| Table | Size | Content |
|---|---|---|
| **Unit row**, index = sim unit slot | 64 B, previous and current tick | position, scale · rotation (quaternion: heading, tilt, bank) · turret yaw and pitch, damage, build fraction · model, army, flags, first bone and count, tint |
| **Frame row** | the same 64 B, rewritten every frame | what has no slot or is animated by the client: dying units, drones, ghosts, gallery, projectiles |
| **Bone row** | 32 B, previous and current tick | quaternion, position, scale, in model space. The shader does not care who wrote it (CPU now, a compute pass later). Not a matrix: see below |
| **Model row** | about 256 B, fixed | bounds · up to six levels (first index, count, error in units) · turret pivots, rest pose of the bones · material style and scale (today per-model uniforms, `UnitRenderer.Materials.cs`) |
| **Vertex** | 24 B + 16 B for skinned faces | position, packed normal, colour + material tag, **one** bone number of 16 bits (a CAD model has up to 258 joints) · second stream: skin position, layer, distances to the edges (today 60 B, `MeshBuilder.Skin.cs:242`) |

- "Previous" is last tick's buffer: buffers rotate (three of them, so none is written while the GPU reads it), about 1 MB per tick at 16k units.
- A flag says "no previous pose": new unit, teleport (a jump above `SnapshotInterpolator.SnapDistance`), slot reused by another generation.
- Angles are stored unwrapped, so that both sides need only a linear mix.
- **A bone is a rotation and a position, not a matrix.** A 3 × 4 matrix takes 48 B instead of 32, and the mix of two matrices shrinks a part that
  turns fast (30° a tick: by 3 %); the mix of two quaternions does not. Nothing is lost: the joints of the CAD models and V5's parts are all rigid
  motions. The one exception today, the stretched legs of the walking Salem, goes away in R8. 16,000 units with 20 moving bones each send 10 MB per
  tick, 0.1 GB a second; matrices of 64 B rewritten every frame would be 1.2 GB.
- **The camera is subtracted first.** Positions in the rows are map units, 0 to 4,096 on an 81 km map, where a float32 step is 0.00024 units. The
  vertex shader subtracts the camera from both poses before it mixes them, and the view-projection matrix has no translation. Calculated in float32
  (2026-12-22, not looked at on screen): with absolute positions, as today, the error in the far corner of an 81 km map is about 0.1 pixels at camera
  8 and less beyond. At the closest zoom (0.2 units, since 2026-12-17) the vertices of one model move by 1-3 pixels against each other and the whole
  picture by up to 5, differently at every frame: a tremble (under 1 pixel on a 20 km map). With the camera first: 0.0001 pixels. The camera travels
  as focus and offset: its own position in one float32 would be up to 0.8 pixels off at that zoom.
- Bone 0 = body, bone 1 = turret, driven by the unit row; further bones read bone rows, or the model's rest pose when the unit has none. So a far unit
  costs one row.
- What repeats in time (rotors, radars, treads, bob) is a function of time and phase in the shader. Recoil is a function of the time since the shot:
  it is shorter than a tick.
- Detail rule: `pixels of error = error × scale × pixels per unit at distance 1 ÷ distance`; the coarsest level below one pixel (times the governor's
  bias) is drawn.

## 6. Modules
Sizes: S about 700 lines, M about 1,500. Rules for every brief of this track, besides ROADMAP2 section 8: client only, no change to the sim or to
`StateHash`; the A/B of R1 for every change that must not alter the picture; numbers before and after from the same session, with the GPU clock in the
log; Low never costs more than before; the LESSONS_INDEX sections 9 and 12 read first.

### R1 Measurements, instruments, quick wins (S, ~800)
- **Goal**: know what 16k units, an 81 km map and crowds of CAD models cost today, with instruments every later module uses; take the gains that need
  no new design.
- **Must-haves**: (1) fixed scenes: 5k and 16k units marching and fighting at cameras 40 / 110 / 200 / 700, the same on a 4096 map; a slow pan at the
  closest zoom in the far corner of that map (section 5, "The camera is subtracted first"); once S1 is merged, CAD tanks near (1,000 at mixed
  distances) and far (5,000 at camera 200, about all that fit on the screen; 16k at camera 400 with the icons off); (2) a timer per loop of section
  1.1 (today they hide inside "effects" and "input+audio"), memory allocated per frame, the worst frames and not only the averages; (3) in the log: GL
  version and limits, GPU clock when the system exposes it, vsync state: runs at different clocks are not compared; (4) `perf.py`: the client load
  without vsync, plus one crowd scene; the older rows stay apart; (5) the A/B tool: freeze tick, time and particles, draw the same frame with a switch
  off and on, compare the pixels, write a difference image, exit 1 above the threshold; (6) memory by owner (ground, props, units, targets), CPU and
  GPU; (7) quick wins, each measured alone and kept only if it helps: the light slots of section 1.6; picking through `ScreenProjector`, once per
  frame for all its callers; the ground drawn after units and props; a cheaper ground path for Low.
- **Owns**: `R/PerfLog.cs`, `R/FrameProfiler.cs`, new `R/AbCompare.cs`, the client loads of `tools/test/perf.py`, `SelectionController.PickUnit`;
  shared: `GameSession.Frame.cs` (order), `R/Lights.cs` (two numbers), `ClientOptions*` (flags).
- **Depends on**: nothing, except a quiet machine: ask the owner for the window.
- **Checks**: every (est.) of section 1.5 replaced by a measurement; two runs of a scene within 5 %; A/B of a switch that changes nothing = 0
  different pixels; the grass beside an explosion is lit.
- **Risks**: the laptop lowers its clocks (the ground read 4.2 ms with vsync and 1.81 without: the cause is not verified); drawing the ground later
  touches the sky and the depth copy of the water.

### R2 GL layer (S, ~800)
- **Goal**: one place for raw OpenGL, so later modules add buffers and compute without a new loader each.
- **Must-haves**: (1) all entry points loaded once at start, in place of the six loaders; (2) two levels, Tables (GL 3.3) and Compute (4.3), printed
  in the log, with `--gl-level` to force the lower one; (3) buffer helper: create, rotate three copies, read back; (4) **one map of all texture and
  buffer slots**, and a test that reads the shader sources and fails when two textures of one program share a slot; (5) every shader compiled while
  loading, an error is a failure and not a warning; (6) names and groups for debuggers (RenderDoc) in Debug builds; (7) `--gl-selftest`: runs the GPU
  self-tests in a hidden window and exits 0 or 1, one line of the nightly tier; (8) one GLSL function from map position to screen, the camera
  subtracted first (section 5), used by every vertex shader, ground and effects included: two formulas in one picture would move against each other.
- **Owns**: new `R/Gl/*.cs`, the loader blocks of the six files, one line in each of about 12 vertex shaders. **Depends on**: R1 (the A/B tool).
  Research: LESSONS_INDEX section 9 ("Funzioni OpenGL caricate solo al primo uso", "Una sola pila di matrici").
- **Checks**: A/B on the shot list = same pictures (item 8 moves edges by less than 0.1 pixels); no frame above 16.6 ms at the first explosion of a
  battle (shader compilation); the slot test fails on the old numbers of section 1.6.
- **Risks**: raylib remembers GL state: raw calls must put it back explicitly.

### R3 Tick poses and unit lists (M, ~1,500)
- **Goal**: a unit's pose is computed once per tick, and a frame visits only the units it needs. The largest CPU gain of the track, before any GPU
  work.
- **Must-haves**: (1) `PoseTable`: built when a snapshot arrives, in parallel on a small pool of the client's own (`ParPool` opened to the client, or
  its equal; never `Par`); (2) `PoseRules`: pure functions taken from `AddUnit`, bob, bank, tilt and the walking ship, one at a time, each compared
  with the old code's matrices; (3) lists per tick: by pass (solid, hologram, submerged, cloaked), by icon layer, and by what the effects look for
  (damaged, builders at work, aircraft, shields, wakes, teleports, moving sounds, idle engineers and factories, experimentals); (4) every loop of
  section 1.1 reads its list; a client test counts the loops over all units and fails when a new one appears; (5) click, hover and box selection on
  the table with one matrix; (6) the present renderer reads the table, so the gain arrives before R4.
- **Owns**: new `R/Core/PoseTable.cs`, `PoseRules.cs`, `UnitLists.cs`; `UnitRenderer.cs` and a few lines in each file of section 1.1. **Depends on**:
  R1. Beside R2.
- **Checks**: whole CPU frame at 16k units at most half of R1's number; the frame that receives a tick at most 2 ms longer than the others; poses
  equal to the old ones at the tick instants (0.001 units, 0.05°); the sim tick not slower with the client running.
- **Risks**: tilt is read today at the interpolated place, tomorrow at the two ends (visible only on sharp ridges: measure it); leg contact at 10 Hz
  may make feet slide (R8 decides); 15 sim threads and the client pool compete for 8 cores.

### R4 Tables and shared meshes (M, ~1,400)
- **Goal**: geometry and unit data live on the graphics card; each frame the CPU sends only the numbers of the visible units.
- **Must-haves**: (1) section 5 as code, first commit; (2) one vertex and one index buffer for all models, filled at first use, without a CPU copy;
  (3) rows uploaded once per tick; (4) one vertex include for the lit and the shadow pass: rows, interpolation, body and turret; (5) CPU selection
  over compact arrays, for the camera and for the shadow view (casters outside the screen included, which are missing today); (6) one draw per model
  and level, a single multi-draw where GL 4.3 exists; (7) per-model uniforms moved into the model row; (8) `--unit-path old|tables` for the A/B.
- **Owns**: new `R/Core/{UnitRows,UnitTable,MeshPool,UnitPass}.cs`, the vertex part of `R/Shaders/Shaders.Units.cs`, `R/UnitLod.cs`. **Depends on**:
  R2, R3. Research: Recoil's transforms (EXTERNAL section 6), Total War's selection (README).
- **Checks**: A/B equal for the solid units of all 180 blueprints at cameras 20 / 110 / 200; at 16k units at most 100 KB per frame and about 1 MB per
  tick; selection at most 0.5 ms on one thread; GPU `units` not slower than before (± 5 %).
- **Risks**: the vertex shader reads up to eight table entries per vertex: measure it first, on 4,800 tanks at camera 200. If it costs more than 10 %,
  compute the final transform once per visible unit instead.

### R5 Special cases, then the old loop goes (M, ~1,400)
- **Goal**: everything drawn from a unit model passes through the tables, and the old loop is deleted.
- **Must-haves**: one group at a time, each with its A/B: (1) holograms (construction, upgrade, warp-in); (2) submerged; (3) cloak, stun, stealth
  field; (4) char, ghosts, tints; (5) cargo and drones; (6) dying units as frame rows; (7) gallery, studio and stage; (8) barrel tips computed when a
  shot needs them, not recorded for every unit. Blended passes keep an ordered CPU list. V5's rigs of near units stay on their meshes, fed by a list,
  until R8. Last commit: the old loop, its switch and its instance buffers are removed.
- **Owns**: `R/UnitRenderer*.cs`, `R/EffectsRenderer.Muzzle.cs`, the output side of `R/DeathAnimator*.cs`. **Depends on**: R4. Beside R6.
- **Checks**: A/B equal on `--scene fa | cybran | naval | deaths | units8a | experimental`; no loop over all units left in the frame path except the
  selection; the unit renderer ends with fewer lines than it has today (1,805).
- **Risks**: many small rules with a reason each: the brief lists them, and none is dropped in silence.

### R6 Strategic zoom (M, ~1,000)
- **Goal**: beyond camera 260 a 16k-unit battle costs the CPU almost nothing.
- **Must-haves**: (1) icons drawn from the unit rows: projected in the vertex shader, on whole pixels, in today's order (structures, land and sea,
  air, commanders); selection and construction tints as flags; (2) health ticks and bars, shield bars and rank marks the same way; (3) minimap dots
  written to a small texture once per tick, not per frame, with the present rule of one dot per pixel; (4) ghosts and radar contacts as frame rows;
  (5) the same path when the player turns the icons off and meshes stay visible at any distance.
- **Owns**: `R/IconRenderer.cs`, `UI/HealthBars.cs`, the dots of `UI/Minimap*.cs`. **Depends on**: R4. Beside R5.
- **Checks**: 16k icons at camera 700: icons, bars and dots together at most 0.3 ms of CPU; A/B equal at 1280×720 and 1920×1080 and at two interface
  scales.
- **Risks**: overlapping icons must keep a stable order, or they flicker.

### R7 Levels of detail for every model (M, ~1,400)
- **Goal**: triangles and shader cost follow the size on screen, for game models and CAD models, with one rule.
- **Must-haves**: (1) the simplifier; first step = choose between a C# port of meshoptimizer's core (MIT; the original is 2,947 lines) and its native
  library, on the models of all 180 units and S1's ten: borders between bones, hard edges and material tags survive, the error is known in units; (2)
  as many levels as the error rule asks, at most six: full, about a third, about a tenth, and so on down to **60-100 triangles, CAD models included**.
  At camera 200 a T1 tank is 9 × 7 pixels and the CAD tank 21 × 12: one pixel is 11 % and 5 % of their length. The last count comes from a curve
  measured on the far scenes (40 / 80 / 160 / 320 triangles), not from the total of triangles (section 1.5, the price of small ones); (3) made while
  loading, off the frame, for the models of the game in progress; no hitch at the first far view; (4) the error rule of section 5; (5) dithered
  crossfade between levels (moved here from V10); (6) **material by size**: small units use a one-read material, because V3's materials are 1.6 of the
  3.6 ms of 4,800 tanks; (7) shadows use one level less, and fade out below about 8 pixels; (8) a debug view that colours each level.
- **Owns**: `R/MeshLod.cs`, new `R/Core/{LodChain,Simplify}.cs`, the material switch in `R/Shaders/Shaders.Units.cs`. **Depends on**: R4; S1 for the
  CAD models. Research: meshoptimizer, Nanite's error rule.
- **Checks**: error grows with each level and triangle counts stay in the budgets (test); two scenes judged apart, because they press on different
  things: **far** (small triangles, shadow pass: 16k T1 tanks, then 5,000 CAD tanks, at camera 200: units at most 4 ms GPU) and **near and mixed**
  (bones, materials, overdraw: 1,000 CAD tanks at 60 fps); at the switch distance the outline moves by at most one pixel; a filmed zoom without pops.
- **Risks**: a procedural model is made of many small closed pieces that cannot shrink below a few triangles each: the last level needs an outer shell
  or a grid simplification, as `MeshLod` does today. The 4 ms ask for the lighter material and for fewer triangles together: without V3's materials
  and with today's 82 triangles, 16k T1 tanks would still be 4.5 ms (est., from V3's 1.33 ms at camera 200).

### R8 Bones for the game's units (S, ~1,000)
- **Goal**: moving parts wherever they can be seen, not only within 110 units, with one draw per model and level: the same system as the CAD models.
- **Must-haves**: (1) V5's rig writes bone rows once per tick instead of a mesh per part; (2) rotors, radars, treads and recoil as functions of time;
  (3) animation rate by size: every tick when large, every second or fourth tick when small, rest pose below about 8 pixels; (4) the nearest walkers
  place their feet every frame if at 10 Hz they slide; (5) the walking Salem joins the common rig; (6) `R/UnitRenderer.Parts.cs` and the separate part
  meshes are deleted.
- **Owns**: `R/UnitRig.cs`, `R/UnitModels.Rigs.cs`, `R/UnitRenderer.{Parts,WalkingShip}.cs`. **Depends on**: R5; the bone row of section 5 (S2 is the
  CAD half).
- **Checks**: the rig tests unchanged; feet move at most 0.05 units while they stand; at most 1 ms per tick for 5,000 mixed units; one draw per model
  and level.
- **Risks**: fast gaits sampled at 10 Hz: the gait phase, not only the pose, must be interpolated.

### R9 Props, wrecks, projectiles (M, ~1,200)
- **Goal**: what stands still costs the CPU nothing: the 132,000 props of a 4096 map.
- **Must-haves**: (1) trees and rocks as fixed rows, uploaded once and changed only from E4's deltas; (2) cells in a tree (32 / 128 / 512 units), so
  an 81 km map tests hundreds of cells and not 16,384; (3) falling and burning as functions of time from the stored ticks; (4) wrecks from the unit
  models of R4; (5) a last level for forests seen from afar; (6) projectiles as frame rows; (7) lights and fire from the list of burning things.
- **Owns**: `R/PropRenderer*.cs`, the projectile part of `R/EffectsRenderer.cs`. **Depends on**: R4, R7, **after V14** (it sets the map
  sizes and prints what today's props cost there).
- **Checks**: 4096 map: props at most 0.3 ms of CPU at any camera; no upload when nothing changes; a forest fire of 1,000 trees; A/B equal on `--scene
  props`.
- **Risks**: until R9 is merged, big maps draw their props as today, every cell tested each frame: V14 leaves this job to R9 (ROADMAP2 section 5a).

### R10 Selection on the GPU (M, ~1,200) — conditional, decision D2
- **Built only if** the measured CPU selection and its uploads exceed 1.0 ms at 16k units with every view (camera, V10's two shadow cascades, props),
  or parts must be selected one by one.
- **Goal**: the graphics card chooses what is visible, for all views in one pass.
- **Must-haves**: (1) one compute pass with a fixed range per model, level and view and an atomic counter, as Bevy does: no sorting, no prefix sum;
  (2) indirect multi-draw with a count the CPU knows (models alive × levels × views), never one read from a buffer (section 9); the cost of the empty
  commands is measured; (3) blended passes stay on the CPU lists; (4) a self-test at start: 64 invented units, the result read back and compared with
  the CPU's; wrong or missing = CPU selection and one line in the log.
- **Owns**: new `R/Core/GpuSelect.cs`, one compute shader. **Depends on**: R4, R7. Research: Bevy and niagara (EXTERNAL section 6).
- **Checks**: CPU at most 0.1 ms, GPU at most 0.3 ms; the same set as the CPU on 20 recorded cameras; a forced failure falls back without a visible
  change.
- **Risks**: drivers differ: Recoil had to avoid single indirect draws with a base instance on AMD under Windows, and the game is not tested there.

### R11 Ground cache, prototype (S, ~700) — ends with decision D3
- **Goal**: find out whether shading the ground once and reusing it is worth its complexity here.
- **Idea**: square textures around the point the camera looks at, each covering twice the side of the one before, holding albedo, normal and
  roughness. Not a full virtual texture: this camera sees one compact piece of ground, so no page table and no feedback pass are needed. Where a tile
  is not ready **today's shader runs**, so the ground is never blurrier than now.
- **Must-haves**: border strips when the camera pans, a budget of tiles per frame while it zooms, the lighting part unchanged, on two biomes.
  **Owns**: new `R/GroundCache.cs`, a switch in the strata shader. **Depends on**: V14.
- **Go only if all three hold**: ground at least 40 % cheaper at cameras 40 and 110; no difference visible in the A/B; no frame above 16.6 ms in a
  zoom from 700 to 20 and in a fast pan. Otherwise the branch is dropped, R12 is cancelled and V8 builds its own scar map as planned.
- **Risks**: the expected gain is only about 1 ms of today's 2 (est.). The real value is richer ground at a constant cost: scars, roads, foundations.

### R12 Ground cache (M, ~1,500) — only after a "go"
- **Goal**: the ground cost no longer depends on how rich the ground is.
- **Must-haves**: all biomes, cliffs with the three-way projection, compressed or packed formats with a fixed memory ceiling; V8's scars, tread marks
  and building foundations stamped into the cache; a full rebuild after a load or a replay jump without a hitch; Low included.
- **Owns**: the ground files of R11. **Depends on**: R11; agreed with V8. **Checks**: R11's three conditions on every biome; memory at most 200 MB;
  1,000 stamps in a second without a frame above 16.6 ms.
- **Risks**: the sharpest near view (camera 15-30) may still need detail added directly, as Battlefield 3 did.

### R13 Governor and closing (S, ~600)
- **Goal**: the game holds 60 frames per second by itself, and the track closes with measured numbers.
- **Must-haves**: (1) render scale that follows the GPU time, inside targets of fixed size (today a change rebuilds them); (2) then a detail bias,
  then the particle limit, always in this order, slowly and with a dead band; (3) a setting to turn it off; off in screenshots, shot list and
  benchmarks; (4) R1's table measured again; (5) `architecture/rendering.md` rewritten for the new core and thinned; temporary switches removed;
  LESSONS.
- **Owns**: new `R/Governor.cs`; shared `R/PostFx.cs`, `Menus/GraphicsSettings.cs`. **Depends on**: R7, R8, R9.
- **Checks**: the 16k fight at 60 fps with 99 % of frames within 16.6 ms, resolution not below 60 %; no visible pumping in a filmed zoom.
- **Risks**: with vsync on, the GPU time alone misleads (R1's clock finding): use the measured headroom, not one sample.

## 7. Order, decisions, who runs it
```
R1 ─► D1 ─► R2 ∥ R3 ─► R4 ─► R5 ∥ R6 ─► R7 ─► R8 ∥ R9 ─► D2 ─► (R10) ─► R13
S1 ─► R7 (CAD models)       contract of section 5 ─► S2, S3       V14 ─► R9, R11       R11 ─► D3 ─► (R12), V8
```
| Decision | When | Rule fixed now |
|---|---|---|
| **D1** | after R1 | Which gives in first at 16k units? The CPU (expected): the order above. The GPU: R7 goes before R4, on the present meshes. Neither, both under 10 ms: only R2, R3 and the part of R4 that S2 needs are built now; the rest waits for what raises the cost: V10's shadows, or library models in a normal game (ROADMAP2 section 14, question 8) |
| **D2** | after R8 and R9 | R10 only under the condition written in it |
| **D3** | after R11 | R12 only if the three conditions of R11 hold |

- **Who runs it**: its own orchestrator session, like track C, with the rules of WORKFLOW (at most two agents, one per module, a review agent at each
  merge, the owner's yes for each merge).
- **Pairs**: R1 alone, because it measures; R2 ∥ R3; R4 alone; R5 ∥ R6; R7 alone; R8 ∥ R9; R11 and R12 beside any module that does not touch the
  ground. Never together: two modules on `UnitRenderer*` or on `Shaders.Units.cs`.
- **What the owner sees, and when**: R1 explosions that light the ground (if section 1.6 is confirmed); R3 smoother large battles; R6 a fluid
  strategic zoom; R7 armies of thousands without slowdown; R8 legs and rotors that move at every distance; R12 a ground that keeps roads and scars;
  R13 steady 60 fps. R2, R4 and R5 change nothing visible: that is their test.
- **Cost**: at the rate of ROADMAP2 section 10 (6-9 $ per 1,000 lines at list price), about 90-130 $ for all 13 modules, 70-105 $ without R10 and R12.

## 8. Meeting points with the other tracks
**The waves never wait for this track, and do not build its part either** (owner, 2026-12-22: ROADMAP2 section 5a, which holds the split). A module below
keeps only the part written there, whether its partner here is merged or not; until the partner arrives the game keeps what it has today.

| With | Who does what |
|---|---|
| **V14** streamed terrain (wave 18, next client module) | Its place does not change; the props of big maps are R9's. Two requests for its brief: choose the nodes on the CPU and draw them with one instanced call; keep what depends only on the place (albedo, normal, roughness) in ONE shader function, apart from lights and shadows (R11 needs it) |
| **V4** model detail | Out of the plan since 2026-12-22. The shapes are the model library's, their light shell is S1's; the chain of levels and "build LOD off the frame" are R7's |
| **V8** battle scars (wave 20) | Stamps into the ground cache if D3 said "go" before it starts; otherwise its own scar map, as planned |
| **V10** shadows (wave 21) | Keeps the two cascades, the contact shadows and the props in the shadow pass, as extra views of R4's selection. The crossfade between levels, and the rule that drops the shadows of the smallest units, are R7's |
| **I12** unit portraits (wave 20) | After R5 it draws through the tables; before, as planned |
| **S2, S3** (track C) — *proposed, not yet agreed: section 11, R-Q4* | (1) one contract for game and CAD bones, section 5, before S2 starts: one bone number of 16 bits per vertex (S2 has it already), bone rows of 32 B in place of S2's matrices, no bone rows for far units, the camera subtracted first; (2) S3's coarsest level of about 5,000 triangles would cost at least 70 ms for 16k units (est.), and a fourth of 300-500 still 7-12 ms or more at the price of small triangles (section 1.5): S3 goes on to about 500 and then to 60-100; (3) S3's gate (50 tanks at 60 fps) is met by S1 alone: use the two scenes of R7, far and near |
| **E3** sim throughput | Shares the 8 cores with R3's client pool: R3 measures the tick with the client running |
| Files with one owner at a time | `UnitRenderer*`, `InstancedMesh`, `UnitLod`, `MeshLod`: R3-R8, V10 · `TerrainRenderer*`: V14, R11, R12, V8 · `PropRenderer*`: R9, V10 · `IconRenderer`, `HealthBars`, `Minimap`: R3, R6, V14 |
| After R3, every client module | No new loop over all units in the frame path: use the lists. A test enforces it |

## 9. Not planned, and what would reopen it
| Item | Why not now | Reopened by |
|---|---|---|
| Moving the game to Unreal or Unity | The whole client (about 62,000 lines) would be redone, on binary files and visual editors that agents handle badly; the lockstep sim stays ours anyway | a goal this renderer cannot reach after R13 |
| Vulkan | OpenGL 4.6 has every call the plan needs | driver cost above 1 ms of CPU after R4, or a driver fault without a way round |
| Nanite-style clusters | models are small on screen; a few levels are enough | single models above 100,000 triangles seen close, many at once |
| Occlusion culling | the camera looks from above: little is hidden | low camera angles measured with more than 30 % hidden units |
| Virtual shadow maps, cached shadows | one map costs 0.28 ms for 4,800 units | V10's shadow pass above 1 ms |
| Ray-traced or Lumen-style light | far beyond an integrated GPU | a different minimum hardware, decided by the owner |
| Particles on the GPU | 60,000 on the CPU hold today | particles above 1.5 ms of CPU and upload |
| Temporal upscaling (FSR 2+, TSR) | needs motion vectors; smears small moving units | R13 cannot hold 60 fps. The tables already contain the motion |
| Deferred or visibility-buffer shading | 4× anti-aliasing and memory bandwidth on an integrated GPU | more than 8 lights per cell needed |
| Recorded vertex animation | rigid machines are bones; a recording cannot aim or stand on a slope | crowds of soft-bodied creatures |
| Merged meshes for far groups (HLOD) | icons take over at camera 260 | icons off as the default view |
| Pictures in place of the smallest units (impostors) | a mesh of 60 triangles keeps light, shadow, turret angle and team colour | R7's far scene above 4 ms with the smallest level |
| Bindless textures; indirect draws whose count is read from a buffer | they cannot be relied on with Intel cards ([EXTERNAL.md](../research/EXTERNAL.md) section 6). Texture arrays, which the ground and the unit materials already use, and a count known to the CPU do the same work here | Vulkan |

## 10. Targets
| What | Today | End of the track | Proved by |
|---|---|---|---|
| Whole CPU frame, 16k units on screen | about 14 ms (est.) | ≤ 4 ms | R3-R6 |
| Whole CPU frame, strategic zoom, 16k units | not measured | ≤ 3 ms | R3, R6 |
| GPU, units on screen: 16k at camera 200 · 4,800 at camera 110 | about 6 ms (est.) · 3.6 ms | ≤ 4 ms · ≤ 2.5 ms | R7 |
| Data sent per frame at 16k units | about 2.6 MB (est.) | ≤ 100 KB, plus about 1 MB per tick | R4 |
| Moving parts | within 110 units | wherever larger than about 8 pixels | R8 |
| CAD tanks at 60 fps | 50 of them = 27 fps | 1,000 at mixed distances; 5,000 at camera 200 | S1, R7 |
| Props of a 4096 map, CPU | not measured | ≤ 0.3 ms | R9 |
| Ground | 1.8-2.3 ms | 40 % less, or richer at the same cost | R12, if built |
| Frames within 16.6 ms in a 16k fight | not measured | 99 % | R13 |

**Risks of the track as a whole**: it changes the code under every picture (hence rule 5 and small steps); other tracks need the same files (section
8); timings come from a shared laptop whose clocks move (R1); it has run on one graphics card only, and Windows is parked by the owner (hence the
self-tests and the fallback).

## 11. Questions for the owner
The default stands until answered.
- **R-Q1 Start.** R1 now, beside wave 18, in its own session? It needs the machine quiet while it measures. Default: only after the owner's yes.
- **R-Q2 The lights on the ground** (section 1.6). Confirm and fix at once, as a small job of its own, or inside R1? Default: inside R1, first.
- **R-Q3 Old graphics cards.** With OpenGL 3.3 only the game would still run, slower; full speed asks for 4.3 (most PC cards since about 2012; no Mac,
  where Apple stopped at 4.1). Default: accepted.
- **R-Q4 The three corrections to S2 and S3** of the CAD track (section 8). May they go to that session before S2 starts? Default: they wait.
- **R-Q5 Unreal's source.** It would only have been read for its ideas on the ground, never used as a library. Default: no licence. V14 builds the
  ground with CDLOD from the paper in our library, and the talks in research/README.md explain the cached ground of R11.
