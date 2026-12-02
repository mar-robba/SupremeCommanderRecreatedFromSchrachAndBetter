# Blueprints and factions

Units are data (`data/blueprints/units/*.json`, loaded into `BlueprintDb`); a faction is a data file that maps roles
to blueprints. This file holds the faction contract and the unit rosters.

**Contracts of this area**
- Sim and AI code never names a unit id (`"uef_..."`): it asks a role of the army's faction (CLAUDE.md hard rule 10).
- Every shipped faction fills every required role; code that uses an optional role handles -1.
- `BlueprintDb` and `FactionDb` are immutable after loading and may be read from any thread.
- Build lists are blueprint data: `Builds`, `BuiltBy`, `UpgradesTo` ([core.md](core.md) "Data model").
- Owner decision 2026-10-23: two factions only (UEF and Cybran).

Files and top-level types of this area: [index/factions.txt](index/factions.txt) (generated).

## Factions (`Rts.Sim/Data/FactionDb.cs`, `data/factions/*.json`) — contract for faction/AI agents
- A faction = `data/factions/<id>.json`: `Id` (lowercase, = file name = the blueprint id prefix of its units, e.g.
  `cybran` → `cybran_t1_tank`), `Name`, `Commander` (blueprint id of the starting commander), `Color` ("#RRGGBB" UI
  accent), `Description`, `Roles` {role → blueprint id}, optional `Skin` (I5, client only, ignored by the sim: the
  interface frame colours / shape of that faction, `UI/UiSkin`, input-ui.md "Interface look"), optional `SoundStyle` (I9, client
  only, ignored by the sim: `classic` (default) / `industrial` (UEF) / `electronic` (Cybran), the faction's weapon, motion
  loop and unit response sounds, audio.md "Sound identity"). Loaded with the blueprints into `BlueprintDb.Factions`
  (`FactionDb`: file order = ordinal id order, ids case-insensitive, immutable, readable from any thread). Loading
  throws `InvalidDataException` for an unknown role name, a role/commander pointing to a missing blueprint, a bad
  color, duplicate ids or the reserved id `random`. `uef.json` is the reference file.
- `UnitBlueprint.Faction` = JSON `"Faction"`, else the id prefix before the first `_` (`BlueprintDb.FactionOfId`).
- `SkirmishSettings.Factions[army]` (null/"" = `uef`, `random` = `FactionDb.Resolve(choice, seed, army)`, the same on
  every machine; unknown id → `InvalidOperationException`) → `Army.Faction` (saved with the game, so loads and replays
  keep it) → the army starts with its faction's `Commander`. Exposed as `ArmyView.Faction` (snapshot) and
  `PlayerInfo.Faction` (save/replay header).
- **Rule: sim/AI code never hard-codes unit ids** (`"uef_..."`): it asks a role of the army's faction:
  `w.Blueprints.Factions.RoleBlueprint(w.Armies[a].Faction, FactionRoles.TankT1)` → blueprint index, -1 = none
  (`FactionBlueprint.Role(role)` on a resolved faction). `grep -rn '"uef_' src/Rts.Sim` must only find doc comments.
  Tests, client visual scenes (`--scene ...`) and data files may use ids. Example: `AiBrain` resolves its `Bp*` fields
  from roles once per brain; `StrategicApi.NukeSiloOf(w, army)` = the faction's `nuke_silo` (else the first faction
  that has one).
- Roles are `FactionRoles` constants. **Required** roles must be filled by every shipped faction (AI/sim code may rely
  on them); **Optional** roles (`FactionRoles.Optional`) are faction-specific units, code using them must handle -1.
  Tests (`FactionTests`): `EveryFactionFillsEveryRequiredRole`, `EveryFactionBlueprintHasARole` (every non-variant
  blueprint of a faction is its commander or some role, so the AI can find it), `RoleListsAreConsistent`.
  - Required: engineer_t1, engineer_t2, engineer_t3, scu, scout_t1, tank_t1, artillery_t1, mobile_aa_t1,
    amphibious_t2, heavy_tank_t2, mml_t2, mobile_aa_t2, assault_t3, artillery_t3, air_scout_t1, interceptor_t1,
    bomber_t1, transport_t1, gunship_t2, torpedo_bomber_t2, transport_t2, air_staging, air_superiority_t3,
    spy_plane_t3, strat_bomber_t3, frigate_t1, sub_t1, destroyer_t2, cruiser_t2, battleship_t3, land_factory_t1,
    land_factory_t2, land_factory_t3, air_factory_t1, air_factory_t2, air_factory_t3, naval_factory_t1,
    naval_factory_t2, naval_factory_t3, quantum_gateway, mex_t1, mex_t2, mex_t3, pgen_t1, pgen_t2, pgen_t3, hydro,
    mass_fab_t2, mass_fab_t3, mass_storage, energy_storage, pd_t1, pd_t2, aa_t1, aa_t2, aa_t3, torpedo_t1, shield_t2,
    tml, tmd, artillery_installation_t2, artillery_installation_t3, nuke_silo, anti_nuke, radar_t1, radar_t2, omni_t3,
    sonar_t1, sonar_t2, exp_land.
  - Optional: mobile_shield_t2, mobile_stealth_t2, siege_t3, sniper_t3, fighter_bomber_t2, gunship_t3, carrier_t3,
    pd_t3, torpedo_t2, shield_t3, stealth_field_t2, exp_land_2, exp_air, exp_naval, exp_artillery, light_assault_t1,
    shield_ed2_t2, shield_ed3_t2, shield_ed4_t3, shield_ed5_t3, nuke_sub_t3, sonar_t3, wall_t1, transport_t3,
    rocket_bot_t2, armored_assault_t3, eng_station_t1, eng_station_t2, eng_station_t3, exp_satellite,
    orbital_satellite.
