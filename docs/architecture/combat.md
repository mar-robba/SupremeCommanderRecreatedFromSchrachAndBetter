# Combat

Targeting, weapons, projectiles, damage, veterancy, fire states, line of fire, EMP stun, Overcharge and walls.

**Contracts of this area**
- Units acquire and keep only targets their army detects (`CombatState.CanSee`), forced Attack targets included.
- Max health is always read through `Veterancy.MaxHealth(w, i)`.
- Area damage is never added inside a death hook (`DamageSystem` is iterating the list): queue it, as
  `ExperimentalSystem` and `MissileSystem.QueueDetonation` do.
- Area damage carries the weapon's target layers (`AreaDamageEvent.Layers`), so flak only hurts aircraft.
- Weapon kinds come from blueprint data through `CombatCatalog`; no unit ids in code.
- Nothing reaches the Orbital layer (satellites): no weapon may list `Orbital` in `TargetLayers` (`BlueprintDb`
  refuses such a blueprint at load), and area damage, nukes and EMP skip Orbital units.

Files and top-level types of this area: [index/combat.txt](index/combat.txt) (generated).

## Combat model (`Rts.Sim/Combat`)
- `CombatState.Of(world)` (attached via ConditionalWeakTable): per-tick cache of each unit's layer and a per-grid-cell
  army bitmask, so scans/collisions skip cells without enemies. `CombatCatalog`: per-blueprint weapon kinds
  (Direct, Homing = "missile", Ballistic, Bomb = ballistic + MuzzleVelocity 0, Beam = MuzzleVelocity 0).
- Targeting priority: (M5) first the unit's target preset (`UnitStore.TargetPresets`, `Combat/TargetPresets.cs`,
  `SetTargetPresetCommand`: a candidate outside the preset's class — Commander, Engineers (not commanders), Structures,
  Experimentals, AntiAir (`UnitCategory.AntiAir`) — gets `TargetPresets.PresetSpan` added to its key, so the class always
  ranks first, as FAF's priority buttons replace the weapon's list; Default adds nothing; the preset never widens what a
  weapon can hit; setting it makes the unit's weapons re-scan at once; coverage `TargetPresetChosen`), then the weapon's FA `TargetPriorities` rank (`WeaponBlueprint.TargetPriorities`, ordered
  entries of space-separated `UnitCategory` names, `-Name` = must not have, `All` = any; `Combat/TargetPriorities.cs`
  compiles them once into per-entry require / exclude masks in `WeaponInfo.PrioRequire` / `PrioExclude`, matched
  against `UnitCombatInfo.Categories`; a target matching no entry ranks last; no list = rank 0 for all), then the tier:
  units that can shoot back at the shooter's layer, then other armed units, unarmed mobile, armed structures, other
  structures; then distance, then index (key = preset term + rank × `TargetPriorities.TierSpan` + tier, also on the
  engaged re-scan). Attack orders force targets; attack-ground uses `WeaponState.HasGroundTarget`. Aircraft on
  attack-move/patrol chase their engaged target (OrderSystem).
- Overkill avoidance (M5, `Combat/Overkill.cs`): weapons with `WeaponBlueprint.AvoidOverkill` (`WeaponInfo.AvoidOverkill`,
  `UnitCombatInfo.AnyAvoidOverkill`, `CombatCatalog.AnyAvoidOverkill`; Manual silo / TML weapons never) do not acquire,
  and drop, an automatic target whose health ≤ the damage already on its way. `Overkill.Rebuild` (sequential, before
  TargetingSystem) sums the `Damage` of every projectile in flight per target unit into `OverkillState.Incoming`
  (projectile alive-list order; `[NoSave]`, rebuilt each tick from the saved projectiles before its first use, so a
  load needs nothing); TargetingSystem reads it (parallel, read only) in the keep check and in `Scan`;
  `Overkill.Reserve` (sequential, unit alive-list order, after NoRush) lets each AvoidOverkill weapon that fires this
  tick at an automatic target either add its shot (Damage × ProjectilesPerShot) or drop the target when earlier
  reservations already cover it (coverage `OverkillAvoided`), so weapons ready on the same tick do not all fire. Raw
  damage, no armour / shield guess: a shell that misses (Spread) or is absorbed holds the others until it lands, then
  they fire. Attack orders (forced targets) always fire. FAF's database has no such flag: it is set by hand on the slow
  shots (T1-T3 mobile and T2 / T3 static artillery, T2 mobile missile launchers, cruise missiles, strategic missile
  subs, Mavor, Scathis); rockets, battleship guns and direct fire are left out. No world with the flag = one compare.
