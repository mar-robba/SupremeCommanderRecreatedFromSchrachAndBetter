# Roadmap 2 — track U: unit roster and data fidelity
> Part of [Roadmap 2](../ROADMAP2.md), the map of the plan: goal, the order of the modules in waves 13-22, who owns
> the points where two tracks meet, the decisions and the owner's questions. This file is the audit of the track and
> the specification of its modules: briefs are written from it. Where the two disagree on order or ownership,
> ROADMAP2 holds. Lines marked **Plan:** were added when the plan was assembled (2026-11-16).

Audit of main on 2026-11-16 by agent rm2-units-3a8d-u1.

Method: a Python script read all 173 `data/blueprints/units/*.json` and both faction files, mapped every blueprint to
its Supreme Commander id, and compared it with the FAF unit database (`FAForever/spooky-db` `index.fat.json`, FAF
balance version 3810, 503 units: the "FAF unit database" row of `docs/research/EXTERNAL.md`). That file was fetched to
the scratchpad only, not into the repo. Below, "FAF" = those numbers; vanilla FA values differ from them in places (verify).

## 1. Where the project is (evidence)
- 173 blueprints on main, UEF and Cybran (`data/blueprints/units`, `docs/architecture/factions.md`); the 12b-2 branch
  adds 7 more (`uef_t2/t3_engineering_station`, `cybran_t1/t2/t3_engineering_station`, `uef_x_novax_center`,
  `uef_x_novax_satellite`; `git diff --stat main...worktree-agent-a9d5b63dcbcb4db8a -- data/`). Counted as done.
- **SC1 roster: complete except the two T2 torpedo launchers** (UEB2205 Tsunami, URB2205 Nanite Torpedo Array).
  The `torpedo_t2` role is defined but no faction fills it (code: faction files). Every other SC1 UEF and Cybran unit maps 1:1.
- **FA + downloadable (DL) units for these two factions: 11 of 26 on main + 4 on the branch** (**Plan:** by the names
  listed, 9 kinds on main and 3 on the branch are present and 13 are missing: section 2a)**.** Present: Broadsword,
  Continental, Percival, Ravager, Janus, Hoplite, Wailer, Brick, Megalith, Kennel (branch), Hive (branch), Novax (branch).
  Missing: listed in section 2 (code: id mapping).
- Schema (`src/Rts.Sim/Data/UnitBlueprint*.cs`): one flat `WeaponBlueprint[]` (range, damage, AoE, rate, projectiles
  per shot, muzzle velocity, ballistic, spread, target layers, turret turn rate, firing tolerance, energy per shot, EMP
  stun, fires submerged, Overcharge), unit-level `Shield`, `Silo`, `MissileDefense`, `Cargo`, `Experimental`
  (crush, death blast), `Teleport`, `Enhancements` (3 slots, weapon modifiers, added weapons, shield, silo, stealth,
  cloak, build lists), `Intel` (vision, radar, sonar, omni, radar / sonar stealth, cloak, stealth field), `Visual`
  (shape, size, icon). The data uses 28 unit keys and 21 weapon keys (code: key census).
- **Economy numbers are SupCom's exactly**: T1/T2/T3 mex (36/900/4600 mass, +2/+6/+18 mass/s), T1/T2/T3 pgen
  (75/1200/3240, +20/+500/+2500), hydro (+100), T2/T3 mass fab (+1 for 150 E, +12 for 3500 E), ACU (+1 mass, +20 E,
  storage 650/4000, build rate 10), T1/T2 engineers (52/130 mass, build rate 5/12.5), factory build rates 20/40/90.
- **Combat and strategic numbers are mostly invented or compressed** (section 2, table "Stat fidelity"): over 173 units
  the median absolute drift from FAF is 22 % on mass cost (44 units within 2 %, 31 over 50 %), 26 % on health
  (13 within 2 %, 48 over 50 %), 18 % on max weapon range (18 of 92 within 2 %, 25 over 50 %). Cybran units are copies of the UEF unit of the same role
  ("Balance mirrors the UEF unit of the same role", factions.md "Cybran faction"), not Cybran's own SupCom stats.
- Tests check roles, builders and reachability only (`FactionTests`, `CybranRosterTests`, `MissingUnitsRosterTests`,
  `FaUnitsRosterTests`); no test checks a stat, a cost band or a dominated unit (code: `tests/Rts.Sim.Tests`). Balance
  evidence is duels by hand (factions.md "Forged Alliance units", AI_TUNING "Unit balance").

## 2. Gaps against Supreme Commander / Forged Alliance