- **New faction** (e.g. Cybran): add `data/factions/cybran.json` + `cybran_*` blueprints in `data/blueprints/units`
  (build lists via `Builds`/`BuiltBy` inside the faction); fill every required role and the optional ones it has; a
  unit that fits no role gets a new (optional) role. Nothing else: the client lists it automatically (setup FACTION
  column, sandbox FACTION filter, `--faction cybran`), the AI plays it through roles.
- **AI agents** ask roles, never ids; prefer required roles, fall back when an optional role is -1 (e.g. no mobile
  shield → skip it, no `exp_air` → build `exp_land`).
- **New role**: a constant in `FactionRoles` + an entry in `FactionRoles.All` (+ `Optional` if not every faction has
  one) + the role in every `data/factions/*.json` + the lists above. Role names are lowercase `<kind>_t<tier>`.
- Client: setup screen FACTION column per slot (`GameConfig.FactionChoices` = every faction, then Random; unknown ids
  block the start via `GameConfig.Problem(factions)`), `--faction ID` (local player) / `--factions a,b,...` (slots in
  order), sandbox spawn panel FACTION filter (`SandboxPanel.MatchesFaction`), slot factions kept in `ClientGameData`
  and rebuilt from save headers.
- Blueprint blocks of the commander and experimental mechanics (data only; behaviour in
  [commander.md](commander.md)): `Data/UnitBlueprint.Experimental.cs` (`Experimental` = `ExperimentalBlueprint`
  crush and death-blast numbers; `BuildListFrom` merged into the build list at load; `Enhancements` =
  `EnhancementBlueprint` with `EnhancementSlot`, cost, `EnhancementEffects`, `WeaponModifier`),
  `Data/UnitBlueprint.DeathBlast.cs` + `Data/DeathBlastBlueprint.cs` (the commander death explosion: delay, two
  damage rings, run by `CommanderDeathBlast` through the strategic detonation queue), `Data/OverchargeBlueprint.cs`
  (`WeaponBlueprint.Overcharge`: `MinEnergy`, `MaxEnergy`, `DamagePerEnergy`, `DamageRadius`, `Reload`, run by
  `OverchargeSystem`), `Data/UnitBlueprint.Teleport.cs` (`Teleport` = `TeleportBlueprint`, run by `TeleportSystem`).
  JSON `{}` for any of these blocks = the defaults; null = the unit lacks the ability.
- `Data/UnitBlueprint.Air.cs` (E8): how an aircraft flies, enum `AirRole` (Auto, None, Fighter, Bomber, Gunship,
  Transport); JSON `"AirRole"` (default Auto) and the derived `FlightRole` (from the layer, categories and weapons,
  never the unit id; behaviour in [pathing.md](pathing.md) "Aircraft flight").

## Cybran faction & stealth/EMP (wave 5l)

**Data.** `data/factions/cybran.json` + 80 `cybran_*` blueprints (SupCom1 roster: ACU/SCU with enhancements,
engineers T1–T3, land/air/naval T1–T3, Monkeylord, Soul Ripper, Scathis, full base set). Every required role is
filled; Cybran-only optional roles: `light_assault_t1` (Hunter), `mobile_stealth_t2` (Deceiver), `shield_ed2_t2` …
`shield_ed5_t3`. UEF-only roles stay empty, and `shield_t3` is empty (ED4/ED5 are upgrade-only, as in SupCom1).
Balance mirrors the UEF unit of the same role (builders same speed; combat units a little faster). Every
`Visual.Shape` starts with `cy_`; air factories reuse the land factory shapes. `CybranRosterTests` checks roles,
in-faction build lists, reachability from the commander, `UpgradesTo` chains and the Cybran specifics.

