# Economy, construction, factories, upgrades

The SupCom flow economy and everything that spends it: construction, factories, in-place upgrades, adjacency, pause,
capture, wrecks and reclaim, engineer automation.

**Contracts of this area**
- Pay first, then progress. A consumer sets its request in tick T; `EconomySystem` grants `request × Efficiency` in
  tick T+1; the work applied is scaled by the same `Econ[i].Efficiency`, so resources spent always equal work done.
- Every upkeep consumer (radar, shields, energy weapons) reads `Econ[i].Efficiency`.
- Per-army sums are per-chunk partial sums merged in chunk order (determinism).
- An in-place upgrade keeps the slot and the `UnitHandle`, so selections, AI references and queues survive.
- An engineering station is a structure with a `Station` block and build power (`UnitBlueprint.IsStation`): it works
  through the engineers' `ConstructionSystem.Work` / `ReclaimProp` (same pay-first path, same stall ratio), never moves,
  and takes only Guard, Repair and Reclaim orders (CommandSystem drops every other order type for it).
- "In range" of a station = the target's EDGE within `Station.Radius` of the station center
  (`ConstructionSystem.RangeBase` returns the radius in place of the engineer base range 5).

Files and top-level types of this area: [index/economy.txt](index/economy.txt) (generated).

## Economy model (SupCom flow economy) — `Rts.Sim/Economy/`
- **Production/upkeep** come from blueprints: complete, non-`Paused` units produce `ProductionMass/Energy` and pay
  `MaintenanceEnergy`. Units with upkeep (mass extractors) have their production scaled by energy efficiency.
  Storage max = sum of `StorageMass/Energy` of complete units (the commander gives 650/4000; games start full).
- **Requests**: consumers set `Econ[i].MassRequest/EnergyRequest` (per second) during tick T. `EconomySystem` (tick
  T+1, before consumers) sums everything per army (per-chunk partial sums merged in chunk order), computes
  `efficiency = min(1, (stored + income·dt) / (demand·dt))` per resource, writes `Econ[i].Efficiency` (min over the
  resources that unit requested, 1 if none) and deducts exactly `request × Econ[i].Efficiency`.
- **Pay first, then progress**: builders store the requested work in `Builder[i].PendingWork`; ConstructionSystem
  applies it at T+1 scaled by `Econ[i].Efficiency`, so resources spent always equal work done. Assisting builders
  reserve work on the target (`Builder[target].ReservedWork`) so they never overshoot. Any upkeep consumer
  (radar, shields, energy weapons) should read `Econ[i].Efficiency`.
- **Construction** (`ConstructionSystem`, sequential): front Build/Repair/Reclaim order of engineers/commander, and
  Guard = assist (factory's current unit, an engineer's site, finish a site, repair, or a missile silo's stockpile,
  `BuilderMode.Stockpile`, [strategic.md](strategic.md)). Build range = 5 + target
  half size (+2 commander). Mex/hydro sites snap to the nearest deposit within 4. Same unfinished allied structure
  already at the site → assist; otherwise invalid placement → order dropped. Own units are pushed out of a new
  footprint. `Order.State/Spawned` hold the site handle (Build) or the prop handle (Reclaim of a prop).
- **Factories** (`FactorySystem`): front of `Factory.Queue` is spawned inside as `UnderConstruction`; on completion it
  gets a copy of the factory's order queue (rally) or a short move. Repeat re-appends; Dequeue of the item in progress
  cancels it with a refund; factory death kills the unfinished unit. (M6) Queue edits (`FactoryEditCommand` →
  `FactorySystem.Edit`: insert at the front, move an entry, set a run's count; the entry being built stays first,
  count 0 on it cancels with a refund): [orders.md](orders.md) "Area commands and factory queue edits".
- **Factory assist** (M6, SC1 / FAF): a Guard order in a factory's own order list on another complete factory of its
  army is the assist link (`FactorySystem.AssistedFactory`: the first such order; no saved field, the link is the
  order). An idle assisting factory queues one copy of the assisted factory's current item (else its queue front) if
  it can build it and the lobby restrictions allow it (`CopyAssisted`, coverage `FactoryAssistCopied`); its units
  take the assisted factory's rally orders, and the link order itself is never handed to a unit as a rally order (no
  rally copied = the usual short exit move).
  **Drive-out** (`FactoryExitMotion`): a finished surface unit starts at the factory center and, while
  `Move.LeaveTime > 0` (cap 8 s), MovementSystem steers it straight to `Move.FactoryExit` (front, else first free side; a side with a parked unit
  — no move goal — on its exit lane is used only if every open side has one)
  across the factory's own blocked footprint; then it repaths to its rally. Aircraft take off from the pad (spawned
  at ground height, they climb). Mobile factories (Fatboy) drop units straight at their back (no drive-out, no rally).