- Turret arcs and hull aim (`Combat/WeaponArcs.cs`): `WeaponBlueprint.YawMin` / `YawMax` (degrees relative to the
  hull, FA TurretYaw ± TurretYawRange; -180..180 = all round) give `WeaponInfo.HasArc`. TargetingSystem acquires and
  keeps automatic targets only inside the arc (± firing tolerance), WeaponSystem slews the turret in relative angles
  clamped to the arc (never through the dead zone), so a target outside it is never fired at. `HullAimed` weapons
  (FA Turreted = false / SlavedToBody) acquire all round and their unit turns instead: `WeaponArcs.SteerHull` is a
  facing request in `MovementSystem.StepSurface` for a unit without a move goal (idle, attack-move while engaged,
  Attack order in range), aiming the arc centre at the target of the first hull-aimed weapon that has one.
  (G6) The CAD test units take these from the model's joints (rendering.md "CAD models"): the simulation never asks
  the drawn pose, it gets the same limits and speed as blueprint data, so both reach the same angle.
  (G6) Elevation is optional (`WeaponBlueprint.PitchMin` / `PitchMax` / `TurretPitchRate`, `WeaponArcs.HasPitch`, read from the blueprint so the saved catalog does not change): with it
  `TurretPitch` moves at that rate inside the arc and the shot waits until it is within the firing tolerance, so a target too
  high or too low is not fired at (it stays acquired). Without it the elevation is the aim's, at once. Not for bombs.
  (G6) `WeaponBlueprint.RidesWeapon` (-1 = none; also read from the blueprint): the weapon has no yaw of its own, it sits on
  that weapon's mount (`WeaponArcs.Mount`; a mount cannot ride). WeaponSystem treats riders after the others, gives them the
  mount's heading and keeps the usual tolerance test against the rider's own aim, so it fires only when the mount is at its
  target. While the mount's weapon has no target the first rider with one turns it (`WeaponArcs.Borrower`); the hull follows
  the mount's target before a rider's. The blueprint gives a rider the mount's arc and `HullAimed`.
  (G6) `WeaponBlueprint.AimDelay` (seconds, 0 = none; read from the blueprint): the drawn mount may be away from the
  simulation's turret when the weapon gets a target (an idle scan), so it starts to fire only after that long on its aim
  without a break. The wait lives in `WeaponState.SalvoTimer` while no salvo is running (no saved state of its own; not
  in `Cooldown`, because the snapshot reads a cooldown as a shot): full at spawn, while idle and on every tick off the
  aim, so the wait is paid again at every
  target change that turns the turret: intended, as in reality (owner 2026-12-28). The test units give it to the barrels
  whose own joints scan (the longest way at the drawn speed). Limits: a target that the turret cannot follow within the tolerance
  keeps the weapon silent; bombs ignore it.
- Area damage (`DamageSystem`): factor `1 - AreaDamageEvent.Falloff × d / r` (r = blast radius + target radius);
  weapons set `Falloff` from `WeaponBlueprint.DamageFalloff` (0 = FA full damage inside the radius, 0.5 = half at
  the edge), every other site (death weapons, crashes, nukes) keeps the constructor default 0.5.
  `WeaponBlueprint.DamageFriendly = false` sets `AreaDamageEvent.SparesFriends`: the splash skips the shooter's own and
  allied armies (coverage `FriendlySplashSpared`).
