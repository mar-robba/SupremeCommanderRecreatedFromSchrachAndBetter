# Balance sheet: our units against FAF 3810

Owner decision (2026-11-16): the numbers of the FAF balance version 3810 are the baseline for every unit stat, with
the short list of exceptions at the end of this page. Plan: [track U](../roadmap2/track-U-units.md) (U2 built this,
U3 / U4 move the numbers). Duels and matrices for the fights themselves: [AI_TUNING](../AI_TUNING.md) "Unit balance".

## Files
| File | What |
|---|---|
| `reference-faf3810.csv` | FAF numbers only, one row per UEF / Cybran unit (SC1 + FA + DL + FAF, 215 rows): SupCom id, name, faction, tech, kind, product, mass, energy, build time, health, regen, speed, max range, combat weapon count, total DPS, main weapon (name, damage, rate, shots per cycle, DPS), vision / radar / sonar / omni radius, shield HP and size (diameter), footprint and size. |
| `role-classes.csv` | Faction role → class (land_direct, air_ground, defense_aa, ...): the groups of the band and dominance checks. A new role needs a row. |
| `../../tools/balance/extract.py` | One-off: the FAF JSON → `reference-faf3810.csv`. |
| `../../tools/balance/m4_weapon_data.py` | One-off record (M4, 2026-11-29): the script that wrote the weapon rules at FAF 3810 values into the blueprints (`TargetPriorities` mapped to our categories, `DamageFalloff`, `DamageFriendly`, arcs, `HullAimed`, `DoT`, `FuelTime`); its comments name the FAF field of each value. Rerun only on a fresh copy of the blueprints. |
| `duels-m4.txt` | `duelmatrix uef cybran` share cells that moved by more than 0.10 with M4's weapon rules (58 of 216; before = `duels-before-m4.log`), all area weapons or the hull-aimed amphibious tank. |
| `../../tools/balance/fidelity.py` | Drift table: ours / FAF and the drift in % per unit, field, role or class; medians. |
| `../../tests/Rts.Sim.Tests/BalanceSheetTests.cs` | The checks below, in the sim test suite. |

Every blueprint names its counterpart in `"SupComId"` (e.g. `"uel0201"` for the Striker; `UnitBlueprint.SupComId`,
not read by the sim); a unit of our own design has none.

## Source
FAF unit database (`docs/research/EXTERNAL.md` row "FAF unit database"): `FAForever/spooky-db`,
`https://raw.githubusercontent.com/FAForever/spooky-db/master/app/data/index.fat.json`, `"version": 3810`, 503 units
(fetched 2026-11-17; the same file as the track U audit). Its successor `FAForever/etfreeman-db` parses newer FAF
versions: a new baseline = fetch it, rerun `extract.py`, rename the CSV, update the tests.

DPS is an estimate with the same rules for every unit (`extract.py` `dps()`): damage per shot (× DoT pulses, + initial
damage; nukes: both rings) × shots per cycle (muzzle salvo × racks firing together; beam pulses) / cycle (1 / rate of
fire on the 0.1 s tick + rack salvo charge and reload; continuous beams: one pulse per 0.1 s + collision delay). Death,
teleport, anti-missile, dummy, Overcharge and enhancement weapons are left out. Ours: Σ Damage × DoT Pulses (M4: our `Damage` is
per pulse) × ProjectilesPerShot × RateOfFire over the weapons with damage. FAF salvos, racks and beams make the DPS column the roughest one.

## Commands
- `python3 -I tools/balance/fidelity.py` — every unit (mass, health, max range, DPS, speed: ours / FAF and drift %),
  then per field the median absolute drift, the count within 2 % and over 50 %, and the median drift per class.
  `--unit TEXT` (id part or SupCom id), `--role ROLE|CLASS`, `--field F [--top N]` (one field, largest drift first),
  `--csv` (long table: unit, field, ours, FAF, ratio, pct).
- `python3 -I tools/balance/extract.py <index.fat.json>` — rebuild the CSV. Download the JSON with `curl` into its own
  empty directory (e.g. `.claude/faf/`, ignored by git); it is untrusted data, read only by `python3 -I`.
- `dotnet test tests/Rts.Sim.Tests --filter BalanceSheetTests` — the checks; the drift warnings are in the test output
  (`--logger "console;verbosity=detailed"`).