- **Adjacency** (`AdjacencyRules` = FA's table, FAF `lua/sim/AdjacencyBuffs.lua` @3810; `AdjacencySystem`, sequential,
  right before EconomySystem): writes `Econ[i].AdjMassProd/AdjEnergyProd/AdjEnergyUse/AdjMassUse` per structure. Each
  complete same-army structure sharing a footprint edge is one giver, counted whole; its value depends on the
  receiver's FA size class (`SizeClass`: footprint side 2 → SIZE4, 3 → SIZE8, 4-5 → SIZE12, 6-7 → SIZE16, ≥ 8 →
  SIZE20); givers add up, each use reduction capped at `MaxEnergyUseReduction` = 1 (FA floors the cost at 0). Pairs
  (values SIZE4/8/12/16/20): power generators → energy use of "active" receivers (`IsActiveUser`: builders, silos,
  upgradable structures; T1 .0625/.03125/.0208/.01563/.0025, T2 and hydrocarbon .125, T3 .1875/.1875/.1875/.1562/.05)
  or of upkeep users (T1 .0625/.03125/.0208/.01563/.0125, T2 .125, T3 .1875); mass extractors and fabricators → mass
  use of active receivers (T1 mex .1/.05/.0333/.075/.075, T2 .15/.075/.05/.1/.1, T3 .2/.1/.0667/.125/.125, T2 fab =
  FA's T1MassFab .025/.0125/.008333/.0125/.0075, T3 fab .2/.2/.125/.2/.0375); mass storage → mass production of
  extractors and fabricators (.125/.0625/.03/.03125/.025); energy storage → energy production of power generators
  (.25/.125/.083334/.0625/.05). EconomySystem scales the receiver's energy / mass requests by `1 - AdjEnergyUse` /
  `1 - AdjMassUse` (snapshot `UnitView.AdjMassUse` beside the others). FA's weapon buffs (energy per shot, rate of
  fire) are not modelled. Recompute
  only on change: candidate list rebuilt when `OccupancyGrid.Version` changes, a hash of (index, gen, bp, army, active,
  complete) decides a full recompute (build complete, death, capture, upgrade swap). The per-world state is a pure cache.
- **Pause** (`SetPausedCommand` → `PauseSystem`, `UnitFlags.Paused`): factories, engineers/ACU (incl. enhancements),
  upgrades, silos, mass fabricators, shields and radar/sonar stop and request nothing; paused units still move and
  fight. A paused upgrading structure keeps its old production. A hand pause of a fabricator the policy holds
  (below) takes it out of the policy's list, so the policy never resumes it.
- **Toggles** (M6, `Economy/Toggles.cs` class `Toggles`, `Data/UnitBlueprint.Toggles.cs`): FAF's separate toggles
  beside Pause. The blueprint field `Toggles` (default none) lists a unit's `ToggleKind`s (set on the units FAF's
  `General.ToggleCaps` gives one); `SetToggleCommand` → `Toggles.Apply` sets / clears a bit of `UnitStore.ToggleOff`
  (`ToggleMask`, saved, old saves load 0 = all on; coverage `ToggleChanged`). One condition each reads it:
  `ShieldSystem` (shield down), `IntelSystem` (no radar / sonar / omni), `JammerSystem`, `StealthSystem` (no stealth /
  cloak), `EconomySystem.IsActiveProducer` and `StationSystem` (Production off: no output, no work). The derived bit
  `Dormant` = every upkeep-using ability of `ToggleAbilities` off: such a unit pays no upkeep; a unit with one ability
  still on pays its whole upkeep (one upkeep number per blueprint). Pause still switches everything off.
