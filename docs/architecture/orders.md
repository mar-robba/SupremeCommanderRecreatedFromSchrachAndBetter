# Commands and orders

How intent enters the sim: `Command`s, applied at the start of a tick, and the per-unit order queues they fill. The
client side (selection, drags, markers, notifications) is in [input-ui.md](input-ui.md).

**Contracts of this area**
- Every change to the sim from outside is a `Command` applied by `CommandSystem` at the start of a tick. That is what
  makes replays and lockstep work: they record and send command lists, nothing else.
- A new command type adds one `case` line in `CommandSystem` (a shared file: keep the edit minimal).
- The sim checks every unit of a command against the command's army.
- Every command first passes `CommandValidation.IsWellFormed` (see "Command validation"); a new command record adds
  its shape rule there.
- Enums (`OrderType` and the like) are append-only: saves, replays and the wire format store their values.
- `CommandSystem` drops orders a unit cannot take: a structure takes none except Launch (silos) and its factory
  orders, an engineering station takes only Guard, Repair and Reclaim ([economy.md](economy.md) "Engineering stations").
- `OrderSystem.LayerOf` is the one answer to "on which layer is this unit" for targeting: Orbital units always
  report `LayerMask.Orbital`, which no weapon targets ([combat.md](combat.md) "Orbital layer").

Files and top-level types of this area: [index/orders.txt](index/orders.txt) (generated).

## Command validation (`Rts.Sim/Systems/CommandValidation.cs`)
`CommandSystem.Run` drops a command whole (counted as refused by the coverage) unless `IsWellFormed(w, c)`: handle
arrays and strings present, every float finite, every enum a defined value, and the handles an `IssueOrderCommand`'s
order stores (`Target`, `Spawned`) either None (any negative index) or a slot in range whose generation is not in
the future (such a handle would alias another unit once the slot is reused; no client or AI sees a unit before it
exists, so a stale handle of a dead unit stays legal). The UI and the AI never send such commands, so no normal game
changes; the rule keeps a bad peer, a damaged replay or the fuzz player ([testing.md](testing.md)) from crashing or
poisoning the sim. What a well-formed command may still ask for (a foreign unit, an off-map point, an unbuildable
blueprint) stays each system's own check. `DebugSpawnCommand` (cheat tool, raw grid) clamps its points to the map,
spaces units by their radius (`max(2, 2r + 0.6)`) and skips a point the unit cannot take (`DebugSpawnSpot`: a cell
its layer cannot traverse, a structure footprint that is occupied or on terrain the structure could not be built on,
`NavalRules.CellBuildable`; the deposit rule is waived).

## Unit toggle commands (`Rts.Sim/Orders/GameplayCommands.cs`)

- `SetPausedCommand(Army, Units, Paused)`: the SupCom pause button, run by `PauseSystem`: factories, engineers,
  upgrades, silos and mass fabricators stop consuming and progressing, upkeep users (shields, radar) switch off; a
  structure upgrading in place pauses only the upgrade. `SetSiloAutoCommand(Army, Units, Auto)`: a missile silo's
  auto build on / off (`SiloSystem.SetAuto`, [strategic.md](strategic.md)). `SetSubmergedCommand(Army, Units, Submerged)`: dive / surface,
  run by `Submarines` (other units ignore it). Client side: the H and D toggles of [input-ui.md](input-ui.md).
  (M2) `SetEcoPriorityCommand(Army, Units, Priority)`: the economy priority (High / Normal / Low) of the army's own
  consumers (the pausable set, `EcoPriorities.Apply`); `SetFabricatorPolicyCommand(Army, Threshold)`: the army's
  fabricator auto-toggle (`FabricatorPolicy.Set`, threshold clamped to 0..0.9, 0 = off). Both: [economy.md](economy.md)
  "Priorities"; no client button yet (track I).
- (M5) `Rts.Sim/Orders/TargetPresetCommands.cs`: the enum `TargetPreset` (Default, Commander, Engineers, Structures,
  Experimentals, AntiAir; append-only) and `SetTargetPresetCommand(Army, Units, Preset)`: what the army's own units
  shoot first (`TargetPresets.Apply`, [combat.md](combat.md) "Combat model"; snapshot `UnitView.TargetPreset`, no client
  button yet: track I). `SetAutoOverchargeCommand(Army, Units, On)` (in `OverchargeCommands.cs`): the ACU's
  auto-Overcharge ([combat.md](combat.md) "Overcharge"). Both are in the fuzz player and the scenario verbs `preset` /
  `autooc` ([scenario.md](scenario.md)).
- (M6) `Rts.Sim/Orders/ToggleCommands.cs`: the enums `ToggleKind` (Shield, Intel, Jamming, Stealth, Cloak, Production;
  append-only, the value is the bit of `ToggleMask`) and `ToggleMask` (+ the derived `Dormant` bit), and
  `SetToggleCommand(Army, Units, Kind, On)`: one ability of the army's own units on / off beside Pause (FAF's
  `General.ToggleCaps`; the blueprint field `Toggles` lists the kinds a unit has, default none = only Pause; a unit
  without the kind is skipped). Run by `Toggles.Apply` ([economy.md](economy.md) "Toggles"); state
  `UnitStore.ToggleOff` (saved, an old save loads every ability on), snapshot `UnitView.ToggleOff` (I2's on / off /
  mixed button). No Weapon toggle: FAF uses it only for the Salem's land mode, ours is amphibious by its layer; holding
  fire is the fire state. Scenario verb `toggle`.

