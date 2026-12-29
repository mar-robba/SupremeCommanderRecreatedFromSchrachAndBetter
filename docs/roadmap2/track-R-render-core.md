# Roadmap 2 — track R: render core on Vulkan (the drawing part of the custom engine)
> Part of [Roadmap 2](../ROADMAP2.md), the map of the plan, but **outside its waves**: asked by the owner on 2026-12-22. This file is
> the audit of the drawing code and the specification of the modules: briefs are written from it. Where the two disagree on order or
> ownership, ROADMAP2 holds. **Plan only: no code of this track exists yet.**

Written 2026-12-22 on main 4df6a01; the same night **founded again on Vulkan by the owner's decision** (section 0), on main 5bd73d0. The code was
read, nothing was built or run; the Vulkan features of this machine were asked to its drivers. A number marked (est.) is a calculation or a
proportion, never measured; the others were measured by the module named. Outside sources: engine code and Vulkan libraries in
[research/EXTERNAL.md](../research/EXTERNAL.md) section 6, talks in [research/README.md](../research/README.md) "Drawing very large scenes".

## 0. The request and the answer
**The owner's words (2026-12-22)**: "dobbiamo fare un motore custom che si debba avvicinare il più possibile ai tecnicismi e ottimizzazioni di unreal
engine o unity ma che sia fatto su misura per realizzare l'RTS su larghissima scala [...] fortemente orientata a prendere spunto dalle idee [di
Unreal] o anche unity o quello più adatta (non reinventare la ruota [...])"; then "allora dobbiamo fare la roadmap molto grande e ragionata per la
realizzazione di questo miglioramento al motore custo"; then, after the orchestrator had advised to stay on OpenGL: **"no no impongo un mega
refactoring verso vulcan il progetto deve essere robusto dalle proprie radici impostalo nella roadmap del motore"**.

**The answer.**
- **The client moves to Vulkan 1.3, and OpenGL and raylib leave the project.** Not a second renderer beside the first: when the new one draws
  everything the old one draws, the old one is deleted (VK8).
- Simulation, network, saves, the logic of the interface, the models, the look and the effects stay. What is rebuilt is everything between them and
  the machine: window, input, 2D drawing, text, shaders, GPU memory, the frame, and the way units, props and ground reach the graphics card.
- **Vulkan alone does not make the game faster.** At 16k units processor and card give in together (measured by R1, section 1.5: 12.2
  and 13.4 ms in the dearest view, 17.2 and 17.0 once the laptop is hot, against the 16.6 of 60 fps), and the driver is 0.2-1.3 ms of it: the work is ours.
  The speed comes from R3-R9, which are kept. What Vulkan gives is the base: errors reported by name instead of a wrong picture, no hidden state,
  memory and loading under our control, tests that draw without a screen, and techniques that OpenGL does not give on every card (EXTERNAL section 6).
- **Units are ported once.** They are not copied to Vulkan as they are and rewritten afterwards: they arrive already in the tables of section 5.
- The game stays playable at every commit: the OpenGL path was the default until VK8's switch (2026-12-24); it stays, frozen, behind `--gfx gl` until it is deleted.
- 20 modules, about 26,800 lines (24,100 if neither R10 nor R12 is needed), against 13 and 14,500 of the first plan.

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

### 1.4 What the client takes from raylib and OpenGL today
Counted 2026-12-22 on 5bd73d0.
- **201 of the client's 380 files** name raylib (73 in `Rendering/`, 47 `UI/`, 32 `Menus/`, 13 `Input/`, 9 `Sandbox/`, 9 `Audio/`), but only about
  **220 different functions**, and most calls are few and simple: lines, rectangles, triangles, rings, circles, text, scissor, key and mouse state. So
  the door can be replaced once, in one place, instead of 201 times.
- Types that travel through the code: `Color` (847 mentions), `Rectangle` (318), `KeyboardKey` (287), `Mesh` (89), `Shader` (50), `MouseButton` (41),
  `Model` (30), `Sound` (25), `Texture2D` and `Material` (22 each), `Camera3D` (6).
- 34 files call `Rlgl` or load raw OpenGL functions; six of them load them with the same line (`R/GpuTimer.cs:31`, `R/DetailTextures.cs:109`,
  `R/Lights.cs:234`, `R/PostFx.cs:82`, `R/Materials/SkyLightGpu.cs:45`, `R/Materials/TerrainStrataGpu.cs:49`). The heaviest: water (81 calls), CAD
  stage (47), unit status (32), post effects and fog (27 each), instanced meshes (25).
- **34 GLSL 330 sources** in 14 files, written as C# strings, compiled while the game runs. About 1,700 lines in `R/Shaders/`.
- Raylib also gives: the window (GLFW), fonts (`LoadFontEx`, `LoadFontData`, atlas: `UI/Ui.cs:138-179`), images and PNG export, generated meshes, and
  **audio**, in three files only (`Audio/AudioEngine.cs`, `VoiceAnnouncer.cs`, `VoiceTest.cs`).
- OpenGL 4.6 is from 2017 and gets no new work. Texture slots 0-15 are all taken, chosen file by file: section 1.6 is a consequence.
- **This machine speaks Vulkan** (asked to the drivers, 2026-12-22): the Radeon 780M (RADV, Mesa 26.2.4) and llvmpipe, the processor-only driver that
  Mesa installs beside it, both report 1.4 and have everything section 4.2 requires. Missing: the validation layers and the shader compiler, both in
  Ubuntu's packages (section 7).

### 1.5 Numbers (Ryzen 7 8840U, Radeon 780M; 1080p, High, Release, no vsync unless said)
| What | Value | Source |
|---|---|---|
| `--demo` | 3.9 ms GPU: ground 1.72, post 0.62; CPU frame 0.4 ms | R1, 2026-12-23 |
| 5,000 mixed units, camera 110 (3,085 drawn) | 8.6 ms GPU: units 2.7, ground 2.4, post 0.87, unit shadows 0.52; CPU frame 3.1 ms. Before, 4,800 tanks: units 3.6, **2.0 without V3's materials** | R1, 2026-12-23; V3, V5 |
| the same, camera 200 (4,794 low-poly units, 393k triangles) | units 1.7-1.9 ms GPU; CPU gather 2.0 ms; whole CPU frame 4.2 ms (at 960×540) | V3, V5, 9b-2 |
| **16,000 units, camera 200** (8,400-10,100 drawn: no camera shows them all as models) | marching / fighting: gather 3.2 / 3.7 ms, whole CPU frame 8.4 / 12.2 ms, units 3.7 / 4.5 ms GPU, GPU total 10.6 / 13.4 ms | R1, 2026-12-23 |
| Shot list, 30 shots | 3.3-9.2 ms GPU, dearest: naval close 9.2 | R1, 2026-12-23 |
| Presets on 5,000 units, camera 110: Low / Medium / High / Ultra | GPU total 5.0 / 4.0 / 8.6 / 10.1 ms, ground 2.21 / 0.85 / 2.40 / 2.98: Low no longer pays more than High, but **more than Medium** | R1, 2026-12-23 |
| CAD tank, 739,500 triangles | 1 / 10 / 50 units = 183 / 84 / 27 fps: about 0.87 ms per million triangles, its shadow pass included | track C, C2 |
| **The price of small triangles** | 1.25 ms per million, lit pass alone: full mesh against low mesh, 4,794 tanks at camera 200, 960×540, before V3's materials. 4.7 with everything inside, at 1080p with V3's materials. So a cost worked out from a big model is **several times too low** for small units: each of their triangles covers about one pixel, and the card shades pixels in blocks of 2 × 2 | derived from 9b-2, V5 |
| 4096 map, 16,000 marching units, camera 110 / 200 | CPU frame 7.0 / 9.4 ms, GPU 9.7 / 11.2 ms (one cool run each). Process 2.9 GB: 1.03 GB of ground meshes in its memory, and the same 1.03 GB again as GPU buffers (1.9 GB of GPU memory in all). First frame, Debug build: 19 s (2048: 5.5 s) | R1, 2026-12-23; E1 |
| Sim, 16k marching units | 4.5 / 5.0 / 8.5 ms a tick at 1024 / 2048 / 4096 | E1 |