- **Priorities** (M2, `Economy/EcoPriority.cs`, `EconState.Priority`, `SetEcoPriorityCommand`): every consumer is
  High, Normal (= 0, old saves) or Low. Pass 1 sums the requests per army and class (`ClassSums` inside the chunk
  sums: demand, mass-only / energy-only / both, upkeep-scaled mass production); `Run` serves energy High → Normal →
  Low, each class `min(1, left / (demand·dt))` of what the classes before it left (one efficiency per class and
  resource, uniform inside the class), then mass the same way with the income of upkeep producers scaled by their
  class's energy efficiency; a unit's `Econ[i].Efficiency` = the min over the resources it asked for of its class's
  values. One class only (every unit Normal, or all High / all Low) = the pre-M2 economy bit for bit
  (`EcoPriorityTests`). Army values: demand = the sum, efficiency = the worst class that asked. Defaults
  (`EcoPriorities.DefaultFor`, at `InitUnit`): pure upkeep consumers High (shields, radar / sonar / omni, stealth
  fields, jammers, cloak: energy upkeep, no build power, not a mex / fabricator), everything else Normal; FAF has no
  consumer priority (the FA engine scales every consumer alike), so the rule is ours (BAR's builder priority gadget
  gives Low builders what High ones left: the same idea). Per-class results stay in the scratch
  (`ClassEffMass/ClassEffEnergy/ClassEnergyDemand`, an empty array after a load = the army values):
  `EnergyEfficiencyFor`, `MassEfficiencyFor`, `EnergyDemandThrough` (what `StealthSystem.IsPowered` and
  `ShieldSystem.ArmyCanPower` read, so a High shield stays up in a Low stall). Coverage: `EcoLowThrottled`,
  `EcoHighProtected`.
- **Fabricator policy** (M2, `Economy/FabricatorPolicy.cs`, `SetFabricatorPolicyCommand(army, T)`; off by default):
  per army, sequential, first in `EconomySystem.Run`: when stored energy < T × storage the policy pauses every
  complete running mass fabricator in unit index order (`UnitFlags.Paused`, the list `Held`), sweeps new ones every
  `SweepTicks` 10 while off, and resumes only the ones it holds once stored energy ≥ (T + `Band` 0.1) × storage (no
  flapping at the threshold). State `FabricatorPolicyState` (per world, saved: `Threshold[]`, `Off[]`, `Held`,
  `HeldArmy`; absent = no policy). T is clamped to 0..`MaxThreshold` 0.9; T = 0 turns it off and resumes. FAF's
  fabricator toggle is a UI mod (verify), BAR's `game_energy_conversion` switches converters by a storage fraction.
  Coverage: `FabricatorAutoPaused`, `FabricatorAutoResumed`.
- **Breakdown in the snapshot** (M2, `Snapshot/SimSnapshot.Economy.cs`, `SnapshotWriter.Economy.cs`):
  `ArmyView.EconBreakdown` for the viewing army and its allies (every army without fog; null for an enemy): the
  requests (`EconomySystem.RequestOf`, the ones the next step pays) by `EconCategory` (Factories, Engineers,
  Upgrades, Shields, Intel, Silos, Fabricators, Other: `SnapshotWriter.CategoryOf`, from the builder mode first,
  then the blueprint) and by class, the top 5 consumers per resource (`EconConsumerView`: handle, blueprint,
  request, category, priority; largest first, ties by unit index), each class's last efficiencies and the
  fabricator policy. One sequential pass over the alive units per snapshot into per-army objects the snapshot
  keeps (no allocation per tick). `UnitView.EcoPriority` (Normal for an enemy's unit under fog).
- **Capture** (`Order.CaptureUnit`, `CaptureSystem`, `UnitTransfer`): an engineer/ACU in build range works for
  `BuildTime / BuildRate / 2` seconds paying the target's `BuildCostEnergy` (flow economy, `BuilderMode.Capture`).
  Progress lives on the target (`Builder.CaptureProgress`, several captors add up with a per-tick reservation; reset
  after 2 s without work). At 100% `UnitTransfer` moves the unit to the captor's army (orders/targets/pause cleared;
  also used by the sandbox "give") and emits `EffectKind.Captured`. Targets: complete, visible enemy non-commanders.
