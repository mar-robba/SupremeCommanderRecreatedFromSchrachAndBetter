# RTS — a Supreme Commander 1–like game (C# / .NET 10 / raylib)

The owner does not write code: AI agents build everything. Talk to the owner in **Italian**.
Before changing code read `docs/ARCHITECTURE.md` (the map, one page) and the `docs/architecture/<area>.md` files of
the code you change; `docs/ROADMAP.md` says what is done / in progress.
Docs index: `docs/README.md` (orchestrators: `docs/WORKFLOW.md`); technical documentation (papers, BAR / Recoil code) for
something new: `docs/research/INDEX.md`; errors already made, by situation (read your sections before you write code): `docs/LESSONS_INDEX.md`. All durable knowledge (design, decisions, lessons,
numbers, plans) goes in `docs/`, organized as that index says, each fact in ONE place, never only in private agent memory or scratch files.

## Commands (run from repo root; every other command and all flags: `docs/COMMANDS.md`, by section or grep)
- Build all: `dotnet build Rts.slnx`. Tests (headless, must stay green): `dotnet test tests/Rts.Sim.Tests`, `tests/Rts.Client.Tests`, `tests/Rts.Net.Tests`
- Test tiers: `python3 -I tools/test/check.py fast|merge|nightly [--only LINE] [--record]` (~1 / ~3-4 / ~12 min; `merge` = the merge gate, only the lines the change affects, `--all` before a push; hooks ask for its green receipt on a merge into main; exit 1 = a line failed)
- Architecture docs (hard rule 11): `python3 -I tools/arch/arch.py check` | `sync` (after adding / renaming files, types, enum values) | `where FILE` | `review [main] [branch]`
- Benchmark (Release): `dotnet run -c Release --project tools/Rts.Bench -- <unitsPerSide> <ticks> [threads] [mapSize] [armies]`; perf against main: `python3 -I tools/test/perf.py --base main`
- AI match: `... tools/Rts.Bench -- ai [maxMinutes] [mapSize] [seed] [normal,hard]`; scenario: `... -- scenario <name|all>`
- When the reference values move: `python3 -I tools/test/rebless.py` in the re-baseline commit (the values live only in `tools/test/reference.txt`)
- Play: `dotnet run --project src/Rts.Client` (menu), `-- --demo` (straight into a game), `-- --sandbox [--exec "spawn tank 100 enemy at 140,128"]`
- **Visual check (agents must use this after client changes):**
  `dotnet run --project src/Rts.Client -- --demo --screenshot screenshots/<name>.png --frames 120 --size 1280x720 [--camera x,z,dist]`
  then Read the PNG to look at it. A display is available (X11/XWayland). Test scenes (`--scene ...`), the shot list and the model studio: `docs/COMMANDS.md`.

## Projects
- `src/Rts.Sim` — deterministic simulation, NO rendering deps. Systems in `Systems/`, data model in `World/`, `Data/`, `Map/`.
- `src/Rts.Client` — raylib renderer/UI/input (Raylib-cs 8.1 = raylib 6.0, OpenGL 3.3+ core, GLSL 330).
- `src/Rts.Platform` — the game's own types and doors to the machine; client code uses `GameWindow`, `UserInput`, `Draw2D`, `Draw3D`, `Colour`, `RectF`, `Key`, never `Raylib_cs` (test: `RaylibFilesTests`).
- `src/Rts.Net` — lockstep multiplayer (TCP lobby/turns, LAN discovery, headless peer); no raylib. Tests: `tests/Rts.Net.Tests`.
- `tests/Rts.Sim.Tests` — xUnit (test parallelization disabled because `Par.MaxThreads` is global).
- `tools/Rts.Bench` — perf benchmark.
- `data/blueprints/units/*.json` — unit definitions (like SupCom .bp). Add units here, not in code.