- Damage over time (`Combat/DamageOverTime.cs`, FA DoTPulses / DoTTime): `WeaponBlueprint.DoT {Pulses, Interval}`;
  the hit is the first pulse, `DamageOverTime.Queue` (sequential: ProjectileSystem.Apply, WeaponSystem.Emit) stores
  the rest as one `DotPulse` in the per-world saved list `DotState.Pending` (a `ConditionalWeakTable`, hit order);
  `DamageOverTime.Run` (start of DamageSystem.Run) turns due pulses into this tick's area / single-target events in
  list order. An area pulse hits whatever stands in the circle then; a single-target pulse dies with its target.
- Missiles (`WeaponKind.Homing`): steer by `WeaponInfo.HomingCos` / `HomingSin` from `WeaponBlueprint.TurnRate`
  (deg/s; 0 = `ProjectileSystem.HomingTurnRate` 5 rad/s). `FuelTime` > 0 (`WeaponInfo.FuelLimited`): the missile
  lives FuelTime + `ProjectileSystem.FuelFallTime`; in that last part it stops steering, gets gravity and the flag
  `ProjectileFlags.OutOfFuel` (coverage `MissileOutOfFuel`) and explodes where it falls.
- Weapon data (FAF 3810 blueprints, M4): `TargetPriorities` on AA (mobile, structures, ships, flak, SAMs), artillery
  (structures first), bombers (structures), torpedo bombers, MMLs, cruise missiles and torpedo weapons, mapped to our
  `UnitCategory` names (FA SUBMERSIBLE = "Mobile Naval AntiNaval -DirectFire", CRUISER = "Tech2 Naval AntiAir",
  CARRIER = "Tech3 Naval Factory"; ANTISHIELD / SNIPER / NUKE / ANTIMISSILE dropped); land direct fire, PDs,
  gunships, ship main guns, commanders, fighters and experimental main guns have none yet (= the tier rule).
  `DamageFalloff` 0 on every weapon with a radius except nukes (0.5); `DamageFriendly` false on T1 artillery, T2
  flak, TMLs and the Atlantis SAM; arcs on frigates, destroyers, cruisers, battleships and the Megalith cannons; the
  UEF T2 amphibious tank's Riot Gun is ±10° and `HullAimed`. DoT: the blueprint `Damage` is per pulse (FA total /
  Pulses), so a DoT weapon's DPS counts `Damage × Pulses` (Scorcher, Janus bomb, Cybran torpedoes). `FuelTime` = FA
  ProjectileLifetime on the missile weapons; `TurnRate` is not set yet (all missiles 5 rad/s).
  Scenario `weapon_rules` (hull aim, artillery splash sparing own engineers).