## Checks (`BalanceSheetTests`)
1. Every `SupComId` is a row of the reference, of the same faction, used once per faction; every blueprint has a
   Description.
2. **Cost band.** A unit's fighting strength is its Lanchester square-law strength value α = (HP × DPS)^½ (Game AI
   Pro 3 ch. 25 "Combat Outcome Prediction", sections 25.3-25.4.1: the square law for ranged fire, strength values chosen
   from unit attributes; `docs/research/INDEX.md` row "Unit stats, roles, balance"). Cost efficiency = mass / α. Within
   a class and tech (armed classes of `role-classes.csv` only), the centre is the median efficiency of the FAF
   counterparts; a unit fails when its efficiency is above 1.35 × or below 1 / 1.35 × the centre (track U section 3:
   ±35 %).
3. **Dominated unit.** Within a faction, class and motion layer (structures together), a unit fails when another one
   costs no more mass and has no less HP, DPS, max range and speed, and is better in one of them.
4. Drift from FAF over 50 % on mass, health or max range is printed as a warning, never a failure (fidelity.py has
   the whole table).
A failure that is a known outlier is a row of "Exceptions"; a listed row that no longer fails makes the test red too,
so the list only shrinks (U3 / U4).

## Structures at FAF 3810 (U3, 2026-11-30)
Every UEF and Cybran structure takes the FAF row of its `SupComId` (cost, build time, health, vision, ranges, DPS
through the weapon fields, shield dome health / size / regen / upkeep, radar / sonar / omni radii and upkeep, stealth
fields, storages, fabricator upkeep and output, factory build rates, upgrade steps = the next tier's cost) and its
SupCom name in `Name` (ids stay). `fidelity.py` medians over all 180 units, before → after: mass 22.2 → 0.0 %, energy
33.0 → 0.0, build time 25.0 → 0.0, health 26.5 → 0.0, max range 12.0 → 7.7, DPS 45.5 → 35.0, vision 12.5 → 0.0,
radar 9.1 → 6.2, omni 33.9 → 21.4, shield HP 38.8 → 0.0 (the rest is mobile units: U4); every structure class has a median
drift of 0 % on mass and health. Where the data cannot copy FAF:
- **Ballistic muzzle velocity × √2**: our gravity is 9.8, SupCom's 4.9, so the Duke / Disruptor (70 → 106) and the
  Mavor (125 → 226) fire at FAF velocity × √2, else the FAF ranges are out of ballistic reach.
- **Stockpiled weapons**: the DPS column of nuke silos and TMLs is not comparable (ours = damage × our `RateOfFire`,
  FAF's = its fire cycle; both are bounded by the silo's missile build time). Damage, reach and missile costs follow FAF.
- **T3 sonars** are mobile naval units in FAF (UEF with a torpedo and a jammer); here they stay structures with the
  FAF intel numbers (U4 decides).
- **Upgrade rates of radar and mass extractors** are code (`SelfRate` = 10 × tech, economy.md) against FAF's
  BuildRate 13 / 20: those upgrades take about 30 % longer. Factories upgrade with their own FAF `BuildRate`.
- **Novax Center** BuildRate 30 (FAF 300): its satellite builds 10 × slower than in FAF (U4, with the satellite).
- Not added: FAF's UEF T2 → T3 shield upgrade (an `UpgradesTo` chain). The nuke missile costs 12000 M / 1.5M E (about
  3 × the old price): the skirmish AI may build fewer nukes (track A).
- **Scenarios and coverage follow these numbers**: `eco_priority` has 10 pgens (the UEF T2 shield's upkeep is 200,
  was 150), `silo_assist_nuke` waits for the 300 s missile (assisted about 250 s), `wall_siege` sends 8 Lobos and 12
  Strikers against the Auto Gun (167 DPS, was 42). `order:Guard:finished` is a scenario key (a Guard ends only when
  the guarded unit is gone: on main it fired once in the whole AI matrix, after U3 never; `silo_assist_nuke` fires it).

## Exceptions
Where our numbers do not follow FAF 3810 and the checks know it. "U3 / U4 will fix" = an outlier of today's data
(first run, 2026-11-17), to be moved to the FAF numbers; any other reason = a choice we keep.

