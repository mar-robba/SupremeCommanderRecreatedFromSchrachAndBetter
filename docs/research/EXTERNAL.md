# External projects, tools and skills

Companion of [README.md](README.md) (papers). Checked 2026-11-14 (session e4dd3c13) through the GitHub API and by reading the
repos' skill lists; **nothing here is installed or copied into the project**: this is a catalogue with a verdict, so a later
session or the owner can decide.

## 1. Reference source code (read-only)

Open-source RTS games and engines whose code answers "how does a mature game do X". All are GPL or similar: **read, learn,
re-implement; never paste code into this repo without asking the owner** (this project's licence is the owner's choice and
GPL code would force it).

| Project | What it is | Size* | Licence | Use it for |
|---|---|---|---|---|
| **BAR — Beyond All Reason** (https://github.com/beyond-all-reason/Beyond-All-Reason) | The most active open-source Total-Annihilation-style RTS (Lua game on the Recoil engine). Units are Lua defs; huge unit/AI/UI content. | 4.3 GB with history; 5.2 GB shallow on disk | GitHub reports "other"; the code is GPL-2.0 per the project's own docs (not re-checked) | Unit stats and roles, balance, build trees, UI widgets, economy numbers; the closest game to ours in spirit. |
| **Recoil engine** (https://github.com/beyond-all-reason/RecoilEngine, ex-Spring) | The C++ engine under BAR: movement, QTPFS pathfinder, weapons, LOS, lockstep. | 208 MB | GitHub reports "other"; the Spring headers say GPL v2 or later | Pathing on heightmaps (`rts/Sim/Path/QTPFS`), ground units' "move types", sync-safe sim code. Wiki: https://springrts.com/wiki/QTPFS |
| **FAF — Forged Alliance Forever** (https://github.com/FAForever/fa) | The community-maintained Lua code of Supreme Commander: Forged Alliance: the game we copy. Blueprints and balance changes since 2007. | 1.27 GB | none stated on the repo | Real Supreme Commander numbers (health, speed, costs, weapon stats) for the "proportions to check" in the owner's notes; AI scripts. It does not hold every original file (base game archives load first). |
| **FAF unit database** (https://github.com/FAForever/etfreeman-db, successor of FAForever/spooky-db and FAForever/UnitDB) | Web app that parses the FAF blueprints into JSON (`index.json`, `index.fat.json`). | small | not checked | The easiest way to get all SupCom unit stats as data, to compare with `data/blueprints/units/*.json` and with `Rts.Bench -- duel`. |
| **OpenRA** (https://github.com/OpenRA/OpenRA) | An RTS engine in **C#** (.NET) for Command & Conquer-style games, with lockstep multiplayer, replays, modding by data. | 343 MB | GPL-3.0 | The one that is written in our language: sync/desync tooling, order/selection UI, replay and lobby code, trait-based unit definition. |
| 0 A.D. (Pyrogenesis) | Open-source historical RTS, C++ with a documented long-/short-range pathfinder and a JS AI ("Petra"). | not checked | GPL | Skirmish-AI structure (Petra); not checked further. |

\* GitHub API size with full history, 2026-11-14. Ask for a shallow clone instead:
`git clone --depth 1 URL` (BAR and FAF shrink a lot; units/ and AI/ are the interesting folders).

**BAR on the owner's disk.** The owner asked on 2026-11-14 for a local copy, and it is in `/run/media/marco/RTSe3D/docs2RTS/BAR/`
(shallow clones, `--depth 1`, outside this repo, never to be committed here): `Beyond-All-Reason/` (the game, commit e6a51022 of
2026-11-14, 5.2 GB of which about 1 GB is sounds and music) and `RecoilEngine/` (the engine, commit 084d53c of 2026-11-13,
126 MB). On 2026-11-15 the owner asked for the separate sub-projects too: the git submodules that are BAR's own work were
fetched at the pinned commits (about 35 MB): the C++ skirmish AI `RecoilEngine/AI/Skirmish/BARb` (Circuit AI by rlcevg, GPL
v2) with its siblings `CampaignAI` and `CircuitAI` (Zero-K branch), the float library `RecoilEngine/rts/lib/streflop` (LGPL)
and `Beyond-All-Reason/recoil-lua-library` (typed stubs of the Lua API); the outside libraries in `rts/lib/` were left out.
The map of both, folder by folder with the files that matter: [BAR_INDEX.md](BAR_INDEX.md). Where to look: game `units/` (Lua unit defs, 5 MB), `luaui/` (UI widgets), `gamedata/`, `luarules/` (gadgets,
balance rules); engine `rts/Sim/Path/QTPFS` and `rts/Sim/Path/HAPFS` (the two pathfinders), `rts/Sim/MoveTypes`, `AI/`. Update
with `git -c safe.directory='*' -C <repo> pull --depth 1`, then `git -c safe.directory='*' -C <repo> submodule update --depth 1
-- <paths>` with the paths in BAR_INDEX "Sub-projects" (the disk is a FUSE mount owned by root, so git refuses the repo without
`safe.directory`).

**Licences, exactly as the repo's `LICENSE.md` says.** Game *code*: GPL v2 (individual files may differ). Models, textures and
animations: mostly **CC-BY-NC-ND 4.0** (no commercial use, **no derivatives**), a few by one author CC-BY-SA 4.0; sounds, music,
icons and unit pictures have their own `license_*.txt`. So: reading and re-implementing ideas is fine; **do not copy models,
textures, icons, sounds or music into this project**, and do not paste GPL code without asking the owner. The same pointer is in
the agents' memory (`bar-source-location`). `docs2RTS/appunti.org` is the owner's list of things to fix (weapons' shots not
starting from the weapons, rendering of units, bumpy maps, proportions against the original game, collisions between big
ships).

## 2. Programs for development (candidates, none installed)

Rule 8 of CLAUDE.md (since 2026-11-18): agents may install what a task needs and write it in DEV_GUIDE "Tools".

| Tool | What it does | Fit | Verdict |
|---|---|---|---|
| **Tracy** (https://github.com/wolfpld/tracy, frame profiler in C++; GitHub reports its licence as "other", I believe BSD-3, check before use) | Real-time frame profiler with zones, threads, allocations. | We have `--perf-log` and `BENCH_ALLOC`; Tracy would show per-system timings per frame across the sim thread and `Par.For` workers. It needs a C# client wrapper (third-party; not checked) and a viewer binary. | Worth a trial only if a perf wave starts; compare with the existing counters first (DEV_GUIDE "Profiling"). |
| **BenchmarkDotNet** (https://github.com/dotnet/BenchmarkDotNet, MIT, NuGet) | Micro-benchmarks with statistics and allocation counts. | Good for hot loops (path solve, separation, spatial hash) where `Rts.Bench` measures the whole tick. | Useful as a NuGet reference in a separate bench project; no change to the sim. |
| **CsCheck** (NuGet, property-based testing for C#; shown in the dotnet-skills list below) | Random-input tests with shrinking. | Fits invariants: "path never crosses blocked cells", "save → load → hash is equal", "the sim hash does not depend on thread count". | Candidate for a test module; verify the package before use. |
| **Slopwatch** (NuGet `Slopwatch.Cmd` as a .NET local tool, from the dotnet-skills repo) | Scans changes for "LLM reward hacking": skipped tests, `#pragma warning disable`, empty catch blocks, `Task.Delay` in tests. | Every change in this repo is written by AI agents, and the rule "tests must stay green" invites exactly these shortcuts. | **Best fit of the whole search.** Try it as a local tool (`.config/dotnet-tools.json`, version pinned) in a worktree and see how many false positives the 1,000+ existing tests give. |
| **Verify** (NuGet, snapshot testing) | Approves outputs against stored files. | Replays/saves/hashes are already golden-value tests (`GoldenStateHash`). | Low priority. |

## 3. Claude Code skills and plugins

A skill is a set of instructions the agent follows with the agent's own permissions, so it is code from a stranger:
**read it before installing, pin a version, and install only what a task needs.** The four repos below were cloned shallow into a
scratch folder and their `SKILL.md` files listed; none was installed. Counts are the number of `SKILL.md` files.

| Repo | Licence | Skills | What it is | Verdict |
|---|---|---|---|---|
| **Aaronontheweb/dotnet-skills** (https://github.com/Aaronontheweb/dotnet-skills) | MIT | 39 | .NET practice: coding standards, type design for performance, concurrency patterns, CRAP/coverage analysis, CsCheck, snapshot testing, Slopwatch, ILSpy decompile, project structure (`.slnx`, central package management). Many are server-side (Akka, Aspire, EF Core, Playwright-Blazor, email) and useless here. | **Take a few, not the plugin**: `slopwatch`, `csharp-type-design-performance`, `csharp-concurrency-patterns`, `crap-analysis`, `cscheck`, `project-structure`. Copy the text into `docs/` as lessons if they hold up, rather than installing 39 skills. Plugin command if wanted: `/plugin marketplace add https://github.com/Aaronontheweb/dotnet-skills`. |
| **anthropics/skills** (https://github.com/anthropics/skills) | per skill (some Apache-2.0, document skills proprietary) | 20 | Anthropic's example skills: document formats, `skill-creator`, `mcp-builder`, `webapp-testing` (Playwright), `frontend-design`, `claude-api`. | Nothing missing for this project: the document and skill-creator ones are already available in the session; `webapp-testing` is for browser apps, not a raylib client. |
| **Donchitos/Claude-Code-Game-Studios** (https://github.com/Donchitos/Claude-Code-Game-Studios) | MIT | 78 (+ about 49 agent definitions) | A whole studio simulation: design docs, sprints, QA, release checklists, for Unity/Unreal/Godot. | **Do not adopt.** It overlaps and competes with this project's own organisation (WORKFLOW.md, AGENT_RULES.md, the token ledger) and is engine-specific. Ideas worth a look: `balance-check`, `perf-profile`, `soak-test`, `test-flakiness`, `regression-suite`. |
| **Jeffallan/claude-skills** (https://github.com/Jeffallan/claude-skills) | MIT | 67 | Generic role skills (`game-developer`, `csharp-developer`, `dotnet-core-expert`, `debugging-wizard`, `test-master`, `code-reviewer`...). | Low marginal value over the repo's own docs (ARCHITECTURE, DEV_GUIDE). Skip unless a gap shows up. |

Other directories seen in the search results (claudepluginhub.com, claudemarketplaces.com, mdskills.ai) are aggregators of
the same kind of repos; the Unity plugin is the only game-engine one from an official marketplace, and we do not use Unity.

### 3b. Token-saving skills and plugins (verdict 2026-11-15, nothing installed)

Question asked by the owner: do ponytail or similar skills that save tokens hurt or help this project? Measured on the
project's own transcripts (94 sub-agents, 5,437 calls, 30 days): output is about 68 % hidden reasoning, 16 % shell
commands, 9 % written code, 2 % docs, 0.1 % prose. The output is 27 % of the agents' cost (measured by the token ledger, removed 2026-12-22); the
rest is re-reading context (96 % of tokens), which none of these skills touches.

| Tool | What it cuts | Share of cost here | Verdict |
|---|---|---|---|
| **ponytail** (github.com/DietrichGebert/ponytail, MIT) | Code volume: a ladder "reuse, stdlib, minimum code"; three Node hooks inject the rules into every session and sub-agent | About 1 % of total cost, at best (written code is about 2.4 % of agent cost) | **Do not adopt.** Independent test (JetBrains, 80 tasks): −15 % lines, −10 % cost, not significant; a community test saw cost from −13 % to +55 % by model. Its "small test for logic" is weaker than this project's rules (determinism, saves, thread counts). It asks for the smallest solution, while LESSONS shows most errors were shortcuts (ids in code, shared static lists, blueprint indices). Two rule sets would compete with AGENT_RULES without a stated priority. Its good parts (reuse first, say what was skipped) are already in AGENT_RULES. |
| **caveman** (JuliusBrussee/caveman) | Prose of replies | 0.1 % of agent output, about 4 % of the orchestrator | **No.** Almost no saving, and terse replies are harder for the owner to read. |
| **rtk** (Rust proxy for shell output) | Output of build, test, git | Build, test and bench are about 7 % of shell output; most is code read with grep/sed | **No.** Agents already filter with tail/grep; the rewrite hook would also touch `tools/agents/dn.sh`. |
| **headroom** (API proxy, compresses context) | Tool output, files, history | Context is the cost, but it is code the agent must see exactly | **No.** Lossy for code and numbers; the project's checks are hashes and bench numbers. |
| **pxpipe** (context rendered as images) | Large context | Same as headroom | **No.** Exact recall of hashes and ids fails (0 of 15 in a reported test). |

Levers that do matter, measured in this project: model and reasoning effort (about two thirds of output is reasoning),
and the number of agents per module. Re-check this verdict only if the cost structure changes (e.g. output share
rises), or if a skill is measured on a session with tests and shell in the loop, which none of the public numbers are.
Limits of this verdict: ponytail was read from its source, not run on the project; the JetBrains article returned 403, so
its figures come from a third-party summary; token figures in the transcripts are estimates from characters.

### 3c. 3D modelling skills (verdict 2026-11-18, nothing installed)

Question asked by the owner: are these skills good for the game's 3D drawing? The game's models are procedural C#
(`UnitModels.*.cs` on `MeshBuilder`, about 6,600 lines, vertex colour = albedo + material tag, GPU instancing), with
fine detail from the CC0 atlas and the shader (rendering.md "Unit detail textures"); no model files are loaded.
Repos checked through the GitHub API (existence, stars, licence), not cloned.

| Repo | Licence | What it is | Verdict |
|---|---|---|---|
| **wolffe/three.js-skills** | MIT, 5 stars | 29 Three.js skills: procedural geometry, shaders, terrain, water, WebGPU / TSL | **No.** Another engine (JavaScript in a browser); the techniques are already done here in C# and GLSL 330. |
| **rawwerks/VibeCAD** (the list the owner found gave `raymondweitekamp/VibeCAD`, which does not exist) | MIT, 128 stars | build123d (Python CAD on OpenCascade), STEP / STL / GLB, GLB renders | **No.** Precise mechanical parts with many triangles, no team colour or material tags; would need a model importer. |
| **Rwijngaarden/blender_skills** | MIT, 0 stars, first pushed 5 days before | 28 Blender 5.3 skills: modelling, UV, PBR, baking, rigging, export | The only one that could raise model quality (high-poly → low-poly with baked normal / occlusion maps), but only with a new pipeline: Blender, a GLB importer with normal maps and team-colour masks, 173 models redone. **Not adopted**: the owner's goal is the game system, not perfect models (WORKFLOW, 2026-11-18). |
| **freshtechbro/claudedesignskills** | MIT, 1,391 stars | Web 3D: React Three Fiber, Babylon.js, GSAP, Spline | **No.** For web sites. |
| **czlonkowski/blender-web-3d-skill** | MIT, 10 stars | Headless Blender → GLB for Three.js | **No.** The Blender dependency of the row above, aimed at the web. |
| **kevinbadi/blender-skills** | none stated, 340 stars | Blender driven live through MCP, product renders, camera moves | **No.** Same Blender dependency. |

What limited the models so far was art direction and method, not a tool (LESSONS "Un modello pieno di dettagli che
da lontano è un mattone grigio"): no skill fixes taste.

## 4. What to do next (proposal, nothing started)

1. Try Slopwatch in a worktree and report its false-positive rate (small, concrete, uses the main weakness of agent-written code).
2. Compare BAR's unit roles (`units/`) and Recoil's QTPFS/HAPFS pathfinders with ours, using the local copy.
3. Pull the FAF unit database to check the "proportions" item of the owner's notes with data instead of by eye.
4. Before the next pathing or AI wave, put the matching rows of [README.md](README.md) into the module briefs.

## 5. CC0 texture sources (2026-11-17, owner session Fatboy art)

Used for the unit detail atlas (DEV_GUIDE "Texture library and detail atlas"); library outside git in
`docs2RTS/art-library/`, catalogue `tools/art/library_catalog.csv` (licence per row).
| Source | Licence | Verdict |
|---|---|---|
| **ambientCG** (https://ambientcg.com, API `api/v2/full_json`, 2042 materials) | CC0 1.0, no attribution needed | Best source: MetalPlates, DiamondPlate, MetalWalkway, SheetMetal (perforated), PaintedMetal (Metalness map = ready wear mask), SurfaceImperfections/Smear (grime masks). Flat surface previews (`media/surface-preview/<id>/<id>_SQ_*.jpg`) are better for metrics than the sphere thumbnails. 1K-JPG zips ~10 MB. |
| **Poly Haven** (https://polyhaven.com, API `api.polyhaven.com`, 870 textures) | CC0 1.0 | Few hard-surface textures (mostly rusty/corrugated real-world metal); useful as grime/rust and bolted plates. Maps per file at 1k via `files/<id>`. |
Not found among them: real sci-fi panelling, tank track links, hex armour, circuit lines: those are drawn by our own
generators (`tools/art/texgen.py`). No game art (SupCom/FAF/BAR) is used.


## 6. Render core: engine code to learn from (2026-12-22, owner session; used by [track R](../roadmap2/track-R-render-core.md))

The owner asked not to reinvent the wheel and to download code where useful. The copies are outside the repository, in
`/run/media/marco/RTSe3D/motoriDiGiocoComeSpunto/`; they were read, never built or run. Talks and papers on the same subject: README.md
"Found, but not downloaded".
| Project (commit) | Licence | What it shows, and where |
|---|---|---|
| **Recoil** (084d53c, the BAR copy of section 1) | GPL: read, re-implement | One 32-byte transform (rotation, position, scale) per moving part, previous and current tick, sent only when it changed (`rts/Rendering/Common/ModelDrawerData.h`) and interpolated in the vertex shader (`cont/base/springcontent/shaders/GLSL/ModelVertProgGL4.glsl`). It chooses what to draw on the CPU. `rts/Rendering/Models/3DModelVAO.cpp:489`: AMD's Windows drivers fail with a base instance in single indirect draws. |
| **Bevy** (10bb771) | MIT / Apache 2.0: may be copied with its notice | Selection in one compute pass, a fixed range per batch and an atomic counter, no sorting: `crates/bevy_pbr/src/render/mesh_preprocess.wesl`, `build_indirect_params.wesl`. |
| **niagara** (4a6e611) | MIT, same | The shortest complete example: visibility and LOD by error against distance in 156 lines, `src/shaders/drawcull.comp.glsl`. |
| **meshoptimizer** (67a14bf) | MIT, same | Automatic simplification with a known error: `src/simplifier.cpp` (`meshopt_simplify`, `meshopt_simplifyWithAttributes`, `meshopt_simplifySloppy` for the last level). |
| **Borealis**, in s&box (bef4578) | MIT, same | The same ideas in C# on Vulkan 1.3 (needs .NET 11): kept instance slots rewritten only when they change (`engine/Borealis/Gpu/TransformBuffer.cs`), LOD chain with summed errors (`engine/Borealis.Backend/Lods/LodBuilder.cs`). Its device layer, `engine/Borealis.Vulkan/` (59 files, 25,900 lines, own binding): textures by number `BindlessTable.cs`, handles that notice a late use `HandlePool.cs`, structures shared with shaders `ShaderAbi.cs`, pipelines on disk `PipelineCacheFile.cs`, lost device `Device.Lost.cs`, `Device.Breadcrumbs.cs`. |
| **Stride** (a0b9844) | MIT, same | A complete C# engine with a Vulkan side on the binding we chose (Vortice.Vulkan 3.4.0): `sources/engine/Stride.Graphics/Vulkan/`, 29 files, 10,500 lines: start and queues `GraphicsDevice.Vulkan.cs`, swapchain `SwapChainGraphicsPresenter.Vulkan.cs`, barriers `PipelineBarriers.Vulkan.cs`. It chooses the visible objects on the CPU. |
| Godot (01c7835) | MIT | Chooses the visible objects on the CPU: little to learn here. |

**Unreal**: its source needs a licence that was not accepted, so it was not downloaded; its ideas may be used, its code may not. **Unity**: its
licences do not allow this use of its source.

**Libraries for Vulkan from C#** (pages read 2026-12-22; VK2 runs the first and ppy.SDL3-CS, the others were not tried; the choice is in track R section 4.2):
- [Vortice.Vulkan](https://www.nuget.org/packages/Vortice.Vulkan/) 3.4.0 (24 November 2026): MIT, .NET 10 and 11, no dependencies, headers 1.4.363;
  bindings for Vulkan, Vulkan Memory Allocator, SPIRV-Cross, shaderc. The native library of the Memory Allocator package is inside for linux-x64 and win-x64 (VK2 ran both, the second under Wine).
- [Vortice.ShaderCompiler](https://www.nuget.org/packages/Vortice.ShaderCompiler/) 1.10.0: MIT, Google's shaderc for linux-x64 and win-x64 through the package
  `Silk.NET.Shaderc.Native` 2.23.0 (Apache 2.0). VK3 uses it in the build (`tools/Rts.ShaderBuild`): the pictures of VK2's samples stayed equal to the bit.
- [Silk.NET](https://github.com/dotnet/Silk.NET): 2.x updated "ad hoc" by volunteers, 3.0 being written.
- [SDL3-CS](https://github.com/edwardgushchin/SDL3-CS): zlib licence, SDL 3.4.20, native libraries in the packages `SDL3-CS.Linux` and
  `SDL3-CS.Windows`. [ppy.SDL3-CS](https://github.com/ppy/SDL3-CS): MIT, the libraries of linux-x64
  and win-x64 in one package. **Chosen by VK2** (2026.1217.0): it worked at once on X11 and Wayland, so the other was not tried; under Wine its window opens, with an open fault ([gpu.md](../architecture/gpu.md) "Limits").
- [SDL's own GPU layer](https://wiki.libsdl.org/SDL3/CategoryGPU): aims at what most hardware shares, and says so to who needs more.
- [DXVK's driver page](https://github.com/doitsujin/dxvk/wiki/Driver-support) (June 2026): its version 3 asks for Vulkan 1.4 drivers.
- [Arm's account of a port](https://developer.arm.com/community/arm-community-blogs/b/mobile-graphics-and-gaming-blog/posts/porting-a-graphics-engine-to-the-vulkan-api)
  (search summary only): a first copy of the OpenGL design brought no speed; the gain came with the redesign. Hence "units are ported once".

**What OpenGL drivers do not keep** (read 2026-12-22, before the decision for Vulkan). Bindless textures:
[Mesa's feature list](https://gitlab.freedesktop.org/mesa/mesa/-/blob/main/docs/features.txt) has them for AMD, NVIDIA and zink, not for Intel. Indirect
draws whose count is read from a buffer, on Intel under Windows: an Iris Xe
[ignores the count and issues the maximum](https://community.intel.com/t/intel-iris-xe-on-30-0-101-3111-ignores-gl-parameter-buffer/138484) (May 2026, the same
with driver 32.0.101.7085); an older card
[crashes on the first call](https://community.intel.com/t5/Developing-Games-on-Intel/Support-for-MDIC-on-older-graphics-drivers/m-p/1611342) (2024).