- **Wrecks/props** (`World/PropStore`, `SimWorld.Props`): complete units leave a wreck worth
  `BuildCostMass × WreckMassFraction` (unfinished or reclaimed units leave none). Reclaim speed = 2 mass/s per point
  of BuildRate; reclaimed resources arrive as income next tick (`Econ[i].ReclaimMass/Energy`). Reclaiming a unit
  (`ExecReclaim`) drains its health at `rate × UnitReclaimSpeed / BuildTime` and returns `BuildCostMass` and
  `BuildCostEnergy × UnitReclaimEnergyFraction` (= 1: Recoil refunds the whole cost pack; FA's own ratio unverified)
  times the drained fraction. New structures absorb
  props under their footprint; (M3, FAF rebuild bonus) a wreck of the same blueprint on the same spot (within
  `RebuildSnap` 0.5) is consumed instead and its mass becomes the new site's build progress and health
  (`AddBuildProgress(mass / BuildCostMass)`, at most `MaxRebuildCredit` 0.99; `RebuildCredit`). A wreck's mass / energy
  left shrink with its health fraction (World/PropSystem.HurtWreck, map.md "Wreck health"). The client sees them as `SimSnapshot.Props` (`PropView`); to reclaim one, send
  `Order.ReclaimAt(UnitHandle.None, pos)`.

## Tech tiers & upgrades — `Rts.Sim/Economy/UpgradeSystem.cs`
- **Tiers** are just blueprint data: `Tech` 1–3, the `TECH1..3` categories, and build lists. T2/T3 engineers and
  factories list every lower-tier option plus their own (`Builds`, or `BuiltBy` in the built blueprint); higher tiers come from new builders
  or from in-place upgrades. Blueprint files load in filename order, so `uef_t2_*`/`uef_t3_*` sort after T1 and
  T1 indices stay stable.
- **In-place upgrade** (`UpgradesTo: "<id>"`, chains: land/air factory T1→T2→T3, mex T1→T2→T3, radar T1→T2→omni):
  `UpgradeCommand` sets `UnitStore.Upgrade[i]` (`UpgradeState`: target bp, fraction, per-tick reservation). The
  structure builds the TARGET blueprint's BuildTime/cost with its own BuildRate (mex/radar: `SelfRate` = 10 × tech)
  through the flow economy (`ConstructionSystem.Work` with `BuilderMode.Upgrade`: pay first, then progress).
  Engineers assist with Guard (or Repair at full HP). Factories pause their queue meanwhile (FactorySystem spends the
  build power on the upgrade instead); everything else keeps working as the old blueprint (a mex keeps producing).
  `CancelUpgradeCommand` refunds cost × fraction.
- **Completion** (sequential): same slot and `UnitHandle` (selection, AI references, queue, rally survive), `Bp`
  swapped, health keeps its fraction, footprint re-stamped if it changed, weapon states cleared and modules
  re-initialized via `UnitLifecycle.OnSpawn`. `StateHash` mixes upgrade state only while one is active.
- **Snapshot/UI**: `UnitView.UpgradeBp` (-1 = none) / `UpgradeFrac`; assisting units report it as `WorkProgress`.
  Client: upgrade tile + U hotkey (`UI/UpgradeUi.cs`, `UpgradePanel.cs`, factory panel), tier pills (T) in the build
  menu and factory panel, the target model as a growing hologram + `Rendering/UpgradeOverlay.cs` bar.
  `--tech-demo` spawns a showcase scene (`UI/TechDemo.cs`). Sandbox/debug: `DebugSpawnCommand` spawns any blueprint
  complete (covered for every T2/T3 blueprint by `UpgradeTests`).

## Assist chains (from "Transports & cargo")

- Assist chains (`Economy/AssistChain.cs`): an engineer guarding an engineer that guards a builder… helps the root
  builder (depth 8, cycle-safe); a guard repairs its damaged guarded unit first.

## Engineer patrol automation (from "Commander kit & engineer automation", wave 6a)

- **Engineer patrol automation (G3)**: mobile builders on a Patrol order (`ConstructionSystem` case Patrol ->
  `EngineerPatrol.Exec`) scan every 5 ticks (staggered `(Tick + i) % 5`, radius `ScanRadius` 12 + half size) and do,
  in priority: repair damaged allies (not flying aircraft, not satellites, not carried) > assist unfinished allied structures >
  reclaim props (never units). The job is kept in the patrol Order itself (`State` 1 repair / 2 assist / 3 reclaim,
  `Target`, `Spawned` = prop, `BlueprintIndex` = no-scan-before tick after an unreachable job, 5 s); OrderSystem's
  Patrol case returns early while `State != 0` so the route does not advance. Leash 1.5 x scan range. Unreachable =
  the builder `ArrivedAt` its goal while still out of range (not checked on the job's first tick). Prop draining is the
  shared `ConstructionSystem.ReclaimProp` (same float ops as ExecReclaim).
  Engineering stations (next section) run a scan of the same kind with their own priorities (they also assist upgrades
  and factory builds, never move, and start an automatic reclaim only while storage has room; patrolling engineers
  reclaim into full storage: the player ordered the patrol).
- **Engineer attack-move** (M6, FAF): a mobile builder on an AttackMove order (`ConstructionSystem` case AttackMove ->
  `EngineerPatrol.ExecAttackMove`) takes the same jobs as on patrol (coverage `AttackMoveJob`), and the order ends at
  its destination (OrderSystem pops it; it leaves the route alone while `HasJob`: State != 0 with a bound target; the
  AttackMove facing counter also lives in State, so the job test needs the target). A builder whose weapons are
  engaging (ACU, SCU) starts no new job (it fights first) but finishes the current one.

## Engineering stations (`Economy/StationSystem.cs`, `Economy/StationViews.cs`, `Data/UnitBlueprint.Station.cs`)

- **What**: an immobile builder that works inside its radius with no orders (UEF Kennel T2/T3, Cybran Hive T1-T3;
  faction roles `EngStationT1..T3`). Blueprint block `Station { Radius }` (`StationBlueprint`, default 12) on a
  structure with `BuildRate > 0` = `IsStation`. Numbers: Kennel T2 BuildRate 40 radius 13, T3 80 / 16; Hive T1 16 / 11,
  T2 40 / 13, T3 80 / 16. Range: a unit is in range when its edge is within the radius (`BuildRange` = radius + half
  the target's size), a prop when radius + prop radius reaches it. `StationSystem.InRange`.
- **State**: per-world `StationState` (`ConditionalWeakTable`, saved by reflection): `Stations` (handles in spawn
  order, dead ones pruned), `Job[]` (`JobNone` / `JobRepair` / `JobAssist` / `JobReclaim` per slot), `Target[]` (the
  ally or prop). `StationSystem.InitUnit` (from `ConstructionSystem.InitUnit`, idempotent, re-run on blueprint swaps)
  registers / unregisters.
- **Each tick** (`StationSystem.Run`, SEQUENTIAL, called by `ConstructionSystem.Run` after the engineers' orders and
  before `UpgradeSystem.Run`): a paused, stunned, unfinished or upgrading station does nothing (no job, no snapshot
  entry). The front order comes first, run by the engineer code: Repair and Reclaim work only in range (an out-of-range
  one is popped the same tick); a Guard is kept and wins whenever its target has work in range (a Guard on a structure
  out of range or on a dead unit is dropped); Stop clears. Otherwise the automatic job: a scan every `ScanInterval` 5
  ticks (staggered `(tick + unit index) % 5`) picks, nearest first in each class, repair a damaged ally (health below
  99.9 %) > assist work (an unfinished allied structure, an upgrade or enhancement in progress, the unit a factory
  builds, the unit another structure builds, e.g. the satellite on its center) > reclaim a prop. The job is kept until
  it is done or invalid. Never picked: itself, enemies, carried units, units on the Air or Orbital layer, another
  station's work, work whose owner is paused or stunned. An automatic reclaim STARTS only while the army has room for
  what the prop gives (mass below max for a prop with mass, energy below max for one with energy); a started one is
  finished; a Reclaim order always works.
- **Economy**: the work goes through `ConstructionSystem.Work` / `ReclaimProp` like an engineer's: pay first, and under
  a stall it slows by the same ratio (efficiency 0.5 → half speed). A factory assisted by a station builds faster
  exactly as with an engineer.
- **Upgrade** (Kennel T2 → T3, Hive T1 → T2 → T3, `UpgradesTo`): while upgrading the station does no other work, its
  build power goes into its own upgrade (Kennel T2 → T3: 2500 / 40 = 62.5 s); after it the new radius and build rate apply.
- **Snapshot**: `SimSnapshot.StationJobs[0..StationJobCount)` = one `StationJobView { Unit, Gen, To, Mode }` per
  working station present in the (fog-filtered) snapshot: where its build power goes this tick (`To` = the target's
  center or the prop) and the `BuilderMode`. Written by `StationSnapshotWriter` after the units.
- Tests: `StationTests`, `FaStationsRosterTests`, `StationNovaxStateTests` (save round trip, thread determinism).
