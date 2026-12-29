# Roadmap 2 — track M: gameplay mechanics and rules
> Part of [Roadmap 2](../ROADMAP2.md), the map of the plan: goal, the order of the modules in waves 13-22, who owns
> the points where two tracks meet, the decisions and the owner's questions. This file is the audit of the track and
> the specification of its modules: briefs are written from it. Where the two disagree on order or ownership,
> ROADMAP2 holds. Lines marked **Plan:** were added when the plan was assembled (2026-11-16).

Audit of main on 2026-11-16 by agent rm2-mech-3a8d-m1.

## 1. Where the project is (evidence)
The sim already plays as SupCom on most rules. Key evidence:
- Flow economy (economy.md "Economy model"; `Economy/EconomySystem.cs`): pay-first requests, per-army `efficiency = min(1,
  (stored + income·dt)/(demand·dt))` per resource, the same factor for every consumer (SupCom), mex output scaled by
  energy efficiency, storage = sum of blueprints, overflow wasted unless allies (`EconomyShare`). Shields drop at < 0.95,
  stealth / radar / sonar switch off on stall or pause (strategic.md, intel.md).
- Adjacency (`Economy/AdjacencyRules.cs`): pgen → energy users (T1 10 / hydro 12.5 / T2 15 / T3 20 % per side, cap 75 %),
  mass storage → mex +12.5 %, energy storage → pgen +12.5 %. Nothing else.
- Construction (`ConstructionSystem.cs`, 637 lines): build / repair (cost × `RepairCostFraction` 0.5) / reclaim
  (units: mass only, any army, not commanders; props: mass + energy) / assist chains depth 8 / capture / engineer
  patrol automation; in-place upgrades and enhancements; factories with queue, repeat, rally, dequeue refund, pause.
- Orders (`Orders/Order.cs` `OrderType`): Move, AttackMove, Attack (unit / ground), Patrol, Guard, Build, Repair, Reclaim,
  Capture, Launch, Load, Unload, TransportTo, Ferry, Dock, Teleport. Commands: Stop, pause, dive, Overcharge, fire states
  (fire at will / return / hold), enhancements, waypoint move / delete, line formation, pings, self-destruct (instant
  `KillUnit`), give units / resources (`Systems/CommandSystem.cs`).
- Combat (combat.md; `Combat/`, 2,064 lines): every shot is a projectile (Direct, Homing, Ballistic, Bomb, Beam, Manual,
  Torpedo, AntiTorpedo), hits the first ENEMY sphere on its path or the terrain (`ProjectileSystem`, grazing tolerance
  0.3), allied units do not block shots, area damage hits every army with a fixed linear falloff to 50 % at the edge
  (`DamageSystem.cs` line 32), turrets turn 360° at `TurretTurnRate`, line-of-fire check on auto targets, high arc when
  blocked, flak proximity fuse, fixed priority tiers (`TargetingSystem.Tier`), kill-count veterancy, EMP stun,
  Overcharge, walls, crush, experimental and ACU death blasts.
- Strategic (strategic.md): shield domes (regen, recharge, absorb shells / bombs from above), TML / nuke / anti-nuke /
  TMD, silo stockpile at a FIXED rate `dt / MissileBuildTime` (`Strategic/SiloSystem.cs` line 73), strategic subs.
- Intel (intel.md): per-team vision / radar / sonar / omni grids, ghosts of structures, stealth, cloak, stealth fields,
  omni beats stealth; radar contacts are anonymous `BlipView`s (no type, no "identified" state).
- Transport / naval / commander: transports, ferries, air staging, carriers, fuel, subs dive, torpedo defense, seabed
  walkers, walking Salem; ACU kit (Overcharge, death blast, teleporter), enhancements, SCUs, gateway.
- Rules (game-options.md): victory assassination / supremacy / annihilation / sandbox, unit cap, start resources, fog,
  speed lock, cheats, prebuilt base, teams, give units / resources, overflow sharing, score history.
- Missing in code (grep, empty): jamming, unit restrictions, no-rush, share conditions, DoT, target-priority data,
  turret arcs, wreck health, death weapons of structures, air crash damage, area commands, build templates / lines.

