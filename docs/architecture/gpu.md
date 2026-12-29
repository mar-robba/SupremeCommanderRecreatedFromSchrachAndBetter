# GPU: Rts.Gpu, the small Vulkan layer (track R, VK2 and VK3)

`src/Rts.Gpu` draws with Vulkan 1.3 and knows nothing of the game; `tools/Rts.GpuLab` is the program that shows it, `tests/Rts.Gpu.Tests`
the proof. The game draws its frame with it unless `--gfx gl` is given ("The game's frame" below). Design and decisions: [track R](../roadmap2/track-R-render-core.md) sections 4.1-4.3.

**Contracts of this area**
- Only `src/Rts.Gpu` names Vulkan, and no public type of it shows a type of the binding. It does not name the window library: a window is an
  `IGpuSurfaceSource` (instance extensions, a surface, the size in pixels; size zero = nothing to draw to).
  `ContractTests` checks both; the binding is named on purpose in it and in the tests that stand for a window or a driver: `SwapchainTests`, `NoWindow`, `StandIn`, `DriverFailureTests`, `BarrierTests`.
- One thread records and submits: the one that made the device; a Debug build throws at a call from another. One graphics queue, two frames in flight, one timeline semaphore that counts submissions; whatever waits for
  the card keeps the number it waits for. What is destroyed is freed when the frames that may use it are over.
- Resources are numbered handles with an owner's name; a use after the end throws, a forgotten one is an error at `GpuDevice.Dispose`.
  A call at the wrong moment (a draw outside a pass, an image outside a frame) throws before it reaches the driver.
- **A frame is a list of passes; each declares what it draws into, reads and writes, and the barriers follow** from that and from the last use of
  each resource, the frame before included. The order of the passes is the order of the code. Inside a pass there is no barrier: a dispatch that reads what
  another wrote is a pass of its own. Reading what nobody wrote, or keeping a content that is not there, is refused by name. A resource has one use in a pass;
  only the same reading of a buffer may be named again (units and wrecks both name the pool of models).
- **A target as large as the picture** (`CreateTarget`) keeps its handle when `ResizeTargets` gives it another size, and is a new image with another
  number and nothing in it: take the number in the pass, never keep it. A `divisor` makes it a part of that size (the levels of a bloom, each a target of
  its own: a target has one level). A scene drawn smaller than its targets sets `GpuCommands.Area` in the pass. Each pass sets its own pipeline: a draw
  before `SetPipeline` is refused, and before `Push` when a shader of the pipeline takes parameters: push them in every pass; within a pass they stay when the pipeline changes. A target of 4 samples ends in the pass that resolves it (`Color(.., resolve:)`,
  `Depth(.., resolve:)`); a later pass that wants to keep it is refused by name. A resolved depth is one that was there, never a mean: the farthest of the
  pixel's samples, or the first on a card that cannot choose (the processor-only driver). Farthest, because smoke behind a hull then
  covers the pixels of its edge too; with the nearest a line of bare ground stands between the two (seen enlarged, 2026-12-24).
- **Hidden by a depth and reading it in one pass**: `GpuPass.Behind(depth)` tests against an earlier pass's depth and writes none; its shaders may read the same depth
  (`NumberOf`). A pipeline that writes depth is refused there. For this a depth that shaders read is always in the arrangement `DepthStencilReadOnlyOptimal`.
- `GpuPipeline.Blend` has two ways: `GpuBlend.ByAlpha` (the interface, `Draw3D`) and `GpuBlend.Premultiplied` (effects, water): with alpha 0 it only adds light.
- **Textures by number, buffers by address.** One table of textures and samplers for the whole device (in GLSL the macro of `table.glsl`), 128 bytes of
  parameters a draw. `GpuCommands.AddressOf` and `NumberOf` answer only the pass that declared, before `Begin`, to read or write the resource in a shader (as a target, as `Indices` or as `Draws` is not enough); a texture filled by upload needs no
  declaration and keeps its number (`GpuDevice.NumberOf`). A number is used again only when no frame reads it.
- **Many draws in one call**: `GpuCommands.DrawIndexedIndirect` reads rows of `IndexedDraw` (20 bytes) from a buffer the pass declares with `Draws`. The layer checks
  that the rows exist, not what they say. Two features for it are asked of every card (`GpuAdapter.Required`).
- An exception out of `EndFrame` or of an upload ends the device: dispose it. A frame without an image of the window (late, out of sight) is sent like any other.
- **Every wait has an end.** The card: `GpuDevice.HangSeconds` (20 s), then it counts as lost; the waits of Vulkan without a limit (queue,
  device) come only after that one. An image of the window: 250 ms, then `GpuSwapchain.Acquire` gives null and the frame goes on without a picture.
