# Testing instruments: mechanic coverage

`src/Rts.Sim/Testing/` holds the instruments that tell whether the game's mechanics really happen in a match: the
mechanic coverage counters (`SimCoverage`) and their report and gate (`CoverageTotals`). The bench prints and checks
them ([tools.md](tools.md) "Mechanic coverage"); the scenario runner of Roadmap 2 A2 and the soak of A4 reuse them.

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
  stations. Each value's doc comment names its hook site.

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

## Tests
`SimCoverageTests` (counters, totals, not saved / hashed, one test per hook group), `CoverageListsTests` (the gate
lists).