- Weapon timing (U1, `WeaponSystem`, data `Data/UnitBlueprint.Mounts.cs`): a trigger pull costs `WeaponInfo.Reload` =
  1 / RateOfFire + `WeaponBlueprint.RackReload` (FA RackSalvoReloadTime) on `WeaponState.Cooldown`. `Salvo {Count,
  Delay}` (FA MuzzleSalvoSize / Delay) and `Beam {Duration, TickInterval}` (pulses = round(Duration / TickInterval),
  one every TickInterval; no new muzzle flash) both become `WeaponInfo.SalvoCount` / `SalvoDelay`: the first shot
  arms `WeaponState.SalvoLeft` / `SalvoTimer`, each later shot waits for the timer (not the cooldown) and still needs
  range, solution and turret tolerance; no target ends the salvo. Overcharge only on the first shot. `Muzzles`
  (model-space offsets of the turret: X along (-sin h, cos h), Y up, Z along the turret heading; pure
  `WeaponSystem.MuzzleWorld`) are fired in turn (`WeaponState.NextMuzzle`): the shot and its flash leave from that
  barrel (the aim solution is the centre muzzle's). `Mount` = a V5 rig part name, read by the client only.
  The flash, Overcharge and Beam effects of a shot carry the shooter (`EffectEvent.Source`, projectiles
  `ProjectileStore.Source` → `ProjectileView.Source`): cosmetic only, the client draws them and the projectile's first
  tick at the drawn model's barrel tip (rendering.md "Shots leave the barrel tip"); the sim muzzle is unchanged.
  All state is in the unit's own weapon slots (parallel pass). Defaults (no Salvo / Beam / Muzzles, RackReload 0) =
  the old timing exactly. Coverage `SalvoShot` (gated since U4: FAF salvo weapons), `BeamPulse` (ignored in the gate: only experimentals have beams and the matrix AI builds none).
- Deploy (U1, `Combat/Deploy.cs`): `UnitBlueprint.Deploy {Time}` units set up when they have no move goal and pack
  before they move; `Deploy.Step` runs in the parallel MovementSystem pass (own slot: `UnitStore.Deploy[]` =
  `DeployState {Phase, Timer}`, `DeployPhase` Packed / Deploying / Deployed / Packing) and holds the unit still
  unless Packed; a reversal mid-way keeps the progress. Deployed sets `UnitFlags.Deployed` (the snapshot flag).
  `WeaponBlueprint.RequiresDeploy` (`WeaponInfo.RequiresDeploy`, only on a unit with a Deploy block) fires only while
  Deployed. Coverage `UnitDeployed`. Users in data (U5, FAF weapons that unpack): Demolisher, Trebuchet, Scathis
  (`Deploy.Time` 2 s: FAF's unpack time is an animation, docs/balance "Exceptions").
- Armour and damage types (U1, `Data/ArmorTable.cs`, `data/armor.json`): damage type × armour class → multiplier
  (missing cell = 1; classes Normal, Commander, Experimental, Structure; types Normal, Overcharge {Structure 0.5}).
  `UnitBlueprint.ArmorType` ("" = derived: Structure / Commander / Experimental by category, else Normal) and
  `WeaponBlueprint.DamageType` ("Normal") are resolved at load to `ArmorIndex` / `DamageTypeIndex`
  (`BlueprintSchemaV2.Resolve`, unknown names = load error). `DamageEvent` / `AreaDamageEvent.DamageType` (byte, 0 =
  Normal) is set by projectiles, beams and Overcharge shots; `DamageSystem` multiplies unless the type's row is all 1
  (coverage `ArmorMultiplied`, scenario `armor_overcharge`). A db built in code gets `ArmorTable.Default` (= the file).
- Weapons lead moving targets (`MoveState.Velocity`); artillery (IndirectFire) uses the high ballistic arc;
  bombs are released when the free-fall impact point lands on the predicted target position; the bomber flies
  separate runs through the target (E8, [pathing.md](pathing.md) "Aircraft flight"), so it drops once per run.
- Projectiles: every shot (straight, missile, shell, bomb) stops on the first enemy hitbox on its path ("Hitboxes"
  below), else explodes on the ground / water; flak (`ProjectileFlags.ProximityFuse`) bursts near aircraft (a sphere
  of `UnitCombatInfo.HitRadius`, the only use of that radius left). Area damage uses
  `AreaDamageEvent.Layers` (= weapon TargetMask) so flak only hurts aircraft and bombs don't hit planes.
- **Orbital layer** (satellites, `MotionLayer.Orbital`, `LayerMask.Orbital` = 16, not part of `LayerMask.All`):
  `OrderSystem.LayerOf` reports `Orbital` for such a unit always (also while it is built on its pad), and no weapon can
  target it: `BlueprintDb` throws on a weapon whose `TargetLayers` include `Orbital`, so no unit acquires a satellite,
  not even with an Attack order. `DamageSystem`'s area loop skips Orbital units whatever `Layers` says (also
  `Layers = None`), the nuke blast loop (`MissileSystem`) skips them, `EmpStun.TryStun` refuses them. A satellite dies
  only with its center, on an army change ([commander.md](commander.md) "Satellite center") or by `KillUnit`. Its own
  weapon is an instant beam (MuzzleVelocity 0 = `Beam`, 25 damage × 2 /s, range 12, targets Land and Water): weapon
  range is measured on the ground plane, and instant beams have no line-of-fire test (only shield domes and walls on
  the segment count), so from height 38 it kills a T1 tank (305 hp) in about 7 s. An idle satellite engages by itself
  (`IdleAirEngage`, like aircraft).
- **Veterancy** (M5, FAF's rule: FAForever/fa `lua/defaultcomponents.lua` VeterancyComponent and
  `lua/system/blueprints-units.lua`; `Combat/Veterancy.cs`). Ledger: `DamageSystem.Apply` (sequential, event order)
  calls `Veterancy.Record`: a hit by a living enemy unit is added, capped at the victim's max health, to the victim's
  entry of the per-world saved `VetLedger` (`Head[slot]` = a chain of `VetHit` entries in one pooled `Entries` array,
  freed entries reused, so recording allocates nothing in steady state; `Taken[slot]`, `Gen[slot]`: a reused slot starts empty); own / allied damage and damage without a living source do not count. On death
  (`SimWorld.KillUnit` → `Veterancy.OnDeath`) the killer's `UnitStore.Kills` counter goes up (UI, tools) and the victim's
  worth = built fraction × BuildCostMass is shared: each living damager gets worth × its damage / `Taken`
  (coverage `VeterancyShared`); a dead damager's share is lost. `AddExperience` adds at most the gap to the next level
  (one kill = at most one level) and levels up when `UnitStore.VetExperience` reaches `Threshold(bp, level + 1)`:
  the blueprint's `VeteranMass` summed up to that level (FAF ACUs 1000/1250/1750/2500/3500, strategic bombers 4200 × 5),
  else level × `MassMult` × BuildCostMass, `MassMult` = `UnitBlueprint.VeteranMassMult` (FAF: 0.5 experimentals, 1 T3
  artillery / strategic launchers / Mavor / Scathis, 2 SCUs) else T1 2, T2 1.5, T3 1.25, commander / experimental 2.
  Level (`UnitStore.VetLevel`, max 5): +10 % max health each, healed by 10 % of the blueprint max health, regen
  +1/+3/+6 HP/s (T1/T2/T3; commander 10, experimental 25) per level. Always read max health through
  `Veterancy.MaxHealth(w, i)` (or `MaxHealth(bp, level)`; damage, repair, snapshot, upgrade / enhancement swaps keep the
  health fraction). Snapshot `UnitView.VetLevel` / `VetExperience`. The ACU keeps its 18000 mass (wreck and kill value,
  docs/balance "Exceptions"): one level per kill makes the kill value matter little. A save older than M5 has no
  `VetLevel`: `UnitStore.AfterLoad` sets `VetFromKills`, `Veterancy.MigrateKills` (WorldState, before the health clamp)
  gives each unit the level of the old rule (3 × tech kills a level, commanders / experimentals 20) with that level's
  experience.
- Attack orders on a target the army no longer detects (lost in fog) are dropped (OrderSystem). Idle aircraft with
  no orders engage what their weapons acquire (leashed chase, flown as runs / passes / a gunship circle, E8) and
  return to their orbit point. An aircraft's Attack order flies at the order's target, not its weapon's.
- Line of fire (`Combat/LineOfFire.cs`, used by `TargetingSystem`): a NON-forced target is only acquired/kept if the
  weapon can hit it from where the unit stands: straight shots and beams need a clear muzzle→target line over the
  terrain/water surface (same grazing tolerance as projectiles), shells need an arc solution (`Ballistics.SolveArc`,
  as `WeaponSystem` uses). Homing/missiles, bombs, flak, torpedoes and silo weapons are not restricted; forced
  targets (Attack orders, TML/nukes, attack-ground) skip the check. Effect: units below a cliff no longer stop
  on attack-move to shoot into the rock; they walk up the ramp. `WeaponBlueprint.HighArcWhenBlocked` (Mavor): when
  `LineOfFire.IsArcClear` finds terrain on the low arc, `WeaponSystem` lobs the shell on the high arc instead.
- **Fire states** (`Combat/FireStates.cs`, `SetFireStateCommand`, `UnitStore.FireStates`, snapshot `UnitView.FireState`):
  Fire at will (default) / Return fire (acquires targets only while hit in the last 5 s) / Hold fire (never acquires;
  Attack orders and attack-ground still fire). `TargetingSystem` reads it; a unit being captured by an army (or an
  ally) is never auto-acquired by that army's units.

## EMP stun (from "Cybran faction & stealth/EMP", wave 5l)

**EMP stun** (`Combat/EmpStun.cs`). Weapon `StunDuration` (s), `StunRadius` (0 = DamageRadius, else only the unit hit),
`StunMaxTech` (default 3). Applied in the sequential impact phase (projectiles, beams) to enemy units on the weapon's
target layers; commanders, aircraft, satellites and units above `StunMaxTech` are immune; a shield dome protects the units inside
from an area stun fired from outside. `UnitFlags.Stunned` (bit 11): no move, acquire, fire, missile defense, build /
assist / repair / reclaim / upgrade / produce / stockpile; shields, intel, economy and stealth keep working.
`EmpStun.Expire` clears it at tick start; `EmpStunState` (until-tick + generation per slot) exists only after the first
stun. Users in data: Medusa (`cybran_t1_artillery`), SCU EMP array (`cybran_scu`), (U5, FAF 3810) Loyalist (1.5 s,
T1-T2) and Dragon Fly (2 s, T1-T2) weapons, the Cybran nuke's ring (`Silo.StunRadius`, strategic.md).

## Overcharge (from "Commander kit & engineer automation", wave 6a)

The three ACU abilities are blueprint data; the shared introduction is in [commander.md](commander.md) "Commander kit".

- **Overcharge (G1)**: `SetOverchargeCommand(army, units, on)` sets `UnitFlags.Overcharge` on own units with an OC weapon
  (`OverchargeSystem.WeaponIndex(bp)`). `OverchargeSystem` runs before TargetingSystem: while armed and the reload
  (`Reload` 5 s) is ready it reserves stored energy (`MinEnergy` 1000 .. `MaxEnergy` 5000); `WeaponSystem.TryShot`
  turns the next shot into an OC shot: damage = energy x `DamagePerEnergy`, splash `DamageRadius` 2.5, structures x
  0.5 (the "Overcharge" damage type of `data/armor.json`, "Armour and damage types" above), commanders capped at
  `CommanderMaxDamage` 400 (`AreaDamageEvent.OcCommanderCap`). Refund to storage
  on disarm / stun / no target for > 3 s; lost if the ACU dies. Snapshot: `ProjectileFlags.Overcharge`,
  `EffectKind.Overcharge` (muzzle) + `OverchargeHit` (impact), both in addition to the normal fx. The client's "ready"
  = army stored energy >= MinEnergy; `UnitView.OverchargeReload` = seconds until the next charge (M5).
- **Auto-Overcharge (M5)**: `SetAutoOverchargeCommand(army, units, on)` sets `UnitFlags.AutoOvercharge` (own units with
  an OC weapon). FAF's rule (FAForever/fa `lua/sim/weapons/OverchargeWeapon.lua` `CanOvercharge` / `UnitOccupied`,
  `units/UEL0001/UEL0001_unit.bp` "AutoOverCharge": RateOfFire 10/50 = one shot per 5 s, fires when stored energy >=
  EnergyRequired): `OverchargeSystem.Run` treats auto mode as armed unless the manual flag is on or the unit is
  `Occupied` (building, upgrading / enhancing, or repairing / reclaiming / capturing in place), so it charges, at the
  same MinEnergy and once per `Reload`, whenever the OC weapon has a unit target; WeaponSystem fires a charge for either
  flag (`OverchargeSystem.ArmedFlags`). Coverage `AutoOvercharge` (an auto charge taken). The target is the weapon's own
  (its priorities and the unit's preset): FAF's separate AutoOverCharge priority list (mobile experimental, mobile T3,
  mobile T2, defenses, mobile T1, commander, all) is not applied, since every unit qualifies under its "ALLUNITS" tail
  and only the order differs. Client: right-click on the Overcharge order button toggles it (`UI/OverchargeButton.cs`,
  an "A" badge while on).

## Hitboxes (owner session 2026-12-16, outside the plan: `Combat/Hitbox.cs`, `Data/HitboxFile.cs`, `Data/UnitBlueprint.Hitbox.cs`)

- Every unit is 1-3 boxes taken from its drawn 3D model (before: one invisible sphere). `UnitBlueprint.Hitboxes`
  (Size + Offset in model space, per box) is empty in the unit files and filled by `BlueprintDb.LoadDirectory` from
  `data/hitboxes.json` (`HitboxFile.Apply`, before the enhancement variants are made, so a variant `id+X` copies its
  base unit's boxes); a db built in code with `new BlueprintDb()` + `Add` must call `HitboxFile.Apply` before
  `FinalizeDb` too (else save migration sees every blueprint as changed). No boxes = one box of `Visual.Size` on the
  ground. The file is generated by the client (rendering.md "Hitboxes from the models"); the sim only reads it.
- (Track C, G1b) `BlueprintDb.LoadDirectory(..., extra:)` = blueprints made in memory, added after the files' and before the hit boxes and
  `FinalizeDb`, so resolved like them; none = the files' database, same hash. Only the sandbox's CAD test units use it (rendering.md).
- Frame = the renderer's (`UnitRenderer.AddUnit`): model Z = forward = (cos h, sin h), model X = up × forward =
  (sin h, −cos h), Y up from the unit's `Elevation`; the boxes turn with the hull heading only (no pitch / roll,
  also for aircraft; the sim has no terrain tilt). `WeaponSystem.MuzzleWorld` takes model X the other way round
  ((−sin h, cos h)): a `Muzzles` X is minus the X of the drawn model and of its boxes. No unit file gives `Muzzles`, the CAD test
  units have (`CadTestUnits.Make` turns the sign of the muzzles, never of the box).
- `CombatCatalog`: `UnitCombatInfo.Boxes` (compiled `HitBox` min / max), `BoxReach` (ground-plane reach of the
  farthest corner), `HitHeight` (= centre Y of the main, first box), `MaxBoxReach` (largest reach of any blueprint,
  the margin of the grid query of shots, ~11.7 for the Atlantis vs the old 5.15). `CombatState` keeps `[NoSave]`
  `HeadCos` / `HeadSin` per alive slot (recomputed in Prepare) and `HitT(u, j, a, b)` = where segment a→b enters j's
  boxes (slab test per box in model space, the earliest of the boxes).
- Aim point = the unit's position at `Elevation + HitHeight` (weapons aim there; test
  `EveryAimPointLiesInsideOneOfTheUnitsBoxes`).