- A lost device is an ending: `GpuDevice.Lost` once with a `GpuLostReport`, then `GpuDeviceLostException` from every call. A handler that
  throws becomes a message, the others still run. The `Dispose` of device and swapchain reports a failure of the card and goes on freeing, without an
  exception; after a hang nothing is freed. The size asked of a window is compared with the size asked before, never with the size given; a driver that keeps answering Suboptimal gets new images once for a size. A window's surface that is lost costs the
  picture of the frame, and the next frame makes another; when the window gives none: `GpuSurfaceLostException`, an ending of the game like a lost device.
- One message of the validation layer = a red test. A machine without the loader, the layer or the processor-only driver: red, with the
  package's name in the words `tools/test/check.py` reads.

**Files**
| File | Holds |
|---|---|
| `GpuOptions.cs`, `GpuException.cs` | what a device is made with, the cards as listed, the surface source; the errors |
| `GpuInstance.cs`, `GpuAdapter.cs` | loader, validation and its messages; what each card has or lacks, and the choice (`--gpu`, or by kind) |
| `GpuDevice.cs` | start and end; its parts: `GpuDevice.Frames.cs` (frames, submissions, late deletion, GPU times), `GpuDevice.Resources.cs` (memory, buffers, textures, samplers), `GpuDevice.Transfers.cs` (upload ring, reading back), `GpuDevice.Pipelines.cs`, `GpuDevice.Lost.cs` (breadcrumbs, markers, the report) |
| `GpuPass.cs`, `GpuUse.cs` | what a pass declares, and what it is refused; the uses, and the barriers between them |
| `GpuCommands.cs`, `IndexedDraw.cs`, `GpuDevice.Table.cs` | what a frame records: passes, draws, addresses and numbers; the table behind the numbers |
| `GpuSwapchain.cs` | the images of a window: resize, vsync, lost surface |
| `GpuLostReport.cs` | the report's text and how far each pass got |
| `GpuPipeline.cs`, `PipelineFile.cs` | the record a pipeline is made from, and its shaders; the file of compiled pipelines |
| `HandlePool.cs`, `Handles.cs` | numbers with a generation (adapted from s&box Borealis, MIT, notice in the file) |
| `src/Rts.Client/Shaders/`: `view.glsl`, `row.glsl`, `sun.glsl`, `fog.glsl`, `lights.glsl`, `sky.glsl`, `world.glsl`; `FrameData.cs`, `UnitRow.cs` | the common includes, and their C# twins (below, "Common includes") |
| `units.glsl`, `UnitTables.cs` in the same folder | R4: bones, models, vertices and the list of visible units, and `Stand`: where a corner of a unit stands at this frame ("Units" below) |
| `tools/Rts.GpuLab/`: `Samples/ProofSample.cs`, `ProofRun.cs`, `Shaders/proof*` | the proof scene (16,384 tanks from unit rows, sun shadow, 4 samples, tone map, a line of text) and what draws it without a window and measures it |

