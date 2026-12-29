# Testing instruments: mechanic coverage, fuzz player, sim invariants

`src/Rts.Sim/Testing/` holds the instruments that tell whether the game's mechanics really happen in a match: the
mechanic coverage counters (`SimCoverage`) and their report and gate (`CoverageTotals`), and the robustness instruments:
a fuzz player that sends random valid and invalid commands of every type (`FuzzPlayer`), a whole fuzz run with hash
checks (`FuzzPlayer.Run`) and an invariant checker of a running world (`SimInvariants`). The bench prints and checks
them ([tools.md](tools.md) "Mechanic coverage", "Fuzz"); the scenario runner of Roadmap 2 A2 and the soak of A4 reuse them.
The golden replay corpus (`ReplayCorpus`, A6) says which behaviours a sim change moved.

**Contracts of this area**
- **Coverage never changes results.** The counters are never read by sim logic, are not part of `StateHash`, and are
  not saved: the per-world table is `[NoSave]` (a loaded game or a replay counts from zero). A hook only increments.
- **Order-free sums.** Every increment is an `Interlocked` add on a per-world `int` array, so a hook may sit in a
  `Par.For` body and the totals are the same with any thread count. Hooks fire at the moment an event happens
  (a shot, a hit, a completed order), never per unit per tick in a parallel loop; per tick only for work that is
  itself per tick in a sequential system (a builder assisting, an experimental crushing), or once per pass with the
  OR of what a sequential loop saw (stealth / cloak). One exception: `WalkingShipOnLand` counts in the parallel
  movement loop, but only for a walking ship on dry ground (a float compare for every other unit). Perf budget of
  the bench `2000 300`: < 1 % (measured A/B against main: below the run-to-run noise).
- **A new mechanic adds its event ids** (ROADMAP2 section 8 rule 1): append values to `CoverageEvent` (append-only:
  reports and the gate lists name them), hook each with one line where the mechanic does its work, add a test that
  spawns, acts and asserts the counter (`SimCoverageTests`), and list the new keys in exactly one of the gate lists.
  A new `OrderType` value or `Command` record becomes a key by itself and must be listed too.
