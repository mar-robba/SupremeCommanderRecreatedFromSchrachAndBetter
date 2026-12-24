# GPU: Rts.Gpu, the small Vulkan layer (track R, VK2 and VK3)

`src/Rts.Gpu` draws with Vulkan 1.3 and knows nothing of the game; `tools/Rts.GpuLab` is the program that shows it, `tests/Rts.Gpu.Tests`
the proof. The game draws its frame with it only with `--gfx vk` ("The game's frame" below). Design and decisions: [track R](../roadmap2/track-R-render-core.md) sections 4.1-4.3.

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
  another wrote is a pass of its own. Reading what nobody wrote, or keeping a content that is not there, is refused by name.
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
  parameters a draw. `GpuCommands.AddressOf` and `NumberOf` answer only the pass that declared, before `Begin`, to read or write the resource in a shader (as a target or as `Indices` is not enough); a texture filled by upload needs no
  declaration and keeps its number (`GpuDevice.NumberOf`). A number is used again only when no frame reads it.
- An exception out of `EndFrame` or of an upload ends the device: dispose it. A frame without an image of the window (late, out of sight) is sent like any other.
- **Every wait has an end.** The card: `GpuDevice.HangSeconds` (20 s), then it counts as lost; the waits of Vulkan without a limit (queue,
  device) come only after that one. An image of the window: 250 ms, then `GpuSwapchain.Acquire` gives null and the frame goes on without a picture.
- A lost device is an ending: `GpuDevice.Lost` once with a `GpuLostReport`, then `GpuDeviceLostException` from every call. A handler that
  throws becomes a message, the others still run. The `Dispose` of device and swapchain reports a failure of the card and goes on freeing, without an
  exception; after a hang nothing is freed. The size asked of a window is compared with the size asked before, never with the size given; a driver that keeps answering Suboptimal gets new images once for a size. A window's surface that is lost costs the
  picture of the frame, and the next frame makes another.
- One message of the validation layer = a red test. A machine without the loader, the layer or the processor-only driver: red, with the
  package's name in the words `tools/test/check.py` reads.

**Files**
| File | Holds |
|---|---|
| `GpuOptions.cs`, `GpuException.cs` | what a device is made with, the cards as listed, the surface source; the errors |
| `GpuInstance.cs`, `GpuAdapter.cs` | loader, validation and its messages; what each card has or lacks, and the choice (`--gpu`, or by kind) |
| `GpuDevice.cs` | start and end; its parts: `GpuDevice.Frames.cs` (frames, submissions, late deletion, GPU times), `GpuDevice.Resources.cs` (memory, buffers, textures, samplers), `GpuDevice.Transfers.cs` (upload ring, reading back), `GpuDevice.Pipelines.cs`, `GpuDevice.Lost.cs` (breadcrumbs, markers, the report) |
| `GpuPass.cs`, `GpuUse.cs` | what a pass declares, and what it is refused; the uses, and the barriers between them |
| `GpuCommands.cs`, `GpuDevice.Table.cs` | what a frame records: passes, draws, addresses and numbers; the table behind the numbers |
| `GpuSwapchain.cs` | the images of a window: resize, vsync, lost surface |
| `GpuLostReport.cs` | the report's text and how far each pass got |
| `GpuPipeline.cs`, `PipelineFile.cs` | the record a pipeline is made from, and its shaders; the file of compiled pipelines |
| `HandlePool.cs`, `Handles.cs` | numbers with a generation (adapted from s&box Borealis, MIT, notice in the file) |
| `src/Rts.Client/Shaders/`: `view.glsl`, `row.glsl`, `sun.glsl`, `fog.glsl`, `lights.glsl`, `sky.glsl`, `world.glsl`; `FrameData.cs`, `UnitRow.cs` | the common includes, and their C# twins (below, "Common includes") |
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

**The game's frame** (`--gfx vk`, VK4; `src/Rts.Client/Backend/Vulkan/`)
- `VulkanWindow` opens and closes the frame at `GameWindow.BeginFrame` / `EndFrame`; `VulkanFrame` holds the device, one picture of the window's size (`Target`, display-encoded colours) and its copy to
  the window. Order: the scene, at its marked place in `GameSession.FrameVulkan.cs`, then what `Draw2D` collected, then the copy.