**Shaders**
- GLSL 4.6 in `Shaders/*.vert|.frag|.comp` of the project that uses them; a project that imports `tools/gpu/Shaders.targets` gets them compiled by
  its build and embedded as `FILE.spv`. The paths come from the build (the tool's from its project reference), so an artifacts folder works too. Includes (`*.glsl`) are looked for beside the shader, then in the folder `Shaders/` of Rts.Gpu and of Rts.Client.
- `tools/Rts.ShaderBuild` compiles, with the compiler inside a package: no tool of the system. It starts only when a file is newer than its result, or one was added, renamed or deleted, and
  compiles only what changed by content (source, includes, its own version). A fault stops the build with file and line, also inside an include;
  `spirv-val` runs where it is installed. No program of ours refers to it: the game holds no compiler.
- A shadow map is read with `FromTableCompared` and a sampler made with `compare`: 1 where the depth given is the nearer (greater) one or the same.
- Names stay in the SPIR-V (compiled with `-g`): the twin of a shader's structure or parameter block is the C# struct **of the same name**, unique in
  the project. `SharedStructTests` compares members, offsets and sizes with what the compiler wrote, for every shader of the laboratory,
  and names the structures that must be there: one that is gone, or new, is red until the list says so.
  The game's own shaders: `InterfaceSheetTests` does the same with a list of its own; where two C# structs have the name, that of `ShaderData` counts.
- **Reload**, only in a Debug build: the laboratory's `ShaderReload` looks at the files' times, runs the build's compiler as a process and gives the
  device what came out (`GpuDevice.ReplaceShaders`: same handles, all pipelines or none). A broken shader keeps the old ones and prints its error. The paths
  it needs are attributes that `Shaders.targets` writes into Debug assemblies alone.

**The game's frame** (VK4; `src/Rts.Client/Backend/Vulkan/`)
- `VulkanWindow` opens and closes the frame at `GameWindow.BeginFrame` / `EndFrame`; `VulkanFrame` holds the device, one picture of the window's size (`Target`, display-encoded colours) and its copy to
  the window. Order: the scene, at its marked place in `GameSession.FrameVulkan.cs`, then what `Draw2D` collected, then the copy.
- A pass into `Target` declares `Color(frame.Target, frame.Background())`: the colour of `Draw2D.Clear` for the first pass of the frame, keep for the others.
- `VulkanFrame.ReadScreen` sends the frame so far, reads `Target` and opens the frame again over the same picture: a screenshot in the middle of a frame costs nothing of what follows.
- The renderers of OpenGL are not made (`GameSession`: their fields are null); a message of the validation layer gives exit code 1.

**The interface** (VK4 b; `VulkanDraw2D.cs`, `ui-flat.vert` / `.frag`)
- One row of 48 bytes for each shape, letter or picture (`FlatShape`), in the order of the calls, read by address; six corners each; one pipeline, one draw for each piece between two changes of the scissor.
  Coordinates are pixels of the window, the shader alone knows the scale of the card.
- Circles, rings, polygons, triangles and slanted lines get their edge from the distance to it, soft over one pixel of the card. Boxes and lines parallel to the screen stay hard: a
  soft line of one pixel becomes two grey ones. The triangles of a fan are hard too, because they touch. A box with a side below 0 is not drawn: panels too low for what they hold ask for such boxes.
- Colours are blended display-encoded, over what is there, no other way: a sprite that adds its light is a pass with a pipeline of its own (VK6).
- Another pipeline inside this pass (R6): `VulkanDraw2D.Insert` marks a place in the list, and there an `IDrawInInterface` draws under the open scissor; it declares its buffers before `Begin`,
  sets its own pipeline and parameters, and the interface sets its own again after it. Its buffers are filled before the frame's end, once.
- `InterfaceSheetTests` draws every call on the processor-only driver, at two scales of the card, and allows no pixel to differ from the pictures beside it.
- `GamesInARowTests` (slow) plays eleven whole `GameSession`s one after the other on the same driver, as player, replay and observer in turn, shields on a dry map and fleets at sea by turns: after each the card holds as many things
  as after the first (`LiveResourceCount`), no pipeline is made after loading, and a warm frame allocates nothing but what is named in the test (delegates of code shared with OpenGL). In
  code of a frame: no lambda that captures, no text built before it is needed, no list of constants (`[a, b]`) walked, which allocates in Debug.

**Common includes** (`src/Rts.Client/Shaders/`: the shaders of the game's world use them, and those of the laboratory, whose `check-*` shaders test them)
- An include reads what it needs from a structure behind an address and keeps nothing global; it does not know who calls it. Its C# twin has the same
  names, in the namespace `Rts.Client.ShaderData`; the laboratory links those files.
- **The camera is subtracted first**, focus and offset one after the other (`FromCamera`), from both poses of a row, before anything else is done with
  them; the matrix moves nothing. The result is `precise`: a compiler that may reorder would add focus and offset first, which is the error to avoid.
- The rule between two ticks exists twice, `Between` in `row.glsl` and `UnitRow.Between`; `IncludeTests` runs the shader and compares.
- Sun, haze, fog of war and point lights are the formulas and constants of the OpenGL shaders, tested against them (`IncludeTests`); the bias of the shadow is Vulkan's own. Until OpenGL is deleted
  the two texts live side by side: who changes a formula in one changes the other. The size of a grid or of the shadow map is asked of the texture; "off" is number 0, or a grid without cells.
- A block that is filled before the frame can hold the number of an uploaded texture, never the address of a buffer or the number of a target, which only
  a pass gives: hence the shadow of `sun.glsl` takes the map's number from its caller (a pushed parameter), and `Lights` holds rows and grid in itself.
- The bias of `sun.glsl` is in map units, whatever depth range the light's matrix has: the place moves 0.02 units and 1.5 texels of the shadow map out along its normal and 0.03 units and
  half a texel towards the sun. So a caster nearer than about that to the surface below it gives no shadow. The caller says how large a texel is (`Sun.Direction.W`) and how
  long the range (`Sun.Color.W` = 1 / units): a block that leaves them 0 keeps only the 0.02 along the normal.
- Not there: the mirrored sky as a picture (the table has no cube textures; units mirror a formula, `units-light.glsl`); `sky.glsl` gives the sharp sky of any direction (SkyColor).

**Units** (R4; the tables: [track R](../roadmap2/track-R-render-core.md) section 5)
- A list of visible units holds a slot, or with `UnitEntry.FrameRow` a row of the frame's own table; `units.glsl` gives the row at this frame for both.
- **The frame's own table** (R5; `FrameUnits`, sent by `UnitPass.Choose`): solid things without a slot. `SpecialUnits.Collect` writes it anew every frame, after `UnitPass.Update` and before `Record`,
  from the snapshot and what the client made of it: last-seen structures (from `SimSnapshot.Ghosts` alone, half gray by `UnitRow.Tint`), the Kennel's drones, the dying and cargo. A row is a pose of this frame on the map and stands as written: `Stand` gives it no bob and no waves, and
  a turret that would spin has the yaw of the row. `UnitSelection.Take` puts the rows behind the units of the tick, so they have levels, a place in both lists and a shadow in the same calls. The drone is a model without a blueprint (`MeshPool.Drone`, below).
- **What is not solid** (R5): a list has a way for each unit (`UnitWay`), and its groups stand in that order: near, small, burning, rising, cloaked. *Rising* (under construction, an upgrade, who warps in): `units-partial.frag` draws it solid in "world"
  up to `UnitRow.Built`, cut by a level plane whose faces from behind glow, so the inside looks like a lid; `units-hologram.frag` adds the rest in "blended" from the same groups (`UnitPass.DrawOver`). *Burning* (`UnitRow.BurnsAway`: `Built` is what is left) is the same
  pipeline with holes that grow, embers at their edge (none under water: `UnitRow.Drowned`); the sun's pass draws it by a second pipeline with the same holes (`units-holes.glsl`; a fragment shader with depth alone only discards). *Cloaked*: `units-cloaked.frag` alone. The two looks of "blended" only add light or cover a little, so their order does not show and nothing is sorted. An upgrade is a row of the frame's table with the new model, 1.2% larger than the
  old one, whose walls would flicker in it. **Submerged units are solid units**: the water's own copy of what lies behind it bends and tints them.
  Deeper than 3 map units that copy hides them, so they get a row in the frame's table too, a faint light drawn as the cloaked are (`UnitSelection.Deep`; `UnitRow.Drowned` without `BurnsAway`).
- **Moving parts** (R5; `UnitBones.cs`, the rules of V5's `UnitRig`): the corners of the finest level name their bone in `UnitVertex.BoneAndPivot`, the low 16 bits: 0 the
  body, 1 the turret, from `FirstMoving` on a part; above it the turret it hangs on, the pivot's number + 1 (0 = the body). A `BoneRow` says where a part goes from where it was
  built, in the space of what it hangs on. Only a row of the frame's table has any (`UnitRow.Bones`): `UnitSelection` lets `UnitBones.Take` write one for each unit it draws
  within `UnitRenderer.AnimNearDistance` on the finest level. All others show the same corners as they were built, so nothing jumps where that begins; far levels and wrecks have no moving bones.
  `UnitBones.Moves` is the one question for the lists and for the shots (`TryMuzzle`), with one distance (`UnitSelection.Around`'s middle).
- **Jointed CAD models** (`JointedModels.cs`, `UnitBones.Jointed.cs`): one more model of `MeshPool`, from `FirstJointed` on, whose corners name their bone, the hull's too
  (its matrix lifts the model off the ground). (S2) The bones are `CadSkeleton`'s, a selection of the pose nodes: a `BoneRow` holds all of `CadMesh.World[node]`, which is a turn and a shift (`JointedModelsTests`); 10 bits of `UnitRow.Bones` say how
  many: at most 1023 bones. (S3) One level, or the levels of detail of the model (rendering.md "CAD models"), from bones on every level and at every distance and with `--anim off`. A unit is posed once a frame, by whoever asks first: thrusters, a shot, the list. The blueprint's own
  number stays the stand-in, for all that is not built and solid (`UnitLook`). `ModelRow.Clean` = no dirt toward the foot: the surfaces are the model's own (gl dirties only skinned faces). A model is made when first asked for (`Preload` at session start), one a blueprint and shape. `Sync` once
  a frame takes over the switch and the swaps, in a pause too (`Changes`); a model out of use stays on the card until the game ends.
  A tread's bone keeps still and says in `Rotation.W` how far its links ran (ahead and turn, each side its own); the lighting shifts the place its automatic skin is read from: ahead above
  `ModelRow.TrackMiddle`, back below it, down on the faces in front, up behind. `ModelRow.Slack` = how far parts get out of the model's sphere: for what is in view, not for the level.
- **A ship that walks ashore** (R5; the Salem): `PoseTable` holds it at the height its keel stands clear of the ground (`UnitRenderer.WalkingShipY`), at every distance and for both engines, so rings, bars
  and effects rise with it. Its walking legs are the ones folded at its hull (gl draws eight: those and four boxes). A `BoneRow` has one scale only, so each end of each limb is a bone of its own
  (`RigChannel.Reach`, 4 a leg) and the triangles between two bones stretch. `WalkingShipLegsDown` lets them down while the ground comes into reach. No limit of distance: `UnitSelection` gives them bones wherever the finest level is drawn.
- **Barrel tips** (R5; `UnitBones.TryMuzzle`, asked by `EffectsRenderer.TipOf`): worked out when a shot, flash or beam asks, for the pose of the frame, from the unit's row, the bone rule of its barrel (pitch, recoil) and
  `ModelMesh.Muzzles`; nothing is recorded per unit. So `UnitBones.Begin` runs before `EffectsRenderer.Collect`, and again in `SpecialUnits.Collect` with the clock that has moved on. Beyond `AnimNearDistance`: the turret as built.
- **The dying** (R5; `SpecialUnits.Dying` from `DeathAnimator.TryGetPose`, after `EffectsRenderer.Collect` has moved the sequences on): *burning* from the first moment. The char of the sequence is the row's `Damage`, so burnt patches spread as on a damaged unit; the upper half of
  `Flags` presses the model together from above (`UnitRow.Pressed`; `Stand` does it to body and pivots). `FrameUnits.Add` takes a turret's turn from the front of its body and finds the yaw on the map that `Axes` lays back into that plane, on its back too.
- **Cargo** (R5; `CargoPlaces` says where in the carrier's model, `SpecialUnits` writes the rows): its carrier's row first gets what the shader adds to the carrier by itself (`SpecialUnits.Moving`: bob and waves, with the time `UnitPass.Draw` gets), else the two would part. Nobody stands on a carrier that is
  submerged, cloaked or not finished.
- **Stunned units and stealth fields** (R5; `Scene/StatusRows.cs`, called at the end of `EffectsRenderer.Collect`): rows of the effects, no pass of their own. Who gets what is `StatusFx`, for both engines. A bolt is a chain of streaks (`PShape.Spark`: the shader bends the light
  between the ends of a piece, which stay where the next begins); a field is one net on ground and water (`PShape.Field`: its line lies `StatusRows.Outside` inside the edge of the net).
- `Stand` is the one place where a vertex shader puts a corner, for the picture and for the shadow: bob, waves and the turret's plane are the rules of `PoseRules`, and
  `UnitTableTests` runs both and compares them for every kind of unit and use of the turret. Who changes one changes the other.
- `MeshPool` (`ModelMesh` makes a model, on any thread): the models of all blueprints and, behind the last, the Kennel's drone (`MeshPool.Drone`) and rubble (`MeshPool.Rubble`, the wreck of none), in one buffer of vertices, one of skins, one of indices with 32 bits, a model row
  under the blueprint's number. Full: twice as large by `GpuDevice.Copy`, and the **handles change**, so ask for them after the last model of the frame. Start 24 MB, all 356 models
  36 MB. A model at its first use costs its thread 1.2 to 1.7 ms, the largest 17 to 24, before the compiler is warm 4.2 and 61 (Release, load 12): whoever loads
  a game calls `Fill` with the models of its factions (all: 0.2 to 0.6 s on 16 threads). No copy stays in memory: picking and hit boxes never read a drawn mesh.
- `UnitTable`: the two tables of `PoseTable` on the card, one sent a tick, both when both are new (`PoseTable.Writes` says it). Its handles change places at
  every tick: ask for them after `Update`. A row whose unit is not in the current snapshot is an old one, never to be drawn.
- Bodies have the tone of the faction's palette (`ModelMesh.ToneFirst`), gl's do not: its `MeshBuilder.Build` copies the colours before the tone (rendering.md "Art direction").
- `UnitSelection`: a sphere a solid unit, once a tick (`LookOf` names what is not solid); a frame sets the levels from the camera, then each pass has a list of its own (`UnitDraws`).
- The sun's list (`SelectCasters`) has who is in the shadow map **and** throws a shadow into the picture: the sphere is followed away from the sun down to the lowest ground of the map.
  Its level is the camera's or a coarser one, as soon as that level's error is under one texel of the map (`LevelFor`, texel = `Sun.Direction.W`); the bias of `sun.glsl` (1.5 texels along the normal) keeps such a
  shadow off the finer model on the screen. The sun's pipeline draws fronts only, as the picture's: `SunShadowFit.ToShadow` therefore has y down, and whoever casts there with `FrontOnly` needs closed models.
  `crowd:16k` at 200, 1920x1080 (2026-12-24, three runs in turn, other agents at work): 15,700 casters with 3.78M triangles became 9,600 with 1.76M (gl: 8,450 with 2.25M); the pass 3.7 to 5.3 ms became 1.2 to 1.5 (gl 1.3 to 2.1).
  Judge it by the whole frame, not by one pass: "world" is 1 to 3 ms longer by its own time stamps when the pass before it is short (seen with one and the same build, cause not known, not pursued), so the frame gained about 1 ms (all passes
  together 11.2 to 15.4 before, 11.3 to 13.7 after); it is under gl's in every run.
- **Textured CAD corners** (TX1; what a model's images are: rendering.md "CAD models"). The corner format did not grow: a textured corner has no skin and no edges, so
  `SkinVertex.Place` = `TexturedPlace` (all ones) marks it, `Skin` holds the material's number in its upper half (the rest 0) and `Edges01` / `Edges23` the raw bits of U and V
  (any tiling). Only the near and small path read it (`units-near.glsl` empties the marker before the skin code). `CadMaterialPool` (owned by `MeshPool`; the stage makes its own)
  keeps one `CadMaterialRow` per material (64 bytes: base factor, own light + normal strength, four texture numbers (`NoMap` = none), roughness, metal, sampler), row 0
  empty, and one `Rgba8` texture with all its mips per image, shared between models by object; rows are read by address, so the shadow, "over", partial and wreck pipelines,
  which read no skins, show factor colours and no images. Both passes that read the rows declare the buffer. `cad-read.glsl` / `cad-material.glsl` are the pixel side. Card memory: 4 bytes a pixel
  and a third more for the mips (5.3 MiB a 1024 image).
- `UnitPass` draws them: `Update` after the poses, `Choose` before the passes, `Declare` and `Draw` inside the sun's pass and the picture's. It belongs to a game, with its pool and tables;
  its pipelines (`UnitPipelines`) belong to the device and are made with `ScenePasses`, so a second game makes none. `FrameAddresses`: the blocks of the frame it reads: one address for `View`, `Sun`, `Fog` and `Sky`, which lie one behind the other in
  `ScenePasses.FrameBlock` (`units-pass.glsl` adds the offsets, `UnitPassTests` compares them), one for the lights. The push block is full, 128 of 128 bytes (the last address is the CAD material rows, 0 while no model is textured). Shaders: `units-pass.glsl` (what all of them are given), `units-shadow.vert`, and two pipelines for the picture, each with a twin that fades out:
  near the camera `units.vert` and `units.frag` (`units-lit.glsl`), and for what is **small in the picture** `units-small.vert` and `units-small.frag` (`units-small.glsl`). Small is a far level, or a unit whose nearest point has 0.1 map units or more
  a pixel (`UnitSelection.SmallPixel`; by the depth along the view, not by the distance: that is longer beside the middle of the picture, and the border would come too early there): bevels, rivets and dirt are gone there anyway. Its triangles are about
  as large as pixels, so the corner hands over 5 places in place of 9, and the far levels do not read `SkinVertex`. The fifth is the pattern's number, `flat`: between the corners of a triangle thin as a splinter a float comes out as the number of another texture, perhaps of an empty place.
  It has its price (16,000 units at 1920x1080, `UnitCardTimeTests`, four turns under load, 2026-12-24): the pass "world" takes 18.1 ms (17.1 to 19.0) with all of them in the picture against 15.2 (14.9 to 15.5) with the number as a float in four places, 9.2 (7.7 to 10.0) against 6.9 (6.7 to 7.0) at 200 map units, near the camera nothing.
  Three smooth places and one `flat` of four numbers (pattern, surface, the unit's up and foot) came to 17.5 (16.4 to 18.3) and 8.2 (7.8 to 8.7): inside the scatter, so not kept. Dust goes by pixel, not by corner: at the corners it is wrong on high walls, up to 4.7 of 255 a pixel at the switch. The light is one function for both
  (`Lit` in `units-light.glsl`; `units-look.glsl`: colors, skins, burnt patches, for corners and pixels), so nothing jumps at the switch: `UnitLookTests` draws every fourth model by both, just past the border as
  `SetLevels` finds it, in the middle of the picture and in its corner: whole ones differ by 0.09 of 255 a pixel at most, damaged ones by up to 9 in the mean color, because their burnt patches are found at the corners. The step from the full model to a far level is covered by no test (R7). In `UnitDraws` the groups of the near units come first (`Large`), then those of the other ways ("What is not solid" above): one indirect call for each way that has groups, in the sun's shadow one for the whole units and one for those that burn away.
  Only fronts are drawn in the picture (`GpuPipeline.FrontOnly`; front = against the clock on the screen, seen from where the normals point): every model must be closed and turn that way (`ModelFacesTests`).
  `UnitPass.Shown` below 1 = the zoom goes over to the icons: a pipeline of its own discards that part of the pixels, so that the normal one never discards. A model that `Fill` did not bring
  (a unit of another faction) is made by `Update` in the tick that shows the unit first, on the calling thread, at the cost above, once.
- `UnitSkins`: the detail atlas on the card, each layer a texture of its own with all its levels (19 of 512x512, 25 MB), and a block with their numbers and rules and the surface classes (`UnitMaterialsData.cs`, twin `unit-materials.glsl`). One for the program, made with
  the first game and kept. The atlas holds heights, the card gets slopes (`Worked`): one reading a side in place of steps between pixels. `units-lit.glsl` is the whole look: patterns and rivets on the skin, bevels from the distance
  to the edges, dirt, burnt patches, then sun, sky, gloss, point lights, fog, haze. Where a pixel is larger than 0.1 map units only the pattern's light and dark are left; far levels have no skin. `--detail` and
  `--materials` are bits of the push block (`UnitsParameters.Looks`) and change in a game without a new model; `UnitPass` without skins draws plain colors.
- What 16,000 units cost (`UnitNumbersTests`, how to run it in its header; Release, 2026-12-23, load 17 to 20, mains, profile performance): levels and both lists 0.29 to 0.44 ms on one
  thread, a tick 0.5 to 1.9 ms and 1.02 MB. Sent a frame: 5 KB near, 38 KB at 200 units, 127 KB when both lists hold all of them. Allocated: nothing.
- On the card (`UnitCardTimeTests`, how to run it in its header; integrated card, 1920x1080, 4 samples, Release, 2026-12-24, load 6 to 15, mains, profile performance), the picture without and with the materials: 14,244 units seen
  4.7 to 5.0 and 6.9 to 7.7 ms, 2,402 at 200 units 2.2 to 2.6 and 3.6 to 4.1, 120 near 0.6 to 0.7 and 1.9 to 2.1 (two and three runs in turn, one disturbed run left out); the sun's shadow as before. So the materials cost 1.5 times the plain picture with
  all in view and 1.6 at 200 units. With one pipeline for all it was 2.4 to 2.5. Why (throwaway shaders, one run each): of 12.4 ms the short corner alone took 6.0 away, the short pixel alone 4.2: on triangles this small what a corner reads and hands over costs more than
  the formulas of the light. Light made at the corners (8.4 ms) was dearer than by pixel. At 200 units only 397 of 2,402 units are in a far level, 76,000 of 2 million triangles: a pipeline for the far levels alone would change nothing there.
- **What a pass of R5 finds ready** (the looks that are not solid, parts that move near the camera, the dying, cargo, drones, last-seen structures):
  - Who it is: `UnitSelection.LookOf` names the look of every unit of the snapshot (`UnitLook`), and `UnitSelection.Update` gives it a `UnitWay`. `WarpsIn` asks `DeathAnimator`: a unit that arrives has a row in the frame's table until it is solid (`SpecialUnits`). Who draws it is decided
    once a tick for both (`UnitSelection.Special`): its sequence ends between two ticks, and until the next one the frame's table has it whole. `SpecialUnits` never walks all units: `Special` and `UnitList.Upgrading` name whom it needs.
  - A thing that is no unit of the snapshot, or stands elsewhere than its unit: a row in the frame's own table, named in a list as `UnitEntry.FrameRow` plus its number. The shaders read it already (`units.glsl`), the address is
    `UnitsParameters.OfFrame`. The table and its buffer are there (above): add a row in `SpecialUnits`. The bones of units that move are another buffer beside it (`_bones` of `UnitPass`; "Moving parts" above).
  - The corners: `Stand` with the unit's row and its model row, for any pass that must lie exactly on the solid model (a ghost, a shield skin, a dissolve). `UnitRow.Tint` lies over the color of both pipelines and dims the lamps; one field only travels so far: `Stand` turns a turret but does not raise its barrel (`UnitRow.TurretPitch`). The colors: `Lit` of `units-light.glsl` and the skins of `units-look.glsl`.
  - Models: `MeshPool` under the blueprint's number, all levels; the draws of any list by `UnitDraws` (`Begin`, `Add`, `End`). The push block has 16 bytes free. What is blended is drawn after the sky, never in the two calls of the solid units.
  - The sun: `SelectCasters` takes its casters from the solid units and from the frame's own table, all of it. They need closed models, because that pipeline draws fronts only.
  - `ModelFacesTests` with `RTS_PICTURES` puts every model close up on sheets of 8 x 8: look at them after a change to the models or to the look.
- Shaders that only a test runs live in `tests/Rts.Client.Tests/Shaders/` and are compiled into the test program.

**How to write a pass** (the example: `ProofSample.cs` in the laboratory, about 40 lines a pass with its shaders)
1. Loading: `GpuDevice.CreatePipeline` from a `GpuPipeline` record, targets with `CreateTarget`, buffers with `CreateBuffer` and `Upload`, a texture with
   `UploadTexture` (once whole; then also a rectangle of it, if it has one level: the grids of the fog of war); then `EndLoading` (a tool that brings pipelines after the frame made the game's, like the CAD stage: `BeginLoading` before them, `EndLoading` again after). The parameters are a C# struct with the name of the shader's push block, at most 128 bytes.
2. Each frame: `ResizeTargets`; `Upload` of one block with what changes at every frame (`View`, `Sun`, `Fog`: multiples of 16 bytes, read at an offset
   from one address); then `commands.Pass(name)`, its declarations (`Color`, `Depth`, `Reads`, `Writes`, `Indices`, `Draws`), `Begin`, `SetPipeline`, `BindIndices`,
   `Push`, `DrawIndexed` or `DrawIndexedIndirect`, `EndPass`.
3. The address of a buffer or the number of a target is asked for between `Begin` and `EndPass`, and **pushed**: a block uploaded before the frame cannot
   hold it, because only the pass that declares the use gives it. The number of an uploaded texture or of a sampler may stand anywhere.
4. The corners of a mesh are read by address with the vertex number (no vertex format in the pipeline); indices have 32 bits; `firstInstance` counts in the instance number the shader sees.
5. A buffer filled again while the frame before may read it needs no copy of its own: `Upload` is ordered with the frames by the card. `Copy` (a table that grows) goes in the same
   order: after the uploads before it, before the whole frame. The proof
   scene's two row buffers change places at each tick, and `ProofTests` compares the picture with one drawn afresh.
   A surface seen at a flat angle: `CreateSampler(anisotropy: 8)`, without effect on a card that cannot do it. Not for GLSL's textureGather: through a sampler with
   anisotropy the processor-only driver gathers other texels than the card, so the picture tests see another picture (`WaterPasses` has a sampler without it for this).
6. The new sample goes into `Sample.Names`, its picture into `PictureTests`; the card against the reference driver: `--like`.

**Pipelines**
- A `GpuPipeline` record names everything that changes one; equal records make the same pipeline. All are made while loading, then `EndLoading`: one made
  later works and is a Warning with its name and milliseconds.
- `GpuOptions.PipelineFolder` keeps what the driver compiled, a file per card and driver. A file that is cut, damaged, of another card or driver, or a
  folder that cannot be written: a Warning, everything compiled again. It is written beside and renamed, so two programs at once do not damage it.
- Made by one thread. Radeon 780M, radv 26.2.4, 64 small pipelines, load 6-7, caches of Mesa off: 68-137 ms with one thread, 41-88 with two, 16-21 with
  eight. The file, measured apart with only Mesa's cache on disk off: 22.9 ms without it, 1.1-1.3 with it. Threads would save under 0.1 s, once per driver. The world and the interface have 12 pipelines (VK5); measure again with the materials of the units (R4).

Tests: pictures equal to the last bit on llvmpipe (`References/driver.txt` names the driver), the swapchain through a surface without a window
(`VK_EXT_headless_surface`),
each barrier as the driver receives it (`BarrierTests`),
the answers no healthy driver gives through `StandIn` (it swaps single functions in the binding's table of a device). Window events only in the laboratory (`resize`, [COMMANDS](../COMMANDS.md) "GPU laboratory").

**Limits**
- Validation (1.4.341) never sees a missing barrier on a buffer that shaders reach by its **address**: hence the declared use. An address or a number
  KEPT from an earlier pass is not noticed: ask for it in the pass that pushes it.
- A pass that draws cannot write a buffer: no pass of the plan needs it, and it asks the card for two features more.
- Which pass was running at a loss is exact only with `VK_AMD_buffer_marker`; elsewhere "unknown".
- X11: a growing window shows its new strip black until the next picture, and a window shown again is black before its first one: the X server
  resizes and maps before the program can draw. The layer remakes its images in the first frame that knows the size. By reading, not measured.
- SDL keeps "minimised" over a hide: hide + show brings a minimised window back **minimised**. Restore it while hidden.
- Wayland: a program can neither bring its window back from minimised nor move it to another screen.
- Mutter 50.1 `--headless` stops showing a window with vsync when nothing else on that screen is drawn: images late for ever
  (seen in about half of the runs; with another window drawing beside it, never). On the real screen single images come late: 8 of 490 frames in the last
  `resize` run, 3 of them with nothing changing; whether pictures came again after those 3 was not recorded. VK4 must watch this.
  The game's own window (`SdlWindow`, 2026-12-23, `LAB resize`, headless, Wayland): alone 42 late images and exit 1, with another window drawing beside it
  6 and no fault. Alone it also stops the game's loop for 0.2 to 0.3 s now and then, and what is typed meanwhile comes in one frame; X11 on the same screen does not.
- Wine 10: samples and proof scene without a window equal to Linux to the pixel, and `tools/Rts.ShaderBuild` compiles there to the same code. In a window with vsync `vkAcquireNextImageKHR` gives no image any more after 17 pictures
  (seen only on the headless screen, with and without another window drawing). Open, for VK4.
