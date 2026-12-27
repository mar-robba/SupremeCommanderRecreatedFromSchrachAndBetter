# Roadmap 2 — track A: the skirmish AI, the AI as a test instrument, test infrastructure
> Part of [Roadmap 2](../ROADMAP2.md), the map of the plan: goal, the order of the modules in waves 13-22, who owns
> the points where two tracks meet, the decisions and the owner's questions. This file is the audit of the track and
> the specification of its modules: briefs are written from it. Where the two disagree on order or ownership,
> ROADMAP2 holds. Lines marked **Plan:** were added when the plan was assembled (2026-11-16).

Audit of main on 2026-11-16 by agent rm2-ai-3a8d-a1.

## 1. Where the project is (evidence)

**Verdict: partly yes.** AI armies that really play are the cheapest way to find defects that need *many systems
running together for minutes* (state that drifts, a game course that exposes a latent bug, perf under real load, games
that never end), and an AI match is almost free: the reference match (16 game minutes) runs in **2.1 s wall**
(merge log of 12c-1). They cannot find defects in mechanics they never touch, and today they touch few of the
mechanics merged since wave 5. So: put the AI back as a test instrument (load, integration, determinism, "does a game
end"), add a coverage report so its blind spots are visible, and cover the blind spots with **scripted scenario
players and a fuzz player**, which are cheaper and more precise than teaching the AI each mechanic. Extending the AI
to the whole roster is worth it as an opponent goal (section 4, A9-A13), not as the test strategy.

What the automated checks cover today (code):
- Suites: `Rts.Sim.Tests` 522 test methods in 82 files (671 cases run), `Rts.Client.Tests` 238 in 44 (384 cases),
  `Rts.Net.Tests` 41 in 10 (50 cases), `tests/Shared/ArchitectureDocsTests` linked into each. Run time at the 12c-1
  merge: sim **2 m 36 s**, client 4 s, net 42 s; the whole `tools/agents/merge-check.sh` (build, 3 suites, reference
  match, bench `2000 300`, one screenshot) about 4 min. AI tests (`AiTests`, `AiTechTests`, `AiNavyTests`,
  `AiTransportTests`, `AiSaveLoadTests`, `AiIntelTests`, `AiMicroTests`, 20 methods) play 5-17 game minutes each on a
  fixed seed and are the slowest sim tests.
- `Rts.Bench` modes (`tools/Rts.Bench/Program.cs`): default bench (`2000 300`, hash), `parbench`, `ai`/`aipassive`
  (winner, deaths by zone, kills per blueprint `KillTracker`, mass by purpose `SpendTracker`, units fielded
  `AiRoster`, `tech:` line, AI cost per phase, tick percentiles, stage costs, hash), `duel`/`duelmatrix`, `mp`
  (lockstep self-test, `save=`, `rejoin=`, `late=`, `obs=`, `drop`), `replay` (exit 1 = desync), `savebench`,
  `mapexport` (`--scan`, `--pack`). `tools/ai-lab/` (run.py, matrix.sh, specs.py, h2h.py, summ.py: matrices of
  96-192 matches with a short summary, AI_TUNING "Standard matrices").
- Merge gate = the reference match `ai 30 256 42 hard,normal` (hash recorded at every merge, HISTORY) + the bench hash
  + golden values in `CrossOsDeterminismTests` / `DeterministicMathTests` + save fixtures (`SaveFixtureTests`). A hash
  change says *something* changed, never *what*; every module that moves it explains it by hand.
- The only fuzzing is `HeadlessPeer.IssueRandom` (`src/Rts.Net/Headless/HeadlessPeer.cs`): four command kinds
  (factory enqueue, build, move, attack-move) on own units, used by `PeersWithRandomCommandsStayInSync` and `mp`.
- Visual checks: `--scene` screenshots read by the agent; no image comparison anywhere (no PNG read in any test).

What no automated *game* exercises (grep in `src/Rts.Sim/AI`, code): the AI issues 6 of 31 command types
(`IssueOrder`, `Stop`, `Upgrade`, `Enhance`, `SetPaused`, `FactoryEnqueue`) and 10 of 17 order types (never `Move`
alone in groups via formation, `Attack` ground, `Load`/`Unload`/`TransportTo`, `Teleport`; `Patrol` only for air).
Zero references to Overcharge, Teleport, FormationMove, FireState, Submerge, SelfDestruct, GiveResources/GiveUnits,
MapPing, Stealth/Cloak, EMP use, VictoryCondition, allies (only `IsEnemy`). Of the 84 / 87 faction roles it never asks
for 6 UEF / 12 Cybran (`light_assault_t1`, `transport_t3`, `nuke_sub_t3`, `sonar_t3`, `stealth_field_t2`, `wall_t1`,
`mobile_stealth_t2`, `rocket_bot_t2`, `armored_assault_t3`, the four `shield_ed*`), and it resolves but never builds
`gunship_t3`, `torpedo_bomber_t2`, `spy_plane_t3`, `sniper_t3`, `carrier_t3`, `exp_land_2`, `exp_air`, `exp_naval`,
`exp_artillery`, `torpedo_t2`, `omni_t3`, `shield_t3`, `mass_fab_t3` (0 uses outside `AiRoster.cs`). Engineering
stations and Novax (12b-2) will have no role the AI reads. Enhancements: only engineering, shield and weapon-upgrade
ranks (`AiEconomy.Tech.cs` `ManageEnhancements`); no teleporter, no Cybran stealth/EMP enhancements.

History (HISTORY, LESSONS, DEV_GUIDE): **found by playing games**: k-navy's air factories never built on island maps
and engineer jobs after the mass-stall gate never ran (archipelago matches, HISTORY 400); the T1 artillery exploit
(AI matrices, then duels, LESSONS "Unità mai provate"); `PropStore`'s saved lazy cache (a game whose course the Salem
changed made a replay differ byte-wise, LESSONS 2026-11-11); static scratch lists shared between sims (loopback
match with random commands failed 1 in 3, LESSONS 2026-10-16); the load-lobby race (repeated merge-check runs,
HISTORY 1645). **Slipped through because no game or check exercised it**: wrecks and deposits sent in the snapshot
through the fog (found by chance in 10b-2 overlays, still in the snapshot); `Movement.MaxSlope` set in blueprints and
read by no code; ships driving through each other (11a-1); blueprint indices as plain ints and `ExternalSet` visit
order (found only by migration work, 11a-2); 12b-1 "the land scene was not looked at". **False alarms from AI
tests**: `AiVersusAiReachesCombat` red after props (timing edge, now clears props), `AiReachesTech2OnFixedSeed` broken
by the 11a-1 movement change (seed moved; "a test on one seed measures that game's luck", LESSONS).