- Who stops on a box: every projectile kind on the first enemy box it crosses (a shell no longer flies through a unit
  in front of its target, and stops on enemy walls); a ground hit of a single-target shot damages nobody (FA; before,
  the nearest enemy sphere round the impact took it); area damage is unchanged (circle on the ground plane). Torpedoes
  test the box footprints on the ground plane (`Hitbox.Segment2D`). Instant beams end where they enter the target's
  box (WeaponSystem.Emit; the heading is computed there, since a forced target may be off the alive list).
- Debug view: `--hitboxes` / Ctrl+F8 / the sandbox Tools tab's VIEW → Hitbox button (client `HitboxOverlay`). Tests:
  `HitboxTests` (sim), `HitboxFitTests` (client, the file matches the models).

## Walls (from "Missing units & walls", 8a)

- **Walls** (`Combat/Walls.cs`): 1×1 structures (`UnitCombatInfo.IsWall`) that stamp occupancy, so paths go round
  them (A* has no corner cutting: a diagonal line is closed too). They absorb direct shots as a box (`SegmentBox`,
  `SegmentHit`; ProjectileSystem's HitVisitor tests walls by box, not sphere, so diagonal lines have no gaps) and
  beams (`FirstOnSegment` = DDA over occupancy cells, checked in WeaponSystem after the shield check). Only ENEMY
  walls stop shots (own and allied walls let them through); ballistic (arcing) shots fly over unless their arc
  enters the box (since the hitboxes, 2026-12-16, shells are tested on the way like straight shots); the box is
  `Visual.Size.Y` high, so a tall muzzle firing far past a wall can clear it. Walls are never auto-targeted
  (TargetingSystem ScanVisitor + CanEngage skip them) but a forced Attack order works. `WallTests`.

## Death weapons, air crashes and wrecks as cover (M3)

- **Death weapons** (`Combat/DeathWeapons.cs`, data `Data/DeathWeaponBlueprint.cs`, `UnitBlueprint.DeathWeapon.cs`):
  any blueprint may carry `DeathWeapon {Damage, Radius, Delay, Layers}` (Delay in s, 0 = the next tick; Layers →
  a `LayerMask`); the old `Experimental.DeathDamage / DeathRadius / DeathDelay` fields still read into it
  (BlueprintDb.FinalizeDb). Values are FAF 3810's death weapons (T1 pgen 250 r2, T1 energy storage 1000 r5, T2 pgen
  1500 r5, T2 fabricator 370 r5, T3 pgen 5500 r10, T3 fabricator 5000 r14, the experimentals). A death hook queues a
  `PendingBlast` (in `ExperimentalState.Blasts`, saved) for a complete unit; ExperimentalSystem.Run fires the due ones
  at its start sorted by (due tick, unit index), so a blast never hits on the death tick and a chain (a pgen row)
  resolves one link per tick in a fixed order; a death on a tick when blasts went off counts `DeathWeaponChain`.
