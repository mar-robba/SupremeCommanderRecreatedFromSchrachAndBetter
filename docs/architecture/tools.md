# Tools: Rts.Bench

`tools/Rts.Bench` is the headless console tool: benchmark, AI matches, unit duels, multiplayer self-test, replay
check, save timings, map export, mechanic coverage, fuzz runs. It references Rts.Sim and Rts.Net, never the client. Commands and their options are
in CLAUDE.md "Commands"; how to read the numbers is in [DEV_GUIDE.md](../DEV_GUIDE.md) and
[AI_TUNING.md](../AI_TUNING.md).

**Contracts of this area**
- Sim results never depend on the environment: bench-only switches (`AI_CFG`, `AI_TRACE`, `BENCH_WARMUP`, ...) are
  read here and passed in as settings (Rts.Sim reads the environment only in `UserDirs`, for the save folders).
- A mode that checks something exits with a non-zero code on failure (desync, a refused map).
- Same arguments, same output: every mode runs the real deterministic sim (duels and matches print the same numbers
  for the same seed), so a changed number means a changed sim.

Files and top-level types of this area: [index/tools.txt](index/tools.txt) (generated).

## Dispatch (`Program.cs`)
The first argument picks the mode (`replay`, `savebench`, `parbench`, `duel` / `duelmatrix`, `mapexport`, `mp`,
`ai` / `aipassive`, `coverage`, `fuzz`, `scenario`, `roster`, `scale`, (E5) `movebench`: crowd scenarios with targets,
architecture/pathing.md "Tests"); no mode = the default benchmark. Pool switches for A/B runs, read before any mode:
`PAR_SPIN` (worker spin time), `PAR_TASKS=1` (the `Parallel.For` path instead of the pool).

## Benchmark (`Program.cs`, `StageStats.cs`, `ParBench.cs`)
- Default mode `<unitsPerSide> <ticks> [threads] [mapSize] [armies]`: N units per side attack-move across the map;
  prints ms per tick, the final `StateHash` (the reference value of DEV_GUIDE "Reference numbers"), and per stage
  (`StageStats`, from `Simulation.Profile`) the avg / max cost, the line `stages avg/p50/p95 ms:` (per-stage log
  histograms with 1 % bins, allocated before the measured ticks, read by `tools/test/perf.py`), KB allocated per tick
  (`BENCH_ALLOC=1`), the first and the worst tick with their breakdown. `BENCH_WARMUP=1` runs `SimWarmup` first (JIT), `BENCH_VERBOSE=1` prints
  every slow tick.
- `parbench [threads] [calls]` (`ParBench`): the overhead of one `Par.For` call.