The other parts of that section are in their areas: stealth, cloak and stealth fields in [intel.md](intel.md), EMP stun
in [combat.md](combat.md), seabed walkers in [naval.md](naval.md), the shield chain in [strategic.md](strategic.md),
models and status visuals in [rendering.md](rendering.md), the AI note in [ai.md](ai.md).

## Missing units & walls (8a: `Rts.Sim/Combat/Walls.cs`, `Naval/WalkingShips.cs`, `data/blueprints/units`)

The SupCom 1 vanilla units UEF and Cybran still lacked (gap rows G8, G9). Almost all data: the existing modules
(silos, subs, Atlantis cargo, intel fields, upgrades) carry them. Faction roles are optional (`FactionRoles`
`NukeSubT3`, `SonarT3`, `WallT1`; json also `light_assault_t1`, `stealth_field_t2`, `carrier_t3`): the AI does not
build them. Tests: `MissingUnitsRosterTests` (roles, reachable from the commander, build lists, sonar upgrade chain).
- **Units**: UEF Mech Marine `uef_t1_mech_marine` (T1 land factory bot); UEF T2 stealth field generator; T3 sonar
  platforms (`uef_t3_sonar`, `cybran_t3_sonar`, `UpgradesTo` from the T2 sonar; Cybran's is radar/sonar stealthed);
  T3 strategic missile subs `uef_t3_strategic_missile_sub` / `cybran_t3_strategic_missile_sub` (T3 naval factory);
  Cybran T3 carrier `cybran_t3_aircraft_carrier`; T1 walls `uef_t1_wall` / `cybran_t1_wall` (commander + engineers).
- **Forged Alliance units** (12b-1, gap G13): UEF Broadsword `uef_t3_heavy_gunship` (`gunship_t3`) and Continental
  `uef_t3_transport` (`transport_t3`, T3 air factory); Cybran Wailer `cybran_t3_heavy_gunship` (`gunship_t3`, T3 air
  factory), Hoplite `cybran_t2_rocket_bot` (`rocket_bot_t2`, T2/T3 land factory), Brick
  `cybran_t3_armored_assault_bot` (`armored_assault_t3`, T3 land factory), Megalith `cybran_x_megalith`
  (`exp_land_2`, T3 engineer). New optional roles `TransportT3`, `RocketBotT2`, `ArmoredAssaultT3`; the AI reads
  none of these roles (it resolves `gunship_t3` / `exp_land_2` but never builds from them; the Brick is not
  `siege_t3`, which the AI builds). Their shapes: `fa_*` (UEF) and `cy_fa_*` (Cybran). Tests: `FaUnitsRosterTests`
  (roles, builders, stat ratios to their kin).
  Duels (`Rts.Bench -- duel A B mass`, seed 1, margin for A; 2000 mass unless named): Broadsword vs UEF T2 flak
  -0.50, Wailer vs Cybran T2 flak -0.70 (AA counters them); Broadsword vs 8 T2 gunships +1.00, vs T2 tanks +1.00, Wailer
  vs Rhinos +1.00; Hoplite (rocket damage 70) vs UEF / Cybran T2 tanks -0.17 / -0.16, vs T1 tanks +0.18; Brick vs UEF T3
  assault bot -0.03, vs Loyalist +0.13; Megalith (cannons 650) at 24000 vs Monkeylord +0.12, vs Fatboy +0.51, vs 20
  Broadswords -0.99; 3 Continentals vs T1 interceptors -0.95.
- **Forged Alliance engineering stations and satellite**: UEF Kennel `uef_t2_engineering_station` (`eng_station_t2`,
  T2/T3 engineers) → upgrade `uef_t3_engineering_station` (`eng_station_t3`); Cybran Hive
  `cybran_t1_engineering_station` (`eng_station_t1`, commander and engineers) → `cybran_t2_…` (`eng_station_t2`) →
  `cybran_t3_…` (`eng_station_t3`), the higher tiers by upgrade only; UEF Novax Center `uef_x_novax_center`
  (`exp_satellite`, T3 engineer, block `Satellite`) and its satellite `uef_x_novax_satellite` (`orbital_satellite`,
  layer Orbital, built only by its center, `CargoSize` 0). Roles `EngStationT1..T3`, `ExpSatellite`,
  `OrbitalSatellite`, all optional (UEF has no T1 station, Cybran no satellite); the AI reads none of them. Blueprint
  blocks: `Data/UnitBlueprint.Station.cs` (`StationBlueprint { Radius }`, `SatelliteBlueprint { Unit }`,
  `SatelliteIndex` resolved by `BlueprintDb`, `IsStation`); behaviour in [economy.md](economy.md) "Engineering
  stations", [commander.md](commander.md) "Satellite center", [combat.md](combat.md) "Orbital layer". Shapes
  `fa_kennel`, `fa_kennel3`, `cy_fa_hive`, `cy_fa_hive2`, `cy_fa_hive3`, `fa_novax_center`, `fa_novax_satellite`.
  Tests: `FaStationsRosterTests` (roles, builders, upgrade chains, number ranges, ratios to their kin, no weapon
  targets Orbital).

  | Unit | Numbers | Kin | Ratio |
  |---|---|---|---|
  | Kennel T2 | BuildRate 40, radius 13, hp 1500, 360 M | UEF T2 engineer BR 12.5, 130 M; build range base 5 | BR 3.2×, radius 2.6×, M per BR 0.87× |
  | Kennel T3 | BR 80, radius 16, hp 3000, 900 M, upgrade 2500 T | Kennel T2 | BR 2.0×, radius 1.23× |
  | Hive T1 | BR 16, radius 11, hp 600, 150 M | Cybran T1 engineer BR 5 | BR 3.2×, radius 2.2× |
  | Hive T2 / T3 | BR 40 / 80, radius 13 / 16, hp 1400 / 2800, 360 / 900 M | Kennel T2 / T3 | same BR and mass |
  | Novax Center | 36000 M / 512000 E / 44800 T, hp 9000, BR 30 (FAF 3810 costs; FAF BR 300) | strategic missile launcher 16500 M / 412500 E / 25000 T, hp 4000 | M 2.2, E 1.24, T 1.8, hp 2.25 |
  | Satellite | hp 1000, 800 M / 16000 E / 3000 T, speed 6, altitude 38, beam 50 dps, range 12 | UEF T2 gunship 48 dps, range 14 | dps 1.04, range 0.86 |

The other parts of that section are in their areas: strategic missile subs in [strategic.md](strategic.md), the Cybran
carrier in [transport.md](transport.md), the Salem on land in [naval.md](naval.md), walls in [combat.md](combat.md),
models in [rendering.md](rendering.md).

## Reference sheet (`UnitBlueprint.SupComId`, `docs/balance/`)

Owner decision 2026-11-16: the FAF balance version 3810 is the baseline of every unit stat ([docs/balance/README.md](../balance/README.md)).
- Schema v2 (U1): `Data/UnitBlueprint.Mounts.cs` holds the weapon blocks `SalvoBlueprint`, `BeamBlueprint` and the
  weapon fields `RackReload`, `Muzzles`, `Mount`, `RequiresDeploy`, `DamageType` (combat.md "Weapon timing", "Deploy",
  "Armour and damage types"), the unit fields `Deploy` (`DeployBlueprint`), `ArmorType`, and descriptive fields no sim
  code reads yet: `VeteranMass` (mass killed per veteran level, for M5), `StrategicIcon` (FA icon name), `Sounds`
  (event → sound id, track I). `Data/ArmorTable.cs` = the `data/armor.json` table (`BlueprintDb.Armor`, loaded before
  `FinalizeDb`). `Data/UnitAbilities.cs`: `UnitAbilities.Derive(bp)` → `UnitBlueprint.Abilities` (HUD lines such as
  "Amphibious", "Radar", "Overcharge", one source field each, fixed order) and `BlueprintSchemaV2.Resolve` (end of
  `FinalizeDb`: armour / damage-type indices, salvo / beam / deploy checks, abilities). Every field defaults to the
  behaviour before U1; `BlueprintFieldUseTests.ReadElsewhere` lists the descriptive ones.
- `UnitBlueprint.SupComId` (JSON `"SupComId"`, `string?`): the SupCom unit id of the counterpart (e.g. `"uel0201"`),
  a row of `docs/balance/reference-faf3810.csv`; null = a unit of our own design. Data only: the sim, AI and client
  never read it. Enhancement variants (ids with `+`, built at load) share the base unit's id.
- `docs/balance/role-classes.csv` maps every faction role to a class (land_direct, air_ground, ...): a new role needs a
  row there (a role without one is in no class, so the band and dominance checks skip it).
- `tests/Rts.Sim.Tests/BalanceSheetTests.cs`: every blueprint has a `Description`; every `SupComId` is a row of the
  sheet of the blueprint's own faction, unique per faction (variants aside); every armed unit's cost efficiency mass / (HP × DPS)^0.5 lies within ×/÷1.35 of the FAF
  median of its (class, tech), and no unit is dominated in its class, except the rows of the README's "Exceptions"
  table (a stale row fails too); the drift from FAF is printed. Tools: [tools.md](tools.md) "Balance scripts".
