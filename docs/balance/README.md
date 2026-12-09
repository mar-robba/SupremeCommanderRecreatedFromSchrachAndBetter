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
so the list only shrinks.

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

## Mobile units at FAF 3810 (U4, 2026-12-03)
Every UEF and Cybran land, air and naval unit and every mobile experimental takes the FAF row of its `SupComId`
(cost, build time, health, speed, turn rate, vision / radar / sonar, air `MaxAirspeed` and energy costs, every combat
weapon with its damage, rate, range, salvo / rack reload, muzzles, beam and damage type) and its SupCom name in `Name`
(ids stay). `fidelity.py` over the 80 mobile units, median drift before → after: mass 16.0 → 0.0 %, health 20.0 → 0.0,
max range 12.0 → 0.0, DPS 40.5 → 0.0, speed 10.0 → 0.0 (within 2 %: mass 15 → 78, health 9 → 80, DPS 4 → 61 of 65
armed, speed 14 → 79); over all 180 units within 2 %: mass 109 → 173, energy 105 → 175, health 100 → 173. Where the
data cannot copy FAF:
- **`WeaponNumber`** (a design error of U2's `extract.py`, fixed here): the FAF database lists identical weapons once
  with a count (Summit 3 Gauss turrets, Fatboy 4, Prowler 2 cannons, ...); `extract.py` `copies()` now multiplies the
  `weapons` and `dps` columns (16 mobile rows changed, no structure has a count over 1), and it no longer drops the
  Novax satellite's `OrbitalDeathLaser` as a death weapon by its name.
- **Ship accelerations kept** (every Water / Sub unit and the Salem): FAF's (= the speed: full speed in 1 s) breaks our
  naval steering (the naval factory exit and the head-on channel passing); the sheet has no acceleration column. Speeds
  and turn rates follow FAF.
- **Cruise launchers of the strategic subs fire in any direction** (FiringTolerance 180, a vertical launch): FAF's
  tolerance 2 on a launcher that does not turn (TurretTurnRate 0) never fires here.
- **ACU economy kept**: the ACUs take FAF health, speed and weapons, but their `Economy` (18000 mass) stays: it is the
  wreck and kill value. (M5, decided) Kept for veterancy too: FAF's rule gives at most one level per kill, so the
  killers of an ACU gain one level either way (2000 or 18000); the ACU's own thresholds are FAF's `VeteranMass`.
- **Brick** sonar = FAF's water vision (an amphibious bot).
- **Bombs keep their range**: our bombers release on a run at the weapon range (E8), FAF's bomb range is a release
  window.
- **T1 subs torpedo only**: FAF's deck gun fires only surfaced, ours never surface (DPS 37.5 vs the sheet's 62.5 / 57.5).
- **Strategic subs**: the nuke as it was (the sheet's DPS counts the nuke); the Ace's aft cruise launcher dropped,
  Plan B + Nanite Torpedo kept.
- **Siren**: FAF has no cruise missile on it; our launcher = FAF's GroundGun "Nanodart Surface Launcher" (range 80).
- **T3 sonars stay structures** with FAF's intel numbers (FAF: mobile naval units).
- **Novax satellite**: FAF's beam (60 damage × 80 pulses every 20 s = 240 DPS, range 32), HP 100, 10000 mass, FAF
  acceleration 1; its BuildTime stays 3000 (FAF 30000 at the center's BuildRate 300; ours is 30: the same 100 s). The
  orbit (38 up) is in range of an air scout's vision, not of a land scout's 24 (3D vision: follow-up).
- **Scenarios follow these numbers**: `silo_assist_nuke` judges the tank at tick 650 (Striker BuildTime 300, was 280);
  `wall_siege` asks for artillery left, not all 8 Lobos (FAF Lobo DPS 12, was 25: the Auto Gun lives to about tick 550
  and kills the 5 Lobos that the 0.9 × range attack approach (27) leaves inside its 26).
- **Left to U5** (abilities): anti-torpedo, phalanx and zapper weapons, the Fatboy's torpedo (ours is a land unit),
  deploy flags, shields and stealth of mobile units beyond their FAF numbers.
- Weapons added for FAF's weapon sets carry no `TargetPriorities` (the defaults).

## Exceptions
Where our numbers do not follow FAF 3810, or FAF's own numbers are outside the band, and the checks know it (a
reason on every row).

| Unit | Check | Ours | FAF | Reason |
|---|---|---|---|---|
| `cybran_x_scathis` | band | mass/strength 57.98 (x16.31 of experimental T4 3.55) | 57.98 | FAF 3810 numbers (U4): a mobile artillery with a 4000 reach (like the Mavor), whose worth is its range, not HP x DPS |
| `uef_x_atlantis` | band | mass/strength 1.02 (x0.29 of experimental T4 3.55) | 1.02 | FAF 3810 numbers (U4): a submarine carrier, whose worth is the aircraft it launches, not its own weapons |
| `uef_t2_fighter_bomber` | band | mass/strength 0.59 (x0.56 of air_ground T2 1.06) | 0.59 | FAF 3810 numbers (U4): FAF's Janus is cheap for its HP x DPS; its napalm carpet is a damage over time that the sheet's DPS counts at full, and it carries no AA |
| `cybran_t1_mobile_aa` | band | mass/strength 0.48 (x0.72 of land_aa T1 0.67) | 0.48 | FAF 3810 numbers (U4): FAF's own Cybran T1 mobile AA is cheaper per strength than the UEF one (its AA flak is weak against ground, the sheet's DPS counts it) |
| `uef_x_mavor` | band | mass/strength 56.19 (x13.0 of experimental T4 4.32) | 56.19 | FAF numbers since U3: a strategic artillery structure in the experimental class, whose worth is its 4000 reach, not HP × DPS |
| `cybran_x_soul_ripper` | band | mass/strength 2.54 (x0.71 of experimental T4 3.55) | 2.54 | FAF 3810 numbers (U4): FAF's own Soul Ripper is below the experimental band |
| `cybran_x_monkeylord` | band | mass/strength 1.41 (x0.40 of experimental T4 3.55) | 1.41 | FAF 3810 numbers (U4): the continuous 4000 DPS beam makes FAF's Monkeylord the strongest experimental per mass |
| `uef_x_novax_satellite` | band | mass/strength 64.55 (x18.16 of experimental T4 3.55) | 64.55 | FAF 3810 numbers (U4): an orbital weapon (100 HP, untouchable), whose worth is not HP x DPS |
| `cybran_t3_strategic_missile_sub` | band | mass/strength 6.65 (x3.27 of naval_sub T3 2.03) | 2.19 | The sheet's DPS counts the nuke (stockpiled, ours: a silo weapon outside the DPS sum); cruise missiles and torpedo follow FAF (U4) |
| `uef_t3_strategic_missile_sub` | band | mass/strength 6.13 (x3.02 of naval_sub T3 2.03) | 1.87 | The sheet's DPS counts the nuke (stockpiled, ours: a silo weapon outside the DPS sum); the cruise missiles follow FAF (U4) |

Enhancement numbers outside the checks (no test reads these lines): (M7) UEF SCU `RadarJammer` = FAF 3810 (10 false
blips, JamRadius 26 / 26, 300 mass, 8000 energy, upkeep 100 E/s) except BuildTime 450 (FAF 2500 at the SCU's build
rate 56): scaled like our other SCU enhancements (e.g. HEO 600 vs FAF 3360), so it installs in a similar time.

Ability numbers outside the checks (U5, 2026-12-09): `Deploy.Time` 2 s on the Demolisher, Trebuchet and Scathis (FAF's
unpack time is an animation length, not a database number); the Galaxy's two Zappers (RoF 1 each) are one slotless
`MissileDefense` (RoF 2, `WeaponIndex` -1: `UnitStore.MaxWeapons` = 4 is full), so its interceptor flies at the default 60
instead of a beam; the Fatboy's air staging (no `RepairRate` in FAF's database) takes the air staging structure's 0.05 /
0.25; the Fatboy's torpedo is missing (a fifth weapon: `MaxWeapons`).