- **Fuzz and invariants never change results.** Nothing in the sim calls them: a run that does not use them is
  unchanged. `SimInvariants.Check` is read-only (a fuzz run with checks every 50 ticks meets its replay's hashes).
- **A new `Command` record gets a fuzz kind** (`FuzzPlayer.KindNames` (`Kinds` = its length), one weight in each of the
  two weight arrays (the static constructor throws on a mismatch), a case in `FuzzPlayer.Commands.cs`)
  and its shape rule in `CommandValidation` ([orders.md](orders.md) "Command validation").

Files and top-level types of this area: [index/testing.txt](index/testing.txt) (generated).

## Counters (`SimCoverage.cs`, `SimCoverageEvent.cs`)
- `SimCoverage.Of(world)`: per-world counters in a `ConditionalWeakTable<SimWorld, SimCoverage>`, created on first
  use: `Events[CoverageEvent]`, `OrdersIssued[OrderType]` / `OrdersFinished[OrderType]`, `CommandsApplied` /
  `CommandsRefused` by command record name (CommandSystem is sequential, so these are plain dictionaries, never
  iterated by the sim), and per blueprint index `Built` (construction finished, or a structure upgraded into it) /
  `Kills` (the killer's blueprint) / `Died`. An issued order counts once per `IssueOrderCommand` (however many units
  it names); a finished one counts per unit, for every order an executing system popped, also the ones the sim
  queues itself (a released unit takes its factory's orders, a patrol leg), so finished can exceed issued.
- Hook helpers (one line at the site): `Hit(w, event)`, `OrderIssued(w, type)`, `OrderFinished(w, queue)` (before
  the `Pop` of the system that executes the order: done or impossible; a Stop / replace is not counted),
  `Command(w, command, applied)`, `Fired(w, WeaponKind)`, `Completed(w, bp)`, `Upgraded(w, enhancement, targetBp)`,
  `Killed(w, victim, killer)`, and for
  the sequential merges `Shot` (weapon kind, Overcharge, an orbital shooter = Novax), `Impact` (unit / wall / ground /
  shield / torpedo hit, nuke detonation), `Stealth(w, bits)`, `Defeated(w)` (army defeated + the victory rule).
- `CoverageEvent` groups: construction, combat, strategic, transport, naval, intel, commander, game options, pings,
  stations; values after the stations (E5 crowd movement: `CongestionDetour`, `CongestionReplan`) report as "new
  mechanics". Each value's doc comment names its hook site.

## Report and gate (`SimCoverage.Report.cs`)
- `CoverageTotals.Add(coverage, blueprints)` sums worlds (a matrix of matches) by key: `event:<CoverageEvent>`,
  `order:<OrderType>` (issued), `order:<OrderType>:finished`, `command:<record name>` (applied; refused counts are
  kept apart and not gated); per blueprint id built / kills / died; per faction the blueprints some other blueprint
  can build (for the "never built" list).
- `AllKeys()` is the gate's universe: every event, every order type but `None` (issued and finished), every concrete
  `Command` type of the sim assembly (reflection).
- `FormatTable()` = one line per group (fired / total, the keys that never fired) and one "never built" line per
  faction; `ToJson()` = the same data as JSON; `ReadList(path)` reads a gate list (`key  # reason` per line);
  `MissingRequired(keys)` = the required keys that stayed 0.
- The gate lists are `tools/coverage/required.txt` (must fire in the coverage matrix), `scenario-only.txt` (needs a
  scripted scenario, A2) and `ignored.txt` (never gated, each with its reason). `CoverageListsTests` checks that
  every key of `AllKeys()` is in exactly one list and that no list names an unknown key.
  Keys of lobby options the default-option matrix never sets (M8: `FullShareTransfer`, `NoRushHeld`,
  `RestrictedBuildRefused`) are scenario-only (full_share, no_rush, restrictions); `NoRushTargetDropped` is ignored (unit-tested).

## Fuzz player (`FuzzPlayer.cs`, `FuzzPlayer.Commands.cs`)
`new FuzzPlayer(army, seed, mode)`; `Next(w)` returns one command (or null), `Generate(w, n, list)` appends n. Only
`DetRandom`, so a seed gives the same commands. Kinds 0..33 = the 34 command records (`KindNames`), weighted per mode:
`Plausible` (own units, legal targets and blueprints, points on the map: a long game that keeps playing), `Invalid`
(armies -1 / out of range, enemy / dead / stale (generation +-1) / free-slot / out-of-range / negative handles, empty
or 200-long handle arrays, points NaN / Inf / off the map / 1e30, any order type for any unit (a teleport without a
teleporter, a launch from a non-silo, an unbuildable blueprint), unknown or not installable enhancements, enum values
out of range, waypoint edits at points no order has, counts 0 / negative / `int.MaxValue`, amounts NaN / Inf / negative), `Mixed`
(`InvalidShare` = 30 % invalid). `ForeignArmy` = invalid commands may carry another valid army (lockstep peers only);
`SpareCommander` keeps the commander alive (no self-destruct / give of it) so a run lasts. `PlayerLeft` only for
armies that do not exist. `Generated[kind]` and `InvalidCount` count what was sent. The headless lockstep peer of
the net suite sends its random commands through it (`HeadlessPeer.IssueRandom`, field `FuzzMode`, default Plausible).

## Fuzz run (`FuzzPlayer.Run.cs`)
`FuzzPlayer.Run(db, seed, ticks, players, map, mode, onCheck)`: a skirmish without AI, one fuzz player per army
sending 2 commands a tick, recorded by a `ReplayRecorder` like a game. Every 50 ticks `SimInvariants.Check`; at two
random ticks save → load → the same `StateHash`, and still the same 300 ticks later (the loaded copy gets the same
commands); at the end the replay re-simulates the run and must meet every recorded hash and the final one. It stops
at the first crash, broken check or mismatch; `RunResult.Replay` is the run so far (after a crash it ends at the
crashing tick, so re-simulating it crashes there). Deterministic: the same arguments give the same run.

## Roster check (`RosterCheck.cs`, `RosterCheck.Battle.cs`)
Proof without the AI that every unit works, in place of an AI matrix (bench `roster`, `check.py` line `roster`). The
list is every blueprint some blueprint can build, as `CoverageTotals` makes it: a new unit enters by itself, and
builder, world and target come from the data, never from a unit id.
- **Drill**, one small world per blueprint (left half land, right half water), side by side: `built` by its own builder
  with a normal build order or factory queue, resources topped up; `moves` to a point; `shoots` (a kill or damage on a
  weak target of a layer the weapon hits; missile defence must stop a missile, and then, with no missile left in the
  air, the unit's guns take the same shot); `dies`; `invariants`. A step a unit
  cannot have by its data (no weapon, no speed) is skipped. Exceptions: `tools/coverage/roster-exceptions.txt`,
  `id step  # reason`; one that passes again is a failure too.
- **Battle** (only without filters): the first faction against the second, two of every mobile armed unit, a Lakes
  map, attack-move (ships at a point on water), 3000 ticks: the same hash on 4 and 1 threads, save → load in the middle
  continues equal, the replay meets its hashes, invariants every 50 ticks, and somebody must have died.
- Limits: it proves that units work, not that they are balanced. Each drill has `Par.MaxThreads` = 1.

## Sim invariants (`SimInvariants.cs`, `SimInvariants.Fog.cs`)
`new SimInvariants(fogArmy).Check(w)` → `InvariantReport` {`Tick`, `Failures`, `Expected`, `Stuck`, `Ok`}, each
`InvariantFailure(Name, Detail, Count)` names the first offender. Off by default: callers check every
`DefaultInterval` = 50 ticks. Names: `unit.position.finite`, `unit.velocity.finite`, `unit.health.finite`,
`unit.health.max` (≤ veterancy max health), `unit.inside.map` (air margin 40; carried units skipped),
`unit.layer.cell` (a complete mobile surface unit has a cell its nav layer can traverse within 3x3), `handle.range`
and `handle.generation` (stored order targets, Build's spawned unit, weapon / builder targets, factory current: None,
or a slot in range whose generation is not in the future), `order.finite`, `queue.orders.bounded`,
`queue.factory.bounded` (2000), `projectile.finite`, `army.resources.finite`, `army.storage.range`,
`overlap.structures` / `overlap.ships` (centres closer than 0.5 x the sum of the radii), `fog.enemy.unit` (the
snapshot written for `fogArmy` holds no enemy unit it cannot see; the check puts back the cosmetic effect list the
writer drains). `fog.prop` (no prop of a cell the army never explored, (M7) Intel/PropFog). Expected failures (listed, never failing a run): `overlap.ships.edge`
(an overlapping pair with a ship within its radius + 1 of the map edge: the clamp to the map undoes the separation push).
`Stuck`: units with a Move order and no progress for 60 s (listed, not failed). The instance keeps the stuck tracking
between checks (not saved: a test instrument).

## Cross-OS check (`CrossOsCheck.cs`)
(E12) The cross-OS proof without a test runner, so a packaged build can run it (client `--verify-golden`,
`--verify-replay FILE`): `GoldenGame` is the fixed golden game (AI Hard UEF vs Normal Cybran on a generated 256 map
plus a mixed brawl, 600 ticks, fixed blueprint ids on purpose so a faction role change cannot move it) with the golden
terrain / state hashes as constants; `RunGolden` runs it on `GoldenThreads` (2) threads and prints `GOLDEN: in sync`;
`VerifyReplay` re-simulates a replay against its recorded hashes (`REPLAY: in sync` / `DESYNC at tick T`). Exit codes
0 / 1 differs / 2 cannot run. `CrossOsDeterminismTests` asserts the same game; the desync naming for a live game
(sub-hashes, dumps, `Rts.Bench -- desync a b`) is in [multiplayer.md](multiplayer.md) "Desync naming".

## Replay corpus (`ReplayCorpus.cs`, `ReplayCorpus.Facts.cs`)
(A6) When a sim change moves the reference hash, the corpus says *which* behaviours moved. Twelve short recorded
scenario runs (46-121 s of game), one per mechanic group, in `tests/Rts.Sim.Tests/Fixtures/replays/`: `corpus.txt`
lists `name | group | max ticks` (the name is an A2 scenario of `data/scenarios/`); per entry `NAME.corpus` = the
command log (the standard replay container, `SaveGame.EncodeReplay`, with no initial state and no build / date
fields, ~3 KB) and `NAME.facts.txt` = `key value` lines: format version, entry, group, math version, the scenario
file's hash, final tick, `hash` (`StateHash`), `part.<system>` (the 14 E12 sub-hashes, `StateHashParts`), the winner,
per army `alive`, `structures`, `built`, `lost`, `killed`, `mass_spent`, `mass_collected`, and the nonzero
`SimCoverage` event counts. `Resim` rebuilds the world from the scenario file (`GameSetup.CreateSkirmish` +
`SandboxSystem.Enable(w).Victory`), feeds the recorded commands tick by tick, notes the first recorded hash tick that
differs, and reads the facts (`Facts.Of`): a stored initial state would be refused after any save-layout or blueprint
change, and every entry would then say only "rebless". Read-only over the sim: no state of its own.
`Check` gives a `Verdict`: moved or not, the named facts that moved (`key old -> new`), the systems whose sub-hash
moved, the first differing tick, whether the scenario file was edited; another math version, a log that no longer
decodes or a facts file of another format is an `Error` with the rebless command, never a crash. `Record` plays the
scenario (`ScenarioRunner.Run`), strips the log and writes the facts of its re-simulation (the same path as the check).
Bench `corpus check|record` and `tools/test/rebless.py` drive it ([tools.md](tools.md) "Replay corpus");
`ReplayCorpusTests` (a `[Theory]` per entry, ~5 s Debug for all, in every sim tier) prints the verdict's report on a
mismatch. Rule: a module that moves the reference values runs `rebless.py` in its re-baseline commit and names the
moved entries in its report (DEV_GUIDE "Tests").

## Tests
`RosterCheckTests` (a few drills, two runs agree, a harmless and a motionless unit are named with their step, the drill
list is the buildable list), `ReplayCorpusTests` (every entry re-simulates to its facts; an old math version / a garbled log give the rebless
message; a moved fact is named with its system and numbers; every group present within the size budget), `CrossOsCheckTests` (a recorded replay verifies in sync, a missing file cannot run), `SimCoverageTests` (counters, totals, not saved / hashed, one test per hook group), `CoverageListsTests` (the gate
lists), `FuzzTests` (two short fuzz runs, every kind generated, every concrete `Command` record a kind, the checker read-only and catching broken units, one
regression test per command-validation fix the fuzz campaign made).

Helpers (A7): `TestWorld` (`tests/Rts.Sim.Tests/TestWorld.cs`) is the one fluent builder of a test world: flat or
height-function terrain with water / cliff stamps (`Flat`, `Heights`, `Water`, `Cliff`) or a generated skirmish
(`Skirmish`), armies by faction, spawns by `faction:role` spec (`Bp` resolves roles through `FactionRoles`, never a
hard-coded id) or blueprint id, `Run` / `RunTo` / `RunUntil`, event asserts through the coverage counters
(`AssertFired` / `AssertNotFired` read `SimCoverage.Of(w).Events`), `ClearProps`, and the round trip any test can end
with (`SaveAndLoad`, `ContinueBoth`, `AssertSaveRoundTrip`: save, load, continue both copies, compare bytes and state
hashes). `TestUtil`, `EconomyTestUtil`, `PathTestUtil` and `PersistenceTestUtil` are thin forwards to it.
`TestWorldTests` tests the helper. Timing tests assert ratios against a baseline of the same run, never absolute wall
times (DEV_GUIDE "Tests"). `AiSeedMatrixTests` (`Category=soak`, `[SoakFact]` = skipped unless `RTS_SOAK=1`; check.py
mega line `ai seeds`) plays seeds 1-8 per AI check (tech 2, combat and dry plains, island navy and drops) and asserts
a measured threshold; the single-seed AI tests stay in the suite as smoke tests.
