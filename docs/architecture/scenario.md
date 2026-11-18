# Scenario players: console grammar, scenario files, runner

`src/Rts.Sim/Scenario/` holds the text grammar shared by the sandbox console, the scenario runner and the bench: one
line -> one action (spawn, nuke, kill, overcharge, teleport, group...), plus the sandbox group file and its formation
layout. The client console ([sandbox.md](sandbox.md)) adds its client-only verbs (camera, panel, fog...) and runs the
actions on the snapshot; the scenario runner runs them on the world.

**Contracts of this area**
- **Pure grammar.** `ConsoleGrammar` parses text into `ConsoleAction` records: no client types, no sim access, no
  randomness, invariant-culture numbers. The same line gives the same action in the console and in a scenario.
- **Roles, never ids** (hard rule 10): a unit name is matched by `BlueprintMatcher` (`faction:role`, a role, an id
  or a display name), so a blueprint rename does not break a script.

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
  then prefix / substring), plus the completion candidates.

## Sandbox groups (`SandboxGroups.cs`, `GroupLayout.cs`)
The group file format and the formation rules are in [sandbox.md](sandbox.md) "Sandbox groups": `SandboxGroupFile`
loads `data/sandbox/groups.json`; `GroupLayout` (pure, deterministic) places a group's units and turns them into
1-unit `SandboxSpawnCommand`s.

## Tests
`Rts.Client.Tests`: `SandboxConsoleTests`, `SandboxGroupConsoleTests`, `OverchargeUiTests`, `TeleportUiTests` parse
through the client facade (sim and client verbs); `SandboxGroupSpawnTests` the file and the layout.