| Unit | Check | Ours | FAF | Reason |
|---|---|---|---|---|
| `cybran_t1_mobile_aa` | band | mass/strength 0.44 (x0.66 of land_aa T1 0.67) | 0.48 | U3 / U4 will fix |
| `cybran_t2_amphibious_tank` | band | mass/strength 0.61 (x0.59 of land_direct T2 1.03) | 0.90 | U3 / U4 will fix |
| `cybran_t2_cruiser` | band | mass/strength 2.45 (x1.60 of naval_surface T2 1.53) | 1.34 | U3 / U4 will fix |
| `cybran_t2_heavy_tank` | band | mass/strength 0.74 (x0.72 of land_direct T2 1.03) | 1.03 | U3 / U4 will fix |
| `cybran_t2_mobile_flak` | band | mass/strength 0.65 (x1.56 of land_aa T2 0.42) | 0.41 | U3 / U4 will fix |
| `cybran_t2_mobile_missile` | band | mass/strength 1.55 (x1.84 of land_indirect T2 0.84) | 0.87 | U3 / U4 will fix |
| `cybran_t3_air_superiority` | band | mass/strength 0.79 (x1.87 of air_fighter T3 0.42) | 0.43 | U3 / U4 will fix |
| `cybran_t3_battleship` | band | mass/strength 2.26 (x0.64 of naval_surface T3 3.53) | 2.39 | U3 / U4 will fix |
| `cybran_t3_mobile_artillery` | band | mass/strength 2.28 (x0.72 of land_indirect T3 3.17) | 3.35 | U3 / U4 will fix |
| `cybran_t3_strategic_bomber` | band | mass/strength 0.84 (x0.65 of air_ground T3 1.30) | 1.54 | U3 / U4 will fix |
| `cybran_x_scathis` | band | mass/strength 15.08 (x3.49 of experimental T4 4.32) | 57.98 | U3 / U4 will fix |
| `uef_t1_mobile_aa` | band | mass/strength 0.44 (x0.66 of land_aa T1 0.67) | 0.87 | U3 / U4 will fix |
| `uef_t2_amphibious_tank` | band | mass/strength 0.72 (x0.70 of land_direct T2 1.03) | 1.12 | U3 / U4 will fix |
| `uef_t2_cruiser` | band | mass/strength 2.47 (x1.61 of naval_surface T2 1.53) | 1.55 | U3 / U4 will fix |
| `uef_t2_fighter_bomber` | band | mass/strength 0.67 (x0.63 of air_ground T2 1.06) | 0.68 | U3 / U4 will fix |
| `uef_t2_heavy_tank` | band | mass/strength 0.72 (x0.70 of land_direct T2 1.03) | 0.99 | U3 / U4 will fix |
| `uef_t2_mobile_flak` | band | mass/strength 0.68 (x1.64 of land_aa T2 0.42) | 0.42 | U3 / U4 will fix |
| `uef_t2_mobile_missile` | band | mass/strength 1.48 (x1.76 of land_indirect T2 0.84) | 0.81 | U3 / U4 will fix |
| `uef_t3_air_superiority` | band | mass/strength 0.78 (x1.85 of air_fighter T3 0.42) | 0.42 | U3 / U4 will fix |
| `uef_t3_battleship` | band | mass/strength 2.36 (x0.67 of naval_surface T3 3.53) | 3.53 | U3 / U4 will fix |
| `uef_t3_strategic_bomber` | band | mass/strength 0.83 (x0.64 of air_ground T3 1.30) | 1.37 | U3 / U4 will fix |
| `uef_x_atlantis` | band | mass/strength 6.55 (x1.52 of experimental T4 4.32) | 1.96 | U3 / U4 will fix |
| `uef_x_fatboy` | band | mass/strength 9.08 (x2.10 of experimental T4 4.32) | 6.95 | U3 / U4 will fix |
| `uef_x_mavor` | band | mass/strength 56.19 (x13.0 of experimental T4 4.32) | 56.19 | FAF numbers since U3: a strategic artillery structure in the experimental class, whose worth is its 4000 reach, not HP × DPS |

Enhancement numbers outside the checks (no test reads these lines): (M7) UEF SCU `RadarJammer` = FAF 3810 (10 false
blips, JamRadius 26 / 26, 300 mass, 8000 energy, upkeep 100 E/s) except BuildTime 450 (FAF 2500 at the SCU's build
rate 56): scaled like our other SCU enhancements (e.g. HEO 600 vs FAF 3360), so it installs in a similar time.