### 2a. Roster (tier by tier; present / missing / simplified)
| Layer | UEF missing | Cybran missing | Source |
|---|---|---|---|
| Land T2 | Mongoose gatling bot (DEL0204); Sparky field engineer (XEL0209) | Fire Beetle mobile bomb (XRL0302) | DL / FA |
| Land T3 | Spearhead mobile missile platform (XEL0306); Cougar mobile AA (DELK002) | Bouncer mobile AA (DRLK001) | FA / DL, T3 MAA added late (FAF, verify) |
| Air T1-T2 | — | Jester light gunship (XRA0105); Corsair fighter-bomber (DRA0202) | FA / DL |
| Naval T2 | Cooper torpedo boat (XES0102); Bulwark shield boat (XES0205) | Barracuda sub killer (XRS0204); Mermaid counter-intel boat (XRS0205) | FA |
| Naval T3 | Neptune battlecruiser (XES0307) | — | FA |
| Structures | Tsunami T2 torpedo launcher (UEB2205) | Nanite Torpedo Array T2 (URB2205); HARMS T3 torpedo ambush (XRB2308); Soothsayer T3 perimeter monitor (XRB3301) | SC1 / FA |
| Experimental | — | Megalith crab eggs (engineer, Brick, flak, artillery: XRL0002-5) | FA |
| Factories | FAF support factories (ZEB95xx / 96xx) | same (ZRB95xx / 96xx) | FAF |

Not in SC1, FA or FAF for these factions (checked in the FAF database, so no gap): T3 torpedo bombers (Aeon only),
T3 air staging, a T3 sub hunter, Cybran T3 point defence, T1 artillery installations. T3 mass fabricators and T3 sonar
are SC1 units we already have. The Hive is `TECH2` in FAF (XRB0104/0204/0304, all built by T2 engineers, verify);
12b-2 names the first one `cybran_t1_engineering_station`.

### 2b. Gap rows
| # | Gap | Source | What exists now (evidence) | Module | Prio |
|---|---|---|---|---|---|
| 1 | Health, cost and range of combat, strategic and experimental units drift from SupCom: medians 22-26 %. Examples: Rhino 880 HP vs 1900; Monkeylord 20 000 vs 45 000; Megalith 24 000 vs 110 000; Soul Ripper 24 000 vs 75 000; Duke 6 000 mass vs 72 000, range 400 vs 825; Mavor 60 000 mass vs 224 775; nuke launcher 5 000 / 80 000 E vs 16 500 / 412 500 | SC1/FAF | blueprint data vs FAF 3810 (code) | U3, U4 | 1 |
| 2 | Air energy costs are 1/4 to 1/7 of SupCom's (Wasp 7 000 E vs 51 200; Ambassador 42 000 vs 180 000; Gemini 6 800 vs 51 200), so air does not tax power as it does in SupCom | SC1/FAF | data (code) | U4 | 1 |
| 3 | Cybran stats are mirrored UEF stats, not Cybran's (Cybran T1 PD and T2 PD, Rhino, Wagner, Salem) | SC1 | factions.md line 69 (docs) + data (code) | U3, U4 | 2 |
| 4 | Wrong names: UEF air scout "Air Scout" (SupCom: Hummingbird), Cybran air scout "Hummingbird" (Flying Eyes), UEF T2 MML "Brimstone" (Flapjack), UEF torpedo bomber "Stingray" (Stork); structures lack their SupCom names (DM1, Triad is fine, Aloha, Buzzkill, Duke, Klink Hammer...) | SC1 | names census (code) | U4 | 2 |
| 5 | Titan has no personal shield (FAF: 700 HP, radius 2.5) | SC1 | `uef_t3_assault_bot` has no `Shield` (code) | U5 | 1 |
| 6 | Loyalist has 1 weapon of 3: no EMP pulse, no tactical missile deflection | SC1/FA | data (code) | U5 | 1 |
| 7 | Ships lack their secondary systems: no TMD on UEF cruiser / both battleships, no AA on both destroyers, no missile deflection on Cybran cruiser / carrier, the Siren cannot stage aircraft | SC1 | data: weapon lists (code) | U5 | 1 |
| 8 | Cybran stealth identity thin: Mole has no cloak; Gemini, Revenant, Spook, Soul Ripper have no personal radar stealth (only the Wailer has it); Monkeylord has no stealth field and no torpedo | SC1 | Intel fields (code) | U5 | 1 |
| 9 | EMP weapons missing beyond the Medusa: Dragon Fly transport, Loyalist, Cybran SCU EMP (ours "EMP Array", verify effect), Cybran nuke EMP | SC1 | one weapon with `StunDuration` (code) | U5 | 2 |
| 10 | Strategic bombers lack their AA gun; Fatboy lacks torpedoes and air staging; Wagner lacks its rocket (2 weapons of 3) | SC1 | data (code) | U5 | 2 |
| 11 | No deploy / siege mode (Demolisher, Trebuchet, Scathis "Deploys": fire only when set up) | SC1 | no deploy field (code) | U1, U5 | 2 |
| 12 | Jamming units (UEF frigate, Broadsword, Ambassador, Blackbird, T3 sonar, SCU Radar Jammer) | SC1 | needs track M: M7 jamming (code: no "Jamm") | U5 (data after M7) | 2 |
| 13 | Weapon schema has no salvos (muzzle salvo size / delay, rack reload), no beam duration / tick, no muzzle positions or bones: DPS and look of multi-barrel guns are flattened into one number | SC1 | `WeaponBlueprint` (code) | U1 | 2 |
| 14 | No armour / damage-type table (SupCom `ArmorType`: Normal, Commander, Experimental, Structure; FAF uses it for Overcharge, EMP, nukes vs ACUs) | SC1/FAF | Overcharge has its own multipliers only (code) | U1 | 3 |
| 15 | No per-unit ability list, strategic icon class or sound hooks in the data; `Description` is free text | SC1 | `UnitBlueprint` (code) | U1 | 2 |
| 16 | Mobile units are circles: long ships and big experimentals are far too small for collision (radius 3 for Atlantis vs SupCom 2.5 × 18; Megalith 3 vs 4.6 × 7.3; Soul Ripper 3 vs 6 × 8; Fatboy 3 vs 5.5 × 8; Cybran carrier 2.6 vs 3.3 × 15.5) | SC1 | `Radius` (code) | U10 | 2 |
| 17 | SC1 T2 torpedo launchers (both factions) | SC1 | `torpedo_t2` role empty (code) | U6 | 2 |
| 18 | FA naval: Cooper, Bulwark shield boat, Neptune, Barracuda, Mermaid, HARMS | FA | absent (code) | U6 | 2 |
| 19 | FA / DL land and air: Mongoose, Sparky, Spearhead, Jester, Corsair, Fire Beetle, Soothsayer | FA | absent (code) | U7 | 2 |
| 20 | Megalith cannot lay crab eggs | FA | `cybran_x_megalith` has no `Builds` (code) | U7 | 3 |
| 21 | T3 mobile AA (Cougar, Bouncer) | FAF (verify) | absent (code) | U8 | 3 |
| 22 | FAF support factories (cheap T2/T3 factories that need an HQ of the tier) | FAF | absent (code); the HQ rule needs track M | U8 | 3 |
| 23 | ACU / SCU enhancements: UEF ACU C-D1 engineering drone, "Billy" advanced TML, Nano-Repair; UEF SCU C-D3 drone, Radar Jammer, Enhanced Sensors, Heavy Plasma Refractor (ours "High Explosive Ordnance"); Cybran ACU Nano-Repair; Cybran SCU Nanite Missile System (AA) | SC1/FA/FAF | enhancement lists (code) | U9 | 2 |
| 24 | Veterancy thresholds are global, not per unit (SupCom `Veteran.Level1..5` per blueprint; FAF: mass-based) | SC1/FAF | needs track M: M5 | M5 (U1 adds the field) | 2 |
| 25 | No balance test: drift and dominated units appear unseen at every merge | — | roster tests only (code) | U2 | 1 |

