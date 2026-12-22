# Scenario players: console grammar, scenario files, runner

`src/Rts.Sim/Scenario/` holds the text grammar shared by the sandbox console, the scenario runner and the bench: one
line -> one action (spawn, nuke, kill, overcharge, teleport, group...), plus the sandbox group file and its formation
layout. The client console ([sandbox.md](sandbox.md)) adds its client-only verbs (camera, panel, fog...) and runs the
actions on the snapshot; the scenario runner runs them on the world. A scenario file (`data/scenarios/*.txt`) says
"set up this, do exactly this, expect that"; the same file runs as a sim test (`ScenarioTests`), a bench check
(`scenario <file|all>`) and a client screenshot scene (`--scenario NAME [--at TICK] [--live TICKS]`).

**Contracts of this area**
- **Pure grammar.** `ConsoleGrammar` parses text into `ConsoleAction` records: no client types, no sim access, no
  randomness, invariant-culture numbers. The same line gives the same action in the console and in a scenario.
- **Roles, never ids** (hard rule 10): a unit name is matched by `BlueprintMatcher` (`faction:role`, a role, an id
  or a display name), so a blueprint rename does not break a script.
- **Scenarios only drive and read the sim.** The runner turns lines into ordinary `Command`s (sandbox commands for
  the setup verbs) sent through `Simulation.Step`, and reads the world only to pick units and judge expectations; a
  run is deterministic (same file -> same state hash) and recorded as a replay that re-simulates to the same hash.

Files and top-level types of this area: [index/scenario.txt](index/scenario.txt) (generated).

## Console grammar (`ConsoleGrammar.cs`, `ConsoleGrammar.Commander.cs`, `ConsoleGrammar.Groups.cs`, `ConsoleActions.cs`)
- `ConsoleGrammar.Verb` = name, aliases, usage, description, completion keywords and a parse `Handler`;
  `ConsoleGrammar.Table` = a verb list with `Parse(line, ctx)`, `Complete`, `Suggestions`, `HelpLines`,
  `CommandNames`, `TryGet`. `SimVerbs` = the verbs that act on the game: spawn nuke money instabuild buildanywhere ai
  kill overcharge teleport delete heal damage give complete clear victory wait group; `Sim` = their table and
  `ConsoleGrammar.Parse` its parse; `SimVerb(name)` lets another table reuse one. The client facade
  (`SandboxConsoleParser`) builds its own table: the sim verbs plus its client-only ones, in help order.
- Lines: case-insensitive, whitespace tokens ("double quotes" = one token), `#` comment. Armies are 1-based player
  numbers: `me`, `enemy`, `enemyN` / `aiN` (N-th other army), `armyN` / `pN` or a bare N, `all` (toggles, ai).
  Positions `x,z` or `x z`. `SplitScript` splits an `--exec` script on `;` and new lines.
- `ConsoleGrammar.Commander.cs`: `overcharge [army|all] [on|off]`, `teleport [army|all] [at] x,z`, the area form
  `kill [radius] at x,z` (`DefaultKillRadius` 5) -> `OverchargeAction`, `TeleportAction`, `KillAreaAction`.
  `ConsoleGrammar.Groups.cs`: `group <id> [faction] [army] [at x,z] [mirror]` -> `GroupAction` (no `at` = the next
  click in the console).
- `ConsoleActions.cs`: `ConsoleContext` (Db, LocalArmy, ArmyCount, Teams, Groups: read-only, filled by the caller),
  the `ConsoleAction` records of the sim verbs and `ParseResult` (Action or Error; both null = empty line).
- `BlueprintMatcher.cs`: name -> blueprint (exact id, `faction:role`, role of the context faction, display name,
  then prefix / substring), plus the completion candidates. `faction:commander` = that faction's commander role and
  `faction:commander+Enh` its enhanced variant (e.g. `uef:commander+PersonalTeleporter`), so a script spawns a
  teleporter or Overcharge ACU without an id.

