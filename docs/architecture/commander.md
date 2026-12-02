# Experimentals, commanders, enhancements

Experimental units, ACU / SCU enhancements, the quantum gateway, the commander death blast and the personal
teleporter. Overcharge is in [combat.md](combat.md).

**Contracts of this area**
- Abilities are blueprint data (`Experimental`, `Enhancements`, `Overcharge`, `DeathBlast`, `Teleport` blocks): no
  unit ids in code.
- An enhancement is a generated blueprint VARIANT. Installing one swaps `Units.Bp` in place (same handle, health
  fraction kept), so every system just reads the new blueprint; every module's `InitUnit` must be idempotent.
- Death blasts are queued and fired later, never inside `OnUnitDeath`.
- Assassination looks only at `Army.Commander` (an SCU is not a commander).
- A satellite center has at most one satellite (`NovaxState.Links`); a linked satellite never outlives its center
  nor stays with another army than its center's.

Files and top-level types of this area: [index/commander.txt](index/commander.txt) (generated).

## Experimentals & commanders (`Rts.Sim/Experimental`, `Rts.Sim/Commander`)
- **Experimentals** = blueprints with category `Experimental` and `Tech` 4 (build menu tier "EXP"). Optional
  `Experimental` block: `CrushRadius`/`CrushDamage`/`CrushMaxTech`/`CrushAllies`, `DeathDamage`/`DeathRadius`/`DeathDelay`.
  `ExperimentalSystem` (sequential, after MovementSystem; per-world `ExperimentalState`, plain lists/arrays) registers
  units in `UnitLifecycle.OnSpawn` (idempotent) and:
  - crush: a moving crusher damages complete enemy land units (Tech ≤ CrushMaxTech, not commander/experimental) within the
    radius (`DamageEvent`s, grid query sorted by index);
  - death blast: (M3) the `DeathDamage/Radius/Delay` fields are read into the unit's generic `DeathWeapon`
    (BlueprintDb.FinalizeDb; combat.md "Death weapons"): `Combat/DeathWeapons.OnUnitDeath` queues a `PendingBlast`
    (in `ExperimentalState.Blasts`, fired by ExperimentalSystem.Run in (due tick, unit) order, sparing its own wreck);
    after DeathDelay it becomes an `AreaDamageEvent` + big `Explosion`
    effect (can't add area damage inside OnDeath: DamageSystem is iterating it). The wreck is the normal one
    (BuildCostMass × WreckMassFraction);
  - mobile factories (Fatboy: a mobile unit with the `Factory` category; FactorySystem handles it): the unit under
    construction rides inside; `FactorySystem.Release` lets it out at the back and doesn't copy the factory's own orders.
    An amphibious one (Megalith, `BuildListFrom` the Cybran T3 land factory) on the seabed holds the construction of a
    land-only unit until it is ashore (`Experimental/MobileFactoryRelease.WaitsForLand`, checked by FactorySystem next
    to `WaitsForRoom`; the unit stays inside unfinished); amphibious, hover and air units go on being built;
  - `EnergyPerShot` weapons (Mavor): charge pay-first through the unit's EnergyRequest (structures own it, builders add to it);
    `WeaponSystem` fires only with a full charge (`WeaponEnergy.TryConsume`, parallel-safe: own slot).
  Engineers ordered to build the same mobile unit at the same spot assist one site (`ExperimentalSystem.FindMobileSite`).
  Keep mobile `Radius` ≤ 3 (it sizes every unit's separation query; use `CrushRadius` for contact).
- **Enhancements** (`Enhancements` in the blueprint: Id, Slot LeftArm/RightArm/Back, Prerequisite in the same slot,
  cost/time, Visual/Icon, `Effects`: weapon modifiers, added weapons, health/regen/build rate/production/upkeep/vision,
  `BuildListFrom`, Shield, Silo, (M7) radar jamming `JamBlips` / `JamRadius` / `JamRadiusMin` (intel.md "Radar jamming")).
  `EnhancementCatalog` (at `BlueprintDb.FinalizeDb`) generates one blueprint VARIANT per slot
  combination (id `base+Enh1+Enh2`, JSON clone + effects, prerequisite effects stack; `IsVariant`, `Installed`,
  `EnhancementVariants`). Installing/removing swaps `Units.Bp` in place (same handle, health fraction kept, modules re-init;
  `StrategicSystem.InitUnit` is idempotent and keeps the silo stock and the shield HP/up-down state, clamped), so every
  system just reads the new blueprint.
  `BuildListFrom` merges other builders' final build lists (SCU/T3 Engineering from `uef_t3_engineer`, Fatboy from the T3
  land factory). Building one reuses `UpgradeState`/`UpgradeSystem`: `EnhanceCommand` stops the unit and targets the variant,
  `UpgradeSystem.Cost` returns the enhancement's cost/time, the unit works on itself with its BuildRate, engineers assist
  with Guard, `CancelUpgradeCommand` refunds, any new order or Stop cancels it (with refund); `RemoveEnhancementCommand` clears a slot at once
  (no refund). The snapshot's `UpgradeBp`/`UpgradeFrac` carry the progress (`EnhancementCatalog.Added` = which one).
  These rules live in `Commander/EnhancementSystem.cs` (sequential, command phase: `Apply` for the two commands from
  `CommandSystem`; `CanStart` / `Start` / `Remove`, also used by the AI's `AiEconomy.Tech`).
  Client: `UI/EnhancementPanel.cs`, model attachments in `Rendering/UnitModels.Experimental.cs` (from `Installed` + `Visual`).
- **Quantum Gateway / SCU**: a T3 factory building `uef_scu` (engineer + cannon with its own enhancements). The SCU has no
  `Commander` category: assassination only looks at `Army.Commander`.
- **Satellite center** (UEF Novax Center, role `ExpSatellite`; `Experimental/NovaxCenter.cs`, called from
  `ExperimentalSystem` InitUnit / OnUnitDeath / Run, SEQUENTIAL): a structure whose blueprint block `Satellite { Unit }`
  (`SatelliteBlueprint`; `BlueprintDb` resolves `UnitBlueprint.SatelliteIndex`) names the unit it keeps, one at a
  time (role `OrbitalSatellite`). Per-world `NovaxState.Links` (`SatelliteLink { Center, Satellite }`, one per living
  center in spawn order, saved by reflection). A complete center, not paused or stunned, with no living satellite
  spawns the next one unfinished on its pad (same x,z, elevation = center + `PadHeight` 0.55 × visual height) if the
  unit cap has room, and builds it with its own BuildRate 30 through `ConstructionSystem.Work` (pays like a factory,
  stalls with the economy): 3000 / 30 = 100 s; a Kennel T2 in range assisting it: 42.9 s; engineers can assist too.
  Never a second one. The finished satellite climbs 6 /s to its orbit (absolute height 38, [pathing.md](pathing.md)
  "Orbital flight"); one spawned complete starts there. It takes Move / Attack orders and engages by itself like an
  aircraft. It dies at once when its center dies (death hook, also the unfinished one); when the center or the
  satellite changes army (gift, capture), `Run` kills the satellite within 3 ticks and the center builds a new one for
  its owner; when the satellite dies, the center starts the next one. A satellite with no center (sandbox spawn,
  scenes, tests) has no link and lives until `KillUnit` (army defeat, sandbox). `NovaxCenter.SatelliteOf` = the link
  for tests and tools. Numbers: center 36000 M / 512000 E / 44800 T, hp 9000 (FAF 3810, U3); satellite hp 1000, 800 M / 16000 E / 3000 T,
  beam 25 × 2 /s = 50 dps, range 12 ([combat.md](combat.md) "Orbital layer"). Tests: `NovaxTests`, `StationNovaxStateTests`.
- Client: `UI/ExperimentalAlert.cs` warns once per enemy experimental seen in the fog-filtered snapshot (banner + sound);
  `--scene experimental` shows them all. Sandbox lists hide variants (exact variant ids still spawn).

## Commander kit & engineer automation (wave 6a: `Rts.Sim/Combat/OverchargeSystem`, `Rts.Sim/Commander`, `Economy/EngineerPatrol`)
All three ACU abilities are blueprint data (no unit ids in code): a weapon's `"Overcharge": {}` block, a unit's
`"DeathBlast": {}` and `"Teleport"` (through the `PersonalTeleporter` enhancement). Both faction commanders have them;
enhancement variants clone them (EnhancementCatalog). New sim state lives in per-world weak tables (saveable, hashed).

- **Commander death blast (G2)**: `CommanderDeathBlast.OnUnitDeath` (UnitLifecycle.OnDeath hook; skips unfinished units
  and `RemoveUnitSilently`) queues a blast `Delay` 1.5 s later; `Run` (after ExperimentalSystem) fires it through
  `Strategic.MissileSystem.QueueDetonation` = a two-ring nuke (inner 12 / 4000 + outer 26 / 1500, rings add up), own
  units hurt too, wrecks in the inner ring vaporized. NOT in CleanupSystem (never add AreaDamage inside OnDeath). The
  client sees `EffectKind.Nuke` with `BlueprintIndex` = the commander's bp: `EffectsRenderer.IsCommanderBlast(db, bp)`
  (bp.DeathBlast != null) picks the smaller ACU mushroom and a positional sound instead of the map-wide nuke sound.

- **Personal Teleporter (G7)**: enhancement `PersonalTeleporter` (Back slot, 1500 M / 37500 E) adds
  `TeleportBlueprint` (ChargeTime 10 s, EnergyBase 5000 + EnergyPerDistance 50 per unit, MaxRange 0 = unlimited).
  Order `Order.TeleportTo(p)` (`OrderType.Teleport`, shift queues; CommandSystem drops it for units without a
  teleporter). `TeleportSystem` (sequential, after ConstructionSystem): when the order reaches the front the cost is
  fixed and charging starts (energy request x economy efficiency, so a stall slows it; paused/stunned/carried waits);
  any other front order cancels it (energy lost). The jump lands on the nearest standable cell for the unit's clearance
  (map clamp + `NavGrid.FindNearestPassable`; amphibious ACUs may land on the seabed). Snapshot: `UnitView.TeleportFrac`
  (0..1, -1 = not charging, also for enemies), effects `TeleportCharge` (charge start), `TeleportOut` + `TeleportIn`
  (jump tick; `TeleportIn` passes the fog filter for the jumper's team, its vision there is not stamped yet). Client: key J / orders button `TeleportInput` (cost estimate `TeleportInput.Cost`, mirrors
  `TeleportSystem.Target`), `TeleportHud` arc + rings, `EffectsRenderer.Teleport`, back-pack mesh `EnhTeleporter`;
  unit interpolation snaps instead of sliding when a unit moves > 20 between snapshots. The AI does not use it.

- Sandbox console: `overcharge [army|all] [on|off]` (alias oc), `kill [radius] at x,z` (area kill; plain `kill` =
  selection), `teleport [army|all] [at] x,z` (alias tp). Teleporter variants spawn by id:
  `spawn uef_commander+PersonalTeleporter me at 100,128`.

Overcharge is in [combat.md](combat.md), the engineer patrol automation in [economy.md](economy.md).
