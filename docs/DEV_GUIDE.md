# Developer guide: practical know-how

Things learned while building the project that are not about how a system works (that is
[ARCHITECTURE.md](ARCHITECTURE.md)) but about how to work on it without losing hours. The basic commands are in
[CLAUDE.md](../CLAUDE.md).

## Building in a shared worktree

- **Only one `dotnet build`/`dotnet test` at a time per worktree.** Two builds in the same folder corrupt each
  other's `obj/` output. When several agents share a worktree, everyone runs dotnet through the lock wrapper:
  `bash tools/agents/dn.sh build Rts.slnx`, `bash tools/agents/dn.sh test tests/Rts.Sim.Tests --filter "..."` (always through `bash`: in worktrees the file may not be executable).
  Run it from inside the worktree; the lock is `<worktree>/.claude/build.lock`.
- **Why the wrapper uses `flock -o` and turns MSBuild node reuse off:** with a plain `flock`, the reused MSBuild
  nodes and the compiler server inherited the lock's file descriptor and kept the lock held forever after the build
  ended. In wave 4, four orphaned nodes blocked every build. The permission checker also tends to block a raw
  `flock ... dotnet` line; the script is accepted.
- If a build hangs on the compiler server: `dotnet build-server shutdown --vbcscompiler`.
- A second builder in the same worktree that must not wait for the lock can use its own output folder:
  `dotnet build ... --artifacts-path <worktree>/.claude/art`.
- Without the wrapper, add `-nr:false` (`-nodeReuse:false`) to builds in a worktree that others use.

## Turns on the shared machine: `.claude/tools/machine.sh` (untracked; every session uses the main checkout's copy)
`machine.sh work <cmd>` for anything that uses the CPU for more than a few seconds, `machine.sh measure <cmd>` for any
timing. `work` decides from the command's words (`light` / `heavy` in place of `work` decide it by hand):
- **light** (build, screenshot, filtered test, model tool): as many as memory allows (2500 MB available, plus 1500 MB
  for each light started in the last minute; with nothing else running it starts anyway); only 2 while a heavy job runs
  or waits. A heavy job that finds more than 2 lights starts beside them with 5000 MB available, else when 2 are left;
- **heavy** (unfiltered `dotnet test`, `check.py`, bench, `--levels`, bakes, any script, anything unknown): one at a time;
- **measure**: alone, then waits for load < 2 (exit 3 = never quiet) and prints the state. A waiting measure holds back
  new heavy jobs at once and new light ones once the running heavy job ends.

Jobs that use `dotnet` in one checkout run one after the other, also a light beside a heavy (obj/ and bin/ are shared);
no flock of your own is needed. Nested calls run inside the parent's turn; a `measure` nested in a job gives up after
10 min (exit 3) if other light jobs never end. These numbers are variables at the top of the script.

## Tests

- `dotnet test tests/Rts.Sim.Tests` and `dotnet test tests/Rts.Client.Tests` must stay green. The tests that
  matter most after any sim change:
  - `SimulationIsDeterministicAcrossThreadCounts` (determinism);
  - `SaveCoverageTests` (every sim field can be saved; a failure names the field and the fix);
  - `PersistenceTests` (save → load → continue gives identical bytes and hashes).
- **The test output on this machine is in Italian**: "Superati" = passed, "Non superati" = failed,
  "Messaggio di errore" = error message, "Totale test" = total. Grep for those words, not the English ones.
- Run one class: `--filter "FullyQualifiedName~TransportTests"`. Several: `"FullyQualifiedName~A|FullyQualifiedName~B"`.
- Test parallelization is off in the sim tests, because `Par.MaxThreads` is global.
- **`TestWorld`** (A7, `tests/Rts.Sim.Tests/TestWorld.cs`; testing.md "Tests") builds a sim test in a few lines:
  `var tw = TestWorld.Flat(128).Water(0, 0, 40, 128).Army("uef").Army("cybran");` (or `TestWorld.Skirmish(seed, ...)`),
  `var tanks = tw.Spawn("uef:tank_t1", 10, at);` (`faction:role` specs or blueprint ids), `tw.Order(tanks, order)`,
  `tw.Run(ticks)` / `RunTo(tick)` / `RunUntil(w => ..., maxTicks)`, `tw.AssertFired(CoverageEvent.X)` (the A1 counters),
  and at the end `tw.AssertSaveRoundTrip()` (save, load, continue both, compare bytes and hashes). The old helpers
  (`TestUtil`, `EconomyTestUtil`, `PathTestUtil`, `PersistenceTestUtil`) forward to it.
- **No absolute wall-clock assert** in a test that runs in a shared gate (merge-gate jobs load the machine): a timing
  check is a ratio against a baseline measured in the same run (`ReplayTests` seeks against a restore + stepping,
  `MapGeneratorTests` sizes against a 256 map), with the ratio measured alone and under `check.py medium` in a comment.
- **AI checks over seeds** (AI_TUNING "Method: many games, never one"): an AI behaviour is asserted as a threshold over
  seeds 1-8 in `AiSeedMatrixTests` (`[SoakFact]`, `Category=soak`: skipped unless `RTS_SOAK=1`, run by the mega line
  `ai seeds`; the measured counts and thresholds are in each test); the single-seed test stays in the suite as a smoke
  test. A change that moves a count re-measures it there.
- **A test that feeds a sound device itself** must not count a run in which its thread was late (the device plays silence:
  `MediaSoundDeviceTests`, the fed stream, repeats such a run; it failed under load until 2026-12-29).

### Test tiers: `tools/test/check.py` (A4; three tiers since 2026-12-28)
`python3 -I tools/test/check.py <merge|medium|mega> [--base main] [--all] [--jobs N] [--only LINE[,LINE]] [--record]
[--list] [--no-build] [--keep]` (old names: `fast` = merge, `nightly` = mega) runs one tier and prints a summary: one row
per line (PASS / FAIL / N/A / SKIP, wall time, detail, the change against that tier's row of `docs/test-runs/last.txt`),
exit 1 when a line fails. Logs: `.claude/test-runs/<tier>-<time>/` (`--log DIR`); `--summary-file F`; `--record`
rewrites the tier's rows of `last.txt`; `--only` takes line names or globs (`build` runs unless `--no-build`); `--list`
prints the lines and their commands. It builds once (Debug + Release bench), then runs up to `--jobs` (6) processes, the
net suite and the `mp` lines one at a time. Every line that runs the bench waits for the Release build.

| Tier | Budget | When | What runs |
|---|---|---|---|
| `merge` | 4 min | every merge into main | build; `sim key` and `client key` (the MAIN tests of the areas the change touches, `tools/test/tiers.py`); reference match; bench `2000 300` hash; `soak lean` (2 AI games x 1 and 4 threads, invariants); `scenario all`; `roster`; `mp` save; GPU and net suites; `arch.py check` and `review` |
| `medium` | 15 min | on main once every 6 merges (the hook refuses the next one) | every suite whole (sim, client, picture, GPU, net), reference match, bench, soak (16 AI matches x 1 and 4 threads), 2 replays, `mp` save, `scenario all`, `roster`, `coverage standard --require`, arch |
| `mega` | none | at the end of a track, and before a push | medium (net suite x 5 instead of once, no arch review) + AI checks over seeds, 96-game NvN matrix, fuzz 50, `mp` rejoin / late / obs, `duelmatrix`, map pack, perf, shot thumbs (needs a display) |

Measured 2026-12-29 (16 threads, performance profile on mains, start load below 2 through `machine.sh measure`):
`merge --all` (every area, the worst case) 2:18 after deleting `bin`/`obj`, 1:46 built; `merge` after a sim change 1:11;
`medium` 8:04 (longest lines: client tests 8:01, sim tests 7:17, picture tests 4:17, side by side). A run that starts
on a loaded machine can be far slower: a `merge` of 6:06 was seen before the per-process core cap (2026-12-28).

- **The merge tables** (`tools/test/tiers.py`): areas (path patterns -> test classes), a core that always runs, and `UP`
  (tests never run at merge: slow, with a quick test beside them, e.g. `LeanBlueprintSpawnTests` for the per-blueprint
  spawn test). Also taken: the classes of changed test files, and `FooTests` when `Foo.cs` changed. Every test is in
  medium and mega, which run the suites whole. Every file of `src/` and `data/` is in an area, or in `CORE_ONLY` (no test
  of its own: core only). `test_check.py` checks that, and that every name and pattern in the tables exists.
- **Over budget** a run stays green: it says `OVER BUDGET` and lists the slowest tests. In merge add them to `UP` (or
  narrow the area); in medium make them quicker or move a line to mega. A loaded machine is named: measure again alone.
- **Selection** (`merge` only): the lines the changed files (against `--base`, default `main`: committed, uncommitted,
  untracked) cannot affect are printed as SKIP (`PATH_PARTS` / `LINE_PARTS` in check.py; an unknown path such as `data/`
  or `tools/` runs every line). Tests that read files outside their own project run in "source checks" when their suite
  is skipped (`SOURCE_CHECKS`). `--all` takes every line and every area. **In main after `git merge --no-ff`** give
  `--base HEAD^1` (`merge-check.sh`: `CHECK_ARGS="--base HEAD^1"`).

**Receipt and git hooks** (`tools/test/receipt.py`, `tools/git-hooks`). A green run (never with `--only` or
`--no-build`) notes the tree it tested, as `git add -A` would commit it, and its tier in `.git/rts-green/` (shared by
all worktrees). A red run takes the note of its tree away. Every run also says how many merges since the last medium.

| Git step | What the hook asks |
|---|---|
| a merge commit on `main` | a note for exactly the merge's tree: any tier whose base is in `main`, or medium / mega |
| the 7th merge since the last green medium | that note must be medium or mega (or run `check.py medium` on main first) |
| a push to `main` | a **mega** note for the pushed tree |
| all | what differs only in docs (`docs/` without `docs/balance/`, CLAUDE.md, README.md) needs no new run |

So gate the tree that will be committed: in the branch's worktree (merge `main` into it first if `main` moved,
`check.py merge`, then `git merge --no-ff <branch>` in main), or in main with `git merge --no-ff --no-commit <branch>`,
`check.py merge`, `git commit`. A fast-forward of `main` runs no hook that can refuse it (post-merge warns).

**Time sheet** (`tools/test/sheet.py`; the rule: WORKFLOW "Lifecycle of a wave" step 6). `docs/test-runs/merges.txt`,
tab separated, one row per merge into main (the runs that tested its tree, several joined by " + "; the owner's orders
marked) and one per `medium` / `mega` run on main; its head lists the latest green time of each tier
(`python3 -I tools/test/sheet.py latest`). Rows marked `ricostruito` come from old summaries (`sheet.py backfill`): what
those did not hold is empty, and an old load is the one at the end only (`?>53.0`).
- `check.py` notes every whole run (not `--only` / `--no-build`), green or red, in `.git/rts-times/` (local); the summary
  says `wall 1:46  (limit 4:00: within)  load 2.1 -> 9.0 on 16 cores`.
- The hooks `post-merge` / `post-commit` (and the end of a medium / mega run on main) add the missing rows and commit the
  sheet alone, `Registro tempi: ...`, on top of the merge (git plumbing, so it works with MERGE_HEAD still there and
  leaves other staged work alone). Documentation only: receipts hold. Only main writes it, so branches never conflict.
  **After a merge HEAD is that commit**: `--base HEAD^1` still means the merge's parent (check.py steps over it); to undo
  the merge reset to the commit before the merge, not `HEAD^`.
- The load at the start says what else was running; the load at the end includes the run itself.