## Scenario files (`ScenarioFile.cs`, `ScenarioFile.Body.cs`)
`ScenarioFile.Load(nameOrPath, db)` / `Parse(text, path, db)` -> the model: `Settings` (a `SkirmishSettings`),
`Victory`, `Ticks`, `Camera`, `Shot`, `Lines` (`ScenarioLine` = line number, tick, text, parsed `ScenarioStep`) and
`Expectations` (`Expectation`). A bad line throws `ScenarioParseException` whose message starts `path:line:`.
`LibraryFiles()` = `data/scenarios/*.txt` sorted; `Resolve` takes a library name, a file name or a path. Names resolve
at parse time (a unit name of an army = a role of that army's faction, else `BlueprintMatcher`), so files bind to
roles (`tank_t1`, `uef:tank_t1`) and survive blueprint changes. `#` starts a comment.
- **Header** (`key: value`, before the body): `name`, `description`, `map` (a size, or `file NAME` = a map file of the `data/maps` folder),
  `seed`, `armies` (1..16), `factions` (one per army, no `random`), `teams`, `options` (`GameOptions.Parse` spec),
  `preset`, `water`, `mass`, `energy` (start resources), `ai` (`2=hard,3` = AI armies), `victory` (on|off; sandbox
  default off), `ticks` (run length, default = the last line / expectation tick + 10), `camera` (x,z,dist) and `shot`
  (tick) for the client scene.
- **Lines** `at T: <line>` (T in ticks, or seconds `30s` = 300): the commands go into the step from T to T+1 (units
  spawned at T are active from T+1). A line is a console sim verb (`ConsoleGrammar.Sim`, local army = army 1; it must
  name a position, `wait` is refused) or a scenario verb `<verb> <army> [sel=WHAT] [near=x,z,r] [n=N] [queue] args`
  (`ScenarioVerb`): `select` (the selection that `kill`/`delete`/`heal`/`damage`/`give`/`complete` act on), `order`
  (move attack-move patrol launch teleport unload transport-to ferry `x,z [x,z]`; attack guard repair capture load
  dock reclaim `armyN/WHAT`; reclaim `x,z`; build `UNIT x,z [heading]`), `stop`, `formation move|attack-move from to
  [facing x,z]`, `firestate fire-at-will|return-fire|hold-fire`, `submerge`/`paused`/`repeat on|off`, (M2) `priority high|normal|low`, `fabpolicy T` (threshold, 0 = off), (M5) `preset default|commander|engineers|structures|experimentals|antiair`, `autooc on|off`, (M6) `area reclaim|repair|assist|capture|attack x,z R [mass]` (one `AreaOrderCommand`), `toggle shield|intel|jamming|stealth|cloak|production on|off` (`SetToggleCommand`), `queue-edit front UNIT [n] | move I J | count I N` (`FactoryEditCommand`), `giveunits
  ARMY`, `giveres ARMY mass energy`, `ping alert|move|attack x,z`, `enqueue`/`dequeue UNIT [n]`, `selfdestruct`,
  `enhance NAME`, `unenhance left|right|back`, `upgrade`, `cancelupgrade`, `waypoint-move from to`, `waypoint-delete
  at`, `cheats`, `leave ai|defeat`, `return`, `debugspawn UNIT x,z [n]`. WHAT (`UnitSelector`) = `all`, `commander`
  (the army's tracked commander only, the one assassination counts: a second ACU spawned by a line is a unit name),
  `structures`, `mobile` or unit names (comma list); no `sel=` = the last `select`. A unit name of an army binds to
  that army's faction role first (`tank_t1` of a Cybran army = the Cybran T1 bot); `spawn` lines name `faction:role`.
- **Expectations** `expect [at T|by T|from T]: <check>` (no time = at the end): `dead`/`alive ARMY WHAT`, `count ARMY
  WHAT op N`, `coverage KEY [op N]` (A1's keys, [testing.md](testing.md); a bare name = `event:`, `order:` or
  `command:...Command`; default `>= 1`), `resources ARMY mass|energy op N`, `no unit of ARMY|all outside map`,
  `invariants` (A3's `SimInvariants` clean), `winner ARMY|none`, `defeated ARMY`; `near=x,z,r` narrows a selector.
  At most one verdict each: `at` = on that tick, `by` = passes the first tick it holds, fails at T, `from` = must hold
  every tick from T, plain = at the end; plain `invariants` is checked every `SimInvariants.DefaultInterval` ticks.
  `dead` needs its selection to have matched a unit on some earlier tick (the runner notes it every tick): an absence
  before the spawn job placed the units is "never existed", not a pass (A7).

## Library (`data/scenarios/`)
32 files, all green headless and as `ScenarioTests` cases (`scenario all` about 13 s on 16 threads): tank_skirmish,
player_orders (formation, fire state, pings, queued moves, self-destruct), give_to_ally (give units / resources), island_drop (transport drop on an
island), acu_snipe (bombers kill the ACU: assassination victory), overcharge_wave, teleport_assassination,
nuke_vs_antinuke, carrier_dock (launch and dock), missile_sub, wall_siege (artillery vs walls), emp_stun,
stealth_radar, capture, reclaim_forest (engineer patrol), victory_supremacy, victory_annihilation, silo_assist_nuke
(M1: engineers assisting a nuke silo stock the missile early, the mass adjacency pairs, energy from a reclaimed unit;
a Guard order that finishes when the guarded unit is gone),
pgen_chain (M3: death weapons in a chain), weapon_rules (M4: a hull-aimed gun turns its hull to a target behind it,
DamageFriendly = false artillery splash spares own engineers), eco_priority (M2: a High shield keeps its power in an
energy stall while Normal factories slow and Low ones stop; the fabricator policy pauses and resumes a fabricator), full_share / restrictions / no_rush (M8 lobby rules: a dead commander's units go to the ally; no air built by any path; a tank held in its no-rush zone). armor_overcharge (U1: Overcharge vs a structure's armour),
radar_jammer (M7), choke_crowd (E5: 50 + 50 tanks of one army cross a 6-cell gap of a wall line head-on, every
tank reaches its side), salem_ashore (E5: a Cybran Salem walks from the sea onto an island, WalkingShipOnLand), bomber_run (E8: a bomber's separate runs on a power generator, a gunship circling one at its
standoff ring, interceptor passes, an air group), experimental_clash (A6: a Monkeylord crushes a UEF tank
column and burns a Fatboy with its beam), fa_units (A6: Broadswords vs Wailers, Hoplites and a Brick vs Mech Marines,
a Kennel's drones repair a tank); these two are replay corpus entries ([testing.md](testing.md) "Replay corpus"), smart_targeting
(M5: tanks with the Engineers target preset pass over nearer assault bots, six artillery do not all fire at one
engineer (overkill avoidance), the commander's auto-Overcharge fires by itself), orders_automation (M6: an area reclaim, an engineer attack-move that repairs on its way, a factory assisting a factory, a queue edit, an Intel toggle). Victory modes: one
file per mode (acu_snipe, victory_supremacy, victory_annihilation; sandbox = the default of the others). The library
fires 58 of the 68 keys of `tools/coverage/scenario-only.txt`; never yet: the commands CancelUpgrade, DeleteWaypoint,
FactoryDequeue, FactoryRepeat, RemoveEnhancement, SetSiloAuto and the events CloakActive, NovaxShot, CongestionDetour,
CongestionReplan
(`scenario all` prints the current list). A new file: `scenario NAME --notes` for start positions and
prop spots, `faction:role` names, a `camera` / `shot` for its client scene.

## Runner (`ScenarioRunner.cs`, `ScenarioRunner.Steps.cs`)
`ScenarioRunner.Run(file, db, stopAt = -1, checkReplay = true)` -> `ScenarioResult` (Name, Ticks, Passed / Total,
WallMs, Hash, `Failures` = `path:line: expect ...: seen at tick T` or a crash / desync, `Notes` = lines that sent
nothing, and the `Simulation`, `GameInfo` and `ReplayLog` for the client scene). Steps: `GameSetup.CreateSkirmish`,
`SandboxSystem.Enable` (victory from the header) before the first step, then per tick the due lines -> commands
(`RunState.Execute`: console actions as the client sandbox controller sends them, scenario verbs as a player's
commands, units picked in store order, a target = the nearest of its set), `ReplayRecorder.BeforeStep` -> `Step` ->
`AfterStep`, expectations judged (`RunState.Check` / `Holds`). At the end the replay is decoded and re-simulated: a
hash mismatch is a failure. `stopAt` stops early (open expectations are not judged).

## Client scene and bench
`ScenarioHooks` (in `ScenarioRunner.cs`) is an `ITickHooks` wrapper that keeps a run going in a live session: before
each step `RunState.Due` adds the due lines' commands, after it `Check` judges the expectations, and `Hold` stops the
runner at `HoldAt`. The client `--scenario NAME [--at TICK] [--live TICKS]` ([client.md](client.md) `ScenarioScene`) uses it after a
headless run to TICK - 10 (`--live N`: TICK - N, and `--shot-tick` captures then run at 1x); the bench `scenario <file|all>` ([tools.md](tools.md) "Scenario") runs files headless.

## Sandbox groups (`SandboxGroups.cs`, `GroupLayout.cs`)
The group file format and the formation rules are in [sandbox.md](sandbox.md) "Sandbox groups": `SandboxGroupFile`
loads `data/sandbox/groups.json`; `GroupLayout` (pure, deterministic) places a group's units and turns them into
1-unit `SandboxSpawnCommand`s.

## Tests
`Rts.Sim.Tests`: `ScenarioTests` = one `[Theory]` over the library (each file green: expectations, invariants, replay;
trait `slow`, so `check.py fast` skips it and `merge` runs it)
plus parser and runner unit tests (file:line errors, selectors, ticks, a failed expectation, determinism).
`Rts.Client.Tests`: `SandboxConsoleTests`, `SandboxGroupConsoleTests`, `OverchargeUiTests`, `TeleportUiTests` parse
through the client facade (sim and client verbs); `SandboxGroupSpawnTests` the file and the layout.