**The crowds** (R1's measuring run, 2026-12-23, commit abcae72; `--scene crowd`, 900 frames, ms). Mesa 26.2.4, kernel 7.0.0-48, mains power, profile
"performance". Each run starts after a 35 s pause; mean GPU clock 1,650-2,100 MHz (800 at rest, 2,700 at most). "Hot" = the same line after minutes of runs back to
back: the laptop then holds the GPU at 920-1,420 MHz and the CPU near 2 GHz. **A player's long battle is nearer to "hot"**; modules are compared cool against cool.

| Units, what they do, camera | Drawn | CPU frame mean / p99 | Gather | Icons | Minimap dots | Driver | GPU total | Units GPU | Ground GPU | Hot: CPU / GPU |
|---|---|---|---|---|---|---|---|---|---|---|
| 5k march 40 | 808 | **2.5** / 7.7 | 1.00 | 0.00 | 0.56 | 0.37 | **7.6** | 2.32 | 2.44 | 4.9 / 9.0 |
| 5k march 110 | 3,084 | **3.1** / 7.8 | 1.31 | 0.00 | 0.63 | 0.48 | **8.6** | 2.66 | 2.37 | 5.5 / 10.3 |
| 5k march 200 | 4,936 | **4.0** / 9.8 | 1.48 | 0.47 | 0.65 | 0.56 | **8.8** | 2.08 | 2.81 | 6.9 / 10.2 |
| 5k march 700 | 0 | **1.8** / 4.3 | 0.00 | 0.55 | 0.62 | 0.20 | **3.0** | 0.00 | 1.19 | 3.0 / 3.2 |
| 5k fight 40 | 612 | **3.7** / 9.7 | 1.02 | 0.00 | 0.58 | 0.60 | **8.9** | 2.27 | 2.69 | 7.2 / 13.7 |
| 5k fight 110 | 3,179 | **5.4** / 12.0 | 1.68 | 0.00 | 0.66 | 0.82 | **10.5** | 3.25 | 2.62 | 8.7 / 13.8 |
| 5k fight 200 | 4,624 | **6.1** / 13.5 | 1.58 | 0.51 | 0.65 | 0.90 | **9.9** | 2.16 | 3.05 | 10.3 / 12.4 |
| 5k fight 700 | 0 | **2.2** / 5.5 | 0.00 | 0.49 | 0.50 | 0.36 | **3.2** | 0.00 | 1.30 | 3.8 / 3.6 |
| 16k march 40 | 718 | **4.3** / 10.8 | 1.68 | 0.00 | 1.01 | 0.40 | **6.9** | 2.27 | 1.82 | 7.7 / 9.2 |
| 16k march 110 | 3,518 | **6.2** / 13.7 | 2.92 | 0.00 | 1.19 | 0.71 | **9.0** | 3.42 | 2.08 | 9.8 / 13.0 |
| 16k march 200 | 8,383 | **8.4** / 16.1 | 3.15 | 1.62 | 1.25 | 0.81 | **10.6** | 3.65 | 2.68 | 12.7 / 13.5 |
| 16k march 700 | 0 | **4.2** / 9.9 | 0.00 | 2.02 | 0.87 | 0.35 | **4.8** | 0.00 | 2.08 | 6.3 / 5.9 |
| 16k fight 40 | 398 | **5.6** / 10.9 | 1.59 | 0.00 | 1.02 | 0.59 | **7.4** | 1.48 | 2.15 | 9.5 / 11.0 |
| 16k fight 110 | 3,849 | **9.5** / 17.7 | 3.14 | 0.00 | 1.40 | 1.18 | **11.4** | 4.04 | 2.46 | 13.8 / 16.6 |
| 16k fight 200 | 10,148 | **12.2** / 22.8 | 3.70 | 2.01 | 1.21 | 1.32 | **13.4** | 4.50 | 3.06 | 17.2 / 17.0 |
| 16k fight 700 | 0 | **5.7** / 10.8 | 0.00 | 1.97 | 0.90 | 0.59 | **5.5** | 0.00 | 2.46 | 7.7 / 6.6 |

- Means of two or three cool runs, within 5 % on CPU frame and GPU total except: 5k march 700 (CPU 1.58-2.25, 3 runs), 16k fight 110 (CPU 8.46-11.20, 3 runs), 16k fight 700 (CPU 5.39-6.11, 3 runs).
  Left out: the first run of 5k march 40 / 110 / 200 and 5k fight 40, made while the CPU was still held at 2 GHz (4.5 / 5.3 / 6.5 / 5.1 ms).
- Driver = time on our thread, with Mesa's own thread on. Without it (`mesa_glthread=false`, camera 110) our thread spends 0.40 ms at 5k and 0.49 at 16k, and the
  whole CPU frame is 3.45 against 3.12 ms at 5k, the same at 16k (6.14 and 6.18): **the driver is a small part of the frame**.
- The instruments cost nothing measurable: 5k march at 110, three runs each in turn, CPU frame 3.09 ms with them and 3.14 with `--perf-plain`.
- The `max` of a `--perf-log` run is not the game: the lines printed once a second make a frame of about 36 ms (`PerfLog.Tick`). Without `--perf-log` the
  worst frame is 10-13 ms at 5k and 18-21 ms at 16k (march, cameras 110 and 200); means move by 3 % at most.
- Where the card's 13.4 ms go (16k fight, camera 200): units 4.5, ground 3.1, effects 1.5-2.4, **the copy of the screen for the water 1.0**, shadows of the units 0.9,
  post 1.0, sky, props and icons about 0.35 each.
- Not measured: the far corner of the 4096 map at the closest zoom (does it tremble?). It wants 7,000 MB free and the machine had 6,300-6,400.

**The same crowds on both engines** (2026-12-24, 22:16, commit 4aec998b, `--scene crowd:16k`, 900 frames, 1080p, ms; mains, profile `performance`, chip under 62 °C before each run, nobody building; two runs
each in turn, the median of three where two differed by more than 5 %). OpenGL is as fast as R1 measured it, so Vulkan's gain is the engine's.

| 16k units, camera | Card: OpenGL | Card: Vulkan | Processor: OpenGL | Processor: Vulkan | Whole frame: OpenGL / Vulkan |
|---|---|---|---|---|---|
| fight 110 | 11.4 | **10.9** | 8.2 | **4.2** | 11.7 / 11.1 |
| fight 200 | 13.5 | **11.5** | 12.6 | **5.6** | 14.6 / 11.7 |
| fight 700 | 5.5 | **5.0** | 5.5 | **2.3** | 6.3 / 5.2 |
| march 110 | 9.1 | **8.4** | 6.3 | **2.2** | 9.4 / 8.6 |

- The processor's work is halved or better, the card's falls by 4 to 15 %: **from here on the card alone sets the pace**; its largest pass is "world" (8.4-8.6 of 11), which R7 cuts.
- Left aside: the first runs of fight 200, dearer on the card on both engines (17.3 and 14.8), cause not known. Without `--fixed-clock` the faster engine shows a moment up to 3 s earlier of the same fight.
- Parts that move near the camera are not in Vulkan's numbers yet (R5 b): cameras nearer than 110 are timed after it.
- The stage `units` (tables and lists of the frame, R5 a's aim 0.1 ms) takes 0.16 ms marching and 0.21 fighting: the aim is not met, by a tenth of a millisecond; nobody hunts it.

### 1.6 A fault found while reading, confirmed and repaired: the ground did not receive the dynamic lights
`TerrainRenderer.Draw` bound the light textures on slots 12 and 13 (`R/TerrainRenderer.cs:126` → `R/Shaders/Atmosphere.cs:45` → `R/Lights.cs:22,
96-101`), then `BindStrata` put two strata textures on the same slots (`R/TerrainRenderer.cs:133`, `R/TerrainRenderer.Strata.cs:18, 82-83`). From
Medium up both are on. The ground shader then read terrain masks as if they were lights: it found no light, and never met the "no more lights" mark
that ends its loop.
- It explains two old observations: the light cost of about 1 ms is the same with 16 or 48 lights (HISTORY, V6 report), and the grass beside the
  fireballs is not lit in `screenshots/v7/v7_final_fxtest_1280x720.png` (owner's disk, not in git).
- **Confirmed by a run and repaired in R1** (2026-12-22): slots 16 and 17 in `R/Lights.cs`. Same command before and after (`--demo --fxtest`, frame
  120, 1280×720): the grass round the fireballs was flat green, now it takes their orange and yellow light. `LightSlotTests` keeps the slots apart.
  The strength of the light on the grass had never been seen, so never tuned. In the new path the fault cannot exist: textures are chosen by number (section 4.2).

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
| Shaders prepared before the game | Unreal PSO precaching | **Take**: VK3 |
| One layer between the game and the graphics API | Unreal RHI; Unity's graphics device | **Take, narrow**: `Rts.Gpu`, one API behind it: VK2, VK3 |
| Textures and buffers by number, without slots | Unreal bindless resources; Unity 6 | **Take**: VK3 |
| Resolution that follows the load | both | **Take**: R13 |
| Profiler with named GPU stages | Unreal Insights; Unity Profiler | Exists (`--perf-log`); completed by R1, VK2 |
| Render graph | Unreal RDG; Unity Render Graph | **Take in small**: a list of about 15 passes that derives the barriers, which Vulkan leaves to us: VK3. No scheduling, no shared memory |
| Virtual shadow maps, Lumen, GPU particles, temporal upscaling | Unreal; Unity has partial equals | Leave, each with a condition: section 9 |
| Visual editors for materials and scenes | both | Leave: agents work on text and automatic tests |

## 4. Design
### 4.1 Nine rules
1. **A pose is computed once per tick.** Position, tilt, bank, turret angles: C#, one pure function, once per snapshot. A frame only interpolates
   between two poses, with a rule of about ten lines that exists twice, in C# and in GLSL, and is compared by a test. Picking, bars, effects and
   barrel tips use the C# one. So the logic has no twin on the GPU.
2. **One table, many readers.** Units, parts, CAD models, props, icons, bars and minimap dots read the same rows. A new feature adds a column or a
   flag, not a loop over all units.
3. **The CPU version first, and it may be enough.** On compact tables, testing 16k spheres against the view and choosing their level is a small job:
   0.2-0.4 ms on one thread (est.). Total War: Three Kingdoms shipped that way. The GPU version (R10) is built only if measured numbers ask for it.
   Then the CPU one stays as the reference.
4. **One path at the end.** OpenGL lives only while the new path is incomplete, frozen: no feature is added to it, and VK8 deletes it. No fallback for
   cards without Vulkan 1.3: a clear message instead. "Low" is a look, not another renderer.
5. **As good as today or better, not a copy of it** (owner, 2026-12-23: WORKFLOW "Owner decisions"). OpenGL against Vulkan: the same frozen frame on
   both, looked at side by side to find **faults**: something missing, wrong, unreadable or flickering, or a picture that looks worse. Those are
   repaired. What is only different stays: no cause is searched, no tolerance is fixed. **What Vulkan can do better, in look or speed, is done the
   better way** ("soprattutto se qualcosa si può fare meglio con vulkan la si faccia"): whoever writes a part asks first how it is best done on
   Vulkan, and does not carry over a way that was only OpenGL's or raylib's. A better way that would make its module clearly larger is a line in
   the report, and the orchestrator places it. The game itself stays (CLAUDE.md hard rule 12). Vulkan against Vulkan: zero different pixels, on the
   processor-only driver (automatic, finds what a change broke).
6. **What stands still is sent once.** Models, props, ground: only changes travel.
7. **Detail follows the size on screen**, with one rule for every model: the error in pixels. Triangles, material, animation rate and shadow detail
   all read it.
8. **Every stage has a budget, and the game holds it**: the governor (R13) trades resolution and detail before frames are lost.
9. **Walls between the layers, kept by a test.** Only `Rts.Gpu` names Vulkan, only `Rts.Platform` names the window library, no other file names
   either. Changing one of the two libraries is then a job of one folder, not of 201 files again.

```
Rts.Sim   Rts.Net                 no drawing, unchanged
   │         │
   └────┬────┘
   Rts.Client      game, interface, effects, models; Rendering/ = the scene as a list of passes
        │
   ┌────┴─────────┐
Rts.Platform   Rts.Gpu            window, input, clipboard, sound out  ·  device, memory, shaders, pipelines, frame list
   (SDL3)      (Vulkan)           neither knows what a unit is

sim tick (10 Hz)                       client, once per tick                        client, every frame
snapshot ──────────────► poses + lists (R3, client pool) ─► unit rows, bone rows ─► choose what is visible (R4 CPU / R10 GPU)
E4 changes ────────────► changed props only (R9) ──────────► prop rows              draw: camera, shadows, icons, bars, dots
                                                             (previous + current)   the vertex shader interpolates
```

### 4.2 The Vulkan base: what is decided, and why
| Question | Decision | Why, and what would change it |
|---|---|---|
| Version | **1.3 required**, checked at start | It has as standard what makes Vulkan bearable: passes without render-pass objects (dynamic rendering), the simpler barriers (synchronization2), one counter per queue (timeline semaphores), textures by number (descriptor indexing), buffers by address. Nothing of 1.4 is needed. DXVK, the layer under most Windows games on Linux, already asks for 1.4 drivers |
| Optional features | asked one by one, printed in the log | draw count read from a buffer, memory budget, fault report: each has a way without it |
| C# binding | **Vortice.Vulkan** (3.4.0, MIT, .NET 10, no dependencies) | Stride, a complete C# engine, uses the same. Silk.NET 2 is updated "ad hoc" while its version 3 is written. Our own binding would be about 2,700 more lines to maintain (Borealis did it) |
| A ready layer instead of Vulkan (SDL_GPU) | no | made for what all systems share: no textures by number; its own documentation sends who wants more elsewhere. The owner asked for the roots |
| Window, input, clipboard, sound out | **SDL3** (zlib licence) through a C# package with its libraries for Linux and Windows | one maintained library for what GLFW and miniaudio do inside raylib. VK2 chooses between `SDL3-CS` and `ppy.SDL3-CS` by trying both |
| GPU memory | **Vulkan Memory Allocator** through Vortice's package | the usual choice. If its library is missing for one system: a block allocator of ours, about 400 lines, behind the same door |
| Shaders | **GLSL 4.6 in files**, compiled to SPIR-V by the build, checked, packed in the game | today's shaders are GLSL already. The player's game holds no compiler; an error stops the build, not a battle. Slang (used by Borealis): one more tool for no gain here |
| Resources | one table of all textures and samplers, chosen **by number**; buffers **by address**; at most 128 bytes of parameters per draw | no slots, so two files cannot take the same one (section 1.6 becomes impossible). 128 bytes is what every driver guarantees |
| Order of the work on the GPU | a short **list of passes** that say what they read and write; the barriers follow from it | the most common Vulkan error is a missing barrier. Unreal's graph in small: no scheduling, no reuse of memory at first |
| Frames | two in flight; what is deleted waits until no frame uses it | one graphics queue. Loading on the transfer queue and compute on its own: only if measured |
| Threads | the main thread records at first; the door allows several lists at once | recording is short when a pass is a few draws; R10's numbers decide |
| Depth | 32-bit float, **reversed** (1 near, 0 far) | even precision from 0.2 units to an 81 km map; replaces today's moving near plane |
| Matrices | System.Numerics as they are | Vulkan's depth range is the one System.Numerics makes, and its memory order is the one GLSL reads: the `Transpose` of CLAUDE.md rule 5 disappears with raylib |

### 4.3 What "robust from the roots" means here, as things that can be checked
1. **No validation message.** The Khronos validation layer, with its synchronization check, runs in every GPU test and in Debug builds: one message =
   a red test.
2. **Tests that draw without a screen.** `tests/Rts.Gpu.Tests` renders on the processor-only driver and compares with small pictures kept in git: same
   result on every run, no graphics card, no window, any machine. It enters the merge gate.
3. **C# and shader agree by test**: sizes and offsets of every shared structure are read back from the compiled shader and compared.
4. **A lost device is an ending, not a freeze**: the game saves itself, writes which pass was running, driver and memory, and closes with a message.
   E15's problem bundle takes that file.
5. **No Vulkan, or too old**: one window that names the card and what is missing.
6. **Window events are tested**: resize, minimise, change of screen, vsync on and off, full screen, two hundred times in a row in a loop.
7. **Memory has an owner**: every allocation carries a name; the log prints megabytes by owner; a test starts and ends ten games and finds nothing
   left.
8. **Nothing is compiled during a battle**: every pipeline is made while loading and kept on disk for the next start.
9. **Everything has a name** in RenderDoc: passes, buffers, textures.

## 5. The contract
Shared with track C (S2, S3). **It is code since R4's first commit** (2026-12-23), which is the reference for every field: `src/Rts.Client/Shaders/UnitRow.cs` + `row.glsl` (the row,
VK3 and R3), `UnitTables.cs` + `units.glsl` (the other tables, and where a corner stands); sizes and offsets: `UnitTableTests`. S2 uses it. A change after that needs both sessions.

| Table | Size | Content |
|---|---|---|
| **Unit row**, index = sim unit slot | 64 B, previous and current tick | position, scale · rotation (quaternion: heading, tilt, bank) · turret yaw (of the map) and pitch, damage, build fraction · model (= the blueprint's number) and army, flags, first bone and count, tint (its alpha = how much, 0 = none). **Filled, not applied yet**: no shader reads the tint, `Stand` leaves the turret's pitch out (R5) |
| **Frame row** | the same 64 B, rewritten every frame | what has no slot or is animated by the client: dying units, drones, ghosts, gallery, projectiles. The list of visible units names it with the top bit of the entry (`UnitEntry.FrameRow`) |
| **Bone row** | 32 B, previous and current tick | quaternion, position, scale, in model space. The shader does not care who wrote it (CPU now, a compute pass later). Not a matrix: see below |
| **Model row**, index = the model of the unit row | 256 B, fixed | sphere, lowest and highest point · up to six levels (first index, count, first vertex, error in units) · up to six turret pivots (today's most: 5, Soul Ripper) · kind (waves, air), use and speed of the turret · material style and scale (today per-model uniforms, `UnitRenderer.Materials.cs`) · where its bones at rest are in the table of bones |
| **Vertex** | 24 B + 16 B in a second buffer | position (of a turret: from its pivot), normal folded on an octahedron, colour + material tag, **one** bone number of 16 bits (a CAD model has up to 258 joints), pivot number · second buffer, which a shadow does not read: place on the face (2 half floats), layer, occlusion, automatic or not, repeats, distances to four edges (4 half floats) |

- "Previous" is last tick's buffer. **Two buffers that change places are enough** (VK3's proof scene, 2026-12-23): `GpuDevice.Upload` copies through a ring, and the
  card orders the copy after the frame that still reads the older buffer. A third one serves only who writes mapped memory directly. About 1 MB per tick at 16k units.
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
- **A turret with several pivots is in the mesh once for each**, so a unit is one entry and body and turrets are one draw. Over all 356 blueprints that adds 5,400 vertices to 605,000.
- Bone 0 = body, bone 1 = turret, driven by the unit row; further bones read bone rows, or the model's rest pose when the unit has none. So a far unit
  costs one row.
- What repeats in time (rotors, radars, treads, bob) is a function of time and phase in the shader. Recoil is a function of the time since the shot:
  it is shorter than a tick.
- Detail rule: `pixels of error = error × scale × pixels per unit at distance 1 ÷ distance`; the coarsest level below one pixel (times the governor's
  bias) is drawn.

## 6. Modules
Two families: **VK1-VK8** build the base and carry the game over; **R1, R3-R13** make it fast. R2 of the first plan (a layer for raw OpenGL) is gone:
VK2 and VK3 take its place. The other numbers did not change, because other files name them.

Sizes: S about 700 lines, M about 1,500. Rules for every brief of this track, besides ROADMAP2 section 8: client only, no change to the sim or to
`StateHash`; the look for faults of rule 5 ("comparison" in the modules below means this) for every change that touches the picture; numbers before and after from the same session, with the GPU
clock in the log; Low never costs more than before; no validation message; the LESSONS_INDEX sections 9 and 12 read first. **Until VK8, a new drawing
feature is not added to the OpenGL path.**

### R1 Reference and measurements (S, ~800)
- **Goal**: know what the present game draws and costs, before touching it. Its pictures are what the new path must equal, its numbers what it must
  beat.
- **Must-haves**: (1) fixed scenes: 5k and 16k units marching and fighting at cameras 40 / 110 / 200 / 700, the same on a 4096 map; a slow pan at the
  closest zoom in the far corner of that map (section 5, "The camera is subtracted first"); once S1 is merged, CAD tanks near (1,000 at mixed
  distances) and far (5,000 at camera 200, about all that fit on the screen; 16k at camera 400 with the icons off); (2) a timer per loop of section
  1.1 (today they hide inside "effects" and "input+audio"), **the time spent inside the driver apart from ours**, memory allocated per frame, the
  worst frames and not only the averages; (3) in the log: driver version and limits, GPU clock when the system exposes it, vsync state: runs at
  different clocks are not compared; (4) `perf.py`: the client load without vsync, plus one crowd scene; the older rows stay apart; (5) **the
  comparison tool**: freeze tick, time and particles, draw, save without loss; compare two runs or two switches pixel by pixel, write a difference
  image, exit 1 above the threshold; (6) memory by owner (ground, props, units, targets), CPU and GPU; (7) **the light slots of section 1.6 put right
  first**, or the reference would hold the fault; picking through `ScreenProjector`, once per frame for all its callers; (8) **the reference set**:
  the 30 shots of the shot list, every `--scene`, every menu and panel at two sizes and two interface scales, on the owner's disk.
- **Owns**: `R/PerfLog.cs`, `R/FrameProfiler.cs`, new `R/AbCompare.cs`, the client loads of `tools/test/perf.py`, `SelectionController.PickUnit`;
  shared: `R/Lights.cs` (two numbers), `ClientOptions*` (flags).
- **Depends on**: nothing, except a quiet machine: ask the owner for the window.
- **Checks**: every (est.) of section 1.5 replaced by a measurement; two runs of a scene within 5 %; a comparison of a run with itself = 0 different
  pixels; the grass beside an explosion is lit.
- **Risks**: the laptop lowers its clocks (the ground read 4.2 ms with vsync and 1.81 without: the cause is not verified); something in the frame may
  not freeze (a random particle, a clock in a shader): it is found here, not in VK5.

### VK1 Our own doors: no file names raylib any more (M, ~1,300 new, about 200 files changed by a script)
- **Goal**: the game speaks to its own small interfaces; raylib becomes one implementation behind them. Nothing visible changes.
- **Must-haves**: (1) new project `src/Rts.Platform`: `Colour`, `RectF`, `Key`, `MouseKey`, camera; window, input, clipboard, cursor, sound out as
  interfaces; (2) `Draw2D` and `Draw3D` in the client: the forty or so shapes the interface and the overlays use, text, scissor, blend modes; (3) an
  image type, PNG in and out and fonts without raylib (candidates: the C# ports of the stb libraries raylib itself uses, so that the letters stay the
  same; to be tried here); (4) our own mesh data in place of raylib's `Mesh` (89 mentions) where models are built; (5) **the change made by a script
  kept in `tools/`**, so that a branch opened before can be converted by running it; (6) a test with the list of files that may still name raylib: the
  list only gets shorter; (7) one line in CLAUDE.md: new client code uses these doors.
- **Owns**: every `using Raylib_cs` outside `Rendering/`, plus the overlays inside it. **Depends on**: R1 (the comparison). **No client branch of
  another track may be open that day** (section 8).
- **Checks**: comparison on the whole reference set = 0 different pixels; the three suites; saved key bindings of an old settings file still load.
- **Risks**: hidden conventions (key repeat, mouse wheel, rounding of lines): the reference set and the input tests must cover them before the change.

### VK2 The device (M, ~1,900)
- **Goal**: `src/Rts.Gpu`, a small Vulkan layer that knows nothing of the game, and a laboratory program that proves it.
- **Must-haves**: (1) start: instance, choice of the card (`--gpu <n>`), required and optional features, the message when they are missing; (2) window
  surface and swapchain through SDL3, with every event of section 4.3 point 6; (3) memory, buffers, textures, samplers, behind numbered handles that
  notice a use after the end; (4) uploads through a ring of memory, reads back for screenshots and tests; (5) two frames in flight, late deletion; (6)
  GPU times per pass, names for RenderDoc, breadcrumbs, the report of a lost device; (7) drawing **without a window**, for tests and screenshots; (8)
  `tools/Rts.GpuLab`: samples that stay in the project (triangle, instances, compute, resize loop); (9) `tests/Rts.Gpu.Tests` on the processor-only
  driver, as a line of `check.py`.
- **Owns**: new folders only, so it can run beside any module. **Depends on**: the packages of section 7. Research: Stride's Vulkan folder (29 files,
  10,500 lines, C#, same binding) and Borealis (EXTERNAL section 6).
- **Checks**: no validation message in any sample; the resize loop; 1,000 resources made and destroyed with nothing left; the same test pictures on
  two runs; the Windows build of the laboratory starts under Wine (no Windows PC: owner, 2026-11-25).
- **Risks**: more code than expected: Stride needs 10,500 lines because it serves phones, Macs and many pass types. Here: one queue, no old API.

### VK3 Shaders, pipelines, list of passes (M, ~1,600)
- **Goal**: everything a pass needs before it can be written in fifty lines.
- **Must-haves**: (1) shaders as files with includes, compiled by the build only when changed, checked by `spirv-val`; reload while running in Debug;
  (2) structures shared with C#, compared by test (section 4.3 point 3); (3) the table of textures by number, buffers by address; (4) pipelines
  described by a small record, made while loading, kept on disk; (5) the list of passes with derived barriers, resolve of the 4× anti-aliasing,
  targets that follow the window; (6) the common includes: map position to screen with the camera subtracted first (section 5), interpolation of a
  row, fog, sun, lights; (7) **the proof scene** in the laboratory: 16,384 instanced tanks with tick interpolation, one shadow map, HDR, 4×
  anti-aliasing, a line of text.
- **Owns**: `src/Rts.Gpu`, `src/Rts.Client/Shaders/`, the laboratory. **Depends on**: VK2. Ends with **decision DV1** (section 7).
- **Checks**: a deliberate error in a shader stops the build with file and line; a wrong offset fails a test; a missing barrier written on purpose is
  reported; the proof scene without messages on both drivers, its CPU time at most 0.5 ms per frame.
- **Risks**: over-building. No feature enters without a pass of this plan that needs it.
- **DV1's numbers** (2026-12-23, `LAB proof --no-validation`, Release; Radeon 780M, radv Mesa 26.2.4; 1920x1080, 4 samples, 16,384 tanks, 594 frames a run, no window;
  each cell the median of three runs taken in turns with 35 s of pause). The machine was **not quiet**: other agents' builds or tests beside every run, load 4.4 at the first, 2.0 at the last, card's clock 1,750-2,020 MHz (median of a run).
  **Taken on battery** (profile `performance`): kept for row against matrix only; the row's own numbers are the ones on mains, below. The 0.5 ms is for the frame with the rows already filled: filling them and the 1 MB upload at a tick are apart (below).

  | ms | row, 300 triangles | matrix, 300 | row, 60 | matrix, 60 |
  |---|---|---|---|---|
  | processor, a frame: median | 0.29 | 0.31 | 0.26 | 0.33 |
  | the same, 99th percentile (the three runs) | 0.45 / 0.59 / 0.87 | 0.60 / 0.74 / 2.96 | 0.63 / 0.66 / 1.88 | 0.66 / 1.01 / 1.20 |
  | card, sun shadow | 3.22 | 3.28 | 1.89 | 1.60 |
  | card, tanks and resolve | 5.39 | 5.57 | 3.56 | 3.67 |
  | card, both (the three runs) | 8.61 / 8.62 / 8.80 | 8.73 / 8.83 / 8.87 | 5.04 / 5.45 / 5.58 | 5.04 / 5.35 / 5.57 |
  | processor, matrices and their upload, not in the frame above | - | 0.99 | - | 1.55 |

  Tone map 0.23-0.27, text 0.005. Of the processor's 0.29: begin 0.045, record 0.144, send 0.096; the wait for the card is 8-9 ms, not counted. On top, at a tick only:
  `Upload` of 1 MB of rows, median 0.10 with 300 triangles, 0.10 to 0.41 with 60; the formula that makes the rows, 1.2 (the scene's, not the engine's).
- **The row cells on mains** (2026-12-24, 22:24, quiet machine, three runs within 0.02 but for the 99th percentile): 300 triangles: processor 0.19 ms, 99th percentile 0.41-0.44, card 7.1 (sun shadow 2.6, tanks and resolve 4.5);
  60 triangles: 0.08, 0.42-0.48, card 3.8 (1.2 and 2.6). `Upload` 0.07. **The aim of 0.5 ms holds for the median and for the 99th percentile.**
  - The 99th percentile over 0.5 ms here came from the machine (battery, other programs): on mains and alone it is under it.
  - Row against matrix: 2 % less with 300 triangles, 2 % more with 60, both inside the spread of the runs: far from the 10 % that would change R4. The tank is rigid, so
    the turret's turn of R4 (a sine and a cosine a corner) is **not** in the row's cell.
  - Pictures at 1280x720: matrix like row but for 0.008 % of the pixels; the processor-only driver against the card: 0.13 % differ by more than 8 of 255. No validation message on either.
  - Under Wine 10 on the same card, without a window (20 frames, 1280x720): equal to Linux to the last bit.

### VK4 Window, input, 2D and text (M, ~1,700)
- **Goal**: `--gfx vk` opens the game's menus, complete, without raylib.
- **Must-haves**: (1) SDL3 behind the doors of VK1: keys, layouts, wheel, cursor shapes, mouse capture of the camera, clipboard, full screen, screen
  scale; (2) `Draw2D` on Vulkan: one vertex stream per frame, one pipeline, textures by number, scissor, blend modes; (3) distance-field text as
  today; (4) icons, minimap picture, thumbnails; (5) screenshots and `--ui-*` flags without a window; (6) all menus and the empty HUD.
- **Owns**: the Vulkan side of `Draw2D`, the SDL3 side of `Rts.Platform`. **Depends on**: VK1, VK3.
- **Checks**: every menu and panel complete and usable (rule 5), text looked at enlarged; 5,000 rectangles and 2,000 letters at most 0.5 ms of
  CPU; every key binding tested on both window libraries; Wayland and X11.
- **Risks**: Wayland does not let a program move the pointer freely: the camera's mouse capture must use the relative mode.

### VK5 The frame: sun, ground, fog, sky (M, ~1,900)
- **Goal**: an empty map drawn by Vulkan, as good as today's or better.
- **Must-haves**: (1) the scene as a list of passes (`R/Scene/`), beside today's order in `GameSession.Frame.cs`, chosen by `--gfx`; (2) HDR target,
  4× anti-aliasing, bloom, tone map, grading, FXAA, render scale inside targets of fixed size (R13 needs it); (3) sun shadow map, light grid; (4) the
  strata ground, with what depends only on the place in **one** shader function (R11 needs it), drawn after what covers it; a cheaper path for Low,
  which today pays more than Medium (ground 2.21 against 0.85 ms, R1); (5) fog of war, sky, deposits; (6) `Draw3D` for the overlays.
- **Owns**: new `R/Scene/*.cs` and the shaders; the OpenGL files are read, not changed. **Depends on**: VK3. Beside VK4.
- **Checks**: every biome and every quality level looked at once for faults (rule 5); GPU time per pass not above today's; no pipeline made after
  loading.
- **Risks**: the picture is the sum of many small choices (gamma, clamp, order): one pass at a time, each looked at before the next.
- **Measure again here**: a light grid of 32 cells × 16 lights in place of 32 × 8. It halves the step at the cell borders, and cost +0.51 ms GPU with 256
  lights on OpenGL (rendering.md "Size of the light grid").

### VK6 Water, particles, effects (M, ~1,900)
- **Goal**: what moves and shines, as good as today's or better.
- **Must-haves**: water with reflection and refraction, particles, ribbons, beams, shields, nuke, build and reclaim effects, decals, projectiles as
  they are today, selection rings and range rings, order lines.
- **Owns**: the drawing side of `R/EffectsRenderer*.cs`, `R/TerrainRenderer.Water.cs`, `R/ParticleInstances.cs`, `R/ShieldRenderer.cs`,
  `R/Ribbons.cs`; the rules of the effects do not change. **Depends on**: VK5. Beside R4.
- **Checks**: comparison on the effect scenes with frozen particles; a battle filmed on both paths and looked at.
- **Measured by R1**: the copy of the screen that refraction reads costs 1.0 ms a frame at camera 200, the water itself 0.3. Copy only where water shows, and nothing
  when none is in view.
- **Risks**: blended effects depend on their order: a wrong one is seen as a fault; today's is known to work.

### VK7 Props and everything else that draws (M, ~1,300)
- **Goal**: `--gfx vk` does all that the game does.
- **Must-haves**: (1) props as instances written again only when they change, the full version is R9; (2) CAD stage, model studio, gallery, sandbox
  tools, `--hitboxes`, `--cad-joints`, cinematic camera, replays; (3) shot list, thumbnails, contact sheets; (4) **a table of every drawing option of
  `docs/COMMANDS.md`, each tried on both paths**.
- **Owns**: `R/PropRenderer*.cs`, `R/Cad/*`, `ModelStudio.cs`, `ShotList*.cs`. **Depends on**: VK6. Beside R5; agreed with track C, whose stage it is.
- **Checks**: the table has no empty line; comparison on `--scene props` and on the stage.
- **Risks**: forgotten corners. The table is the defence.

### VK8 The switch: OpenGL and raylib leave (M, ~1,200 new, about 4,500 deleted)
- **Goal**: one path.
- **Must-haves**, merged in two parts. **First, the switch = the ⚑ restart point** (ROADMAP2 section 5b): (1) Vulkan is the default, `--gfx gl` still
  there; (2) sound through SDL3 with the project's own mixer, compared by the audio tests; (3) packages for Linux and Windows with the new libraries,
  tried under Wine; (4) thumbnails and perf rows taken again; the docs say what is true now. **Then, after one week of the owner's play, the
  deletion**: (5) the OpenGL files, the raylib side of the doors and the package `Raylib-cs` go; (6) CLAUDE.md (rule 5, the project list),
  ARCHITECTURE, `architecture/rendering.md` and DEV_GUIDE lose what spoke of them; LESSONS.
- **Depends on**: VK7, R5, R6. **Needs the owner's yes** for the deletion.
- **Checks**: whole reference set looked at for faults, then taken again on Vulkan as the new reference; nightly tier; a two-hour game and a one-hour replay without a validation message or growing memory; every row of
  R1's table not worse, and the CPU rows at 16k units better.
- **Risks**: a fault only other cards show. The fault report and the message of section 4.3 are there for that.
- **State: the switch is in main since 2026-12-24 (94c9eaa4), parts 1 and 2 done; 3 and 4 not.** By the owner's word it went in without a review and without the merge gate.
- **⚠ Not tested yet, to be done in future** (nothing here is optional before OpenGL is deleted). On the branch alone the four suites were green (67e4c9ed: Client 1,544, Gpu 94, Net 51,
  Sim 1,006); of the join with R5 (b) only the build was tried. Missing: the review of 78c06554 and 67e4c9ed; `check.py merge` and `nightly` on main; the packages for Linux and Windows (a window
  under Wine stopped after 17 pictures at VK2); the whole reference set and the thumbnails on Vulkan; a two-hour game and a one-hour replay (validation messages, memory that grows); `--validation`
  seen red once in a Release build, and the layer missing there; `perf.py --client` with the Vulkan loads; the repaired `gfx_options.py` and `UiGallery`; cards other than the owner's.
  **Jointed CAD models** on Vulkan: done 2026-12-27 (studio and fights on the 780M, beside gl). Open: a crowd of the heaviest models is slower than on gl
  (rendering.md "CAD models"); the way out if it matters is section 5's: one final transform a visible unit instead of the table reads at every corner. Measure again
  when track C's S3 draws the light models (the tank: 32.5k triangles for 739.5k): no work on it before (owner, 2026-12-27). Not tried: the
  sandbox's clip buttons with a mouse, a loaded game.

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
  R1, VK1 (same files). Beside VK3. It does not draw: both paths read its result.
- **Checks**: whole CPU frame at 16k units at most half of R1's number; the frame that receives a tick at most 2 ms longer than the others; poses
  equal to the old ones at the tick instants (0.001 units, 0.05°); the sim tick not slower with the client running.
- **Risks**: tilt is read today at the interpolated place, tomorrow at the two ends (visible only on sharp ridges: measure it); leg contact at 10 Hz
  may make feet slide (R8 decides); 15 sim threads and the client pool compete for 8 cores.

### R4 Units from tables (M, ~1,600)
- **Goal**: the first units drawn by Vulkan, and at once in their final form: geometry and unit data live on the graphics card; each frame the CPU
  sends only the numbers of the visible units.
- **Must-haves**: (1) section 5 as code, first commit; (2) one vertex and one index buffer for all models, filled at first use, without a CPU copy;
  (3) rows uploaded once per tick; (4) one vertex include for the lit and the shadow pass: rows, interpolation, body and turret; (5) CPU selection
  over compact arrays, for the camera and for the shadow view (casters outside the screen included, which are missing today); (6) all models and
  levels of a pass in one indirect call; (7) per-model uniforms moved into the model row; V3's materials with their textures by number.
- **Owns**: new `R/Core/{UnitRows,UnitTable,MeshPool,UnitPass}.cs`, the unit shaders, `R/UnitLod.cs`. **Depends on**: R3, VK5. Beside VK6. Research:
  Recoil's transforms (EXTERNAL section 6), Total War's selection (README).
- **Checks**: the solid units of all 180 blueprints looked at for faults at cameras 20 / 110 / 200; at 16k units at most 100 KB per
  frame and about 1 MB per tick; selection at most 0.5 ms on one thread; GPU `units` not slower than R1's (± 5 %).
- **Risks**: the vertex shader reads up to eight table entries per vertex: VK3's proof scene measures it first. If it costs more than 10 %, compute
  the final transform once per visible unit instead.

### R5 Special cases of a unit (M, ~1,500)
- **Goal**: everything drawn from a unit model passes through the tables; the Vulkan path never has a loop over all units.
- **Must-haves**: one group at a time, each with its comparison: (1) holograms (construction, upgrade, warp-in); (2) submerged; (3) cloak, stun,
  stealth field; (4) char, ghosts, tints; (5) cargo and drones; (6) dying units as frame rows; (7) gallery and studio; (8) barrel tips computed when a
  shot needs them, not recorded for every unit; (9) V5's moving parts of near units, as bone rows from the start, with today's rig as their writer (R8
  extends them to every distance). Blended passes keep an ordered CPU list.
- **Owns**: `R/UnitRenderer*.cs` (read, then deleted by VK8), `R/EffectsRenderer.Muzzle.cs`, the output side of `R/DeathAnimator*.cs`. **Depends on**:
  R4. Beside VK7.
- **Checks**: comparison on `--scene fa | cybran | naval | deaths | units8a | experimental`; the new unit renderer has fewer lines than today's
  (1,805).
- **Risks**: many small rules with a reason each: the brief lists them, and none is dropped in silence.

### R6 Strategic zoom (M, ~1,000)
- **Goal**: beyond camera 260 a 16k-unit battle costs the CPU almost nothing. With R5 it closes the list of what VK8 waits for.
- **Must-haves**: (1) icons drawn from the unit rows: projected in the vertex shader, on whole pixels, in today's order (structures, land and sea,
  air, commanders); selection and construction tints as flags; (2) health ticks and bars, shield bars and rank marks the same way; (3) minimap dots
  written to a small texture once per tick, not per frame, with the present rule of one dot per pixel; (4) ghosts and radar contacts as frame rows;
  (5) the same path when the player turns the icons off and meshes stay visible at any distance.
- **Owns**: `R/IconRenderer.cs`, `UI/HealthBars.cs`, the dots of `UI/Minimap*.cs`. **Depends on**: R4, VK4.
- **Checks**: 16k icons at camera 700: icons, bars and dots together at most 0.3 ms of CPU; comparison at 1280×720 and 1920×1080 and at two interface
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
- **Owns**: `R/MeshLod.cs`, new `R/Core/{LodChain,Simplify}.cs`, the material switch in the unit shader. **Depends on**: VK8; S1 for the CAD models.
  Research: meshoptimizer, Nanite's error rule.
- **Checks**: error grows with each level and triangle counts stay in the budgets (test); two scenes judged apart, because they press on different
  things: **far** (small triangles, shadow pass: R1's 16k fight at camera 200, 10,100 units drawn: at most 2.5 ms GPU against 4.5; then 5,000 CAD tanks there: at most 4 ms) and **near and mixed**
  (bones, materials, overdraw: 1,000 CAD tanks at 60 fps); at the switch distance the outline moves by at most one pixel; a filmed zoom without pops.
- **Risks**: a procedural model is made of many small closed pieces that cannot shrink below a few triangles each: the last level needs an outer shell
  or a grid simplification, as `MeshLod` does today. The 2.5 ms ask for the lighter material and for fewer triangles together: without V3's materials
  and with today's 82 triangles, 10,100 T1 tanks would still be 2.8 ms (est., from V3's 1.33 ms at camera 200).

### R8 Bones for the game's units (S, ~1,000)
- **Goal**: moving parts wherever they can be seen, not only within 110 units, with one draw per model and level: the same system as the CAD models.
- **Must-haves**: (1) V5's rig writes bone rows once per tick for every unit large enough to show them, not only the near ones of R5; (2) rotors,
  radars, treads and recoil as functions of time; (3) animation rate by size: every tick when large, every second or fourth tick when small, rest pose
  below about 8 pixels; (4) the nearest walkers place their feet every frame if at 10 Hz they slide; (5) the walking Salem joins the common rig; (6)
  the separate part meshes are deleted.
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
- **Owns**: `R/PropRenderer*.cs`, the projectile part of `R/EffectsRenderer.cs`. **Depends on**: R4, R7, **after V14** (it sets the map sizes and
  prints what today's props cost there).
- **Checks**: 4096 map: props at most 0.3 ms of CPU at any camera; no upload when nothing changes; a forest fire of 1,000 trees; A/B equal on `--scene
  props`.
- **Risks**: until R9 is merged, big maps draw their props as today, every cell tested each frame: V14 leaves this job to R9 (ROADMAP2 section 5a).

### R10 Selection on the GPU (M, ~1,200) — conditional, decision D2
- **Built only if** the measured CPU selection and its uploads exceed 1.0 ms at 16k units with every view (camera, V10's two shadow cascades, props),
  or parts must be selected one by one. Vulkan makes it easier than the first plan had it, not more needed.
- **Goal**: the graphics card chooses what is visible, for all views in one pass.
- **Must-haves**: (1) one compute pass with a fixed range per model, level and view and an atomic counter, as Bevy does: no sorting, no prefix sum;
  (2) indirect multi-draw with a count the CPU knows (models alive × levels × views), or read from a buffer where the card offers it (optional in
  section 4.2); the cost of the empty commands is measured; (3) blended passes stay on the CPU lists; (4) a self-test at start: 64 invented units, the
  result read back and compared with the CPU's; wrong or missing = CPU selection and one line in the log.
- **Owns**: new `R/Core/GpuSelect.cs`, one compute shader. **Depends on**: R4, R7. Research: Bevy and niagara (EXTERNAL section 6).
- **Checks**: CPU at most 0.1 ms, GPU at most 0.3 ms; the same set as the CPU on 20 recorded cameras; a forced failure falls back without a visible
  change.
- **Risks**: drivers differ, and the game is not tested under Windows: hence the self-test.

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
- **Must-haves**: (1) render scale that follows the GPU time, inside VK5's targets of fixed size; (2) then a detail bias, then the particle limit,
  always in this order, slowly and with a dead band; (3) a setting to turn it off; off in screenshots, shot list and benchmarks; (4) R1's table
  measured again; (5) `architecture/rendering.md` rewritten for the new core and thinned; temporary switches removed; LESSONS.
- **Owns**: new `R/Governor.cs`; shared `R/Scene/`, `Menus/GraphicsSettings.cs`. **Depends on**: R7, R8, R9.
- **Checks**: the 16k fight at 60 fps with 99 % of frames within 16.6 ms, resolution not below 60 %; no visible pumping in a filmed zoom.
- **Risks**: with vsync on, the GPU time alone misleads (R1's clock finding): use the measured headroom, not one sample.

## 7. Order, decisions, who runs it
```
R1 ─► VK1 ∥ VK2 ─► R3 ∥ VK3 ─► DV1 ─► VK4 ∥ VK5 ─► VK6 ∥ R4 ─► VK7 ∥ R5 ─► R6 ─► VK8        ⚑ Vulkan is the normal engine
VK8 ─► OpenGL and raylib deleted;  D1 ─► R7 ─► R8 ∥ R9 ─► D2 ─► (R10) ─► R13        the speed
S1 ─► R7 (CAD models)     R4 ─► S2, S3     VK8's switch = ⚑ RESTART POINT of all the other work     V14 ─► R9, R11     R11 ─► D3 ─► (R12), V8
```
| Decision | When | Rule fixed now |
|---|---|---|
| **DV1** | after VK3, before the game is touched by Vulkan | The proof scene is right on both drivers, without messages, at most 0.5 ms of CPU, and starts under Wine: go on. A library fails (binding, SDL3, memory): it is replaced now, behind its door, and the proof is repeated. Whether to go to Vulkan is **not** open: the owner decided it |
| **D1** | after VK8 | R1's scenes again. Which gives in first at 16k units? The CPU: R9, without its last level for forests, before R7. The GPU: the order above. R1 (b), still on OpenGL: the card, by little (13.4 against 12.2 ms), and R3-R6 take work from the processor only: the order above stands |
| **D2** | after R8 and R9 | R10 only under the condition written in it |
| **D3** | after R11 | R12 only if the three conditions of R11 hold |

- **Who runs it**: one orchestrator session, with the rules of WORKFLOW (a review agent at each merge; merged without asking when reviewed and
  green). Two things ask for the owner's yes: the start (given 2026-12-22), and the deletion of OpenGL (VK8). Until VK8's switch it is the only track
  that runs (ROADMAP2 section 5b).
- **How many agents** (owner, 2026-12-22): up to **5 at a time until the restart point**, sub-agents and review agents counted. One level only: no
  coordinator between the orchestrator and the module agents (it cost a third of 6a, 6b and 7a), no second orchestrator (the modules share one
  contract, section 5). Five is a ceiling, not a target: a usage window holds a fixed amount of work (WORKFLOW "Usage limits"), so an agent starts
  only when its files are its own and what it depends on is merged. Where there is room: VK2 beside R1 (a) and beside VK1 (new folders only);
  R3 ∥ VK3; VK4 and VK5 in two parts each, VK6 in two beside R4, VK7 beside R5, the parts cut by files after the first commit has fixed the shared
  types. R1 (b) and every timing run: alone on the machine. One full gate at a time.
- **Never together**: VK1 and any other module that edits client files; two modules on the unit shaders or on the list of passes.
- **A point of no regret at every step**: until VK8 the default game is the OpenGL one, whole. R1, VK1 and R3 are worth having alone.
- **What the owner sees, and when**: R1 explosions that light the ground (if section 1.6 is confirmed); R3 smoother large battles; VK4 the menus on
  Vulkan (`--gfx vk`); VK5 an empty map; R4 the first units; VK8 the whole game, as good to the eye as today or better; then R7 armies of thousands without
  slowdown; R8 legs and rotors that move at every distance; R12 a ground that keeps roads and scars; R13 steady 60 fps.
- **To install before VK2** (Ubuntu's own packages, present in its archive on 2026-12-22): `vulkan-validationlayers`, `vulkan-tools`, `glslc`,
  `glslang-tools`, `spirv-tools`; RenderDoc from its site. They need the administrator's password: the owner runs one command.
- **Size and cost**: base VK1-VK8 about 12,800 lines, R modules about 14,000; 24,100 in all without R10 and R12. The last 25 modules with a recorded
  cost took 12 $ per 1,000 lines on average at list price, from 5 to 19 (HISTORY): about **290-320 $**, and up to 450 if the ports cost like the
  dearest ones. The first plan's 90-130 $ used the older figure of 6-9 $ and was too low even for its own size. At about 2,000 merged lines per usage
  window (WORKFLOW "What a module costs") it is 12-14 full windows; the part before the restart point (19,200 lines, about 230 $) is some ten: **one to
  two weeks** with nothing else running (est.).
- **Size as it came out** (2026-12-24, at VK5's merge): the seven modules in main took 0.8 to 1.5 times their plan in code (R1 and VK1 three to four times, VK1
  mostly by script) and 30-70 % on top in tests: 17,800 lines of code, 7,300 of tests. Left before the switch, in code: the rest of R4 and VK6 1,500, VK7 1,300, R5 1,500, R6 1,000, first
  part of VK8 1,200 = 6,500, with tests about 9,700. The steps wait for each other (R4 + VK6, VK7 + R5, R6, VK8): **3 to 4 usage windows** from the night of 2026-12-24 (est.).

## 8. Meeting points with the other tracks
**The engine first** (owner, 2026-12-22): until VK8's switch, the **restart point** of ROADMAP2 section 5b, no other module of the project starts. The
column "When" is what each one needs from this track, all of it there at the restart point. **The waves do not build this track's part** (ROADMAP2
section 5a, which holds the split).

| With | When | Who does what |
|---|---|---|
| Branches open when VK1 starts | they wait | VK1 touches about 200 files by script. At the restart point each branch takes main in and runs the same script on itself |
| **I2, I6a, I6b, I7, I8, I11** interface, menus, input | after VK1 | They use the doors of VK1 |
| **V14** streamed terrain (wave 18) | **after VK5, on Vulkan only** | Its content does not change; the props of big maps are R9's. Two requests for its brief: choose the nodes on the CPU and draw them with one indirect call; keep what depends only on the place (albedo, normal, roughness) in the ONE shader function VK5 makes, apart from lights and shadows (R11 needs it) |
| **V4** model detail | — | Out of the plan since 2026-12-22. The shapes are the model library's, their light shell is S1's; the chain of levels and "build LOD off the frame" are R7's |
| **V8** battle scars (wave 20) | after VK8 | Stamps into the ground cache if D3 said "go" before it starts; otherwise its own scar map, as planned |
| **V10** shadows (wave 21) | after VK8 | Keeps the two cascades, the contact shadows and the props in the shadow pass, as extra views of R4's selection. The crossfade between levels, and the rule that drops the shadows of the smallest units, are R7's |
| **I12** unit portraits (wave 20) | after R5 | Draws through the tables, without a window |
| **V13** second pass (wave 22) | after VK8 | As planned |
| **S2, S3** (track C) — *proposed, not yet agreed: section 11, R-Q4* | the file format any time, **the drawing after R4** | (1) one contract for game and CAD bones, section 5: one bone number of 16 bits per vertex (S2 has it already), bone rows of 32 B in place of S2's matrices, no bone rows for far units, the camera subtracted first; (2) S3's coarsest level of about 5,000 triangles would cost at least 70 ms for 16k units (est.), and a fourth of 300-500 still 7-12 ms or more at the price of small triangles (section 1.5): S3 goes on to about 500 and then to 60-100; (3) S3's gate (50 tanks at 60 fps) is met by S1 alone: use the two scenes of R7, far and near |
| **C / G modules** on the stage | until VK7 on OpenGL | VK7 carries the stage over; the files with the motion rules do not change |
| **E3** sim throughput | — | Shares the 8 cores with R3's client pool: R3 measures the tick with the client running |
| **E15** packaging and crash reports (wave 21) | after VK8 | Takes the lost-device file of section 4.3 into its bundle; the packages carry the new libraries |
| Files with one owner at a time | — | `UnitRenderer*`, `InstancedMesh`, `UnitLod`, `MeshLod`: R3-R8, V10 · `TerrainRenderer*`: VK5, V14, R11, R12, V8 · `PropRenderer*`: VK7, R9, V10 · `IconRenderer`, `HealthBars`, `Minimap`: R3, VK4, R6, V14 |
| After R3, every client module | — | No new loop over all units in the frame path: use the lists. A test enforces it |

## 9. Not planned, and what would reopen it
| Item | Why not now | Reopened by |
|---|---|---|
| Moving the game to Unreal or Unity | The whole client (about 62,000 lines) would be redone, on binary files and visual editors that agents handle badly; the lockstep sim stays ours anyway | a goal this renderer cannot reach after R13 |
| Staying on OpenGL, or keeping it as a fallback | the owner decided on 2026-12-22; two paths make every later visual module pay twice | nothing |
| Direct3D 12, Metal, consoles | Vulkan covers Linux and Windows | a system the owner wants and Vulkan does not reach; `Rts.Gpu` is the only folder to change |
| Compute on its own queue, several recording threads | one queue and one thread are enough for about 15 passes | R1's scenes with more than 1 ms of recording, or a GPU that waits |
| Ray tracing, mesh shaders | Vulkan offers them; an integrated GPU and tiny units gain nothing | a different minimum hardware, decided by the owner |
| Nanite-style clusters | models are small on screen; a few levels are enough | single models above 100,000 triangles seen close, many at once |
| Occlusion culling | the camera looks from above: little is hidden | low camera angles measured with more than 30 % hidden units |
| Virtual shadow maps, cached shadows | one map costs 0.28 ms for 4,800 units | V10's shadow pass above 1 ms |
| Ray-traced or Lumen-style light | far beyond an integrated GPU | a different minimum hardware, decided by the owner |
| Particles on the GPU | 60,000 on the CPU hold today | particles above 1.5 ms of CPU and upload |
| Temporal upscaling (FSR 2+, TSR) | needs motion vectors; smears small moving units | R13 cannot hold 60 fps. The tables already contain the motion |
| Deferred or visibility-buffer shading | 4× anti-aliasing and memory bandwidth on an integrated GPU | more than 8 lights per cell needed (R1: 16 cost +0.1 ms GPU in a fight, +0.5 with 256 lights) |
| Recorded vertex animation | rigid machines are bones; a recording cannot aim or stand on a slope | crowds of soft-bodied creatures |
| Merged meshes for far groups (HLOD) | icons take over at camera 260 | icons off as the default view |
| Pictures in place of the smallest units (impostors) | a mesh of 60 triangles keeps light, shadow, turret angle and team colour | R7's far scene above 4 ms with the smallest level |

## 10. Targets
| What | Today | End of the track | Proved by |
|---|---|---|---|
| Whole CPU frame, 16k units at camera 200, marching / fighting | 8.4 / 12.2 ms | ≤ 4 ms | R3-R6 |
| Whole CPU frame, strategic zoom, 16k units | 4.2 / 5.7 ms | ≤ 3 ms | R3, R6 |
| GPU, units: 16k fight at camera 200 (10,100 drawn) · 5k march at camera 110 (3,084 drawn) | 4.5 · 2.7 ms | ≤ 2.5 · ≤ 1.9 ms (the old aims, 4 ms for 16,384 drawn and 2.5 for 4,800, brought to what a camera shows) | R7 |
| Data sent per frame at 16k units | about 2.6 MB (est.) | ≤ 100 KB, plus about 1 MB per tick | R4 |
| Moving parts | within 110 units | wherever larger than about 8 pixels | R8 |
| CAD tanks at 60 fps | 50 of them = 27 fps | 1,000 at mixed distances; 5,000 at camera 200 | S1, R7 |
| Props of a 4096 map, CPU | not measured | ≤ 0.3 ms | R9 |
| Ground | 1.8-2.3 ms | 40 % less, or richer at the same cost | R12, if built |
| Frames within 16.6 ms in a 16k fight | 99th percentile of the CPU frame alone: 22.8 ms at camera 200; GPU mean 13.4 cool, 17.0 hot | 99 %, laptop hot | R13 |
| Files of the client that name the graphics or window library | 201 of 380 | 0 (two folders of their own) | VK1, VK8 |
| Validation messages in tests and in a two-hour game | no such check | 0 | VK2-VK8 |
| Drawing tests that run without screen and graphics card | none | every pass, in the merge gate | VK2-VK7 |
| Pipelines made after loading | compiled at first use | 0 | VK3, VK8 |

**Risks of the track as a whole**: it replaces the code under every picture (hence rule 5 and small steps), and a wrong Vulkan call can hang a card
where OpenGL would have drawn a wrong picture (hence section 4.3); for some weeks two paths live side by side, and what is added to the old one is
lost (section 8); it depends on two C# packages kept by few people (hence the walls of rule 9); timings come from a shared laptop whose clocks move
(R1: after minutes of load frames take 1.2 to 2 times as long; cool is compared with cool); it runs on one graphics card and one processor-only driver, and Windows is parked by the owner: other cards stay unverified until someone tries
them.

## 11. Questions for the owner
The default stands until answered. **Closed**: whether to go to Vulkan (yes, imposed on 2026-12-22); R-Q2, the lights on the ground (inside R1, first,
because the reference pictures need them right); R-Q5, Unreal's source (no licence); R-Q6, whether the modules that draw wait for the base (yes, and
all the others with them: ROADMAP2 section 5b).
- **R-Q1 Start.** R1 now, in its own session? It needs the machine quiet while it measures. Default: only after the owner's yes.
- **R-Q3 Old graphics cards.** The game will ask for Vulkan 1.3. From memory, not checked (VK2 had one card and the processor-only driver): NVIDIA since about 2014, AMD since about 2016,
  Intel since about 2015, with recent drivers; older ones no longer start the game, and there is no Mac version. Default: accepted, it follows from
  the decision.
- **R-Q4 The corrections to S2 and S3** of the CAD track (section 8). May they go to that session? With Vulkan there is one more: their drawing part
  waits for R4, or it is written twice. Default: they wait.
