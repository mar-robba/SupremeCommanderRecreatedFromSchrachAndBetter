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
| `client` (`--client`) | `Rts.Client --demo --perf-log --frames 600 --size 1920x1080 --nosound` | the client's CPU and GPU frame stages |

Each bench load also runs once with `BENCH_ALLOC=1` for the allocations (that run is ~2× slower, so only its KB / tick
is kept). Every load runs on **4 sim threads**: with all 16 (threads 0) six runs of one binary gave armies8 tick
p50 1.86-2.48 ms (the Par.For workers fight the desktop and SMT siblings); with 4 they were within 1 %. The bench's `stages avg/p50/p95 ms:` line (tools/Rts.Bench/StageStats.cs) gives the per-stage numbers.

## Columns of history.csv

One row = the median of `runs` runs of one load on one commit. Missing cells = the stage did not exist or was under
the bench's print threshold then. New stages add columns (the header is the union; old rows keep empty cells).

- `commit` (short sha, `+dirty` = uncommitted changes), `date`, `load`, `runs`, `noisy` (runs kept although other
  processes were busy: 0 for a recorded row unless `--force`), `busy` (most cores other processes used during a run),
  `hash` (the run's final state hash: a change means the sim changed, so the numbers changed for a reason);
- `tick_avg`, `tick_p50`, `tick_p95`: ms per sim tick;
- `<Stage>_avg`, `<Stage>_p50`, `<Stage>_p95`: ms per tick of each `SimProfile` stage (Movement, Path, Ai, ...);
- `alloc_kb` (KB allocated per tick) and `alloc_<Stage>` (per stage);
- `ai_ms`, `ai_max_ms` (`ai8` only): the AI's think cost per army per tick, mean and worst army;
- `client` rows: `frame_ms`, `cpu_ms`, `gpu_ms` and `cpu:<stage>`, `gpu:<stage>` (means over the run).

## The flag rule

A metric is flagged when its median over the runs is more than 10 % above the reference **and** more than an absolute floor above
it (0.02 ms for a sim stage or the tick, 1 KB for `alloc_kb`, 0.5 KB for a stage's allocations, 0.005 ms for `ai_ms`,
0.05 ms for a client stage), so a 0.01 ms stage cannot flag. The flagged ones are printed first, by name
(`units2000 Movement: 0.731 -> 0.881 (+20.5 %)`), and the exit code is 1. For the tick and every sim stage the
flagged statistic is the **p50** (median tick) of each run: the mean of a 300-400-tick load swung 13-19 % between two
runs of identical binaries (a few preempted `Par.For` ticks), the p50 does not. A reference without per-stage p50 (a
base built before A5) compares the stage means on both sides. Means and p95 are stored, not flagged. The reference is the `--base` copy run interleaved with the branch (ABBA), or without
`--base` the median of the last 3 rows of the load in this file.

## How a row gets here

- **After each merge** (the orchestrator, on main, machine otherwise idle):
  `python3 -I tools/test/perf.py --record --plot`, then commit `docs/perf/history.csv` and `history.png` with the
  merge's docs commit. A flag in that run = the merged module made that stage slower: say so in HISTORY.
- **Before finishing a branch** (an agent): `python3 -I tools/test/perf.py --base main` (`--client` for client
  work); a flag is explained in the report or fixed.
- **Nightly**: the `perf (A5)` line of `check.py nightly` runs it against this history (no record).

`--record` refuses a result with noisy runs: the load check measures the cores other processes use before and during
every run (limit `--max-busy`, 1.5 cores), waits up to `--wait` seconds for a quiet machine, retries a noisy run twice,
and exits 2 (`PERF: n/a, machine busy ...`) when the machine stays busy.
