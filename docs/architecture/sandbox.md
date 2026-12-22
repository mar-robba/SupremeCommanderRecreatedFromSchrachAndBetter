# Sandbox mode

Spawn anything, cheats, nukes, any-army control: the sim commands, the side panel, the console and the `--exec` script.

**Contracts of this area**
- Sandbox actions are `SandboxCommand`s, applied at the start of a tick like every command (deterministic,
  replay-safe) and ignored in a normal game.
- The sandbox nuke is a real strategic missile launched through `StrategicApi`.
- The console grammar is the sim's `ConsoleGrammar` ([scenario.md](scenario.md)); `SandboxConsoleParser` (client) is
  a facade that adds the client-only verbs. Both are pure (no raylib) and unit-tested.
- Unit groups are data: `data/sandbox/groups.json` (format in "Sandbox groups"), read by the client only; a group is
  placed as ordinary 1-unit `SandboxSpawnCommand`s, so it needs no sim change and no save / replay / net format.

Files and top-level types of this area: [index/sandbox.txt](index/sandbox.txt) (generated).

## Sandbox mode (`Rts.Sim/Systems/SandboxSystem`, `Rts.Client/Sandbox`)
- Sim: `SandboxSystem.Enable(world)` (called by `GameSession.CreateSimulation` when `GameConfig.Sandbox`) turns the
  `SandboxCommand`s on (`Orders/SandboxCommands.cs`; ignored in a normal game): batched spawns (250 units/tick, square
  spiral, structures on free footprints, aircraft and satellites on any in-bounds cell), per-army toggles (infinite resources, instant build, build anywhere),
  AI on/off + difficulty at runtime, victory on/off (off = `WinningTeam` stays -1), unit actions (kill, delete, heal,
  damage, change owner, finish), clear area, nuke. `SandboxSystem.Nuke` launches a REAL strategic missile
  (`StrategicApi.LaunchNuke`, free) from the army's nearest strategic silo, else its commander, else the map edge
  nearest its start position (`NukeLaunchSite`): same flight, global launch warning, anti-nuke interception, shield
  knock-down and crater as a silo launch. `SandboxNukeCommand.Instant` (`nuke instant`) = `NukeInstant`: the same
  strategic detonation right away (`StrategicApi.Detonate`, rings 30/70 000 + 40/500), no missile. Instant build also
  fills silo stockpiles (`SiloSystem.InstantStockpile`), so with money + instabuild a silo nuke is ready at once. Like every command
  they are applied at the start of a tick: deterministic and replay-safe. `SimSnapshot.Sandbox` = immutable `SandboxStatus`.