The AI itself (`src/Rts.Sim/AI`, 6,132 lines, 25 files; docs/architecture/ai.md): wave 5 (k) + (k-navy) state,
frozen by the owner on 2026-11-11. Hard beats Normal about 2:1, NvN 64/96 finished at 45 min, lopsided stalls 21/69
(AI_TUNING "Final numbers of agent (k)"); cost 0.02-0.03 ms/tick per AI. Fog-fair, no cheats, three difficulties
(`AiConfig`), env overrides `AI_CFG` for sweeps, `AI_TRACE` decision lines (bench only).

## 2. Gaps against Supreme Commander / Forged Alliance

| # | Gap | Source | What exists now (evidence) | Module | Prio |
|---|---|---|---|---|---|
| 1 | AI personalities: Rush, Turtle, Tech, Adaptive (map-based pick) besides Easy/Normal | SC1/FA | Easy/Normal/Hard only, one config each (code: `AiConfig`) | A12 | 1 |
| 2 | Cheating AIx (resource and build multipliers, lobby-set in FAF) | FA/FAF | none; contract says no cheats (code: no option in `GameOptions`) | A12 | 2 |
| 3 | AI uses navy fully, experimentals of every class, strategic subs, carriers | SC1/FA | navy T1-T3 ships, one land experimental role, nukes/TML/anti-nuke; no exp air/naval/artillery, carriers, missile subs (code) | A11 | 1 |
| 4 | AI uses FA units (Broadsword, Wailer, Continental, Hoplite, Brick, Megalith) | FA | roles exist, AI reads none (code: 0 uses) | A11 | 2 |
| 5 | AI uses ACU Overcharge, teleport, stealth/EMP enhancements | FA (Sorian AI uses OC, verify) | none (code: 0 refs) | A11 | 2 |
| 6 | AI uses walls, stealth fields, jammers, T3 sonar, spy planes, torpedo bombers | SC1 | none (code: roles never asked) | A11 | 3 |
| 7 | AI as an ally: answers pings, shares resources, joint attacks | FAF (M28, verify) | none: the AI knows only `IsEnemy` (code) | A13 | 1 |
| 8 | Games that end: no lopsided stalls | SC1 AI weak here too | 21/69 NvN lopsided games stall at 45 min (docs: AI_TUNING) | A10 | 1 |
| 9 | Threat / influence maps per layer, zones, expansion graph | FAF AIs, BARb | per-cell threat + memory, no influence, no zone graph (code: `AiPerception`) | A9 | 2 |
| 10 | Engagement decisions (attack only when winning, retreat losing groups) | Sorian/M28 (verify) | launch rule by strength ratio; no retreat (removed: lost more) (docs: ai.md) | A10 | 2 |
| 11 | AI plays every victory mode and game option | FA | no reference to `VictoryCondition` (code) | A11 | 3 |
| 12 | AI think cost bounded on 1024 maps with 8 AIs | FAF M28 is costly | 0.96 ms avg tick, max 12 ms one think (docs: DEV_GUIDE reference numbers) | A9 | 3 |
| 13 | Debug view of what the AI thinks | FAF AI dev tools (verify) | `AI_TRACE` text in the bench only (code) | A8 | 2 |
| 14 | Desync detection in game | FAF | exists: hashes every 10 ticks, banner (docs: multiplayer.md) | none | - |

## 3. Where we can do better than Supreme Commander

- **Measured AI, not hand-tuned AI.** SupCom and FAF AIs are tuned by people playing against them and reading Lua
  logs; nobody there can run 100 deterministic matches a minute. Here a 16-minute match costs 2 s, so every AI module
  can carry an acceptance number checked by a matrix whose output is ten lines (A8). This is also the cure for (k).
- **A mechanic-coverage gate.** SupCom shipped mechanics its own AI never used (it ignored much of the roster) and
  nothing told the developers. A per-match coverage report (A1) makes "nobody ever fires this" a visible, failing list.
- **Scenario players reused three ways** (A2): one script is a regression test, a screenshot scene and a sandbox
  demo. SupCom's sim test tools were internal and not reproducible by players.
- **Invariants at random ticks** (A3): every fuzz and soak match checks NaN, map bounds, resource conservation, fog
  leaks in the snapshot, and save→load and replay hashes. FAF found desyncs from player reports; we find them before a
  merge.