- **Traits**: `Category=soak` = the AI checks over seeds (mega only). `Category=slow` marks sim tests of 1 s or more
  (information only; what runs at merge is decided by `tiers.py`).
- **Duration report** (A7): every tier prints the 20 slowest sim tests after the summary (the shards' trx
  files) and keep the seconds per class in `.claude/test-runs/sim-durations.json` (local; not from merge): the next run weighs the 4 sim
  shards by them (else by the source: 1 per test, 30 per slow test).
- **Known invariant failures** (testing.md "Known issues", list `KNOWN_INVARIANTS` in check.py: `overlap.ships`,
  `unit.layer.cell`) are counted in the soak and fuzz details and never fail a line; fuzz fails only on a crash, a
  save/load or replay hash mismatch or an invariant kind not in that list. Remove a kind from the list when its bug
  is fixed.
- **`coverage quick --require` cannot pass by design** (quick = the reference match only; many required keys need the
  full matrix), so `medium` runs `coverage standard --require`.
- **Reference values** (`tools/test/reference.txt`): the reference match winner and hash and the bench hash. A module
  that changes them on purpose re-baselines that file once, with the reason in its commit (ROADMAP2 section 8), and in
  the same commit runs `python3 -I tools/test/rebless.py` (A6: the golden replay corpus re-recorded, a table of the
  entries and facts that moved) and names the moved entries in its report; `ReplayCorpusTests` (every sim tier) is red
  until it does. A look change does the same for the shot-list thumbnails (`--shotlist --bless`, mega `shot thumbs`).
- **Don't edit docs while a run is going** (A4): the suites read the live docs tree, so a doc that names a file
  not written yet turns `ArchitectureDocsTests` red in the middle of a run; this holds for an agent in its worktree and
  for the orchestrator on main while the merge gate runs (LESSONS "La prova legge l'albero vivo").
- The pure parts (summary, deltas, line selection, parsers, shards) have unittests in `tools/test/test_check.py`
  (`python3 -I -m unittest discover -s tools/test`), run by `CheckPyTests` in the sim suite.

## Shell quirks (zsh on this machine)

- **Paths may contain spaces** (the repo was at `/run/media/marco/Volume D/RTS` until 2026-10-22, now `/run/media/marco/RTS`): always quote paths. With `xargs` use `-d '\n'`.
- **zsh does not word-split unquoted variables**: with `ids="a b"`, `cmd $ids` passes ONE argument. Use an array or
  `${=ids}`.
- `tr` is aliased to `tree` in this shell. Use `sed`/`paste` instead.
- `sed -i` fails on the repo volume (it cannot preserve permissions there): edit with the Edit tool or `python3 -I`.
- Long one-liners that mix `&&`, `cd` and inline Python with f-strings are often blocked by the permission
  checker. Put the script in a file (scratchpad) and pass the repo path as an argument. Use `python3 -I`.
- `jq -c . data/blueprints/units/<id>.json` prints a blueprint compactly.
- Scratchpads (`/tmp/claude-1000/...`) are wiped on reboot. A script worth keeping goes in `tools/`.

## Sim pitfalls (each one cost real debugging time)

- **Blueprint indices are not stable.** Blueprint files load in filename order, so adding a file shifts every later
  index (`uef_t1_transport` shifted all T2/T3 units by one). Never hard-code a blueprint index; look blueprints up by
  id, or by faction role (ARCHITECTURE "Factions").
- **New units join `Units.AliveList` on the next tick.** Systems that iterate the AliveList don't see a unit spawned
  this tick. Tests: call `sim.Step()` once after spawning before you expect other systems to react.
- **`UnitLifecycle.OnSpawn` runs again when a unit's blueprint is swapped** (upgrades, commander enhancements).
  Every module's `InitUnit` must be idempotent: check whether the unit is already registered, and keep its state
  (e.g. the silo stockpile).
- **Enhancement variants are blueprints too.** Anything that iterates `db.All` (sandbox lists, demo spawners, tests)
  sees `uef_commander+HeavyAntimatterCannon+...`. Filter with `bp.IsVariant`.