## 2. Gaps against Supreme Commander / Forged Alliance
| # | Gap | Source | What exists now (evidence) | Module | Prio |
|---|---|---|---|---|---|
| 1 | Engineers cannot assist a silo: nuke / anti-nuke / TML stockpile speed is fixed, so "assist the nuke with 20 engineers" does nothing | SC1 | `SiloSystem` line 73 fixed rate (code) | M1 | 1 |
| 2 | Adjacency pairs missing: mass producers → factories (mass cost), mass storage → mass fabricators, pgen → energy-per-shot weapons (verify each pair and value) | SC1/FA | 3 rule kinds in `AdjacencyRules` (code) | M1 | 2 |
| 3 | Reclaiming a living unit returns mass only, never energy | SC1 | `ExecReclaim` line 312 (code) | M1 | 3 |
| 4 | Silo missile build is automatic and endless up to MaxStorage; SupCom has a per-silo build order / auto toggle (verify FA behaviour) | SC1/FA | `SiloSystem` canBuild (code) | M1 | 3 |
| 5 | Volatile structures do not explode: T2/T3 pgens, T3 mass fabs, storages (chain reactions in tight bases; numbers verify) | SC1/FA | DeathDamage / DeathBlast only on experimentals + ACUs (code: data grep) | M3 | 1 |
| 6 | Crashing aircraft deal no damage where they fall | SC1/FAF | no crash in sim (code) | M3 | 2 |
| 7 | Wrecks have no health: not destroyed by fire, do not block direct shots (wreck cover) | SC1/FA | `PropStore` has no Health (code) | M3 | 2 |
| 8 | Rebuild on a wreck of the same structure gets its mass back | FAF | none (code) | M3 | 3 |
| 9 | Weapon target priorities are fixed tiers, not per weapon (AA prefers bombers, arty prefers structures, ...) | SC1 | `TargetingSystem.Tier` (code) | M4 | 2 |
| 10 | No turret arcs: every weapon turns 360°; hull-mounted guns (fighters, gunships, ship broadsides, bots) | SC1 | `WeaponBlueprint` has no yaw limits (code) | M4 | 2 |
| 11 | Area damage has a fixed 50 % linear falloff; SupCom deals full damage inside DamageRadius (verify) | SC1 | `DamageSystem` line 32 (code) | M4 | 2 |
| 12 | Damage over time (napalm / fire weapons; verify which UEF / Cybran units) | SC1/FA | none (code) | M4 | 3 |
| 13 | Per-weapon `DamageFriendly` / own-unit splash rule | SC1 | area damage hits all armies (code) | M4 | 3 |
| 14 | Missile turn rate and fuel are global: every missile steers at 5 rad/s and never runs dry, so fast units cannot outrun missiles | SC1 | `ProjectileSystem.HomingTurnRate` const (code) | M4 | 3 |
| 15 | Veterancy is kill count; FAF uses mass killed shared by damage dealers | FAF | `Veterancy.cs` (code) | M5 | 2 |
| 16 | No target-priority / snipe modes (ACU, engineers, experimentals, structures) | FAF | none (code) | M5 | 2 |
| 17 | Auto-Overcharge toggle; Overcharge ready state not in the snapshot | FAF | combat.md "Overcharge" (docs) | M5 | 3 |
| 18 | Engineers on attack-move do nothing special (FAF: reclaim / assist on the way, stop at the end) | FAF | AttackMove only in `OrderSystem` (code) | M6 | 2 |
| 19 | No area commands (area reclaim / repair / capture / assist / attack) | FAF/BAR | none (code) | M6 | 2 |
| 20 | A factory cannot assist another factory (copy its production) (verify FA) | SC1 | structure orders become rally orders (code) | M6 | 2 |
| 21 | Pause is the only toggle: shield, intel, stealth / cloak and production cannot be switched separately | SC1 | `PauseSystem` covers all (code) | M6 | 3 |
| 22 | Factory queue: no insert-at-front / reorder / count edits | SC1/FAF | Enqueue / Dequeue / Repeat only (code) | M6 | 3 |
| 23 | Coordinated attack: groups given linked orders arrive together (verify SC1) | SC1 | none (code) | M6 | 3 |
| 24 | Build grids, templates, wall drag (**Plan:** lines exist, `Input/PlacementShapes.cs`, found by track I's audit) | FAF/BAR | lines only (code); sim needs no change: queued Build orders | track I (I6a) | 2 |
| 25 | Radar jamming (false blips; UEF SCU Radar Jammer leftover) | SC1 | no "Jamm" in code (code) | M7 | 2 |
| 26 | Radar contacts never get "identified": a unit seen once and then on radar is anonymous; omni does not identify (verify SC1 rule) | SC1 | `BlipView` has no type (code) | M7 | 2 |
| 27 | Wrecks / deposits not remembered in fog (ghosts are structures only) | SC1 | intel.md "Ghosts" (docs) | M7 | 3 |
| 28 | Share conditions: full share vs share-until-death when a teammate dies | FA | none (code; ROADMAP line 765) | M8 | 1 |
| 29 | Unit restrictions in the lobby (no nukes, no air, no naval, no T3, no experimentals, ...) | SC1 | none (code) | M8 | 2 |
| 30 | AI cheat multipliers (resource and build-rate multiplier per AI army) | FAF | `AiDifficulty` Easy/Normal/Hard only (code) | M8 | 2 |
| 31 | No-rush timer (verify SC1 vs FAF) | SC1/FAF | none (code) | M8 | 3 |
| 32 | Air staging repair cost, auto-refuel thresholds, gunship hover | SC1 | ROADMAP line 792 (docs) | M9 | 3 |
| 33 | Fatboy releases units at its back without a drive-out | SC1 | ROADMAP line 813 (docs) | M9 | 3 |
| 34 | Shield overspill to overlapping domes | SC1 | none | not planned: a vanilla weakness FAF reworked (verify); stacked domes already absorb at the first surface | — |
| 35 | Emergency drop of cargo when the transport dies | — | cargo dies (code) | not planned: SupCom kills the cargo too | — |
| 36 | Terrain deformation by big explosions | Spring/BAR | none | not planned: see section 3 | — |

## 3. Where we can do better than Supreme Commander
- **Economy priorities instead of blind uniform throttling (M2).** SupCom's stall slows every consumer by the same factor,
  so one experimental starves shields, intel and the factory making AA; players fix it with mods (FAF EcoManager) or
  by pausing by hand. Build a per-unit priority (High / Normal / Low, BAR-style toggle) and a stall rule that serves
  High first, then Normal, then Low, each class uniform inside (SupCom when every unit is Normal). Upkeep consumers
  (shields, intel, stealth) default to High. Within reach: `EconomySystem` already sums per army per chunk; three
  class sums replace one, still deterministic.
- **"Why am I stalling" (M2).** SupCom shows only totals. The sim already knows every request: publish per-army demand
  by category (factories, engineers, upgrades, silos, shields, intel, fabs, weapons) and the top 5 consumers in the
  snapshot; track I draws the overlay. Mass fabricators auto-toggle on an energy threshold (FAF did it in the UI;
  we do it in the sim, per army setting, so replays and AI share it).
- **Area commands and engineer attack-move (M6).** SupCom makes you click every wreck. Area reclaim / repair /
  capture / assist / attack (BAR) and attack-move engineers (FAF) remove pointless clicks without playing for the
  player: the command is expanded in `CommandSystem` at apply time into ordinary orders, sorted deterministically.
- **Target priority presets (M5).** FAF added snipe buttons late; we make them a unit setting (default, ACU,
  engineers, structures, experimentals, anti-air first) read by `TargetingSystem` beside the blueprint priorities (M4).
- **Overkill avoidance for slow shots (M5).** SupCom artillery and missile batteries waste volleys on a dying unit.
  A sequential pass sums incoming projectile damage per target; the parallel targeting reads it next tick and skips
  targets already dead on paper (per-weapon opt-in for slow shots only, so direct-fire feel stays SupCom).
- **Mass-based shared veterancy (M5).** SupCom gives the vet to whoever lands the last shot, so a T1 tank that kills an
  experimental's last 10 HP gets one kill. FAF's model (experience = mass of what you damaged, shared by damage dealt)
  rewards the units that did the work; cheap: per-unit damage-dealt bookkeeping in `DamageSystem` (sequential).
- **Ferry automation (M9).** SupCom ferries need a beacon per route and units sent by hand. Factory rally onto a ferry
  beacon (new units board automatically), several drop points per route, transports join a route by guarding it.
- **Kept as SupCom, not "improved":** no auto-dodge and no auto-kite (they play the game for the player; the owner wants
  SupCom micro); shield vs artillery stays the SupCom duel (domes absorb shells, artillery breaks them); full-speed
  late game is track E's work (the sim is already parallel; every system in this track keeps zero cost when unused).
- **Terrain deformation: rejected.** Height changes invalidate `NavGrid` slope classes, clearance, region graphs and
  goal-field caches (track E: a mid-game region graph already costs ~14 ms on 1024 maps), make every save carry a
  height delta grid, change line-of-fire and the terrain mesh / shadows / water on the client, and SupCom never had it.
  Craters as decals (track V) and the existing nuke prop-clearing give the look at no sim cost.

## 4. Modules

### M1 Economy rules completion (M, prio 1)
- Goal: SupCom economy rules a veteran player tries in the first games all work: assisting a nuke speeds it up, the
  full adjacency table, energy from reclaimed units.
- Must-haves:
  - Silo stockpile driven by build power: `SiloBlueprint.BuildRate` (silo's own) + engineers that Guard the silo
    (assist chains included) add their BuildRate; pay-first through the flow economy (`ReservedWork` as for upgrades);
    snapshot shows assisters' `WorkProgress`. Data: set silo BuildRate so unassisted times stay as today.
  - Silo build toggle (auto build on / off per silo, `SetSiloAutoCommand`) if FA works that way (verify first).
  - Adjacency: mass extractor / fabricator → factory (mass use reduction), mass storage → fabricator (+mass), pgen →
    `EnergyPerShot` weapons and Overcharge? (only the pairs confirmed for SupCom/FA; values in `AdjacencyRules`, client
    placement preview already reads the rules).
  - Unit reclaim returns energy too (BuildCostEnergy × fraction, at the SupCom ratio, verify).
- Owns: `Economy/AdjacencyRules.cs`, `AdjacencySystem.cs`, `ConstructionSystem.cs` (Guard on silo), `Strategic/SiloSystem.cs`,
  blueprint data of silos. Shared: `UnitBlueprint.Strategic.cs` (one field), `CommandSystem.cs` (one case line).
- Depends on: nothing.
- Research: INDEX "Build, repair, reclaim, capture, converters" (`BuilderCAI.cpp`, `Builder.cpp`); "Shields, nukes,
  anti-missiles, stockpiles" (`StarburstLauncher.cpp`, gadget `unit_stockpile_limit`).
- Checks: sim tests (nuke with 10 assisting engineers stocks in ≈ time / (1 + Σrate/siloRate); resources spent = work;
  adjacency values per pair; reclaim energy); `Rts.Bench -- ai` 2 seeds still end; golden hash updated on purpose.
- Risks: StateHash changes (silo state); AI stockpile timing (track A told); `ConstructionSystem` merge conflicts with M6.
- **Plan:** M1 also adds the launch kind (tactical / strategic) to the launch view of the snapshot; the announcer
  (track I, I11) guesses it from the effect size today.

### M2 Economy priorities and stall breakdown (M, prio 2)
- Goal: a stall throttles low-priority consumers first; the player sees which consumers eat the economy.
- Must-haves:
  - `UnitStore` byte `EcoPriority` (High / Normal / Low), `SetEcoPriorityCommand`; defaults by category (upkeep
    consumers High, everything else Normal). `EconomySystem`: three class sums per chunk, classes served in order, each
    uniform inside; with all Normal the numbers equal today's (test).
  - Mass fabricator auto-toggle per army: `SetFabricatorPolicyCommand(threshold)`: fabs pause below an energy-storage
    fraction, resume above (hysteresis), sequential, deterministic order.
  - Snapshot `ArmyView.EconBreakdown`: demand per category (8 floats each resource) and top 5 consumers (handle, bp,
    request), own army and allies only. Track I draws the overlay and the priority button.
- Owns: `Economy/EconomySystem.cs`, `PauseSystem.cs`, new `Economy/EcoPriority.cs`, `Economy/FabricatorPolicy.cs`.
  Shared: `Components.cs` / `UnitStore.cs` (one field), `SimSnapshot.cs` (one view), `CommandSystem.cs` (two cases).
- Depends on: M1 (same files: run after it).
- Research: INDEX "Resources, metal spots" (`ResourceHandler.cpp`); "Build, repair, ..." gadget `game_energy_conversion`
  (converter auto toggle); BAR builder priority gadget (BAR_INDEX grep "priority").
- Checks: test all-Normal = old numbers bit for bit; stall test (High shield keeps 100 % while Low factories drop);
  fabricator hysteresis test; save/load round trip; `BENCH_ALLOC=1` shows no new allocations per tick.
- Risks: hot path of `EconomySystem` (keep chunk sums, no per-tick allocation); StateHash; AI uses defaults.

### M3 Wrecks, volatile deaths and crashes (M, prio 1)
- Goal: bases of pgens explode in chains, falling aircraft hurt what they land on, wrecks give cover and can be
  shot apart, rebuilding on a wreck refunds it.
- Must-haves:
  - Generic `DeathWeapon {Damage, Radius, Delay, Layers}` blueprint block for any unit (move `Experimental.DeathDamage`
    to it, keep reading old data); data for T2/T3 pgens, T3 (T2?) fabs, storages with SupCom values (verify); queued
    like `PendingBlast`, so chains resolve over ticks in a fixed order.
  - Air crash: a killed aircraft falls along its velocity (`Crashing` state, no orders, not targetable), impact =
    area damage scaled by its mass / tech (experimental air big) and the wreck lands there; 9b death visuals follow
    the sim position (track V informed).
  - Wreck health (`PropStore.Health` = fraction of the unit's MaxHealth); direct shots and area damage hit wrecks
    (direct shots: wrecks of radius ≥ a threshold block, as walls do; enemy and own alike); a wreck at 0 HP is gone;
    reclaim value shrinks with health (verify FA rule).
  - Rebuild bonus: building a structure on its own wreck (same blueprint, same footprint) consumes the wreck and
    credits its mass to the build (FAF).
- Owns: `World/PropStore.cs`, `World/PropSystem.cs`, `Systems/DamageSystem.cs`, `Combat/ProjectileSystem.cs` (wreck
  hits), `Experimental/ExperimentalSystem.cs` (death queue), new `Combat/DeathWeapons.cs`, `Combat/AirCrash.cs`, data.
  Shared: `SimSnapshot.cs` (`PropView.Health`, crashing flag).
- Depends on: nothing (M4 touches ProjectileSystem too: not in parallel).
- Research: INDEX "Unit deaths (sinking, crashing)" (gadgets `unit_crashing_aircraft`, `unit_death_animations`);
  "Terrain, map files, deformation, props" (`engine/rts/Sim/Features/`, `featuredefs.lua`).
- Checks: tests (T3 pgen row chain-kills its neighbours over ticks; crash damage at the impact point; shot stopped by
  a wreck; rebuild credit); `--scene deaths:air` and `--scene deaths:structures` screenshots; bench 2000/side with
  `BENCH_ALLOC=1` (prop hits must not slow the projectile phase: use the existing prop grid).
- Risks: projectile phase cost (props are many: test only wreck props, trees never); save coverage of new prop
  fields; golden hash; duel balance (artillery splash now meets wrecks).
- **Plan:** the crash position comes from the sim; the death visuals of track V follow it.

### M4 Weapon rules from blueprints (M, prio 2)
- Goal: every SupCom weapon parameter that changes how a fight plays is blueprint data: priorities, arcs, falloff,
  DoT, friendly damage, missile behaviour.
- Must-haves:
  - `WeaponBlueprint.TargetPriorities` (ordered category lists, SupCom style) read by `TargetingSystem` before the
    tier rule; data for AA, artillery, bombers, TML, torpedo units (track U fills the rest).
  - Turret arcs: `YawMin/YawMax` relative to the hull, and `HullAimed` weapons (no turret): an idle-ordered or
    attack-move unit turns its hull toward its target (MovementSystem facing request, own slot only).
  - `DamageFalloff` per weapon (0 = SupCom full damage inside the radius, the default once balance is re-checked).
  - `DoT {Pulses, Interval}`: queued pulses in a per-world list, applied by DamageSystem.
  - `DamageFriendly` (false = splash spares own and allied units).
  - Missile `TurnRate` and `FuelTime` per weapon (missiles run dry and fall).
- Owns: `Combat/TargetingSystem.cs`, `WeaponSystem.cs`, `ProjectileSystem.cs`, `CombatCatalog.cs`, `Systems/DamageSystem.cs`;
  shared `Data/UnitBlueprint.cs` (weapon fields), `Systems/MovementSystem.cs` (hull facing: minimal).
- Depends on: M3 (same DamageSystem / ProjectileSystem: after it).
- Research: INDEX "Weapons, aiming, projectiles, damage" (`Weapon.cpp`, `weapondefs.md`: `edgeEffectiveness`,
  `maxAngleDif`, `onlyTargetCategory`, `badTargetCategory`; `game/weapons/`).
- Checks: unit tests per field; `duelmatrix uef cybran` before / after (AI_TUNING "Unit balance"), differences listed;
  `SimulationIsDeterministicAcrossThreadCounts`; bench 2000/side same ms ±5 %.
- Risks: balance moves (falloff change); targeting is the hottest parallel system: priorities as precomputed per-bp
  masks; golden hash.

### M5 Smart targeting, veterancy and the ACU (M, prio 2)
- Goal: the player sets what units shoot first, slow weapons stop overkilling, veterancy rewards the real work,
  Overcharge can fire by itself.
- Must-haves:
  - `SetTargetPresetCommand(units, preset)`: Default / Commander / Engineers / Structures / Experimentals / AntiAir;
    stored per unit (byte), read by `TargetingSystem` after M4's blueprint priorities; snapshot field for track I.
  - Overkill avoidance: sequential pass sums the damage of projectiles in flight per target (`IncomingDamage[]`,
    rebuilt each tick, `[NoSave]` derivable); weapons flagged `AvoidOverkill` (artillery, missiles, TML) skip targets
    whose health ≤ incoming.
  - FAF veterancy: per-unit damage-dealt ledger (sequential in DamageSystem), on death each damager gets experience =
    victim mass × share; levels at multiples of its own mass (verify FAF thresholds); keep `Veterancy.MaxHealth` API.
  - Auto-Overcharge toggle (fires at the best target when stored energy allows: FAF rules, verify) and
    `UnitView` Overcharge ready / reload for the button.
- Owns: `Combat/TargetingSystem.cs`, `Veterancy.cs`, `OverchargeSystem.cs`, new `Combat/TargetPresets.cs`,
  `Combat/Overkill.cs`. Shared: `Components.cs` (byte), `SimSnapshot.cs`, `CommandSystem.cs` (one case each).
- Depends on: M4.
- Research: INDEX "Weapons, aiming ..." (`weapondefs.md` targeting); "Commander weapon, ..." (gadget
  `unit_dgun_behaviour`); FAF unit database and FAF veterancy notes (EXTERNAL.md "FAF").
- Checks: tests (preset ACU picks the commander over closer tanks; 6 artillery do not all fire at a 1-HP unit;
  experience split by damage; auto-OC fires once per reload); duel matrix; AI match runs.
- Risks: veterancy save migration (old `Kills` values: convert or keep both); determinism of the ledger (fixed order
  in DamageSystem); targeting cost.
- **Plan:** the veterancy thresholds per unit are U1's blueprint field (wave 16); M5 (wave 17) writes the rule on it.

### M6 Orders and automation (M, prio 2)
- Goal: every SupCom order works and the FAF / BAR helpers that save clicks exist.
- Must-haves:
  - `AreaOrderCommand(type, center, radius, queue)`: Reclaim (wrecks then trees; optional "mass only"), Repair,
    Capture, Assist (unfinished), Attack (enemies in the area, nearest first); expanded once at apply time into
    ordinary orders sorted by (distance, index), split among the selected builders.
  - Engineer attack-move: builders reclaim / repair / assist on the way like patrol (`EngineerPatrol` reused) and stop
    at the destination.
  - Factory assists factory: Guard on a factory copies its current queue item each time (verify SC1 rule).
  - Separate toggles: `SetToggleCommand(kind)` for Shield / Intel / Stealth (cloak) / Production / Weapon (blueprint
    declares which); Pause stays "everything" for back-compat.
  - Factory queue editing: insert at front, move an entry, change a count (`FactoryEditCommand`).
  - Coordinated attack (verify SC1): linked group orders take the slowest group's arrival time.
- Owns: `Orders/` (new `AreaCommands.cs`, `ToggleCommands.cs`), `Economy/EngineerPatrol.cs`, `FactorySystem.cs`,
  `PauseSystem.cs`. Shared: `CommandSystem.cs` (case lines), `ConstructionSystem.cs` (attack-move case),
  `OrderSystem.cs`.
- Depends on: M1 (ConstructionSystem), M2 (PauseSystem) for merge order only.
- Research: INDEX "Build, repair, reclaim ..." (`BuilderCAI.cpp` area commands, `FactoryCAI.cpp`); "Selection, orders
  input, command card" (widget `gui_ordermenu`).
- Checks: tests per command; replay round trip of each new command; AI unaffected (`Rts.Bench -- ai` same winner on
  2 seeds or a stated reason).
- Risks: CommandSystem shared file (case lines only); order queue saves (new OrderType values appended only).
- **Plan:** the Fire Beetle's detonate order is added by U7 with the unit (wave 20), on this module's order plumbing.

### M7 Intel completion (M, prio 2)
- Goal: SupCom intel warfare: UEF jammers make false blips, identified contacts stay identified, wrecks and deposits
  are remembered in the fog.
- Must-haves:
  - Jamming: `Intel.JamRadius`, `JamBlips` (count), enhancement effect for the UEF SCU Radar Jammer; enemies with radar
    over the jammer see N fake blips that wander deterministically around it (`DetRandom` per jammer); omni and vision
    remove them; fake blips are sim state (they ride the snapshot only).
  - Identification: per team, a unit seen in vision (or covered by omni, verify) stays "identified" while continuously
    on radar: `BlipView.Bp` (−1 = unknown) + tech class; lost when radar contact breaks.
  - Fog memory of wrecks and mass / hydro deposits (props in explored cells keep last-seen state).
  - Counter-intel stays as is (stealth, cloak, fields); add sonar stealth checks for jammers on ships if data needs.
- Owns: `Intel/` (new `JammerSystem.cs`, `Identification.cs`), `IntelSnapshotWriter.cs`. Shared: `SimSnapshot.cs`
  (BlipView fields), `UnitBlueprint.cs` (Intel fields).
- Depends on: nothing.
- Research: INDEX "Sight, radar, sonar, cloak" (`LosHandler.cpp`, `LosMap.cpp`, radar jammer maps; `modrules.lua` sensors).
- Checks: tests (jammer blips appear only for enemies with radar; omni clears them; identified contact keeps type);
  intel cost on 1024 with 4 armies ≤ today + 0.2 ms (bench); fog-filter test: no hidden unit leaks into the snapshot.
- Risks: snapshot leak of identity (test it); IntelSystem parallel bands (jammers sequential); StateHash.
- **Plan:** M7 also closes the snapshot leak of wrecks and deposits (LESSONS "Relitti e giacimenti visibili") that
  A3's invariants report.

### M8 Lobby rules: share, restrictions, cheats, no-rush (M, prio 1)
- Goal: the SupCom / FAF lobby rules for team games and custom games.
- Must-haves:
  - `GameOptions.Share` (FullShare / ShareUntilDeath): on defeat in assassination the units go to the strongest living
    ally (FullShare; FAF rule, verify) or die (today's behaviour); resources too.
  - `GameOptions.Restrictions` (flags: NoNukes, NoTacticalMissiles, NoAir, NoNaval, NoT3, NoExperimentals, NoArtillery,
    NoShields, NoSupportCommanders, ...) mapped to categories; `CanBuild` / factory enqueue / AI rosters / sandbox
    respect them; build menus grey them (track I).
  - AI cheat multipliers per AI slot: resource income × M and build rate × B (FAF AIx), applied in EconomySystem /
    ConstructionSystem through `Army` fields; lobby wire codec appended (protocol version bump).
  - No-rush timer: N minutes during which units cannot leave a radius around their start (and weapons cannot hit
    other armies' zones; verify SC1 / FAF rule), countdown in the snapshot.
  - Spawn options (fixed / random / balanced-by-team) if the setup does not have them yet (verify in `GameSetup`).
- Owns: `GameOptions.cs`, `Systems/CleanupSystem.cs`, `Economy/DiplomacySystem.cs`, new `Rules/Restrictions.cs`,
  `Rules/NoRush.cs`; `LobbyOptions` codec (multiplayer area, small). Shared: `Army.cs`, `EconomySystem.cs` (one
  multiply), `ConstructionSystem.cs` (one multiply).
- Depends on: nothing; M2 only for the EconomySystem merge.
- Research: INDEX "Game options, victory, teams" (`modoptions.lua`, gadgets `game_end`, `game_team_resources`, `Team.cpp`).
- Checks: tests per option; `Rts.Bench -- ai ... options=...` with restrictions and full share (game ends, no
  restricted unit built); `mp` self-test with the new codec; old saves load with defaults.
- Risks: lobby protocol and save header versions; AI must read restrictions through roles (hard rule 10).
- **Plan:** M8 owns the AI multiplier in the sim and its option; A12 adds personalities, difficulty and the lobby
  label on top, no second multiplier. The module that adds an option adds its row to setup and lobby; I8 owns the
  map browser, the layout and the restrictions dialog.

### M9 Transport and air logistics (S, prio 3)
- Goal: the rest of SupCom air logistics and a ferry that needs fewer clicks than SupCom's.
- Must-haves: air staging repair costs resources (SupCom rate, verify); auto-refuel / auto-repair thresholds per
  aircraft (dock below X % fuel or HP; default as today); gunship hover over the target instead of orbiting (verify
  SC1); factory rally onto a ferry beacon makes new units board; several drop points per ferry route; Fatboy release
  with a short drive-out.
- Owns: `Transport/`, `Systems/MovementSystem.Vtol.cs`, `Experimental/MobileFactoryRelease.cs`, `Economy/FactorySystem.cs` (rally).
- Depends on: M6 (FactorySystem edits) for merge order.
- Research: INDEX "Commander weapon, evolution, carriers, transports" (`game/modules/transport/`); "Aircraft movement"
  (`HoverAirMoveType.cpp`).
- Checks: tests; `--scene transport` screenshot; AI match runs.
- Risks: TransportSystem runs before the alive-list rebuild (keep that contract); StateHash.

**Plan:** waves (ROADMAP2 section 6): M1, M3 wave 14; M4, M2 wave 15; M7, M8 wave 16; M5 wave 17; M6 wave 18; M9
wave 19. "Wave A / B / C" below are the audit's own steps.

**Order inside the track.** Wave A in parallel: M1 (economy / strategic), M3 (props / deaths), M7 (intel), M8 (rules).
Wave B: M4 (after M3), M2 (after M1), M9. Wave C: M5 (after M4), M6 (after M1 and M2). M3, M7 and M8 touch disjoint
files; M1 and M8 both add one line to `ConstructionSystem` (merge by hand). Every module re-baselines the golden hash
on purpose and runs the duel matrix when it touches combat.

## 5. Leftovers of the first plan in this track
| Leftover (source line) | Still open? (evidence) | Module or "drop: why" |
|---|---|---|
| ROADMAP 639 "terrain blocking direct fire" | no: `ProjectileSystem` ground crossing + `LineOfFire` (code) | drop: done (stale line) |
| ROADMAP 642 "reclaim energy from units" | yes: `ExecReclaim` mass only (code) | M1 |
| ROADMAP 653 "drag-to-place lines" | no: `Input/PlacementShapes.cs` (client; **Plan:** corrected from track I's audit) | drop: done (grids, walls, templates: I6a) |
| ROADMAP 658 "fog wrecks/deposits" | yes: ghosts are structures only (docs) | M7 |
| ROADMAP 658 "drop Attack orders on targets lost in fog" | no: combat.md (docs) | drop: done |
| ROADMAP 737 "shield HP kept on enhancement swap" | no: `StrategicSystem.InitUnit` keeps it (docs) | drop: done |
| ROADMAP 743 "Stop cancels the enhancement" | no: `CommandSystem` StopCommand (code) | drop: done |
| ROADMAP 743 "mobile TML moves into range" | not checked (docs) | M6 (attack-move / launch: verify first) |
| ROADMAP 754 "UEF SCU Radar Jammer enhancement" | yes: no jamming in code (code) | M7 |
| ROADMAP 754 "UEF Engineering Drones" | yes (docs) | track U (unit), needs no new mechanic beyond M6 assist |
| ROADMAP 755 "Overcharge reload/charge in the snapshot" | yes: combat.md says not in snapshot (docs) | M5 |
| ROADMAP 765 "share-until-death / full share" | yes: none (code) | M8 |
| ROADMAP 765 "alliances" (changing in game) | yes (docs) | M8 if the owner wants it (question 4) |
| ROADMAP 792 "staging repair cost, emergency drop, gunship VTOL hover" | yes (docs) | M9 (emergency drop: drop, SupCom has none) |
| ROADMAP 813 "Fatboy drops units without a drive-out" | yes: transport / commander docs (docs) | M9 |

## 6. Questions for the owner
1. **Veterancy model**: SupCom (kills count, last shot takes it) or FAF (mass of damaged units, shared by damage)?
   Recommend FAF: fairer, and it is what today's SupCom players know.
2. **Economy priorities** (not in SupCom): add the High / Normal / Low toggle with "all Normal = SupCom"? Recommend yes.
3. **Area damage falloff**: switch to SupCom full damage inside the radius (needs a balance pass with the duel
   matrix)? Recommend yes, as a per-weapon field defaulting to SupCom.
4. **Alliances during a game** (SupCom "locked teams" vs changeable): recommend locked teams only (simpler, FAF default).
5. **Share condition default**: recommend Full Share (FAF default, verify) with Share Until Death selectable.
6. **Terrain deformation**: recommend no (section 3); craters as decals only.

**Plan:** all six are decided under the owner's rule: ROADMAP2 section 13 (items 2, 3, 4), section 11 (economy
priorities) and section 12 (no terrain deformation).