- **An AI that explains itself** (A8): an intent overlay ("attacking X because 1.4× its defense; teching: waiting for
  T2 mex") is a debugging tool and a player feature (watch an AI replay and learn). No SupCom AI shows this.
- **A good ally** (A13): SupCom's AI ignored its human partner (verify). Ours can answer pings, share overflow and
  join an attack, through the ping and share commands that already exist.
- **Difficulty without cheats by default, cheats as an honest lobby multiplier** (A12): SupCom's top AIs were only
  hard because they cheated; ours keeps fog-fair play and labels multipliers as what they are.

## 4. Modules

> **Owner, 2026-12-24: the development of the AI is not to be done.** A9-A13 below stay as written and nobody starts them; only the owner takes the ⛔ away. What they would have given
> to testing (every unit and ability used in a game) is now **A14, the roster check**, at the end of this section. The AI of today and its matches in the gate stay as they are.

Part 1 (A1-A7) = the AI and scripted players as test instruments, and the test infrastructure: build these first,
every other track profits. Part 2 (A8-A13) = the AI as an opponent, each module with an acceptance number fixed
before it starts and a fixed budget (one agent, 200k, at most 3 measuring rounds that read only the matrix summary).
A module that misses its number after its budget is **reverted or merged off by default, not handed to a successor**
(the (k) rule: "when three or four levers give the same result, the limit is in the structure", LESSONS).

### A1 Mechanic coverage report and gate (M, prio 1)
- Goal: every headless match prints which blueprints were built, which command / order types were applied, which
  abilities and systems did real work, and which never did; a gate over a standard matrix fails when a required event
  never fires.
- Must-haves: `SimCoverage` per world (`[NoSave]`, ConditionalWeakTable, int counters keyed by a `CoverageEvent`
  enum, append-only; increments are order-free sums so threads do not matter; never mixed into `StateHash`). Hooks:
  `CommandSystem` (per command type, applied / refused), `OrderSystem` (per order type started / finished),
  construction (built, upgraded, enhanced, captured, reclaimed unit / wreck / prop, assisted), factory (per
  blueprint), combat (per weapon class fired, projectile hit kinds incl. shield / wall / ground, veterancy level,
  Overcharge shot, EMP stun, death blast, crush), strategic (silo built / launched / intercepted, shield absorbed /
  collapsed), transport (load, unload, ferry trip, dock, carrier launch), naval (submerge, torpedo hit, walking ship on
  land), intel (stealth / cloak masks active, jammer blip), commander (teleport jump), game options (victory rule
  fired per mode, share, give units), pings. Coming mechanics of track M are added by their modules (contract in
  the docs: a new mechanic adds its event ids): M1/M2 economy rules and stall breakdown, M3 wrecks / volatile deaths /
  crashes, M4 weapon rules, M5 smart targeting / veterancy / ACU, M6 orders and automation, M7 intel, M8 share /
  restrictions / no-rush, M9 air logistics. Bench: `ai ... --coverage [file.json]` prints a 15-line table (fired /
  never); `coverage <matrix> [--require tools/coverage/required.txt]` runs the matrix (A4's small soak) and exits 1
  when a required event is 0. Also per blueprint: built / killed-something / died counts; "never built" list per
  faction. A test that every `CoverageEvent` value is either in `required.txt`, in `scenario-only.txt` (covered by an
  A2 scenario), or in `ignored.txt` with a reason.
- Also: `BlueprintFieldUseTests` (LESSONS "Un valore nei blueprint che nessun codice leggeva"): every JSON field of
  a unit blueprint is bound to a C# member that some sim or client code reads (grep-style test, list of exceptions).
- Owns: new `src/Rts.Sim/Testing/SimCoverage*.cs` (new area `testing` in ARCHITECTURE), `tools/Rts.Bench/Coverage.cs`,
  `tools/coverage/`. Shared: one-line hooks in about 15 systems (additive), `Simulation.cs` none.
- Depends on: nothing. Research: none (BAR has no equivalent; `Frontier` slides 24-39 for sync logging ideas).
- Checks: unit tests per hook group (spawn, act, assert counter); `ai 30 256 42 hard,normal --coverage` prints the
  table; hashes of the reference match and bench unchanged (coverage must not change results).
- Risks: hooks in hot parallel loops (use per-thread counters summed at tick end; perf budget < 1 %); merge conflicts
  with track M modules editing the same systems (hooks are one line each; land A1 early).

### A2 Scenario players: scripted, reusable as tests and scenes (M, prio 1)
- Goal: a scenario file says "set up this, do exactly this, expect that"; the same file runs as a sim regression
  test, a headless bench check and a client screenshot scene.
- Must-haves: move the grammar of `src/Rts.Client/Sandbox/SandboxConsoleParser*.cs` (spawn, kill, nuke, teleport,
  overcharge, groups) into `src/Rts.Sim/Scenario/` so sim, bench and client share it (the client console then calls
  it); scenario format `data/scenarios/*.txt`: header (map size / file, seed, armies, factions, options), timed lines
  (`at 30: order army1 sel=uef:tank_t1 attack-move 140,128`, any command type incl. formation move, fire state,
  submerge, give units, ping), and expectations (`expect by 600: dead army2 commander`, `expect coverage
  TeleportJump >= 1`, `expect resources army1 mass >= 0`, `expect no unit of army1 outside map`). Runner
  `ScenarioRunner` (sim, deterministic, records a replay). Bench `scenario <file|all>` (exit 1 on a failed
  expectation, 1 summary line per file). Client `--scenario NAME [--at TICK]` = a screenshot scene (replaces new ad-hoc
  `--scene` code for sim-driven scenes). Library of at least 14 scenarios: drop on an island, ACU snipe with
  bombers, nuke vs anti-nuke, teleport assassination, Overcharge vs T1 wave, wall siege with artillery, carrier
  launch and dock, strategic missile sub launch, stealth field vs radar, EMP stun, capture, reclaim a forest with
  engineer patrol, give units / resources to an ally, each victory mode ending.
- Owns: `src/Rts.Sim/Scenario/`, `data/scenarios/`, `tools/Rts.Bench/Scenario.cs`, `tests/Rts.Sim.Tests/ScenarioTests.cs`
  (one `[Theory]` over the folder), sandbox console parser move (sandbox area). Shared: `Program.cs` (client flag).
- Depends on: A1 (coverage expectations; can start in parallel with a stub). Research: none.
- Checks: every library scenario green headless and as a test; 3 of them screenshot at a named tick; the sandbox
  console tests (`SandboxConsoleTests`, 29) stay green after the move.
- Risks: the move touches the 12c-1 sandbox files (conflict with any sandbox work); scenario files bind to roles,
  not ids (`faction:role` syntax, hard rule 10) so blueprint changes do not break them.

### A3 Fuzz player and sim invariants (M, prio 1)
- Goal: a player that sends random valid *and* invalid commands of every type, and an invariant checker that runs
  every N ticks in fuzz, soak and AI matches.
- Must-haves: `FuzzPlayer` (sim-side, `DetRandom`, replaces `HeadlessPeer.IssueRandom`'s 4 kinds) covering all 31
  command types: wrong army, dead / stale handles, positions off the map, orders units cannot do (teleport without
  teleporter, launch from a non-silo, enqueue an unbuildable blueprint, enhancement not installable, queue edit
  indices out of range), plus a "plausible" mode (own units, legal targets) for long games. `SimInvariants.Check`:
  no NaN / Inf in positions, velocities, health, resources, projectile state; every alive unit inside the map and on a
  cell its layer allows (or airborne / carried); health <= max; storage 0..max; no handle in an order or target slot
  that points at a reused slot; queues bounded; hull overlap of ships and of structures below a tolerance; the
  snapshot of army A contains no enemy unit, wreck or deposit A never saw (LESSONS "Relitti e giacimenti visibili";
  reports today's known leak as an expected failure until track M7 fixes it); "stuck" units (move order, no progress
  60 s) counted and listed, not failed. Hash checks at random ticks: save → load → hash equal and continues equal for
  300 ticks; replay of the match so far reaches the same hash. Bench `fuzz <seed> <ticks> [players] [map] [threads]`
  (exit 1 on a broken invariant, prints the tick, the invariant and a replay path that reproduces it).
- Owns: `src/Rts.Sim/Testing/{FuzzPlayer,SimInvariants}*.cs`, `tools/Rts.Bench/Fuzz.cs`, `tests/Rts.Sim.Tests/FuzzTests.cs`
  (2 short runs, about 10 s), `src/Rts.Net/Headless/HeadlessPeer.cs` (use the shared player).
- Depends on: nothing (A1 adds coverage of the fuzz runs). Research: `Frontier` slides 24-39, `AoE-1500-archers`
  p6-7 (INDEX "Determinism, floats, desync hunting").
- Checks: 20 seeds × 3000 ticks fuzz green, or every failure filed with a reproducing replay; `PeersWithRandom
  CommandsStayInSync` still green; invariants run in A4's soak without a false positive.
- Risks: fuzz will find real crashes in command validation (budget a few fixes inside the module; others filed);
  invariant cost (check every 50 ticks, not every tick).

### A4 Soak matrix, test tiers and the merge gate as a script (S, prio 1)
- Goal: one command per tier gives a 20-30 line summary: `fast` (about 1 min), `merge` (about 6 min), `nightly`
  (30-60 min); what is checked by hand at merges today becomes part of `merge`.
- Must-haves: `tools/test/check.py <fast|merge|nightly> [--base main]` (Python, no new toolchain) replacing
  `tools/agents/merge-check.sh` (kept as a wrapper). `fast` = build + the sim tests not marked `slow` + client + one
  reference match. `merge` = full suites + **small soak**: about 16 AI matches (generated plains / lakes / highlands /
  archipelago 256 + two pack map files; uef/cybran mixes; 2p, 4p FFA, 2v2 with teams; options supremacy,
  annihilation, prebuilt, cap 250, fog none), each at 1 and 4 threads (hashes must match), with A3 invariants and
  A1 coverage; `replay` of two of them; `mp 3 600 256 1 0 save=300`; `scenario all`; architecture check; bench
  `2000 300` hash. `nightly` = 96-game NvN matrix with the AI_TUNING summary (finished, lopsided stalled, win shares),
  fuzz 50 seeds, `mp` with `rejoin=` / `late=1` / `obs=1`, net suite ×5 (flaky detector), `duelmatrix uef cybran`,
  `mapexport --pack` into a temp folder compared with `data/maps` (the open "pack does not regenerate equal" item),
  A5 perf tracking. Summary: pass/fail per line, deltas against the last stored run (`docs/test-runs/last.txt`).
- Owns: `tools/test/`, `tools/agents/merge-check.sh`, DEV_GUIDE "Tests" and "Tools", WORKFLOW merge step text.
- Depends on: A1, A3 (they plug in; the script can land first with placeholders). Research: none.
- Checks: `merge` tier under 8 min wall on this machine with 16 threads; one deliberately broken branch (a NaN
  injected in a test build) is caught by it.
- Risks: RAM: matches run in parallel processes (cap parallelism at 6); nightly needs the owner's consent to run
  unattended (section 6).

### A5 Performance tracking over time (S, prio 2)
- Goal: every merge stores tick cost per stage and allocations for three standard loads; a regression above 10 % in
  any stage is flagged with the stage name, without a person comparing numbers.
- Must-haves: script the DEV_GUIDE "Perf check" (main copy, same filesystem, interleaved runs ×3) as
  `tools/test/perf.py [--base main]`; loads: `2000 300`, `700 400 0 1024 8`, `ai 40 1024 42 hard 0 8 plains` with
  `BENCH_WARMUP=1`, `BENCH_ALLOC=1`; median of 3 per stage; append one row per merge to `docs/perf/history.csv`
  (commit, date, per-stage ms p50/p95, alloc KB/tick, AI think ms per army); `perf.py --plot` writes a small
  PNG contact chart for an agent to Read once. Client: `--perf-log` on a fixed scene, CPU/GPU ms per stage.
- Owns: `tools/test/perf.py`, `docs/perf/`, DEV_GUIDE "Perf check". Depends on: A4. Research: INDEX "Performance
  at scale" (`GAP3-34` p3-8) only for which stages to sample.
- Checks: two runs of the same commit differ < 5 % per stage; an artificial 20 % slowdown in one system is flagged.
- Risks: noise from parallel agents (the script refuses to run when the load average is high, and says so).

### A6 Golden replay corpus and scene contact sheet (M, prio 2)
- Goal: when a sim change moves the reference hash, a corpus says *which* behaviors changed; client regressions
  (black scene, missing model, shader failure) are caught by a cheap image check.
- Must-haves: 10-12 short replays (30-120 s of game, < 200 KB each) in `tests/Rts.Sim.Tests/Fixtures/replays/`, one
  per mechanic group (economy, land combat, air, naval, strategic, transport, commander kit, experimentals, props,
  options / victory, Cybran stealth / EMP, FA units), most generated from A2 scenarios; `ReplayCorpusTests`
  re-simulates each and compares final hash and a few named facts (units alive per army, mass spent);
  `tools/test/rebless.py` regenerates after an intended change and prints which entries moved (the HISTORY note then
  names them). Visual: `--scene-sheet` renders 12 fixed scenes at fixed tick and camera to 320×180 thumbnails, writes one
  contact sheet PNG, and compares each thumbnail to a stored one (mean abs pixel difference and share of changed
  pixels, loose tolerance); fails only on blank / near-black frames or a large change; the agent Reads one sheet
  instead of 12 screenshots. Judgment: full-resolution pixel diffs are not worth it (particles, GPU driver, 12 MB in
  git); thumbnails at about 30 KB each are.
- Owns: `tests/Rts.Sim.Tests/ReplayCorpusTests.cs`, fixtures, `tools/test/rebless.py`, client
  `src/Rts.Client/SceneSheet.cs` + `tests/Rts.Client.Tests` fixtures. Shared: `Program.cs` (one flag).
- Depends on: A2 (scenarios generate most replays). Research: INDEX "Replays, saves" (`AoE-1500-archers` p3).
- Checks: corpus green on main; a one-line damage change moves only the combat entries; the sheet check passes twice
  in a row on main and fails on a build with the unit shader broken.
- Risks: every intended sim change needs a rebless (cheap: one command, but the merge must include it).

### A7 Test helpers and suite hygiene (M, prio 2)
- Goal: a new sim test takes 10-20 lines instead of 40-80, the sim suite stays under about 3 min as it grows, and no
  test depends on one lucky seed.
- Must-haves: `TestWorld` fluent helper (`TestWorld.Flat(128).Army("uef").Army("cybran").Spawn("uef:tank_t1", 10,
  at).RunUntil(pred, maxTicks)` with role-based spawns, event asserts via A1 counters, `ClearMapProps`, terrain
  stamps for water / cliffs), consolidating `TestUtil`, `EconomyTestUtil`, `PathTestUtil`, `PersistenceTestUtil`;
  `[Trait("tier","slow")]` on tests over 5 s, a duration report (trx logger, top 20) in `check.py`; fixed-seed AI
  tests (`AiReachesTech2OnFixedSeed`, `AiVersusAiReachesCombat`, navy / transport ones) replaced by **threshold over
  seeds** checks in the soak tier (for example "land T2 by minute 17 in >= 4 of 8 seeds"), each sim test keeping one
  short smoke version; a save/replay round-trip helper any test can call at its end. **Wall-clock asserts** (added
  2026-11-28): E13's `ReplayTests.BackwardSeeksOnAFortyMinuteReplayAreInstant` (slowest backward seek ≤ 300 ms) failed
  the merge gate three times in a row under its six parallel jobs (E12, E1 319 ms, V3 323 ms) and passes alone
  (179-229 ms): timing tests run in a tier or a lane without parallel load, or assert a ratio against a measured
  baseline of the same run, never an absolute wall time in a shared gate.
- Owns: `tests/Rts.Sim.Tests/*TestUtil*.cs`, new `TestWorld.cs`, AI test files, DEV_GUIDE "Tests".
- Depends on: A1 (event asserts), A4 (soak tier for the moved AI checks). Research: none.
- Checks: suite time before/after; 20 existing tests rewritten on the helper with identical assertions; no test count
  drops without its replacement named.
- Risks: touching many test files collides with every other module's tests: land it between waves.

### A8 AI intent log, overlay and acceptance harness (M, prio 2)
- Goal: each AI army records why it does what it does; the client shows it (sandbox / observer / replay) and the
  bench summarizes a matrix in ten lines that every later AI module uses as its acceptance check.
- Must-haves: `AiIntent` ring per brain (`[NoSave]`, never read by decisions: no hash change) of structured records
  (phase, decision, target, numbers: own vs required strength, eco ratios, chosen build and the runner-up);
  `AiSystem.Trace` becomes a consumer of it. A snapshot side channel only when the viewer may see it (observer,
  replay, sandbox, cheats on; never for a playing opponent). Client overlay (`--ai-intent`, a toggle in observer
  mode): per AI army the current plan, the army objective drawn on the map with its strength ratio, eco state, the
  last 5 decisions. Bench `aimatrix <name>`: named matrices from AI_TUNING (NvN, HvN both sides, EvN, FFA, archipelago,
  plus 2v2 teams) and a fixed 10-line summary: finished / by 30 min, mean end time, win shares with ± noise, lopsided
  stalled, roster use (from A1: share of roles ever built), AI ms/tick p95. `tools/ai-lab/` reduced to calling it.
- Owns: `src/Rts.Sim/AI/AiIntent*.cs`, `tools/Rts.Bench/AiMatrix.cs`, client overlay file in `UI/`, AI_TUNING
  "Method". Shared: `SimSnapshot.cs` (one optional view, additive).
- Depends on: A1. Research: INDEX "Skirmish AI structure" (`GAP2-31` p5-22 for what to log per manager).
- Checks: reference match hash unchanged; overlay screenshot on `--scene` of an AI vs AI observer game; `aimatrix nvn`
  output under 12 lines.
- Risks: snapshot growth (send only for the selected AI army, at 1 Hz).

### A9 ⛔ NOT TO BE DONE (owner, 2026-12-24) — AI map knowledge: layered threat and influence maps, zones (M, prio 2)
- Goal: the AI reasons on zones (mass clusters, chokepoints, islands) and on per-layer threat / influence maps, so
  expansion, defense and attack routes come from one structure instead of ad hoc scans.
- Must-haves: threat layers surface / air / naval / sub + anti-air and anti-surface (fog-fair, from `AiPerception`
  memory), influence = own minus enemy with propagation (GAP2-30), frontier cells; zone graph from deposit clusters
  and the class graphs (land / water reachability per zone); `SafestPath` threat-weighted on the region graph.
  `AiEconomy` expansion, `AiMilitary` objective / staging and `AiTransport` LZ scoring read them. Think cost: maps
  updated on the staggered schedule, budget **≤ 0.05 ms/tick per AI at 1024 with 8 AIs** (today 0.02-0.03 at 256).
- Owns: `src/Rts.Sim/AI/AiMaps*.cs`, `AiPerception.cs`, `AiPlacement.cs`. Depends on: A8 (harness).
- Research: INDEX "AI map knowledge" row: `GAP2-30` p2-20, `GAP2-29` p4-10, `GAP2-31` p3-9 / p11-17; BARb
  `map/ThreatMap.cpp`, `map/InfluenceMap.cpp`, `resource/MetalData.cpp`, `terrain/path/PathFinder.cpp`.
- Checks (acceptance, fixed before start): HvN win share not below today's 66 % −6; NvN finished at 45 min not below
  64/96 −6; think-cost budget above; `AiSaveLoadTests` green; A1 coverage unchanged or wider.
- Risks: reference hash changes (record it); saveable maps are big arrays (keep them `[NoSave]` and rebuild from
  perception memory in `IAfterLoad`, or save at reduced resolution).
- **Plan:** A9 reads the expansion, chokepoint, lane and naval markers of map file v2 (E10, wave 19) where a map has
  them, and the same `MapScore` code computes them at load for maps without; it runs after E9 (new layouts) in wave 20.
  The think-cost budget is also checked on a 4096 map (E16), with the maps at a reduced resolution there.

### A10 ⛔ NOT TO BE DONE (owner, 2026-12-24) — AI decisions: engagement, retreat and siege (M, prio 1)
- Goal: armies fight when the estimate says they win, pull back when they lose, and a side that leads breaks a
  fortified front, so lopsided games end.
- Must-haves: a Lanchester-style engagement estimate (GAP3-25: square law for direct fire, linear for artillery,
  shields and repair as health rate) per group against the known enemy in a zone; decisions attack / hold / retreat
  to the nearest friendly influence with hysteresis; a siege mode for a leader facing defenses (artillery, T3 siege,
  experimentals, TML on the defenses, engineers reclaiming the wrecks behind the front); reinforcement merging kept.
  Optional (only if the first two miss the number): a short Churchill-style playout of two group compositions.
- Owns: `src/Rts.Sim/AI/AiMilitary*.cs`, new `AiEngagement.cs`. Depends on: A8, A9.
- Research: `GAP3-25` p3-6 (Lanchester, strength values), `Churchill` (combat model search), `Clark`; BARb
  `task/fighter/SquadTask.cpp`, `task/RetreatTask.cpp`, `module/MilitaryManager.cpp`.
- Checks (acceptance): NvN 45 min lopsided stalled **≤ 6/69** (today 21/69) and finished **≥ 80/96** (today 64);
  HvN win share ≥ 66 %; duel-style unit test of the estimate against `Rts.Bench duel` outcomes (sign agrees in ≥ 85 %
  of the duel matrix).
- Risks: this is where (k) failed: at most 3 matrix rounds; if after them stalls are not ≤ 12/69, merge only what
  does not lose, record the result, stop.

### A11 ⛔ NOT TO BE DONE (owner, 2026-12-24) — AI uses the whole roster and every ability (L → two modules A11a, A11b; prio 1)
- Goal: every faction role and ability merged up to wave 12 (and track M's mechanics as they land) is used by the AI
  in the standard matrix, through small ability handlers, without losing strength.
- Must-haves A11a (units): a data-driven unit-choice table (role → niche: anti-surface, anti-air, anti-naval, siege,
  raid, intel, support; weights per personality, A12), so FA units, rocket bots, light assault, T3 snipers, torpedo
  bombers, spy planes, heavy gunships, carriers (launch and dock), strategic missile subs, every experimental class
  (land 2, air, naval, artillery), T3 sonar / omni / shields / mass fabs, engineering stations, Novax are picked by
  niche. A11b (abilities): ACU Overcharge in fights with stored energy, teleporter enhancement and teleport snipe,
  Cybran stealth / EMP enhancements, stealth field over the base, walls around point defense on chokepoints (zones from
  A9), engineer patrol to reclaim props and wrecks, submerge of subs, fire state hold for artillery when outmatched,
  experimental crush paths. Each handler has an A2 scenario test ("the AI uses X when the situation calls for it").
- Owns: `src/Rts.Sim/AI/AiEconomy*.cs` (unit choice), new `AiAbilities*.cs`, `AiRoster.cs`, `AiNavy*.cs`.
  Depends on: A1 (coverage is the acceptance), A2, A8; A9 for walls / stations placement; track M modules for their
  mechanics (handlers added after each lands).
- Research: INDEX "Skirmish AI structure" (BARb `module/FactoryManager.cpp`, `module/BuilderManager.cpp`, the
  per-difficulty `config/hard/*.json` for niche weights); `GAP3-30`, `GAP2-25` (build orders).
- Checks (acceptance): A1 coverage over the merge soak: every role of both factions built in ≥ 1 match and every
  ability event fired ≥ 3 times (list in `required.txt`); win share of the new AI vs the frozen wave-5 AI (kept as
  difficulty preset `Classic`) ≥ 50 % in 192 games; archipelago NvN finished ≥ 12/24 (today 7/24).
- Risks: roster spread can weaken the AI (the "UEF splits its T2/T3 mass" note in HISTORY); the niche table keeps a
  core share; merge conflicts with A10 in `AiMilitary` (run A11a in parallel with A10, A11b after A10).

### A12 ⛔ NOT TO BE DONE (owner, 2026-12-24) — Personalities and difficulty multipliers (M, prio 1)
- Goal: lobby AI types Rush, Turtle, Tech, Balanced and Adaptive (picks one from the map and the opponent), each
  with Easy / Normal / Hard, plus optional AIx multipliers for resources and build rate, shown as such.
- Must-haves: `data/ai/personalities/*.json` (config overrides + niche weights + timings: first attack, defense share,
  tech times, experimental timing), loaded into `BlueprintDb`-like immutable data; `Adaptive` choice rule (water
  share, map size, distance to enemy, island mode) logged in A8; `Army.AiPersonality` (append-only enum or id string)
  saved; lobby / setup / `--options` / `ai` bench arg; AIx: `aix=1.0..2.0` resource multiplier and build-rate
  multiplier per AI army applied in `EconomySystem` / construction (no vision cheat); setup screen and lobby rows show
  "AIx 1.5". The frozen wave-5 AI stays selectable as `Classic`.
- Owns: `src/Rts.Sim/AI/AiConfig*.cs`, `AiPersonality.cs`, `data/ai/`, `GameOptions.cs` (fields, additive), setup /
  lobby UI rows (client menus). Coordinate with track M8 (lobby rules) on the options panel.
- Depends on: A8, A11a (niche weights). Research: BARb `game/luarules/configs/BARb/stable/config/*` (difficulty as
  data); FA AI types (verify which AIx values FA offered).
- Checks (acceptance): personalities differ measurably (first attack time Rush < Balanced − 2 min; Turtle defense
  share ≥ 2× Balanced; Tech reaches T3 ≥ 3 min earlier); each personality wins ≥ 40 % against each other at Normal;
  AIx 1.5 Normal beats Hard ≥ 60 %; multiplayer `mp` self-test with an AIx slot in sync.
- Risks: options added to `GameOptions` change the save / wire format (bump versions, keep reading old ones).
- **Plan:** the AIx multiplier in the sim and its option are M8's (wave 16): A12 adds no second multiplier, only
  the personalities, the difficulty levels, the `Classic` preset, the label and its own rows in setup and lobby.

### A13 ⛔ NOT TO BE DONE (owner, 2026-12-24) — The AI as an ally (M, prio 2)
- Goal: in team games an AI answers its human allies: attack / defend pings move its army, it shares overflow, it
  joins an ally's attack, and it says what it does in allies chat.
- Must-haves: read allied `MapPing`s (`PingKind` Alert / Move / Attack, `Orders/PingCommands.cs`) as objectives
  with priority; `GiveResources` of overflowing mass / energy to the ally lowest on storage (command exists); a
  shared team objective among allied AIs (one plan, two armies) and "join" when a human ally's units attack-move
  into enemy influence (A9); defend an ally's base under attack; allied chat lines from the intent log ("Sending 24
  units to your ping"), through the existing allies chat. Team-play option off / on per AI slot.
- Owns: new `src/Rts.Sim/AI/AiTeam*.cs`, small hooks in `AiMilitary`. Depends on: A8, A9.
- Research: INDEX "Skirmish AI structure" (`GAP2-31` p11-17 on borders and fronts); FAF M28 team behavior (verify).
- Checks: A2 scenarios (human ally pings → AI army arrives within 90 s; ally base raided → AI sends defenders;
  overflow shared); 2v2 human-script + AI vs 2 AI matrix: the team with the helping AI wins more than without
  (≥ 60 % of 48 games).
- Risks: pings come from humans in lockstep: they are commands, so deterministic; chat lines are client-side text from
  the intent channel, not sim state.

### A14 Roster check: every unit proven without the AI (S, prio 1; added 2026-12-24)
- Goal: one command that says, unit by unit, "it gets built, it moves, it shoots, it dies", and one battle with all of them. It takes the place of A11a / A11b as a test:
  simple, without decisions, the same result every time.
- Why (measured 2026-12-24, `coverage standard`, 7 matches, 64 s): the AI never builds 70 of the 162 blueprints that something can build (34 of 80 Cybran, 36 of 82 UEF): most of
  T3, the big ships, the experimentals, the stations. And 10 of the scenario-only keys have never fired in any scenario (scenario.md "Library").
- Must-haves, three small parts:
  1. **Drill.** For every blueprint some builder can build (the list `CoverageTotals` already makes, never a list by hand: a new unit of U6-U8 enters by itself), one small flat or
     water world: its own builder builds it with a normal build order or factory queue and the resources given; if it can move, it reaches a point; if it is armed, it destroys a weak
     target of a layer its weapon can hit, placed inside its range; then it takes damage until it dies. Read from `SimCoverage` (built / kills / died), its position and
     `SimInvariants`. Output: one line for each unit that fails, naming the step, and one summary line.
  2. **Battle.** UEF against Cybran, a few of every mobile armed unit on each side, on a map with land and water, attack-move at each other for 5 game minutes. On 1 and 4 threads the
     same hash; a save and load in the middle continues equal; its replay meets the hashes; invariants every 50 ticks (reuse what `ScenarioRunner` and `FuzzPlayer.Run` do).
  3. **Keys.** One or two scenarios for the keys never fired: the commands CancelUpgrade, DeleteWaypoint, FactoryDequeue, FactoryRepeat, RemoveEnhancement, SetSiloAuto, the events
     CloakActive and NovaxShot. CongestionDetour and CongestionReplan go to `ignored.txt` (`CongestionTests` covers them) if a scenario cannot make them fire. Then `scenario all`
     **fails** on a scenario-only key that never fires; today it only prints it.
- Commands: `Rts.Bench -- roster [uef|cybran] [--only ID]` (exit 1 = a unit failed), and one line `roster` in `check.py` `merge` and `nightly`.
- Exceptions: `tools/coverage/roster-exceptions.txt`, `id step  # reason` (for example a unit whose weapon needs a silo). A step a unit cannot have by its data (no weapon, no speed) is
  skipped by itself and is not an exception.
- Owns: `tools/Rts.Bench/Roster.cs`, `src/Rts.Sim/Testing/RosterCheck*.cs`, `tests/Rts.Sim.Tests/RosterCheckTests.cs`, the exceptions file, one or two `data/scenarios/` files, a line in
  `tools/test/check.py`. Leaves alone: `src/Rts.Sim/AI/`, the AI matrix, the lists of the coverage gate except the keys named above.
- Depends on: A1-A4 (merged). Research: none.
- Checks (acceptance, fixed before the start): all buildable units pass or are among **at most 10** exceptions with a reason; the battle's hashes are equal; the `roster` line takes
  **at most 30 s**; the values of `tools/test/reference.txt` do not move; in a test, a unit whose weapon is made harmless and one whose speed is made 0 are found and named.
- Real defects it finds: a repair of a few lines is made here with its test; the others become one line each in ROADMAP "Later". A unit is not rebalanced here.
- Limits: it proves that units work, not that they are balanced (`duelmatrix`, `BalanceSheetTests`) nor that the game is fun to play.
- Risks: the target of units with odd weapons (strategic missiles, torpedoes, anti-air only): choose it from the weapon's data, never unit by unit; if a family does not fit the rule, exception
  and go on.

**Plan (2026-12-24):** A14 wave 18, first; A9-A13 in no wave (⛔).

**Plan:** waves (ROADMAP2 section 6): A1, A3, A2, A4 wave 13; A7, A5 wave 15; A8 wave 16; A6 wave 17; A9 wave 20;
A10, A11a, A11b wave 21; A12, A13 wave 22. The rule for A8-A13 is an owner decision (WORKFLOW, 2026-11-16).

**Order and parallelism.** A1 first (its hooks touch many systems; land before track M modules multiply them). Then
A3 and A2 in parallel (different folders; A2 moves the sandbox parser). Then A4 (wires A1-A3 into tiers), then A6
and A7 in parallel, A5 any time after A4. Opponent part: A8 → A9 → A10 and A11a in parallel → A11b → A12 → A13.
Track M modules each add their coverage events and one scenario (a rule for those briefs, not a module here).

## 5. Leftovers of the first plan in this track

| Leftover (source line) | Still open? (evidence) | Module or "drop: why" |
|---|---|---|
| (k) goals unmet: stalls, finished games, tech v T1-only (HISTORY 376, AI_TUNING "Final numbers of agent (k)") | open (no AI change since, ai.md contract line) | ⛔ A10, A11a: not to be done |
| Hard on Archipelago builds few land units, drops die to home armies (HISTORY 400) | open (code unchanged since k-navy) | ⛔ A11a: not to be done |
| "The AI doesn't use stealth/cloak/EMP deliberately yet (later)" (ai.md line 101) | open (code: 0 refs to Stealth / Cloak; "Emp" hits are `IsEmpty`) | ⛔ A11b: not to be done |
| Wave 9a and gap rows G30-G33, removed 2026-11-11 (ROADMAP 361-366) | removed by the owner; **Plan:** reopened 2026-11-16; closed again by the owner on 2026-12-24 (ROADMAP2 section 3) | A8 done, ⛔ A9-A13 |
| Fixed-seed AI tests break on any movement change (HISTORY 1557, LESSONS "I test dell'IA a seme fisso") | open (`AiReachesTech2OnFixedSeed` on seed 4 by comment) | A7 (thresholds over seeds) |
| `AiVersusAiReachesCombat` clears the map props to pass (HISTORY 891) | open (test weakened, code) | A7 |
| No test flags a blueprint field no code reads (LESSONS "Un valore nei blueprint che nessun codice leggeva") | open | A1 (`BlueprintFieldUseTests`) |
| Wrecks / deposits still in the snapshot unfiltered (LESSONS "Relitti e giacimenti visibili") | open (client-side memory only) | A3 detects it; the fix belongs to track M7 (intel) |
| Pack maps do not regenerate byte-equal, cause unknown (HISTORY 1557, LESSONS "Il pacchetto di mappe") | open (docs) | A4 nightly check makes it visible; the fix to the map track |
| Golden test and `replay` of a Linux file on Windows / ARM64 (ROADMAP 538, HISTORY 1306) | open (no Windows run recorded) | A4 (a `check.py golden` mode in the release package) + Q4 |
| AI_TUNING "Archipelago needs a navy, which the AI doesn't build yet" (Standard matrices note) | stale: the navy exists since k-navy | A8 (rewrite the matrix notes) |
| Net suite "timed out waiting" flakiness (DEV_GUIDE line 246) | fixed for the load lobby; no repeat detector | A4 (net suite ×5 nightly) |

## 6. Questions for the owner

**Plan:** question 1 is answered by the owner's request itself (ROADMAP2 section 3); question 2 is decided under the
owner's rule (section 13, item 6); questions 3 and 4 are the owner questions 3 and 4 of ROADMAP2 section 14
(answered on 2026-11-16: the defaults stand).

1. **Put the AI back in the program?** The owner asked to judge whether the AI serves the tests: it serves as load,
   integration and determinism check (A4 soak, almost free), but not as coverage of new mechanics, which A1-A3 give
   cheaper. Improving it as an opponent (A8-A13) is a separate choice. Recommendation: yes to A1-A7 at once (they help
   every track); yes to A8-A13 under the new rule (acceptance number fixed before the start, one agent, at most 3
   matrix rounds, revert instead of relay), starting with A8 + A10 and deciding on the rest after A10's result.
2. **Cheating AIx difficulty** (resource / build multipliers in the lobby, labelled, off by default)? SupCom players
   expect it; it is cheap (part of A12). Recommendation: yes, multipliers only, never map vision.
3. **Unattended nightly runs** (A4 `nightly`, 30-60 min, parallel processes, uses RAM and CPU): may the machine run
   them on a timer at night (a user-level timer, no system package), or only when an agent starts them?
   Recommendation: a user timer at night, with a lock that skips the run when another session is building.
4. **A Windows check per release**: the cross-OS golden test needs one run on a Windows PC (the release zip plus one
   command). Is a Windows machine available to you a few minutes per release? Recommendation: yes, once per release;
   otherwise the cross-OS claim stays "unverified" in the docs.
5. Cut features that touch this track: none blocks it (campaign / tutorial would have used A2 scenarios, but they are
   cut; scenarios stay test and demo content only).