- **Don't add to `w.Events.AreaDamage` inside `OnDeath`**: DamageSystem is iterating that list. Queue the blast
  and emit it in a later tick (that's how experimental death blasts work).
- **Keep mobile units' `Radius` ≤ 3.0.** `PathService.MaxMobileRadius` (the largest radius of any mobile blueprint)
  sets the separation query size for EVERY unit. One big unit slows down the whole sim. Give a big unit a separate
  contact radius (e.g. `CrushRadius`) instead.
- **ConstructionSystem resets builders' resource requests every tick.** Another system that adds requests for a
  builder (e.g. a silo on a commander) must use `+=` after it, never `=`.
- **Blueprint sanity tests** (`UpgradeTests.EveryBlueprintLoadsWithTechCategoriesAndTargetLayers` and friends):
  - every weapon needs `TargetLayers`, even manual ones (TMD/anti-nuke use `["Air"]`; they never auto-fire anyway);
  - Tech 2/3 blueprints need the `Tech2`/`Tech3` category;
  - category `Experimental` ⇔ `Tech: 4`.
- **Weapon arcs**: the `IndirectFire`/`Artillery` categories give a weapon a high arc, with 25–40 s flights at long
  range. A long-range direct gun (the Mavor) must not have them.
- **Carried units are alive but not on the map**: `IsActive` is true, but they are not in the AliveList. Orders or
  weapon locks that point at them must be dropped (see ARCHITECTURE "Transports & cargo"). A unit that boards after
  the AliveList rebuild (e.g. an aircraft finished inside a dived Atlantis, in FactorySystem) stays in this tick's
  AliveList and grid: TargetingSystem skips `UnitFlags.Carried` shooters and targets for that reason.
- **Fresh spawn vs blueprint swap in `InitUnit`**: `UnitStore.Allocate` zeroes the module structs, so a field that
  `InitUnit` always sets to non-zero (`MoveState.OrbitDir`) tells a new unit from a re-init (MovementSystem uses it
  to keep a dived sub down).
- **Saveable state** (CLAUDE.md rule 9): static scratch lists and cached delegates get `[NoSave]` and are rebuilt
  lazily (`??=`). An unsupported framework type in sim state makes the serializer throw with a hint;
  `SaveCoverageTests` catches it first.
- **Lazy caches rebuilt "on read" must be `[NoSave]`** (wave 8a). `PropStore`'s alive list was rebuilt when someone
  read `AliveList` (state hash, sandbox, AI) and left stale slots past its count; saved, those slots depended on WHO
  read it WHEN, not on the game, so a replay ended with the same `StateHash` but different state bytes
  (`ReplayTests`: "state differs: System.Int32[] (+N bytes into body #K)"). A change that only shifts the game's
  trajectory (here: the Salem hooks) can expose such a cache. To find the field: walk both `Simulation`s with
  reflection, skipping `[NoSave]` fields, and print the first differing field paths (a 60-line throwaway test).
- **Static scratch buffers must be `[ThreadStatic]`.** Several `SimWorld`s can step at the same time in one process
  (multiplayer loopback tests, `Rts.Bench -- mp`): a shared static `List<int>` in `ConstructionSystem` threw
  "Collection was modified" once in ~3 runs and froze a peer. Pattern: `[ThreadStatic, NoSave] static List<int>? t_tmp;
  static List<int> _tmp => t_tmp ??= new();`.
- **The sim never reads environment variables.** `AI_CFG` and the other `AI_*` switches are read by `Rts.Bench`
  only.
- **New blueprint files can change `StateHash` without changing the game.** Blueprints are indexed in ordinal file
  order and the hash mixes `Bp[i]`; the 80 `cybran_*` files sort before `uef_*`, so `ai 30 256 42 hard,normal` gives
  the same game (Hard wins at 11:30) with another hash (EC8B7A06DF52317E instead of EDCA8A729F29736E). To prove it, copy `tools/Rts.Bench/bin/Release/net10.0` to a
  scratch `bin/` next to a copy of `data/` without the new files (the data root is found by walking up from the
  binary) and run the match there: the old hash must come back (wave 5l).
- Never add AreaDamage inside `UnitLifecycle.OnDeath`: queue the blast and fire it from a sequential system later in
  the tick (`CommanderDeathBlast`, ExperimentalSystem's PendingBlast) (wave 6a).
- Tests: units spawned outside a tick are not in `Units.AliveList` until the next Step (iterate `Capacity` + IsActive to
  build commands for them); killing `army.Commander` defeats the army and CleanupSystem kills all its units, so spawn an
  extra commander to test commander-death effects on own units (wave 6a).
- The fog filter (`IntelSnapshotWriter.AddVisibleEffects`) drops effects at points the viewer cannot see yet, even for
  its own units: an effect where an own unit has just arrived (teleport) needs an exemption (wave 6a).

- (8b) Maps carry thousands of trees/rocks in `PropStore`: never scan `Props.AliveList` per unit or per tick, use
  `QueryRadius`/`FindNearest`. Tests that count wrecks or reclaim call `TestUtil.ClearMapProps(w)` first. Rocks shift
  mirrored AI-vs-AI economies: `AiVersusAiReachesCombat` (seed 42) launched no wave in 8 min with them, so it clears
  the props (knife edge, not an AI bug).
- (10a-1) **Never `MathF`/`Math` trig, exp/log/pow or `Vector2/3.Lerp` in `src/Rts.Sim`**: use `DMath.Sin/Cos/SinCos/
  Atan2/Asin/Acos/Exp/Log/Log2/Pow/Lerp` (software, bit-identical on every OS; the C runtime's libm differs between
  Linux and Windows = multiplayer desync). The grep test `SimSourceUsesNoMathFTranscendentals` fails otherwise.
  Changing a DMath result = bump `DMath.Version` (old replays then refuse) and update the golden literals in
  `CrossOsDeterminismTests` (ARCHITECTURE "Deterministic math (cross-OS)").
- (8b-2) Bit-exact round trips (map files, saves): `MathF.Round(-0.3f) / k` is **-0**, whose bits differ from +0, so
  a value written as an integer and read back as `0f` no longer matches. Normalize rounded floats with `+ 0f`
  (`MapFile.Quantize`); the Archipelago export failed its own read-back check until this fix.
- (11a-1) Clearance cap: `NavGrid.MaxClearance` = 34 = `ClearanceFor(3.0)`, the largest mobile surface radius. A new
  unit with Radius > 3.0 is silently capped (it paths as if it were 3.0): raise `MaxClearance` (a byte, up to 255;
  `GraphStride` and the nav format follow, bump `PathService.CurrentNavFormat`). `PathClearanceTests` fails first.
- (11a-1) Nav grids are built on the first tick: `PathService.Fits` / `GridFor` return false / null on a world that
  was never stepped (tests: `sim.Step()` once before asserting where a unit fits).
- (11a-1) Changing pathing changes AI games: fixed-seed AI tests are knife-edge (one ACU step changes a T2 time by
  minutes). Measure stalls of builders before blaming the change; move to a seed that passes and say why in the test.

Recurring kinds of bug from LESSONS.org (E14; the Italian title of each entry in brackets):
- **One question, one function.** A rule asked by two systems lives in one function both call: whether a unit fits is
  `PathService.Fits` for the path search, the movement step and teleport landing; whether a save's blueprints match is
  `SaveGame.BlueprintMismatch` for the loader and the menus. A test hook with its own copy of a dispatch drifts too
  (`UnitModels.CybranMeshStats` vs `UnitModels.Build`). ["L'ingombro era controllato con due regole diverse", "Il
  client ripeteva la regola del caricatore sui blueprint", "Un aggancio di test con una sua copia dello smistamento
  dei modelli"]
- **A blueprint field must be read by code**: a field set in JSON that nothing reads looks like a working setting.
  `BlueprintFieldUseTests` fails on one; a field read only outside C# goes in its `ReadElsewhere` list with the
  reader. ["Un valore nei blueprint che nessun codice leggeva"]
- **A name written as text needs a test that resolves it** (type / field names in tables, section names in docs): a
  wrong name does nothing and nobody notices. `BlueprintDerivedStateNamesStillExist` and `arch.py check` do this.
  ["Nomi di campi scritti a mano e mai controllati", "La descrizione dell'architettura si allontanava dal codice"]
- **What is computed from blueprints is not game state**: a cache built from the db is rebuilt, never trusted from a
  save; if it is saved, list it in `Derived` / `DerivedTables` / `PerBlueprint` (section "How to change a saved
  type"). ["Dati calcolati dai blueprint salvati come stato della partita"]
- **State hidden in a stream** (type tables, counters, sequence numbers) goes in the area's contract: whoever adds an
  entry in the middle of the stream (a late joiner, a reload) only finds it by reading the encoder. ["Codificatori
  dei turni con stato per flusso e un buffer che lasciava passare avanti le espulsioni"]
- **A field-by-field copy forgets new fields**: a new `ClientOptions` field that games started from the menus or the
  network need is copied in `AppHost.MenuGameOptions` too (it happened twice; no test catches it yet). ["Le opzioni
  copiate campo per campo perdono quelle nuove"]
- **The shipped map pack is not what `mapexport --pack` writes today** (the generator's math changed after it was
  written): do not re-export `data/maps` without a reason, it changes the map hashes and refuses saves and replays
  made on those maps. ["Il pacchetto di mappe non si rigenera più uguale"]

## Where new code goes (the hot shared files are split, E14)
Add lines to the small partial file of your area, not to the main file, so two agents rarely touch the same file.
- **A snapshot field** (architecture/core.md "Snapshot"): the field and its view struct go in the `SimSnapshot.<Area>.cs`
  of its area (`Orders`, `World`, `Armies`, `Intel`, `Strategic`, `Transport`, `Stations`; a new area = a new
  `SimSnapshot.<Area>.cs`). A per-unit value is a `UnitView` field (`SimSnapshot.cs`) set in `SnapshotWriter.Units.cs`.
  A module with its own arrays writes them from its own `<Module>SnapshotWriter`, called from `SnapshotWriter.Write`;
  append the call at the end of the module calls (before the effects), never reorder: the fog filter needs the
  units written first and tests compare snapshots.
- **A command-line option**: the field in `ClientOptions.cs`, the `case` in `ClientOptions.Parse.cs` (a window / audio
  flag that must not force a direct game also joins the `gameArg` list there); add it to CLAUDE.md "Play".
- **A visual test scene**: `XxxScene.cs` beside the others, its `ApplyDefaults` in `ClientOptions.Scenes.cs`, its
  `Setup` in `GameSession.Scenes.cs` (`CreateSimulation`).
- **A screen**: `Menus/XxxScreen.cs` (`IScreen`); a start screen from the command line = a `StartScreen` value
  (append) in `ClientOptions.cs` and its case in `GameApp.Run` (`GameApp.cs`).
- **A per-game client module** (renderer, HUD piece): a field + construction in `GameSession.cs`, its update / draw
  call in `GameSession.Frame.cs` (the order there is the draw order), its disposal in `GameSession.Dispose`; a key
  handled before the frame (Esc, cheat tools) goes in `GameSession.Input.cs`.

## How to change a saved type (11a-2, ARCHITECTURE "Save migration")
Older saves keep loading if you follow this; `SaveFixtureTests` (an old real save) fails when you do not.
- **Add a field:** just add it. An old save gives it the constructor's / initializer's value. If that value is wrong
  for old data, implement `ISaveMigrated.OnMigrated(info)` and fix it when `!info.Has(nameof(Field))`.
  **A version / format field needs that hook**: `public int Format = Current;` reads as `Current` from a save without
  it (pitfall hit by `PathService.NavFormat`, fixed with `OnMigrated` → `NavFormat = 0`).
- **Remove a field** (or make it `[NoSave]`): nothing to do, its bytes are skipped and reported.
- **Rename a field:** add `SaveRenames.Fields[("<current stable type name>", "OldName")] = "NewName"` in
  `Persistence/SaveLayout.cs`; **rename a type:** `SaveRenames.Types["Asm:Old.Full+Name"] = "Asm:New.Full+Name"`.
  Never remove an entry while saves with the old name may exist. Without it: field dropped + new field defaulted.
- **Retype a field:** int → long, byte/short → int, float → double, enum ↔ its integer convert by themselves; any other
  change is refused (`Type.Field: saved X, now Y`): rename the field instead (old data dropped) or add a converter
  in `SaveLayout.CanConvert` / `Convert`.
- **Remove a type:** fine where its objects sit in a removed / changed field; inside an unchanged container (e.g. a
  `List<Base>` holding the removed subclass) the load is refused naming it: add a type rename to a replacement.
- **Scratch arrays sized by a constant** are saved too: if you change the size, resize after load (e.g.
  `PathSystem.State.GraphNeeded`).
- **Change blueprints:** stats, order, new ids: free. Removing an id refuses saves that use it (message names the id).
- **Add a blueprint-index field** (an int into `BlueprintDb.All`): add it to `BlueprintIndexFields.Indices`
  (`Persistence/SaveBlueprintIndices.cs`); an array INDEXED by blueprint → `PerBlueprint`; a cache computed from
  blueprints → `Derived` / `DerivedTables`. `SaveCoverageTests` flags fields named like `Bp` / `Blueprint`.
- **Regenerate the fixture** only when the format breaks on purpose (the point is that it stays old):
  `RTS_WRITE_FIXTURE=1 bash tools/agents/dn.sh test tests/Rts.Sim.Tests --filter WriteFixture` → 
  `tests/Rts.Sim.Tests/Fixtures/skirmish_2ai_256.rtssave` (2 AIs, 256, 3 min, ~400 KB).

## Client pitfalls
- (10b-1) Keys: read game keys only through `Hotkeys.X.Pressed()` / `PressedIndex()` / `Down(i)` (never
  `UserInput.KeyPressed(Hotkeys.X.Key)`: that ignores the modifiers and the second key of a rebound row). Tests that rebind
  must `Hotkeys.ResetAll()` in a finally and sit in `[Collection("HotkeyTable")]` (the table is global). Screenshot
  runs never read settings.json: preset bindings with `--bind`.

- Unit models are built lazily per blueprint index (`UnitRenderer.ModelFor` → `UnitModels.Build`), so every
  enhancement variant gets its own mesh with its attachments.
- Sounds longer than 4 s fail `SynthTests` (the nuke explosion is 3.9 s played at a lower pitch to sound longer).
- The perf overlay is on in screenshots and covers the right end of the sandbox console header.
- A unit that jumps between two snapshots (teleport) slides across the map with `Vector3.Lerp`: unit positions go
  through `SnapshotInterpolator.LerpPos` (snaps beyond 20 units) (wave 6a).
- (8b) Trees/rocks are not wrecks: wreck code in `PropRenderer` must skip `Kind != Wreck` (ages, strategic dots).
  The nature renderer re-buckets props only when the snapshot (reference + Tick) changes; a fallen tree that later
  ignites replays its fall animation (`StateTick` is re-stamped by every flag change).
- Sandbox `--exec` timing: `wait N` counts frames (~60/s); the sim tick is about frames / 6. Console commands that read
  the snapshot (`overcharge`, `teleport`) need a `wait` of ~10-20 frames after `spawn` (wave 6a).
- Death animations (9b-1) only exist on the client: a unit that leaves the snapshot is matched to its `UnitDeath`
  event in `DeathAnimator.Sync`, which every renderer calls (audio runs before the effects renderer in the frame).
  Anything that removes a unit without that event (reclaim, cancel, transport loading) must keep it that way, or
  the unit would "die" visually. The unit shader's instance w is 0 for living units; a non-zero w darkens / dithers.
- Screenshots of a moment in a sequence: pause the runner from the scene script on a snapshot tick
  (`DeathScene.Update` sets `Runner.Paused`; game-time effects then freeze), not on a frame count.
- (9b-2) Unit meshes are not drawn beyond camera distance 260 (`IconRenderer.HideMeshDistance`; icons only), so the
  unit LOD changes nothing in a full-map view: measure it at cameras 110-200. Its switch is in pixels, so the switch
  distance grows with the window height (~106 u for a tank at 540p).
- Measure client allocations with a big selection too (`--select "everything@500"`): the selection panel once
  allocated ~180 KB per frame with 500 units selected, unseen because the checks ran with nothing selected. ["Il
  pannello delle unità allocava memoria a ogni frame"]
- `--frames N` ends a run only together with `--screenshot` (perf runs: `--perf-log --screenshot x.png --frames 900`).
- Adding an `AppSettings` property breaks `AppSettingsTests` until its non-default test data gets a value for it.
- Terrain self-shadow bake: the march's first sample must be about a cell away (`FirstStep` 0.75) and the soft edge
  must start AT the shadow line, or flat ground under a low sun (line just below the ground) comes out half shaded.
- A full-screen texture fetch in the terrain shader is not free on the 780M: one R32F fetch per pixel (even with
  mipmaps) cost +0.55 ms GPU at a full-map view of a 1024 map; per-vertex data (vertex colour channels) is free.
- (Track C, C2) CAD models in client tests: `UnitModels.ShapeSwaps` (`--model-swap`) and `UnitRenderer.CadCli` /
  `CadPreset` are static and client tests run in parallel: never set them in a test. Give a synthetic blueprint the
  shape `cad:NAME` and use the pure overload `UnitModels.DrawnShape(shape, cadOn)`; a broken asset goes in a temp
  folder through `CadAsset.TryGet(name, out .., out .., dir)` (one warning per folder, `CadAsset.Warnings`).
- (Track C, C2) Sandbox spawns face the map centre (`SandboxSystem`), and a group spawned ON the centre gets
  heading 0 (+X): two groups spawned at 128,128 and 128,136 on a 256 map face +X and -Z. Before calling a model
  turned, spawn both on one line away from the centre (e.g. 128,144 and 128,153).
- (Track C, C3) raylib's `LoadImageFromScreen` does not flush its batch: 2D drawn just before (lines, text) is missing
  from the picture though it is on the screen. Read the screen with `ShotCapture.ReadScreen()`, which flushes first.
- (Track C, G1) A segmentation fault with no message comes from the GL driver, often calls later than its cause (a pending draw runs at the
  next read-back or swap). `gdb -batch -ex run -ex 'bt 14' -ex 'info registers' --args dotnet .../Rts.Client.dll ...` gives the faulting copy:
  its size (`rdx`) names the buffer. That one was an indexed draw of a mesh without indices (raylib's `GenMeshSphere` has none).
- (Track C, G1) To ask "does this branch change the picture of a game?": hold a scenario with `--live 0`, take 4-6 runs of main and of the
  branch in turn, and compare each branch run with the per-pixel range of the main runs, against the same number for main itself. Wall-clock
  effects differ in up to ~2,000 of 518,400 pixels between two equal runs, and the mouse pointer over a button lights it.
- (Track C, C3) The game camera keeps a least height above the ground (2 u at any distance when C3's pictures were
  taken; since main 4c5d4fc a quarter of the distance under 8 u): a low studio pitch under that height comes out
  steeper than asked, without a message. To match another renderer's camera, stand farther away and crop (FovY here
  is 45°). The window is also capped by the desktop (1920x1200 asked, 1920x1024 given): check the PNG's real size.
- (Track C, S1) `simplify_cad.py` needs three Python libraries, in a virtual environment of its own (gitignored; nothing system-wide, the game and the .NET
  suites never use them): `python3 -m venv tools/models/.venv && tools/models/.venv/bin/pip install -r tools/models/requirements.txt`. `manifold3d` 4.0.0 = exact
  unions of solids, `meshoptimizer` 0.2.30a0 = fewer triangles (a source package: pip compiles it, a C++ compiler is needed), `numpy` 2.3.5. Installed 2026-12-22.
- (Track C, C3) Golden values of a CAD model's animation: after a re-import (`import_cad.py`) run `python3 -I
  tools/models/cad_golden.py [NAME]` (~5 s; needs `uv` and the owner's library beside the repo, only read; `--check` =
  compare, write nothing). A test compares the sheet's SHA-256 in the fixture's header, so a stale fixture is red.
- (Track C, C4) A picture of one exact moment (a flash, a barrel's recoil): `--scenario FILE --at T+30 --live 110 --shot-tick T --shot-views
  "a=x,z,dist"` → `<name>_a.png`, never `--frames` (the frame rate varies). With a short `--live` the client's slow first frame eats every live
  tick: no fresh shot, so no flash at the tip, no recoil, and the shell is drawn at the sim muzzle, behind the tip. Which of two barrels
  is in turn changes from run to run (the turn counts from the first snapshot drawn).
- (Track C, C4) A scenario's hold is no pause (`Runner.Paused` is false, as while a net game waits): an effect that counts frame time goes on
  there. Count the ticks drawn. In the sandbox use `--seed 7` for a fight at 128,128: on the default seed units there never fire.

## Visual checks

- Sound (I9): judge by instruments first: `--audio-dump DIR` (CLAUDE.md "Audio checks") prints every buffer's
  metrics and rule result and writes one spectrogram sheet PNG; the rules are `SoundBankTests` / `AudioMotionTests`.
- Command: CLAUDE.md "Visual check". Use `--size 960x540` to save context. Every screenshot you Read costs context,
  so take a few good ones (an agent's whole run: at most ~6).
- **Every automatic run carries `--hidden`** (loops, measures, comparisons): windows that flash disturb whoever works at the machine. Same pixels, same times,
  and always the size asked for: the desktop cuts a visible 1920x1080 window to 1920x1024 (its panels), which is another aspect ratio.
- "Did my change move a pixel?": `Rts.Client --reference --only "battle*,hud*" --out screenshots/before`, then after the change the same with
  `--out screenshots/after --against screenshots/before` (exit 1 = different, a picture of the differences in `diff/`). One scene: `--fixed-clock` on both
  runs, then `--ab A.png B.png`. The set and its rules: rendering.md "Comparing pictures"; every flag: COMMANDS.md.
- Test scenes put things where the camera can see them: `--scene strategic[:shields|:tml|:nuke]`, `--scene naval`,
  `--scene experimental[:mavor|:fog]`, `--scene transport`, `--scene cybran[:group]`, `--tech-demo`. They print
  positions; aim with `--camera x,z,dist`.
- One model from every side (owner session 2026-11-17): `--scene studio:<bp id> --screenshot screenshots/x.png`
  writes `x_1..6.png` (front-left hero, four quarters, left profile, gameplay distance) and `x_sheet.png` (all six,
  half size: one Read for the whole model). Close-ups with `--studio-views yaw:pitch:dist:fwd:up,...`, a factory at
  work with `--studio-build <bp id>`. Judge a model at the gameplay-distance view first (LESSONS "Un modello pieno di
  dettagli").
- Enhancement variants spawn by their exact id in the sandbox (`spawn cybran_commander+cloakinggenerator me at x,z`).
  For EMP sparks use the EMP SCU (`cybran_scu+empcharge`, 3 s stun every 5 s): Medusa stuns last 1 s and rarely land
  on the screenshot frame.
- `--select <blueprint id>` (or `any:<id>` in the sandbox) pre-selects units; `--ui-place id@x,z` shows a placement
  ghost; the sandbox `--exec "spawn ...; wait 30; ..."` builds any situation.
- `--screenshot screenshots/x.png` writes **nothing** if the `screenshots/` folder doesn't exist (`PICTURE NOT WRITTEN`, exit
  code 1): a fresh worktree has none, so `mkdir -p screenshots` first.
- Screenshot hooks that act at a moment must wait on `snapshot.Tick`, not on frames: a `--demo` run was only at tick 5
  after 100 frames and tick ~72 after 420 (7b `--ui-pings`). Alert toasts last 2.5-3 s and minimap flashes 4 s.
- Late-game screens (end-screen graphs, big bases) need game time a 120-frame run doesn't have: make a save with
  `Rts.Bench -- savebench 8 256 2` (writes `saves/savebench.rtssave`), then `--load saves/savebench.rtssave
  --endscreen --screenshot ...` (6b).
- `git worktree add` of main for the perf check: `dn.sh` calls git, which refuses a new worktree path ("dubious
  ownership") until it is a `safe.directory`. Without touching the global config: prefix the command with
  `GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0=safe.directory GIT_CONFIG_VALUE_0=<worktree path>` (6b). Put that worktree on
  the RTS volume, not in /tmp. A `git archive main | tar -x` copy is not a git tree at all, so `dn.sh` fails there:
  build it with plain `dotnet build -c Release` (M2, 2026-11-29).

## Multiplayer checks

- Two windows on this machine (automated, both exit after their frames; the client leaving shows the host's AI
  takeover): `dotnet run --project src/Rts.Client -- --host 47704 --name Alice --autostart --screenshot a.png
  --frames 1100 --size 960x540 &` then, a few seconds later, `... -- --join 127.0.0.1:47704 --name Bob --autostart
  --screenshot b.png --frames 800 --size 960x540`. `--autostart`: clients press Ready, the host starts when 2+ humans
  are in (or at once with `--players N`, which fills AI slots). Use a new port per run (a closing socket can linger).
- Host vs AI only: `--host --autostart --players 3`. Add `--write-replay` to keep the replay, then check it with
  `Rts.Bench -- replay replays/<file>`.
- Headless: `dotnet run -c Release --project tools/Rts.Bench -- mp 4 1200` (and `... mp 3 1200 256 1 0 drop`);
  on a map file: `... mp 2 600 256 0 0 0 map=twin_meadows biome=lava` (named args anywhere in the line).
- (8b-3) Map transfer by hand: a client gets a map it lacks from the host. Pack maps are in data/maps for both windows,
  so export a new one into the host's download folder (`... mapexport downloaded_maps/frontier_test.rtsmap 512 777 2
  lakes "Frontier Test"`), start the host with `RTS_MAP_UPLOAD_KBPS=20` (upload throttle, KB/s) and `--mapfile
  frontier_test`, and the client with `RTS_USER_DIR=<empty folder>` (its own saves/ and downloaded_maps/). With
  `tools/agents/dn.sh`, run the two built binaries directly (`src/Rts.Client/bin/Debug/net10.0/Rts.Client ...`): a
  `dn.sh run` holds the build lock until the window closes, so a second one waits. Received maps land in
  `./downloaded_maps` (dev, git-ignored) or next to `saves/` in release; delete a file there to download it again.
- (10a-2) Observers: add `--observe` to a `--join` window (or press Observe in the lobby); a full game also puts
  joiners among the observers. Headless: `... mp 3 600 256 0 0 obs=2` (observers built after Go, hashes compared).
  The drop-vote banner can't be provoked by hand easily (a peer must stall while connected): `--host 47702 --players 2
  --autostart --net-vote-demo --screenshot v.png --frames 500` draws it with a fake waiting player "Bob"; the logic is
  covered by `ObserverTests` (`HostSession.SetStallForTests`). Run screenshot windows with `dotnet
  src/Rts.Client/bin/Debug/net10.0/Rts.Client.dll ...` (dn.sh would serialize them on the build lock).
- A protocol bump (`Msg.ProtocolVersion`, 3 since 8b-3; 5 since 10a-2) refuses older peers with both versions in the message: every
  player needs the same build anyway (`GameInfo.CurrentSimBuild`).
- Internet play: the host forwards TCP port 47624 (or the `--host` port) on the router to its machine and tells the
  others its public IP; LAN games appear by themselves (UDP 47625, same subnet). Firewalls must allow both.
- (E12) Cross-OS proof (multiplayer.md "Float determinism across machines"). The packaged game has two headless
  checks, no window: `Rts.Client --verify-golden` (the golden game, expected hashes built in) and
  `Rts.Client --verify-replay FILE [--threads N]` (re-simulates a replay against its hashes); `VERIFY: in sync` and
  exit 0 = in sync, 1 = differs, 2 = could not run. **Owner, on a Windows PC** (same commit as the Linux side):
  1. Linux: `bash tools/package/package.sh win` and a replay with every player's commands:
     `dotnet run -c Release --project tools/Rts.Bench -- mp 8 3000 512 1 0 replay=release/linux_mp.rtsreplay`.
  2. Copy `release/RtsGame-<ver>-win-x64.zip` and `linux_mp.rtsreplay` to the PC, unzip, open a terminal in
     `RtsGame\` and run `Rts.Client.exe --verify-golden --verify-replay C:\path\linux_mp.rtsreplay`.
  3. In sync = the last line `VERIFY: in sync` (`GOLDEN: in sync`, `REPLAY: in sync`, `3000/3000`-style "N/N hashes
     verified"). `GOLDEN: DIFFERS` or `REPLAY: DESYNC at tick T` = a cross-OS desync: send the whole output. The
     "recorded by a different build" warning is normal (the two packages are separate builds).
  Wine proxy on this machine (2026-11-25, wine 10.0 already installed; same CPU and JIT, Wine's C runtime, so it
  proves the packaging and the Windows runtime path, not Microsoft's UCRT): unzip the package into the scratchpad,
  `WINEPREFIX=<scratch>/wineprefix WINEDEBUG=-all WINEDLLOVERRIDES="mshtml=;winedbg.exe=d" wine Rts.Client.exe
  --verify-golden --verify-replay FILE` → golden in sync ("Microsoft Windows 10.0.19043 X64, .NET 10.0.15"), a
  Linux AI replay (`ai 5 256 42 hard,normal --replay`) 300/300 and the Linux 8-player soak replay (`mp 8 36000 1024 0 0 obs=4 replay=...`: 36000 ticks, 106951 commands)
  3600/3600 in sync (10 s under Wine).
  Pitfall: never disable `mscoree` under Wine (`WINEDLLOVERRIDES=mscoree=`): Wine's loader needs it for .NET's IL-only
  facade assemblies and the run dies with "Could not load file or assembly ...System.Runtime.dll".
- (E12) 8-player soak: `Rts.Bench -- mp 8 36000 1024 0 0 obs=4` (8 players with random commands, 4 observers, one hour
  of game time; the self-test is unpaced, so it runs faster than real time and its waits are an upper bound). It
  prints per peer the input delay range, waits for a turn, the longest wait, stalls ≥ 100 ms and KB/s up / down per
  second of game time, then an `mp soak:` line. Measured 2026-11-25 (16 threads, a client agent running beside it):
  3600 ticks: 12.9 s wall (28x real time), delay 1 tick, 0 stalls, longest wait 12 ms, host up 28.95 KB/s (to 11
  peers) down 2.68, each player up 0.39 down 2.5, each observer down 2.86 KB/s, RSS 2.8 GB; 36000 ticks (60 game
  minutes, 106951 commands): 2.4 min wall (25x real time, load average up to 37), 3600 hash checks in sync, delay 1
  tick, 0 stalls, longest wait 37 ms, host up 25.5 KB/s down 2.4, each player up ≤ 0.35 down ≤ 2.5, each observer
  down 2.5 KB/s, RSS 3.0 GB. Real-time pacing and real LAN latency are not simulated: the owner's 8-PC LAN hour is
  still to do.
- (10a-3) Save/load: `Rts.Bench -- mp 3 600 256 1 0 save=300` orders a save at tick 300 (random commands stop there),
  runs on, tears the session down, opens a load lobby on the host's copy, rejoins the clients by name (the last one with
  an empty save folder: the host sends the file) and compares the loaded game's hashes with the uninterrupted run (exit 1
  on a mismatch). Temp folders only; never write test saves into the real `saves/`.
- A multiplayer save is refused by another build of `Rts.Sim.dll` (`CurrentSimBuild` = its MVID): after running tests,
  rebuild the client before a `--load-mp` screenshot (its bin may hold a stale copy). GUI checks:
  `--host 47699 --load-mp FILE --name Host` (load lobby), `--host --players 2 --autostart --save-at 5` (toasts),
  `--autosave-every 30` (mp_autosave_N); delete those files from the worktree's `saves/` by full path afterwards.
- A net test that fails once in ten runs with "timed out waiting for ..." is an ordering bug until shown otherwise
  (2026-11-14, HISTORY 11a-2 "A race in the load lobby"). To prove a suspected gap, put a `Thread.Sleep(40)` in it:
  the failure becomes certain, and with the fixed order and the same sleep the test passes. Rule for `Rts.Net`
  sessions: queue the message the host needs **before** publishing the state that other threads act on (a client
  that shows "save present" must already have told the host), because requests such as Ready take no lock.
- (12a-1) Reconnect / late join: `Rts.Bench -- mp 3 900 256 1 0 rejoin=300` (the last client's connection dies at 300,
  it rejoins 50 ticks later, catches up, gets its army back; both replays are re-simulated) and `mp 3 600 256 0 0 late=1`;
  the playing peers are throttled 3 ms/tick so a joiner can catch up. By hand with two windows: run the built client
  directly (`dotnet src/Rts.Client/bin/Debug/net10.0/Rts.Client.dll ...`; `tools/agents/dn.sh` would run them one after
  the other): host `--host 47700 --players 2 --autostart`, ~10 s later `--join 127.0.0.1:47700 --name Late --autostart`
  (observer; the name of a dropped player rejoins as that player). Closing the host shows the client's "Connection lost".
  In tests, `ClientSession.CutConnection()` / `HostSession.CutConnection(pid)` simulate a dead connection, and a test of
  the old immediate Defeat sets `host.GraceSeconds = 0`.

## Perf check (before finishing a branch)

`python3 -I tools/test/perf.py --base main` (A5, ~4 min; `--client` adds the client scene, `--loads units2000` one
load; `docs/perf/README.md` = the loads, the CSV and the flag rule). It builds Release (the branch and a `git archive`
copy of main in `<tmp>/rts-perf`), copies both builds into that folder (same filesystem: see step 4 below), runs the
three standard loads `units2000`, `armies8`, `ai8` interleaved base / branch (ABBA, `--runs 3`), takes the median per
stage (`stages avg/p50/p95 ms:` of the bench) plus KB / tick from one `BENCH_ALLOC=1` run, and prints a short table
with the **flagged stages first**: a stage is flagged when its median tick cost (p50) is more than 10 % slower **and**
more than a floor (0.05 ms) slower **and** its reference is at least 5 % of the reference tick (small stages swing +60-110 % with
no change; the tick, which stays flaggable, catches what they add up to) (the mean of a short load is too noisy; an old base without p50 = means). Exit 0 = nothing flagged, 1 = flagged (explain or fix it; the budget is 10 %), 2 = could not
measure; the last line is `PERF: ...`. `--base last` uses the commit of the newest row of `docs/perf/history.csv` as the
base (the nightly form: drift-proof, "since the last recorded merge"). Without `--base` it compares with the median of the
last 3 rows of that file (the orchestrator records a row per load after every merge: `perf.py --record --plot`), measured
at another time, so it only compares shares of the tick (the machine drifts between sessions) and is a fallback; use `--base`.

The machine is noisy when other agents run builds, tests or benchmarks, so `perf.py` measures the cores used by other
processes before (waits up to `--wait 60` s for them to drop under `--max-busy 1.5`, then exits 2 "machine busy") and
during every run (a noisy run is repeated twice, then kept and reported; `--record` refuses noisy results). Idle,
the desktop uses ~0.1-0.3 cores. `--force` measures anyway (functional checks only).

**The state of the machine stands beside every number** (owner, 2026-12-23: the profile may differ from one day to another): before and after a measurement of time read the power profile
(`powerprofilesctl get`: `power-saver`, `balanced`, `performance`) and the source (`/sys/class/power_supply/ACAD/online`, 1 = mains). Two numbers are compared only when both have the same state, above all
when they come from different days; the plan's targets and reference numbers are for mains with `performance`. A run on battery, or during which the state changed, is taken again. A number
without its state is of unknown state (the rows of `docs/perf/history.csv` before R3). The tools say it (R3): the summary of `--perf-log` has the lines `power:` (start of the run, and
the end when it changed) and `main thread's core MHz: ... | cpu temperature C: ...`; `perf.py` prints it in its header, measures nothing on battery without `--force` (exit 2), keeps it in the column
`power` and says NOT COMPARED for history rows of another or of unknown state; `client_log.py` refuses two runs of different states. A system without these files or without the program: `n/a`.
**The same state is not enough** (VK1): this laptop's processor falls from about 3.3 to 1.4 GHz at 84-90 degrees, and some minutes later the card halves its speed, with profile and mains
unchanged. Write the clock of the core that draws (`scaling_cur_freq`) and the temperature too, alternate the two builds (A B B A) and compare only runs of the same clock and the same interval.

Fallback by hand (what `perf.py` automates; e.g. to time a load it does not run):
1. Build a main copy outside your worktree, e.g. `git worktree add --detach <scratch>/mainbench main`, then
   `dotnet build -c Release tools/Rts.Bench` in both trees.
2. Alternate 3–4 times, from each tree's root: `dotnet tools/Rts.Bench/bin/Release/net10.0/Rts.Bench.dll 2000 300`
   and compare the `tick ms` lines.
3. The budget is a regression of at most 10%. Remove the extra worktree afterwards (`git worktree remove`).
4. Run both builds from the same filesystem: the repo volume is FUSE (`fuseblk`) and the scratchpad is tmpfs, and
   that alone made an unchanged sim look ~10% slower in (8b-2). Copy your branch's `bin/Release/net10.0` into a
   folder inside the main copy (it finds `data/` by walking up) and run both from there.

## Profiling

- Sim: `Rts.Bench` prints per-stage avg/max ms, KB allocated per tick, the first tick and the worst tick (overall
  and after tick 20) with their stage breakdown. `BENCH_ALLOC=1` adds allocations per stage (slower, use it to find
  allocations, not for timings); `BENCH_WARMUP=1` runs `SimWarmup` first (as the client does); 5th argument =
  armies (`... 700 400 0 1024 8`: 8 blobs on a 1024 map). `ai` matches print the same stage lines.
- Client: `--screenshot` runs print `perf:` (frame/CPU ms), `stages ms:` (CPU per frame stage, avg/max) and `gpu ms:`
  (GPU timer queries); `--perf-log` prints the same once per second while playing, plus (10b-2) the stages that
  allocate >= 1 KB/frame on the main thread (e.g. `hud:unitpanel=181.2KB`: find per-frame garbage by stage). Frames are vsync-capped at 60:
  compare CPU and GPU ms, not FPS (or add `--novsync`).
- Big client scene (5k units, 8 players, 1024): `--map 1024 --players 8 --nosound --nofog --exec "spawn tank 1200 me
  at 460,470; spawn tank 1200 enemy at 540,550; spawn tank 1200 enemy at 460,550; spawn tank 1200 me at 540,470"
  --frames 900 --size 960x540 --camera 500,510,110` (close) or `--camera 500,510,700` (whole battle, strategic zoom).
- Tick spikes that hit stages which are normally ~0 (Construction, Economy, Factory at 1–7 ms in the same tick) are
  JIT tiering, not GC: try `DOTNET_TieredCompilation=0` to confirm. Hence `TieredCompilationQuickJitForLoops=false`
  in the client and bench csproj (ARCHITECTURE "Performance & scale").
- `dotnet build` may die with `Internal CLR error (0x80131506)` once in a while: just run it again. After such a
  failure never run tests with `--no-build`: they run the stale binaries and fail in bulk (8a merge, 2026-11-11:
  414 of 522 "failed"). That day the machine had 1.4 GB of RAM free and 9 of 11 GB of swap used; the next build
  passed in the same state, so low memory is not shown to be the cause. When it repeats on every build (U5 agent 3, 2026-12-09:
  every build died until then), `dotnet build-server shutdown` clears it.
- Never `pkill -f <pattern>` from an agent's Bash tool: the pattern also matches the tool's own shell command line and
  kills it (exit 144; U5, 2026-12-09). Kill by PID (`pgrep -af` first).

## Reference numbers

Measured at merge time (details in [HISTORY.md](HISTORY.md)). Machine: AMD Ryzen 7 8840U (16 threads), Radeon 780M
integrated GPU.

| What | Number | When |
|---|---|---|
| Sim, 6k units | ≈ 1.7 ms/tick (movement only) → ≈ 3 ms/tick with combat | wave 0–1 |
| Pathfinding, 1024 map, 6k units | ≈ 2.5 ms/tick; first navigation build ≈ 180 ms | wave 1 |
| Client, 6k units | 170–360 FPS uncapped | wave 1 |
| `Rts.Bench 3000 300` | avg ≈ 3.7–4.5 ms/tick | wave 3 |
| `Rts.Bench 2000 300` | avg ≈ 4.1–4.4 ms/tick (4.36 after the 4f merge) | wave 4 |
| Skirmish AI | 0.02–0.03 ms/tick per AI (worst ≈ 0.06); one-off 50–110 ms on the first think (JIT) | wave 4 |
| Save, 512 map, 4 AIs, 25 min, 6641 units | file 1.8 MB (raw 29.5 MB); capture 86 ms on the sim thread; encode 99 ms in the background; load 0.3 s | wave 4 |
| Replay of that game | 165 KB; headless verify 1493 ticks/s; recording 0.009 ms/tick | wave 4 |
| 96 AI games of 30 min (256 maps) | ≈ 60 s wall with `tools/ai-lab` (wave 4); `aimatrix quick` (8 games, 45 min cap) 17 s, `aimatrix nvn` (96 games, 45 min cap) 80 s on 16 threads (after E8: 78/96 finished, AI p95 0.09 ms/tick) | wave 4, A8 |
| 96 AI games of 45 min with T2/T3 (256 maps, 15 parallel) | ≈ 8–12 min wall (192-game HvN ≈ 8 min when many end early); a whole `duelmatrix` 5 masses x 4 seeds ≈ 9 s | wave 5k |
| `Rts.Bench 2000 300` | avg 1.7–2.0 ms/tick, p95 2.4–2.9, max ≈ 10 (main before 5m, same runs: 3.5–4.5 / 5.8–9.2 / 25) | wave 5m |
| `Rts.Bench 700 400 0 1024 8` (8 armies, 4.6k units) | avg 2.4, p95 4.5–4.9, intel 0.33 (before: 3.9–4.6 / 10.6–12.3 / 1.1–1.35); with warm-up avg 2.0, p95 3.8, max 8.5, first tick 15 ms (before ≈ 210) | wave 5m |
| `ai 40 1024 42 hard 0 8 plains` (8 AIs, 40 min) | avg 0.96, p95 2.21, max 12.1 (one AI think), 10 KB/tick (before: 1.64 / 3.68 / 217 / ≈ 125 KB) | wave 5m |
| Client, 4.8k units in battle, 1024, 960×540 | close: CPU 1.6 ms, GPU 4.2 ms (before CPU 3.2); whole map: CPU 2.2 ms, GPU 2.8 ms (before 2.8 / 8.2: terrain 7.4 → 2.0 with chunk LOD) | wave 5m |
| Client, 4.8k tanks (scratch `perf.sh` scene: `--map 1024 --players 8 --nofog`, 4×`spawn tank 1200`, `--camera 500,510,D`), 960×540, Debug, main → 9b-2 | GPU / CPU ms: cam 110 4.39 → 3.47 / 4.77 → 5.08 (units GPU 1.74 → 1.11); cam 200 6.26 → 4.31 / 6.69 → 7.15 (Release CPU 4.37 → 4.22; units 2.13 → 0.85, 4794 LOD units = 393k tris instead of ~1.42M); cam 700 3.13 → 3.10 / 4.35 → 4.23 (terrain 2.13 → 2.10). Terrain shadow bake 1025²: ~30 ms Release | 9b-2 |
| Map transfer, loopback, unthrottled (`MapTransferTests.BigMapTransfersInLoopback`) | 884 KB 1024/8p map: join + download + verify + store ≈ 120 ms | 8b-3 |
| Client frame pipeline (V1), Big client scene 1920×1080 `--novsync --perf-log`, Release; "before" = main without post-fx (window MSAA 4x, its resolve at swap not timed) | frame / GPU ms, cam 110: 4.99 / 4.01 → High 6.51 / 5.51 (post 1.1: resolve 0.53, composite 0.34, bloom 0.25) → Medium scale 0.67 3.68 / –; cam 700: 5.55 / 4.54 → High 6.36 / 5.45 (post 1.0); `--demo`: 2.68 / 1.91 → High 3.79 / 2.99 (post 0.58–0.94 between runs) → Medium 0.67 2.05 / 1.24 (post 0.41); Low = `--postfx off` = the before path | V1
| Terrain strata (V2), Big client scene 1920×1080 `--novsync --perf-log`, Release, High preset; A/B in the same build `--strata off` (= the pre-strata shader, Low's path) vs on, runs interleaved (shared machine) | GPU `terrain:chunks` / gpu total ms: cam 110 off 3.41 / 6.98, 3.14 / 6.34 → on 2.25 / 5.51, 2.27 / 5.54; cam 700 off 4.77 / 6.35, 5.06 / 6.64 → on 2.66 / 4.77, 1.91 / 3.42; `--demo` off 2.32 / 3.21 → on 1.81 / 2.69 (316 fps). Build (printed `terrain strata:`): 256 map 233 ms, 1024 map 382 ms (textures 165 + weights / macro / far bake 206) | the texture fetches of the strata cost less than the old per-pixel fBm; far away one fetch of the baked colour |
| Unit materials (V3), Big client scene 1920×1080 `--novsync --perf-log`, Release, High preset; A/B in the same build `--materials off` (= Low's unit path) vs on, runs interleaved; main before V3 (step 1): `units` 2.61–2.88 (cam 110), 2.10–2.27 (cam 200) | GPU `units` / gpu total ms: cam 110 off 2.08 / 5.58, 1.93 / 5.34 → on 3.72 / 7.21, 3.53 / 6.99 (units + shadows 3.8–4.0: over the track's indicative 3.0, frame well inside 13); cam 200 off 1.33 / 5.10, 1.34 / 5.16 → on 1.73 / 5.75, 1.71 / 5.69; `--demo` off 0.07 / 2.42 → on 0.14 / 2.51–2.56. Model build (`--gallery --perf-log`, 349 models): off 389 ms → on 666 ms (baked AO: raster 43 + ray march 254 ms = 0.85 ms per model; Debug 2.45) | V3 |
| `Rts.Bench 2000 300` before / after (M1 economy rules), 3 pairs back to back, Release | tick avg ms main 2.03 / 2.08 / 2.08 → M1 2.06 / 1.87 / 2.11, hash 8D1F3FF9B803937D both; reference values unchanged (ai 30 256 42 = 61AE673CA9D40932, GoldenStateHash 0x30904554394B084B: the reference games use no M1 rule) | wave 14 (M1) |
| `Rts.Bench 2000 300` before / after (M3 wrecks and volatile deaths), 2 pairs back to back with `BENCH_ALLOC=1 BENCH_WARMUP=1`, Release | tick avg ms main 2.36 / 2.07 → M3 2.05 / 1.98; Projectiles stage 0.26 / 0.24 → 0.36 / 0.25 ms, its allocations 0.3 → 0.3 KB/tick; hash 8D1F3FF9B803937D → C10EAB4A3178289A; re-baselined: ai 30 256 42 = "after 16:01" 61AE673CA9D40932 → "after 14:40" C66744913CE66DA0, GoldenStateHash 0x30904554394B084B → 0xD644503640BAC645 (with every M3 rule switched off the old values come back) | wave 14 (M3) |
| `Rts.Bench 2000 300` before / after (M4 weapon rules), 3 pairs back to back with `BENCH_ALLOC=1 BENCH_WARMUP=1`, Release (main built from `git archive main`) | tick avg ms main 2.39 / 2.44 / 2.48 → M4 2.38 / 2.41 / 2.53; Targeting 0.12-0.18 → 0.12-0.18, Weapons 0.06-0.07 → 0.07, Projectiles 0.30-0.37 → 0.30-0.42 ms; allocations unchanged (Targeting 0.1, Weapons 0.4, Projectiles 0.3 KB/tick); hash C10EAB4A3178289A unchanged (no area / priority / arc / DoT / fuel weapon in its armies); re-baselined: ai 30 256 42 = "after 14:40" C66744913CE66DA0 → "after 19:04" CD52065C4911E8AF, GoldenStateHash 0xD644503640BAC645 → 0x89B7DAE12F5392C8 (with the code in and the data of main the old values come back) | wave 15 (M4) |
| Unit parts and animation (V5), Big client scene (4800 T1 tanks) 1920×1080 `--novsync --perf-log`, Release, High preset; A/B in the same build `--anim off` (= Low) vs on, two interleaved passes (M1 benches running beside) | cam 110: unit draw calls 2 → 7 (near tanks: body, turret, barrel, 2 treads + the far meshes), CPU `units:gather` off 1.02 / 1.71 → on 1.89 / 1.86 ms, GPU `units` off 3.36 / 3.68 → on 3.62 / 3.65, `units:shadow` 0.27–0.29 both, gpu total 6.73 / 7.18 → 7.08 / 7.15; cam 200 (no unit within 110 u): unchanged (calls 4, gather 2.02–2.03, `units` 1.85–1.88) | V5 |
| `Rts.Bench -- scale N 8 2000` (E1; Plains, 8 armies × 2,000 units, 300 ticks; N = 1024 / 2048 / 4096; full table: track E "Scale against the original") | sim walked 82 / 208 / 709 MB, save raw 57 / 136 / 453 MB, file 4.4 / 11 / 36 MB; tick avg 4.5 / 5.0 / 8.5 ms (p95 7.0 / 7.3 / 12.9); snapshot 1.06 / 3.2 / 11.9 MB per tick, write 1.0 / 2.6 / 9.0 ms; generator 0.21 / 0.65 / 1.8 s; first save encode 0.5 / 3.7 / 27 s (later 82 / 220 / 653 ms); probe peak RSS 0.85 / 2.9 / 5.3 GB | E1 |
| `Rts.Bench -- scale N` (E2 nav data; Plains, 8 armies × 600 units, 300 ticks; N = 1024 / 2048 / 4096), before E2 → after | nav total (grids, graphs, change log, goal fields) 23 / 90 / 353 → 15.2 / 56.0 / 202.4 MB with 14 graphs built at setup (before: lazy); one graph 3.57 → ~0.4 B/cell; save file 3.20 / 9.83 / 34.6 → 2.83 / 8.59 / 31.50 MB (raw 2048 132 → 57.5 MB); EnsureGrids 48 / 185 / 705 (grids only) → 75 / 199 / 628 ms (grids + every setup graph); load incl. nav rebuild 412 / 771 / 1512 ms; `savebench 8 256 2` / `8 1024 2` file 944 / 4274 → 755 / 3124 KB (−20 % / −27 %; the replay file 210 / 624 → 170 / 405 KB), raw state 24.4 / 57.8 → 22.6 / 28.1 MB: the rest of a save is terrain, units and other systems, so −50 % is not reachable by nav alone |
| `Rts.Bench 2000 300` before / after (M2 economy priorities), 3 pairs back to back with `BENCH_ALLOC=1 BENCH_WARMUP=1`, Release (main built from `git archive main`) | tick avg ms main 2.69 / 2.10 / 2.30 → M2 2.26 / 2.23 / 2.20; Economy 0.06-0.07 → 0.05-0.07 ms; allocations 9.3 → 9.3 KB/tick (Economy 0.1 → 0.1); snapshot write (army 0, with the breakdown) 0.48-0.50 → 0.46-0.57 ms; hash C10EAB4A3178289A both |
| Art direction (V13), 1920×1080 `--novsync --perf-log`, Release, saved preset; main built from `git archive main` vs the branch, 2 pairs back to back; shot list `--shotlist` (30 shots, ~2 min) | GPU total ms: `--demo` 3.01 / 3.00 → 3.03 / 3.01 (pass 2: 3.00 / 3.00 → 3.02 / 3.01); `--scene naval` 6.54 / 6.55 → 6.66 / 6.57 (no new pass: the palette is baked into vertex colours, the grades are LUT values); shot list densest `naval_fight` close 8.92 ms, every shot 2.9–8.9 ms (budget 13) | V13 |
| `Rts.Bench 2000 300` before / after (U3 structures at FAF 3810), Release, main's blueprints then ours | total 2.4 s main / 1.8 s U3 (noise: the bench armies hold no structure); hash C10EAB4A3178289A unchanged; re-baselined: ai 30 256 42 = "after 19:05" 174D7B99374A87B7 → "after 17:14" 41B477ED7B90694F, GoldenStateHash 0x89B7DAE12F5392C8 → 0x1699CEDB9C2144A7 (structure numbers of groups 2-5: defences, strategic, shields / intel, economy / factories) | wave 15 (U3) |

## Voice announcer: change a line or the voice (11b-1)

- Wording: edit `text.it` of the line in `data/audio/voice/lines.json` (priority / cooldown / maxWait too; never rename an
  id: the code uses them, `VoiceIds`), then `python3 -I tools/voice/generate.py` (all lines, ~10 s) or
  `... --only mass_low,energy_low`. It prints duration, RMS, peak and size per file and fails on a bad one;
  `--check` only prints. Listen: `dotnet run --project src/Rts.Client -- --voice-test [--voice-only id,id]`.
- Voice: the block at the top of `tools/voice/generate.py`: `ESPEAK_VOICE` (`it+m3`; variants m1..m7, f1..f5, klatt..),
  speed, pitch, word gap, and the ffmpeg `FILTER` (trim, band-pass, compressor, echo, loudnorm). Regenerate all, listen,
  commit the `.wav` files. The output format (22050 Hz mono 16-bit) must stay equal to `VoiceLineTable.SampleRate`
  (`VoiceTests` checks it, plus 0.6–4 s, not silent, no clipping, total < 2.5 MB).
- A new line: add it to `lines.json` and to `VoiceIds` (+ `All`), raise it with `Say(VoiceIds.X)` in
  `Audio/GameAudio.Voice.cs`, generate. A new language: add it to `languages` and `text.<lang>` of every line, an
  `ESPEAK_VOICE` entry, generate (the game still speaks `VoiceLineTable.DefaultLanguage`; a language setting is a later item).
- Needs `espeak` and `ffmpeg` only when generating (both on this machine); the game reads the files.

## Adding a sandbox group (12c-1)

- Add an object to `Groups` in `data/sandbox/groups.json` (format: architecture/sandbox.md "Sandbox groups"): a unique
  `Id` (the console name, `group <id>`), `Name`, `Section` (an existing one, or a new one: it shows as a chip and a list
  header, in the order of first appearance), `Description` (the hover text), `Entries`.
- Entries: prefer `"Role"` (`FactionRoles` in `src/Rts.Sim/Data/FactionDb.cs`, defined per faction in
  `data/factions/*.json`) so the group works for every faction; `"Unit"` (an exact blueprint id) only for a one-faction
  group, and then set `"Faction"` on the group. `Row` 0 = front line; mobile units of the same row stand side by side.
  Structures: `"Packed": true` for economy blocks (touching = adjacency), no mass extractors (they need deposits).
- Check: `dotnet test tests/Rts.Client.Tests --filter FullyQualifiedName~SandboxGroup` (`SandboxGroupSpawnTests` places
  every group for every faction it is offered to and asserts all its units exist), then look at it:
  `dotnet run --project src/Rts.Client -- --exec "group <id> me at 128,128 mirror; wait 40" --nofog --screenshot
  screenshots/g.png --frames 80` (the mirror is under fog without `--nofog`).

## Making a unit model (owner session 2026-12-12)

How a procedural unit model is made, in one place (code: `src/Rts.Client/Rendering/MeshBuilder*.cs`,
`UnitModels*.cs`; contracts: architecture/rendering.md). Worked examples: `UnitModels.Nitrous.cs` (from the owner's
technical drawings: a hull and a turret in metres, plain faces), `Tank` / `TankTurret` in `UnitModels.cs` (a small
proportional model), `UnitModels.Fatboy.cs` (an imported STL mesh).

1. **Where.** A new partial file `UnitModels.<Name>.cs` with a builder, e.g.
   `private static MeshBuilder <Name>(MeshBuilder b, List<Vector3> pivots, float w, float h, float l)` (the body into
   `b`; returns the turret builder, or null / void without one), and one `case "<shape>":` line in `UnitModels.Build`
   (a shared file: additive). A blueprint picks it by `Visual.Shape`; `Visual.Size` (w, h, l) is the box it is built
   to. To see a shape before any blueprint uses it: `--model-swap BP=SHAPE` (client only, `UnitModels.Swap.cs`) draws
   blueprint BP with that shape everywhere (game, sandbox, studio), no balance or roster change.
2. **Frame and scale.** Forward +z, up +y, origin on the ground at the footprint centre, world units (1 ≈ 1 SupCom
   ogrid). Either proportional numbers (`0.4f * w`, like `Tank`: the model stretches with Visual.Size), or a
   drawing's own units (metres) under `b.Transform = Matrix4x4.CreateScale(s) * keep` with `s = min(w / W, l / L)`
   (uniform: round parts stay round), restoring `Transform` afterwards. `Transform` reaches every primitive but not
   the pivots and amounts given to `Part` (pass them transformed). One mesh holds at most 65,535 vertices (16-bit
   indices; a detailed hull is a few thousand).
3. **Primitives** (`MeshBuilder.cs`). Each call is one convex solid (or one star-shaped round its centroid: faces are
   turned outward from it), so a concave shape is several parts. `Box` / `BoxMinMax` (plates, blocks); `BevelBox`
   (long edges along z chamfered, octagonal ends: housings, pods); `Frustum` (a vertical tapered block, optional
   chamfer: structure bases); `Cylinder(from, axis, length, r0, r1, sides, ...)` (barrels, wheels, rings, cones; 6-8
   sides for small parts, 16-24 for big rings); `Sphere`; `Slab` (an x/z polygon extruded up) and `SideSlab` (a z/y
   profile extruded across x: track sides); `Loft(profile, stations, axis, ...)` with `Station(pos, sx, sy, ox, oy)`
   and the profiles `Rect`, `Chamfered`, `NGon` (a section scaled and moved along an axis: hulls, fuselages);
   `LoftRings(rings, bandColours, cap)` (rings of 3D points, all with the same count, each convex: the most general
   solid, a band between points i and i + 1 of its own colour; the Nitrous hull and turret are made of these);
   `Triangle` + `StlMesh` (an imported mesh). Every primitive takes an optional `xf` matrix (a tilted barrel:
   `PitchUp(a) * T(x, y, z)`). Parts may overlap (the intersections are hidden), but two faces in the same plane
   flicker (z-fighting): start one part inside the other or offset it a few centimetres.
4. **Colours are materials.** The alpha of a vertex colour is its material tag; use the palette of `UnitModels.cs`,
   not new colours: `Hull`, `HullLight`, `HullDark`, `Dark`, `Black` (metal), `Team`, `TeamDim` (the army colour),
   `GlowY/C/G/R/O` (lights), `Glass`, `TrackLinks` (treads). The faction look keys on it (`UnitMaterials.Tone`: UEF
   navy-grey with white panels from `HullLight`, Cybran gunmetal; Cybran style = faction cybran or a shape starting
   `cy_`). Value hierarchy: tops light, sides `Hull`, undersides and recesses `HullDark` / `Dark`; the team colour on
   a few big faces seen from above; glows only where they mean something (sensors, engines, lights). With unit
   materials on (Medium+) every face gets an automatic detail layer (panels, plates, louvres, grain:
   `UnitMaterials.For`) and baked AO, so never model rivets or panel lines. `b.Plain = true` (on the turret builder
   too) keeps smooth painted faces: AO and tone stay, the detail layers go (the Nitrous, the owner's choice).
   Hand skins `b.MapSkin(colour, Skin.Of(layer, tile))` set a layer per colour (the Fatboy).
5. **Turrets and moving parts.** A turret is a second builder built round its own origin (the turning axis); add its
   pivot (model space) to `pivots`, one per weapon: it is drawn once per pivot and turned by that weapon's yaw.
   `TurretMode.Spin` + a speed for dishes and rotors that always turn. V5 parts: `b.Part(name, v0, channel, pivot,
   amount)` marks the faces added since `v0` (`VertexCount` before them): `barrel<n>` Pitch with a recoil amount on
   the turret, `rotor<n>` Spin, legs through `MarkLeg`. Names are a contract (rendering.md "Contracts of this area");
   the shared builders already mark theirs (`TankTurret`, `MechLegs`, `Tracks`, `Rotor`, `FamilyPart`): reuse them.
6. **What comes free.** LOD meshes (`UnitRenderer.Lod.cs`), wrecks (the same model), build holograms, shadows, AO,
   the faction tone, damage smoke and burn marks. A gun reaching past the footprint needs a bigger cull radius
   (`radius` in `UnitModels.Build` / `FinishModel`, e.g. `NitrousRadius`) or the model vanishes at the screen edge.
7. **Look at it.** `dotnet run --project src/Rts.Client -- --scene studio:<bp id> [--model-swap <bp id>=<shape>]
   [--studio-views yaw:pitch:dist,...] --screenshot screenshots/<name>.png` writes `<name>_1..N.png` and
   `<name>_sheet.png` (yaw 0 = the front, 90 = the left side, pitch 88 = from above, dist in world units; Read the
   sheet). Judge it first at gameplay distance, then up close: big shapes and the value hierarchy read, small
   details do not (LESSONS "Un modello pieno di dettagli che da lontano è un mattone grigio"). Agree the art
   direction with the owner before modelling much.
8. **Test it.** An upload-free function that returns the builders or their numbers (`MeshBuilder` needs no GPU until
   `Upload`: `NitrousBuilders` / `NitrousMeshStats`, `FatboyMeshStats`) and a test in `tests/Rts.Client.Tests`
   (dimensions, symmetry, ground contact, vertex budget, part names); then `python3 -I tools/arch/arch.py sync` for
   the new file and a few lines in rendering.md.
9. **Hitboxes** (owner session 2026-12-16). The boxes shots hit come from the model: after a new or changed model
   run `dotnet run --project src/Rts.Client -- --export-hitboxes` (rewrites `data/hitboxes.json`, ~4 s;
   `HitboxFitTests.HitboxFileMatchesTheModels` fails until you do) and look at them with
   `--scene studio:<bp id> --hitboxes`. Tag the barrels as parts with `RigChannel.Pitch` / `Recoil`, or they count
   as hull. A new file changes the game: re-baseline (`rebless.py`, the golden hash) like any sim change.

## Architecture docs gate

The architecture docs (`docs/ARCHITECTURE.md` = the map, `docs/architecture/<area>.md` = one file per area) are kept
true by `tools/arch/arch.py` (Python standard library only, no build). Why and the rules: ARCHITECTURE "Keeping these
docs true".
- Commands (`python3 -I tools/arch/arch.py ...`):
  - `check`: the checks on the working tree (~0.7 s). `ArchitectureDocsTests` runs it in each of the three test
    projects (`tests/Shared/ArchitectureDocsTests.cs`, linked from every test csproj), so the usual way to find out is
    a red test that lists the problems.
  - `sync`: rewrites the generated files: `docs/architecture/index/<area>.txt` (each source file of the area, its
    top-level types, an enum with its values, the first sentence of its doc comment) and the project list in the map.
    Run it after adding, removing or renaming a source file, a type or an enum value, and commit the result. At a
    merge conflict in an index file, don't merge it by hand: run `sync`.
  - `where <file>`: a file's area and the docs that name it, i.e. which doc to update.
  - `review [base] [head]`: a branch against its docs (default `main HEAD`), the table the review agent reads before a
    merge; exit 1 = an area changed with neither a doc change nor an `Arch:` line.
  - `install`: `git config core.hooksPath tools/git-hooks` (the project's SessionStart hook runs it too).
- Enforcement, three layers:
  1. git `commit-msg` hook (`tools/git-hooks/commit-msg` → `arch.py hook commit-msg`): refuses a **merge** into main that brings changes of `.cs`
     files under `src/` or `tools/Rts.Bench/` unless, per area, an architecture doc that describes them (the area file, or any doc that names the
     file) changed in the branch, or a commit message of the branch or of the merge has a line `Arch: <area>[, <area>] - <reason>` with a reason
     of 15+ characters. Whitespace-only or blank-line doc edits don't count. An ordinary commit only gets a reminder on stderr (owner,
     2026-12-22; before: refused); one whose message starts with `WIP` not even that. On main a commit with code also runs `check`. Taking main
     into a branch is not checked again.
  2. Claude Code `PreToolUse` hook on Bash (`.claude/settings.json`, a local file: `.claude/` is not in git;
     `arch.py hook pretool`): refuses git commands with `--no-verify` or `commit -n`, `-c core.hooksPath=...`, and
     changes of `core.hooksPath` (reading it with `--get` is fine). It sees the whole command text, so even an `echo`
     that contains `git commit --no-verify` is refused: put such text in a file.
  3. `check` in every test suite, and so in `merge-check.sh`.
- `core.hooksPath` is relative (`tools/git-hooks`): in a worktree git runs that worktree's hook, with that worktree's
  `arch.py`. A worktree made from a main older than 2026-11-15 has no hook until its `git merge main` (AGENT_RULES
  "FIRST STEP").
- False alarms of `check`:
  - a word in `code style` that is not code (a math term, a field of a file format): add it to
    `docs/architecture/index/not-code.txt`. Never put a renamed or removed identifier there: fix the text;
  - a cited path that does not resolve: write it as `Folder/File.cs`, the bare file name, or `Folder/Type.Member`.
- What the tool cannot judge: whether an `Arch:` reason is true, or whether a doc edit really describes the change.
  The review agent of the merge does (WORKFLOW "Lifecycle of a wave" step 6).
- The identifier check looks a name up as a word anywhere in `src/`, `tools/`, `tests/` (.cs), `data/` (.json) and
  the project files, so a name that is gone from the sim but still used by a test is not caught.

## Texture library and detail atlas (owner session 2026-11-17, Fatboy art)

Unit surfaces get their detail from images: a GL texture array of "detail layers" sampled with planar UVs (renderer side:
architecture/rendering.md). The images come from a CC0 library outside git and from original generators.
- `python3 -I tools/art/fetch_library.py [meta] [thumbs] [full]` (the only network tool): metadata of all ambientCG and
  Poly Haven materials, 256 px thumbnails + flat previews of the ~540 candidates (keyword filter, or the ids of
  `tools/art/library_catalog.csv`), 1K maps of the finalists in `tools/art/shortlist.json` (~1 GB at most).
  Library: `/run/media/marco/docs2RTS/art-library/` = `meta/`, `thumbs/`, `flat/`, `raw/<source>/<id>/` (untrusted
  downloads: opened only as images), `sheets/<class>.png` (contact sheets), `catalog.csv`.
- `python3 -I tools/art/classify_library.py`: tags + image metrics (contrast, saturation, edge share, axis alignment,
  2/4/6-fold orientation harmonics, spectral peak) -> class, contact sheets, catalog (copy committed as
  `tools/art/library_catalog.csv`: id, source, url, licence, class, tags, metrics, shortlisted, note).
- `tools/art/texgen.py`: seamless helpers (periodic blur, spectral noise, normal -> height Poisson solve, cross-fade
  tiling, seam score) and original seeded generators: panels, hexes, louvres, tread, circuit, hazard, glyphs (stroke
  numerals of our own), tracks, brushed, grime; (V3) angular plates (Cybran), ribbed pipes, heavy plates (UEF): layers
  16-18 `angular_plates`, `ribbed`, `heavy_plates`, used by the automatic skins (architecture/rendering.md).
- `python3 -I tools/art/build_detail_atlas.py [--only a,b]` (offline, deterministic) reads `tools/art/detail_manifest.json`
  and writes `data/textures/units/detail.png` (RGBA8, layers 512x512 stacked vertically, at most 32 = the shader's `layerMode[32]`), `detail.json`
  (index, name, class, alpha, tileWorld, sources, seam) and `detail_preview.png` (R G / B A + a lit 2x2 tiling per
  layer; `--only` writes `detail_preview_partial.png` and leaves the atlas alone).
- Channels: R = albedo detail (mean 0.5, mostly 0.3-0.7; the shader multiplies the colour by ~2R), G = height (mean 0.5),
  B = cavity/AO (1 = open), A = mask by `alpha`: `wear` (bare metal), `emissive`, `decal`, `none` (A = 1).
- Swap a layer: edit its entry in the manifest (a procedural `gen` + `seed` + `params`, or a `photo` with `source`/`id`
  of a shortlisted asset, optional `crop`, `r_std`, `g_std`, `alpha_from`), run `fetch_library.py full` if the asset is
  new, rebuild, look at the preview, commit the three files. The order is the layer index the renderer uses.
  Photos are made tileable when cropped or when the seam score is > 1.6 (a printed seam ~1 = invisible).
- No diffusion model: no torch/diffusers on this machine (AMD iGPU, 14 GB RAM: too slow and too small); new patterns = a generator.

## Tools

| Tool | What for |
|---|---|
| `tools/arch/arch.py` | Architecture docs gate: checks, generated indexes, git commit hook, branch review (section above). |
| `tools/Rts.Bench` | Headless benchmark, AI matches, replay verification, save/load timings (commands in CLAUDE.md). AI debug switches: ARCHITECTURE "Skirmish AI". |
| `tools/Rts.GpuLab`, `tools/Rts.ShaderBuild` | The Vulkan layer on its own and its shaders (COMMANDS "GPU laboratory"). Packages (VK2): `Vortice.Vulkan` 3.4.0 (binding), `Vortice.VulkanMemoryAllocator` 1.9.0 (GPU memory), `Vortice.ShaderCompiler` 1.10.0 (VK3, only in the build tool: MIT, with `Silk.NET.Shaderc.Native` 2.23.0, Apache 2.0, the compiler itself), `ppy.SDL3-CS` 2026.1217.0 (window; laboratory only), the others MIT too, with their linux-x64 and win-x64 libraries inside. System, Ubuntu: `vulkan-validationlayers` for the tests; `spirv-tools` if wanted: the build then checks each shader with `spirv-val`. The compiler is in the package. |
| `Rts.Bench -- duel` / `duelmatrix` | Unit balance: equal-mass duels of two unit types on flat ground (real sim), and role x role grids of the surviving-mass share per faction pair, ~5 s per matrix on 16 threads (`Duel.cs`; method and BEFORE grids in [AI_TUNING.md](AI_TUNING.md) "Unit balance"). |
| `Rts.Bench -- mp` | Headless lockstep self-test: host + clients over TCP loopback in one process (DEV_GUIDE "Multiplayer checks"). |
| `tools/client/doors.py` | Turns raylib's names in C# files into the client's doors, for a branch opened before VK1 or code written the old way (COMMANDS "Build, tests, gates"; architecture/platform.md). |
| `tools/agents/dn.sh` | dotnet with the per-worktree build lock (above). |
| `tools/test/check.py` | The test tiers `fast` / `merge` / `nightly`: one command, a 20-30 line summary, exit 1 on a failed line ("Tests" above). |
| `tools/agents/merge-check.sh` | Merge checks in one run, a wrapper of `check.py merge` in the checkout it lives in: `bash tools/agents/merge-check.sh <log> [client screenshot args...]` writes the merge summary to `<log>` and appends the screenshot's last lines; env `CHECK_ARGS` passes more `check.py` arguments (WORKFLOW "Lifecycle of a wave" step 6). |
| `tools/agents/agent_ctx.py` | Exact context size of sub-agents, and a background alert with per-agent thresholds (WORKFLOW "Context limits and handoffs"). |
| `tools/agents/handoffs.py` | Per purpose: attempts, CHECKPOINT hand-overs and "dead" attempts (read until the cap, no work) of agents and sub-agents (WORKFLOW "Fragmentation: does a small cap hurt the result?"). |
| `tools/ai-lab/` | Config sweeps over `Rts.Bench aimatrix` (the named AI matrices), status-line averages of its logs ([AI_TUNING.md](AI_TUNING.md)). |

## Packaging

`bash tools/package/package.sh [linux|win|all] [-o OUTDIR]` (default `linux`, OUTDIR `release/` at the repo root,
gitignored) builds a self-contained Release game: `RtsGame-<Version>-linux-x64.tar.gz` / `-win-x64.zip`, each with one
`RtsGame/` folder: `Rts.Client` (+ runtime, .pdb kept for crash line numbers), `data/`, `release.txt`, `rtsgame.png`,
`rtsgame.desktop` (template), `install-desktop.sh`, `README.txt`. No trimming / single-file / ReadyToRun: it runs
the same code as `dotnet run`. It publishes with `--artifacts-path` into a `mktemp` dir, so it never touches the
worktree's `bin/`/`obj/` (no dn.sh lock needed). Numbers (wave 7a): linux 146 s + win 86 s (first run, runtime packs
downloaded from NuGet), 36 MB tar.gz / 37 MB zip.

- **Version**: `<Version>` in `src/Rts.Client/Rts.Client.csproj`; the script passes `-p:SourceRevisionId=<git describe
  --always --dirty>`, so InformationalVersion is `0.7.0+4cee893[-dirty]` (dev builds: SourceLink's full hash).
  `AppVersion.Label` = `v0.7.0 (4cee893)` (+ ` dev` without the marker): main menu bottom-right and crash.log.
  The global property also reaches Rts.Sim, so packaged saves record `GameVersion` `1.0.0+<describe>` (header text only).
- **Release mode** = `release.txt` (one line: the label) next to the executable (`UserDirs`, `src/Rts.Sim/Persistence/
  UserDirs.cs`, applied once by Program.cs). Then saves/replays/screenshots go to `$XDG_DATA_HOME/RtsGame` (default
  `~/.local/share/RtsGame`; Windows `%APPDATA%\RtsGame`). Without it (dev, tests, Rts.Bench) they stay relative to
  the current directory. `RTS_USER_DIR=<dir>` (env) replaces that folder in both modes (handy for tests of the
  release layout). Settings are always `$XDG_CONFIG_HOME/RtsGame/settings.json` (default `~/.config`). `data/` is
  found by walking up from the executable (`DataPaths.FindDataRoot`), so the cwd doesn't matter.
- **Crash log**: unhandled exceptions (main thread try/catch in Program.cs, `AppDomain.UnhandledException`,
  unobserved tasks as non-fatal) are appended to `<user data dir>/crash.log` (`~/.local/share/RtsGame/crash.log` in
  dev runs too; trimmed to ~256 KB; time, version, OS, full stack) and still crash with the stderr trace. Bad
  command-line arguments (thrown by `ClientOptions.Parse`) are not logged. A fatal crash of an interactive run writes
  `crash.pending`; the next interactive start shows "The game crashed last time: <path>" in the main-menu footer.
  Sim-thread faults: `SimRunner` catches them (`Fault`, shown by the HUD); `GameSession.Frame` logs the first one
  (non-fatal entry "sim thread").
- **Icon**: `AppIcon` draws it procedurally (SDFs, CPU `Image`, no window): window icon after the window opens, and
  `Rts.Client --export-icon FILE.png` (alone; no window) which the script uses. The Windows exe gets it too
  (`ApplicationIcon` = an .ico wrapping the PNG, only with `all`, since the PNG comes from the linux build).
- **Screenshots (F12)**: `screenshotNNN.png` in the working directory, the first free number, with what was on the screen before
  the unit database opens (`ShotCapture.Keep`; with `--gfx gl` raylib does it, from 000 in each run and over older files); the desktop
  entry sets `Path=` to the user screenshots folder, so launcher starts put them there. `--screenshot path` is
  unchanged (relative to the cwd).
- **install-desktop.sh** (in the package): menu entry `$XDG_DATA_HOME/applications/rtsgame.desktop`, icon in
  `icons/hicolor/256x256/apps/`, desktop shortcut in `xdg-user-dir DESKTOP` (or `~/Desktop`), `gio ... trusted`;
  `--uninstall` removes them (saves kept). **Test it only with a temporary HOME**, never the owner's:
  `HOME=<scratch>/home XDG_DATA_HOME= bash <unpacked>/RtsGame/install-desktop.sh`, then `desktop-file-validate` the
  generated entry. Check a package: extract to a scratch dir, `cd` elsewhere, `HOME=<scratch> <dir>/Rts.Client --demo
  --save-at 60 --screenshot <abs>.png` → the quicksave lands in `<scratch>/.local/share/RtsGame/saves`.
- Pitfalls: the repo volume has no exec bits (`core.fileMode=false`) and `sed -i` fails there ("preserva i permessi"):
  the script stages in `$TMPDIR` and sets modes before `tar`; edit files with python or the Edit tool.
  `zip` may be missing: the script uses `python3 -m zipfile -c`.