### 2c. Stat fidelity sample (ours / FAF 3810; mass, health, max range)
| Unit | Mass | Health | Range | Verdict |
|---|---|---|---|---|
| T1 mex, T1/T2/T3 pgen, hydro, T1/T2 engineer | equal | ±20 % | — | SupCom |
| Striker (UEF T1 tank) | 56 / 56 | 305 / 300 | 18 / 18 | SupCom (speed 3.0 / 3.4) |
| Mantis (Cybran T1) | 52 / 56 | 275 / 270 | 18 / 18 | close |
| Mech Marine / Hunter | 28 / 30, 26 / 35 | 150 / 60, 120 / 90 | 15 / 14 | invented HP |
| Archer / Sky Slammer (T1 MAA) | 28 / 55 | 200 / 310, 200 / 260 | 30 / 32 | half cost |
| Pillar (UEF T2 tank) | 198 / 198 | 1 250 / 1 500 | 22 / 22 | close |
| Rhino (Cybran T2 tank) | 170 / 290 | 880 / 1 900 | 23 / 24 | mirror, far off |
| Riptide / Wagner | 160 / 320, 165 / 297 | 1 100 / 1 800, 1 150 / 1 200 | 20 / 18, 26 / 32 | half cost |
| Titan / Loyalist | 420 / 480, 400 / 480 | 2 800 / 2 400, 2 550 / 3 000 | 24 / 24 | close; abilities missing |
| Percival / Brick | 960 / 1 280, 600 / 1 280 | 6 500 / 7 200, 5 100 / 7 500 | 30 / 34, 28 / 34 | compressed |
| Demolisher / Trebuchet | 700 / 800, 650 / 800 | 950 / 950, 1 000 / 850 | 80 / 90 | close |
| T1 PD (UEF) | 180 / 250 | 1 300 / 1 300 | 26 / 26 | cheap |
| Triad (UEF T2 PD) | 520 / 540 | 3 600 / 2 250 | 44 / 50 | HP invented |
| Ravager (UEF T3 PD) | 2 200 / 2 000 | 7 500 / 6 500 | 52 / 70 | short range |
| Duke (UEF T3 artillery) | 6 000 / 72 000 | 9 000 / 15 000 | 400 / 825 | 1/12 cost, 1/2 range |
| Mavor | 60 000 / 224 775 | 12 000 / 8 000 | 1 500 / 4 000 | compressed |
| Nuke launcher / anti-nuke | 5 000 / 16 500, 2 800 / 7 500 | 6 000 / 4 000 | — | 1/3 cost |
| Wasp / Gemini (T3 ASF) | 350 / 450, 340 / 450 | 2 000 / 2 300 | 30 / 30 | energy 1/7 |
| Ambassador (strat bomber) | 1 050 / 1 750 | 4 000 / 4 000 | — | energy 1/4 |
| Thunderhead (UEF frigate) | 260 / 280 | 1 850 / 2 120 | 32 / 48 | short range |
| Valiant / Salem destroyer | 2 000 / 2 250, 1 800 / 2 250 | 7 200 / 8 000, 6 200 / 6 500 | 45 / 60, 42 / 85 | short range |
| Governor (UEF cruiser) | 1 800 / 2 000 | 4 200 / 2 500 | 70 / 150 | missiles at half range |
| Summit / Galaxy battleship | 9 000 / 10 000, 8 500 / 8 000 | 36 000 / 51 000, 33 000 / 44 500 | 110 / 150, 100 / 128 | compressed |
| T3 land factory | 3 300 / 5 220 | 8 800 / 11 000 | — | cheap |
| Cybran ED2 → ED5 upgrade steps | 130 → 600 / 460 → 4 260 | — | — | flattened chain |
| Fatboy / Atlantis | 28 000 / 28 000, 12 000 / 12 000 | 12 500 / 12 500, 26 000 / 40 000 | 70 / 100, 48 / 100 | Fatboy SupCom |
| Monkeylord / Megalith / Soul Ripper | 20 000 / 20 000, 24 000 / 37 500, 24 000 / 29 000 | 20 000 / 45 000, 24 000 / 110 000, 24 000 / 75 000 | 34 / 64, 60 / 64, 30 / 60 | HP 1/2 to 1/4.6 |