## Area commands and factory queue edits (`Rts.Sim/Orders/AreaCommands.cs`, `FactoryEditCommands.cs`)

- `AreaOrderCommand(Army, Units, Type, Center, Radius, Queue, MassOnly)` (BAR / FAF area reclaim, repair, assist,
  capture, attack; I6b's area drag): expanded ONCE when applied (`AreaOrders.Apply`, sequential in `CommandSystem`;
  targets that appear later are not added) into ordinary orders. Radius clamped to `AreaOrders.MaxRadius` (128).
  Reclaim = wrecks first, then trees / rocks (`MassOnly` = props holding mass); Repair = damaged allied units; Guard
  (= assist) = allied unfinished structures, as Repair orders that finish them; Capture = visible enemy units the
  builder may capture; Attack = visible enemy units the unit's weapons can hit. Targets sorted by (distance to the
  centre, slot index); the units that can do the type (mobile builders for the first four, armed mobile units for
  Attack; structures none) sorted by slot index; target k belongs to unit k % n, and each unit queues its own share
  first, then the others' (it helps once its share is done; a finished target is skipped by the executing system).
  Queue = false replaces the unit's orders only if it gets at least one. Validation: a defined `OrderType`, finite
  centre and radius.
- Engineer attack-move: a builder on an AttackMove order works like a patrolling one (`EngineerPatrol.ExecAttackMove`,
  [economy.md](economy.md) "Engineer patrol") and the order ends at the destination as usual (`OrderSystem`).
- `FactoryEditCommand(Army, Factories, Op, Index, ToIndex, BlueprintIndex, Count)`, `FactoryEdit` InsertFront / Move /
  SetCount (append-only): I2's queue gestures on the flat per-unit queue (`FactoryState.Queue`): insert Count ×
  blueprint at the front (after the unit being built), move one entry, set the length of the run of equal entries
  holding Index (0 removes it; removing the unit being built cancels it with a refund like `FactoryDequeueCommand`).
  Run by `FactorySystem.Edit`; a factory that cannot build the blueprint or whose queue lacks the index is skipped.
- Factory assisting factory needs no command: a Guard order (`IssueOrderCommand`) given to a factory on another
  factory of its army is kept in its own order list as the assist link ([economy.md](economy.md) "Factory assist").
- All three commands are in the fuzz player and the scenario verbs `area`, `toggle`, `queue-edit`
  ([scenario.md](scenario.md)); scenario `orders_automation`; tests `AreaOrderTests`, `EngineerAttackMoveTests`,
  `FactoryAssistTests`, `ToggleTests`.

## Orders & selection UX (wave 7b: `Rts.Sim/Orders/QueueEditCommands.cs` + `PingCommands.cs`, `Rts.Client/Input`, `UI/Alert*`, `UI/PingMarkers.cs`)

- **Queue editing (sim, sequential, one `case` each in CommandSystem):** `MoveWaypointCommand(Army, Units, From, To)`
  moves every queued Move/AttackMove/Patrol/Ferry/Unload order of those units whose group point `Order.Pos` is within
  `QueueEditSystem.MatchEpsilon` (0.05) of From (Ferry: also the drop point `Aux`; patrol `Aux` chains follow; a moved
  front order re-paths). `DeleteWaypointCommand` removes the same matches. `FormationMoveCommand(..., From, To, Facing,
  Queue)` = line formation across a right-drag: `QueueEditSystem.LineOffsets` (spacing = largest radius × 2 + 1.2,
  rows ordered by side position so paths do not cross), `Aux` = facing, and a unit that arrives turns to it
  (`StillTurning`, ≤ 60 ticks; aircraft and satellites do not turn to it). (E6) A plain group Move / AttackMove (not queued, 2+ units) gets the same arrival facing: CommandSystem
  takes the box slots from `Orders/Formations.BoxOffsets` (slots by role, facing = the order direction) and sets `Aux` on
  the units `Formations.FacesOnArrival` accepts; both line and box slots feed the virtual leader of
  [pathing.md](pathing.md) "Formations". The snapshot's `OrderView.Point` / `Aux` carry the raw group point for the markers.
- **Pings:** `MapPingCommand(Army, PingKind Alert|Move|Attack, Pos)` → `PingState` (per-world CWT, plain list, saved;
  not in StateHash), throttled 3 per army per 3 s, live 10 s, max 32. `SimSnapshot.Pings/PingCount/PingSerial` holds
  only the view army's non-enemies (observers / replays: all). Like every command they ride replays and lockstep
  (`PingTests.ReplayRecreatesThePing`, `PingNetTests`).

The client parts of that section (input, notifications) are in [input-ui.md](input-ui.md).