- Client: `SandboxController` (owned by `GameSession`, null outside sandbox) = side panel (`SandboxPanel`, F9) +
  console (`SandboxConsole`, F10 or the key left of 1) + map tools (`SandboxTool`: spawn, group, nuke, blast, clear…)
  + `--exec` script. Panel and console both produce `ConsoleAction`s (`ConsoleActions.cs`) run by
  `SandboxController.Execute`. The panel (`SandboxPanel.cs`: title row, ARMY row = target army of spawns, groups,
  cheats and "Give", tab row `SandboxPanelTab` Units | Groups | Tools, layout) has one partial file per tab:
  - Units (`SandboxPanel.Units.cs`): the catalog `SandboxCatalog.cs` (pure: every non-variant blueprint in exactly one
    `CatalogKind` — Commanders (+ SCUs, engineers), Land (+ mobile shields), Air, Naval, Economy, Factories, Defense,
    Strategic (shields, silos, missile defense, artillery installations), Experimental — and one tier 1-3 / 4 =
    experimental, from blueprint data only; `Query(faction, kind, tier, search)`, every search word in name or id;
    (I4) the unit database's filters use it too, input-ui.md "Unit card and unit database").
    Chips: faction ("Army's" = the target army's faction, default; one per faction; "All" = every faction, then each
    cell shows its faction name in the faction colour and a faction-colour stripe), kind (All + 9), tech (All, T1-T3,
    EXP); search box (Enter = arm the first match); spawn count 1/5/10/25/50/100 + Site (unfinished). Results = a
    2-column grid of cells (strategic icon, army-colour bar, tier, name without "T2 "); hover = the build tooltip + id,
    faction, kind; click = arm the spawn tool. A Recent strip keeps the last 8 picks.
  - Groups (`SandboxPanel.Groups.cs`): faction chips ("Army's" default, or a fixed faction), "Mirror for enemy" toggle,
    section chips (All + each section), the list with section headers, one row per group (units, total mass; groups of
    another faction dimmed); hover = description + composition by row; click = arm the Group tool (click again = off).
  - Tools (`SandboxPanel.Tools.cs`): cheats per army, enemy AI + difficulty, game speed, actions on the selection,
    NUKE (missile) / Blast (instant) / clear tools, VIEW → Hitbox (the hitbox overlay, rendering.md "Hitboxes from the
    models"; owner session 2026-12-16).
  Layout: right side, from under the perf overlay row (F8); the Units and Groups tabs reach down to a margin above the
  screen bottom when nothing is selected, else (and the Tools tab always) the panel ends above the HUD's 172 px
  bottom row (whose build panel then reaches the bottom-right corner). Panel state (tab, filters, search, recent,
  mirror, group faction) lives in the panel object for the session and is never saved.
  Groups (`SandboxController.Groups.cs`): `LoadGroups` at start (a broken file = a console error line, no groups),
  the Group tool (one left click places, Shift keeps the tool, right click / Esc stops) with a 3D outline that follows
  the mouse (a circle per mobile unit, the footprint per structure, RED where the terrain cannot take the unit), and
  `PlaceGroup`. The faction is the asked one, else the target army's, else the group's own. Mirror: a copy for the
  enemy (the first other army; Local when the target is an enemy) in that army's own faction, ahead of the group
  (`GroupLayout.MirrorOrigin`) and facing back; when under 95% of its units can stand there it tries 7 angles × 3
  distances and keeps the best. Console (`ConsoleGrammar.Groups.cs`, [scenario.md](scenario.md)): `group <id> [faction] [army] [at x,z]
  [mirror]` (without `at` = arm the tool), `groups` (list ids), `panel units|groups|tools` (open a tab).
- (Track C, C2) CAD tab (`SandboxPanel.Cad.cs`, `SandboxPanelTab.Cad`, `SandboxCadEntry`): one row per asset of `data/models/cad/` (name, pieces, vertices, the blueprint drawn with it); a click arms the spawn tool like the Units tab with the blueprint whose shape is `cad:NAME`, else the manifest's `standIn` after `UnitModels.SetSwap(standIn, "cad:NAME")` (this run only). Console: `cad` (`CadListAction`, the same rows as text), `panel cad`. (C3) Clips, client only (`SandboxController.Cad.cs`): under a model's row one button per clip (a loop), Hold / Go on, Stop, and the clip time; they act on the selected units drawn with that model, on all of them (those to come included) when none is selected. Console `cad clip NAME [T]` (T = held at T s; every model that has the clip) and `cad stop` (`CadClipAction`). Both go through `PlayCad` → `RequestClip` (pure, `CadDebugTests`) → `CadAnimator.Play`; they end a `--cad-clip`; an unknown clip is refused with the list. Game time: a request made in a pause shows after it.
  Commander tests: `ConsoleGrammar.Commander.cs` (sim, [scenario.md](scenario.md)) parses `overcharge [army|all] [on|off]`, `teleport [army|all]
  [at] x,z` and the area form `kill [radius] at x,z` (`DefaultKillRadius` 5) into `OverchargeAction`,
  `TeleportAction`, `KillAreaAction`; `SandboxController.Commander.cs` (`ExecuteCommander`) runs them: Overcharge
  on/off for every commander of an army, teleport orders for the ones with a teleporter, and kills every unit in the
  area of the current snapshot (with wrecks and death effects).
- Any-army control: in sandbox the player can select and order units of every army (`Input/ArmyCommands.cs` splits
  each command into one per owning army, since the sim checks every unit against the command's Army). Panel
  actions work on enemy selections; `--select any:<id>` selects another army's unit at start. Change owner uses
  `UnitTransfer` (same as capture).
  `SandboxConsoleParser` (the client verbs fog reveal speed pause camera help groups panel console cls, plus the sim
  verbs of `ConsoleGrammar`) and `BlueprintMatcher` are pure (no raylib) and unit-tested in `Rts.Client.Tests`.
  While a sandbox text field has focus: `SelectionController.InputBlocked`, camera input off, debug/fog/build hotkeys
  skipped; F9/F10 effect debug keys are disabled in sandbox (`EffectsRenderer.DebugKeysEnabled`).
  `PlacementGrid.IgnoreDeposits` mirrors the local army's build-anywhere. `InGameScreen` skips the end of game unless
  victory is on. Entry points: main menu "Sandbox" (skirmish setup with an "Enemy AI" switch, default off), `--sandbox`,
  `--exec "cmd; cmd"` (implies `--sandbox`; `wait <frames>` for screenshots).
- Nuke visuals (ONE effect for every nuke: silo missiles, sandbox missiles, sandbox instant blasts): `EffectKind.Nuke`
  → `Rendering/NukeFx.cs` (self-contained, owned by `EffectsRenderer`: `Spawn` on the event, `Update`/`Build` in the
  particle pass, `DrawOverlay` = 2D screen flash right after `EndMode3D`, strength by on-screen/camera distance, none
  for far off-screen blasts): flash, draped shockwave/dust rings, fireball, mushroom cloud (private sorted smoke-puff
  pool), sparks/debris, scorch decal (90 s). Sound: ONE map-wide synthesized `SoundId.NukeExplosion`
  (`GameAudio.Strategic.cs` `PlayNuke`, ≈1/distance with a floor).

## Sandbox groups (`data/sandbox/groups.json`, `Rts.Sim/Scenario/SandboxGroups.cs`, `GroupLayout.cs`)
- File (`SandboxGroupFile`, JSON with comments and trailing commas allowed; `SandboxGroupFile.Load`, `DefaultPath`):
  `{ "Version": 1, "Groups": [ { "Id", "Name", "Section", "Description", "Faction"?, "Packed"?, "Entries": [ { "Role"
  | "Unit", "Count", "Row" } ] } ] }`. `SandboxGroup` / `SandboxGroupEntry`: `Role` = a faction role
  (`FactionRoles`), resolved per faction and skipped when the faction has none; `Unit` = an exact blueprint id
  (skipped when unknown); `Row` 0 = front line. `Faction` set = the group is offered for that faction only. `Packed` =
  structures touch (adjacency bonuses). Sections show in the order they first appear. 24 groups in 6 sections
  (Armies, Air, Navy, Economy, Base & defense, Test targets). Adding one: DEV_GUIDE "Adding a sandbox group".
- Formation (`GroupLayout`, pure, deterministic, unit-tested): mobile units stand in lines by row (row 0 toward the
  facing), side by side with a spacing from their radius (experimentals get more room), long rows wrapped; the block
  is centred on the click. Structures form an axis-aligned block on whole build cells (the sim's snap keeps them in
  place), one line per row with a one-cell lane between lines (none when `Packed`, or for walls), behind the mobile
  units (`BlockGap` 6). `GroupLayout.Commands` = one finished 1-unit `SandboxSpawnCommand` per placement. The group
  faces the map centre from the click (no drag to turn it).
- Known limits: the sim's spawn turns every spawned unit toward the map centre (`SandboxSpawnCommand` has no heading),
  so units match the formation's facing only by that rule; a unit or structure the terrain cannot take (water,
  cliffs) is moved by the sim's spawn spiral or dropped, so a structure block next to a river can come out scattered
  (the preview shows those red); groups hold no mass extractors (they need deposits).
- (Track C, G1b) The CAD tab lists every model folder and loads none: a click reads the model on a worker, then arms the spawn tool. With `--cad-test` a row
  is the model's test unit `cadtest_NAME` (rendering.md "CAD models").