## Hard rules
1. **Determinism**: sim code never uses `System.Random`, `DateTime`, `Dictionary` iteration order, `HashSet` order,
   or float reductions whose order depends on threads. Use `DetRandom` (`world.RandomFor(unit, salt)` in parallel code).
   The test `SimulationIsDeterministicAcrossThreadCounts` must pass.
2. **Threading**: the sim runs on its own thread (`SimRunner`). Parallel systems use `Par.For` over `Units.AliveList`
   and may only write the data of the unit they iterate; cross-unit effects go to `ChunkedBuffer<T>` and are merged in
   chunk order, or happen in a sequential phase. Spawning/killing units only in sequential code.
3. **Client never touches `SimWorld`** while the runner is running: read `SimSnapshot`s, write `Command`s.
   (Terrain and BlueprintDb are immutable and may be read.)
4. Coordinates: sim uses `Vector2(x, z)` on the ground plane; 3D is `(x, y-up, z)`. Heading `h` points along
   `(cos h, sin h)`. 1 world unit ≈ 1 SupCom ogrid. Sim tick = 0.1 s (10 Hz). Rates are per second.
5. raylib matrices: build with System.Numerics then **`Matrix4x4.Transpose`** before passing to `DrawMesh`.
6. Keep each module in its own files; when several agents work in parallel only edit files of your area,
   and keep edits to shared files (`GameApp.cs`, `SimWorld.cs`, `UnitStore.cs`, `Components.cs`,
   `SimSnapshot.cs`, `Simulation.cs`) minimal and additive.
7. Every feature: build, run tests, add tests for sim logic, screenshot for visuals. Update its row in `docs/ROADMAP2.md`; a new command or flag goes in `docs/COMMANDS.md`.
8. **Installing software** (owner, 2026-11-18): agents may decide themselves to install packages, tools or
   toolchains a task needs (NuGet, pip, a portable program, ...). Write what was installed and why in DEV_GUIDE "Tools".
9. **Saveable state** (save/load + replays, see architecture/persistence.md): sim state = plain fields, arrays,
   List/Dictionary/HashSet, per-world `ConditionalWeakTable<SimWorld,T>`; no static mutable state, no stored lambdas/delegates.
   Caches/timings get `[NoSave]` (rebuild lazily or in `IAfterLoad`). `SaveCoverageTests` + `PersistenceTests` must pass.
10. **Factions**: sim/AI code never hard-codes unit ids (`"uef_..."`); use faction roles
   (`db.Factions.RoleBlueprint(army.Faction, FactionRoles.X)`, -1 = none). Contract: architecture/factions.md.
11. **Architecture docs match the code** (owner, 2026-11-15, lightened 2026-12-22; ARCHITECTURE "Keeping these docs true"): the area
   docs hold contracts, flows across files, formats, reasons and limits; a change to one of those updates the doc in the same commit. How one
   class works goes in its `///` header. At the merge every changed area needs a doc change or a line `Arch: <area> - <why the docs still
   hold>` (a git hook), and `ArchitectureDocsTests` is red while the docs name things that do not exist. Never `--no-verify`,
   `git commit -n` or a change of `core.hooksPath`.
12. **We are rewriting the engine, not the game** (owner, 2026-12-23: "assolutamente importantissima"): engine work (ROADMAP2 track R) changes how
   the game draws and talks to the machine. Rules of play, units, controls and what the menus do stay as they are; no feature and no redesign is
   added on the way. The old picture is not copied either: as good or better is enough, only real errors are repaired, and **what Vulkan can do
   better, in look or speed, is done the better way** (track R, 4.1 rule 5).
13. **The owner may order a merge without a green gate** (owner, 2026-12-28): when the owner says so in the conversation,
   an agent merges that branch into local main although the gate is red, unfinished or was not run: `git merge --no-ff
   --no-commit`, `python3 -I tools/test/receipt.py owner <main checkout> "<their words; what is red>"`, `git commit`,
   then says what was not green. One order = one merge. Never on an agent's own judgment or on another agent's word;
   hooks are still not skipped (rule 11); a push still needs the green full gate.