Verdict: the economy is SupCom; T1 land is close (±10 % except the light bots and MAA); T2+, naval, strategic and
experimentals are invented, often compressed by 1/2 on range and 1/2-1/12 on cost. DPS could not be compared with
confidence (FAF weapons use salvos, racks, beams and DoT that our schema lacks: a rough FAF DPS estimate gives a
median drift of 46 %). **A systematic fidelity pass is worth two modules (U3, U4)**, run with a reference sheet and a
drift tool (U2) and checked by `Rts.Bench -- duelmatrix uef cybran` before and after (AI_TUNING "Unit balance").
Ranges up to 825 (Duke) fit our 1024 maps; Mavor and Scathis (FAF 4000) cover any map we have at 1500.

### 2d. Scale, identity, role holes
- Scale: ACU (radius 1.2) vs Striker (0.6) is SupCom's ratio (1.2 vs 0.7). Long hulls and experimentals are not
  (row 16); the battleship / frigate length ratio is 2.7 in SupCom (13.5 / 5.1), and a circle cannot show it.
- UEF identity (armour, shields, artillery): armour holds (UEF mirrors carry +5-10 % HP); shields are thin: no Titan
  shield, no shield boat; artillery is fine but compressed (Duke range 400).
- Cybran identity (stealth, speed, lasers, EMP, amphibious): amphibious holds (Wagner, Brick, Megalith, Monkeylord,
  walking Salem); stealth and EMP are thin (rows 8, 9).
- Role holes: Cybran has no T2 fighter-bomber (Corsair) and no T1 gunship (Jester); UEF has no T2 torpedo boat
  (Cooper) or T3 missile platform (Spearhead); neither has a T2 torpedo launcher or a T3 mobile AA. All of them are
  filled by FA / DL / FAF units (U6-U8), so no invented unit is needed.

## 3. Where we can do better than Supreme Commander
- **FAF numbers, not vanilla** (keep). Vanilla FA had known broken units (patched for 15 years by FAF). Baseline =
  FAF 3810 for every stat; a short exceptions table (e.g. map-size caps) lives in `docs/balance/`. U3, U4.
- **Balance sheet checked by tests** (keep, sharpened). SupCom's balance drifted patch by patch with no automatic
  guard. Ours: `BalanceSheetTests` read the blueprints at test time: (a) cost-efficiency bands per role and tier
  (mass per (HP × DPS)^½, bands from the FAF reference, ±35 %); (b) no dominated unit: same role and layer, costs ≥
  another unit and every one of HP, DPS, range, speed ≤ it → red; (c) every blueprint has a `SupComId` or
  `"Original": false`, a Description and an icon; (d) the drift against the reference above a threshold is listed
  (warning, not red) so a merge shows what moved. Cheap: pure data, headless. U2.