## Perf history (`tools/test/perf.py`, `docs/perf/`)
A Python script (stdlib only), not a bench mode: it builds Release, runs three standard bench loads (`units2000` =
`2000 300 4`, `armies8` = `700 400 4 1024 8`, `ai8` = `ai 40 1024 42 hard 4 8 plains` (4 sim threads: all 16
threads made one binary's tick p50 swing by 30 %), all with `BENCH_WARMUP=1`, plus
one `BENCH_ALLOC=1` run each for the KB / tick) and with `--client` the client demo at 1920×1080 (`--perf-log`
summary), parses the existing output lines (the bench's `stages avg/p50/p95 ms:` / `alloc KB/tick by stage:` / `AI
cost avg`, the client's final `perf:` / `stages ms:` / `gpu ms:`), and takes the median of `--runs` per metric. The
reference is a `git archive` copy of `--base` (built in `<work>/base-<sha>`, run ABBA-interleaved with the branch
from the same filesystem), `--base last` (the commit of the newest row of `docs/perf/history.csv`, the mega form) or the
median of the last 3 rows of the load in the history (fallback: drift-scaled by head / reference tick p50, so only shares
of the tick compare). Flag = the tick's and each stage's p50 (means for a base without the p50 line) more than 10 % and more
than a per-kind floor slower, a sim stage also with a reference of at least `STAGE_SHARE` (5 %) of the reference tick; exit 0 / 1 flagged / 2 cannot measure, last line `PERF: ...`. A load check
(cores used by other processes = `/proc/stat` busy minus our children's rusage) gates the start and every run; so does the power state (never on battery, no change during the runs).
`--record` appends one row per load to `history.csv` (the header is the union of the columns), `--plot` draws
`history.png` with its own PNG writer. `tools/test/test_perf.py` tests the pure parts (run by `CheckPyTests`);
`check.py mega` line `perf (A5)` calls it with `--base last`. Columns and the post-merge routine: `docs/perf/README.md`.

## AI matches and their diagnostics (`AiMatch.cs`, `AiRoster.cs`, `KillTracker.cs`, `SpendTracker.cs`)
- `ai` / `aipassive` (`AiMatch`): every army is an AI (with `aipassive` army 0 is passive); a status line per game
  minute, then the winner, duration, end-screen statistics, per-AI cost (ms per tick) and the hash. Arguments and
  game options: CLAUDE.md "Commands".
- Named arguments anywhere after `ai` (`AiMatch.StripSoakArgs`, for the soak matrix of `tools/test/check.py`):
  `map=ID` plays a map file of `data/maps` (`MapLibrary.Load`; the terrain comes from the file, the size / preset arguments
  then only fill the positions; players <= its start positions),
  `teams=1,2,1,2` = team per slot (0 = none), `--replay FILE` records the match as a replay (initial state + the
  per-tick hashes; AI commands are sim-side, so `replay FILE` re-simulates and compares). None of them changes the
  hash of a match that does not use them.
- Tuning switches (AI_TUNING): `AI_CFG` / `AI_CFG0`... / `AI_CFG_Hard`... override `AiConfig` fields for sweeps and
  head-to-head games; `AI_TRACE`, `AI_BASE`, `AI_DEPOSITS`, `AI_GROUPS`, `AI_DUMP`, `AI_OMNI`, `AI_STATUS_SECONDS`
  add traces and dumps (`AI_TRACE=1` prints the AI intent log, architecture/ai.md "Intent log"). `aimatrix` runs
  this mode over named matrices (next section).
- Diagnostics: `AiRoster` (`AI_ROSTER=1`: the most units of each blueprint each army fielded), `KillTracker` (kills
  per killer blueprint, printed at the end), `SpendTracker` (mass put into construction and upgrades by purpose, in
  the status line).

## AI matrix (`AiMatrix.cs`)
- `aimatrix <name> [--minutes M] [--seeds LIST] [--par N] [--log DIR] [--games] | --list` (A8): the named matrices of
  AI_TUNING "Standard matrices" (`AiMatrix.Matrices`: quick, nvn, hvn, hvh, evn, cvu, ffa, archipelago, 2v2; a
  `Def` = name, default seeds, cap, a `Game` list) played `--par` at a time (default: the machine's threads), each
  game in its own child process (`aimatrix --worker MINUTES SPEC`: the bench keeps per-match static state, and
  `AI_CFG*` env overrides pass through). The worker runs exactly `AiMatch.Run` with 1 sim thread (same state hash
  as the `ai` line `--games` prints) and its two hooks (`AiMatch.AfterTick` / `AtEnd`): land value per game minute
  (the lopsided metric), first T3 and first attack per AI, then one `AIMATRIX key=value ...` line (`AiMatrix.Result`:
  end tick, winners, hash, lopsided, roles built / total and the missing ones from `SimCoverage.Built` over the
  factions' role blueprints minus commanders, tier, experimentals, waves, AI stage p95 / avg ms).
- Output: a header, `--games` one line per game, then the fixed 10 lines of `AiMatrix.Summary` (the acceptance
  numbers of the AI modules A9-A13): matrix; finished per preset / by 30 min / no winner / errors; end time; win
  shares (by team, else difficulty, else faction, else seat) ± sqrt(p(1-p)/n); lopsided stalled X/Y (2 players);
  roster use; tech per AI; army per AI; a fingerprint of the games; timing (the only machine-dependent line).
  `--log DIR` keeps every game's full `ai` log (`tools/ai-lab/stats.py`, `cmp.py`, `sweep.sh` read them). Exit 1 =
  a game crashed or timed out (90 min wall).

## Mechanic coverage (`Coverage.cs`)
The bench side of [testing.md](testing.md) (counters `SimCoverage`, totals and gate `CoverageTotals`).
- `ai ... --coverage [file.json]` (`Coverage.StripFlag` / `Print`): after the match, the ~15-line table (per group
  fired / total and the keys that never fired; "never built" per faction) and, with a file, the same data as JSON.
- `coverage [standard|quick] [--require [FILE]] [--json FILE] [--threads N]` (`Coverage.Run`): plays the fixed
  matrix `Coverage.Matrix` (7 headless AI matches: the reference match, Cybran vs UEF, two archipelago games for
  navy / transports / a TML, one with high resources, a 4-army supremacy game, an annihilation game, a 1024 map;
  about a minute of wall time; `quick` = the reference match only), one line per match (winner, game time, wall,
  hash: the same as `ai` with the same arguments), then the summed table. `--require` (default
  `tools/coverage/required.txt`) exits 1 and names the required keys that never fired. Roadmap 2 A4's soak reuses
  `Coverage.Matrix` / `RunMatch`.
- Gate lists `tools/coverage/`: `required.txt` (fired in the matrix when it was filled), `scenario-only.txt` (needs
  a scripted scenario, A2), `ignored.txt` (tools and session events, not mechanics); one reason per key.
  Changing the matrix or the AI can move a key: re-run `coverage --json` and re-sort the lists (`CoverageListsTests`
  checks each key is in exactly one).

## Fuzz (`Fuzz.cs`)
The bench side of [testing.md](testing.md) "Fuzz run" and "Sim invariants".
- `fuzz <seed> <ticks> [players] [map] [threads] [mixed|plausible|invalid] [--coverage [file.json]]`: one
  `FuzzPlayer.Run` (no AI; the players may turn the cheat tools on); one line per broken check, then seed, ticks, units, commands, save / load checks,
  replay hashes, final hash and wall time. Exit 1 on a crash, a broken invariant or a save / load / replay mismatch,
  with the tick, the reason and a replay that reproduces it, written to the temp folder (`/tmp/rts-fuzz/`, never the
  machine's `replays/`). `--coverage` = the table of `Coverage` for the run.
- `fuzz replay <file.rtsreplay> [threads] [--trace UNIT[@TICK]]`: re-simulates a replay with the invariants every 50
  ticks (exit 1 = broken, desync or crash); `--trace` prints, every tick, slot UNIT's position, whether its layer may
  use the cell, its order and flags, the commands naming it, and the units near it when a new unit takes the slot
  (its factory or spawner). A replay of an older build desyncs once the sim changed: re-run `fuzz` with the seed.
- `ai ... --invariants` (`Fuzz.StripInvariants` / `Report`): the checker every 50 ticks of an AI match (army 0's fog);
  the summary line counts checks, failed checks, failed and expected names and the most stuck units. The checker is
  read-only, so the match ends with the same hash.

## Scenario (`Scenario.cs`)
`scenario <file|name|all> [threads] [--notes]` (`ScenarioBench`): runs scenario files with `ScenarioRunner`
([scenario.md](scenario.md)): one line per file (ok / FAIL, name, ticks, expectations passed / total, wall ms, hash),
each failure (`path:line: ...`), with `--notes` the lines that sent nothing, the start positions (`starts
army1=x,z ...`) and the five densest 16x16 prop cells left at the end (`props N, densest cells: x,z=n`: where a
reclaim line can go), to aim a new file's lines. `all` = the library `data/scenarios`,
then how many keys of `tools/coverage/scenario-only.txt` the library fired and which never did. Exit 1 on a parse
error, a failed expectation (also a replay desync) or, with `all`, a scenario-only key that never fired.

## Roster check (`Roster.cs`)
`roster [faction] [--only ID]` (`RosterBench`; [testing.md](testing.md) "Roster check"): one line per failing or
excepted unit (step and reason), a summary line and, without filters, the battle's line. Exit 1 on a failed battle,
an unexcepted failure or a stale exception.

## Unit duels (`Duel.cs`)
`duel <unitA> <unitB> [mass] [seed] [mapSize]`: equal mass of two unit types (blueprint id or `faction:role`) on flat
ground, just beyond the longer weapon range, attack-move at each other in the real sim (no fog, no AI).
`duelmatrix <factionA> [factionB] [masses] [seeds]`: every pair of land combat roles, one grid of mean share per mass.
Each world steps single-threaded; duels run in parallel (`DUEL_THREADS`). Use: AI_TUNING "Unit balance".

## Multiplayer self-test (`MpSelfTest.cs`, `MpSelfTest.Save.cs`, `MpSelfTest.Rejoin.cs`)
`mp`: a host and N-1 clients over real TCP on 127.0.0.1 in one process, each peer's sim on its own thread, random
commands; every peer must have the same `StateHash` every 10 ticks (exit 1 on a desync or fault). Steps: `drop` (the
last client disconnects halfway, its army goes to the AI), `obs=N` (observers), `map=` / `biome=`, `save=TICK`
(`MpSelfTest.Save.cs`: save on every peer, reload in a new load lobby where one client lacks the file, hashes after
the save tick equal the uninterrupted run's), `rejoin=TICK` and `late=N` (`MpSelfTest.Rejoin.cs`: a dropped client
rejoins, observers join the running game; their hashes and the replays must match the host's). (E12) Every run ends
with soak stats (`SoakStats`: per peer input delay range, waits for a turn, the longest, stalls ≥ 100 ms, KB/s up /
down per second of game time; an `mp soak:` summary) and `replay=FILE` writes the host's replay. Protocol and
sessions: [multiplayer.md](multiplayer.md).

## Desync diff (`DesyncDiff.cs`)
(E12) `desync <a.rtssave> <b.rtssave> [maxLines=30] [perArray=3]` loads two state dumps (the `desync_*_t<D>_*.rtssave`
files both sides write at the dump tick, or any two saves), prints both `StateHash`es, the systems whose sub-hash
differs (`StateHashParts`) and the first differing field paths (`StateDiff`: a reflection walk that skips `[NoSave]`,
bounded output, e.g. `sim.World.Units.Pos[2].X: 58.94 vs 58.79`); exit 0 identical, 1 different, 2 cannot load.

## Saves and replays (`ReplayBench.cs`)
`replay <file> [threads]` re-simulates a replay headless and checks every recorded hash (exit 0 in sync, 1 desync,
2 cannot open, also for another math version); the packaged game does the same with `--verify-replay FILE`
(`Rts.Sim/Testing/CrossOsCheck.cs`, multiplayer.md "Float determinism across machines"). `savebench ...` records an AI match (optionally with a big spawned
army), measures save / load (cold and warm), file sizes and the recording cost per tick, and writes the replay and
save so `replay` can verify them. Formats: [persistence.md](persistence.md).

## Replay corpus (`ReplayCorpusBench.cs`, `tools/test/rebless.py`)
(A6) `corpus check|record [names|all] [--dir D]` drives the golden replay corpus ([testing.md](testing.md) "Replay
corpus"; default folder `tests/Rts.Sim.Tests/Fixtures/replays`): `check` re-simulates each entry and prints one row
(entry, group, moved, game s, KB, re-sim ms) plus, per moved entry, the first differing tick, the systems whose
sub-hash moved and the named facts old -> new (exit 1 = something moved or needs a rebless); `record` plays each
entry's scenario again and rewrites its `.corpus` / `.facts.txt` (byte-stable when nothing moved).
`python3 -I tools/test/rebless.py [--check] [--only NAME[,NAME]] [--no-build]` builds the bench (Release), runs
`check` (the table), then without `--check` runs `record` and lists the rewritten files with `git status`: a module
that moves the reference values commits them in its re-baseline commit and names the moved entries in its report.
Proof (2026-12-08): `uef_t1_tank` Damage 24 -> 30 in a scratch copy moved only `tank_skirmish` (first differing
hash at tick 150).

## Scale probe (`ScaleProbe.cs`)
`scale <mapSize> [players=8] [unitsPerArmy=600] [ticks=300] [threads] [seed=42]` (E1) prints what one game of a map
size costs, as markdown tables (track E's scale table, DEV_GUIDE "Reference numbers"). It generates a Plains map,
times the setup stages on a throwaway world (new `SimWorld`, `MapProps.SpawnInto`, `Paths.EnsureGrids` = the grids
and every setup graph: cold JIT),
then sets up the real game with `GameSetup.CreateSkirmish` on that terrain (warm, no second generation), spawns
N units per army by faction roles and attack-moves each army to the opposite start, runs the ticks with the
client's snapshot of army 0 after each, then saves, encodes, decodes and compares the hash (exit 1 if it differs).
- **Bytes per structure**: `MemWalker` walks the object graph from one root per structure in a fixed order (first
  reach wins; `BlueprintDb` is a barrier, delegates and reflection objects are skipped): arrays exactly
  (24 + length × element size), other objects 16 B + their fields. A second walk skips `[NoSave]` fields = the saved
  part. Rows: terrain, occupancy, spatial grid, each `NavGrid` and built `NavGraph` (saved MB 0: [NoSave] since E2; the
  last graph row notes `LabelStats`: mixed / uniform sectors, label bytes), the occupancy change log, the goal-field
  cache (bytes and `GoalFieldByteCap`), a "nav total" line after the sim total (in it, not added twice), intel per team, props, unit and projectile stores, per-world tables, the rest; `GC.GetTotalMemory`
  deltas and the peak working set only as a cross-check.
- **Per tick**: snapshot bytes (each `SimSnapshot` array × its `...Count` field, else its length; props and fog as
  sent: whole, or the delta's changed props + removed ids, rectangles + their cells), snapshot write ms and KB
  allocated per call (a full write, as without a stream), tick avg / p95 / max, first tick and stage stats
  (`StageStats`; its KB/tick is taken right after the loop), one region graph built mid-game. (E4) `StreamProbe` also
  writes each tick through a `SnapshotStream` (every snapshot taken), for army 0 and an observer (view -1): stream bytes
  per tick with the props / fog parts, write avg / p95 / max (the first write is full and not counted), and a forced
  full resend at the end (bytes, props / fog, ms). 2048, 8 × 600 units, 32k props: army 0 1.22 → 0.22 MB per tick (fog
  1 MB → 2.2 KB, props 0), observer props 2.2 MB → 0 per tick (2.7 ms per full resend).
- **Save**: `SaveGame.Capture` (sim thread) / `Encode` / `Decode`, cold and warm, raw and file size; the map file size
  and encode time (`MapFile`).

## Map export (`MapExport.cs`)
`mapexport`: writes generated maps as map files (`MapFile`), checked against the generator's guarantees
(`MapChecks`); a map that fails is refused (no file, exit 1). `--pack <pack.txt> <outDir>` writes the shipped pack
(`tools/maps/pack.txt` → `data/maps`), `--scan` lists which seeds pass. Formats: [map.md](map.md) "Map files".

## Balance scripts (`tools/balance/`)
Python, run from the repo root with `python3 -I`, no build. `extract.py` (one-off): the FAF unit database JSON →
`docs/balance/reference-faf3810.csv`. `fidelity.py [--unit TEXT] [--role ROLE|CLASS] [--field F] [--csv] [--top N]`:
the drift of our blueprints from that sheet (via `SupComId`, faction roles and `docs/balance/role-classes.csv`).
Details and the exceptions list: [docs/balance/README.md](../balance/README.md); the test: [factions.md](factions.md)
"Reference sheet".

## Other tool folders (not C#, documented where they are used)
| Folder | What | Docs |
|---|---|---|
| `tools/arch/` | the architecture docs gate (`arch.py check / sync / where / review`) | ARCHITECTURE "Keeping these docs true", DEV_GUIDE "Architecture docs gate" |
| `tools/git-hooks/` | the commit-msg hook of that gate and of the gate receipts; pre-push and post-merge of the receipts, post-merge and post-commit of the time sheet ("Test tiers" below) | DEV_GUIDE "Architecture docs gate" |
| `tools/ai-lab/` | config sweeps over `aimatrix`, status-line averages of its logs | AI_TUNING, DEV_GUIDE |
| `tools/maps/` | the map pack list for `mapexport --pack` | [map.md](map.md) "Map files" |
| `tools/voice/` | the announcer line generator | [audio.md](audio.md), DEV_GUIDE "Voice announcer" |
| `tools/package/` | the release packager | DEV_GUIDE "Packaging" |
| `tools/test/` | `rebless.py` (A6, "Replay corpus" above); the test tiers: `check.py merge / medium / mega` (tables: `tiers.py`), `sheet.py` (the sheet of merge and gate times, `test_sheet.py` its tests) (one command per tier over the suites and the bench modes above, a 20-30 line summary, deltas vs `docs/test-runs/last.txt`), `reference.txt` (the reference hashes it compares), `test_check.py` (unittest of its pure parts, run by the sim suite's `CheckPyTests`), `test_lessons_index.py` (keeps `docs/LESSONS_INDEX.md` complete (every lesson of LESSONS.org once, by its exact title)) | DEV_GUIDE "Tests", WORKFLOW "Lifecycle of a wave" step 6 |
| `tools/agents/` | agent helpers (dotnet wrapper, context meter, `merge-check.sh` = a wrapper of `check.py merge`) | AGENT_RULES, WORKFLOW |

## Test tiers (`tools/test/check.py`, `receipt.py`)
Commands, lines and times: DEV_GUIDE "Tests". What holds across the files:

- **Selection** (`merge` only): `PATH_PARTS` gives each path a part, `LINE_PARTS` the parts that can change each line's
  result; a path without a part runs everything. A test that opens files its project is not built from must be listed in
  `SOURCE_CHECKS` or covered by its suite's parts; `test_check.py` checks the table against the projects and the tests.
- **Tiers**: `tiers.py` holds the budgets, the merge tables (area -> test classes, core, `UP`) and the merges between two
  medium runs; check.py builds the `sim key` / `client key` filters from it, receipt.py reads the count. Medium and mega
  run the suites whole, so a test left out of every area is never lost, only later.
- **Client tests** (medium and mega): two lines, `Category!=picture` and `Category=picture`, together the whole suite (checked by
  `test_check.py`). Their classes run side by side; only the collection `HotkeyTable` runs alone. A
  `DisableTestParallelization` assembly attribute belongs in `tests/Rts.Gpu.Tests/OneAtATime.cs`, never in a file that
  is linked into another project.
- **Time sheet**: check.py writes one JSON per whole run in `<git common dir>/rts-times/` (id = its log folder, tier,
  wall, limit, ok, tree, branch, load, three slowest lines and tests); `sheet.py`, on main only, turns them into rows of
  `docs/test-runs/merges.txt` and is its only writer (columns: `COLUMNS`). A run covers a merge by the same rule as a
  receipt (`receipt.same_code`). The sheet's commit is documentation only, so no receipt depends on it.
- **Receipt**: `<git common dir>/rts-green/<tree>`, text lines `full=0|1` (1 = medium or mega), `tier=merge|medium|mega`, `fork=<commit the selection started from,
  empty when full>`, `when=`, `info=`, `untracked=<JSON list of the untracked files of the tested tree>` (the merge count forgives those a commit
  does not hold, so a medium run beside another session's new files still counts; the merge and push checks do not). Written and removed by check.py, read by the hooks
  (`receipt.py hook commit-msg|pre-push|post-merge`). The rules are in the header of `receipt.py`.
