# Performance history (A5)

`history.csv` holds the cost of the game on main over time, one row per load per recorded commit;
`history.png` is a small chart of its last 20 rows per load (tick ms, client GPU / CPU ms). Both are written by
`python3 -I tools/test/perf.py` (DEV_GUIDE "Perf check"; code contract: architecture/tools.md "Perf history").

## The loads

| load | command (Release, `BENCH_WARMUP=1`) | what it stresses |
|---|---|---|
| `units2000` | `Rts.Bench 2000 300 4` | 2 × 2000 units in combat on 512: Movement, Projectiles, Intel, Targeting |
| `armies8` | `Rts.Bench 700 400 4 1024 8` | 8 armies × 700 units on 1024: the same stages spread over many armies |
| `ai8` | `Rts.Bench ai 40 1024 42 hard 4 8 plains` | an 8-player Hard AI game, 40 min: Path, Ai, Economy, construction |
| `client-novsync` (`--client`) | `Rts.Client --demo --perf-log --novsync --nosound --frames 600 --size 1920x1080` | the client's CPU and GPU frame stages |
| `crowd5k` (`--client`) | the same with `--scene crowd:march --camera 256,256,110` instead of `--demo` | the client with 5,000 units (needs a client since R1 on both sides) |
| `client` (old rows only) | `client-novsync` with vsync on | not run any more: with vsync the GPU lowers its clock. Compared with nothing |

Each bench load also runs once with `BENCH_ALLOC=1` for the allocations (that run is ~2× slower, so only its KB / tick
is kept). Every load runs on **4 sim threads**: with all 16 (threads 0) six runs of one binary gave armies8 tick
p50 1.86-2.48 ms (the Par.For workers fight the desktop and SMT siblings); with 4 they were within 1 %. The bench's `stages avg/p50/p95 ms:` line (tools/Rts.Bench/StageStats.cs) gives the per-stage numbers.

## Columns of history.csv

One row = the median of `runs` runs of one load on one commit. Missing cells = the stage did not exist or was under
the bench's print threshold then. New stages add columns (the header is the union; old rows keep empty cells).

- `commit` (short sha, `+dirty` = uncommitted changes), `date`, `load`, `runs`, `noisy` (runs kept although other
  processes were busy: 0 for a recorded row unless `--force`), `busy` (most cores other processes used during a run),
  `power` (R3: `mains, profile performance`; older rows `unknown`; only rows of the same state are compared),
  `hash` (the run's final state hash: a change means the sim changed, so the numbers changed for a reason);
- `tick_avg`, `tick_p50`, `tick_p95`: ms per sim tick;
- `<Stage>_avg`, `<Stage>_p50`, `<Stage>_p95`: ms per tick of each `SimProfile` stage (Movement, Path, Ai, ...);
- `alloc_kb` (KB allocated per tick) and `alloc_<Stage>` (per stage);
- `ai_ms`, `ai_max_ms` (`ai8` only): the AI's think cost per army per tick, mean and worst army;
- client rows: `frame_ms`, `cpu_ms`, `gpu_ms` and `cpu:<stage>`, `gpu:<stage>` (means over the run); since R1 also `cpu_p50` / `_p95` /
  `_p99`, `driver_ms`, `loops_ms`, `frame_kb` and `gpu_mhz`. Mean GPU clocks more than 10 % apart: printed, not compared, exit 2.

## The flag rule

A metric is flagged when its median over the runs is more than 10 % above the reference **and** more than an absolute floor above
it (0.02 ms for the tick, 1 KB for `alloc_kb`, 0.5 KB for a stage's allocations, 0.005 ms for `ai_ms`, 0.05 ms for a
sim stage or a client stage). A **sim stage** must also be at least **5 % of the reference tick p50** (`STAGE_SHARE`):
the shares of the 2026-12-01 row are Movement 40-46 %, Intel 10-21 %, Targeting 6-10 %, Projectiles 2-8 %, Rebuild 3-9 %,
and everything else 1-3 %, and the small ones are what produced false flags with no sim change (`units2000 Transport`
0.059 -> 0.125 ms +112 %, `armies8 Projectiles` 0.054 -> 0.098 ms +81 %, on a machine where the big stages were 6-20 %
*faster* than the history rows). A small stage that really grows shows in the tick, which stays flaggable. A stage
that exists only in the head counts its share of the head tick. The flagged ones are printed first, by name
(`units2000 Movement: 0.731 -> 0.881 (+20.5 %)`), and the exit code is 1. For the tick and every sim stage the
flagged statistic is the **p50** (median tick) of each run: the mean of a 300-400-tick load swung 13-19 % between two
runs of identical binaries (a few preempted `Par.For` ticks), the p50 does not. A reference without per-stage p50 (a
base built before A5) compares the stage means on both sides. Means and p95 are stored, not flagged. The reference is the `--base` copy run interleaved with the branch (ABBA: both on the same machine at the
same time, so no drift), or without `--base` the median of the last 3 rows of the load in this file.

**Why the nightly line uses `--base last`.** A history row was measured in another session: the machine drifts between
sessions (a 6-20 % change of the big stages with identical code), so absolute numbers of a row are not a reference.
`--base last` takes the commit of the newest row of this file (`+dirty` removed), builds a copy of it and runs it
interleaved with HEAD: "what changed since the last recorded merge", drift-proof (`--base main` would compare main
with itself on main). When no commit of the file is known to git (a rebased or lost sha) it falls back to the history
numbers, and a history comparison is made drift-proof by shares: every time of the reference is multiplied by (head
tick p50 / reference tick p50) first, so only the shares of the tick are compared and the tick itself never flags. That
fallback is weaker: a regression of a big stage is diluted by its own share of the tick (Movement +20 % at a 40 % share
is seen as about +11 %), and a slowdown of everything at once is read as drift; use `--base` for a verdict.

## How a row gets here

- **After each merge** (the orchestrator, on main, machine otherwise idle):
  `python3 -I tools/test/perf.py --record --plot`, then commit `docs/perf/history.csv` and `history.png` with the
  merge's docs commit. A flag in that run = the merged module made that stage slower: say so in HISTORY.
- **Before finishing a branch** (an agent): `python3 -I tools/test/perf.py --base main` (`--client` for client
  work); a flag is explained in the report or fixed.
- **Nightly**: the `perf (A5)` line of `check.py nightly` runs `--base last` (HEAD against the last recorded commit,
  interleaved; no record).

`--record` refuses a result with noisy runs: the load check measures the cores other processes use before and during
every run (limit `--max-busy`, 1.5 cores), waits up to `--wait` seconds for a quiet machine, retries a noisy run twice,
and exits 2 (`PERF: n/a, machine busy ...`) when the machine stays busy.