- **Unit data that describes itself** (keep, changed): SupCom keeps a hand-written `Abilities` list that went out of
  date in places (verify). Ours: abilities are **derived at load** from the fields (Amphibious, Personal Shield, Torpedo
  Defense, Stealth, Cloak, Deploys, Transport class, Carrier, EMP, Manual Launch...) plus an optional hand-written
  tagline; tooltips (track I), the in-game unit database, the sandbox catalog and the AI read the same list. U1.
- **Fidelity tool** (own): `tools/balance/fidelity.py` (Python, like `tools/arch/arch.py`) prints the drift table of
  section 2c for any unit or role. SupCom has nothing like it; FAF uses web databases by hand. U2.
- **Support factories** (keep FAF's rule): vanilla's T2/T3 factory upgrades tax every extra factory; FAF's HQ +
  support factories fix that and are what today's SupCom players expect. U8 (rule: needs track M).
- **Megalith eggs and Fire Beetle** (keep, but as data on existing mechanics): eggs = structures with `UpgradesTo` a
  mobile unit (hatch = blueprint swap: same handle, as upgrades already do), Fire Beetle = a unit whose death weapon is
  its weapon plus a detonate order (needs track M: detonate order, M3 death weapons). U7.
- **New units of our own for role holes**: reject. FA / DL / FAF fill every hole (2d) and keep the faction identity.

## 4. Modules

### U1 Blueprint schema v2: weapon mounts, deploy, armour, abilities (M, prio 2)
- Goal: a blueprint can say everything a SupCom unit does in a fight and in the HUD, so the fidelity passes can copy
  SupCom numbers instead of flattening them.
- Must-haves:
  - Weapon: `Salvo {Count, Delay}` (muzzle salvo), `RackReload`, `Beam {Duration, TickInterval}` (pulse and continuous
    beams), `Muzzles` (model-space offsets, several barrels fire in turn), `Mount` (part name for track V's hierarchy),
    `RequiresDeploy` (fires only when deployed).
  - Unit: `Deploy {Time}` (Demolisher, Trebuchet, Scathis set up and pack; move order packs first) with a deploy state in
    the unit store and the snapshot; `ArmorType` + a data table `data/armor.json` (damage type × armour → multiplier;
    SupCom Normal / Commander / Experimental / Structure; Overcharge's own multipliers move there); `VeteranMass`
    or per-unit thresholds field for M5; `StrategicIcon` class; `SupComId`; `Sounds` hook names (track I audio).
  - `UnitAbilities.Derive(bp)` at load → `string[] Abilities` (immutable, any thread), test per ability source.
  - Every new field defaults to today's behaviour: golden hash unchanged with the data unchanged.
- Owns: `Data/UnitBlueprint*.cs` (new partial `UnitBlueprint.Mounts.cs`), `Data/UnitAbilities.cs`, `Combat/WeaponSystem.cs`
  (salvo / beam / deploy timing); shared: `Components.cs` (deploy state), `SimSnapshot.cs` (deploy flag): additive.
- Depends on: track M: M4 (same weapon fields; land after it).
- Research: INDEX "Weapons, aiming, projectiles, damage" (`weapondefs.md`: `burst`, `burstrate`, `beamtime`,
  `damage` per armour class); INDEX "Unit stats, roles, balance" (`game/unitbasedefs/`); FAF blueprints (EXTERNAL).
- Checks: unit tests (salvo of 3 at 0.1 s fires 3 hits; beam ticks; deployed-only weapon silent while moving; armour
  multiplier); `SimulationIsDeterministicAcrossThreadCounts`; save round-trip with deploy state; bench 2000/side ±5 %.
- Risks: weapon timing is a parallel hot path (per-weapon state in the unit slot only); save format (new state fields,
  `SaveCoverageTests`); conflicts with M4 in `UnitBlueprint.cs` / `WeaponSystem.cs`: run after it, not beside it.
- **Plan:** `Mount` and `Muzzles` use the part names V5 fixes one wave earlier; the veterancy field is read by M5
  (wave 17); `Beam` weapons raise V6's `EffectKind.Beam`.

### U2 Reference sheet, fidelity tool, balance tests (S, prio 1)
- Goal: every merge shows how far each unit is from SupCom and fails on a broken cost band or a dominated unit.
- Must-haves: `tools/balance/extract.py` (one-off: FAF database JSON → `docs/balance/reference-faf3810.csv`, numbers
  only: cost, build time, HP, speed, ranges, per-weapon damage / rate / salvo, intel radii, shield HP / size, size);
  `SupComId` in every blueprint that has one; `tools/balance/fidelity.py` (drift table per unit / role / field);
  `BalanceSheetTests` (bands, dominated units, ids, descriptions; drift as a printed warning); a `docs/balance/README.md`
  section "Exceptions" (where we choose not to follow FAF, with the reason); AI_TUNING "Unit balance" points to it.
- Owns: `tools/balance/`, `docs/balance/`, `tests/Rts.Sim.Tests/BalanceSheetTests.cs`, a `SupComId` line per blueprint.
- Depends on: nothing (the `SupComId` field is a one-line addition if U1 is not merged yet).
- Research: INDEX "Unit stats, roles, balance" (`GAP3-25` p3-6, Lanchester strength values for the band formula).
- Checks: the tool reproduces section 2c; the tests are green on main with today's data plus listed exceptions (first
  run documents the current outliers as known, U3 / U4 shrink the list); `arch.py check`.
- Risks: none for the sim (no sim code). Owner question 2 (storing FAF numbers).

### U3 Fidelity pass A: structures, economy edges, strategic (M, prio 1)
- Goal: every UEF and Cybran structure has its FAF numbers: costs, build time, HP, ranges, shield dome HP and size,
  intel radii, upkeep, upgrade-step costs; strategic weapons cost and reach what they do in SupCom.
- Must-haves: PD / AA / torpedo / TMD / TML / artillery / nuke / anti-nuke / shields / stealth / radar / sonar / omni /
  storage / factories T2-T3 / gateway / air staging (FAF T1, verify) for both factions; Cybran ED1→ED5 step costs and
  dome sizes (FAF 18 → 40 radius); Cybran structures their own numbers, not UEF mirrors; SupCom names (DM1, Aloha,
  Buzzkill, Duke, Klink Hammer, Stonager, Nuke Eliminator...); the exceptions table filled; duel and AI-match report.
- Owns: `data/blueprints/units/*` (structures), `docs/balance/`.
- Depends on: U2. Track A: the AI must be re-run on the new economy (nukes 3× dearer change its timing).
- Research: INDEX "Unit stats, roles, balance"; the reference sheet.
- Checks: `BalanceSheetTests` drift list shrinks to the exceptions; `duelmatrix uef cybran` before / after (PD vs T1/T2
  land); `Rts.Bench -- ai 30 512` normal vs hard, 3 seeds: games still end, nukes appear, numbers in the report.
- Risks: golden replays / hash change (data only: re-record the golden files); AI timings (track A); merge conflicts
  only in data files.

### U4 Fidelity pass B: mobile units and experimentals (M, prio 1)
- Goal: land, air and naval units and the experimentals fight with SupCom's numbers and weapon sets: the Monkeylord
  takes 45 000 damage, air costs power, ships out-range what they do in SupCom.
- Must-haves: HP, speed (air: FAF `MaxAirspeed`), turn rates, costs (air energy), vision / radar / sonar, every weapon
  re-expressed with U1 salvos / beams (DPS within 10 % of FAF's computed DPS), experimental HP and costs, fixed names
  (Hummingbird, Flying Eyes, Flapjack, Stork), Cybran units with their own numbers; duel matrix report.
- Owns: `data/blueprints/units/*` (mobile), `docs/balance/`.
- Depends on: U1, U2, track M: M4 (falloff and priorities change the duels; tune after them).
- Research: INDEX "Unit stats, roles, balance"; AI_TUNING "Unit balance".
- Checks: drift list ≤ exceptions; `duelmatrix uef cybran 600,2000,6000 3` before / after with the FAF matchups that
  players know (T1 tank vs T1 bot, T2 gunship vs MAA, Monkeylord vs 2 Fatboys...); AI matches as U3.
- Risks: as U3; bench (higher HP = longer fights, more units alive: bench 2000/side reported).

### U5 Abilities restored on existing units (M, prio 1)
- Goal: each unit does what it does in SupCom: Titan shield, Loyalist EMP and deflection, ships with their AA and TMD,
  Cybran T3 air stealthed, deploying artillery.
- Must-haves: rows 5-11 and 12 (jamming data once M7 lands): Titan personal shield (`Shield` radius 2.5); Loyalist EMP
  + missile deflection; UEF cruiser / both battleships TMD; both destroyers AA; Cybran cruiser + carrier deflection,
  Siren air staging (cargo); Mole cloak; Gemini / Revenant / Spook / Soul Ripper radar stealth; Monkeylord stealth
  field + torpedo; Dragon Fly EMP; strategic bombers AA; Fatboy torpedoes + air staging; Wagner rocket; deploy flags
  on Demolisher / Trebuchet / Scathis; Cybran nuke EMP ring (verify FAF).
- Owns: data; small sim pieces only if a system lacks a case (e.g. missile deflection = `MissileDefense` with a
  redirect kind: `Strategic/MissileDefense*.cs`).
- Depends on: U1 (deploy, salvos); track M: M4 (priorities for AA on ships), M7 (jamming).
- Research: INDEX "Weapons, aiming ..." (interceptors: `game/weapons/` anti-missile); none else.
- Checks: tests per ability (Titan absorbs a shot on its shield; deflected missile changes owner / heading; Mole
  invisible to vision without omni); `--scene` screenshots of the ships firing AA; duel rows for Titan, Loyalist.
- Risks: missile deflection is new behaviour in the strategic system (sequential: fine); hash changes.

### U6 Missing naval units and torpedo defences (M, prio 2)
- Goal: the FA navies and the SC1 T2 torpedo launchers: UEF Cooper, Bulwark, Neptune, Tsunami T2; Cybran Barracuda,
  Mermaid, HARMS, Nanite Torpedo Array T2.
- Must-haves: 8 blueprints with FAF numbers and roles (`torpedo_t2` filled; new optional roles `torpedo_boat_t2`,
  `shield_boat_t2`, `battlecruiser_t3`, `sub_hunter_t2`, `counter_intel_t2`, `torpedo_ambush_t3`); Bulwark = mobile
  shield on a hull (exists for Parashield); Mermaid = stealth field + sonar stealth (exists); HARMS = submerged
  structure (naval area); build lists; roster tests; one simple model each (below).
- Owns: data, `FactionDb.cs` roles, faction files, roster tests; client scene `--scene fa:naval`, the 8 simple models.
- Depends on: U2 (numbers in the sheet), U1.
- Research: none (data on existing systems; naval.md for submerged structures).
- Checks: `FaUnitsRosterTests` extended; duels (Cooper vs T1 subs, Barracuda vs Tigershark, Neptune vs Summit);
  screenshot of the scene.
- Risks: new roles touch `FactionDb.cs` (append-only list); none else.
- **Plan:** (2026-12-22) this module gives each unit **one simple model** from the builders of its shape family
  (`UnitModels.*`, conventions of V3-V5: material tags, part names, mounts), told apart by outline and size, without per-model
  detail work. The detailed models are the owner's library's, then track C's ([ROADMAP2](../ROADMAP2.md) section 5a).

### U7 Missing FA land and air units, Megalith eggs (M, prio 2)
- Goal: UEF Mongoose, Sparky, Spearhead; Cybran Jester, Corsair, Fire Beetle, Soothsayer; Megalith lays its four eggs.
- Must-haves: 7 blueprints + 4 eggs; Sparky = T2 field engineer (fast, small build list, from the T2 land factory);
  Spearhead = T3 tactical missile platform (silo kind Tactical, manual or auto); Soothsayer = T3 large-vision structure
  (Intel); Fire Beetle = stealthed mobile bomb (death weapon: M3; **Plan:** the detonate order is added here); eggs = structures built by
  the Megalith that hatch by `UpgradesTo` into a mobile unit (blueprint swap; check the swap from structure to mobile
  in `UpgradeSystem`); roles (`field_engineer_t2`, `gatling_bot_t2`, `missile_platform_t3`, `light_gunship_t1`,
  `mobile_bomb_t2`, `perimeter_monitor_t3`; Corsair = `fighter_bomber_t2`); roster tests; one simple model each.
- Owns: data, roles, roster tests, a small change in the upgrade path for structure → mobile hatch (economy area).
- Depends on: U2; track M: M3 (death weapons) for the Fire Beetle.
- Research: none.
- Checks: tests (egg hatches into a Brick with the same handle; Sparky builds T2 PD); duels; scene screenshot.
- Risks: structure → mobile swap (the unit leaves the structure index: test save / load during a hatch).
- **Plan:** (2026-12-22) 11 simple models (7 units, 4 eggs; the eggs may share one shape), on the rule of U6.

### U8 FAF additions: T3 mobile AA, support factories (M, prio 3)
- Goal: what FAF players expect beyond FA: Cougar and Bouncer, HQ + support factories.
- Must-haves: 2 MAA blueprints (`mobile_aa_t3` optional role); 12 support factory blueprints (2 factions × land / air
  / naval × T2 / T3) with FAF costs; HQ rule (needs track M: "a support factory of tier n builds tier-n units only
  while its army owns an HQ of tier n and layer"; UI greys the queue); AI reads the new roles only if track A wants it.
- Owns: data, roles, and the HQ rule in `Economy/FactorySystem.cs` (**Plan:** owned here, no M module takes it); the
  12 factory models as variants of the existing ones; one simple model for each of the 2 MAA (rule of U6).
- Depends on: U3 (factory costs). (Owner question 3: decided, ROADMAP2 section 13, item 5.)
- Research: FAF blueprints ZEB95xx / ZRB95xx (EXTERNAL "FAF"); none else.
- Checks: tests (support factory without HQ cannot build T3; losing the HQ pauses the queue); AI match still ends.
- Risks: AI factory logic (track A); prebuilt bases (`PrebuiltBase.cs`) may need the HQ ids.

### U9 Enhancement completion (S, prio 2)
- Goal: ACUs and SCUs have SupCom's enhancement menus.
- Must-haves: UEF ACU C-D1 engineering drone (reuse the 12b-2 station drones), "Billy" advanced TML (silo kind with a
  small nuke), Nano-Repair (regen); UEF SCU C-D3 drone, Radar Jammer (after M7), Enhanced Sensor System (intel add),
  rename High Explosive Ordnance → Heavy Plasma Refractor (verify effect); Cybran ACU Nano-Repair; Cybran SCU Nanite
  Missile System (AA added weapon); prerequisites and slots as FAF; costs from the reference sheet.
- Owns: commander / SCU blueprints; `Commander/` only if the drone grant needs a hook.
- Depends on: 12b-2 drones (done on its branch), track M: M7 (jammer), U2.
- Research: INDEX "Commander weapon, ..." row.
- Checks: enhancement tests (drone spawns and assists; Billy fires and the anti-nuke ignores it, verify FAF);
  `--scene experimental` screenshot with enhanced commanders.
- Risks: blueprint variant count grows (variants per enhancement combination: check `EnhancementVariants` limits).

### U10 Hull sizes and unit scale (S, prio 2)
- Goal: ships, experimentals and big air collide at SupCom's proportions, and are drawn at them.
- Must-haves: `HullLength` (oriented capsule: radius + length along the heading) for mobile units; collision radii /
  visual sizes from the reference sheet `SizeX/SizeZ` for ships, experimentals and T3 air; a scale test (ratios to the
  Striker within ±20 % of SupCom's). **Plan:** (2026-12-22) data only: the procedural models are built from the blueprint's `Visual.Size`
  and follow it by themselves; a model that looks wrong at its new size is listed in the report, not redrawn ([ROADMAP2](../ROADMAP2.md) section 5a).
- Owns: data; needs track E for capsule separation and structure collision in `MovementSystem` (no code here).
- Depends on: track E (movement), U4 (sizes and speeds land together).
- Research: INDEX pathing rows (unit footprints / `footprintx` in BAR `game/units/`).
- Checks: scale test; screenshots of `--scene units8a:naval` and `--scene experimental`; bench unchanged ±5 %.
- Risks: pathing clearance classes change for big hulls (track E).
- **Plan:** E7 writes the capsule separation and reads `HullLength`; U10 runs right after it in the same wave (19)
  with the values.

**Plan:** waves (ROADMAP2 section 6): U2 wave 13; U3 wave 15; U1 wave 16; U4, U5 wave 17; U9, U10 wave 19; U6, U7,
U8 wave 20.

**Order inside the track.** U2 first (cheap, no sim code, makes every later change measurable). Then U1 after track M's
M4. U3 can run beside U1 (structures need no new weapon fields). U4 after U1 + U3. U5 after U1 (beside U4 if the
agents split data files by faction). U6 and U7 in parallel after U2 (new files only, their simple models included). U9 after
M7. U8 last (owner question 3). U10 with track E's movement work, after U4.

## 5. Leftovers of the first plan in this track
| Leftover (source line) | Still open? (evidence) | Module or "drop: why" |
|---|---|---|
| "Monkeylord/Czar-like experimentals (2nd faction)" (ROADMAP line 737) | done: `cybran_x_monkeylord` and the Megalith exist (code) | drop: done |
| "shield HP kept on enhancement swap" (ROADMAP line 737) | not checked (commander mechanic) | track M |
| UEF SCU Radar Jammer (track M row 25, ROADMAP leftover) | open: no jamming in code | U9 after M7 |
| Cybran balance "mirrors the UEF unit of the same role" (factions.md line 69) | open (data) | U3, U4 |
| HISTORY "Known issues" of the unit waves | not read (context cap) | orchestrator: grep before ordering U3-U7 |

## 6. Questions for the owner
1. **Adopt FAF numbers for every unit** (big moves: experimental HP ×2-4.6, nukes and T3 artillery ×3-12 in cost,
   air energy ×4-7, ship ranges ×1.3-2)? Recommendation: yes, FAF 3810 as the baseline with a short exceptions list;
   the game will feel slower and more SupCom-like, and the AI is re-tuned (track A).
2. **Keep a numbers-only table taken from the FAF unit database in `docs/balance/`** (no code, with a source line; FAF
   states no licence)? Recommendation: yes; otherwise every fidelity check needs a network download.
3. **FAF support factories** (HQ + cheap support factories) as the default factory rule? Recommendation: yes (it is
   how SupCom is played today); vanilla upgrades stay possible on the HQ line.

**Plan:** questions 1 and 3 are decided under the owner's rule (ROADMAP2 section 13, items 1 and 5); question 2 is
owner question 5 of ROADMAP2 section 14
(answered on 2026-11-16: the defaults stand).