- **Air crash** (`Combat/AirCrash.cs`): a complete aircraft killed at least `MinDrop` over its surface dies as always
  (kill credit, death hooks; it takes no orders, is never targeted, victory / caps / invariants do not count it) and
  leaves a `CrashingUnit` body (`AirCrashState.Falling`, saved) that falls along its velocity (drag per tick, gravity
  × `GravityFactor`, at most `MaxFallTicks`; pure `Step` / `FallTicks` shared with the client). At the surface it
  fires `DeathImpact` (FAF air units' crash weapon; else its DeathWeapon) on land, water and sub layers, raises an
  Explosion and spawns the wreck there (`AirCrashImpact`). Snapshot `SimSnapshot.Crashes` (`CrashView`).
- **Wrecks as cover** (`Combat/WreckCover.cs`): a wreck with hit points and a footprint radius ≥ `MinRadius` (1) is a
  hemisphere of that radius on the ground; a straight (non-ballistic) shot that enters it from outside before the
  unit it would hit, the ground and a shield stops there (`ImpactKind.Wreck`, `ProjectileImpact.Prop`), own and enemy
  shots alike (walls stop enemy shots only); a segment that starts inside passes out; artillery arcs over and its
  splash hurts wrecks as area damage (World/PropSystem.OnDamage). Apply: `PropSystem.HurtWreck` with the shot's damage
  (`ImpactWreck`). The index is per-world scratch in `CombatState.Cover`: sorted `(cell << 32) | prop` keys over 8 u
  cells, rebuilt in the sequential start of ProjectileSystem.Run when `PropStore.Version` moved, read-only in the
  parallel steps, earliest entry wins (ties: lowest prop index); trees and rocks are never looked at. `WreckHealthTests`.