- A pass into `Target` declares `Color(frame.Target, frame.Background())`: the colour of `Draw2D.Clear` for the first pass of the frame, keep for the others.
- `VulkanFrame.ReadScreen` sends the frame so far, reads `Target` and opens the frame again over the same picture: a screenshot in the middle of a frame costs nothing of what follows.
- The renderers of OpenGL are not made (`GameSession`: their fields are null); a message of the validation layer gives exit code 1.

**The interface** (VK4 b; `VulkanDraw2D.cs`, `ui-flat.vert` / `.frag`)
- One row of 48 bytes for each shape, letter or picture (`FlatShape`), in the order of the calls, read by address; six corners each; one pipeline, one draw for each piece between two changes of the scissor.
  Coordinates are pixels of the window, the shader alone knows the scale of the card.
- Circles, rings, polygons, triangles and slanted lines get their edge from the distance to it, soft over one pixel of the card. Boxes and lines parallel to the screen stay hard: a
  soft line of one pixel becomes two grey ones. The triangles of a fan are hard too, because they touch.
- Colours are blended display-encoded, over what is there, no other way: a sprite that adds its light is a pass with a pipeline of its own (VK6).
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
- Sun, haze, fog of war and point lights are the formulas and constants of the OpenGL shaders, tested against them (`IncludeTests`); the bias of the shadow is Vulkan's own. Until VK8
  the two texts live side by side: who changes a formula in one changes the other. The size of a grid or of the shadow map is asked of the texture; "off" is number 0, or a grid without cells.
- A block that is filled before the frame can hold the number of an uploaded texture, never the address of a buffer or the number of a target, which only
  a pass gives: hence the shadow of `sun.glsl` takes the map's number from its caller (a pushed parameter), and `Lights` holds rows and grid in itself.
- The bias of `sun.glsl` is in map units, whatever depth range the light's matrix has: the place moves 0.02 units and 1.5 texels of the shadow map out along its normal and 0.03 units and
  half a texel towards the sun. So a caster nearer than about that to the surface below it gives no shadow. The caller says how large a texel is (`Sun.Direction.W`) and how
  long the range (`Sun.Color.W` = 1 / units): a block that leaves them 0 keeps only the 0.02 along the normal.
- Not there: the materials of units, and the blurred mirrored sky that metals need (R4). The table has no cube textures; `sky.glsl` gives the sharp sky of any direction (SkyColor).

**How to write a pass** (the example: `ProofSample.cs` in the laboratory, about 40 lines a pass with its shaders)
1. Loading: `GpuDevice.CreatePipeline` from a `GpuPipeline` record, targets with `CreateTarget`, buffers with `CreateBuffer` and `Upload`, a texture with
   `UploadTexture` (once whole; then also a rectangle of it, if it has one level: the grids of the fog of war); then `EndLoading`. The parameters are a C# struct with the name of the shader's push block, at most 128 bytes.
2. Each frame: `ResizeTargets`; `Upload` of one block with what changes at every frame (`View`, `Sun`, `Fog`: multiples of 16 bytes, read at an offset
   from one address); then `commands.Pass(name)`, its declarations (`Color`, `Depth`, `Reads`, `Writes`, `Indices`), `Begin`, `SetPipeline`, `BindIndices`,
   `Push`, `DrawIndexed`, `EndPass`.
3. The address of a buffer or the number of a target is asked for between `Begin` and `EndPass`, and **pushed**: a block uploaded before the frame cannot
   hold it, because only the pass that declares the use gives it. The number of an uploaded texture or of a sampler may stand anywhere.
4. The corners of a mesh are read by address with the vertex number (no vertex format in the pipeline); indices have 32 bits; `firstInstance` counts in the instance number the shader sees.
5. A buffer filled again while the frame before may read it needs no copy of its own: `Upload` is ordered with the frames by the card. The proof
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
