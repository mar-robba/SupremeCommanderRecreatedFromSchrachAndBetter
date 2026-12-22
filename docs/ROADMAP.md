# Roadmap

**The plan after wave 12 is [ROADMAP2.md](ROADMAP2.md)** (owner, 2026-11-16: waves 13-22, 75 modules in six tracks,
toward Supreme Commander). This file stays the status file: "▶ NEXT STEPS", the waves table, the record of waves 1-12.

Legend: [x] done · [~] in progress (owner) · [ ] todo. Keep this file updated when you finish work.

## Waves at a glance
A **wave** is a batch of modules built by agents in parallel and merged before the next one (WORKFLOW "Waves").
The **Phase 0-4** sections further down are not waves: they are the feature chapters of the first plan, and each
feature there names the wave that delivered it. Update this table at every merge (WORKFLOW "Lifecycle of a wave"
step 7). Briefs and reports of every module: [HISTORY.md](HISTORY.md).

| Wave | Modules | State |
|---|---|---|
| Foundation | Solution, deterministic sim core, threaded runner, blueprints, map generator, orders, movement, basic client | ✅ 2026-10-10 |
| 1 | Combat, economy & construction, pathfinding & movement, client visuals, UI | ✅ 2026-10-10 |
| 2 ("Phase 2 work", never numbered at the time) | Fog of war & radar, first skirmish AI, map presets, menus / setup / end screens, audio | ✅ 2026-10-11 |
| 3 | (a) T2/T3 tech + upgrades, (b) shields & strategic weapons, (c) naval, (d) skirmish AI, (e) sandbox | ✅ 2026-10-12 |
| 4 | (d) AI finish, (f) SupCom polish, (g) experimentals + commander enhancements + SCUs, (h) transports, (i) save/load + replays | ✅ 2026-10-14 |
| 5 | (j) faction infrastructure, (m) scale/perf, (n) UX polish, (o) lockstep multiplayer, (l) Cybran faction, (k) AI uses everything + (k-navy) | ✅ 2026-10-16 → 10-24 |
| 6 | (6a) commander & engineers, (6b) game options & team play | ✅ 2026-10-24 |
| 7 | (7a) release package + settings + autosave, (7b) orders & selection UX | ✅ 2026-10-24 (7a), 2026-11-11 (7b) |
| 8 | (8a) missing units & walls, (8b-1) map props, (8b-2) map files + map pack + map picker, (8b-3) maps in multiplayer + biomes | ✅ 2026-11-11 (8a), 2026-11-12 (8b) |
| 9 | (9b-1) death animations + ACU warp-in, (9b-2) terrain self-shadows + unit LOD + minimap options; (9a) AI tuning removed by the owner 2026-11-11 | ✅ 2026-11-12 |
| 10 | (10a-1) deterministic math ✅, (10b-1) keybinding editor ✅, (10b-2) selection overlays + client leftovers ✅, (10a-2) observers + vote to drop + lobby pings + chat sounds ✅ (all 2026-11-12), (10a-3) multiplayer save/load ✅ 2026-11-13 | ✅ 2026-11-13 |
| 11 | Planned after the owner's answers of 2026-11-13 ("Questions for the owner"): pathing (G12) + save migration (G41) as one pair, voice announcer (G24); modules (11a-1) pathing ✅ 2026-11-13, (11a-2) save migration ✅ 2026-11-14, (11b-1) voice announcer ✅ 2026-11-13, briefs in HISTORY "Wave 11". Cut: campaign, map editor, Italian localization, online outside the LAN, tutorial, mod support, split screen. Yes, owner 2026-11-14, planned and not started: FA units (G13), reconnect (G37) | ✅ 2026-11-14 |
| 12 | Reconnect (G37) and FA units (G13), owner yes 2026-11-14: modules (12a-1) reconnect to a running game, (12b-1) FA units: gunships, transport, bots, Megalith, then (12b-2) FA units: engineering stations + Novax; briefs in HISTORY "Wave 12" | ✅ 2026-11-17: (12b-1) ✅ 2026-11-15 (ef2dfd7); (12a-1) ✅ 2026-11-15 (6eb4a07); (12c-1) sandbox unit catalog + unit groups, asked by the owner 2026-11-16: ✅ 2026-11-16 (5c190fd); (12b-2) ✅ 2026-11-17 (ed4545d) |
| 13-22 | The second plan (owner, 2026-11-16): [ROADMAP2.md](ROADMAP2.md), 75 modules in six tracks (visuals, mechanics, units, interface and audio, engine, AI and tests), each wave table there carries the state of its modules | ▶ wave 13 started 2026-11-17: (U2) reference sheet and fidelity tool ✅ 2026-11-17 (201ce68); (E14) docs and shared-file health ✅ 2026-11-17 (d2c6d68); (V1) HDR frame pipeline ✅ 2026-11-17 (b15dc0f); (A1) mechanic coverage ✅ 2026-11-17 (9609a9e); (I5) look of the interface ✅ 2026-11-17 (abec97e); (A3) fuzz player and invariants ✅ 2026-11-18 (f47b74f); (A4) test tiers ✅ 2026-11-18 (659702f); (A2) scenario players ✅ 2026-11-18 (a2144b7): **wave 13 complete**; wave 14 started 2026-11-18: (E13) durable saves ✅ 2026-11-18 (68dceb6); (V2) terrain strata ✅ 2026-11-25 (cfd7c3b); (E12) desync tooling + cross-OS proof ✅ 2026-11-25 (a374adf); (E1) scale probe + 2048 / 4096 maps ✅ 2026-11-25 (5f86252); (V3) unit materials ✅ 2026-11-28 (6889ac0); (M1) economy rules ✅ 2026-11-28 (3decd3c); (M3) wrecks, volatile deaths, crashes ✅ 2026-11-28 (2ec1484): **wave 14 complete** (nightly 20 pass, contact sheet 2026-11-28); wave 15 started 2026-11-28: (V5) parts and animation ✅ 2026-11-28 (4102244); (I9) sound identity and audio tests ✅ 2026-11-29 (37ab118); (M4) weapon rules from blueprints ✅ 2026-11-29 (6e5bc3a); (M2) economy priorities ✅ 2026-11-29 (c0be18f); (E2) nav data for big maps ✅ 2026-11-30 (c6a5c96); (V13) art direction ✅ 2026-11-30 (41bb80f); (U3) fidelity A: structures ✅ 2026-11-30 (c5fe9a8); (A7) test helpers ✅ 2026-11-30 (0f1cc07); (A5) performance history ✅ 2026-12-01 (9ac40b2): wave 15 ✅ 2026-12-01; ▶ wave 16 started 2026-12-01: (M8) lobby rules ✅ 2026-12-01 (fd8e57b); (U1) blueprint schema v2 ✅ 2026-12-01 (fafd82d); (V11) camera ✅ 2026-12-01 (7855068); (V7) lit effects ✅ 2026-12-02 (cca0544); (M7) intel completion ✅ 2026-12-02 (b19e8f3); (I3) in-world feedback ✅ 2026-12-02 (cfc9d08); (E8) aircraft flight ✅ 2026-12-02 (23a1634); (A8) AI intent log and harness ✅ 2026-12-02 (4e7b59a): wave 16 ✅ 2026-12-02 (nightly 21 pass + the perf line clean when rerun alone, contact sheet); ▶ wave 17 started 2026-12-02: (U4) fidelity B: mobile units ✅ 2026-12-03 (5d10cea), (V6) build and beam visuals ✅ 2026-12-03 (1eace09), (I1) top bar and avatars ✅ 2026-12-03 (32c4af0), (I10) mixer and adaptive music ✅ 2026-12-08 (66bcb1b), (E5) crowd movement ✅ 2026-12-08 (af58d30), (A6) replay corpus and shot thumbnails ✅ 2026-12-08 (f2e27ca), (M5) smart targeting, veterancy, auto-Overcharge ✅ 2026-12-09 (72dcf5f), (U5) abilities restored ✅ 2026-12-09 (c516caa): wave 17 ✅ 2026-12-09 (nightly 20 pass, the 3 fails explained: a load-flaky allocation test, thumbnails reblessed after E5 / M5 / U5, the perf line to rerun alone; contact sheet); ▶ wave 18 started 2026-12-09: (M6) orders and automation ✅ 2026-12-09 (8f7dcbb); (V9) water and sky ✅ 2026-12-09 (15966e8): pair 1 done; pair 2 E6 ∥ I4 started 2026-12-09: (I4) unit card and database ✅ 2026-12-09 (0ac003b), (E6) formations that hold ✅ 2026-12-10 (d1d3165); (E4) snapshot streams ✅ 2026-12-22 (d52c9c2) |

Where each wave is written: waves 6-11 with their gaps and "later" items in "Wave 6+ plan" → "Proposed waves" below;
what waves 1-5 delivered, feature by feature, in the Phase sections.

## ▶ NEXT STEPS (updated 2026-11-30 — read this first in a new session; the newest ON RESUME is first)
main has waves 1-9: (j) factions, (l) Cybran, (m) scale/perf, (n) UX polish, (o) lockstep MP, (k) AI
uses everything + (k-navy), (6a) commander & engineers, (6b) game options & team play, (7a) release + settings +
autosave (all merged by 2026-10-24), (7b) orders & selection UX and (8a) missing units & walls (both merged
2026-11-11), (8b-1) map props: trees and rocks, (9b-1) death animations + ACU warp-in, (8b-2) map files + map
pack + map picker, (9b-2) terrain self-shadows + unit LOD + minimap options and (8b-3) maps in multiplayer +
biomes (all five merged 2026-11-12). **Waves 8 and 9 are complete** (9a was removed by the owner). Wave 10:
(10b-1) keybinding editor, (10a-1) deterministic math, (10b-2) selection overlays and (10a-2) observers + vote to
drop merged 2026-11-12, (10a-3) multiplayer save/load merged 2026-11-13: **wave 10 is complete**. Wave 11: (11b-1)
voice announcer and (11a-1) pathing merged 2026-11-13, (11a-2) save migration merged 2026-11-14: **wave 11 is
complete**, and with it the planned modules of the gap table G1-G45 (what was not cut or parked; the small sim
leftovers of G11 remain as "later" lines). Wave 12: **(12b-1) FA combat units merged 2026-11-15 18:50** (ef2dfd7),
**(12a-1) reconnect merged 2026-11-15 19:09** (6eb4a07); **(12c-1) sandbox unit catalog + unit groups merged 2026-11-16 12:19** (5c190fd; asked by the owner the same
night); **(12b-2) engineering stations + Novax merged 2026-11-17 03:20** (ed4545d): **wave 12 is complete**, and
with it the first plan. The plan from wave 13 on is [ROADMAP2.md](ROADMAP2.md) (waves 13-22).
Wave 13: **(U2) reference sheet + fidelity tool merged 2026-11-17 04:00** (201ce68), **(E14) docs and shared-file
health merged 2026-11-17 04:15** (d2c6d68), **(V1) HDR frame pipeline merged 2026-11-17 12:36** (b15dc0f), **(A1) mechanic
coverage and gate merged 2026-11-17 12:56** (9609a9e), **(I5) look of the interface merged 2026-11-17 21:24** (abec97e),
**(A3) fuzz player and sim invariants merged 2026-11-18 02:05** (f47b74f; `CommandValidation` drops only malformed
commands), **(A4) test tiers merged 2026-11-18 03:15** (659702f; `tools/test/check.py fast / merge / nightly`, now the
merge gate), **(A2) scenario players merged 2026-11-18 13:25** (a2144b7; `data/scenarios/`, bench `scenario all`,
client `--scenario`): **wave 13 is complete**; none changed a sim value or a reference hash.
Wave 14: **(E13) durable saves and instant seek merged 2026-11-18 14:22** (68dceb6; terrain in saves, container v3,
blueprint renames, migration report, replay checkpoint ring, `--replay-speed` up to 64x); **(V2) terrain strata merged
2026-11-25 19:21** (cfd7c3b); **(E12) desync tooling and cross-OS proof merged 2026-11-25 20:00** (a374adf; protocol 8,
`desync a b`, written-out vector maths, `--verify-golden`, Wine proxy in sync, 8-player soak stats); **(E1) scale probe and
2048 / 4096 maps merged 2026-11-25 20:37** (5f86252); **(V3) unit materials merged 2026-11-28 20:17** (6889ac0; automatic
detail layers, baked AO, PBR-lite with sky light, `--materials`); **(M1) economy rules merged 2026-11-28 22:16** (3decd3c; silo
assist by build power, FA adjacency table, reclaim energy, launch kind; reference values unchanged); **(M3) wrecks, volatile deaths and crashes merged 2026-11-28 23:29** (2ec1484; death weapons
from data with chains, air crash impacts, wreck health and cover, rebuild credit; **re-baselined** the reference values
below). **Wave 14 is complete** (closed 23:43: nightly 20 pass / 0 fail recorded, contact sheet
`screenshots/wave14_sheet.png`; HISTORY "Closing of wave 14").
Wave 15: **(V5) unit parts and animation merged 2026-11-28 22:30** (4102244; part rigs by family, walking legs
with ground IK, barrel pitch and recoil, rotors, tread scroll, factory arms, mex pistons, `--anim`); **(I9) sound identity and audio tests merged 2026-11-29 14:46** (37ab118; `AudioMetrics` /
`SoundChecks`, `--audio-dump`, `SoundStyle` per faction, motion loops, unit responses; client only, reference values unchanged); **(M4) weapon rules from blueprints merged 2026-11-29 14:57** (6e5bc3a;
target priorities, turret arcs and hull aim, SupCom full splash, friendly damage, damage over time, missile fuel, all from
blueprint data at FAF 3810 values; **re-baselined** the reference values below); **(M2) economy priorities merged 2026-11-29 20:24** (c0be18f; High / Normal /
Low consumers served in order in a stall, upkeep consumers High by default, fabricator auto-toggle by an energy threshold,
`ArmyView.EconBreakdown` for track I; **re-baselined** the AI match only); **(E2) nav data for big maps merged 2026-11-30** (c6a5c96; every path graph built at setup, nav data out of the saves and rebuilt on load (`NavFormat` 2), dirty-rectangle occupancy log, per-sector labels, byte-bounded goal-field cache, an expanded-cell budget; nav at 2048 90 → 56 MB, at 4096 353 → 202 MB; reference values unchanged); **(V13) art direction, first pass merged 2026-11-30 03:20** (41bb80f; `--shotlist` contact sheet of `data/visual/shotlist.txt`, 10 scenes × close / mid / far with GPU ms, faction palettes as one rule `UnitMaterials.Tone`, biome exposure / grading / sun presets, desert cracked mud per biome `CrackLook`; client only, reference values unchanged); **(U3) fidelity pass A: structures merged 2026-11-30 15:45** (c5fe9a8; every UEF and Cybran structure at its FAF 3810 numbers and SupCom name, nukes about 3× dearer, shields at FAF size, factories at FAF cost and build rate; fidelity medians mass / HP / build time / shield HP to 0 %; **re-baselined** the reference values below); **(A7) test helpers and suite hygiene merged 2026-11-30 16:37** (0f1cc07; `TestWorld` builder and 20 tests on it, AI checks over seeds 1-8 in the nightly line `ai seeds` (`AiSeedMatrixTests`, `Category=soak`), no absolute wall-clock assert (same-run ratios), the 20 slowest sim tests after `merge` / `nightly`, shards weighted by measured seconds, scenario `dead X` needs X to have existed; reference values unchanged).
Outside the plan: the owner's session "the Fatboy as a piece of art" (HISTORY "Owner sessions") merged 2026-11-17
20:44 (20a4668; client only: low-detail Fatboy, unit detail textures, model studio); the owner's session "ground-level
free look" (2026-12-01, client only: hold W + mouse, down to ground level, in the BAR camera; F2 = strategic icons on / off; HISTORY "Owner sessions"); the owner's session "the Fatboy from the owner's STL mesh" (2026-12-01, client only: `data/models/fatboy.stl` replaces the procedural Fatboy; HISTORY "Owner sessions"); the owner's session "the Nitrous from technical drawings" (2026-12-12, client only: shape `nitrous`, hull and turret from the owner's sheets 01-02, plain faces, `--model-swap`, DEV_GUIDE "Making a unit model"; HISTORY "Owner sessions"); the owner's session "shots leave the barrel tip" (2026-12-15: projectiles, muzzle flashes and weapon beams start at the drawn model's barrel tips, twin barrels in turn, no streak back through the barrel; cosmetic `Source` fields in the sim; rendering.md "Shots leave the barrel tip"); the owner's session "hitboxes from the 3D models" (2026-12-16: every unit is 1-3 boxes fitted to its drawn model and turned with the hull instead of one sphere; every shot stops on the first enemy box, ground hits of single-target shots damage nobody; `--export-hitboxes`, `--hitboxes` / Ctrl+F8 / sandbox VIEW → Hitbox; combat.md "Hitboxes", rendering.md "Hitboxes from the models"); the owner's session "CAD models" (2026-12-16: the owner's CAD models (glTF + kinematic sheet) read and animated on their joints, the hover tank as the first test case (goal corrected by the owner on 2026-12-22: a general, automatic method to give motion to any model, not a playable unit; plan section 0a); ROADMAP2 track C, [roadmap2/track-C-cad-models.md](roadmap2/track-C-cad-models.md), outside the waves; C1 done (the asset reader, the import tool and `data/models/cad/carro_hover/`, read and checked headless, nothing drawn yet; rendering.md "CAD models"), [x] C2 2026-12-16 (the jointed model drawn at rest: shape `cad:NAME`, every pose node at its rest pose in colour and shadow, team colour on the sponsons, a proxy for the rigid paths, fallback to the procedural Nitrous, `--cad on|off` (on from Medium), `--cad-info`, sandbox tab CAD; rendering.md "CAD models"), [x] C3 2026-12-22 (every joint of the hover tank moves as in the owner's library and video: `CadPose`, `CadClip`, `CadMarkers`, `CadAnimator`, golden fixture, `--cad-pose`, `--cad-clip`, `--cad-joints`, `--studio-clip`, clip buttons in the sandbox tab CAD, console `cad clip` / `cad stop`), [x] C4 2026-12-22 (in a fight the turret, launcher and remotes aim, twin barrels recoil in turn with the flash on their tip, remotes and sensor scan when idle, the hatch opens at rest, antennas sway, thrusters glow and raise dust; `WeaponView.Engaged` in the snapshot, no sim state; `--live TICKS` for `--scenario`), C5 (playable unit) cancelled by the owner, G1-G5 proposed).
Wave 16: **(M8) lobby rules** (fd8e57b), **(U1) blueprint schema v2** (fafd82d), **(V11) camera** (7855068) merged 2026-12-01; **(V7) lit effects and damage states** (cca0544), **(M7) intel completion** (b19e8f3), **(I3) in-world feedback** (cfc9d08), **(E8) aircraft flight** (23a1634; **re-baselined** the reference values below), **(A8) AI intent log, overlay and `aimatrix`** (4e7b59a) merged 2026-12-02. **Wave 16 is complete** (closed 2026-12-02 16:50: nightly 21 pass, the perf line clean when rerun alone, contact sheet `screenshots/wave16_sheet.png`; HISTORY "Closing of wave 16"). Wave 17 (ROADMAP2): pair 1 = U4 ∥ V6 started 2026-12-02; **(V6) build and beam visuals** (1eace09), **(I1) top bar, players strip, control groups, avatars, stall panel** (32c4af0) and **(U4) fidelity pass B: every mobile unit and experimental at its FAF 3810 numbers** (5d10cea; **re-baselined** the reference values below) merged 2026-12-03. **(I10) mixer with buses, distance filter, reverb, ducking; adaptive music; biome ambience** (66bcb1b) and **(E5) crowd movement: anticipatory steering, the same-way wait, congestion cost, `movebench`** (af58d30; **re-baselined** the reference values below) merged 2026-12-08; **(A6) golden replay corpus (`rebless.py`) and shot-list thumbnail check** (f2e27ca) merged 2026-12-08; **(M5) target presets, overkill avoidance, FAF veterancy, auto-Overcharge** (72dcf5f; **re-baselined** the reference values below) merged 2026-12-09. **(U5) abilities restored: Titan shield, Loyalist EMP and missile deflection, ships' AA and TMD, Cybran stealth and cloak, deploying artillery, Cybran nuke stun** (c516caa; reference values unchanged, the replay corpus reblessed) merged 2026-12-09: all eight modules of wave 17 merged. **Wave 17 is complete** (closed 2026-12-09 08:28: nightly 20 pass, the 3 fails explained, thumbnails reblessed, the perf line to rerun alone; contact sheet `screenshots/wave17_sheet.png`; HISTORY "Closing of wave 17"). Wave 18: **(V9) water and sky: depth and refraction, half-resolution screen-space reflections, shore foam and wakes, a sky dome with clouds, sun and cloud shadows, `--watersky`** (15966e8; client only, reference values unchanged, 21 shot thumbnails reblessed) merged 2026-12-09; **(M6) orders and automation: area commands, engineer attack-move, separate toggles, factory assist, factory queue edits** (8f7dcbb; reference values unchanged, the replay corpus reblessed: units sub-hash only) merged 2026-12-09. **(I4) unit card on build hover (per-weapon rows, DPS per armour class, abilities, "kills the enemy T1 tank in N s"), Alt compare, live unit card; unit database screen (main menu, F12 overlay in game: single player paused, multiplayer runs on), `--unit-card`, `--unit-db`** (0ac003b; client only, reference values unchanged) merged 2026-12-09. **(E6) formations that hold: a box with slots by role, a virtual leader per motion layer at the slowest pace, layer leaders in step, a column through chokes and back, re-form after an attack-move fight, arrival facing; movement perf pass** (d1d3165; **re-baselined** the reference values below; the Hard AI share against Normal dropped, a follow-up) merged 2026-12-10. **(E4) snapshot streams: props and fog sent as changes and kept in a client mirror, so the snapshot cost does not grow with the map (2048: 1.22 → 0.22 MB per tick); the soak of `check.py` waits for the Release build** (d52c9c2; reference values unchanged) merged 2026-12-22.
Tests: 1004 sim (+3 soak, run only by nightly `ai seeds`) + 955 client + 51 net (after E4, 2026-12-22).
Reference match `Rts.Bench -- ai 30 256 42 hard,normal` on main = "WINNER: Player (Hard) after 8:53", hash
**7F5D49BEA96F7F22** (the owner's hitbox session, 2026-12-16, 4ef1857: every shot stops on the first enemy box; before it "after 11:40", A5831859403409AA, set by E6, 2026-12-10: formations change every AI army's group moves; before E6 "after 11:13", E49D31C5CBCE06EC, set by M5, 2026-12-09: FAF veterancy (damage shares, level health / regen), overkill avoidance of artillery and missiles, target presets and auto-Overcharge change every game; before M5 "WINNER: AI 1 (Normal) after 21:10", 738DCC1321784754, set by E5, 2026-12-08: anticipatory steering, the same-way wait and the congestion cost move every game; before E5 "WINNER: Player (Hard) after 9:45", 26FE5154191E11EE, set by U4, 2026-12-03: every mobile unit and experimental at its FAF 3810 health, DPS and speed; before U4 "after 17:19", 3EB79CB389A1F22D, set by E8, 2026-12-02: bomber runs, fighter passes, gunship hover and air groups change every game with aircraft; before E8 "after 17:14", 41B477ED7B90694F, set by U3, 2026-11-30: every structure at its FAF 3810 numbers; before U3 "after 19:05", 174D7B99374A87B7, set by M2, 2026-11-29: upkeep consumers (shields, intel, stealth) default to High priority; with every unit at Normal the old value comes back exactly; before M2 "after 19:04", CD52065C4911E8AF, set by M4, 2026-11-29: full splash, friendly damage off on artillery / flak / TMLs, priorities, DoT and
missile fuel changed the game; before M4 "after 14:40", C66744913CE66DA0, set by M3, 2026-11-28: death weapons, crashes and wrecks; before M3 "after 16:01",
61AE673CA9D40932, the same game as before 12b-2, whose new blueprints changed only the hash: 0100D364481BE53A; same game as before 12b-1, whose new blueprints changed only the hash: 31A42EB6FA4BA170;
agents that must not change sim results compare against it; before 11a-1, which changed
movement, it was "after 12:00", C87C46C4EA726A82; before 10a-1, which made the sim math software-deterministic,
"after 12:18", FB269C29202773C1; before 8b-1 "after 15:35", BBD1FF3C4E116A4A).
Bench `2000 300` hash **5324EB3E4F988531** (hitboxes, 2026-12-16; C358AC2581DD3B3C set by E6, 2026-12-10; 86E5F8C28145494D set by M5, 2026-12-09; 4797DD69C615C6DB set by E5, 2026-12-08; AEFFCDBF59BDD446 set by U4, 2026-12-03; 2705716EAA7586E5 set by E8, 2026-12-02; C10EAB4A3178289A before E8, unchanged by U3: the bench armies hold no structure; unchanged by E2, M2 and M4: their armies use none of the new rules; 8D1F3FF9B803937D before M3; 18F72F22FAB98BBA before 12b-2; 2F09CD7D01AF287E before 12b-1; unchanged by 11a-1: only small units; 6A8312040EFA67F2 before 10a-1).
`CrossOsDeterminismTests.GoldenStateHash` 0x77FB99B7DE261291 (hitboxes, 2026-12-16; 0x2A70F77301252F56 set by E6, 2026-12-10; 0x7232E7B10B347107 set by M5, 2026-12-09; 0xA248DFABFC5CF0A4 set by E5, 2026-12-08; 0xE261002A4463246A set by U4, 2026-12-03; 0x66D745C49DD96E86 set by E8, 2026-12-02; 0x1699CEDB9C2144A7 set by U3, 2026-11-30; 0x89B7DAE12F5392C8 before U3, unchanged by E2 and M2; 0xD644503640BAC645 before M4, 0x30904554394B084B before M3, 0x96B4BCB79ECBD74E before 12b-2, 0xED3AD081E0A9502E before 12b-1, 0xD273E007297C55F1 before 11a-1). Replays made before 10a-1 and saves on
generated maps made before 10a-1 refuse to open with a clear message (`GameInfo.MathVersion`); `Msg.ProtocolVersion` 8 (E12: per-system sub-hashes; 7 = 12a-1, 6 = 10a-3). Cross-OS: `Rts.Client --verify-golden` / `--verify-replay FILE`, `Rts.Bench -- desync a b` (E12).
Each agent keeps `<worktree>/.claude/handoff.md` and
writes `<worktree>/.claude/agent-report.md` when done (never `git add -f` them: `.claude/` is ignored on purpose).
Briefs and reports: HISTORY "Wave 7", "Wave 8", "Wave 9", "Wave 10". Every prompt carries a `CTX-TAG:` line (AGENT_RULES).

**Architecture docs on levels** (2026-11-15 13:55, session 75cd917b, asked by the owner; WORKFLOW "Owner
decisions" 2026-11-15): ARCHITECTURE.md is a one-page map, `docs/architecture/` holds 22 area files (the 37 old
sections moved into their areas word for word, a "Contracts of this area" list on top of each) and generated indexes.
`tools/arch/arch.py` checks them. A git hook (`core.hooksPath tools/git-hooks`) refuses a code commit without its
docs or an `Arch:` line, and `ArchitectureDocsTests` runs in all three suites. Before each merge the orchestrator
reads `arch.py review main <branch>` (WORKFLOW "Lifecycle of a wave" step 6). The wave 12 prompts must carry the
current AGENT_RULES block (new "Architecture docs" bullet). Left to do, by whoever next touches an area: 55 source
files no doc names yet (`docs/architecture/index/undocumented.txt`, a list that may only shrink), and area files that
still read as wave sections glued together (rendering, input-ui, multiplayer, map): rewrite each into one description
of the system as it is.

**ON RESUME** (2026-12-22, orchestrator session 308ae878; the owner: "continua con la roadmap2 conta che c'è l'ochestratore del porting che sta lavorando in parallelo"). **(E4) merged** (d52c9c2; HISTORY "(E4) Snapshot streams"). Track C's orchestrator works in parallel (its own note `.claude/handoff-cad-plan.md`), so this side runs at most ONE agent. **Next: (E3) agent 2** in the EXISTING worktree `.claude/worktrees/agent-a503471695c2d6f35` (branch `worktree-agent-a503471695c2d6f35`, clean at WIP 7a10317, its last three edits never built), brief from `.claude/prompts/18-E3-sent.md`; first `git merge main`, then a NEW baseline from main (hashes and ms: main moved since, the hashes in its note are out of date), on a quiet machine. **Open question for the owner**: E3's 16k load never fights (the armies never meet in 300 ticks on 2048): add a variant with the armies placed close as the measured load? Then I6a ∥ V14 (one at a time while track C runs; V14 and track C both touch the renderer), then the wave closing. Still owed: `perf.py --record --plot` on a quiet machine (no row since E6). Everything operational: `.claude/handoff-roadmap2.md`. The entries below are older.

**ON RESUME** (2026-12-10 ~04:30, orchestrator session c60ed166, concluded on the owner's "concludi sei a 90 del tuo uso da 5h": both agents told "CHECKPOINT now", no new agent started). **(E6) merged** (d1d3165; bookkeeping done, see the update below). **Two modules open, each at a CHECKPOINT in its own worktree**: **(E4)** worktree `.claude/worktrees/agent-a2c41c554ceaaac14` (branch `worktree-agent-a2c41c554ceaaac14`; agent 4 = the finishing agent, prompt `.claude/prompts/18-E4-agent4-sent.md`; left: the soak `fog.mirror` failure at its cause (an explicit `[NoSave]` feed of dropped memo ids), the gate, the final commit with the `Arch: input-ui ...` line, the report) and **(E3)** worktree `.claude/worktrees/agent-a503471695c2d6f35` (agent 1 stopped in its baseline phase; prompt `.claude/prompts/18-E3-sent.md`). **Next, after the window resets**: successors from their handoff notes, the EXISTING worktrees, no isolation, Opus 5.5 xhigh, CTX-TAG in the Agent prompt: `18-E4-agent5-sent.md` from `18-E4-agent4-sent.md` (tag `w18e4-1f30-r5`, "State at hand-over" from agent 4's report / note) and `18-E3-agent2-sent.md` from `18-E3-sent.md` (tag `w18e3-c60e-r2`); a new watcher with every finished id bare (add `a49deeeabdbfaa16b a503471695c2d6f35` to the list below). **State at the stop**: (E4) agent 4 CHECKPOINTed at about 129k, clean at WIP 93eda04: cause 1 of `fog.mirror` confirmed and fixed (cc08ae7: `PropFog.DropSeen` writes a `[NoSave]` per-team feed `TeamIntel.MemoDrops` read by the stream with its own cursor; additive edit in `IntelService.cs`; `SnapshotStreamTests` 10/10), but `check.py merge --only soak` still fails 48 of 164 checks from a second cause (e.g. 2v2-cap x1 tick 1900 "prop 210 flags None / Fallen, state tick 0 / 1725": a prop change that skips `LogStream`? `PropStore.cs:394`; leads in the note); then `scale 2048`, `git merge main`, gate, final commit, report. (E3) agent 1 CHECKPOINTed, clean at WIP 7a10317, **its last three edits not built** (`CombatState.cs`, `MovementSystem.cs`, `PathService.cs` / `SpatialGrid.cs`): the successor builds and checks hashes first (`2000 300` C358AC2581DD3B3C, 16k load B4535C92E3F3E72A). E3 baseline (15 threads, quiet machine): 16k load `2000 300 0 2048 8` avg 7.9-8.4 ms (target 12: met), p99 53-59 (target 30: missed, ticks 2-4 path burst), 1 -> 15 threads 3.2-4.2x (target 5x), 102 KB/tick (target 2), serial 44 % (Movement 1.89 ms); `ai 40 2048 42 hard 0 8` avg 2.81, p99 18.6, AI share 19.8 %. **Open question for the owner**: the 16k load as specified never fights (the armies never meet in 300 ticks on 2048): add a fight variant (armies placed close) as the measured load? Watcher stopped; no agent runs. After E4's merge: bookkeeping (HISTORY, LESSONS with the `fog.mirror` error, `righe`, ROADMAP / ROADMAP2 ✅, report copy), then `perf.py --record --plot` on a quiet machine (the row after E6 was not recorded: busy machine). Then I6a ∥ V14 (V14 after E4).

**ON RESUME** (2026-12-10, orchestrator session 1f309df0, ready for a `/clear`; the owner: "preparati per un clear"). **Two agents run** (background tasks of this Claude process: they survive the `/clear`, their reports and the watcher's alert arrive in the new context): **(E6) agent 5** (agent id `a9ae7abf10745b78f`, about 110k at the `/clear`, waiting on its own background run; prompt `.claude/prompts/18-E6-agent5-sent.md`, tag `w18e6-1f30-r5`, worktree `.claude/worktrees/agent-a6c9502e21259276e`, last commit 124f18e; its list: a ~20k look at the `box_open` arrival spread (7.5 s vs 2 s, engineers early), `FormationFormed` to `required.txt` if the AI fires it, the fold check's speed, step 8 = `pathing.md`, `arch.py sync`, `git merge main`, the ONE re-baseline (CrowdSteering limit 11: the cause is the box layout `Formations.Layout`), checks, report) and **(E4) agent 2** (agent id `a17f2e32b9706d57a`, about 102k; prompt `18-E4-agent2-sent.md`, tag `w18e4-1f30-r2`, worktree `.claude/worktrees/agent-a2c41c554ceaaac14` at affffb9, whose client is broken until agent 2 moves the readers to the mirror). Watcher PID 3222611 (`agent_ctx.py --watch 165000` with every finished id bare: a0df4c03da11b202c a6c9502e21259276e a60c7e68c75c627ca a3347ba88e6cec8ad a62640c5b50a46f95 a9157928f6846f87b a99b697e6a457e945 a2c41c554ceaaac14); on its alert send "CHECKPOINT now" by SendMessage to the named agent id without asking, then restart the watcher with that id added bare (check `pgrep -af "agent_ctx.py --watch"` first; stop a duplicate by PID). Successors: `18-E6-agent6-sent.md` from `18-E6-agent5-sent.md` / `18-E4-agent3-sent.md` from `18-E4-agent2-sent.md` (tag r6 / r3, the EXISTING worktree, no isolation, "State at hand-over" from the report, CTX-TAG in the Agent prompt itself, Opus 5.5 xhigh). **When E6 reports done**: `arch.py review main <branch>`, merge into main, `check.py merge` on main, then bookkeeping (HISTORY report with the AI finding: `hvn` Hard 66 % ±4 vs 79 % ±3 on main, the reference match now Normal wins; LESSONS; `righe`; ROADMAP / ROADMAP2 ✅; the new reference values at the top of these NEXT STEPS; report copy `18-E6-report.md`; worktree and branch removed; `perf.py --record --plot`), then SendMessage E4 to `git merge main` (new reference values). Then E3 (never beside E6), then I6a ∥ V14 (V14 after E4). The owner chose on 2026-12-10 both defaults for E6's two questions (short look then limit re-stated; AI only measured). **Update** (session c60ed166, after a `/clear` and the owner's "continua"): (E4) agent 2 CHECKPOINTed at about 152k (WIP 767635f, clean: client on the mirror, fog strips via `FogDirtyRows`, `SnapshotStreamTests`, `fog.mirror` invariant; left: docs + `arch.py sync`, numbers before / after, visual checks, `git merge main`, merge gate). **(E4) agent 3 running** (agent id `a32477d15ec3dc303`, prompt `18-E4-agent3-sent.md`, tag `w18e4-1f30-r3`, the same worktree). Watcher restarted with `a17f2e32b9706d57a` added bare. Successor if needed: `18-E4-agent4-sent.md` from `18-E4-agent3-sent.md` (tag r4). **(E6) merged** (d1d3165; agent 5 finished at about 164k; gate on main 14/14: 984 sim + 772 client + 51 net, the new reference values above; bookkeeping done: HISTORY report with the AI finding, LESSONS two entries, `righe` 1112, 18.5 $, ROADMAP / ROADMAP2 ✅, report copy `18-E6-report.md`, `screenshots/e6/`, worktree and branch removed). `perf.py --record --plot` after E6: **not recorded** (machine busy with E4's runs; rerun on a quiet machine, e.g. when E4 is merged). E4 agent 3 told that main moved. **(E3) agent 1 running** beside E4 (agent id `a503471695c2d6f35`, prompt `.claude/prompts/18-E3-sent.md`, tag `w18e3-c60e-r1`, Opus 5.5 xhigh, its own worktree (`isolation`), cap 200k; file set in `rules-wave18.md` pair 3; ledger purpose "Prestazioni della simulazione (E3)" committed f408f55). Successor: `18-E3-agent2-sent.md` from `18-E3-sent.md` (tag `w18e3-c60e-r2`, the EXISTING worktree, no isolation, "State at hand-over" from the report). Then I6a ∥ V14 (V14 after E4). (E4) agent 3 CHECKPOINTed at 165k (66038d6 = main with E6 merged in; docs, `StreamProbe`, numbers: `scale 2048` army 0 snapshot 1.223 → 0.222 MB per tick, observer props 2.25 MB → 0; visual checks ok; **gate 12/14: soak `fog.mirror` fails in AI matches** (a prop's dropped fog memo inferred from grid compares between stream writes; fix: an explicit `[NoSave]` feed of dropped memo ids), and the final commit needs the `Arch: input-ui ...` line). **(E4) agent 4 running**, the finishing agent (agent id `a49deeeabdbfaa16b`, prompt `18-E4-agent4-sent.md`, tag `w18e4-1f30-r4`, the same worktree). Watcher restarted with `a9ae7abf10745b78f a32477d15ec3dc303` added bare.

**ON RESUME** (2026-12-10, orchestrator session 1f309df0, after the owner's "continua"). The owner answered E6's two questions with both defaults (a short look at the gap test, else the limit re-stated; the AI match only measured). **Running: (E6) agent 4**, the finishing agent (prompt `.claude/prompts/18-E6-agent4-sent.md`, tag `w18e6-1f30-r4`, Opus 5.5 xhigh, the existing worktree `.claude/worktrees/agent-a6c9502e21259276e`, no isolation, cap 200k, CHECKPOINT 165k) and **(E4) agent 1** beside it (snapshot streams: props and fog as deltas, a client prop mirror; prompt `.claude/prompts/18-E4-sent.md`, tag `w18e4-1f30-r1`, Opus 5.5 xhigh, its own worktree (`isolation`), cap 200k; file set in `rules-wave18.md` pair 3; ledger purpose "Flussi di snapshot (E4)" committed 4075c9d). Watcher `python3 -I tools/agents/agent_ctx.py --watch 165000 a0df4c03da11b202c a6c9502e21259276e a60c7e68c75c627ca a3347ba88e6cec8ad a62640c5b50a46f95 a9157928f6846f87b` (a background task of this session; on its alert send "CHECKPOINT now" by SendMessage to the named agent without asking, then restart it with that id added bare). Successors: `18-E6-agent5-sent.md` from the agent 4 prompt + the note; `18-E4-agent2-sent.md` from `18-E4-sent.md` (the EXISTING worktree, no isolation, "State at hand-over" from the report). After E6's merge: HISTORY report, LESSONS, `righe`, ROADMAP / ROADMAP2 ✅, `perf.py --record --plot`, the new reference values into these NEXT STEPS, then tell E4 to `git merge main`. Then E3 (never beside E6), then I6a ∥ V14 (V14 after E4). **Update**: (E6) agent 4 CHECKPOINTed at about 153k (124f18e: movebench `box_open` / `box_gap6`, `data/scenarios/formations.txt` 11/11, screenshots; finding 1: the CrowdSteering 11 stuck comes from the new box layout `Formations.Layout`, not the facing: the limit becomes 11 in the re-baseline; finding 2: `hvn` Hard 66 % ±4 on the tree vs 79 % ±3 on main, a finding for the report, no tuning in E6; open: `box_open` arrival spread 7.5 s against 2 s, the engineers arrive early). **(E6) agent 5 running** (prompt `18-E6-agent5-sent.md`, tag `w18e6-1f30-r5`, same worktree): a ~20k look at the arrival spread, coverage key, fold-check speed, step 8 (docs, re-baseline, checks, report). (E4) agent 1 told "CHECKPOINT now" at 174k; watcher restarted with `a99b697e6a457e945 a2c41c554ceaaac14` added bare. (E4) agent 1 CHECKPOINTed at about 175k (WIP affffb9: sim side of the stream, `Snapshot/SnapshotStream.cs` + `SnapshotMirror.cs`, changes pile up until the client takes a snapshot; **the client is broken at that commit: do not merge**). **(E4) agent 2 running** (prompt `18-E4-agent2-sent.md`, tag `w18e4-1f30-r2`, the EXISTING worktree `.claude/worktrees/agent-a2c41c554ceaaac14`, no isolation): client on the mirror, fog rectangles, tests, numbers, finish.

**ON RESUME** (2026-12-09 18:05, orchestrator session f2946c6f, concluded on the owner's "concludi con queste due sottosessioni e poi concludi": no new agent started after the two running ones). **(I4) merged** (0ac003b; gate on main 14/14: 976 sim + 772 client + 51 net, reference values unchanged; bookkeeping done: HISTORY report, LESSONS three entries, `righe` 1545, 11.8 $, ROADMAP / ROADMAP2 ✅, report copy `18-I4-report.md`, `screenshots/i4/`, worktree and branch removed; perf row recorded after it, 11 flags, none from I4: the known Movement slowdown since wave 16 that E6's perf pass partly takes back, and a warm machine after the gate (HISTORY I4 report)). **(E6) not merged**: agent 3 CHECKPOINTed at about 155k, worktree `.claude/worktrees/agent-a6c9502e21259276e` clean at 2be0fcd (old-save crash fixed, tuning done: the 200-unit gap runs now equal formations off, the 50-unit ones slightly worse; three formation tests green; full suites not rerun). **Next: (E6) agent 4, the finishing agent**: prompt template `.claude/prompts/18-E6-agent4.md` → save as `18-E6-agent4-sent.md` with `<SESSION>` = the first 4 characters of the session id (tag `w18e6-<SESSION>-r4`) and `<DECISIONS: ...>` replaced by the owner's answers (or the placeholder removed to keep the defaults written there); the EXISTING worktree, no isolation, Opus 5.5 xhigh, description `[Formazioni (E6)] agent 4`, the CTX-TAG line pasted in the Agent prompt itself. **Two questions for the owner first** (both in the template with a default): (1) `CrowdSteeringTests.TwoHundredTanksThroughASixCellGapBeatMainsNumbers` fails with 11 stuck against 10, also with formations off: the arrival facing every formation move now gets (a must-have of the spec) makes arrived units turn in place where followers leave the gap; default = one short look at turning once out of the way, else re-state the limit in the re-baseline commit; (2) the AI reference match now ends "WINNER: AI 1 (Normal) after 15:53" (the Hard player lost; before: Hard after 11:13): default = `aimatrix quick` + `nvn` on tree and main, a Hard share drop beyond noise is a finding for the report, no AI tuning in E6. Watcher when agent 4 runs: `python3 -I tools/agents/agent_ctx.py --watch 165000 a0df4c03da11b202c a6c9502e21259276e a60c7e68c75c627ca a3347ba88e6cec8ad a62640c5b50a46f95 a9157928f6846f87b` (bare ids = finished agents). **No agent and no watcher runs now.** After E6: E3 ∥ E4 (never E3 beside E6; E4 may start beside E6 agent 4), then I6a ∥ V14. `agent_ctx.py --self` fixed (c42df6f): it follows an agent into the new session's transcript after a `/clear`.

**ON RESUME** (2026-12-09 17:40, orchestrator session f2946c6f, after the owner's `/clear` and "continua"; same Claude process as 5abfe7ab, so the background agents and watchers carried over). **Pair 2 of wave 18 running: (E6) agent 3** (agent id `a9157928f6846f87b`; prompt `.claude/prompts/18-E6-agent3-sent.md`, tag `w18e6-f294-r3`; agent 2 `a3347ba88e6cec8ad` CHECKPOINTed at 174k when told: slots by role + virtual leader built (eab34e6) but movebench through gaps worse than the step-1 table (stuck 1→10 gap6_50, 8→33 gap6_200, ratio 0.93→0.84); agent 3 = merge + fast check, tuning time-boxed (~45k / 6 rounds, bar in the prompt; if missed: best variant + table, the orchestrator decides with the owner), tests, formation scenarios + screenshots, coverage + A2 scenario, step 8 only if under ~120k (else agent 4); coordinated attack dropped to a follow-up; Opus 5.5 xhigh, existing worktree `.claude/worktrees/agent-a6c9502e21259276e`; agent 1 CHECKPOINTed at about 156k with steps 1-2 done (065aea5: movement perf pass, results unchanged, Movement −9 %; a result-changing reach cut approved for the one re-baseline); step 2 = the movement perf pass, then slots by role, the virtual leader, movebench formation checks, coordinated attack only if room, one re-baseline) and **(I4) agent 3** (agent id `a62640c5b50a46f95`; prompt `.claude/prompts/18-I4-agent3-sent.md`, tag `w18i4-f294-r3`; agent 2 `a60c7e68c75c627ca` CHECKPOINTed at 174k when told, step 3 done (c5b8dd2: hover card, Alt compare, live card, `--unit-card`) and the matchup estimate started (bd2e74e); agent 3 = matchup tests, database screen, F12 (MP overlay only if cheap, else follow-up), `--unit-db`, finish; Opus 5.5 xhigh, existing worktree `.claude/worktrees/agent-a0df4c03da11b202c`; agent 1 CHECKPOINTed at about 162k with step 2 done (c7a87ef: `UI/UnitCardModel.cs` + 7 tests; its reading phase cost 130k); client only: card model, hover card + compare, database screen). File sets in `rules-wave18.md` pair 2; ledger purposes "Formazioni (E6)" / "Scheda unità e database (I4)" committed (ed2640c). Watcher `python3 -I tools/agents/agent_ctx.py --watch 165000 a0df4c03da11b202c a6c9502e21259276e a60c7e68c75c627ca a3347ba88e6cec8ad` (a background task of this session; on its alert send "CHECKPOINT now" by SendMessage to the named id without asking, then restart it with that id added bare). Successors: `18-E6-agent2-sent.md` / `18-I4-agent2-sent.md` from the first prompts (tag `w18<x>-<session>-r2`, the EXISTING worktree, no isolation, "State at hand-over" from the report, CTX-TAG in the Agent prompt itself) + the handoff note. After each merge: HISTORY report, LESSONS, ledger `righe`, ROADMAP / ROADMAP2 ✅, `perf.py --record --plot`. Next pair: E3 ∥ E4 (never E3 with E6). **State at 17:20**: (E6) agent 2 at 73k (tree at 8508737, merged main), (I4) agent 2 at 123k (b7b5e7e; its CHECKPOINT is close: a successor `18-I4-agent3-sent.md` from `18-I4-agent2-sent.md` (tag `w18i4-<session>-r3`, same worktree, "State at hand-over" from its report); for E6 likewise `18-E6-agent3-sent.md` from `18-E6-agent2-sent.md`). Both agents and the watcher (PID 2060387, `--watch 165000 a0df4c03da11b202c`) are background tasks of this Claude process and survive the `/clear`: their reports and the alert arrive in the new context. Check `pgrep -af "agent_ctx.py --watch"` before starting another; stop a duplicate by PID, never `pkill -f`. E6 agent 1 finished at 158k (bare id `a6c9502e21259276e` when the watcher restarts).

**ON RESUME** (2026-12-09 10:00, orchestrator session 64031615, concluded on the owner's "finisci con queste due sottosessioni poi concludi"). **Pair 1 of wave 18 done**: (M6) merged 8f7dcbb and (V9) merged 15966e8, each with the gate on main 14/14 (after V9: 976 sim + 763 client + 51 net; reference values unchanged); bookkeeping done for both (HISTORY reports, LESSONS three entries, `righe` 1214 / 1448, 10.8 $ / 22.4 $, ROADMAP / ROADMAP2 ✅, report copies `18-M6-report.md` / `18-V9-report.md`, worktrees and branches removed). **No agent runs, no watcher.** `perf.py --no-build --base last --record --plot` run alone after V9 (answer in HISTORY "Closing of wave 17"): **the sim tick is +19-21 % since wave 16, Movement +50 % (E5's steering / congestion, more than the +13 % E5 measured)**: a movement perf pass is due before or inside E6. **Next, when the owner says so**: pair 2 of wave 18 = **E6 ∥ I4** (file sets into `rules-wave18.md` pair 2, prompts `.claude/prompts/18-E6-sent.md` / `18-I4-sent.md` from the briefs in `docs/roadmap2/track-*.md`); then E3 ∥ E4, I6a ∥ V14. Open follow-ups: M6 coordinated attack (needs E6's group pace, fits E6's brief), one upkeep number per blueprint, V9 cloud rings overhead and waves at ×64 replay speed.

**ON RESUME** (2026-12-09 08:45, orchestrator session 64031615, after the owner's `/clear` and "continua"). **(M6) agent 1** CHECKPOINTed at about 158k (tree clean at dc41e6c: steps 1-3 done = baseline, FAF rules, df25f03 area commands, dc41e6c engineer attack-move; suites not run since). **(M6) agent 2** CHECKPOINTed at about 162k (1d440c1: e5260e9 toggles (six kinds, blueprint `Toggles` on 48 units, `UnitStore.ToggleOff`; no Weapon toggle; one condition each in six systems outside the file set), 1d440c1 factory assist as a Guard order + `FactoryEditCommand`; suites not run as a whole). **(M6) agent 3** CHECKPOINTed at about 162k (c7a394b: fuzz kinds (also M5's two never fuzzed), scenario verbs `area` / `toggle` / `queue-edit`, 8 coverage keys, scenario `orders_automation` 10/10, docs; the 12 corpus entries moved only in the units sub-hash (the new saved array `UnitStore.ToggleOff`): rebless due, reference values expected unchanged). (M6) agent 4, the closer (Sonnet 5.5, about 91k) finished: **(M6) merged 2026-12-09 (8f7dcbb)**, merge gate on main 14/14 (976 sim + 752 client + 51 net, reference values unchanged, corpus reblessed for the units sub-hash only); bookkeeping done (HISTORY report, LESSONS "Tre liste parallele per una cosa sola", `righe` 1214, 10.8 $, ROADMAP / ROADMAP2 ✅, intel.md / strategic.md toggle lines, report copy `18-M6-report.md`, worktree and branch removed). **The owner (2026-12-09): "finisci con queste due sottosessioni poi concludi"**: after V9's merge, no new module (E6 ∥ I4 wait for the owner); `perf.py --no-build --base last --record --plot` once alone after V9. **(V9) agent 4** CHECKPOINTed at about 167k (4a52177: baked noise texture, far camera skips the copies, `water:copy` slot, the clock advanced, wake stamps; Debug build only; naval total off → on 5.82 → 8.13 ms at load < 1.3, the 13 ms target holds; archipelago switch-on not measured; an open bug: one naval shot at tick 43 drew no water nor effects). **(V9) agent 5** CHECKPOINTed at about 161k (aff0ba1: the tick-43 bug = `UpdateWake` pushed / popped projection and modelview on rlgl's one matrix stack inside `BeginMode3D`, swapping them on frames with wake stamps; fixed; b0d979d docs + the CLAUDE.md line; archipelago water 0.47 → 0.53 ms at load 1.5, budget met; naval numbers taken under load, to retake). **Running: (V9) agent 6** (prompt `.claude/prompts/18-V9-agent6-sent.md`, tag `w18v9-6403-r6`, Opus 5.5 xhigh, same worktree): screenshots, suites, GPU pairs at load < 1.5, shot list + bless, gate, report; a successor `18-V9-agent7-sent.md` from it + the note. Watcher `agent_ctx.py --watch 165000` with every finished id bare, `aa6ecafa7aecc7d80 a6c2831b57d7d8629 a2e3b7fb047109077 a46c668dc5fbc1eea` added and the closer `aad933b9863793e52=130000` (a background task of this session; on its alert send "CHECKPOINT now" by SendMessage to the named id without asking, then restart it with that id added bare). Perf rerun alone still open (no quiet moment yet).

**ON RESUME** (2026-12-09 08:35, orchestrator session efa7dfdd, before a `/clear` asked by the owner: "preparati per un clear"). **Wave 17 closed** (edace66; HISTORY "Closing of wave 17": nightly 20 pass / 3 fails explained; the 30 shot thumbnails reblessed on main; contact sheet `screenshots/wave17_sheet.png`). **Open from the closing**: rerun `python3 -I tools/test/perf.py --no-build --base last --record --plot` alone at the first quiet moment (no agent running) and write its answer into that HISTORY paragraph; from now on record a perf row after every merge (none was recorded in wave 17). **Running (two agents, pair 1 of wave 18)**, both background agents of this Claude process (their reports and the watcher's alert arrive in the new context after the `/clear`): **(M6) agent 1** (agent id `aa6ecafa7aecc7d80`, at 152k at 08:33: its CHECKPOINT is close; worktree `.claude/worktrees/agent-aa6ecafa7aecc7d80` (locked by `isolation: "worktree"`), branch `worktree-agent-aa6ecafa7aecc7d80`; prompt `.claude/prompts/18-M6-sent.md`, tag `w18m6-efa7-r1`, Opus 5.5 xhigh; its successor: `18-M6-agent2-sent.md` written from `18-M6-sent.md` like `18-V9-agent4-sent.md` was from agent 3's (tag `w18m6-<session>-r2`, the EXISTING worktree, no isolation, "State at hand-over" from its report, CTX-TAG pasted in the Agent prompt itself so `--self` works) + its handoff note) and **(V9) agent 4** (agent id `a6c2831b57d7d8629`, 66k at 08:33; prompt `.claude/prompts/18-V9-agent4-sent.md`, tag `w18v9-efa7-r4`, Opus 5.5 xhigh, worktree `.claude/worktrees/agent-adfdbe4d3d798f894`, no isolation; agent 3 CHECKPOINTed at about 150k at 80d06a4: staircase fixed, sky dome, distance LODs, `WaterSkyTests` 9/9; **the GPU budget is missed** (naval total 10.8 → 13.8 ms, archipelago water 1.44 ms vs 1.0) and `WaterSky.Advance` is never called: agent 4 does the perf pass first; a successor `18-V9-agent5-sent.md` from agent 4's prompt + the note). Finished, idle: V9 agents 2 `a0de742e4194ea2da` (152k) and 3 `a7254431319044237` (154k). Watcher PID 339714 (`agent_ctx.py --watch 165000` with the older finished ids bare): it watches both running agents at 165k and exits at its first alert; after an alert send "CHECKPOINT now" by SendMessage to the named id without asking, then start the watcher again in the background with every finished id added bare (`... --watch 165000 <finished ids> a0de742e4194ea2da a7254431319044237 adfdbe4d3d798f894 a716114315f1f1891 a3821b01e661e6dcf a72a9e8837e256a01 ab1191a6d63e4c795 a5364cda6d01629d6 a795573db95f16a74 a18442906fcf38f4a`); check `pgrep -af "agent_ctx.py --watch"` first, stop a duplicate by PID, never `pkill -f`. After each merge: HISTORY report, LESSONS, ledger `righe`, ROADMAP / ROADMAP2 ✅, `perf.py --record --plot`. Next pair after M6 ∥ V9: E6 ∥ I4 (file sets into `rules-wave18.md` pair 2 when they start).

**ON RESUME** (2026-12-09 08:15, orchestrator session 6e35cf0b, before a `/clear` asked by the owner: "preparati per un clear"). **(U5) merged** (c516caa; gate on main 14/14, 954 sim + 752 client + 51 net, reference values unchanged; bookkeeping 62c6fe5): **all eight modules of wave 17 merged**. **Wave 17 closing running**: `check.py nightly --record` (log `/tmp/claude-1000/s/200231740139/scratchpad/nightly-w17.log`; if gone, read the recorded run or rerun), then `--shotlist` → `screenshots/wave17_sheet.png` (compare with `wave16_sheet.png`), HISTORY "Closing of wave 17", wave 17 ✅ in "Waves at a glance" and ROADMAP2. **(V9) agent 1** CHECKPOINTed at the 200k cap (fddc52b: pure maths, switch, shaders, `PostFx.CopyColorDepth`, nothing wired; flag `--watersky`); **running: (V9) agent 2** (agent id `a0de742e4194ea2da`, at 121k already at 08:15: expect its CHECKPOINT soon; a successor `18-V9-agent3-sent.md` from `18-V9-agent2-sent.md` (tag `w18v9-<session>-r3`) + the handoff note; prompt `.claude/prompts/18-V9-agent2-sent.md`, tag `w18v9-6e35-r2`, Opus 5.5 xhigh, same worktree `.claude/worktrees/agent-adfdbe4d3d798f894`, no isolation). **Next: (M6) agent 1** after the nightly (prompt ready `.claude/prompts/18-M6-sent.md`, tag `w18m6-6e35-r1`, `isolation: "worktree"`, Opus 5.5 xhigh, description `[Ordini e automazioni (M6)] agent 1`; file set in `rules-wave18.md` pair 1; ledger purpose committed). Watcher `python3 -I tools/agents/agent_ctx.py --watch 165000 adfdbe4d3d798f894 a716114315f1f1891 a3821b01e661e6dcf a72a9e8837e256a01 ab1191a6d63e4c795 a5364cda6d01629d6 a795573db95f16a74 a18442906fcf38f4a` (bare ids = finished agents, ignored; every other agent watched at 165k; after an alert send CHECKPOINT at once and restart it with that id added). The watcher (PID 339714 at 08:15) and the nightly are background processes of this Claude process and survive a `/clear` (their notifications arrive in the new context): check `pgrep -af "agent_ctx.py --watch"` before starting another, and stop a duplicate by PID, never `pkill -f`. Its alert reaches the new context: send "CHECKPOINT now" by SendMessage to the agent id it names, without asking. Nightly at 08:15: `fuzz:5` exit 1 (check whether it is the known `overlap.ships` failure of seed 11 / E5 or new with U5; `fuzz replay` of the file in `/tmp/rts-fuzz/`).

**ON RESUME** (2026-12-09 08:10, orchestrator session 6e35cf0b, after the owner's `/clear` and "continua"). **(U5) agent 2** CHECKPOINTed at about 167k (tree clean at 5da0f01, 3 WIP commits: a26c9f6 ships' TMD (Galaxy slotless), Siren / Fatboy air staging, destroyers' AA priorities, deploying artillery (2 s), missile deflection `Strategic/MissileDeflection.cs` (Loyalist, Siren, carrier); 5da0f01 Cybran nuke stun 40 / 15 s, scenario `missile_deflection`, MaxWeapons blueprint test, docs); `check.py fast` not run after them. Follow-ups for the report: Fatboy torpedo (5th weapon slot), Galaxy interceptor speed, nuke stun spares ACUs / experimentals, Plan B and Loyalist death stuns. **Running: (U5) agent 3** (prompt `.claude/prompts/17-U5-agent3-sent.md`, tag `w17u5-6e35-r3`, Opus 5.5 effort high, same worktree, cap 200k, CHECKPOINT 165k): `check.py fast` and fixes, step-4 checks, the one re-baseline + `rebless.py`, `git merge main`, `check.py merge`, report. Watcher `python3 -I tools/agents/agent_ctx.py --watch 165000 a716114315f1f1891=165000 a3821b01e661e6dcf a72a9e8837e256a01 ab1191a6d63e4c795 a5364cda6d01629d6 a795573db95f16a74 a18442906fcf38f4a` (after a `/clear` start it again; on the alert send CHECKPOINT by SendMessage to agent id `a716114315f1f1891` without asking). **Running beside it, after the owner's yes: (V9) water and sky agent 1** (wave 18 opened early, HISTORY "Wave 18"; rules `.claude/prompts/rules-wave18.md`, prompt `.claude/prompts/18-V9-sent.md`, tag `w18v9-6e35-r1`, Opus 5.5 effort xhigh, own worktree `.claude/worktrees/agent-adfdbe4d3d798f894`, cap 200k, CHECKPOINT 165k; client only). The watcher above watches it too (an unlisted id is watched at the first number); after an alert start it again with the alerted id added bare. M6 starts after U5's merge (write its file set into `rules-wave18.md` pair 1).

**ON RESUME** (2026-12-09 07:46, orchestrator session f1f4ff1c, before a `/clear` asked by the owner: "preparati per un clear"; at 07:46 U5 agent 2 at about 118k, reporting to this session; the watcher is a background task of this session: after the `/clear` check it still runs (its alert arrives as a task notification), else start it again with the line below; on its alert send "CHECKPOINT now" by SendMessage to agent id `a3821b01e661e6dcf` at once, without asking. U5 agent 1 said its context started at ~115k: wrong, its transcript shows 35k at the first call; agent 1 spent 140k in 78 calls, about 7 minutes). **(M5) merged 2026-12-09 (72dcf5f)** after agent 4 (Sonnet 5.5, about 73k): merge gate on main 14/14 (937 sim + 752 client + 51 net; new reference values in the header above); bookkeeping done (HISTORY report, LESSONS 2026-12-09 three entries, `righe` 1062, 18.0 $, ROADMAP / ROADMAP2 ✅, report copy `17-M5-report.md`, worktree and branch removed). **LESSONS "Costi" realignment finished** (ab51f9b: the ten lessons from "Coordinamento" on at the 2026-12-08 photograph; the 2 $ area gap = four sessions outside the plan counted in other areas). **(U5) agent 1** CHECKPOINTed at about 172k (4f20aaa WIP: baseline, FAF census, Titan shield, Loyalist / Dragon Fly EMP, Cybran radar stealth, Mole cloak, Monkeylord field, jammers; the Fatboy torpedo needs more than `UnitStore.MaxWeapons` = 4: a follow-up). **Running: (U5) agent 2** (prompt `.claude/prompts/17-U5-agent2-sent.md`, tag `w17u5-f1f4-r2`, Opus 5.5 effort high, same worktree `.claude/worktrees/agent-a72a9e8837e256a01`, no isolation, cap 200k, CHECKPOINT 165k): ships' TMD, Siren staging, deploy flags, deflection, Cybran nuke EMP, checks, the one re-baseline, finish. Watcher `python3 -I tools/agents/agent_ctx.py --watch 165000 a3821b01e661e6dcf=165000 a72a9e8837e256a01 ab1191a6d63e4c795 a5364cda6d01629d6 a795573db95f16a74 a18442906fcf38f4a` (after a `/clear` start it again at once; on the first alert send CHECKPOINT by SendMessage without asking). A successor: `17-U5-agent3-sent.md` from `17-U5-agent2-sent.md` (tag `w17u5-<session>-r3`) + the handoff note.

**ON RESUME** (2026-12-08 23:00, session 24f34ce8, closed by the owner with the 5-hour window at 96 %). **LESSONS "Costi" realignment** committed in part by Costi agent 2 (CHECKPOINT at 166k): opening, measurement, all five tables and lessons 1-6 have today's numbers; **left**: the lessons from "Coordinamento" to the end (marked in the file), numbers ready in `.claude/prompts/costi16-data/notes.md` + agent 2's list: orchestrator share w14-17 28,9 / 27,8 / 26,1 / ~29 %, 1,1-1,4 $ per agent, all-in 16,4 / 16,1 / 13,0 $ per 1000 lines; "tetto" table row waves 14-17 (30 modules, 336,1 $, 31.589 lines, 10,6, 231 calls/1000, 110k/call, 0,046 $/call) + M5 agent 1's overrun (87 calls past CHECKPOINT, 6,16 $, ~1 $ more than a successor); windows ~2.100 lines; Fable now 12 %; Sonnet closers; tools A5-A8 9,0 $; owner sessions; ROADMAP2 estimate (9,8 $ modules, ~14 $ all-in). An unexplained 2 $ gap between Client and Infrastruttura in the area table. **(M5) agent 3** CHECKPOINTed (tree clean at faa30c6, worktree `.claude/worktrees/agent-ab1191a6d63e4c795`; handoff `.claude/handoff.md`): step 6 done (405772d smart_targeting scenario 9/9, pooled veterancy ledger; **7e82eb7 = the re-baseline**: 21:13 E49D31C5CBCE06EC "Player (Hard) after 11:13", bench 86E5F8C28145494D, golden 0x7232E7B10B347107, corpus 12/12 reblessed; faa30c6 OverkillAvoided in `required.txt`); perf +1-2 %, aimatrix nvn 86/96 finished, scenarios 32/32; fuzz mixed seed 11 fails at tick 150 on overlap.ships also on main (E5 follow-up). Left = step 7 only: `git merge main`, `arch.py review`, `check.py merge`, final commit, report. Successor `17-M5-agent4-sent.md` from `17-M5-agent3-sent.md` + that report. Then M5's merge, then U5.

**ON RESUME** (2026-12-08 22:20, orchestrator session 24f34ce8, after a `/clear` and "continua"). **Costi agent 1** CHECKPOINTed at 176k having written nothing into LESSONS.org; its analysis is saved in `.claude/prompts/costi16-data/` (`notes.md` + the ledger photograph of 20:45 UTC). **Running: Costi agent 2** (prompt `.claude/prompts/costi-onda16-agent2-sent.md`, tag `costi16-24f3-r2`, Opus 5.5, cap 200k, CHECKPOINT 165k: writes the chapter from those notes, no commit) and **(M5) agent 3** as below. Watcher `python3 -I tools/agents/agent_ctx.py --watch 165000 a7c9a226ebc2ab30b=165000 a8c5ac52b2c8ed3a0=200000 a85060697124a031d ab1191a6d63e4c795 a5364cda6d01629d6` (bare ids are ignored; every other agent is watched at the first number).

**ON RESUME** (2026-12-08 21:45, orchestrator session f310ee2d, after the owner's `/clear` and "continua", then "preparati per un clear"; at 21:45 M5 agent 3 at 82k, the Costi agent at 92k, both reporting to this session). **(M5) agent 2** CHECKPOINTed at 160k (tree clean at c5fe1fb = `git merge main` with A6, builds): steps 1-5 done (presets ee75cf2, veterancy 16d0fae, overkill acd627b, auto-Overcharge 2506bf4: right-click on the Overcharge order button; plus a fix of E13's `SaveMigrationCodecs.cs`: a damaged save with a bit-flipped enum name threw NullReferenceException, now `SaveFormatException`: a LESSONS entry at the merge). **Running: (M5) agent 3** (prompt `.claude/prompts/17-M5-agent3-sent.md`, tag `w17m5-f310-r3`, Opus 5.5, cap 200k, CHECKPOINT 165k, same worktree, no isolation): step 6 checks, the one re-baseline with `rebless.py`, step 7. **Running beside it: the LESSONS "Costi" realignment** (prompt `.claude/prompts/costi-onda16-sent.md`, tag `costi16-f310`, Opus 5.5, cap 200k, edits only `docs/LESSONS.org` from `* Costi` to the end in the main checkout, no commit: review its diff and commit it; do not edit LESSONS.org until it ends). Ledger fixed (8b2e4d7): A5's 823 lines, "Coordinamento wave 15 / 17" out of the wave table. Watcher `python3 -I tools/agents/agent_ctx.py --watch 165000 a7c9a226ebc2ab30b=165000 a8c5ac52b2c8ed3a0=172000 a85060697124a031d ab1191a6d63e4c795 a5364cda6d01629d6` (background task of this session; after a `/clear` start it again at once and send CHECKPOINT on the first alert). Successor of M5 agent 3: `17-M5-agent4-sent.md` from `17-M5-agent3-sent.md` + its report. When M5 finishes: `arch.py review`, merge, `check.py merge` (new reference values), bookkeeping; then **U5** (file set into `rules-wave17.md`).

**ON RESUME** (2026-12-08 21:50, orchestrator session 33626558, before a second `/clear` asked by the owner: "preparati per un clear"; the first block below was written at 21:45). **(A6) merged 2026-12-08 (f2e27ca)** after agent 3 (about 162k): merge gate on main 14/14 (921 sim + 752 client + 51 net; reference values unchanged; the first run died in 3 s on the build's "Internal CLR error" again, the re-run was clean); bookkeeping done (HISTORY report, LESSONS 2026-12-08 three entries, `righe` 1660, 12.4 $, ROADMAP / ROADMAP2 ✅, report copy `17-A6-report.md`, worktree and branch removed). **(M5) agent 1** CHECKPOINTed at **284k**, far past its 200k cap: the watcher fired at 180k during the owner's `/clear` and nobody sent the message, and the agent never stopped by itself (lesson: after a `/clear` restart the watcher at once, and send CHECKPOINT on the first alert). Its WIP: ee75cf2 presets (tested), 16d0fae veterancy (tested) + overkill avoidance and auto-OC plumbing (written past the cap, never built). **Running: (M5) agent 2** (agent id `a85060697124a031d`, prompt `.claude/prompts/17-M5-agent2-sent.md`, tag `w17m5-3362-r2`, Opus 5.5, cap 200k, CHECKPOINT 165k, same worktree `.claude/worktrees/agent-ab1191a6d63e4c795`, no isolation; **at 21:50 about 153k**, overkill avoidance now builds and passes, acd627b: its CHECKPOINT is near): build and review overkill first, then auto-Overcharge, checks, one re-baseline with `rebless.py` (told by message that A6 is merged: `git merge main` at its next safe point). Watcher `python3 -I tools/agents/agent_ctx.py --watch 165000 ab1191a6d63e4c795 a5364cda6d01629d6` (a background task of this session: it survives a `/clear` and its alert arrives as a task notification; if it is gone, start it again with this line). **On its alert, send the agent "CHECKPOINT now" by SendMessage at once, without asking the owner** (the agent prompt says so), then start agent 3 when the CHECKPOINT report arrives. A successor: `17-M5-agent3-sent.md` from `17-M5-agent2-sent.md` (agent 3, tag `w17m5-<session>-r3`) + the note. When M5 finishes: `arch.py review`, merge, `check.py merge` (new reference values: header above), bookkeeping. Then **U5** (its file set into `rules-wave17.md` when it starts). Open from A6: the E5 crush regression (walking experimentals walk around enemy columns), a fixed frame clock in `ShotCapture`, the never-fired keys `CongestionDetour` / `CongestionReplan`. LESSONS "Costi" realignment still due.

**ON RESUME** (2026-12-08 20:55, orchestrator session 5cdcc74f; the owner: "continua", then "preparati per un clear"). **Running**: **(A6) agent 3** (agent id `a5364cda6d01629d6`, prompt `17-A6-agent3-sent.md`, tag `w17a6-5cdc-r3`, Opus 5.5, cap 200k, same worktree `.claude/worktrees/agent-ac994eeba8ee5c880`, no isolation) and **(M5) agent 1** (agent id `ab1191a6d63e4c795`, prompt `17-M5-sent.md`, tag `w17m5-5cdc-r1`, Opus 5.5, cap 200k, worktree `.claude/worktrees/agent-ab1191a6d63e4c795`, branch `worktree-agent-ab1191a6d63e4c795`). Both started 20:42, both stopped at about 20:45 on the 5-hour usage limit (A6 had committed its `git merge main` = efe37a1, rebless next; M5 had no commit and no note yet) and were resumed with SendMessage at 20:52 (each told to keep `.claude/handoff.md` current). Watcher `agent_ctx.py --watch 170000 a5364cda6d01629d6=170000 ab1191a6d63e4c795=170000` + the stopped ids below as ignored (if it is gone after a /clear, start it again with the same line). After a /clear: the two agents report to the session that started them; if they cannot be reached (SendMessage by id fails) and they stop, a successor continues in the same worktree from its note (A6 agent 4 from `17-A6-agent3.md` + the note; M5 agent 2 from `17-M5.md` with `<WHO>` = the same worktree, no isolation). Next as below: A6 finishes → `arch.py review`, merge, `check.py merge`, bookkeeping, tell M5 to `git merge main` (its re-baseline then runs `rebless.py`); then M5 merge; U5 after M5.

**ON RESUME** (2026-12-08 17:05, orchestrator session b2d86b6f; **day closed by the owner**: "appena queste due sottosessioni finiscono concludi la giornata"). Nothing runs: no agent, no watcher. **(E5) merged 2026-12-08 (af58d30)** after agent 6 (Opus 5.5, about 155k): merge gate on main 14/14 (903 sim + 742 client + 51 net; the first run died in 1 s on an "Internal CLR error" of the build, the re-run was clean); **new reference values** (header above, `tools/test/reference.txt`): ai "WINNER: AI 1 (Normal) after 21:10" 738DCC1321784754, bench 4797DD69C615C6DB, golden 0xA248DFABFC5CF0A4; `WalkingShipOnLand` moved to `scenario-only.txt` (confirmed: `salem_ashore` fires it); bookkeeping done (HISTORY report, LESSONS 2026-12-08 four entries, `righe` 1190, 20.0 $, ROADMAP / ROADMAP2 ✅, report copy `17-E5-report.md`, `screenshots/e5/` copied, worktree and branch removed). **(A6)** agents 1-2 CHECKPOINTed (about 190k / 160k); worktree `.claude/worktrees/agent-ac994eeba8ee5c880` (branch `worktree-agent-ac994eeba8ee5c880`, locked), head 07f0478, tree clean: corpus, `rebless.py`, the thumbnail check (`--shotlist --compare` / `--bless`, 792 KB of thumbnails), the nightly line and most docs done; left: tolerances (`burning_base` close fails between two runs of the same code: 27.8 / 22 %), bless, second compare pass, broken-shader proof, `scenario.md`, rebless after merging main (E5 moved the reference values), merge gate, report. The lava "hang" was an orphaned child process. **Next, together (max 2 agents)**: **(A6) agent 3** from `.claude/prompts/17-A6-agent3.md` (fill `<session>` twice, save as `17-A6-agent3-sent.md`, paste it whole, same worktree, no isolation, model opus, description `[Corpus di replay e foglio delle scene (A6)] agent 3`) and **(M5) agent 1** from `.claude/prompts/17-M5.md` (`<REF>` and the pair lines already filled for A6; fill `<TAG>` (e.g. `w17m5-<session>-r1`) and `<WHO>` (agent 1, `isolation: "worktree"`, first step `git merge main`), save as `17-M5-sent.md`, description `[Mira intelligente, veterania e ACU (M5)] agent 1`). Watcher `python3 -I tools/agents/agent_ctx.py --watch 170000 <A6 id>=170000 <M5 id>=170000` followed by the stopped ids as ignored: `acfdb76b2428772ff aaed64efa181c4915 ac994eeba8ee5c880 a61da61384e346139 a705b723b08497251 a9503c3f0c384b472 a5591a79397490b1a a00472fbe7f06fd56 acabc31a245e4bb2e ab2a02f116c092664 a5b73d1f8a5693512 a7df215ce87cd069c`. When A6 finishes: `arch.py review`, merge, `check.py merge`, bookkeeping; M5's re-baseline then needs `rebless.py` (its prompt says so). U5 after M5 (its file set into `rules-wave17.md` when it starts). LESSONS "Costi" realignment still due.

**ON RESUME** (2026-12-08 afternoon, orchestrator session b2d86b6f; the owner: "continua"). Both running agents CHECKPOINTed and have successors. **(E5) agent 5** CHECKPOINTed at about 173k (WIP 6cdef49, tree clean): targets table in movebench (exit 1 on the accepted misses: gap6_200 overlap / stuck, twogap_200 alt), coverage events `CongestionDetour` / `CongestionReplan`, A2 scenario `choke_crowd`, the U4 naval defect fixed (ships circling a crowded goal now count as stuck), bench tick +4.8 %, `aimatrix nvn` / `hvn` seeds 1-6 against main (Hard 73 % ±7 → 64 % ±7, more games end, no army jammed: re-baseline, not a defect); fuzz `plausible` seeds 11 / 12 fail `overlap.ships` identically on main (an older defect). **Running: (E5) agent 6** (prompt `17-E5-agent6-sent.md`, tag `w17e5-b2d8-r6`, Opus 5.5, same worktree, no isolation): `wall_siege` (27/28 in `scenario all`), the coverage gate's `event:WalkingShipOnLand`, the `choke_crowd` wall line, the one re-baseline, `git merge main`, `check.py merge`, report. **(A6) agent 1** CHECKPOINTed at about 190k (WIP 2083c97, worktree `.claude/worktrees/agent-ac994eeba8ee5c880`, branch `worktree-agent-ac994eeba8ee5c880`): steps 1-3 done (corpus of 12 entries with facts and E12 sub-hashes, bench `corpus check|record`, `tools/test/rebless.py`, `ReplayCorpusTests` 14 in every tier, scenarios `experimental_clash` / `fa_units`, damage proof); its shot list run stalled at `lava_battle` (over 80 s at low CPU) and was stopped with it. **Running: (A6) agent 2** (prompt `17-A6-agent2-sent.md`, tag `w17a6-b2d8-r2`, Opus 5.5, same worktree, no isolation): step 4 thumbnail compare (check the lava stall first), step 5 wiring, step 6 docs and merge gate; reblesses the corpus after E5's merge. Watcher `agent_ctx.py --watch 170000 <E5 agent 6 id>=170000 <A6 agent 2 id>=170000` + the stopped ids as ignored (ids: `ListAgents`). Successors: E5 = `17-E5-agent7-sent.md` from `17-E5-agent6-sent.md`; A6 = `17-A6-agent3-sent.md` from `17-A6-agent2-sent.md`. When E5 finishes: `arch.py review`, merge, `check.py merge` (new reference values: header above, `<REF>` of `17-M5.md`), bookkeeping (LESSONS from its design errors), then **M5** beside A6. U5 after M5. LESSONS "Costi" realignment still due.

**ON RESUME** (2026-12-08, orchestrator session af13e6d9; the owner: "continua"). **(I10) merged 2026-12-08 (66bcb1b)** after agent 4 (Sonnet 5.5, about 107k; it reviewed and committed agent 3's unbuilt step 6, added a mixer warm-up); merge gate on main 14/14 (892 sim + 742 client; reference values unchanged); bookkeeping done (a476cae: HISTORY report, LESSONS 2026-12-08 two entries, `righe` 2234, 10.4 $, ROADMAP / ROADMAP2 ✅, report copy `17-I10-report.md`, worktree and branch removed). **Running**: **(E5) agent 5** (prompt `17-E5-agent5-sent.md`, tag `w17e5-af13-r5`, Opus 5.5 xhigh, cap 200k, CHECKPOINT 165k, worktree `.claude/worktrees/agent-a5b73d1f8a5693512`, no isolation; agents 3 / 4 CHECKPOINTed at about 128k / 157k: step 4 closed (lanes and a contact slide jam the 6-cell gap, dropped; gap6_200 0.93 / 2335 / 8: overlap and stuck targets missed, accepted), step 5 congestion done (053066d: `Congestion.cs`, detour region search, re-plan; it never fires in movebench because crowds compress instead of queueing: an open design error); left: step 6 (targets table, bench, **`aimatrix hvn` / `nvn` before the re-baseline: check.py fast moved the reference game to "AI 1 (Normal) after 21:10"**, A2 choke scenario, coverage, fuzz, screenshots, U4 naval defect, one re-baseline), step 7) and **(A6) agent 1**, started early beside E5 in the slot I10 freed (prompt `17-A6-sent.md`, tag `w17a6-af13-r1`, Opus 5.5 xhigh, `isolation: "worktree"`, cap 200k, CHECKPOINT 165k; file set in `rules-wave17.md` point 4: tests and tools only, the corpus reblessed after each merge that moves the reference values; the visual half = a thumbnail compare on V13's shot list). **Prepared for a `/clear` asked by the owner** ("preparati per un clear"): both agents keep running; their reports or CHECKPOINTs arrive as messages after the clear. Agent ids: E5 agent 5 `a61da61384e346139`, A6 agent 1 `ac994eeba8ee5c880` (its worktree path and branch: `git worktree list` after it starts). Watcher (a background task of this session: restart it after the clear) `python3 -I tools/agents/agent_ctx.py --watch 170000 a61da61384e346139=170000 ac994eeba8ee5c880=170000` followed by the stopped ids as ignored: `a705b723b08497251 a9503c3f0c384b472 a5591a79397490b1a a00472fbe7f06fd56 acabc31a245e4bb2e ab2a02f116c092664 a5b73d1f8a5693512 a7df215ce87cd069c`. On a CHECKPOINT the watcher fires at 170k: send the agent "CHECKPOINT now" by SendMessage, then the successor recipe below. A finished agent may keep re-sending its report while its own background jobs run: stop it with TaskStop once its report is in (I10 agent 4 did, 2026-12-08). A successor: E5 = `17-E5-agent6-sent.md` from `17-E5-agent5-sent.md` (agent 6 + its note, tag `w17e5-<session>-r6`); A6 = `17-A6-agent2-sent.md` from `17-A6-sent.md` ("You are agent 2", same worktree, no isolation, tag `w17a6-<session>-r2`). When E5 finishes: `arch.py review`, merge, `check.py merge` (new reference values: header above, `<REF>` of `17-M5.md`), bookkeeping (LESSONS from its design errors: soft separation compresses instead of queueing; a move in line of sight through a gap never solves; the dead `waiting` flag), then **M5** (`17-M5.md`: `<TAG>`, `<WHO>`, `<REF>`; pair text: M5 runs beside A6, not I10). U5 after M5 (its file set into `rules-wave17.md` when it starts). LESSONS "Costi" realignment still due.

**ON RESUME** (2026-12-03 02:40, orchestrator session 31c9e622; the owner: "continua"). **(U4) merged 02:25 (5d10cea)** after agent 6 (Sonnet 5.5, about 77k; its last commit's `Arch: balance` line named no area: amended to `Arch: testing` before the merge); merge gate on main 14/14 (891 sim + 729 client + 51 net); **new reference values** (header above and `tools/test/reference.txt`): 9:45 26FE5154191E11EE, bench AEFFCDBF59BDD446, golden 0xE261002A4463246A; bookkeeping done (c7bd510: HISTORY report, LESSONS 2026-12-03 two entries, `righe` 1391, cost 19.9 $, ROADMAP / ROADMAP2 ✅, report copy `17-U4-report.md`, `.claude/u4/` copied to the main checkout for U5, worktree and branch removed). **Running**: **(E5) agent 2** (agent id `a00472fbe7f06fd56`, prompt `17-E5-agent2-sent.md`, tag `w17e5-31c9-r2`, Opus 5.5, same worktree `.claude/worktrees/agent-a5b73d1f8a5693512` (branch `worktree-agent-a5b73d1f8a5693512`), no isolation; agent 1 (`a5b73d1f8a5693512`; its worktree was created at e8decd0 (wave 16), not at main: told by message to `git merge main` before reading) CHECKPOINTed at about 158k: steps 1-2 done (66016fa movebench, 8 scenarios with free-flow twins; main gap6_200 ratio 0.82, overlap 3528.6, 10 stuck), step 3 in progress (b7ce147: steering in `MovementSystem.Steering.cs`, worse than main so far; no suite run since); `src/Rts.Sim/Testing/MoveBench.cs` accepted outside the file set) and **(I10) agent 3** (agent id `acabc31a245e4bb2e`, prompt `17-I10-agent3-sent.md`, tag `w17i10-31c9-r3`, Opus 5.5, same worktree `.claude/worktrees/agent-a7df215ce87cd069c`, no isolation; agents 1-2 CHECKPOINTed at about 172k / 152k: steps 1-4 done up to WIP 9c588b5 (mixer, ducking, `perf-log audio:` line, live nuke check without underrun, audio.md section, adaptive music with `MusicDirector`, client suite 740 green); left: step 5 biome beds + `--audio-dump`, step 6 Settings rows, step 7 finish; told to CHECKPOINT at 130k if step 7 is not reached). Watcher `agent_ctx.py --watch 170000 a00472fbe7f06fd56=170000 acabc31a245e4bb2e=170000` + the stopped ids as ignored (`ab2a02f116c092664 a5b73d1f8a5693512 a7df215ce87cd069c a41dd0224349cb12b` and those listed below). A successor: E5 = `17-E5-agent3-sent.md` from `17-E5-agent2-sent.md` (the "You are agent" line = agent 3 + its note, tag `w17e5-<session>-r3`), description `[Movimento delle folle (E5)] agent N`; I10 = `17-I10-agent4-sent.md` from `17-I10-agent3-sent.md` (the "You are agent" line = agent 4 + its note, tag `w17i10-<session>-r4`; Sonnet 5.5 if only step 7 is left). When I10 finishes: `arch.py review`, merge, `check.py merge`, bookkeeping, then nothing of pair 3 starts until E5 is merged (M5 after E5: `17-M5.md`, `<REF>` = E5's new reference values). LESSONS "Costi" realignment still due.

**ON RESUME** (2026-12-03 02:30, orchestrator session 2b2e75a7; the owner: "continua"). **(I1) merged 02:14 (32c4af0)** after agent 3 (Sonnet 5.5, about 91k; agents 1-2 CHECKPOINTed at 165k / 152k); merge gate on main 14/14 (892 sim + 729 client + 51 net; reference values unchanged); bookkeeping done (b0ddacf: HISTORY report, LESSONS 2026-12-03 two entries, `righe` 1158, cost 7.5 $, ROADMAP / ROADMAP2 ✅, report copy `17-I1-report.md`, `screenshots/i1/`, worktree and branch removed). **Running**: **(U4) agent 6** = the finishing agent (agent id `a41dd0224349cb12b`, prompt `17-U4-agent6-sent.md`, tag `w17u4-2b2e-r6`, Sonnet 5.5 effort high, cap 150k, CHECKPOINT 130k, worktree `.claude/worktrees/agent-aa92f56c91b1833a4`, no isolation; agent 5 (`a4757f46b07646452`) CHECKPOINTed at about 155k after **the re-baseline e32a4c3**: AI match 17:19 3EB79CB389A1F22D → **9:45 26FE5154191E11EE**, bench → **AEFFCDBF59BDD446**, golden → **0xE261002A4463246A**; `SalvoShot` required; one naval overlap case skipped (handed to E5: an "Input from U4" paragraph in `17-E5.md`); left: README section, 4 Exceptions reasons, `FighterPass` from `ignored.txt` to `scenario-only.txt`, Monkeylord vs 2 Fatboys duel, merge gate, report) and **(I10) agent 1** (agent id `a7df215ce87cd069c`, prompt `17-I10-sent.md`, tag `w17i10-2b2e-r1`, Opus 5.5, `isolation: "worktree"`, cap 200k, CHECKPOINT 165k; worktree `.claude/worktrees/agent-a7df215ce87cd069c`, branch `worktree-agent-a7df215ce87cd069c`). **Prepared for a `/clear` asked by the owner at about 02:35** ("preparati per un clear"): both agents keep running; their reports or CHECKPOINTs arrive as messages after the clear. A successor: U4 = `17-U4-agent7-sent.md` from `17-U4-agent6-sent.md` (tag `-r7`) + its note; I10 = `17-I10-agent2-sent.md` from `17-I10-sent.md` (`<WHO>` = agent 2, same worktree, no isolation, tag `-r2`) + its note; description `[Fedeltà B: unità mobili (U4)] agent N` / `[Mixer e musica adattiva (I10)] agent N`. Watcher `agent_ctx.py --watch 170000 a41dd0224349cb12b=135000 a7df215ce87cd069c=170000` + the stopped ids (`a4757f46b07646452 ae12beb67d0c7fe22 a182ef31318c3361b` and those of the entry below) as ignored (a background task of this session: restart it after a clear). When U4 finishes: `arch.py review main <branch>`, merge, `check.py merge` (the new reference values: update the header values above and `<REF>` of E5 / M5), bookkeeping (as I1; LESSONS from its design errors; copy `.claude/u4/` to the main checkout for U5 before removing the worktree), then **E5** (`17-E5.md`: fill `<TAG>`, `<WHO>`, `<REF>`). After E5: **M5**. LESSONS "Costi" realignment still due.

**ON RESUME** (2026-12-03, orchestrator session bf3973e8; **day closed by the owner**: "finisci con le due sottosessioni dei due agenti attuali e poi concludi la giornata"). Nothing runs: no agent, no watcher. **(V6) merged 2026-12-03 (1eace09)**, bookkeeping done (HISTORY "Wave 17", `righe` 778, 11.4 $). **(U4)** agents 2-4 CHECKPOINTed (about 157k / 160k / 157k); worktree `.claude/worktrees/agent-aa92f56c91b1833a4`, head 9d461c5, tree clean: steps 1-6 done, every sim test fixed except `GoldenGameHash` (waits for the re-baseline), BalanceSheetTests green; left: full sim suite, `bomber_run` + E8 duel rows, trace `wall_siege` (relaxed to "at least 1 Lobo left", 5 of 8 lost, not traced), step 7 (after numbers, coverage keys, `scenario all`, the one re-baseline), step 8 (README section from `.claude/u4/readme_u4.md`, 4 old Exceptions reasons, merge gate, report). Cost so far 15.2 $. **Next: (U4) agent 5** from `.claude/prompts/17-U4-agent5.md` (only `<TAG>` to fill, twice, e.g. `w17u4-<session>-r5`; save as `17-U4-agent5-sent.md`, paste it whole, no isolation, model opus, description `[Fedeltà B: unità mobili (U4)] agent 5`). **(I1)** agent 1 CHECKPOINTed at about 165k; worktree `.claude/worktrees/agent-a5e177bb481f024ed` (branch `worktree-agent-a5e177bb481f024ed`), head c069f63, tree clean: step 2 done (top bar clock / speed / PAUSED in `UI/TopBar.cs`, dev numbers in the F8 overlay, hidden by default), step 4 in progress (control-group bar, `--ui-groups`, layout slots `Avatars` / `Groups` / `Players`) with **two client tests red** (`UiLayoutTests.PanelsAreOnScreenAndNeverOverlap`, `AppSettingsTests.OutOfRangeValuesAreClamped`). **Next: (I1) agent 2** from `.claude/prompts/17-I1-agent2.md` (same filling, description `[Barra superiore e avatar (I1)] agent 2`). Start both together (max 2 agents); watcher `python3 -I tools/agents/agent_ctx.py --watch 170000 <U4 id>=170000 <I1 id>=170000` followed by the stopped ids as ignored: `ab85911d002b44a49 a5e177bb481f024ed a5716129bbf832e32 afcc894e0c879faf1 ab9ab880bc27a5ded abdcf7c410a03300a aa92f56c91b1833a4 a75a3c285bef0d8cb`. When U4 finishes: `arch.py review main <branch>`, merge, `check.py merge` (new reference values: update the values quoted in the prompts of E5 / M5 / I10 through `<REF>`), bookkeeping (HISTORY report, LESSONS from its "Design errors" (agent 4 found three: fixed weapons with FAF's narrow firing tolerance, FAF ship accelerations vs our naval steering, 3D vision and the Novax orbit), `righe`, ROADMAP / ROADMAP2 ✅, report copy, copy `.claude/u4/` to the main checkout for U5 before removing the worktree), then **E5** (`17-E5.md`). After I1: **I10** (`17-I10.md`); after E5: **M5** (`17-M5.md`). Pair 2 / 3 templates, tags and file sets are ready. LESSONS "Costi" realignment still due.

**ON RESUME** (2026-12-02 17:00, orchestrator session 9efcf2d1; **day closed by the owner**: "fai finire questa sottosessione di sottoagente e poi concludi per oggi"). Nothing runs: no agent, no watcher. **Wave 17 pair 1 = U4 ∥ V6, both unfinished in their worktrees, each with its handoff note.** Both agents 1 reached 170k in about 9 minutes (mostly reading, LESSONS 2026-12-02) and CHECKPOINTed on the orchestrator's message. **(U4)** agent 1 CHECKPOINT at about 185k: WIP 10e19e4 (land T1-T2: 25 blueprints at FAF 3810 numbers, the DPS formula in `fidelity.py` / `BalanceSheetTests` counts salvos, beam pulses, rack reload; 9 Exceptions rows removed); fast tier red: reference match and golden hash (expected, re-baselined once at the end) and three sim tests not investigated (`CombatTests.TankVsTankFightEndsWithOneDead`, `AdjacencyTests.PowerGeneratorsNextToFactoryLowerItsBuildEnergyDemand`, `FaUnitsRosterTests.StatsKeepTheirRatiosToTheirKin`). Worktree `.claude/worktrees/agent-aa92f56c91b1833a4`. **Next: (U4) agent 2** from `.claude/prompts/17-U4-agent2.md` (only `<TAG>` to fill, twice, e.g. `w17u4-<session>-r2`; save as `17-U4-agent2-sent.md`, paste it whole, no isolation, description `[Fedeltà B: unità mobili (U4)] agent 2`). **(V6)** agent 1 CHECKPOINT at about 171k (93d0a16 sim pieces: `EffectKind.Beam`, `EffectEvent.Pos2`, `UnitView.WorkTarget` / `WorkPos`, `BeamEffectTests` 5), agent 2 (`17-V6-agent2-sent.md`, tag `w17v6-9efc-r2`) CHECKPOINT at about 160k: 38ffc43 client half (`BuildFxMath.cs`, `EffectsRenderer.Beam.cs` replacing `NoteBeamShot`, `EffectsRenderer.Build.cs`, `--buildfx on|off` on from Medium, `BuildFxMathTests` 8), 78a46d2 builder lights cap 16, docs commits (`arch.py check` green); GPU 50-builder scene 1080p lights on: 8.45 before → 7.06 V6 on / 6.09 off (noisy: U4 benches ran). Worktree `.claude/worktrees/agent-abdcf7c410a03300a`. **Next: (V6) agent 3** = the finishing agent, from `.claude/prompts/17-V6-agent3.md` (only `<TAG>` to fill; left: missing shots incl. 1080p, `--demo` GPU, CLAUDE.md `--buildfx` line, full suites + reference + bench hash, `git merge main`, `check.py merge`, shotlist, report). Start both together (max 2 agents), watcher `agent_ctx.py --watch 170000 <U4 id>=170000 <V6 id>=170000 abdcf7c410a03300a aa92f56c91b1833a4 a75a3c285bef0d8cb` (**list the stopped agents as ignored ids**: on 2026-12-02 a watcher fired at once on a CHECKPOINTed agent still "active" in the last 5 minutes). Merge V6 first if it finishes first (it does not move the reference values); U4 re-baselines them at its end. After pair 1, as in the ON RESUME below: pair 2 E5 ∥ I1 (file sets into `rules-wave17.md`, prompts not written), LESSONS "Costi" realignment due.

**ON RESUME** (2026-12-02 16:35, orchestrator session 4595f18d, before a `/clear` asked by the owner: "quando hai finito tutto preparati per un clear"). **Wave 16 closed** (afd7879, HISTORY "Closing of wave 16"): nightly 21 pass / 1 fail (`perf (A5)` units2000 Projectiles +34 % on unchanged sim code; `perf.py --no-build --base last` alone right after: clean); contact sheet `screenshots/wave16_sheet.png` from a second run (the first run gave every shot about 1.75× the GPU ms: a single run is no evidence); V7's lights cost 1.2-3.1 ms GPU in battle scenes (`--lights off` pairs); the E8 follow-up is closed (`aimatrix nvn` before / after E8: T3 41 → 36 %, within noise). ROADMAP header, "Waves at a glance" and ROADMAP2 section 9 updated. **Running since 16:31, wave 17 pair 1**: **(U4) agent 1** (agent id `aa92f56c91b1833a4`, prompt `.claude/prompts/17-U4-sent.md`, tag `w17u4-9c59-r1`, worktree `.claude/worktrees/agent-aa92f56c91b1833a4`, branch `worktree-agent-aa92f56c91b1833a4`) and **(V6) agent 1** (agent id `abdcf7c410a03300a`, prompt `17-V6-sent.md` with a "Lights cost" line added at 16:30 (also in the template `17-V6.md`), tag `w17v6-9c59-r1`, worktree `.claude/worktrees/agent-abdcf7c410a03300a`); both `isolation: "worktree"`, Opus 5.5, cap 200k, CHECKPOINT 165k, no sub-agents. Watcher `python3 -I tools/agents/agent_ctx.py --watch 170000 aa92f56c91b1833a4=170000 abdcf7c410a03300a=170000` (a background task of this process; if it is gone after the clear, start it again). On a CHECKPOINT: a successor `17-<M>-agent2-sent.md` from the template `17-<M>.md` (`<TAG>` e.g. `w17u4-4595-r2`, `<WHO>`, `<REF>`) + its handoff note, same worktree, no isolation, description `[Fedeltà B: unità mobili (U4)] agent 2` / `[Raggi di costruzione e armi a raggio (V6)] agent 2`. When one finishes: `arch.py review main <branch>`, merge, `check.py merge`, bookkeeping (HISTORY report, LESSONS design errors, `righe`, ROADMAP / ROADMAP2 ✅, report copy `17-<M>-report.md`, screenshots, worktree and branch removed). U4 re-baselines the reference values at its end (then update the header values above). **Next after pair 1**: pair 2 E5 ∥ I1 (`rules-wave17.md`: write its file sets when it starts; prompts not written yet), then M5 ∥ I10, U5 ∥ A6; LESSONS "Costi" realignment is due (a documentation agent while only one module agent runs). Pitfall: `pkill -f "agent_ctx.py --watch"` kills its own shell (exit 144): stop a watcher with TaskStop. Another `claude` process (cwd RTS, started 15:52) had written no transcript in this project at 16:10: probably an idle session of the owner, not a second orchestrator.

**ON RESUME** (2026-12-02 16:30, orchestrator session 9c59d6f2, before a `/clear` asked by the owner). **Wave 16: all nine modules merged.** **(A8) merged 16:00 (4e7b59a)** after a finishing agent (agents 1-3 CHECKPOINTed at 167k / 165k / 141k; agent 4 on Sonnet 5.5 at 96k); merge gate on main 14/14 (886 sim + 697 client + 51 net; reference values unchanged: E8's); bookkeeping done (HISTORY report, LESSONS 2026-12-02, `righe` 1334, cost 10.4 $, report copy `16-A8-report.md`, `screenshots/a8/`, worktree and branch removed). E8's `righe` corrected to 662 (only `src tests tools data` count). `perf.py --record --plot --client` on 994d1b0 recorded and committed: sim tick faster (units2000 -12 %), flags = units2000 Projectiles +31 % (E8, +0.06 ms) and client GPU 7.11 ms (+19 % vs the median of the last 3 rows: V7's lights, known; bloomup +0.1 ms). **Running at the clear**: `check.py nightly --record` (started 16:20, ~12 min; log `/tmp/claude-1000/-run-media-marco-RTS/9c59d6f2-8965-4ca4-b42f-91b316c0f6c8/scratchpad/nightly-w16.log`; its result is also recorded by `--record`: if the log is gone, read the recorded run or rerun it). **Next, in order**: (1) the nightly result (a red wall-clock line: rerun alone with `--only`); (2) `--shotlist` (CLAUDE.md "Shot list") → `screenshots/wave16_sheet.png`, Read only the sheet, compare with `screenshots/wave15_sheet.png`; (3) HISTORY "Closing of wave 16" (after the A8 report; the nightly, the sheet, the perf row above, ROADMAP2 section 9 numbers moved: 74 required coverage keys; `aimatrix nvn` after E8 78 / 96 finished, 21 / 76 lopsided stalled, roster use 32 %); mark wave 16 ✅ in ROADMAP "Waves at a glance" and ROADMAP2; (4) optional follow-up of E8 (`AiTechTests` seed 4 land T2 moved): `aimatrix nvn` tech line on 7856736 (A8 before E8, has `aimatrix`; a detached scratch worktree) vs main; (5) **wave 17 pair 1 = U4 ∥ V6**: rules `.claude/prompts/rules-wave17.md` written (pairs 2-4: E5 ∥ I1, M5 ∥ I10, U5 ∥ A6, file sets to write when each starts); prompts ready **`17-U4-sent.md`** (tag `w17u4-9c59-r1`) and **`17-V6-sent.md`** (tag `w17v6-9c59-r1`), templates `17-U4.md` / `17-V6.md` (`<TAG>`, `<WHO>`, `<REF>`); launch both with `isolation: "worktree"`, model opus, the whole prompt pasted, descriptions `[Fedeltà B: unità mobili (U4)] agent 1` and `[Raggi di costruzione e armi a raggio (V6)] agent 1`; tags already in `purposes.json` (also `Coordinamento wave 17`); watcher `agent_ctx.py --watch 170000 <ids>`. A successor gets `17-<M>-agentN-sent.md` from the template + its note. (6) LESSONS "Costi" realignment is due after wave 16 (data stop at 2026-11-18): a documentation agent, when only one module agent runs (max 2 agents). Pitfall: `pkill -f "agent_ctx.py --watch"` kills its own shell (exit 144): stop a watcher with TaskStop.

**ON RESUME** (2026-12-02 15:30, orchestrator session 9c59d6f2; the owner: "continua"). The machine rebooted after 03:45: E8 agent 3 stopped at about 137k (not a CHECKPOINT; 3dbd262: Novax test fixed, coverage keys in `required.txt`, docs, duels, screenshots; left: perf, `git merge main`, merge gate, re-baseline, report), A8 agent 1 had CHECKPOINTed at about 167k (b8e01d3: steps 1-2, records + record points, `AiIntentTests` 4, hash unchanged). The old scratchpads are gone (E8 perf log, A8's main copy `.../7fc4016e.../scratchpad/base`: its worktree entry pruned). **Running since 15:28**: **(E8) agent 4** = the finishing agent (prompt `16-E8-agent4-sent.md`, tag `w16e8-9c59-r4`, Sonnet 5.5, cap 150k, CHECKPOINT 130k, same worktree `.claude/worktrees/agent-a90db90bb8f1e91d5`, no isolation) and **(A8) agent 2** (prompt `16-A8-agent2-sent.md`, tag `w16a8-9c59-r2`, Opus 5.5, cap 200k, same worktree `.claude/worktrees/agent-ae815ade7d91237e9`, no isolation; left: step 3 `aimatrix`, 4 snapshot view + privacy, 5 overlay, 6 finish). Watcher `agent_ctx.py --watch 170000 <E8>=135000 <A8>=170000`. After E8: `arch.py review`, merge, `check.py merge` on main, bookkeeping, then tell A8 to `git merge main` (new reference values). Then A8's merge and the closing of wave 16 as below. **(E8) merged 15:36 (23a1634)**: agent 4 finished at about 77k; merge gate on main 14/14 pass in 3:27 (the first try died on the transient "Internal CLR error"); 881 sim + 690 client + 51 net; **new reference values** (NEXT STEPS updated): 17:19 3EB79CB389A1F22D, bench 2705716EAA7586E5, golden 0x66D745C49DD96E86; bookkeeping done (HISTORY report, LESSONS, `righe` 662, cost 10.7 $, report copy `16-E8-report.md`, `screenshots/e8/`, worktree and branch removed). `perf.py --record --plot` after E8 skipped (A8 running): do it at the wave closing. **(A8) agent 2 CHECKPOINTed at about 165k** (2e8db18 `aimatrix` + 7856736 nightly NvN on `aimatrix --worker`; `check.py fast` green); **(A8) agent 3 running since 15:37** (prompt `16-A8-agent3-sent.md`, tag `w16a8-9c59-r3`, same worktree, no isolation; first step `git merge main` with E8; left: step 4 snapshot view + privacy, 5 overlay + shots, 6 finish; told to CHECKPOINT after step 5 if over 130k). A successor = `16-A8-agent4-sent.md` from the agent 3 prompt + its note.

**ON RESUME** (2026-12-02 03:30, orchestrator session 7fc4016e; the owner: "continua"). **(I3) merged 03:23 (cfc9d08)** after agent 3 (about 129k: the "missing" screenshots of agent 2 were a zsh word-split error; fixed the Gameplay tab overflow and the bar width at 500 units); merge gate on main 14/14 pass in 5:28 (874 sim + 690 client + 51 net; reference values unchanged); bookkeeping done (HISTORY report, LESSONS 2026-12-02: per-unit native calls, fixed-height Settings panels; `righe` I3 1147, cost 9.6 $; ROADMAP / ROADMAP2 ✅; report copy `.claude/prompts/16-I3-report.md`; screenshots `screenshots/i3/`; worktree and branch removed). **Running, pair 5 = E8 ∥ A8** (rules file `rules-wave16.md` pair 5 written, tag `Intenzioni dell'IA (A8)` in `purposes.json`): **(E8) agent 2** since 03:20 (prompt `16-E8-agent2-sent.md`, tag `w16e8-7fc4-r2`, agent id `a9efc0fa783dbe1dd`, worktree `.claude/worktrees/agent-a90db90bb8f1e91d5`, no isolation; agent 1 CHECKPOINTed at 170k with 7afd900 (air step moved into `MovementSystem.Air.cs`, no behaviour change) + WIP 2ca5904 (`AirRole`, runs, passes, gunship hover; built, never run; `CoverageListsTests` red until the four keys are listed)); **(A8) agent 1** since 03:29 (prompt `16-A8-sent.md` from `16-A8.md`, tag `w16a8-7fc4-r1`, agent id `ae815ade7d91237e9`, `isolation: "worktree"`; acceptance fixed in the prompt: hash on = off, AI stage +5 % at most, `aimatrix nvn` ≤ 12 lines, privacy test, overlay shots; A8 tunes nothing, so a CHECKPOINT gets a successor as usual). **(E8) agent 2 CHECKPOINTed at about 152k (03:32)**: abd8a06 + 59395b6 (air groups in `AssignGroup`, bomber Attack orders take the order target, altitude layers, `AirFlightTests` 6, scenario `bomber_run`, keys in `scenario-only.txt` for now); red: `NovaxTests.AntiAirNeverTargetsOrDamagesIt` (cause unknown); reference match on 2ca5904 = 18:18 224A57B848831D65. **(E8) agent 3 running since 03:34** (prompt `16-E8-agent3-sent.md`, tag `w16e8-7fc4-r3`, agent id `aaafbba7ac6dadc4f`, same worktree). Watcher `agent_ctx.py --watch 170000 ...` (default 170k for every active agent). A successor gets `16-<M>-agentN-sent.md` (E8 from `16-E8.md`, A8 from `16-A8.md`) + its handoff note, same worktree, no isolation. After each: `arch.py review`, merge, `check.py merge`, bookkeeping. E8 re-baselines the reference values at its end. **Then the closing of wave 16** (`check.py nightly --record`, `--shotlist` contact sheet vs `screenshots/wave15_sheet.png`, HISTORY "Closing of wave 16", `perf.py --record --plot --client` on a quiet machine) and LESSONS "Costi" (due after wave 16).

**ON RESUME** (2026-12-02 03:10, orchestrator session 2cce8c27, before a `/clear` asked by the owner: "preparati per un clear che hai il contesto alto"). **(M7) merged 03:02 (b19e8f3)** after agent 3 (about 141k; its own `check.py merge --base main` had 2 lines red: `ReplayTests.BackwardSeeksOnAFortyMinuteReplayAreInstant`, a timing test that passes alone and failed under load, and arch review, which it fixed). Bookkeeping done and committed (HISTORY report, LESSONS 2026-12-02: prop change log null after a load, display state outside `StateHash`; `righe` M7 740, cost 12.7 $; ROADMAP / ROADMAP2 ✅; report copy `.claude/prompts/16-M7-report.md`; screenshots `screenshots/m7/`). **Done before the clear (03:15):** the merge gate on main after M7 passed (14 pass, 0 fail; 874 sim + 631 client + 51 net; reference values unchanged); M7 worktree and branch removed; **(E8) agent 1 running since 03:15** (agent id `a90db90bb8f1e91d5`, prompt `16-E8-sent.md`, tag `w16e8-2cce-r1`, `isolation: "worktree"`, cap 200k, CHECKPOINT 165k; a successor gets `16-E8-agent2-sent.md` from `16-E8.md` + its handoff note, tag `-r2`, same worktree, no isolation; E8 re-baselines the reference values once at its end). Watcher `agent_ctx.py --watch 170000 adceb671a3b547fd2=170000 a90db90bb8f1e91d5=170000` (restart it after the clear if it is gone). **Open for the next session:** (4) **(I3) agent 2 is running** (agent id `adceb671a3b547fd2`, prompt `16-I3-agent2-sent.md`, tag `w16i3-2cce-r2`, worktree `.claude/worktrees/agent-a034da6fefb52b5a2`, branch `worktree-agent-a034da6fefb52b5a2`, no isolation; left: selection brackets, health bars + "Always show health bars", `Cursors.Reset()`, docs, finish). Its report or CHECKPOINT arrives as a message; a successor gets `16-I3-agent3-sent.md` built from `16-I3-agent2-sent.md` + its handoff note (tag `-r3`, same worktree, no isolation). When I3 is finished: `arch.py review`, merge, `check.py merge`, bookkeeping (HISTORY, LESSONS, `righe`, ROADMAP / ROADMAP2 ✅). (5) `perf.py --record --plot --client` after M7 / I3 only on a quiet machine (no agent running): skipped after M7 for that reason. (6) After I3 and E8: **A8** (no prompt yet: `docs/roadmap2/track-A-ai-tests.md` section A8; its acceptance rule, WORKFLOW 2026-11-16), then the closing of wave 16 (`check.py nightly --record`, `--shotlist` contact sheet vs `screenshots/wave15_sheet.png`, HISTORY "Closing of wave 16") and LESSONS "Costi" (due after wave 16). Follow-ups noted: the `ReplayTests` seek timing test fails under load (consider a looser ratio or the `soak` category); `cpu:hud:topbar` 0.32 → 0.46 ms unexplained (check at I1).

**ON RESUME** (2026-12-02 02:55, orchestrator session 2cce8c27; the owner: "continua"). **(V7) merged 00:54 (cca0544)**; `check.py merge` on main 14/14 pass (first try: the transient "Internal CLR error" in the build); bookkeeping done (HISTORY report, LESSONS 2026-12-02: GL entry points loaded on first use, scene depth in a renderbuffer; `righe` V7 1194, cost 10.8 $; worktree and branch removed). `perf.py --record --plot --client` on main (ed5324d): sim stages within noise (faster), client GPU 4.99 → 6.91 ms vs the A5 row of 2026-12-01 15:40: V7 effects +0.83, `postfx:resolve` +0.4 (the soft-particle depth copy, open: a depth texture in PostFx), lit water +0.16, terrain +0.45; `cpu:hud:topbar` 0.32 → 0.46 ms not explained (not V7; check at I1). **Pair 3 = M7 ∥ I3** (I3 beside M7, one sim + one client agent; then **E8 ∥ A8**, ROADMAP2's pair; rules file `rules-wave16.md` updated, tag `Feedback nel mondo (I3)` in `purposes.json`). **Running since 02:55**: **(M7) agent 3** (prompt `.claude/prompts/16-M7-agent3-sent.md`, tag `w16m7-2cce-r3`, worktree `.claude/worktrees/agent-a157240a7b0c8d27b`, no isolation, cap 250k, CHECKPOINT 215k) and **(I3) agent 1** (`16-I3-sent.md`, tag `w16i3-2cce-r1`, `isolation: "worktree"`, cap 200k, CHECKPOINT 165k). Watcher `agent_ctx.py --watch 170000 ad6e63f58b07fda16=220000 a034da6fefb52b5a2=170000`. **(I3) agent 1 CHECKPOINTed at about 158k (03:10)**: steps 1-3 done, WIP fc65827 (order overlay `Rendering/OrderOverlay.cs`, `UI/OrderGlyphs.cs`, build ghosts, rally line, Shift queues, `Budget` cap, hook `--ui-orders x,z`) + 779745d (context cursors `UI/Cursors.cs`, hook `--ui-cursor KIND|all`), `InWorldFeedbackTests` 45; its "starts at about 100k" was wrong: the transcript starts at 38k, the reading phase fills the rest. **(I3) agent 2 running since 03:12**, prompt `16-I3-agent2-sent.md`, tag `w16i3-2cce-r2`, same worktree `.claude/worktrees/agent-a034da6fefb52b5a2`, no isolation (left: brackets, health bars + option, docs, finish); watcher `--watch 170000 ad6e63f58b07fda16=220000 adceb671a3b547fd2=170000`. A successor gets `16-<M>-agentN-sent.md` from its handoff note, same worktree, no isolation. After each: `arch.py review`, merge, `check.py merge`, bookkeeping, `perf.py --record --plot --client`.

**ON RESUME** (2026-12-02 00:30, orchestrator session 19598556; the owner: "continua"). Bookkeeping of M8, U1, V11 done (HISTORY reports, LESSONS 2026-12-01: armour table, null arrays on old saves, key scopes; `righe` M8 836 / U1 731 / V11 717; report copies `.claude/prompts/16-*-report.md`; worktrees and branches removed, also the merged `owner/*` branches; CLAUDE.md line for the V11 keys and `--cinematic`). Re-paired the rest of wave 16: **V7 ∥ M7** (prompts `.claude/prompts/16-V7.md`, `16-M7.md`; rules block `rules-wave16.md` updated: pair 2 files, wave 16 merges), then **I3 ∥ E8**, then **A8** (so the client modules V7 and I3 never run together). Tags `Effetti illuminati (V7)`, `Completamento dell'intel (M7)` in `purposes.json`. **Running since 00:08**: **(V7) agent 1** (prompt `.claude/prompts/16-V7-sent.md` pasted whole, tag `w16v7-1955-r1`, `isolation: "worktree"`, Opus 5.5 xhigh, cap 200k, CHECKPOINT 165k, worktree `.claude/worktrees/agent-a1725e64215d38e91`) and **(M7) agent 1** (`16-M7-sent.md`, tag `w16m7-1955-r1`, worktree `.claude/worktrees/agent-a157240a7b0c8d27b`); both created from 6ac16e5, their first step is `git merge main`. Watcher `agent_ctx.py --watch 170000 a1725e64215d38e91=170000 a157240a7b0c8d27b=170000`. If one CHECKPOINTs: a successor `16-<M>-agent2-sent.md` (tag `-r2`) from its handoff note, same worktree, no isolation. **(V7) agent 1 CHECKPOINTed at about 170k (00:20)**: WIP abf275d (light grid, `Lights.cs`, `lights` shader chunk in terrain / strata / water / unit / wreck / tree shaders, `--lights`, `--light-stress`; no tests, no measurement yet); **(V7) agent 2 running since 00:22**, prompt `16-V7-agent2-sent.md`, tag `w16v7-1955-r2`, same worktree, no isolation; next one `-agent3-sent.md`, tag `-r3`. **(V7) agent 2 CHECKPOINTed at about 150k (00:30)**: 71b0e8c (`LightGridTests` 7, `DamageFx.cs` + `DamageFxTests` 13 + panel char, `--damage`, lit smoke, rendering.md section; client 626/626; lights +0.33 ms GPU at 1080p); **(V7) agent 3 running since 00:32**, prompt `16-V7-agent3-sent.md`, tag `w16v7-1955-r3` (left: soft particles, trails, debris, dust / spray, the finish; told to finish rather than start one more effect). **(M7) agent 1 CHECKPOINTed at about 181k (00:22)**, about 15 % of the code: WIP cc1c1b9 (jammer blueprint fields, the UEF SCU `RadarJammer` enhancement at FAF numbers, build time 450 = own scaling for `docs/balance/` "Exceptions"; not built); **(M7) agent 2 running since 00:26**, prompt `16-M7-agent2-sent.md`, tag `w16m7-1955-r2`, same worktree, no isolation, **cap raised to 250k (CHECKPOINT 215k)**: fragmentation sensitivity high (determinism, saves, snapshot in one design). Watcher `agent_ctx.py --watch 170000 aa068733a5944a614=220000 a460860eb8fec57a7=170000`. **(M7) agent 2 CHECKPOINTed at about 205k (00:41)**: steps 2-5 written, b8b05c0 (jamming `JammerSystem.cs`, identification `Identification.cs` + `BlipView.Bp`, prop fog memory `PropFog.cs`, client blip icons and `WreckFogMemory` pass-through, keys `JammerActive` / `ContactIdentified` / `PropRemembered`, scenario `radar_jammer`, `IntelCompletionTests` 7, docs); sim suite 871 pass / **3 red** (`SaveCoverageTests.EveryBlueprintIndexFieldIsRemapped`, `VectorMathTests.SimSourceUsesNoNumericsVectorMaths`, `EnhancementTests.EveryCombinationIsAGeneratedVariant`); client / net suites, bench and merge gate not run. **Not continued tonight (owner)**: next session start **(M7) agent 3** from `.claude/prompts/16-M7-agent3.md` (fill `CTX-TAG`; same worktree, no isolation, cap 250k, CHECKPOINT 215k). After both: merge one at a time (`arch.py review`, `check.py merge`), bookkeeping, then **close the day** (the owner at 00:33: "finisci con queste due sottosezioni poi concludi", then "io dico solo le sessioni non i moduli"): only the two agents now running (V7 agent 3, M7 agent 2) finish; no successor agent tonight: a module they leave unfinished stays in its worktree with its handoff note for the next session; a finished one is merged. I3 ∥ E8 after V7 and M7.

**ON RESUME** (2026-12-01 end of day, session fbdfc896). **Wave 16**: merged **(M8) lobby rules fd8e57b**, **(U1) blueprint schema v2 fafd82d**, **(V11) camera 7855068** (BAR-style zoom default per the owner, recentre / keep-under-cursor in Settings → Gameplay, Ctrl+wheel tilt 5-89°, End reset, Ctrl+F follow, F3 / `--cinematic` director). `check.py merge` on main after all three: 14/14 pass, reference values unchanged. Follow-ups: M8 spawn options, AI retries restricted builds, track I greys restricted units + no-rush HUD; U1 data values come with U4, new-array defaults on old saves have no general rule (design error, open); V11 no 1080p shot, no CLAUDE.md line for `--cinematic`, `KeyBindingTests` failure hangs the client run (open). **Next: V7 (lit effects) then M7 ∥ I3, E8 ∥ A8**; the owner should try the new zoom first.

**ON RESUME** (2026-12-01 17:00, session 8c012465). **Wave 15 is complete.** The perf false flags were fixed (dbeac65, Sonnet agent): a stage flags only at >= 5 % of the tick, > +10 % and > 0.05 ms; the nightly line runs `perf.py --base last` (the commit of the newest history row, interleaved); proof: two runs of the same code clean, a +20 % Movement spin flagged by name. Nightly 21 pass + `perf (A5)` now PASS on main. Contact sheet `screenshots/wave15_sheet.png`. **Next: wave 16** (ROADMAP2), V11 starting with the owner's wheel-zoom fix.

**ON RESUME** (2026-12-01 16:20, session 8c012465). **Wave 15 closing run**: `check.py nightly --record` 21 pass / 1 fail in 11:47; the fail is `perf (A5)`: `units2000 Transport +112 %` (0.059 → 0.125 ms) with nothing in the sim changed; two reruns of `perf.py --no-build` alone flag `armies8 Projectiles` +59 / +81 % (0.054 → 0.098 ms) while the big stages are 6-20 % *faster* than the recorded rows: comparing against history rows (not interleaved) + a 0.02 ms floor gives false flags on small stages. Open: raise the floor (e.g. a share of the tick) or flag only interleaved `--base` runs; decide before calling wave 15 closed. Contact sheet `screenshots/wave15_sheet.png` vs `v13_sheet.png`: same scenes, burning base shows the U3 / M3 structures and wrecks, naval close GPU 6.9 → 10.4 ms (others within ±1.5 ms).

**ON RESUME** (2026-12-01 15:45, orchestrator session 8c012465; the owner: "continua"). **(A5) merged 15:40 (9ac40b2)** after agent 3 (about 104k): `perf.py` flags a stage on the per-stage p50 (> +10 % and > 0.02 ms), the three loads run on 4 sim threads (16 threads gave ~30 % spread); noise proof: run A stages within ±3.2 %, run B big stages within ±7.6 %, nothing flagged; run C (+20 % Movement spin, scratch only) flagged `Movement` on units2000 / armies8; first rows of `docs/perf/history.csv` + `history.png`. `check.py fast` on main green (first try died with an internal CLR error in the build, transient; retry 4 pass). Report copy `.claude/prompts/15-A5-report.md`. After each merge: `perf.py --record --plot --client` on a quiet machine, commit the csv and png. Owner, 2026-12-01: wheel zoom must recentre the camera on the cursor point: first item of V11 (ROADMAP2 wave 16). **Next: the wave 15 closing** (`check.py nightly --record`, `--shotlist` contact sheet vs `screenshots/v13_sheet.png`).

**ON RESUME** (2026-11-30 16:46, orchestrator session e5779552; the owner at 16:00: "fai finire queste due sottosezioni poi concludi il lavoro della giornata"). **Nothing is running; the day is closed.** **(A7) merged 16:37 (0f1cc07)** after three agent runs (agents 1-3 each at about 157k): merge gate on main 14 pass, 0 fail in 5:17 (the first run on main has no `.claude/test-runs/sim-durations.json`, so the shards fall back to the source count; rerun of `sim tests` with the measured weights 3:01, the `ReplayTests` shard alone 3:00); reference values unchanged; tests 841 sim (+3 soak, nightly only) + 594 client + 51 net. HISTORY report, LESSONS 2026-11-30 (the `expect dead` entry closed, shard weights), fragmentation row, `righe` 950, ROADMAP2 ✅, worktree and branch removed, report copy `.claude/prompts/15-A7-report.md`. Cost A7 10.2 $ (10.7 $ / 1000 lines). Open follow-ups from A7: split `ReplayTests` or shorten its 40-minute recording (the seek test, 126 s in the gate, now bounds the sim suite); a `ScenarioTests` unit test that `dead X` with X never spawned fails. **(A5) is not finished**: agent 2 CHECKPOINTed at about 127k (WIP 8277ab8 in `.claude/worktrees/agent-a6549e1cd4f0f26a2`, clean tree; `perf.py` runs end to end, its noise proof failed on per-stage averages of the short loads: next, flag on p50). **Next, when the owner says so: (A5) agent 3**, prompt `.claude/prompts/15-A5-agent3-sent.md` (written, `<BESIDE>` filled for a start alone; paste it whole, no isolation, `model: "opus"`, cap 150k, CHECKPOINT 130k, watcher `agent_ctx.py --watch 135000 <id>=135000`; it must run alone: its timings need a quiet machine; its `git merge main` meets A7's `check.py` changes, the `perf (A5)` line is the only shared line). Then the merge of A5 (orchestrator; no reference value changes; `perf.py --record` rows on its final commit), then the wave 15 closing (`check.py nightly --record`, now with `ai seeds` and the perf line; the contact sheet with `--shotlist`, compared with `screenshots/v13_sheet.png`).

**ON RESUME** (2026-11-30 15:40, orchestrator session e5779552, after a `/clear` of fdf56e82 in the same process; the owner: "continua"). **Pair 4 of wave 15 is running since 15:33**: **(A7) agent 1** (prompt `.claude/prompts/15-A7-sent.md` pasted whole, tag `w15a7-e577-r1`, `isolation: "worktree"`, Opus 5.5 xhigh, cap 200k, CHECKPOINT 165k, worktree `.claude/worktrees/agent-a42ee0fb2925752c5`) and **(A5) agent 1** (`15-A5-sent.md`, tag `w15a5-e577-r1`, Opus 5.5 xhigh, cap 150k, CHECKPOINT 130k, worktree `.claude/worktrees/agent-a6549e1cd4f0f26a2`); both from main bc76889, `<REF>` = the reference values at the top (U3's). A5 changes only the `perf (A5)` line of `check.py`; A7 owns the rest of it. Watcher `agent_ctx.py --watch 135000 a42ee0fb=170000 a6549e1c=135000`. Both measure timings: the orchestrator runs nothing heavy beside them. If one CHECKPOINTs: its successor `15-<M>-agent2-sent.md` (tag `-r2`) from its note, same worktree, no isolation. **(A7) agent 1 CHECKPOINTed at about 157k (15:40)**: WIP 8381e49 (baseline, `TestWorld.cs` + forwards, 4 helper tests, `expect ... dead X` needs X to have existed: `emp_stun.txt` had never checked its line); **(A7) agent 2 running since 15:41**, prompt `15-A7-agent2-sent.md`, tag `w15a7-e577-r2`, same worktree, no isolation (left: full sim suite after the forwards, step 3 rewrites, step 4 seeds / time / duration report, step 5); next one `-agent3-sent.md`, tag `-r3`. **(A5) agent 1 CHECKPOINTed at about 137k (15:45**, told by message: past its 130k): WIP 3f47904 (baseline; `StageStats` prints per-stage avg / p50 / p95, bench hash unchanged; `tools/test/perf.py` 527 lines written but never run end to end; `test_perf.py` 10 tests green); **(A5) agent 2 running since 15:47**, prompt `15-A5-agent2-sent.md`, tag `w15a5-e577-r2`, same worktree, no isolation; next one `-agent3-sent.md`, tag `-r3`. Both agents 1 believed an agent starts at about 105k: the transcripts say 43k at the first call, the rest is the reading phase. **(A7) agent 2 CHECKPOINTed at about 157k (15:52)**: WIP 370118d (20 tests on `TestWorld`, 19 files 3959 → 3843 lines; 12 `slow` traits; MapGenerator and `BackwardSeeks` timings as same-run ratios, seeks also capped at 200 re-simulated ticks), 65b1ba6 (`check.py` trx files, top-20 durations after the summary, sim shards skip `Category=soak`); its seek-ratio measuring run was stopped by message; **(A7) agent 3 running since 15:55**, prompt `15-A7-agent3-sent.md`, tag `w15a7-e577-r3` (left: full sim suite, seek ratio calibration, step 4b AI seeds, step 5); next one `-agent4-sent.md`, tag `-r4` (the finish fits a Sonnet 5.5 agent at effort high if 4b is done). Watcher now `agent_ctx.py --watch 135000 a790cc00=170000 a6f36aec=135000 <finished ids in full>` (ignored ids must be written in full: only `id=tokens` takes a prefix). **Owner, 16:00: "fai finire queste due sottosezioni poi concludi il lavoro della giornata"**: (A7) agent 3 and (A5) agent 2 finish their own run, then the day closes and no new agent starts; a module that finishes is merged, one that CHECKPOINTs gets its successor prompt written (not started) and its state here. **(A5) agent 2 CHECKPOINTed at about 127k (16:30)**: WIP 22c4cf8, 8277ab8 (`perf.py` runs end to end: three loads, `--base`, `--client`, `--record`, `--plot`; the load check refused twice under A7's load; the `perf (A5)` line of `check.py` runs `perf.py --no-build --wait 300` alone after build-rel (A7 keeps the placeholder: whichever merges second merges that line cleanly); docs written; `arch.py check` red only until `docs/perf/history.csv` exists). **Its noise proof failed on averages**: units2000 / armies8 Movement -18.9 / -13.1 %, Economy +17 %, Path +11.6 % between two builds of the same code (ai8 within ±4 %): next, flag on the per-stage p50. **Next for A5: agent 3**, prompt `.claude/prompts/15-A5-agent3-sent.md` (written, not started: fill `<BESIDE>` with what runs beside it, or "nothing runs beside you" if it starts alone, which its timings need; tag `w15a5-e577-r3`, no isolation, Opus 5.5, cap 150k). Whichever finishes is merged by the orchestrator; neither changes a reference value. After both: the wave 15 closing (`check.py nightly --record`, the contact sheet with `--shotlist`, compared with `screenshots/v13_sheet.png`).

**ON RESUME** (2026-11-30 15:50, orchestrator session fdf56e82, ready for a `/clear`; the owner at 15:15: "appena finisce la sessione del sottoagente preparati per un clear"). **Nothing is running.** **Pair 3 of wave 15 is merged**: **(V13)** at 03:20 (41bb80f, 3 agent runs; merge gate 13 pass + the wall-clock seek test red under load, alone 300 ms against <= 300; sheet `screenshots/v13_sheet.png`) and **(U3)** at 15:20 (c5fe9a8, 5 agent runs, the last on Sonnet 5.5 cut once by the 5-hour limit at 04:00 and resumed at 15:10; **re-baselined**: the reference values at the top of these NEXT STEPS are U3's: AI match "after 17:14" 41B477ED7B90694F, golden 0x1699CEDB9C2144A7, bench C10EAB4A3178289A unchanged); merge gate on main after U3: 14 pass, 0 fail in 3:44; tests 837 sim + 594 client + 51 net. HISTORY reports, LESSONS 2026-11-30 (four entries: crack look per biome, `expect by` before the spawn, a coverage key on a rare event, approach at 0.9 × range), fragmentation rows, `righe` (V13 572, U3 1082), ROADMAP2 ✅, worktrees and branches removed, report copies `.claude/prompts/15-V13-report.md` / `15-U3-report.md`. Cost: V13 10.9 $ (19.1 $ / 1000 lines), U3 14.8 $ (13.7 $ / 1000 lines). U3's final empty commit carried `Arch: balance` (not an area): amended to `testing` by the orchestrator before the merge. Open follow-ups: track A (no Guard finishes in the AI matrix, `order:Guard:finished` now scenario-only; seed 42 of `ai 30 512` normal vs hard has no winner at 30:00; no AI builds a nuke; the 1.5M-energy missile), U4 (mobile drift, T3 sonars, UEF T2 → T3 shield upgrade, Novax build rate, upgrade build rates in code), the next V13 pass (`burning_base` mid / far and `experimentals` far frame no base, desert dirt patches, tundra blue ambient, no air battle in the shot list). **Next, when the owner says so: pair 4 A7 ∥ A5** (prompts `15-A7.md`, `15-A5.md`: fill `<TAG>`, `<WHO>`, `<REF>` = the reference values above; A7 now carries a paragraph "Inputs from pair 3" (the seek test at its limit, `AiReachesTech2` on one seed, the `expect by` runner check); A5 cap 150k, watcher `<id>=135000`; both measure timings: run nothing else beside them), then the wave 15 closing (`check.py nightly --record`, the contact sheet with `--shotlist`, compared with `screenshots/v13_sheet.png`).

**ON RESUME** (2026-11-30 02:45, orchestrator session fdf56e82, after a `/clear` of 2cb4ee13 in the same process; the owner: "continua"). **(V13) merged 03:20 (41bb80f)** after three agent runs (agent 3 finished at about 164k): merge gate on main 13 pass + the wall-clock `BackwardSeeksOnAFortyMinuteReplayAreInstant` red under U3's load, alone 300 ms against a limit of 300 (green at the edge: a follow-up for A7); HISTORY report, LESSONS 2026-11-30 entry, fragmentation row, `righe` 572, ROADMAP2 ✅, report copy `.claude/prompts/15-V13-report.md`, sheet `screenshots/v13_sheet.png` looked at, worktree and branch removed. **(U3) agent 2** (tag `w15u3-fdf5-r2`) CHECKPOINTed at about 147k (03:00): WIP 0b9d869 (group 4b intel: 14 radar / sonar / omni / stealth ids, SupCom names, the tests groups 3-4b broke, Duke / Disruptor / Mavor muzzle velocity × √2 for our gravity), ad101a7 (step 5: storages, fabricators, factories, air staging T1, gateway); fidelity medians mass 22.2 → 0.0 %, health 26.5 → 0.0 %, range 12.0 → 7.7 %, DPS 45.5 → 35.0 %, shield health 38.8 → 0.0 %; 8 sim tests still on old factory / fabricator numbers; `GoldenStateHash` now 0x1699CEDB9C2144A7, AI match "after 17:14" 41B477ED7B90694F (for the one re-baseline). **(U3) agent 3** (tag `w15u3-fdf5-r3`) CHECKPOINTed at about 151k (03:20): 135ce24 the 8 tests read the new numbers from the blueprints, 3feca77 docs (balance README "Structures at FAF 3810 (U3)"); `BalanceSheetTests` green (24 outliers, 32 before); `ai 30 512` normal vs hard seed 42 12:07 → no winner at 30:00, seed 7 none → 16:07, seed 3 15:21 → 21:12, no nukes; bench hash unchanged. **(U3) agent 4** (tag `w15u3-fdf5-r4`) CHECKPOINTed at about 160k (03:50): scenarios fixed (`scenario all` 21/21: `eco_priority` +2 pgens, `silo_assist_nuke` checks at 2400 / 2600, `wall_siege` 8 Lobos + 12 Strikers), `order:Guard:finished` moved to `scenario-only.txt` with a Lobo guard in `silo_assist_nuke` (on main it fired once in 438 matrix guards; with U3 half as many units die), the re-baseline 0de0688 ("after 17:14" 41B477ED7B90694F, golden 0x1699CEDB9C2144A7, bench unchanged), main merged (ba00950); merge tier 13 pass, sim tests red on `AiReachesTech2OnFixedSeed` (FAF T2 factory step 2300 BT) and the wall-clock seek test. **(U3) agent 5 is running since 03:55** (prompt `15-U3-agent5-sent.md` pasted whole, tag `w15u3-fdf5-r5`, Sonnet 5.5 effort high, cap 150k: the AiTech test from measured seed times, a README bullet, merge tier, final commit, report; an Opus agent takes over if it ends with STOPPED). The 5-hour limit cut it at about 04:00 (41k, nothing committed); resumed by SendMessage at 15:10 (same session). The context watcher was stopped by Claude Code for low memory and not restarted (the agent measures itself). A7 ∥ A5 wait for the U3 merge: both measure timings, and U3's AI matches and merge tier load the machine. Watcher `agent_ctx.py --watch 135000 <u3>=170000 <v13>=170000` plus the finished agents' ids, ignored. If one CHECKPOINTs: its successor `-agent<N+1>-sent.md` (tag `-r<N+1>`) from its note, same worktree, no isolation. Whichever finishes is merged by the orchestrator; U3 re-baselines, so if V13 merges second it takes main's `tools/test/reference.txt`. After both: A7 ∥ A5, then the wave 15 closing. A new session without the agent ids: read each worktree's `.claude/handoff.md` and start a fresh agent there (WORKFLOW "Usage limits").

**ON RESUME** (2026-11-30 02:40, orchestrator session 2cb4ee13, ready for a `/clear`: nothing is running, after a `/clear`; the owner: "continua", then "avviali" for U3 ∥ V13). **(E2) merged 02:26 (c6a5c96)** after five agent runs (agent 5 on Sonnet 5.5, effort high: 72k, 7 minutes): merge gate on main 14 pass, 0 fail in 4:02, reference values unchanged; HISTORY report, LESSONS 2026-11-30 (three entries), fragmentation row, `righe` 760, ROADMAP2 ✅, worktree and branch removed, report copy `.claude/prompts/15-E2-report.md`, screenshot `merge-e2-2048.png` looked at. **Pair 3 of wave 15 is running**: **(U3) agent 1** (prompt `15-U3-sent.md` pasted whole, tag `w15u3-2cb4-r1`, `isolation: "worktree"`, Opus 5.5 xhigh, cap 200k, CHECKPOINT 165k) and **(V13) agent 2** (prompt `15-V13-agent2-sent.md`, tag `w15v13-2cb4-r2`, no isolation, worktree `.claude/worktrees/agent-a007e9c21cf42a1d9`). (V13) agent 1 CHECKPOINTed at about 155k (its reading phase cost 114k): WIP b19871e, db4399c, 47b219a: shot list file (10 scenes × close / mid / far), parser + sheet layout with 5 tests, the per-shot capture in a child client; left: the driver that runs the children and builds `sheet.png`, then palettes, biome presets, finish. **(V13) agent 2 CHECKPOINTed at about 155k**: WIP 5708414, 7449f34 (main ef5b9b5 merged in): `--shotlist` works (driver `ShotList.Run.cs`, `OUT/sheet.png` + `OUT/shots.txt`, 30 shots in about 2 minutes), `data/visual/shotlist.txt` final, palette rule `UnitMaterials.Tone` (UEF navy-grey + white panels, Cybran gunmetal + red; materials on only), desert cracks `TerrainStrataRules.Crack(biome)` (not yet seen on a sheet); densest shot 9.40 ms GPU (budget 13); full suites not run since agent 1. **Next for V13: agent 3** with `.claude/prompts/15-V13-agent3-sent.md` (written, not started: replace `NEXT` in its tag `w15v13-NEXT-r3` with the new session's first 4 characters, paste it whole, no isolation; left: biome exposure / grading / sun presets, a sheet, docs, merge gate, report). **(U3) agent 1 CHECKPOINTed at about 174k** (passed its 165k cap; the watcher fired at 172k and a message stopped it): WIP 36d36f9 defences, f2cab5b strategic, 7404a7d shields, worktree `.claude/worktrees/agent-aab754fa2af11a3d7`; no test run after groups 3-4a (`BalanceSheetTests` exceptions and a golden save fixture to re-record expected), AI match moved to "after 27:06" 3618F76067755BF7 (re-baseline at the end). **Next for U3: agent 2** with `.claude/prompts/15-U3-agent2-sent.md` (written, not started: `NEXT` in its tag `w15u3-NEXT-r2` → the new session's first 4 characters, paste it whole, no isolation; left: fast tier and fixes, intel, economy and factories, checks + the one re-baseline, finish). The two successors (U3 agent 2, V13 agent 3) may start together. **Owner, 02:50: "appena finiscono queste due sottosessioni preparati per un clear"**: no new agent starts in this session and no merge is done here; the fresh session starts V13 agent 3 and handles U3 as below. Watcher `agent_ctx.py --watch 135000 <u3>=170000 <v13>=170000`. If one CHECKPOINTs: its successor `-agent<N+1>-sent.md` (tag `-r<N+1>`) from its note, same worktree, no isolation. U3 re-baselines the reference values once; whichever merges second takes main's `tools/test/reference.txt`. After both: A7 ∥ A5 (prompts `15-A7.md`, `15-A5.md`; A5 cap 150k), then the wave 15 closing (`check.py nightly --record`, the contact sheet with `--shotlist`).

**ON RESUME** (2026-11-29 20:07, orchestrator session c4026182, after a `/clear` of 9857cca8 in the same process; the owner: "continua"). **Agent 3 of (M2) and agent 3 of (E2) are running since 20:06**, the prompts `15-M2-agent3-sent.md` / `15-E2-agent3-sent.md` pasted whole (tags `w15m2-9857-r3` / `w15e2-9857-r3`), no isolation, in the worktrees named below; watcher `agent_ctx.py --watch 135000 <m2>=170000 <e2>=170000`. If one CHECKPOINTs: its successor `-agent4-sent.md` (tag `-r4`) from its note. **(E2) agent 3 CHECKPOINTed at about 158k (20:18)**: WIP 201a712 (step 4 part 1: per-sector labels in `NavGraph`, flat regions / portals, `_terrainOk` gone, byte-bounded goal-field cache, cell budget in batches of 16; bench hash unchanged; Save / Persistence / AI match / `scale` not yet run on it; worst path tick 7.8 → 15.1 ms to fix by batch size); **(E2) agent 4 running since 20:20**, prompt `15-E2-agent4-sent.md`, tag `w15e2-c402-r4`; next one `-agent5-sent.md`, tag `-r5`. **Owner, 20:21: "dopo queste due sessioni di sottoagenti concludi la giornata"**: (M2) agent 3 and (E2) agent 4 finish their own run, then the day closes and no new agent starts; a module that finishes is merged, one that CHECKPOINTs gets its successor prompt written (not started) and its state here. **(M2) merged 20:24 (c0be18f)** after three agent runs: merge gate 13 pass + the wall-clock `BackwardSeeksOnAFortyMinuteReplayAreInstant` red under E2's load, green alone; reference match re-baselined to "after 19:05" 174D7B99374A87B7 (`tools/test/reference.txt`), bench and golden hash unchanged; HISTORY report, fragmentation row, `righe` 1057, ROADMAP2 ✅, worktree and branch removed, report copy `.claude/prompts/15-M2-report.md`. **(E2) agent 4 CHECKPOINTed at about 157k (20:36)**: WIP d894682 (load fix: a `[NoSave]` budget initialiser does not run after a load, now an `ExpandedBudget` getter; the portal struct renamed `Port` so pre-E2 saves drop it; `SolveBatch` 64, worst bench path tick 7.2-7.4 ms; `ScaleProbe` nav rows), a7bceec, 0553f8f (docs, DEV_GUIDE row), main with M2 merged in; Save / Persistence / Path / Nav / Fuzz / Replay 156/156, AI match 19:05 174D7B99374A87B7 = main's, bench unchanged; **both memory targets met**: nav 15.2 / 56.0 / 202.4 MB at 1024 / 2048 / 4096 (before 23 / 90 / 353), save 2.83 / 8.59 / 31.50 MB. **The day is closed (owner, 20:21): nothing is running.** **Next, when the owner says so: (E2) agent 5, the finish**, prompt `.claude/prompts/15-E2-agent5-sent.md` written, not started: replace `NEXT` in its tag `w15e2-NEXT-r5` with the new session's first 4 characters, paste it whole into the Agent call, no `isolation`, worktree `.claude/worktrees/agent-a4ed2697686096238`; class low (150k), the work is checks and a report: `model: "sonnet"`, `effort: "high"` fits (WORKFLOW "Lifecycle" step 3), an Opus 5.5 agent takes over if a check fails for a cause that is not obvious. Left for it: `savebench 8 1024 2` / `8 256 2` main vs branch, the full suites and the merge gate (not run on 0553f8f), final commit, report. Then the merge (orchestrator), then U3 ∥ V13, then A7 ∥ A5. Whichever finishes is merged by the orchestrator (merge checks, `arch.py review`, ROADMAP / ROADMAP2 / HISTORY); the second to merge takes main's `tools/test/reference.txt` (M2 re-baselines). After both: U3 ∥ V13, then A7 ∥ A5.

**ON RESUME** (2026-11-29 19:40, orchestrator session 9857cca8; the owner: "continua"). **Pair 2 of wave 15 is running**: **(M2)** economy priorities (prompt `.claude/prompts/15-M2-sent.md`, CTX-TAG `w15m2-9857-r1`) and **(E2)** nav data for big maps (`15-E2-sent.md`, `w15e2-9857-r1`), Opus 5.5, cap 200k, each in its own worktree under `.claude/worktrees/`: agent 1 of each CHECKPOINTed (M2 at 170k, step 2 half done, does not build yet, `agent-afd2fdd4600ce3563`; E2 at 190k, step 1 done, `agent-a4ed2697686096238`); **agent 2** of each runs (prompts `15-M2-agent2-sent.md` / `15-E2-agent2-sent.md`, tags `-r2`, the whole prompt pasted into the call). The owner then: "dopo queste due sessioni dei sottoagenti [...] fai quello che devi fare poi voglio fare un clear": these two sessions finish, no further agent is started in this session; a module that finishes is merged, one that CHECKPOINTs gets its successor prompt written (not started) and its state written here. **(M2) agent 2 CHECKPOINTed at 158k (20:10)**: steps 1-3 and the coverage part of 4 done (WIP 6106195, b42ddba, 6821ae4; builds, 7 new tests in `EcoPriorityTests` pass, fast tier not re-run); the one allowed re-baseline is proven but not committed (High defaults: AI match "after 19:05" 174D7B99374A87B7; all-Normal defaults give exactly 19:04 CD52065C4911E8AF); left: snapshot breakdown + `UnitView` priority, scenario `eco_priority`, docs, re-baseline commit, bench pair, merge gate, report. **Next for M2: start agent 3 with `.claude/prompts/15-M2-agent3-sent.md` pasted whole into the Agent call** (written, not started; no `isolation`, it works in `.claude/worktrees/agent-afd2fdd4600ce3563`). **(E2) agent 2 CHECKPOINTed at 157k (20:15)**: steps 2-3 and the occupancy log done (WIP c71aa86, f6a7b8c; reference values unchanged, fast tier green, nav + save tests 137/137); left: step 4 compaction (nav memory at 2048 is about 160 MB against 100 MB: the core of the work), the nested-`Par` setup build, `ScaleProbe` column, `savebench 8 1024 2` before / after, step 5. **Next for E2: agent 3 with `.claude/prompts/15-E2-agent3-sent.md` pasted whole** (written, not started; no `isolation`, worktree `.claude/worktrees/agent-a4ed2697686096238`). Both may start together (pair 2); M2 re-baselines the AI match, so whichever merges second takes main's `tools/test/reference.txt`. A new session without their ids: read each worktree's `.claude/handoff.md` and start a fresh agent there with the same prompt (WORKFLOW "Usage limits"). After both merge: U3 ∥ V13, then A7 ∥ A5.

**ON RESUME** (2026-11-29 15:10, orchestrator session f27341c9; the owner: "finisci con questi due agenti poi per oggi basta", meaning the agents running at 14:40). **Nothing is running; the day is closed.** Pair 1 of wave 15 is merged: **(I9)** at 14:46 (37ab118, 3 agent runs) and **(M4)** at 14:57 (6e5bc3a, 4 agent runs, re-baselined: the reference values above); merge gate on main after both: 14 pass, 0 fail in 3:54; HISTORY reports, LESSONS 2026-11-29 (three entries), fragmentation rows, `righe` (I9 2265, M4 795), ROADMAP2 ✅; worktrees and branches removed; report copies `.claude/prompts/15-I9-report.md` / `15-M4-report.md`; M4's FAF data script kept as `tools/balance/m4_weapon_data.py`, its duel diff as `docs/balance/duels-m4.txt`. Cost: M4 12.3 $ (15.4 $ / 1000 lines), I9 9.8 $ (4.3 $ / 1000 lines), this session about 5 $; the window from 13:56 was not cut. Open follow-ups: I9's in-game synthesis time on an idle machine (one thread 1696 ms on idle, budget 1689 ms: at the edge); track U fills the target priorities M4 left (list in HISTORY "(M4)"); missile `TurnRate` is "verify"; T1 artillery now beats T1 tanks in the duel matrix (full splash + friendly damage off, FA rules; balance is track U / A). **Next, when the owner says so:** pair 2 **M2 ∥ E2** (prompts `15-M2.md`, `15-E2.md`; `<REF>` = the reference values at the top of these NEXT STEPS, now M4's), then U3 ∥ V13 (U3 may start: M4 is merged), then A7 ∥ A5.

**ON RESUME** (2026-11-29 14:08, orchestrator session f27341c9 on Opus 5.5, after a `/clear`; the owner: "continua"; the window was almost unused: first call of the day 13:56). **Running since 14:05: pair 1 of wave 15, (M4) agent 1 ∥ (I9) agent 1**, prompts `.claude/prompts/15-M4-sent.md` (tag `w15m4-f273-r1`) and `15-I9-sent.md` (tag `w15i9-f273-r1`), each in its own worktree `.claude/worktrees/agent-<id>` (branches `worktree-agent-<id>`, created from a stale origin 6ac16e5: step 1 merges local main); the Agent call passes only the CTX-TAG line and "read the sent file whole". Watcher `agent_ctx.py --watch 135000 <m4>=170000 <i9>=170000`. If one CHECKPOINTs or a limit cuts it: WIP commit in its worktree, then a fresh agent in the same worktree (no isolation). **(M4) agent 1 CHECKPOINTed at 156k at 14:13** (WIP 6b2817e step 1, e63a79e step 2a: fields with defaults = today, falloff / friendly spare, `Combat/DamageOverTime.cs`; untested since 2a); **(M4) agent 2 running since 14:15**, prompt `15-M4-agent2-sent.md`, tag `w15m4-f273-r2`, same worktree `agent-af25959f5c42e5285`; **(M4) agent 2 CHECKPOINTed at about 150k at 14:24** (WIP 12450a2: step 2 done, defaults = today proven by `check.py fast`, reference values unchanged, bench 2.34 → 2.16 ms); **(M4) agent 3 running since 14:26**, prompt `15-M4-agent3-sent.md`, tag `w15m4-f273-r3` (steps 3-5: FA data, coverage, scenario, the one re-baseline, finish). **(M4) agent 3 CHECKPOINTed at about 157k at 14:36** (WIP f6cfe63 FA weapon data in 59 blueprints, 5150e18 data tests + 4 coverage keys required; AI seed 42 now "after 19:04" CD52065C4911E8AF, not yet re-baselined; 153 of 486 duel cells moved > 0.10, all area weapons: full splash, T1 artillery spares friends); **(M4) agent 4 running since 14:38**, prompt `15-M4-agent4-sent.md`, tag `w15m4-f273-r4` (scenario, re-baseline, finish); next one: `-agent5-sent.md`, tag `-r5`. **(I9) agent 1 CHECKPOINTed at about 176k at 14:16** (past its 165k without noticing; told by message, WIP a728a5d: harness `AudioMetrics` / `SoundChecks` / `AudioDump` + `--audio-dump`, all 95 buffers within their rules; client suite not run, harness tests not written); **(I9) agent 2 running since 14:18**, prompt `15-I9-agent2-sent.md`, tag `w15i9-f273-r2`, same worktree `agent-a19a45648cd85f8f2` (watcher threshold 165k for it). **(I9) agent 2 CHECKPOINTed at 152k at 14:29** (WIP b293ef6 harness tests, c3f8eda faction recipes + `SoundStyle`, 6aeccc7 unit responses + setting; synthesis 1299 → 1609 ms on one thread, +24 %); **(I9) agent 3 running since 14:31**, prompt `15-I9-agent3-sent.md`, tag `w15i9-f273-r3` (motion loops, then the finish); next one: `-agent4-sent.md`, tag `-r4`. **Owner, 14:33 and 14:40: "finisci con questi due agenti poi per oggi basta" / "io dico proprio quelli attivi ora, le loro sessioni attuali"**: the agents running at 14:40 ((M4) agent 4, (I9) agent 3) finish their own run and **no new agent starts today**, not even a successor after a CHECKPOINT. A module whose agent finishes it is merged by the orchestrator (merge checks, ROADMAP / ROADMAP2 / HISTORY); one that CHECKPOINTs keeps its WIP and note, and its next prompt (`-agent5-sent.md` / `-agent4-sent.md`) is written but not started. Pair 2 (M2 ∥ E2) only when the owner says so, with `<REF>` refreshed (M4 re-baselines).

**ON RESUME** (2026-11-29 14:05, orchestrator session 73dacba5; the owner: "fai solo le cose dell'orchestratore poi
fermati, non spawnare gli agenti, li spawniamo un'altra volta"). **Nothing is running; no agent was started.** The
briefs of wave 15 are written (HISTORY "Wave 15", the paragraph "Briefs of the other seven modules"): rules block
`.claude/prompts/rules-wave15.md`, prompts `.claude/prompts/15-M4.md`, `15-I9.md`, `15-M2.md`, `15-E2.md`, `15-U3.md`,
`15-V13.md`, `15-A7.md`, `15-A5.md`; purposes and wave 15 rows in `purposes.json`. **Next, when the owner says so**, in
this order, two agents at a time: (1) **M4 ∥ I9**, (2) **M2 ∥ E2**, (3) **U3 ∥ V13** (U3 only after M4 is merged),
(4) **A7 ∥ A5** (last: A7 rewrites tests every module touches). To start one: copy `15-<X>.md` to `15-<X>-sent.md`
and fill `<TAG>` (e.g. `w15m4-<session>-r1`, also in the `agent_ctx.py --self` line), `<WHO>` (the first-agent
paragraph of `14-M3-sent.md`, naming the pair partner) and `<REF>` (the reference values at the top of these NEXT
STEPS at that moment: after M4 or U3 they change); Agent call with `isolation: "worktree"`, `model: "opus"`,
description `[<purpose> (<X>)] ...` (the purpose names are the `[...]` tags in each prompt's commit lines); context
watcher `agent_ctx.py --watch 135000 <id>=170000` (A5: cap 150k, `<id>=135000`). Wave 15 closes after the last merge
with `check.py nightly --record` and the contact sheet (from V13 on: `--shotlist`).

**ON RESUME** (2026-11-28 23:35, orchestrator session 81fbe9e0). **(M3) merged 23:29 (2ec1484)** after four agent runs
(22:37-23:29, 14.7 $, 1,099 lines): HISTORY report, two LESSONS entries, fragmentation row, `righe` 1099, ROADMAP2 ✅,
the new reference values above (a305296). Merge gate on main 14 pass in 3:39; screenshot `merge-m3-pgen-chain.png`
looked at; worktree and branch removed; report copy `.claude/prompts/14-M3-report.md`. **Wave 14 closed (23:43):**
nightly 20 pass / 0 fail recorded, contact sheet `screenshots/wave14_sheet.png` (one follow-up for V13: the desert
cracked-mud stratum reads as tiles, HISTORY "Closing of wave 14"). The 03:47 CronCreate job was cancelled. **Nothing
is running.** Next, when the owner says so: wave 15 needs its briefs (ROADMAP2 "Wave 15": M4 ∥ a client module, M2 ∥ E2,
U3 ∥ I9, A7 ∥ A5, plus the first pass of V13), in a fresh window (done 2026-11-29: the ON RESUME above).

**ON RESUME** (2026-11-28 22:50, orchestrator session 81fbe9e0 on Opus 5.5, after a `/clear`; the owner: "continua";
the window from 22:00 was half used, 15.6 $ by 22:35). **Running: (M3) agent 1** since 22:48, alone (one agent makes
the half window last; no client agent of wave 15 yet, I9 has no brief). Agent 1 CHECKPOINTed at 173k after 11 min
(WIP 61fbc7e: death weapons from data, FAF values in 37 blueprints, chain queue, air crash bodies; steps 1-2 + part of 3).
Agent 2 (22:50-23:01) CHECKPOINTed at 155k: WIP cac6b1b (crash in the snapshot, client follows it, tests) and 3b56c0e
(wreck health, area damage on wrecks, reclaim by health). Agent 3 (23:03-23:13) CHECKPOINTed at 158k: WIP b4f3aaf..09fd997
(shots stopped by wrecks `WreckCover.cs`, rebuild credit, 5 coverage keys required, scenario `pgen_chain`, docs but
rendering.md; check.py fast red only on the expected docs gate / golden / AI reference). **Running since 23:15: (M3)
agent 4**, prompt `14-M3-agent4-sent.md`, tag `w14m3-81fb-r4`, NO isolation, same worktree (left: proof run, the one
re-baseline, 2nd AI seed, duelmatrix after, screenshots, rendering.md + `arch.py sync`, merge gate, report); next one:
`-agent5-sent.md`, tag `-r5`. The window was at 28.8 $ at 23:13: agent 4 is likely cut; resume after the reset (~03:00). Agent 1's first prompt: `.claude/prompts/14-M3-sent.md` (tag
`w14m3-81fb-r1`, rules `rules-wave14-m3.md`), worktree `.claude/worktrees/agent-ad9a62f86873d3201`. If agent 4
CHECKPOINTs or the window cuts it: WIP commit in the worktree, then agent 5 as above (copy `-agent4-sent.md`, change
"agent 4" / the WIP commits / the tag). After M3 merges: `check.py nightly --record`
and the contact sheet close wave 14; then wave 15 (I9 beside M4 or M2, briefs not written yet).

**ON RESUME** (2026-11-28 22:45, orchestrator session d5eb40b7). **Nothing is running; the owner's "finish M1 and V5,
then stop" is done.** (V5) closed: merged 22:30 (4102244), merge gate on main 14 pass in 3:28, reference values
unchanged, screenshot `merge-v5-cybran.png` looked at; HISTORY report, two LESSONS entries (both open), fragmentation
row, `righe` 1029, ROADMAP2 ✅; worktree and branch removed. **Next, when the owner says so:** M3 (brief
`.claude/prompts/14-M3.md`, `<REF>` = the reference values above, unchanged by M1) beside a client agent of wave 15;
wave 14 closes after M3 (`check.py nightly --record` and the contact sheet). Model look work follows the owner's
decision of 2026-11-28 (one generic rule per family).

**ON RESUME** (2026-11-28 22:35, orchestrator session d5eb40b7; window from 22:00).
- **(M1) closed**: merged 22:16 (3decd3c), merge gate on main 14 pass in 3:30, reference values unchanged (no
  re-baseline: `14-M3.md`'s `<REF>` = the values above); HISTORY report, two LESSONS entries, fragmentation row,
  `righe` 583, ROADMAP2 ✅; worktree and branch removed.
- **Owner decision 22:25** (WORKFLOW "Owner decisions" 2026-11-28, track-V section 4): model look work = one generic
  rule per family, never model by model, normal module effort. Sent to V5 agent 5 while it ran.
- **Running: (V5) agent 5** since 22:16: prompt `.claude/prompts/15-V5-agent5-sent.md` (tag `w15v5-d5eb-r5`), worktree
  `.claude/worktrees/agent-abee7fe25cff3b923` (agent 4 CHECKPOINTed at 152k: aircraft 853813c, treads e94ed54). If it
  CHECKPOINTs: `-agent6-sent.md`, tag `-r6`. Then merge V5 and stop (owner); M3 not started.

**ON RESUME** (2026-11-28 22:10, orchestrator session d5eb40b7 on Opus 5.5, after a `/clear`; the owner: "continua";
a fresh window from 22:00, 33.0 $ used by the window that ended at 20:57). The owner's instruction stands: finish M1 and
V5, merge, then stop. **Running since 22:08** (both NO isolation, in their existing worktrees):
- **(M1) agent 5**: prompt `.claude/prompts/14-M1-agent5-sent.md` (tag `w14m1-d5eb-r5`), worktree
  `.claude/worktrees/agent-a1312ddc96685f918` (WIP 5cb70dc = agent 4's temporary DBG line). Agent 4 found the match that
  shows the missing launches (archipelago-high: main fires `MissileLaunched`, M1 not; the note's section "Agent 4").
  If it CHECKPOINTs: `-agent6-sent.md`, tag `-r6`.
- **(V5) agent 4**: prompt `.claude/prompts/15-V5-agent4-sent.md` (tag `w15v5-d5eb-r4`), worktree
  `.claude/worktrees/agent-abee7fe25cff3b923` (WIP d5316ee = agent 3's unbuilt aircraft work). Left: TODO 2 aircraft,
  3 treads / structures, 4 PerfLog draws, 5 finish. If it CHECKPOINTs: `-agent5-sent.md`, tag `-r5`.
- Then: merge M1 first (it may re-baseline; fill `<REF>` of `14-M3.md` with main's new values), then V5; M3 not started.

**ON RESUME** (2026-11-28 20:58, session 49cc5f4c; the owner: **window at 99 %**, "salva la sessione in fretta").
The window ends now; the two agents below are cut. After the reset (about 00:58): commit each dirty worktree as WIP
(WORKFLOW "Usage limits"), then a fresh agent per module from its last prompt file with the tag bumped and the
`CTX-TAG: <tag>` line in the Agent call's prompt: **M1** worktree `.claude/worktrees/agent-a1312ddc96685f918`, last
prompt `14-M1-agent4-sent.md` (→ `-agent5-sent.md`, "fifth", tag `w14m1-<SESSION>-r5`; left: coverage gate red, no AI
missile launches since M1; arch review; finish); **V5** worktree `.claude/worktrees/agent-abee7fe25cff3b923`, last
prompt `15-V5-agent3-sent.md` (→ `-agent4-sent.md`, tag `-r4`; left from step 4: walkers / aircraft, 5 treads /
structures, 6 finish; read its `.claude/handoff.md`). Owner's instruction stands: finish M1 and V5, merge, then stop.

**ON RESUME** (2026-11-28 20:40, orchestrator session 49cc5f4c on Opus 5.5, `~/.claude`, the same process as 6e41e31b
after a `/clear`; the owner: "continua"; window from about 19:58, 21.4 $ at 20:37, 28.2 $ at 20:49, 30.6 $ at 20:54). **Usage margin:** the owner keeps
10 % of each window; on 2026-11-25 a window showed 99 % at 46.9 $, so the old "stop at about 31 $" is stale: stop
starting agents at about 40 $ (`python3 -I tools/token-ledger/windows.py 2026-11-28T19:30`).
- **(V3) closed** (563c184): merge gate 13 pass + the flaky seek timing test (323 ms under load, 179 ms alone: now an
  A7 must-have and a LESSONS entry); HISTORY report, LESSONS 2026-11-28, fragmentation row, `righe` 1182, ROADMAP2 ✅.
- **Running: (M1) agent 4** since 20:56: prompt `.claude/prompts/14-M1-agent4-sent.md` (tag `w14m1-49cc-r4`), NO
  isolation, worktree `.claude/worktrees/agent-a1312ddc96685f918`. Agents 1-3 did steps 1-4 and most of 5 (WIP up to
  d68f551): silo assist, FA adjacency, reclaim energy, launch kind (every launch recorded, `LaunchView.Kind`), scenario
  `silo_assist_nuke`; **reference values unchanged** (no re-baseline needed). Left: the worktree gate's two red lines
  (coverage gate: `MissileLaunched` / `order:Launch` never fire in the standard matrix since M1, silos stock but the AI
  never launches: cause unknown; arch review: audio / core docs or `Arch:` lines) and the finish.
- **The owner (20:52): "fai finire questi due agenti", then "poi fermati"**: finish M1 and V5 (fresh agents on a
  CHECKPOINT), merge them, then stop; M3 not started in this session.
- **Running: (V5) agent 3** since 20:51 (wave 15, beside M1): prompt `.claude/prompts/15-V5-agent3-sent.md` (tag
  `w15v5-49cc-r3`), NO isolation, worktree `.claude/worktrees/agent-abee7fe25cff3b923`. Agent 1 did steps 1, 2
  (snapshot `WeaponView`, reference values unchanged), 3a (`UnitRig` maths, part-name contract) and `--anim`; agent 2
  step 3b (WIP 299f09e: part marks + `SplitOff`, `UnitModels.Rigs.cs`, near units with parts, tank barrels). Left:
  4 walkers / aircraft, 5 treads / structures, 6 finish. If it CHECKPOINTs: `-agent4-sent.md` from the agent 3 file.
  **Put `CTX-TAG: <tag>` (with the colon) in the Agent call's own prompt**: `agent_ctx.py --self` reads only that,
  so agents 1-2 could not measure themselves.
- Agents start at about 39k of context (measured; M1 agent 2's note claimed 110k: wrong).
- Next: merge M1 (it re-baselines; fill `<REF>` of `14-M3.md` with main's new values), then M3 beside V5. Wave 14
  closes after M3: `check.py nightly --record` and the contact sheet.

**ON RESUME** (2026-11-28 20:15, orchestrator session 6e41e31b on Opus 5.5, `~/.claude`; the owner: "continua"; a fresh
window, 0.7 $ used at 19:58 by this session). **Running since 20:12** (pair V3 ∥ M1, `rules-wave14.md` pair paragraph
updated; watcher `agent_ctx.py --watch 170000` in the background):
- **(V3) agent 4**: prompt `.claude/prompts/14-V3-agent4-sent.md` (tag `w14v3-6e41-r4`), no isolation, worktree
  `.claude/worktrees/agent-afb4fe719401c03bb` (WIP 1798bca at start). First the AO bake budget, then the c_rocket sheet,
  steps 5-6. If it CHECKPOINTs: agent 5 with the same prompt, tag `-r5`.
- **(M1) agent 1**: prompt `.claude/prompts/14-M1-sent.md` (tag `w14m1-6e41-r1`), `isolation: "worktree"` (path in
  `git worktree list`). M1 re-baselines the reference values once (its report gives the new ones).
- Done in this session: **(E1) closed** (8efb8c9: HISTORY report, three LESSONS entries, fragmentation row, `righe` 463,
  ROADMAP2 row, follow-ups into track E / V14; worktree and branch removed). E1's merge gate on main had one red line:
  E13's 40-minute seek timing test (319 ms against 300, under load); alone on a quiet machine 229 ms, green.
- Next: merge whichever finishes first (V3 and M1 share no file but CLAUDE.md / DEV_GUIDE rows); then M3 (brief
  `14-M3.md`, after M1: both re-baseline) beside a client agent; fill `<REF>` with main's values after M1.

**ON RESUME** (2026-11-25 20:40, orchestrator session d3d4e519; the owner: "finisci con questi due agenti e poi chiudi
la sessione"; window at 99 %, 46.9 $ at 20:39). **Nothing is running** except possibly the merge gate below.
1. **(E1) merged 20:37 (5f86252)**, branch `worktree-agent-a45edc71dea4bbc29` (final 5364163, worktree
   `.claude/worktrees/agent-a45edc71dea4bbc29`, report `<worktree>/.claude/agent-report.md`). `arch.py review` clean.
   **Merge gate on main started 20:37**: `.claude/test-runs/merge-e1.log` — read its summary (green = 14 pass,
   reference values unchanged, tests 790 sim + 450 client + 51 net); if incomplete, run
   `bash tools/agents/merge-check.sh .claude/test-runs/merge-e1.log` again. **Step 7 left**: HISTORY "Wave 14"
   `(E1) Scale probe and 2048 / 4096 maps — report (merged 2026-11-25, 5f86252)` from the report (agent 1 20:10-20:22,
   72 calls, CHECKPOINT 152k; agent 2 20:22-20:37, 102 calls, 157k; beside V3 agents 2-3); LESSONS 2026-11-25 three
   entries: the first save of a 4096 game takes 27 s (E13's lazy Brotli q9 over float heights, sized for ≤ 1024:
   open, E2 / E16), the snapshot copies every prop every tick (7.8 of 11.9 MB at 4096: open, E4), the probe read its
   per-tick figure after the walk / save (fixed bf0cb24); WORKFLOW fragmentation row; `righe` 463 in `purposes.json`
   + `ledger.py update`; ROADMAP2 wave 14 E1 row ✅ and the waves table; follow-ups into track E / V: deposits per
   player capped above 1024 (`MapBuilder.Deposits.cs:59-61`, needs a size > 1024 guard), client load 19 s / 4.5 GB at
   4096 (V14), the setup preview takes seconds at 2048 / 4096; the 4096 probe needs `DOTNET_GCHeapHardLimit=0x160000000`
   (peak 5.3 GB), alone. Then `git worktree remove` + `git branch -d`.
2. **(V3) agent 4**: prompt ready `.claude/prompts/14-V3-agent4.md` (fill the tag `w14v3-<SESSION>-r4`, save as
   `-agent4-sent.md`), NO isolation, worktree `.claude/worktrees/agent-afb4fe719401c03bb` (WIP 1798bca, clean).
   Agents 2 (20:10-20:20, CHECKPOINT 155k: step 2b) and 3 (20:20-20:33, CHECKPOINT 156k: steps 3-4 in code) done.
   First for agent 4: the AO bake is over budget (349 models 5050 ms vs 759 ms, ≤ 2 ms per model asked), the AO /
   PBR look never looked at (`screenshots/c_rocket_sheet.png`), then steps 5-6.
3. Then M1 (brief `14-M1.md`, re-baselines the hashes) and M3 (brief `14-M3.md` written 20:15, purpose registered;
   also re-baselines: after M1, never beside it); fill `<REF>` with main's values; update `rules-wave14.md`'s pair
   paragraph (now V3 ∥ E1) to the next pair.

**ON RESUME** (2026-11-25 20:15, orchestrator session d3d4e519 on Opus 5.5, `~/.claude`; the owner: "continua e ignora la
regola del 10 % per questa sessione, concludi quando te lo dico io"). The 10 % margin is **off for this session only**
(window from 18:40 at 30.8 $ at 20:08). **Running since 20:12** (pair V3 ∥ E1, `rules-wave14.md` pair paragraph updated):
- **(V3) agent 2**: prompt `.claude/prompts/14-V3-agent2-sent.md` (tag `w14v3-4b39-r2`, notes updated: E12 merged, E1
  beside it, tests 789/450/51), NO isolation, worktree `.claude/worktrees/agent-afb4fe719401c03bb`; ledger-tagged.
- **(E1) agent 1**: prompt `.claude/prompts/14-E1-sent.md` (tag `w14e1-d3d4-r1`, `<REF>` = main after E12), own worktree
  (`isolation: "worktree"`, path in its first commits / `git worktree list`); ledger-tagged.
- Watcher `agent_ctx.py --watch 175000` in the background. If an agent CHECKPOINTs: `-agent<N+1>-sent.md` as the
  20:05 block says. If the usage window ends under them, their WIP commits and `.claude/handoff.md` carry on.
  Next after these: M1 after E1's merge (re-baselines the hashes), M3 beside a client agent.

**ON RESUME** (2026-11-25 20:05, orchestrator session f0ee5e35 on Opus 5.5, `~/.claude`; the owner: "continua").
**Nothing is running.** Window 18:40-23:40 at **30.0 $ at 20:00**: no agent before the reset. Done in this session:
**(E12) merged 20:00 (a374adf)**, `arch.py review` clean (every area docs changed or an `Arch:` line), merge gate on
main 14 pass / 0 fail in 3:27 (789 sim + 450 client + 51 net, reference values unchanged); step 7 done (HISTORY "Wave 14" E12 report, three LESSONS of 2026-11-25, WORKFLOW fragmentation row,
`righe` 1595, ROADMAP2 row ✅, track E leftover row and E12 follow-ups, the reference facts above). The E12 worktree
and branch are removed. **Next, after about 23:40:** items 2 and 3 of the 19:57 block below (V3 agent 2 with its ready
prompt, E1 beside it; `<REF>` for E1 = the values above, unchanged by E12), then M1 after E1. The real Windows PC run is
**parked by the owner** ("per ora ingnoreremo l'esecuzione su windows", WORKFLOW "Owner decisions" 2026-11-25).

**ON RESUME** (2026-11-25 19:57, orchestrator session 4b39ae3f on Opus 5.5, `~/.claude`; the owner: "continua",
then "sei a 200k fai finire i sotto agenti e preparati per un clear"). **Nothing is running.** Window started about
18:40, resets about 23:40; **28.6 $ used at 19:55** (`python3 -I tools/token-ledger/windows.py 2026-11-25T18:40`):
the owner's 10 % margin (stop at about 31 $) leaves no room for another agent in this window. Pair E12 ∥ V3
(`rules-wave14.md` pair paragraph says so). **First, in the next window (after about 23:40), in this order:**
1. **Merge (E12)**: branch `worktree-agent-a536254ad927aea00` (worktree `.claude/worktrees/agent-a536254ad927aea00`,
   final commit 79bc978, main merged in d4986e6, tree clean; report `<worktree>/.claude/agent-report.md`). Its gate in
   the worktree: `check.py merge --base main` 14/14 (sim 789, client 450, net 51; reference values unchanged; the
   first run had E13's 40-minute seek timing test red under load 37 from V3, green alone and on re-run). Do:
   `python3 -I tools/arch/arch.py review main worktree-agent-a536254ad927aea00`, `git merge --no-ff`, then
   `bash tools/agents/merge-check.sh .claude/test-runs/merge-e12.log` in the background (nobody else on the machine),
   then step 7: HISTORY "Wave 14" section `(E12) Desync tooling, cross-OS proof, 8-player soak — report (merged ...)`
   from the report (three agents: 1 18:47-19:00 CHECKPOINT 154k, 2 19:05-19:27 CHECKPOINT 160k, 3 19:27-19:55 166k,
   112 calls); LESSONS two errors (sub-hash walk 41 ms → on demand at the dump tick, b0c5601; the golden game lived
   only in a test project → `src/Rts.Sim/Testing/CrossOsCheck.cs`, 4e6f213) and the open one (`mp` runs as fast as it
   can, so its waits measure CPU contention, not LAN stalls); WORKFLOW fragmentation row; `righe` in `purposes.json`
   (`git diff --numstat <merge>^1 <merge> -- src tests tools data`) + `ledger.py update`; ROADMAP2 wave 14 E12 row ✅
   and the waves table; follow-ups into ROADMAP2 / track E: a real Windows PC run with the DEV_GUIDE "Multiplayer
   checks" block (the owner runs it: say so in the report to the owner), ARM64 / macOS, one hour on a real 8-PC LAN, an `mp` mode at game speed.
   New reference facts: `Msg.ProtocolVersion` 8; client flags `--verify-golden` / `--verify-replay FILE`; bench
   `desync a b`; tests 789 sim + 450 client + 51 net (update the "Tests:" line above). Then `git worktree remove` +
   `git branch -d`.
2. **(V3) agent 2**: prompt ready, `.claude/prompts/14-V3-agent2-sent.md` (tag `w14v3-4b39-r2`), after the E12 merge
   (its note says the E12 agent may be beside it: harmless). Agent call `model: "opus"`, `effort: "xhigh"`, NO
   isolation, description `[Materiali delle unità (V3)] module agent 2`, then `ledger.py tag <id> "Materiali delle
   unità (V3)" --area "Esperienza client"`; watcher `agent_ctx.py --watch 175000` in the background. Beside it: E1
   (sim lane, no file overlap with V3) from `.claude/prompts/14-E1.md` (fill `<TAG>` / `<WHO>` / `<REF>` like
   `14-V3-sent.md`, `<REF>` = main's values after the E12 merge; `isolation: "worktree"`; first update
   `rules-wave14.md`'s pair paragraph: E12 merged, E1's area from its brief). M1 after E1 (it re-baselines the hashes).
3. Spend: two agents cost about 0.5 $/min together (V3 agent 1 + E12 agent 3: 16.4 $ at 19:25 → 27.5 $ at 19:46);
   check the window total every few notifications, stop agents at about 31 $ of a window.

- **(V2) closed**: merge gate on main 14 pass in 4:01 (cfd7c3b; 783 sim + 450 client + 50 net, reference values
  unchanged); step 7 done in c46c215 (HISTORY report, two open LESSONS, fragmentation row, V14 brief carries V2's
  vertex-colour AO and its 382 ms build, `righe` 1065, roadmap rows); worktree and branch removed; its screenshots kept
  in `screenshots/v2/`, its report and note in `.claude/prompts/14-V2-report.md` / `14-V2-handoff.md`.
- **(E12) finished by agent 3 at 19:55** (see item 1 above): desync naming (sub-hashes at the dump tick, protocol 8,
  `desync a b`), written-out vector maths (bench 1.96 ms/tick vs 1.94, +1 %, hashes unchanged), `--verify-golden` /
  `--verify-replay`, Wine 10.0 proxy of the win-x64 package in sync on the golden game, an AI replay (300/300 hashes)
  and a 1-hour 8-player replay (3600/3600); soak `mp 8 36000 1024 0 0 obs=4`: 0 stalls, input delay 1 tick, longest
  wait 37 ms, host 25.5 KB/s up, players ≤ 0.35 up / ≤ 2.5 KB/s down.
- **(V3) unit materials: agent 1 CHECKPOINTed at 152k at 19:45** (tag `w14v3-4b39-r1`, prompt
  `.claude/prompts/14-V3-sent.md`, template `14-V3.md`; worktree `.claude/worktrees/agent-afb4fe719401c03bb`, branch
  `worktree-agent-afb4fe719401c03bb`, WIP f2a2425 = step 1 + step 2a: `UnitMaterials.cs` table, tags 200/210/220; its
  reading phase took 104k). **Agent 2 is NOT started: the window was at 27.5 $ at 19:46** (fast: about 0.5 $/min with
  two agents). Start it in the next window (after about 23:40) with the ready prompt
  `.claude/prompts/14-V3-agent2-sent.md` (tag `w14v3-4b39-r2`; Agent call `model: "opus"`, `effort: "xhigh"`, NO
  isolation, description `[Materiali delle unità (V3)] module agent 2`, then `ledger.py tag`). **Orchestrator's
  decision in the brief**: V3 extends the owner's detail-texture system of the Fatboy session (one atlas
  `data/textures/units/detail.png`, `DetailTextures`, `applyDetail`) with faction layers and an automatic
  object-space triplanar skin for every face without a hand skin, instead of the spec's second "generated material
  array"; the look target is the owner's Fatboy brief (futuristic but brutal, detail printed on the surfaces).
- If an agent CHECKPOINTs: copy its sent prompt to
  `-agent<N+1>-sent.md` with a new tag, "You continue this module (agent N+1)" and the note's orchestrator lines, NO
  isolation (the worktree exists), `model: "opus"`, `effort: "xhigh"`, then `ledger.py tag`. Merge each like V2
  (`arch.py review main <branch>`, `git merge --no-ff`, `merge-check.sh`, step 7).
- **Next in wave 14** after these two: E1 ∥ M1, then M3 beside a client agent (ROADMAP2 "Wave 14"). **Briefs written
  (19:55)**: `.claude/prompts/14-E1.md` and `14-M1.md` (templates with `<TAG>` / `<WHO>` / `<REF>`, line ranges for
  every file; purposes "Sonda di scala e mappe 2048 (E1)" and "Regole dell'economia (M1)" registered); before starting
  them, replace `rules-wave14.md`'s pair paragraph (E12 / V3 → E1 / M1 areas, from each brief's "Owns") and fill
  `<REF>` with main's values after E12 and V3 merge. M1 re-baselines the hashes (`tools/test/reference.txt` +
  `GoldenStateHash`): run it when no other module needs the old values as proof, or after E1's gate.

**ON RESUME** (2026-11-25 19:25, orchestrator session bec22593 on Opus 5.5, `~/.claude`; the owner: "continua", then
"preparati per un clear"). Window started about 18:40, resets about 23:40; 15.5 $ used at 19:23 (`python3 -I
tools/token-ledger/windows.py 2026-11-25T18:40`; the owner's 10 % margin = stop agents at about 31 $). The prompts of
2026-11-18 (session fe9a064d had prepared them and ended before starting them) ran with new tags.
- **(V2) terrain strata: merged 19:21 (cfd7c3b)**, two agents in worktree `.claude/worktrees/agent-a339225d196644d34`
  (branch `worktree-agent-a339225d196644d34`, final commit ecb5ee6): agent 1 (18:47-19:00, 58 calls) steps 1-2,
  CHECKPOINT at 158k; agent 2 (19:05-19:23, 66 calls, 164k) steps 3-6. `arch.py review` clean (client, rendering).
  Tests now 783 sim + **450 client** + 50 net. Screenshots looked at by the orchestrator: canyon cliffs banded, no
  stripes; tundra and lava sheets fine, lava close dark. **The merge gate was still running at the clear**:
  `bash tools/agents/merge-check.sh .claude/test-runs/merge-v2.log`; read that log's summary (green = 14 pass,
  reference values unchanged; agent 2 did not re-run the gate after fixing its last two red lines). If it is not
  green or the log is incomplete, run it again on main.
  **Left for V2 (step 7)**: HISTORY "Wave 14" section `(V2) Terrain strata — report (merged 2026-11-25, cfd7c3b)` from
  the worktree's `.claude/agent-report.md` (plus the gate line); LESSONS two design errors (`Shaders.Lit.LoadLit` sets
  the sun direction once and has no caller, so per-biome suns would miss it: open; terrain AO and the self-shadow lit
  factor still live in vertex colours, V14 must carry them or move them into the macro mask: open); WORKFLOW
  fragmentation row; `righe` in `purposes.json` (tokens/README.org "Onde e righe") and `ledger.py update`; ROADMAP2
  wave 14 V2 row ✅ and the waves table above; then `git worktree remove` + `git branch -d`. Follow-ups from the
  report: tropical too saturated, lava low contrast close up, faint 8-unit tiling on flat grass, desert sun moved
  after its screenshot (not re-shot), the 1024-map strata build at 382 ms of a 400 ms budget.
- **(E12) desync tooling: agent 2 running** (tag `w14e12-bec2-r2`, prompt `.claude/prompts/14-E12-agent2-sent.md`) in
  worktree `.claude/worktrees/agent-a536254ad927aea00` (branch `worktree-agent-a536254ad927aea00`); agent 1 (18:47-19:00)
  CHECKPOINTed at 154k in step 2. At 19:23 the branch had WIP b0c5601 = step 2 done (sub-hashes on the Hash message,
  protocol 8, state dumps, `Rts.Bench desync a b`, tests); left steps 3-6 (written-out vector maths, wine proxy +
  Windows command block, 8-player soak, finish). After the clear: if the agent is gone (no new commits, its
  `.claude/handoff.md` says CHECKPOINT or is older than the last WIP), start agent 3 from a copy of the agent-2 prompt
  (`14-E12-agent3-sent.md`: tag `-r3`, "You continue this module (agent 3)", the orchestrator's notes from its
  handoff note; Agent call `model: "opus"`, `effort: "xhigh"`, NO isolation, description `[Strumenti desync e prova
  multi-OS (E12)] module agent 3`, then `ledger.py tag <id8> "Strumenti desync e prova multi-OS (E12)" --area
  "Infrastruttura tecnica"`). Merge it like V2 (review, `--no-ff`, gate, step 7).
- **Next in wave 14**: (V3) unit materials beside E12 (pair E12 ∥ V3): its brief is still to write
  (`docs/roadmap2/track-V-visuals.md` section V3, like `.claude/prompts/14-V2.md`; register its purpose in
  `purposes.json` `aree` / `onde` first); then E1 ∥ M1, M3 beside a client agent (ROADMAP2 "Wave 14").
- Lesson of this session: the agents 1 of V2 and E12 both spent about 110k on their reading phase and CHECKPOINTed
  around 155k after 13 minutes; each agent 2 read only the note and finished (V2) or went fast. The cost is the
  first reading, not the hand-over: briefs should name line ranges for every file, not area sections.

**ON RESUME** (2026-11-18 14:35, orchestrator session af4bed77 on Opus 5.5, `~/.claude`; the owner then ran
`/clear`). **Nothing is running.** The owner keeps a 10 % margin of each 5-hour window (instruction of 03:05, kept
since): stop agents at about 31 $ of a window (`python3 -I tools/token-ledger/windows.py <window start ISO>`; this
window started at about 13:10, so it resets at about 18:10; 23 $ used at 14:21).
- Done in this session: **(A2) merged 13:25 (a2144b7)**, **wave 13 complete** (nightly tier 20 pass / 0 fail
  recorded 8070f80; LESSONS "Costi" brought up to date 04ea062, next due after wave 16); **wave 14 started**:
  **(E13) durable saves + instant seek merged 14:22 (68dceb6)**, merge gate 14 pass in 3:29, 783 sim tests, reference
  values unchanged; HISTORY report, two LESSONS entries, fragmentation row, `purposes.json` 497 lines, ROADMAP2 row.
- **Next: (V2) terrain strata, agent 1**, in a fresh window (or now if the window has room: one agent's run costs
  about 5-8 $): prompt `.claude/prompts/14-V2.md`; fill `<TAG>` (e.g. `w14v2-<session>-r1`), `<WHO>` and `<REF>` as
  in `.claude/prompts/14-E13-sent.md` (`<REF>`: the reference values below, tests **783 sim** + 441 client + 50 net,
  wave 14 E13 merged 68dceb6); save it as `14-V2-sent.md`; Agent call `model: "opus"`, `effort: "xhigh"`,
  `isolation: "worktree"`, description `[Strati del terreno (V2)] module agent 1`; tag it with `ledger.py tag`;
  watcher `agent_ctx.py --watch 170000`. Its pair partner in `rules-wave14.md` is E13 (merged): a second agent may run
  beside it: **(E12) desync tooling** (pair E12 ∥ V3 in ROADMAP2; E12 is sim lane, no file overlap with V2): its brief
  is still to write (`docs/roadmap2/track-E-engine.md` lines 359-376, like `14-E13.md`), with `rules-wave14.md`'s pair
  paragraph updated (V2 ∥ E12), purposes `aree` / `onde` registered first.
- Wave 14 after that: E12 ∥ V3, E1 ∥ M1, M3 beside a client agent (ROADMAP2 "Wave 14"). From this wave, ROADMAP2
  section 8 rule 1: a module that adds or changes a sim mechanic adds its coverage keys and one A2 scenario.
- Brief lesson of this session: E13's agent 1 spent 146k on reading (whole `persistence.md` plus code); each
  successor was told "read the note and only the ranges it names". New briefs: name line ranges, not whole area
  files, and expect a module of about 500 lines to need one agent if its reading list is short.
- Open follow-ups: the merge tier's sim line is now 3:22 (E13's 40-minute seek test, 65 s: for A7); map pack 0/10
  regenerate equal; `KNOWN_INVARIANTS` (`overlap.ships`, `unit.layer.cell`) in `check.py`; `windows.py` does not read
  `~/.claude-nemcla` (6 limits there were missed, LESSONS "Costi").

**ON RESUME** (2026-11-18 03:25, orchestrator session aba7f8da on Opus 5.5, `~/.claude`). The owner said "continua"
at 03:05 and then "leave only 10 % of the 5-hour window" (`/usage` 70 % at about 03:07, window reset 06:40; measured
with `windows.py 2026-11-18T01:40`: 25.5 $ at 70 %, so 90 % is about 31 $).
- **(A4) merged 03:15 (659702f) and verified**: `merge-check.sh` (= `check.py merge`, its first use as the merge gate)
  13 pass, 0 fail, 1 n/a (`scenario all`) in 2:46; reference values unchanged; HISTORY report, two LESSONS entries,
  a DEV_GUIDE rule (no docs edits during a run), fragmentation row, `purposes.json` 880 lines. Worktree and branch
  removed.
- **(A2) agent 4** (`w13a2-aba7-r4`, prompt `13-A2-agent4-sent.md`) ran 03:14-03:27 in the worktree
  `.claude/worktrees/agent-a2949cb5c8ae9ad05` (branch `worktree-agent-a2949cb5c8ae9ad05`) and was stopped by the
  orchestrator's "CHECKPOINT now" at 29.7 $ of the window (the owner's 10 %), at 151k (93 calls). Clean tree, **WIP
  4f13ce5**, builds, main merged in (A4 is in the branch). Library 17 files, 16 green one by one; `reclaim_forest` red
  (patrol reclaim never counts `ReclaimedProp`); `BlueprintMatcher` knows `faction:commander[+Enhancement]`. **Nothing
  is running now. Next, after the 06:40 reset: (A2) agent 5** = the finish, prompt ready `.claude/prompts/13-A2-agent5.md`
  (fill `<TAG>` twice, e.g. `w13a2-<session>-r5`; NO isolation flag; Opus 5.5 effort xhigh; description `[Scenari
  scriptati (A2)] agent 5: finish`). Not run since db4b05f: the three suites, the reference checks, `scenario all`.
  Open design errors for its report: patrol reclaim not counted; `order:TransportTo:finished` never fires. After A2's
  finish: merge it (`arch.py review main <branch>`, `git merge --no-ff`, `bash tools/agents/merge-check.sh <log>`:
  its `scenario all` line then runs), step 7 docs (fragmentation row: agents 1-5); then **wave 13 is complete**:
  LESSONS "Costi" brought up to date (due after wave 13) and the first nightly tier (`check.py nightly --record`).
- Usage measure for a limit like the owner's: `python3 -I tools/token-ledger/windows.py <window start ISO>` prints the
  window's list-price dollars; this window 70 % = 25.5 $. An agent's start-up reading costs about 4 $ of a window
  here (25.5 → 29.7 $ in 11 minutes, mostly agent 4's first 7 minutes).
- Open from A4: map pack 0/10 regenerate equal (`mapexport --pack` vs `data/maps`, differ from byte 9);
  `KNOWN_INVARIANTS` in `check.py` (`overlap.ships`, `unit.layer.cell`) until their bugs are fixed.

**ON RESUME** (2026-11-17 21:00, orchestrator session 307ece46 on Opus 5.5). The owner: "giudica la sessione del fat
boy come conclusa, e continua con la roadmap". The Fatboy session is closed and merged (20a4668; HISTORY "Owner
sessions", LESSONS follow-up, `purposes.json` area + 3,266 lines; merge checks green, reference values unchanged).
**I5 merged 21:24 (abec97e) and verified** (HISTORY report, merge checks green, LESSONS entry, fragmentation row, 1,477
lines in `purposes.json`, worktree removed). **Nothing is running now; the owner stopped for the day.** Ran from 20:55,
both on Opus 5.5 effort xhigh, watcher `agent_ctx.py --watch 165000` (this session is on
`~/.claude`: no `RTS_CLAUDE_PROJECT` needed):
- **(I5) agent 3**, CTX-TAG `w13i5-307e-r3`, in the existing worktree `.claude/worktrees/agent-ae3a76bff20d15942`
  (prompt `.claude/prompts/13-I5-agent3-sent.md`, with a note on the Fatboy merge: texture slot 8, conflicts in
  `ClientOptions*` / `GameSession*` and docs). It CHECKPOINTed at 158k after 14 minutes (merge of main, 3b, step 4
  `Ui.Frame.cs` + `UiSkin.cs`, step 5a-b `TeamPalette.cs` + CVD test; WIP 1d92bab). **(I5) agent 4**
  (`w13i5-307e-r4`, prompt `13-I5-agent4-sent.md`, since 21:12) = the finish: the orchestrator's look found the UEF
  skin almost unchanged and the top bar not skinned (fix first), then 5c-f, 6, 7.
- **(A3) agent 1**, CTX-TAG `w13a3-307e-r1`, isolation worktree `.claude/worktrees/agent-a4f2b1c70a004026c`
  (prompt `.claude/prompts/13-A3-sent.md`). It CHECKPOINTed at 155k after 15 minutes (steps 1-3: `FuzzPlayer*.cs` 31
  command types, `SimInvariants*.cs`, `ai ... --invariants` 0 failures on the reference match, a first `fuzz` mode;
  WIP 7a77225; first crash: `fuzz 1 3000` IndexOutOfRange in `CommandSystem.ApplyIssueOrder`). **(A3) agent 2**
  (`w13a3-307e-r2`, prompt `13-A3-agent2-sent.md`) CHECKPOINTed at 158k after 19 minutes (WIP 72e147f): crash 1
  fixed by a new `Systems/CommandValidation.cs` (drops undefined enums, non-finite floats, null arrays, bad / future
  handles; one line in `CommandSystem.Run`), DebugSpawn clamped and spaced, `FuzzPlayer.Run.cs` (invariants, save →
  load and replay hash checks), bench `fuzz` + `fuzz replay`, `FuzzTests` (8), testing.md + orders.md sections;
  campaign 1 of 20 seeds: 3 clean, 7 `overlap.ships`, 10 `unit.layer.cell`, no other crash, no hash mismatch. **Next
  session: (A3) agent 3** = the finish, prompt ready `.claude/prompts/13-A3-agent3.md` (fill `<TAG>` twice; no
  isolation flag; Opus 5.5 effort xhigh; description `[Fuzz player e invarianti (A3)] agent 3: campaign, fixes,
  finish`). Not verified: client + net suites, the full sim suite since `CommandValidation`, the reference hashes.
- **Owner, 21:27: "va bene finisci con questi 2 agenti poi per oggi basta così"**: merge I5 and A3 when these two
  agents finish; no new agent today (an agent that CHECKPOINTs is left for the next session, its state written here).
- After both merge: A2 ∥ A4 (prompts ready: `.claude/prompts/13-A2.md`, `13-A4.md`, rules `rules-wave13e.md`; fill
  `<TAG>`, `<WHO>` and `<REF>` = the reference values of the header; purpose rows already in `purposes.json`). Then
  wave 13 is complete: LESSONS "Costi" and the nightly tier (A4) at the wave closing are due.

**ON RESUME** (2026-11-17 13:10, orchestrator session 4fd254ed on Opus 5.5). The owner said "continua" with the rule
**leave at least 20 % of the current 5-hour window** ("conta che devi lasciare della sessione attuale da 5 ore almeno
il 20%"); the window began about 12:15, so it ends about 17:15. At 13:05 it had used 20.6 $ (about 34 $ is a full
window here, 29-34 $ measured), so no further agent was started. **Owner's rule of 2026-11-16 23:58**: when a usage
window ends, no timer, no restart: the work goes on only when the owner says "continua". **Nothing is running now.**
- **Wave 13 so far**: (U2) 201ce68, (E14) d2c6d68, (V1) b15dc0f, (A1) 9609a9e: all four merged and verified (values in
  the header, reports in HISTORY "Wave 13 of Roadmap 2"). Left of wave 13: I5 (running), A3, A2, A4.
- **Next actions on "continua", both can run together:**
  1. **(I5) agent 3**: worktree `.claude/worktrees/agent-ae3a76bff20d15942`, branch
     `worktree-agent-ae3a76bff20d15942` (an isolation worktree: `git worktree unlock` before removing it), last WIP
     a2f51dd, clean. Done: step 1 (baseline), step 2 (DejaVu Sans in `data/fonts/` + licence, `UiFont`, SDF atlas for
     text >= 20 px, `Rendering/Shaders/Shaders.Ui.cs`), step 3 (`UI/UiLayout.cs`, 3 layouts, 16:9 centre band, per-panel
     hide, `--hud SPEC`, three Gameplay rows, `UiLayoutTests`; the sandbox panel height no longer moves). Not yet
     verified: the three full suites since step 2, every screenshot of steps 2-3, the docs of steps 2-3. Prompt ready:
     `.claude/prompts/13-I5-agent3.md` (fill `<TAG>` twice; NO isolation flag; Opus 5.5 effort xhigh; description
     `[Aspetto dell'interfaccia (I5)] agent 3: screenshots, frames, skins, palette`). Left: 3b, steps 4-7. Probably a
     fourth agent for the finish. A UI module needs the orchestrator's look at its screenshots before the finish agent
     (12c-1 lesson).
  2. **(A3) agent 1**: prompt ready `.claude/prompts/13-A3.md` (fill `<TAG>` twice and `<WHO>` as in
     `13-I5-sent.md`; `isolation: "worktree"`; Opus 5.5 effort xhigh; description `[Fuzz player e invarianti (A3)]
     module agent 1`); rules block `.claude/prompts/rules-wave13d.md` (A3 ∥ I5). Purpose rows of I5 and A3 are already
     in `purposes.json`.
  Watcher: it must be told this account's folder, or it sees nothing:
  `RTS_CLAUDE_PROJECT=~/.claude-nemcla/projects/-run-media-marco-RTS python3 -I tools/agents/agent_ctx.py --watch 165000`
  in the background. Window usage so far: `tools/token-ledger/windows.py` reads only `~/.claude/projects/`; a copy with
  `~/.claude-nemcla/projects/` added to `BASES` gave the numbers above (a small fix to make in the tool).
- **After A3 ∥ I5**: A2 ∥ A4 (both need A1, merged). Rules block: copy `rules-wave13d.md` and rewrite its "Two module
  agents" bullet; prompts as `13-A3.md` / `13-I5.md`.
- **Cost of this window** (for the "Costi" chapter): V1 merge + A1 agent 3 (160k) + I5 agents 1 (165k) and 2 (131k) +
  two merges with their docs = about 12.5 $ of the 20.6 $.
- **Merging a module** (WORKFLOW "Lifecycle of a wave" steps 6-7): `python3 -I tools/arch/arch.py review main
  <branch>` and the doc diffs; `git merge --no-ff <branch>` (`Merge (<module>) <title> [<purpose>]`); `bash
  tools/agents/merge-check.sh <log> <screenshot args>` in the background; the report into HISTORY "Wave 13 of Roadmap
  2" (before the last section "Engine area docs: history moved out by (E14)", which stays last), LESSONS entries from
  "Design errors found", a fragmentation row in WORKFLOW, the lines into `purposes.json` `righe` + `ledger.py update`,
  the module marked ✅ in its ROADMAP2 wave table and in "Waves at a glance", the header values, `git worktree remove`
  (the harness locks isolation worktrees: `git worktree unlock` first) + `git branch -d`, commit. I5 must leave every
  reference value unchanged; A3 may re-baseline once for a command-validation fix, with the reason in the commit.
  Fragmentation rows to write: I5 = agent 1 CHECKPOINT at 165k after 11 minutes (steps 1-2), agent 2 CHECKPOINT at
  131k (lowered cap) after 12 minutes (step 3), then the next ones.
- **This account's usage window is small** (`CLAUDE_CONFIG_DIR=~/.claude-nemcla`; transcripts in
  `~/.claude-nemcla/projects/-run-media-marco-RTS/`): a window holds 30-40 minutes of two agents; an agent cut by the
  limit is resumed by one SendMessage and loses nothing (12b-2 twice, A1 and V1 on 2026-11-17). Stop the watcher with
  `pkill -f "^python3 -I tools/agents/agent_ctx.py --watch"`.

**ON RESUME** (2026-11-15 19:20, orchestrator session db86c7ec on Opus 5.5, after a /clear of f93d37c2):
- **The owner stopped for the day** ("finisci il lavoro soltanto di questi due agenti e poi per oggi basta", 19:06):
  no new agent until the owner says "continua". **Nothing is running.**
- **(12a-1) is merged and verified** (6eb4a07; HISTORY report, LESSONS entry, a multiplayer.md contract line on
  stateful turn codecs, fragmentation row, 1,536 lines in `purposes.json`, worktree and branch removed).
- **(12b-2) next step:** agent 1 (CTX-TAG `w12b2-f93d-s3n8`) read until 147k without a note; told by message, it wrote
  the note and CHECKPOINTed at about 160k with WIP 97e63c1 (7 blueprints: Kennel T2/T3, Hive T1/T2/T3, Novax center
  + satellite; roles `eng_station_t1..t3`, `exp_satellite`, `orbital_satellite`; `MotionLayer.Orbital`,
  `LayerMask.Orbital = 16`; `Data/UnitBlueprint.Station.cs`; **not built, no test run**; main with 12b-1 merged in,
  12a-1 not). Resume = one fresh module agent (Opus 5.5, cap 200k, CHECKPOINT 170k, new CTX-TAG) in the same worktree
  `.claude/worktrees/agent-a9d5b63dcbcb4db8a` (absolute path, no isolation flag) with `.claude/prompts/12b-2.md` +
  `rules-wave12.md` + "continue from the handoff note, do not repeat the reading phase; read whole only the files the
  note names". Note: worktree `.claude/handoff.md`, copy in `.claude/prompts/12b-2-handoff.md`. First thing it does:
  the save made before any change (TODO 2, skipped by agent 1; the note says how: `git checkout d951c81` detached,
  build, `--save-at 40`, keep the save in `.claude/`). Then it merges main (12a-1). The module changes the reference
  hashes (new blueprints): its report gives old → new against the values in the header above.
- When 12b-2 is merged: wave 12 is complete; ask the owner what next. LESSONS "Costi" is due after wave 13.

**ON RESUME** (2026-11-15 14:25 → 19:10, orchestrator session f93d37c2 on **Opus 5.5**: the owner's Fable 5.2 usage
ran out, "sei tu l'orchestratore: continua"; the owner then asked for a /clear at 200k):
- **For the next session (19:10): two module agents are running**, (12a-1) reconnect agent 4 and (12b-2) stations +
  Novax agent 1; their ids, CTX-TAGs, worktrees and the merge commands are in `.claude/prompts/wave12-agents.md`
  (transient, gitignored). When one finishes: WORKFLOW "Lifecycle of a wave" steps 6-7 as done for 12b-1 below
  (`arch.py review`, `git merge --no-ff`, merge checks, HISTORY report, LESSONS, fragmentation row, `righe`,
  worktree removal). When one stops at CHECKPOINT: a fresh agent in its worktree with its prompt file
  (`.claude/prompts/12a-1.md` / `12b-2.md`) + "continue from the handoff note"; when only checks are left, a Sonnet
  5.5 finishing agent (`12b-1-finish.md` is the model). After both: wave 12 is complete; ask the owner what next.
  The machine is short of RAM (owner's IntelliJ + browser; 2-3 GB free): one dotnet run per worktree at a time.
- **Wave 12 pair 1 resumed at 14:22**: one fresh module agent each (Opus 5.5, effort xhigh, cap 200k, CHECKPOINT
  170k) in the two existing worktrees, continuing from the handoff notes. Both were cut by the 5-hour limit at
  ~14:40 (reset 18:30), 12a-1 at 156k having only read, 12b-1 at 127k; told by message to write their notes and
  CHECKPOINT (12b-1: WIP 0700064, six blueprints, three roles, a roster test; 12a-1: no code, a note with the code
  map). Agents 3 started 18:35, CTX-TAGs `w12a1-f93d-v5n2` and `w12b1-f93d-k8p3`; note copies in
  `.claude/prompts/12a-1-handoff.md` / `12b-1-handoff.md`.
- **(12b-1) is merged and verified** (ef2dfd7, 18:50; HISTORY report, LESSONS entry, fragmentation row, 767 lines in
  `purposes.json`, worktree and branch removed): agent 3 finished the module at its checkpoint, a Sonnet 5.5 agent
  ran the final checks from `.claude/prompts/12b-1-finish.md`. Merge checks: 671 + 372 + 44 green, AI match the
  same game with the new hash, bench and golden hash as in the header above, `--scene fa` screenshot fine.
- **(12a-1)**: agent 3 wrote the whole net layer (WIP e7e4622, 16 files, ~1,000 lines, untested) and stopped at
  172k; agent 4 (CTX-TAG `w12a1-f93d-h6t4`, 18:50) builds, writes `RejoinTests`, then bench, screens, docs.
- **(12b-2) engineering stations + Novax**: prompt re-cut after the 12b-1 merge in `.claude/prompts/12b-2.md`
  (design guidance: stations reuse `EngineerPatrol`, drones/beams client-only; satellite on a new
  `MotionLayer.Orbital` / `LayerMask.Orbital = 16` outside `All`); `rules-wave12.md` names its files. **Started
  19:05** as the second agent beside 12a-1 (Opus 5.5, cap 200k, CTX-TAG `w12b2-f93d-s3n8`), worktree
  `.claude/worktrees/agent-a9d5b63dcbcb4db8a`. `.claude/prompts/rules-wave12.md` was brought up to the architecture docs on levels
  (area files, `Arch:` lines, `arch.py review`; 12b-1 writes no "FA units" section). main 4ae5a0a = the research
  index of sessions 27adce04 / d0d0429a, committed by this session; then, at the owner's request ("fai tutti i commit
  che le altre sessioni non hanno fatto"), the `LESSONS.org` export line and the removal of the stale `LESSONS.pdf` /
  `.tex`. If this session is gone: commit WIP in each
  worktree, then a fresh agent per worktree with the same two prompt files + "continue from the handoff note".

**ON RESUME** (2026-11-15 02:10, written by orchestrator session 193800fc on Fable 5.2; the bullets below the
first one are older, by sessions 8f8363bc, 5473885b and 84a8eb5c):
- **Wave 12 is started and stopped by the owner** ("ferma il lavoro e salvalo, per oggi basta così", 2026-11-15
  02:02, seven minutes after the start; FA units and reconnect: owner yes on 2026-11-14, "continua" on 2026-11-15).
  Briefs in HISTORY "Wave 12", purposes in `purposes.json`. Pair 1 = **(12a-1) reconnect** (changes no sim result:
  check it against the values on main at its merge) + **(12b-1) FA combat units** (new blueprint files: it records
  old → new reference hashes); then **(12b-2) engineering stations + Novax**, alone, after 12b-1 is merged (re-cut
  its brief from the 12b-1 report). **No code is written:** both first agents finished only their reading phase
  (5 minutes, 142k and 116k of context) and wrote their handoff note with findings, design and plan; both worktrees
  (`.claude/worktrees/agent-a396a5ccd94d28c44` = 12a-1, `agent-acfde4f81797dd4b0` = 12b-1) equal main dd5c3c3,
  clean, no commit. **To resume, when the owner says so:** one fresh agent per module (`model: "opus"`, cap 200k,
  CHECKPOINT 170k, a new `CTX-TAG`), either in the same worktree (absolute path, no isolation flag) or in a new
  one, with the prompt file `.claude/prompts/12a-1.md` / `12b-1.md` (shared rules `rules-wave12.md`) + "continue
  from the handoff note, do not repeat the reading phase": the notes are in each worktree's `.claude/handoff.md`
  and copied to `.claude/prompts/12a-1-handoff.md` / `12b-1-handoff.md` (the worktree copy may vanish with the
  worktree). Don't resume the two stopped agents by SendMessage (above 100k). Watcher: `agent_ctx.py --watch 999999
  <id1>=162000 <id2>=162000`. Found by the 12b-1 reading: torpedoes held on dry ground, radar stealth and a shield
  on an aircraft need only blueprint data; the Megalith building on the sea bed needs one hook; a faction test wants
  a role for every unit, so three new optional roles go into `FactionDb.cs` (`transport_t3`, `rocket_bot_t2`,
  `armored_assault_t3`), the others reuse `gunship_t3` and `exp_land_2`, which the AI looks up but never builds
  from. Chosen by the orchestrator, told to the owner, not answered: 120 s of grace time before the army of a
  disconnected player is destroyed in Defeat mode. The sentence "Ask the owner what comes next" in the next bullet
  is answered by this one.

**ON RESUME** (2026-11-14 21:10, written by orchestrator session 8f8363bc on Fable 5.2 for the next session; the
bullets below the first four are older, by sessions 5473885b and 84a8eb5c):
- **Wave 11 is complete and nothing is running: what comes next is the owner's choice.** Every module launched so
  far is merged; `git worktree list` shows only main. The gap table G1-G45 has no planned module left: the rest is
  cut (campaign, map editor, Italian localization, online outside the LAN) or parked (tutorial, mod support, FA
  units, split screen, reconnect). Still open: the leftovers of G11 that 10b-2 did not deliver (mobile TML moves
  into range, shield HP kept on an enhancement swap, Mavor arc/priority, crush animation, emergency drop, staging
  repair cost; read from the row and the "later" lines on 2026-11-14, not checked one by one in the code), the other
  "later" lines of the Phase sections and of "Wave 6+ plan", and the points below. Ask the owner what comes next
  and start no module before the answer.
- **(11a-2) save migration is merged and verified** (6c4b850, 2026-11-14 20:47; HISTORY report, seven design errors
  in LESSONS, fragmentation row, 1,946 lines in `purposes.json`, worktree and branch removed): four agents, the last
  one on Sonnet 5.5 (final checks, docs review, report: 5 minutes, 66k, 0.34 $ at list price). Merge checks: 651 sim
  + 371 client + 43 net, reference match "Player (Hard) after 16:01" 31A42EB6FA4BA170, bench 2F09CD7D01AF287E (all
  unchanged, as the module must), both `mp ... save=` runs in sync, savebench file 766 KB (+1.6 %), load cold 476 ms,
  warm 153 ms; a quicksave and the savebench save made on main before the merge, and the pre-11a-1 fixture, load in
  the client. Left open by its report (ROADMAP "later" lines next to the save lines): no UI shows the migration
  report (`LoadedGame.Migration`); blueprint indices are still plain ints in a table kept complete by a name check;
  a save that uses a removed blueprint is refused (no replacement mapping); saves made before 11a-2 keep the strict
  blueprint rule.
- **A race in the load lobby was found by those merge checks and fixed** (37fcf13; HISTORY 11a-2 "A race in the
  load lobby", DEV_GUIDE "Multiplayer checks" last bullet): one net test timed out in 2 of 19 runs because the
  client published "save present" before it told the host, and the host drops a Ready that comes first. It was in
  10a-3 and, for maps, in 8b-3. LESSONS has its entry.
- **LESSONS "Costi" is up to date with wave 11** (2026-11-14 21:20; an Opus 5.5 agent, 36 calls, 11.5 minutes;
  prompt file `.claude/prompts/costi-onda11.md`, a model for the next time): totals 1,770M tokens, about 953 $ at
  list price, 110,013 lines; two new lessons (a module that outgrows its brief costs agents, not dollars per line;
  a closing task on Sonnet 5.5 cost a quarter). Next update: after wave 13, or when the owner asks. Its numbers say
  the orchestrator on Fable 5.2 was 45-51 % of the spend of waves 10 and 11 (about 38 % if it ran on Opus 5.5): the
  choice is the owner's, tell them. Left unexplained by the agent: ROADMAP "History of usage limits" gives the
  weekly reset of 2026-11-12 as "2026-11-17 15:00", WORKFLOW "Usage limits" says the weekly limit resets on
  Thursday 10:00 (2026-11-17 is a Tuesday), and Opus 5.5 calls worked again 6 minutes after that message.
- **(11a-1) pathing is merged and verified** (2cf82f8, 2026-11-13 10:34; HISTORY report, six design errors in
  LESSONS, fragmentation row, worktree and branch removed): two agents, 638 lines. Merge checks: 630 sim + 371
  client + 43 net green, reference match "Player (Hard) after 16:01" 31A42EB6FA4BA170, bench 2F09CD7D01AF287E, both
  `mp ... save=` runs in sync, savebench file 754 KB. Left open by its report: in a one-lane channel ships still
  squeeze past with overlapping hulls; `AiReachesTech2OnFixedSeed` moved from seed 6 to seed 4 (the games diverge,
  no unit is stuck).
- **The map pack no longer regenerates to the shipped files** (found 2026-11-13, older than 11a-1: since 10a-1
  changed the generator's math, `mapexport --pack tools/maps/pack.txt` gives other bytes than `data/maps`, written
  by 8b-2). The shipped files stay valid. Not touched: re-exporting changes every pack map's hash, so saves and
  replays on those maps would refuse. Ask the owner before doing it (HISTORY 11a-1, LESSONS).
- **What worked on 2026-11-13 (wave 11 pair):** prompts as files (`.claude/prompts/<module>.md` + a shared
  `rules-wave11.md`; the Agent prompt only names them and carries the CTX-TAG) cost the orchestrator little and
  survive a clear; with the line "write the first handoff note right after your reading phase" both first agents
  stopped **by themselves** at their checkpoint with a usable note, for the first time. What did not: a successor
  still spends 105-110k reading the code its predecessor wrote, even when told not to (11a-2 agent 2); telling it
  exactly which files it may not read whole and to work from `grep "public "` (agent 3) brought it to the tests
  in a few minutes. A module that turns out bigger than its brief (11a-2: 1,300 lines before tests and docs) needs
  a third and a fourth agent whatever the notes say. **2026-11-14:** the finishing agent of 11a-2 ran on Sonnet 5.5
  (effort high) from a prompt file that held every check with its expected value and the docs checklist: 18 calls,
  5 minutes, all values right (the orchestrator's merge checks gave the same). It put two ROADMAP lines in the
  middle of another item (fixed at the merge): tell such an agent where a new line goes, not only what it says.
- **(8b-3) is merged and verified** (e4371c2, 2026-11-12; HISTORY report). Waves 8 and 9 are complete.
- **Wave 10 is re-cut into five modules** (HISTORY "Wave 10": briefs, order and pairs; purposes and waves are in
  `purposes.json`): pair 1 = **10a-1** deterministic math (G34, changes the reference hashes) + **10b-1** keybinding
  editor (G19, client only); pair 2 = **10a-2** observers + vote to drop + lobby pings + chat sounds + **10b-2**
  selection overlays + client leftovers (G20, G11 client items); then **10a-3** MP save/load (G36) with a wave 11
  module. One module agent each (`model: "opus"`, `isolation: "worktree"`, cap 200k, no sub-agents while two run).
- **Pair 1 is merged and verified**: (10b-1) keybinding editor (2af6abf) and (10a-1) deterministic math (f3a50a6),
  2026-11-12 (HISTORY reports). Both modules took two agents each (checkpoint at 170-175k after 15-21 minutes, then a
  fresh agent). Pair 1 ran in the half-used 15:40 window at the owner's request; that window was at ~30 $ at 18:50.
- **Answered 2026-11-12 20:53** (owner's question on LESSONS.org): yes, its error entries stopped at 2026-10-14;
  no decision stopped them (the 2026-11-10 cadence change was only for "Costi"), the lifecycle simply had no step for
  them. Seven missing entries written (2026-10-16 → 11-12), the Hard-preset entry corrected (it was an exploit), and
  WORKFLOW "Lifecycle of a wave" step 7 now adds a LESSONS entry at every merge that shows a design error.
  `LESSONS.pdf`/`.tex` are the owner's Emacs export of 2026-10-15 (stale).
- **Pair 2 is merged and verified** (2026-11-12): (10b-2) selection overlays 57d4e20 and (10a-2) observers + vote
  to drop + lobby pings + chat sounds e9e8f8d (HISTORY reports, design errors in LESSONS, worktrees and branches
  removed). Each needed a third agent on Opus 5.5 (14 and 18 minutes, started 21:12).
- **Usage: the owner says it is fine** ("con gli usi siamo a posto", 2026-11-12 ~21:55, after the weekly-limit
  message of 21:02 that cut both agents; Opus 5.5 calls worked again from 21:08). Don't ask again: go on with the
  next module. The 5-hour window began about 20:45 and has had about 50 agent-minutes (next fresh window about
  01:45 on 2026-11-13, an estimate); if an agent is cut, the usual resume applies (WIP commit, fresh agent).
- **(11b-1) voice announcer is merged and verified** (556afff, 2026-11-13 04:03; HISTORY report, two design errors
  in LESSONS, worktree and branch removed): one agent, 16 minutes. 19 Italian lines spoken by `espeak`, generated by
  `tools/voice/generate.py` from `data/audio/voice/lines.json`. **Nobody has heard it yet**: the owner judges it with
  `dotnet run --project src/Rts.Client -- --voice-test` (told 2026-11-13 04:00); a wording or the voice can be
  changed and regenerated (DEV_GUIDE "Voice announcer").
- **(10a-3) multiplayer save/load is merged and verified** (7a84828, 2026-11-13 04:11; HISTORY report, four design
  errors in LESSONS, worktree and branch removed): four agents (one cut by the 5-hour limit of 2026-11-12 22:01
  after 2 minutes), 2,141 lines. Left open by its report (ROADMAP 10a-3 "later" lines): the map panel and the game
  options look editable in a load lobby (the net layer ignores the changes); a client joining a load lobby was
  tested only headless; saves on a map file, a save after a resign and the MP autosave have no test.
- **Next: the wave 11 pair, (11a-1) pathing + (11a-2) save migration** (briefs in HISTORY "Wave 11", purposes in
  `purposes.json`; both sim-side with disjoint files: `Pathfinding` + `MovementSystem` against `Persistence`).
  11a-1 changes the reference hashes and the golden values of `CrossOsDeterminismTests`; 11a-2 must change none: merge
  11a-2 first, or check the second one against the first one's new values. One module agent each: `model: "opus"`,
  `isolation: "worktree"`, cap 200k, CHECKPOINT 170k, no sub-agents while two run, rules block from AGENT_RULES, a
  `CTX-TAG:` line. The prompts of this session are the model (scratchpad of session 5473885b, `prompt-10a3.md`; lost
  at a reboot): brief, state with file sizes, design guidance, ordered TODO, rules. Watcher:
  `python3 -I tools/agents/agent_ctx.py --watch 999999 <id1>=162000 <id2>=162000` in the background; stop it with
  `for p in $(pgrep -f "agent_ctx.py --watc[h]"); do kill $p; done` (the `[h]` keeps the shell's own command line
  out of the match; `pkill -f` with the plain text kills the shell that runs it).
  **What worked on 2026-11-13:** an agent at 162-166k whose tree is clean and whose docs are committed is not told
  to CHECKPOINT but "run only the final checks and write the report, no more reading, stop before 185k, CHECKPOINT
  if a check fails for a cause that is not obvious": 11b-1 and 10a-3 both finished that way at 172k, without a
  successor. An agent at 165k with features still to write gets CHECKPOINT at once. Agents now reach 165k in 10-11
  minutes (they read about 100k in the first 3).
  Merge checks: `bash tools/agents/merge-check.sh <log> <screenshot args>`; for `Rts.Net` or save work also
  `Rts.Bench -- mp 3 600 256 1 0 save=300` and `... obs=1 save=250` (the script of this session,
  `check-10a3.sh` in its scratchpad, chains them). A successor that only runs the final checks is a trivial task:
  `model: "sonnet"`.
- **Usage on 2026-11-13:** the 5-hour window after the 02:00 reset began with the first call of another session of
  the owner (ed4bc96a, the one that recorded the answers; some time before 03:36). By 04:12 it held 43 agent-minutes
  on Opus 5.5 (three module agents) plus this orchestrator on Fable 5.2 at 150-250k of context, with no limit
  message. A fresh window begins between about 07:00 and 08:40 (estimate; only a limit message tells). The owner said
  "continua" at 03:36 with the window already begun; start the next pair when the owner says so or in a fresh window.
- **Three sessions of the owner were open on this project on 2026-11-13** (terminals pts/0 = the orchestrator, pts/1
  = session 3fb9c6bc waiting on a dialog since 2026-11-12, pts/5 = ed4bc96a, docs). Only one may orchestrate: check
  `~/.claude/sessions/*.json` (status, `updatedAt`) and `git status` for uncommitted edits of another session
  before editing ROADMAP or WORKFLOW (on 2026-11-13 the owner's answers were uncommitted edits of ed4bc96a; the
  orchestrator committed them with its own, 05331d0).
- **Owner, 2026-11-12 (session 4ebba5f4):** trivial agent tasks on Sonnet 5.5, effort by the task's complexity
  (WORKFLOW "Owner decisions"). The owner asked why ROADMAP shows no waves after 4, meaning: where is the plan of
  the whole project (answer: "Wave 6+ plan" below). The orchestrator added the "Waves at a glance" table above and
  made the wave lines headings without being asked (5e8a06d, 8013ae2); the owner said nothing had to change, and
  to the offer of a revert answered **"non toccare il roadmap"**: the file stays as it is now. Keep the table's
  wave 10 row and these NEXT STEPS lines current, and change nothing else of this file's structure unless the
  owner asks. **Don't edit docs in answer to a question.**
- **Stale, seen 2026-11-12 and left as it is** (the owner wants no unasked ROADMAP changes; ask first): gap table
  rows without `[x]` although delivered: G1-G3 and G7 (6a), G10, G26, G27 (8b).
- **Start a module only in a fresh usage window, and not on the hour:** the window reset at 15:40 on 2026-11-12,
  not 15:00 (WORKFLOW "When a window resets"); the 15:07 start was cut after 28 minutes. 8b-3 then used about
  8 $ of the 15:40 window by 16:20 (5 agents).
- **Lava biome follow-ups** (HISTORY 8b-3 "Known issues"): warm/grey units up close, ash-crown trees read as grey
  mushrooms from above; pack maps are all temperate (`mapexport --biome` can set them without changing hashes).
- **Watch the agents' context from the start:** module agents reach 200k in about 19 minutes and do not stop by
  themselves (WORKFLOW "Context limits and handoffs"): watcher at 170k, CHECKPOINT message at once, then a fresh
  agent in the same worktree.
- If an agent is cut off (usage limit or restart): commit WIP in its worktree, then a fresh agent there
  (`model: "opus"`, no coordinator) with its brief (HISTORY) + "continue from `.claude/handoff.md` and
  `.claude/notes/`" (the prompts of 2026-11-11 are the model: brief, state, ordered TODO, rules block). Don't resume
  by SendMessage an agent above 100k. Context watcher: `agent_ctx.py --watch 135000 <id>=185000 ...` (stop it by
  its process id: `pkill -f` with that text also kills the shell that runs the command).
- **Process rules changed by the owner (2026-11-10; WORKFLOW "Owner decisions" and "Review of the process
  rules"):** every Agent call carries `model: "opus"`; one agent per module of about 1,500 lines, cap 200k, no
  coordinator (sub-agents only for separable content: blueprints, models, tests); at most 2 agents at a time,
  sub-agents counted, and no start when other sessions of the owner have used part of the window; LESSONS "Costi"
  every 2-3 waves (next: after wave 11). Briefs written before this (8b and wave 9 in HISTORY) must be re-cut to
  that module size before they start.
- **Owner to decide:** install the packaged game + desktop shortcut (7a, `tools/package/`; the tar.gz must be unpacked
  on the home disk: the data partition has no exec bits).
- **After each merge:** report into HISTORY, a fragmentation row in WORKFLOW, the module's merged lines into
  `tools/token-ledger/purposes.json` `righe` + `ledger.py update` (WORKFLOW "Lifecycle of a wave" step 7). The
  "Costi" chapter of LESSONS was re-aligned after wave 9 (e43f997) and is next due after wave 11 (cost per wave so
  far: LESSONS "Per onda").
- **Owner questions answered 2026-11-13** (asked 2026-10-23 and 2026-10-24; "Questions for the owner" in the Wave 6+
  plan). Answers and the open ones are there; recorded in WORKFLOW "Owner decisions". Voice (Q7): answered later the same day,
  Italian, made with `espeak`. Still open: split screen (Q9; explained to the owner on 2026-11-13, no answer yet),
  reconnect (G37, not answered).
- **LIFTED 2026-11-16 (owner; ROADMAP2 section 3, WORKFLOW "Owner decisions"): the AI is back in the program from
  wave 13, under the rule for modules A8-A13. Until wave 13 starts the text below still holds.** Improving the AI is
  no longer a goal of the project (owner, 2026-11-11): the skirmish AI stays as merged in
  wave 5 ((k) + (k-navy)); its unmet goals (stalls, finished games, tech v T1-only) stay unmet. Removed from the
  plan: wave 9a, gap rows G30-G33 and every "later: AI ..." line below. The AI docs stay as they are (ARCHITECTURE
  "Skirmish AI", AI_TUNING). Plan no AI work and write no "later: AI uses X" lines for new features: new units and
  mechanics stay things the AI ignores. Still required: the AI must not break (AI tests green, the reference match
  `Rts.Bench -- ai 30 256 42 hard,normal` as the regression check of every merge).
- Worktrees: git trusts every folder under `.claude/worktrees/` since 2026-11-12 (one `safe.directory` entry with `/*`, WORKFLOW "Incidents"); a worktree elsewhere still needs its own entry.
  History of usage limits: weekly 2026-10-14 08:14 and 2026-11-12 ~21:05 (reset 2026-11-17 15:00, after ~17 min of pair 2); sessions
  2026-11-16 01:33 (reset 05:50; the account of `~/.claude-nemcla`; the window began about 01:05 and held 27 minutes: the orchestrator and two module agents, all on Fable 5.2 xhigh; both agents cut, one with nothing saved),
  2026-11-16 ~06:30 (reset 10:50; the window began 05:50 and held 40 minutes: the orchestrator on Fable 5.2 at 190-240k, one Fable 5.2 agent of 14 minutes, three Opus 5.5 agents of 9-15 minutes; two Opus agents cut, both resumed by message at 12:15),
  2026-11-16 ~12:33 (reset 17:10; the window began 12:13 and held 20 minutes: the orchestrator on Fable 5.2 at 270-320k with about 25 calls and three Opus 5.5 agent runs of 5, 12 and 6 minutes: an orchestrator this big is most of the window, restart it at 200k),
  2026-11-13 ~10:50 (reset 14:50; the window began about 09:50 and held about 82 agent-minutes on Opus 5.5, five module agents two at a time, plus the orchestrator on Fable 5.2 at 60-190k),
  2026-11-12 22:01 (reset 02:00; the window began about 20:45 and held about 65 agent-minutes on Opus 5.5 plus two orchestrator sessions on Fable 5.2), 2026-10-15 11:21 and 15:09, 2026-10-16 11:43 and 16:26,
  2026-10-22 ~23:00, 2026-10-23 14:05 and 20:14, 2026-10-24 ~01:53 (reset 05:30) and ~06:30 (reset 10:30; 6b and 7a resumed by SendMessage).
  2026-10-24 11:25 (reset 15:30; 7b and 8a cut; at 16:35 the account answered "subscription access disabled", work resumed 2026-11-10).
  2026-11-10 14:08 (reset 18:00): both coordinators and their two sub-agents cut after 10 minutes of work; other
  Claude sessions of the owner were open on the same account, so the window was probably nearly used up already.
- When an agent finishes (report + clean tree): merge it into main (`git merge --no-ff <branch>`), build, both tests,
  a screenshot, the AI match above (same hash unless the agent documents why it changes: (k) and (l) will change it),
  then `git worktree unlock` + `git worktree remove` + `git branch -d`, report → HISTORY.
- If an agent got cut off by a usage limit: commit its WIP in its worktree, then start a fresh agent in the same
  worktree (absolute path, no isolation) with its brief + "continue from .claude/handoff.md".
- Owner question (2026-10-15) "would Rust have been better than .NET?": answered, stay on .NET (WORKFLOW "Owner decisions").
- Housekeeping: a stray `.gitignore` rewrite patch is in `orchestrator/stray-main-gitignore.patch`.

**Next waves (owner: "everything must be done"; 2026-10-23: two factions, UEF + Cybran, are enough, no further factions):**
- **Wave 5** (after f + j are merged), 5 parallel agents:
  1. ✅ (merged 2026-10-24, with k-navy) AI uses everything: T2/T3 upgrades, adjacency, enhancements, navy (Archipelago), transports, shields/TML/nukes/
     anti-nuke, experimentals. Faction-agnostic via roles. Balance pass.
  2. ✅ (merged 2026-10-23) Cybran faction (`data/factions/cybran.json`): full T1–T3, Monkeylord, Soul Ripper, Scathis; stealth/cloak, EMP,
     amphibious walkers; distinct models.
  3. ✅ (merged 2026-10-16) Scale/perf: 1024 maps with 4–8 players, 5k+ units at 60 FPS (LOD, instancing, intel cost, async nav build).
  4. ✅ (merged 2026-10-16) UX polish: the follow-ups above; fire states (hold fire / return fire); Load in the pause menu; viewer F7; save
     migrations.
  5. ✅ (merged 2026-10-16) Lockstep multiplayer: LAN/Internet lobby on top of the replay command log and desync hashes.
- **Wave 6+**: gap table, waves 6-10 (2 agents each) and owner questions in "Wave 6+ plan (audit 2026-10-23)" below.

Shared contracts (still valid):
- `BuiltBy`: a blueprint adds itself to builders' lists; unknown ids are ignored.
- `UpgradesTo`: in-place upgrade.
- Enums are append-only; edits to shared files stay minimal and additive.
- New models go in new partial files, with only a `case` line in UnitModels.cs.
- Sim state must stay serializable for agent (i): plain fields/arrays/lists, no stored delegates, no static mutable state.

## Wave 6+ plan (audit 2026-10-23)
Audit of main (bfbb5f4) against Supreme Commander 1 (vanilla; FA = Forged Alliance only), for the two factions the
owner wants (UEF + Cybran). Not listed: what (k) "AI uses everything" and (k-navy) deliver. Checked by grep: rosters
(158 blueprints), hotkey table, setup/lobby/settings screens, victory code, alerts, save paths. Already there (no gap):
teams + shared team vision, team victory, per-army unit cap in the sim (1000, not shown or settable), terrain line of
fire (the Phase 1 "terrain blocking direct fire" later line is stale), reclaim of living units, strategic zoom, chat.
Size: S < 1k lines, M ~1-3k (one agent-window), L = several windows. Prio: 1 = needed for a complete SupCom1
experience, 2 = part of SupCom1 but the game is playable without it, 3 = nice to have.

| # | Gap | SC1/FA | Size | Area / files | Depends on | Prio |
|---|---|---|---|---|---|---|
| G1 | ACU **Overcharge** (energy-fed shot, damage from stored energy; order button + key) | SC1 | M | `Rts.Sim/Combat`, `Commander`, commander blueprints, OrdersPanel | — | 1 |
| G2 | **Commander death explosion** (nuke-like blast, hurts everyone near) | SC1 | S | `Commander` (death hook), Experimental death blast, NukeFx | — | 1 |
| G3 | **Engineer patrol automation**: patrolling engineers/ACU/SCU reclaim wrecks, repair, assist builds in range | SC1 | S-M | `Economy/ConstructionSystem`, OrderSystem Patrol case | — | 1 |
| G4 | [x] 2026-10-24 (6b) **Game options**: victory assassination / supremacy / annihilation / sandbox; unit cap 250-1000 (+ HUD "units 123/500"); start resources; fog explored/none; game speed normal/fast/adjustable; cheats; prebuilt units | SC1 | M | GameSetup, CleanupSystem, Army; SkirmishSetupScreen, LobbyScreen, NetGameConfig, `Rts.Net/Lobby` codec; Hud | — | 1 |
| G5 | [x] 2026-10-24 (6b) **Team play**: give units and mass/energy to allies, allied overflow sharing, allies-only chat | SC1 | M | UnitTransfer, new `Economy/EconomyShare.cs`, new `Orders/DiplomacyCommands.cs`, new `UI/DiplomacyPanel` | G4 | 1 |
| G6 | [x] 2026-10-24 (6b) Score history (income, units, kills every 30 s) + end-screen graphs, score column in the players panel | SC1 | S | ArmyStats (saveable), EndScreen | G4 | 3 |
| G7 | Missing enhancements: Personal Teleporter (both ACUs), UEF Engineering Drones (C-D1/C-D2), UEF SCU Radar Jammer | SC1 | M | `Commander`, blueprints, client models/fx | — | 2 |
| G8 | [x] 2026-11-11 (8a) Missing units: UEF Mech Marine (T1 bot); T3 strategic missile subs (UEF Ace, Cybran; nuke + TML from a submerged hull); Cybran T3 aircraft carrier; T3 sonar platforms; UEF T2 stealth field generator (verify vanilla); Salem destroyer walks on land | SC1 | M | `data/blueprints`, faction json (optional roles), `Naval`, `Strategic` (mobile silo), `Transport` (carrier), models | — | 2 |
| G9 | [x] 2026-11-11 (8a) **Walls** (T1 wall sections, both factions: block movement and shots, Shift-drag lines) | SC1 | S-M | data, Pathfinding blocked cells, Combat projectile hits | — | 2 |
| G10 | Map props: trees (energy) and rocks (mass) to reclaim; trees fall / burn | SC1 | M | PropStore kinds, `Map/` generator, PropRenderer | — | 2 |
| G11 | Leftovers: swap an occupied enhancement slot in one click, mobile TML moves into range, shield HP kept on enhancement swap, Mavor arc/priority, crush animation, emergency drop, staging repair cost, fog wrecks/deposits, sandbox selects enemies | SC1 | M (many S) | various | — | 3 |
| G12 | [x] 2026-11-13 (11a-1) Pathing: exact unit clearance, per-unit MaxSlope, ships steering in narrow channels | SC1 | M | Pathfinding, MovementSystem | — | 3 |
| G13 | [x] 2026-11-17 (12b-1, 12b-2) **yes** (owner 2026-11-14); FA-only units for UEF/Cybran (Broadsword, Wailer, Continental, Novax, Megalith, Brick, Hoplite, Kennel/Hive); some FA units exist (Percival, Janus, Ravager); 12b-1 delivered 2026-11-15: Broadsword, Continental, Wailer, Hoplite, Brick, Megalith (--scene fa); 12b-2 delivered 2026-11-17: UEF Kennel T2/T3 and Cybran Hive T1-T3 engineering stations (immobile builders; Hive work beams from the arm tips, Kennel drones flying out with their beams), UEF Novax center + its orbital satellite (orbital layer, beam weapon) (--scene fa:stations|novax). | FA | L | data + models | owner Q8 | 3 |
| G14 | [x] 2026-11-11 (7b) Selection/camera keys: all of a type on the map, all land / air / naval / engineers, ACU (select + center), camera bookmarks, jump to last alert | SC1 | S | Hotkeys (new entries), SelectionController, new `Input/SelectionFilters.cs` | — | 2 |
| G15 | [x] 2026-11-11 (7b) Formation move with facing (right-drag), waypoint editing (drag / delete queued order markers), ferry route editing | SC1 | M | Input, new `Orders/QueueEditCommands.cs` (+ one CommandSystem line) | — | 2 |
| G16 | [x] 2026-11-11 (7b) Notifications: minimap flash where attacked, structure lost, construction/upgrade done, unit cap reached, ally under attack | SC1 | S | GameAudio alerts, Minimap, Toasts | — | 2 |
| G17 | [x] 2026-11-11 (7b) Map pings / markers (alert, move, attack; map + minimap; allies and MP; in replays) | SC1 | M | new `UI/Pings`, sim command (additive) | — | 2 |
| G18 | [x] 2026-10-24 (7a) Settings: graphics (shadows, particles, terrain LOD, vsync, fps cap, UI scale), gameplay (edge scroll, camera/zoom speed); Settings from the pause menu (today: fullscreen, resolution, 3 volumes) | SC1 | M | SettingsScreen, AppSettings, renderer flags, InGameScreen | — | 2 |
| G19 | [x] 2026-11-12 (10b-1) Keybinding editor (rebind any Hotkeys entry, reuse the clash check, saved) | SC1 | M | Hotkeys.cs (overrides), new `Menus/KeyBindingsScreen` | G14, G18 | 2 |
| G20 | [x] 2026-11-12 (10b-2) Range/intel overlays for the selection (weapon, radar, shield; today only while placing) | SC1 | S | Rendering overlay | — | 3 |
| G21 | cut 2026-11-14 (owner: split screen no; Q9) | — | — | — | owner Q9 | — |
| G22 | [x] 2026-11-12 (9b-2) Minimap options (resize, zoom, hide/show resources and units) | SC1 | S | Minimap | — | 3 |
| G23 | [x] 2026-11-12 (9b-1, 9b-2) Visuals: terrain self-shadows, low-poly unit LOD, death animations (aircraft spiral down, ships list and sink, structures collapse), ACU warp-in at start | SC1 | M | Rendering (+ effect event if needed) | — | 2 |
| G24 | [x] 2026-11-13 (11b-1) Voice announcer ("Comandante sotto attacco", "Lancio nucleare rilevato", 19 lines): Italian voice made with `espeak` (owner, 2026-11-13), files in `data/audio/voice/it` | SC1 | M | Audio + voice assets | owner Q7 | 11 |
| G25 | cut 2026-11-13 (owner Q4: no Italian localization, so no accent font) | — | S | — | — | — |
| G26 | Map files + curated map pack: save/load maps (heightmap, water, deposits, starts, props), 8-12 named maps with thumbnails, map picker in setup/lobby (host sends the map) | SC1 | M-L | `Rts.Sim/Map`, Menus setup/lobby, `Rts.Net` transfer | G10 | 2 |
| G27 | Terrain biomes (temperate, desert, tundra, lava, tropical) | SC1 | S-M | TerrainRenderer palettes + generator option | — | 3 |
| G28 | cut 2026-11-13 (owner Q4: no Italian localization) | — | — | — | owner Q4 | — |
| G29 | cut 2026-11-13 (owner Q2: no map editor; map files + pack + seeds cover variety) | — | — | — | owner Q2 | — |
| G30-G33 | removed from the plan 2026-11-11 (owner: improving the AI is no longer a goal; the AI of wave 5 stays). They were: AI personalities, AI team play, AI use of the new mechanics, AI think cost on 1024 | — | — | — | — | — |
| G34 | [x] 2026-11-12 (10a-1) Cross-OS determinism: software trig/exp (`DMath`) in all sim code + golden-value tests (Linux↔Windows games) | — | M | `Rts.Sim` wide (mechanical) | — | 2 (1 if Windows players) |
| G35 | [x] 2026-11-12 (10a-2) Observers (lobby slot, no fog, sends nothing) | SC1 | S | `Rts.Net/Lobby`, Net menus | — | 2 |
| G36 | [x] 2026-11-13 (10a-3) Multiplayer save/load (host saves, all reload with the same lobby) | SC1 | M | `Rts.Net`, Persistence, Net menus | — | 2 |
| G37 | Reconnect to a running game (host streams a save + command tail): [x] **done 2026-11-15** (12a-1: rejoin as the dropped player or late observer, Defeat-mode grace time, Connection lost + Reconnect) | FAF | M | `Rts.Net` | G36 | 3 |
| G38 | cut 2026-11-13 (owner Q6: online only on the LAN; NAT traversal and relay server out of the plan) | SC1 | — | — | owner Q6 | — |
| G39 | [x] 2026-11-12 (10a-2) Vote to drop, per-player lobby pings, chat sounds (host migration: later, below) | — | S-M | `Rts.Net`, Net menus | — | 3 |
| G40 | [x] 2026-10-24 (7a) Autosave (every 5 min, rolling 3) | SC1 | S | client Persistence | — | 2 |
| G41 | [x] 2026-11-13 (11a-2) Saves survive sim layout changes (field-level migration, blueprint remap by id) | — | M | Persistence | — | 3 |
| G42 | cut 2026-11-14 (owner: no interactive tutorial; Q1) | — | — | — | owner Q1 | — |
| G43 | cut 2026-11-13 (owner Q1: no campaign / story) | SC1 | — | — | — | — |
| G44 | cut 2026-11-14 (owner: no mod support; Q3) | — | — | — | owner Q3 | — |
| G45 | [x] 2026-10-24 (7a) **Release packaging**: self-contained Release build (linux-x64; win-x64 zip optional), data next to the exe, saves/replays/settings/screenshots in the user folder (today `saves/` = current dir), icon, `.desktop` launcher + desktop shortcut, version in the main menu, crash log | — | S-M | new `tools/package/`, csproj, SaveStore dirs, Program.cs | — | 1 |
- [ ] later (7b): G20 range/intel overlays for the selection (done in 10b-2); bookmarks are per session (not saved) with
  no on-screen list; class filters (Ctrl+Shift+L/A/N/E) have no "add" variant; Ctrl+A/Z/C, Alt+1-5, Backspace, Y and
  Alt+click pings were tested by unit tests and screenshot hooks only, not by hand in a game window (a desktop may grab
  Alt+digit / Alt+click); "structure lost" also fires on self-destruct (fixed in 10b-2); wall-sized structures toast "×N".
- [ ] later (8a): wall sections are separate 1×1 blocks (no joined corner/segment meshes); walls stop only direct
  shots of ENEMY armies and only up to their box height (arcing shells and tall far shots pass); the Salem's legs are
  client-only (no gait sound, far lower legs look like masts in steep top views); Shift-drag wall lines were checked
  in code, not by hand in a game window.
- [ ] later (12a-1): the LAN beacon could list the dropped player names (the list shows "rejoin / observe" for any running
  game; the host decides); the host cannot rejoin its own game; a second joiner waits for the first capture to finish;
  chat lines that arrive during the catch-up are not shown; Reconnect is offered even when the host closed the game on purpose.
- [ ] later (12b-2): the skirmish AI builds none of the stations or the Novax; Kennel drones are not drawn on fog
  ghosts; Hive beams end at the target's centre (they cross big meshes); not checked by hand: sandbox `kill` on a
  satellite, capture of a Novax center, engineers assisting the center (Hives tested only by roster tests).

### Proposed waves (2 agents each, disjoint files, one usage window each; start after (k) and (k-navy) merge)
Free keys today: O, I, J, W, F2-F4, F11, F12 (`HotkeyTableTests`). Each agent: AGENT_RULES block, cap 150k.
Agents that change sim results document the new reference hash of `Rts.Bench -- ai 30 256 42 hard,normal`.

#### Wave 6: core SupCom mechanics (P1) ✅
- 6a Commander & engineers (G1, G2, G3; G7 if time). Overcharge (energy cost, damage from storage, ACU only, key O,
  order button, fx/sound), commander death blast (hook in `Commander/`, NOT CleanupSystem: 6b owns it), patrol
  automation in a new `Economy/EngineerPatrol.cs` (+ the Patrol case), then teleporter + UEF drones + SCU jammer. Owns
  `Rts.Sim/Commander`, `Combat` (new OverchargeSystem file), ConstructionSystem, commander/SCU blueprints, client
  order button + model partials. Tests: OC damage/energy, blast radius, patrol reclaim/repair/assist, teleport, save
  coverage. Screenshots: OC shot, death blast, teleport.
- 6b Game options & team play (G4, G5; G6 if time). Victory modes, unit cap option + HUD counter + "cap reached",
  start resources, fog, speed lock, cheats, prebuilt units in setup AND lobby (lobby codec in `Rts.Net`); give
  units/resources, allied overflow, allies-only chat, diplomacy panel; score graphs. Owns GameSetup, CleanupSystem,
  Army (append), UnitTransfer, new EconomyShare/DiplomacyCommands, setup/lobby screens, NetGameConfig, Hud,
  EndScreen. Tests: each victory mode, cap, transfers, overflow, codec round trip, MP loopback with options.

#### Wave 7: something the owner can launch + everyday UX ✅
- 7a Release, settings, autosave (G45, G18, G40). `tools/package/` script (dotnet publish Release self-contained,
  data copied, icon, `.desktop` + desktop shortcut, Windows zip optional), user-folder paths for saves/replays/
  settings/screenshots, version label, crash log; graphics + gameplay settings and Settings in the pause menu;
  autosave. Owns tools/package, csproj, SaveStore dirs, Program.cs, SettingsScreen, AppSettings, InGameScreen, menus.
  Tests: paths + settings round trip; launch the packaged build from the shortcut (screenshot); DEV_GUIDE section.
- 7b Orders & selection UX (G14, G15, G16, G17; G20 if time). Selection filters, ACU key, camera bookmarks, jump to
  alert; right-drag formation facing; drag/delete waypoints, ferry route editing; notification pass with minimap
  flashes; pings (sim command, replays + MP). Owns `Input/`, Hotkeys (new entries), SelectionController, Minimap,
  GameAudio alerts, new overlay, new sim `Orders/QueueEditCommands.cs` + ping command (additive). Tests: hotkey
  table, queue-edit + ping sim tests, ping in replay/MP loopback. Screenshots.

#### Wave 8: content (P2) ✅
- 8a Missing units & walls (G8, G9; Atlantis dive from G11). Mech Marine, both strategic missile subs (submerged
  launch), Cybran carrier (reuse the Atlantis cargo/factory), T3 sonar platforms, UEF stealth field generator, Salem
  on land, wall sections. Owns `data/blueprints`, faction json (optional roles: AI ignores what it doesn't know),
  `Naval`, `Strategic`, `Transport`, Pathfinding blocked cells, model partials + `case` lines. Tests: roster tests,
  submerged launch, walls block paths/shots, carrier; `--scene` group; screenshots.
- 8b Maps (G10, G26, G27; re-cut 2026-11-11 into the modules 8b-1, 8b-2, 8b-3: HISTORY "(8b) Maps"). Trees/rocks props (reclaim, fall/burn), map file format + 8-12 curated named maps
  with thumbnails, map picker in setup/lobby, host sends the map in MP; biomes. Owns PropStore (additive kinds),
  `Map/` (new MapFile, props placement), PropRenderer, TerrainRenderer palettes, map picker UI, `Rts.Net` map
  transfer. Tests: file round trip, props reclaim, MP map hash, MapScaleTests; screenshots per biome.

#### Wave 9: visual polish ✅
- 9a AI: removed from the plan (owner, 2026-11-11: improving the AI is no longer a goal).
- 9b Visual & audio polish (G23, G22; G24/G25 if the owner says yes; re-cut 2026-11-11 into 9b-1 and 9b-2:
  HISTORY "Wave 9"). Terrain shadows, unit LOD, death animations,
  ACU warp-in, minimap options. Owns `Rendering/`, `Audio/`, Minimap. Perf: `--perf-log` before/after; screenshots.
  - [x] 9b-1 Death animations + ACU warp-in (2026-11-12): aircraft spiral down and crash on their wreck, ships list
    and sink, structures collapse, land experimentals and commanders get longer sequences, ACU warp-in at game start
    (flash, rings, hologram rise, sound); client only, hashes unchanged; `--scene deaths`, `DeathAnimTests`.
  - [ ] later: a sound/particle for wrecks settling after a ship sinks in shallow water; death sequences for
    units dying inside transports; per-model break-apart (parts flying off).
  - [x] 9b-2 Terrain self-shadows, unit LOD, minimap options (2026-11-12; ARCHITECTURE "Terrain self-shadows, unit
    LOD, minimap options"): shadows baked from the heightmap with the unit shadow map's sun (ground in the terrain
    vertex colours, units/aircraft by height), low-poly far units by vertex clustering (tank 296 → 82 tris), minimap
    size 75-175 %, wheel zoom 1-8×, resources/units/trees layers and hover buttons; Graphics rows + a "Minimap"
    settings tab; `--terrain-shadows`, `--unit-lod`, `--sun-elevation`, `--minimap`; client only, hashes unchanged.
  - [ ] later: the sun is fixed (a moving or per-map sun needs a re-bake: ~30 ms on 1024 maps in Release); trees, rocks and
    wrecks are not darkened by terrain shadows (props have their own shader); LOD meshes are built lazily on a
    model's first far frame (a small hitch the first time); a hotkey for minimap zoom.

#### Wave 10: multiplayer robustness + keybindings (in progress)
(re-cut 2026-11-12 into 10a-1, 10b-1, 10a-2, 10b-2, 10a-3: HISTORY "Wave 10")
- 10a Multiplayer (G34, G35, G36; G39 if time). `DMath` software trig/exp across the sim (mechanical, one hash
  change, golden-value tests), observers, MP save/load, vote to drop, lobby pings, chat sounds. Owns `Rts.Sim` math
  call sites, `Rts.Net`, Net menus. Tests: Net tests, `Rts.Bench -- mp`, replays still verify.
  - [x] 10a-1 Deterministic math (2026-11-12; ARCHITECTURE "Deterministic math (cross-OS)"): software
    Sin/Cos/SinCos/Atan/Atan2/Asin/Acos/Exp/Log/Log2/Pow in `DMath` (max 2 ulp, Pow 4 beyond |y·log2 x| > 16), every
    sim call site and `Vector*.Lerp` routed through it (grep test), golden 600-tick game hash test, `GameInfo.MathVersion`
    (old replays and old generated-map saves refused with a clear message), `Msg.ProtocolVersion` 4; cost < 1 % of the
    tick. Reference hashes changed (bench 2F09CD7D01AF287E; `ai 30 256 42` Player (Hard) after 12:00, C87C46C4EA726A82).
  - [ ] later: run the sim tests (golden test) and `Rts.Bench -- replay` of one Linux-made file on Windows and on
    ARM64; `Vector2/3` dot/length intrinsic paths are still unverified across ISAs (could be written out like Lerp);
    old saves on generated maps cannot load (would need the old MathF generator or the terrain embedded in saves).
  - [x] 10a-2 Observers, vote to drop, lobby pings, chat sounds (2026-11-12; ARCHITECTURE "Observers, drop votes, lobby
    pings (10a-2)"): observer list in the lobby (any number up to 16, Observe/Play, host moves/kicks, a full game puts
    joiners there), observers get every turn and send none, no fog + follow any army's view; a defeated player resigns
    and stays as an observer; "Waiting for X" banner: 5 s countdown then a Drop button, strict majority of the remaining
    players drops X (host can't be voted out); per-person pings in the lobby; UI cues for chat, join/leave, ready, start;
    `Msg.ProtocolVersion` 5; `--observe`, `--net-vote-demo`, `Rts.Bench -- mp ... obs=N`.
  - [ ] later: host migration (the host can't be dropped by vote; its loss still ends the game for everybody);
    observers joining a game already running (needs G37 catch-up); an observer that loads late only catches up at the
    normal sim speed (no fast-forward); dedicated sounds for chat/join (today the click/confirm/error UI cues).
  - [x] 10a-3 Multiplayer save/load (2026-11-13; ARCHITECTURE "Multiplayer save/load (10a-3)"): any player asks (Esc →
    Save Game, F5), the host orders a tick, every peer writes the same save (id + state hash) with the lobby; Multiplayer
    → Load Saved Game / `--host --load-mp FILE` opens a load lobby (saved slots claimed by name, Take, "AI plays" for a
    missing player, fixed faction/team/colour); a missing or changed copy is sent by the host in chunks; lockstep resumes
    at the saved tick; host autosave `mp_autosave_1..3`; protocol 6; `Rts.Bench -- mp ... save=TICK`.
  - [ ] later: in the load lobby the map panel and game options still look editable for the host (the net layer
    ignores the changes: show them read-only); a GUI client joining a load lobby, a save on a map file and a save while
    a peer resigned are tested headless only or not at all; a save from another build of `Rts.Sim.dll` can't be resumed
    (by design, no migration: 11a-2).
- 10b Keybindings & client leftovers (G19; G21 if the owner wants it, else G11 client items and G20/G22 leftovers).
  Owns Hotkeys.cs, new KeyBindingsScreen, the listed client files. Tests: rebinding + clash tests; screenshots.
  - [x] 2026-11-12 (10b-1) Keybinding editor: Settings → Keys (capture with modifiers, rows rebind whole, clash
    refuse/swap, reset one/all), saved in settings.json, camera/audio/dialog/panel keys moved into the table (ARCHITECTURE "Keybindings").
  - [ ] later: bind a second (alternative) key per entry from the editor; a warning when Shift+K is bound while K is
    another entry's key (Shift is free for most keys, both would fire); a search field in the Keys tab; ReplayScreen keys ignore modifiers.
  - [x] 2026-11-12 (10b-2) Selection overlays and client leftovers (ARCHITECTURE "Selection overlays"): range / intel
    rings of the selection (key I, setting "Range rings", Shift = allied structures, merged + capped at 128), wrecks
    and deposits remembered under the fog (never-explored ones hidden), enhancement swap / chain in one click, minimap
    zoom keys Ctrl+= / Ctrl+-, no "Structure lost" toast on self-destruct, unit panel no longer allocates with big
    selections (500 selected: 208 → 28 KB/frame), `--perf-log` lists the stages that allocate.
  - [ ] later (10b-2): camera bookmarks saved per map/seed + on-screen list; "add" variants of the class filters
    (Shift is taken by Ctrl+Shift+L/A/N/E: needs another modifier); sandbox F9 "select own only" option (enemies are
    already selectable there); joined wall corner/segment meshes; crush animation; the snapshot still carries every
    wreck / deposit (fog memory is client-side only, a modified client sees them); fog memory is not saved (after a
    load, fogged wrecks reappear when seen); the enhancement chain queue is client-side and not saved (a load stops
    after the current step); ~22 KB/frame left with 500 selected (input + placement ghosts walk the selection).

#### Wave 11 (to do; the owner's answers of 2026-11-13)
- **Planned:** G12 pathing + G41 save migration (one pair, sim-side, no UI work), G24 voice announcer (the owner said
  yes; Italian, made with `espeak`: owner, 2026-11-13). Pair them so the sim work and the audio work do not share files.
- **Cut from the plan (owner, 2026-11-13):** campaign (G43), map editor (G29), Italian localization (G28, G25), online
  outside the LAN / relay server (G38; LAN and Tailscale/ZeroTier stay the way to play with friends).
- **Cut (owner, 2026-11-14):** interactive tutorial (G42), mod support (G44), split screen / second monitor (G21).
- **Yes (owner, 2026-11-14), planned, not started:** FA units (G13) and reconnect (G37). Both were explained to the owner
  first. No module has been launched for them.
- **Mod support estimate (owner asked, for later):** S-M, after G45 (done). Work: an overlay loader on `BlueprintDb` for
  `mods/<name>/` JSON, an enable list in the menus, a mod hash in the lobby so every MP player loads the same set, and
  saves that record their mods. No script mods.

### Questions for the owner
1. **Campaign / story missions?** Recommendation: not now. First a short interactive tutorial (G42, one window) on a
   small scripted-scenario system that a campaign could reuse later; a full SupCom1-style campaign (2 × 6 missions,
   handmade maps, dialogue) costs many windows.
2. **Map editor?** Recommendation: no full editor; map files + a curated map pack (wave 8) and seed browsing cover
   play variety; terrain brushes in the sandbox later if you want to shape maps.
3. **Mod support?** Recommendation: yes but small (S-M), after packaging: `mods/<name>/` folders that add or override
   unit/faction JSON, an enable list, the same mods checked in MP. No script mods.
4. **Italian localization?** Recommendation: yes, as its own agent in wave 11 when the UI has settled (every UI
   string goes to a table, plus a font with accents); English stays available, docs stay English.
5. **How big a release step?** Recommendation (wave 7): a Linux Release folder + desktop shortcut + icon, saves in
   your user folder; a Windows zip as a cheap extra; no installer, Steam or itch.io for now.
6. **Online play outside the LAN / with Windows friends?** Recommendation: today Tailscale or ZeroTier (no code, acts
   as a LAN) or port forwarding; `DMath` (wave 10) only matters if Windows players join; a relay server needs a
   hosted machine (running cost): skip unless you want games with strangers.
7. **Voice announcer?** Recommendation: keep beeps + on-screen messages (all audio is synthesized, no asset files);
   a voice would mean the first recorded/generated audio assets (Italian or English?): your taste.
8. **Forged Alliance units for UEF/Cybran** (Broadsword, Wailer, Continental, Novax, Megalith, Brick...)?
   Recommendation: not until the SupCom1 list (G1-G45) is done.
9. **Split screen / second monitor?** Recommendation: skip (L cost, little use on one screen) unless you play on two
   monitors.

**Answers recorded 2026-11-13** (WORKFLOW "Owner decisions"; the list above keeps the original recommendations):
1. Campaign / story: no, cut (G43). Tutorial (G42): no, cut (2026-11-14).
2. Map editor: no, cut (G29).
3. Mod support: no, cut (G44, 2026-11-14). Estimate was S-M.
4. Italian localization: no, cut (G28, G25).
5. Release step: the owner does not care; no further release work planned (G45 stays as delivered).
6. Online outside the LAN / with Windows friends: LAN only, cut (G38).
7. Voice announcer: yes (G24, Wave 11). Language: Italian; voice: `espeak`, already on the machine (both answered
   later on 2026-11-13: "usa espeak", "e la lingua italiano"). The on-screen texts stay English.
8. FA units (G13): no separate answer; the recommendation holds, parked until G1-G45 is done.
9. Split screen / second monitor (G21): no, cut (2026-11-14).

**Answers recorded 2026-11-14:** tutorial (G42) no, cut; mod support (G44) no, cut; split screen (G21) no, cut; FA units (G13) yes, planned; reconnect (G37) yes, planned. Nothing started yet.

## Phase 0 — Foundation ✅ (2026-10-10)
- [x] .NET 10 solution: Sim / Client / Tests / Bench
- [x] Deterministic sim core: UnitStore SoA, handles, DetRandom, Par (deterministic parallel chunks)
- [x] Threaded SimRunner (10 Hz), pooled snapshots, client interpolation
- [x] Blueprint JSON loader, 19 UEF T1 blueprints
- [x] Procedural symmetric map generator (deposits, start plateaus)
- [x] Commands/orders: move, attack-move, patrol, attack, guard, stop, formations, shift-queue
- [x] Basic movement (steering, turn rate, separation, terrain passability)
- [x] Client: terrain chunks, units as boxes, strategic icons, selection, orders, HUD, screenshot mode
- [x] Tests: determinism across thread counts, movement; benchmark (6k units ≈ 1.7 ms/tick)

## Phase 1 — Core gameplay (wave 1, parallel agents) ✅ merged 2026-10-10
- [x] **Combat** (merged 2026-10-10): targeting with priorities/layers/staggered scans, turrets, lead aiming,
      ballistic artillery, bombs, beams, homing missiles, flak, layer-filtered area damage (bench 6k units ≈ 3 ms/tick)
      - [ ] later: terrain blocking direct fire (EnergyPerShot: wave 4g; veterancy, idle aircraft engage: wave 4f)
- [x] **Economy & construction** (merged 2026-10-10): flow economy with efficiency/stall, engineers
      build/assist/repair/reclaim, factories with queue/repeat/rally/refund, deposits, storage, wrecks (PropStore)
      - [ ] later: reclaim energy from units (capture, pause, adjacency, factory drive-out: wave 4f)
- [x] **Pathfinding & movement** (merged 2026-10-10): HPA*-style sector regions + portals, cached goal fields,
      corridor A* + string pulling, formation path sharing, per-tick solve cap, air orbit, naval/hover/amphibious,
      priority separation, stuck → repath (1024 map, 6k units ≈ 2.5 ms/tick)
      - [ ] later: exact unit clearance, per-unit MaxSlope, air landing/refuel, async nav build (first tick ~180 ms on 1024)
- [x] **Client visuals** (merged 2026-10-10): procedural models for all shapes, instancing + culling, unit shadows,
      team colors, construction hologram, projectiles, particles/decals, role icons, sky, water shader, smooth camera
      (6k units: 170–360 FPS uncapped on Radeon 780M)
      - [ ] later: terrain shadows, effects scaled by game speed, wreck (PropView) rendering
- [x] **UI** (merged 2026-10-10): build menu with tabs/tooltips/hotkeys, placement ghost (client-side validity,
      deposit snap), factory panel (queue, progress, repeat), unit panel, order buttons, minimap, stall warning
      - [ ] later: kills in snapshot, structure rotation in sim, drag-to-place lines, custom font

## Phase 2 — A playable skirmish
- [x] Fog of war + radar (merged 2026-10-11): per-team bitset grids (vision/radar/sonar/omni/explored), parallel
      deterministic, ghosts of last-seen structures, fog-filtered snapshots, radar blips, client fog shader + minimap, F7/--nofog
      - [ ] later: fog wrecks/deposits, drop Attack orders on targets lost in fog, intel cost < 1 ms on 1024
- [x] Skirmish AI (merged 2026-10-11) — `src/Rts.Sim/AI`: deterministic in-sim AI issuing Commands; perception
      layer + threat maps, opening build order, expansion, power balance, air factory, PD/AA, waves to reachable targets,
      retreat/defense, Easy/Normal/Hard; ~0.01 ms/tick per AI; `Rts.Bench ai` headless matches
      - [x] wave 4a (AI resume): fog-fair perception (RespectIntel=true: ghosts, threat memory, staleness, commander
            last seen), land/air scouts + radar, staging on the walking route, reinforcement batches, regroup,
            recall when the base is losing, no army retreat, late-game push + snipes, terrain line of fire for
            non-forced targets (sim: `Combat/LineOfFire.cs`), Hard: artillery-heavy mix + micro (focus fire,
            pull-back, raids, snipes); ~0.02-0.03 ms/tick per AI. Bench 30 min/256/4 land presets: NvN ends by
            commander kill in ~86 %, Hard beats Normal in 86 % (166-8-18 of 192), Easy loses 23/24; 4p FFAs on 512 end
      - [ ] later: Highlands/Canyon NvN stalemates (equal armies trading), Hard vs Hard ends only ~69 %; T1 artillery
            looks too cost-efficient (balance); AI uses T2/T3, navy, strategic weapons, experimentals, transports
            (navy + drops done 2026-10-23, k-navy: Archipelago 256 NvN ends 2/6 by 30 min, was 0/6; k-navy 3: LZ and
            landed objectives avoid the enemy commander: 7/24 by 30 min after the land balance pass, 4/24 without)
      - [ ] later (k-navy): island drops still lose to big home armies on small islands (synchronized waves, pausing
            contested LZs and LZ freezing were tried and hurt, AI_TUNING "Navy and transports"); Hard builds few land
            units on islands (drops 3x fewer than Normal, loses 7 of 8 finished games to Normal); drops on land maps
            with cliffs. Engineer ferries not needed (engineers are amphibious).
- [x] Better map generator (merged 2026-10-11): presets Plains/Lakes/Highlands/Canyon/Archipelago, guaranteed land connectivity, tests
- [x] Main menu / game setup screen, victory/defeat screens (merged 2026-10-11):
      GameSession owns fog/wrecks/audio/cursor hints; setup AI slots → `Army.IsAI` + `AiDifficulty` (in-sim AI);
      fog ViewArmy = local human (defeated player "Keep Watching" = fog off); settings: master/effects/music
      volumes (saved) on an app-wide `AudioSystem` (menus: clicks + music); end screen `ArmyStats`
      - [x] AI on new presets: builds and fights everywhere; most NvN games end by commander kill (see Skirmish AI)
      - [x] AI uses everything (wave 5 k, 2026-10-24): T2/T3 tech with budget/pressure switch, shields, TML, strategic
            projects, enhancements, SCUs, air T2/T3; duel tool (`Rts.Bench duel/duelmatrix`), land balance pass, Cybran/UEF
            parity (UEF T1 tank shells 30 -> 40: CvU 51-21 -> 39-35), Normal defaults + Hard preset (HvN 102-52 at 45 min),
            lab scripts `tools/ai-lab`. Numbers: AI_TUNING "Final numbers of agent (k)".
- [x] Audio (merged 2026-10-11): 55 procedural SFX + ambient wind + generative music, positional, voice-limited,
      graceful without audio device (`--nosound`); wreck rendering; context orders (reclaim/repair/assist);
      kills + veterancy stars in unit panel; effects follow game speed
      - [ ] later: a human listening pass on the sounds (volume settings: menus branch)

- [x] Sandbox mode (agent e, wave 3): main menu "Sandbox" / `--sandbox` / `--exec "cmds"`; side panel (F9) with every
      blueprint (grouped, searchable, 1/10/50/100 per click, any army, construction sites), cheats (infinite resources,
      instant build, build anywhere, reveal map), AI on/off + difficulty per army, victory on/off (default: never ends),
      speed/pause, selection kill/delete/heal/damage/give/finish, clear area, nuke (`NukeFx`: flash, shockwave, fireball,
      mushroom cloud, scorch, deep boom; wrecks vaporized); console (F10 / `) with fuzzy unit names, history, Tab
      completion, help overlay. Sim: `SandboxSystem` + 16 tests; client parser tests (`SandboxConsoleTests`).
- [x] Sandbox × strategic (merge, 2026-10-12): `nuke x,z` / panel NUKE launch a REAL strategic missile
      (`StrategicApi.LaunchNuke`, from the nearest own nuke silo, else the commander, else the map edge: launch
      warning, anti-nukes intercept it, shields knocked down); `nuke instant x,z` / panel Blast = the detonation at once;
      instant build fills silo stockpiles; "Strategic & shields" spawn group; one `EffectKind.Nuke` → `NukeFx` + one
      sound for every nuke; real nukes vaporize wrecks in the crater too. Tests: `SandboxNukeTests`.
      - [ ] later: select enemy units for the actions (box-select only picks own units)
- [x] (12c-1) Sandbox: unit catalog and unit groups (2026-11-16): F9 panel tabs Units | Groups | Tools; Units = a
      catalog by kind / tech / faction ("Army's" default, "All" tags each cell) + search, a 2-column icon grid, a
      Recent strip; Groups = 24 ready-made groups of `data/sandbox/groups.json` (armies T1-T3 and with experimentals,
      air, navy, economy blocks, bases, test targets; roles resolve per faction) placed in formation with one click,
      optional mirrored copy for the enemy; console `group`, `groups`, `panel`. No sim change. Tests:
      `SandboxCatalogTests`, `SandboxGroupConsoleTests`, `SandboxGroupSpawnTests`.

## Phase 3 — SupCom depth
- [x] T2 and T3 tech (wave 3, agent a, 2026-10-12): in-place upgrades (`UpgradeSystem`: land/air factory, mex,
      radar→omni; own build power + engineer assist, factory queue pauses, mex keeps producing, cancel refunds, same
      handle), 30 UEF T2/T3 blueprints (engineers, factories, mex, pgen, mass fab, PD, flak, SAM, omni, Pillar,
      Riptide, Brimstone MML, Sky Boxer, Titan, Percival, Demolisher, gunship, Janus, Wasp, Ambassador, spy plane),
      T2/T3 models, upgrade tile/U hotkey/progress bars/hologram, build-menu tier pills, `--tech-demo`
- [x] Shields, tactical missiles, artillery structures, strategic nukes + anti-nuke (wave 3, agent b, 2026-10-12):
      `Rts.Sim/Strategic` (shield domes absorb outside shots/splash, collapse + recharge, drop on energy stall; silo
      stockpiles + `OrderType.Launch`; TML cruise missiles, TMD; nuke high arc + two-ring blast that knocks shields
      down, anti-nuke), 9 UEF blueprints (T2/T3 shield, Parashield mobile shield, TML, TMD, nuke silo, anti-nuke,
      T2/T3 artillery), `StrategicApi.LaunchNuke` (used by the sandbox nuke), dome shader + ripples, missile trails,
      nuke explosion (`NukeFx`, shared with the sandbox) + flash + sound, launch mode (L), global launch warning,
      `--scene strategic`
- [x] Naval (wave 3, agent c, 2026-10-12): naval factories T1→T2→T3 (in-place upgrades), frigate, attack sub,
      destroyer (guns + torpedoes + torpedo defense), cruiser (AA + missiles), battleship, T2 torpedo bomber, T1/T2
      sonar, torpedo launcher; water placement (`NavalRules`, client ghost), torpedoes (run under water, home, die on
      shore), rate-limited torpedo defense, subs only seen by sonar/omni and only hit by torpedoes; Archipelago sea
      lanes + harbor beaches (playable: coast reachable, battleship lanes between starts); client: ship models, wakes,
      torpedo bubble trails, dim submerged subs, sonar ring, `--scene naval`
      - [x] AI builds and uses navy + transport drops on island maps (wave 5 k-navy, 2026-10-23; AI_TUNING "Navy and
            transports")
      - [x] ships steering around each other in narrow channels (11a-1, 2026-11-13: oncoming hulls steer to their
            right, the higher index brakes and queues; ARCHITECTURE "Pathing: clearance, slope classes, channels")
- [x] Experimentals (2026-10-13, wave 4g): data-driven `Experimental` block (crush, delayed death blast, big wreck), Tech 4 + "EXP"
      build-menu tier, built by T3 engineers / SCUs / ACU with T3 Engineering, mobile sites shared by assisting engineers;
      **Fatboy** (mobile factory building T1–T3 land units while moving, bubble shield, gauss cannons, riot gun, flak) and
      **Mavor** (strategic artillery, range 1500, 20000 energy per shot via `EnergyPerShot`); "Experimental detected" alert + sound
      - [ ] later: Monkeylord/Czar-like experimentals (2nd faction), crush animation, shield HP kept on enhancement swap,
        Mavor's low arc can hit hills at short range (higher/medium arc), Mavor target priority (it shoots any visible enemy)
- [x] Commander enhancements (2026-10-13, wave 4g): slots LeftArm/RightArm/Back with prerequisites (blueprint variants per slot
      combination), built on itself over time like an upgrade (drain, assist with Guard, cancel refunds, any order interrupts),
      remove = instant without refund; ACU: Heavy Antimatter Cannon, Zephyr Amplifier, Advanced/T3 Engineering, Resource Allocation,
      Personal Shield → Shield Generator Field, Tactical Missile Pack; enhancement panel, model attachments
      - [ ] later: Stop cancels the enhancement, replace an occupied slot in one click, mobile TML moves into range
- [x] Quantum Gateway + Support Commanders (2026-10-13, wave 4g): T3 gateway builds SCUs (T3 engineer + cannon, own enhancements:
      High Explosive Ordnance, Rapid Fabricator, Resource Allocation, Personal/Bubble Shield); SCU death never defeats the army
- [x] Commander kit & engineer automation (2026-10-24, wave 6a; ARCHITECTURE "Commander kit & engineer automation"):
      G1 ACU Overcharge (energy-fed shot, damage from stored energy, structures x0.5, ACUs capped; key O + orders
      button, fx/sounds), G2 commander death blast (two-ring nuke-like blast 1.5 s after death, smaller ACU mushroom),
      G3 patrol automation (patrolling engineers/ACU/SCU repair > assist > reclaim props near the route), G7 Personal
      Teleporter enhancement on both ACUs (10 s charge, 5000 E + 50 E per unit of distance; key J + button, arc/cost
      overlay, charge/arrival fx and sounds, back-pack model); console `overcharge`, `kill r at x,z`, `teleport x,z`
      Reference match `ai 30 256 42 hard,normal` unchanged in play (Hard 15:35, identical stats), new hash
      BF85B7DBBF03D949 (the new commander state is mixed into the hash)
      - [ ] later: UEF Engineering Drones (C-D1/C-D2 ACU enhancement), UEF SCU Radar Jammer enhancement (rest of G7)
      - [ ] later: Overcharge reload/charge in the snapshot (button
            shows ready from stored energy only); patrol test for the unreachable-target cooldown (needs a cliff map)
- [x] Game options & team play (2026-10-24, wave 6b; ARCHITECTURE "Game options & team play"): G4 options in the
      skirmish setup AND the lobby (victory assassination/supremacy/annihilation/sandbox, unit cap 250-1000 + HUD
      "units n/cap" counter with amber/red + toast, start resources low/normal/high (bank), fog normal/explored/none,
      speed adjustable/1x/2x locked, cheats (F9/F10 sandbox tools in a normal game), prebuilt base), `--options SPEC`,
      lobby codec (protocol 2); G5 give units / mass / energy to allies, allied overflow sharing, allies-only chat
      (Shift+Enter), F4 diplomacy panel, `--teams`, `--diplomacy`; G6 score history every 30 s (saved), end-screen line
      chart per army (score, incomes, units, kills, mass collected), score column in the diplomacy panel.
      Defaults = old behavior: reference match unchanged (Hard 15:35, hash BF85B7DBBF03D949)
      - [ ] later: share-until-death / full share of a defeated ally's units (SupCom "share conditions"), alliances
            changed during the game (today teams are fixed by the lobby), gifting units beyond the receiver's cap
      - [ ] later: save field migrations for the new 6b fields (`SimWorld.Options`, `Army.UnitCap/StartBank*`,
            `ArmyStats` gifts + `History`) so pre-6b saves load (header `GameInfo.Options = null` = defaults), allies-only chat in
            the lobby and in single player (AI allies), score graph hover/values, frame-timing text overlaps the
            diplomacy header in screenshot mode
- [x] Release, settings, autosave (2026-10-24, wave 7a; ARCHITECTURE "Client" user folders/settings bullets, "Save/load"
      autosave bullet, DEV_GUIDE "Packaging"): G45 `bash tools/package/package.sh [linux|win|all]` → self-contained
      `release/RtsGame-0.7.0-linux-x64.tar.gz` (36 MB) / `-win-x64.zip` (37 MB) with data/, `release.txt` marker
      (user folders `~/.local/share/RtsGame`), procedural icon, `.desktop` + `install-desktop.sh` (tested with a
      temporary HOME only), version label in the main menu, crash log `~/.local/share/RtsGame/crash.log`. G18 settings
      tabs Audio & Display / Graphics (shadows, particles, terrain detail, VSync, FPS cap, UI scale) / Gameplay (edge
      scroll, pan/zoom speed, autosave), all live, Settings in the pause menu. G40 autosave every 5 min of game time,
      rolling `autosave_1..3`, not in replays/sandbox/MP/screenshot runs (`--autosave-every TICKS` for tests).
      - [ ] later: install the desktop shortcut on the owner's machine (ask first); F12 screenshots go to the cwd
            (raylib built-in capture; the launcher sets `Path=` to the user screenshots folder); Settings and autosave
            in multiplayer (needs an in-screen overlay: leaving NetInGameScreen stalls lockstep); live effect of
            shadows/particles/UI scale only unit-tested (screenshot runs use defaults); signed/AppImage/Flatpak builds
- [x] Transports/ferry, air staging, engineer assist chains (wave 4, agent h, 2026-10-13): one cargo mechanic
      (`Rts.Sim/Transport`; carried units off the map, untargetable, die with the carrier); C-6 (T1, 6 slots) and C-14
      (T2, 12 slots, AA + riot gun) VTOL transports; orders Load / Unload / Transport-to (cargo split among the
      transports) / Ferry (beacon → drop, repeats) / Dock; aircraft fuel (half speed when empty) + auto-return; T2 Air
      Staging (repairs/refuels, releases when done); Atlantis experimental carrier (builds, carries and launches
      aircraft); engineer assist chains (guard a guard → helps the root builder; guards repair first); client:
      models, cargo hanging under transports, context clicks, order buttons, cargo counter, fuel bar, ferry lines,
      `--scene transport`
      - [x] Atlantis dive (Sub layer + `StartSurfaced`, no dock/launch/SAM while submerged; AtlantisDiveTests)
      - [ ] later: staging repair cost, T3 heavy transport, emergency drop, gunship VTOL hover
      - [x] merged with wave 4f polish (2026-10-14): shared hotkeys E (transport-to with transports selected, else
            capture) and D (subs dive + aircraft dock); captured carriers take their cargo along (not when carrying a
            commander); pausable Atlantis factory; boarding ends the factory roll-out
- [x] Faction infrastructure (2026-10-14, agent j): `data/factions/<id>.json` (commander, color, roles → blueprint ids,
      70 required + 15 optional roles), `FactionDb` on `BlueprintDb.Factions`, `UnitBlueprint.Faction`, per-army
      `Army.Faction` from the setup (random = from the seed), faction commander; AI + strategic code use roles (no
      `uef_*` ids in the sim); client: FACTION column in the skirmish setup, `--faction`/`--factions`, sandbox FACTION
      filter, saved in client data/save headers; bench `[factions]` arg; ARCHITECTURE "Factions" contract
- [x] Second faction: Cybran (2026-10-23, wave 5l; ARCHITECTURE "Cybran faction & stealth/EMP"): `cybran.json` + 80
      `cybran_*` blueprints (full SupCom1 roster, ACU/SCU enhancements, Monkeylord, Soul Ripper, Scathis, ED1→ED5
      shield chain); sim: radar/sonar stealth, cloak, stealth fields (omni beats them), EMP stun (Medusa, SCU),
      seabed walkers (Wagner, Monkeylord); distinct `cy_*` models for every unit; status visuals (own cloaked units
      translucent, stun sparks, stealth-field ring); `--scene cybran[:group]`; Cybran vs UEF AI 8/5/5 (AI_TUNING)
- [x] SupCom polish (2026-10-14, wave 4f): collapsed/paused shields pay no upkeep, recharge only without stall; domes
      absorb bombs/shells from above and bombs released inside; ship hull separation (subs vs subs, surfaced subs vs
      ships); sub dive/surface (D); adjacency bonus (pgens cut energy use, storages boost mex/pgens; placement lines);
      veterancy (+10% HP and regen per level); pause (H: factories, engineers, upgrades, enhancements, silos, fabs,
      shields, radar); capture (E / right-click enemy with engineers); units drive out of factories, aircraft take off
      from the pad; Attack orders dropped when the target is lost in fog; idle aircraft engage; Shift+drag structure
      lines; sandbox selects/orders any army (`--select any:<id>`); default cameras for `--scene strategic[:x]`/naval
      - [ ] later: the Fatboy drops units at its back without a drive-out
        (done in wave 5n: factory exits skip sides with parked units; fire states, captured targets held)
- [x] Mass fabricators (T2/T3), adjacency bonus (wave 4f)

- [x] Map props: trees and rocks (2026-11-12, module 8b-1; ARCHITECTURE "Map props"): `PropStore` kinds (wreck /
      tree / rock) + unsaved spatial grid; `Map/MapProps` places symmetric forests and rock fields on every preset
      (4 players: 256 = 460, 512 = 2660, 1024 = 10816 props); engineers/AI reclaim them (trees energy, rocks mass);
      trees fall under moving units, burn in area damage (burnt = less value, spreads), nukes clear forests;
      `PropRenderer.Nature` (instanced, near/far LOD, fall/burn looks); reclaim tooltip; `--scene props[:fire|:rocks]`
      - [ ] later: trees cast no shadows (the shadow pass is in UnitRenderer); a fallen tree that ignites replays its
        fall animation (needs a FallTick field); trees on the minimap; old saves/replays refused (layout change)
- [x] Map files, map pack, map picker (2026-11-12, module 8b-2; ARCHITECTURE "Map files"): versioned `*.rtsmap`
      (`Map/MapFile`: heights, water, deposits, starts, props, name, content hash; bit-exact round trip, Brotli),
      `MapLibrary` + `MapChecks` (generator guarantees); `Rts.Bench -- mapexport` (+ `--pack`, `--scan`); 10 named
      maps in `data/maps` (2-8 players, 256/512/1024, 2373 KB, spec `tools/maps/pack.txt`); fewer players than starts
      = spread subset; skirmish setup "Map" picker (Random map keeps the generator rows) + `--mapfile NAME`; saves and
      replays record map id + hash and refuse a missing or different file; generated maps unchanged
      - [ ] later: saves of a map loaded from a path outside data/maps reload only if the file is copied there; map
        files in the lobby / multiplayer (8b-3); a user maps folder (release mode); a map editor
- [x] Maps in multiplayer + biomes (2026-11-12, module 8b-3; ARCHITECTURE "Maps in multiplayer and biomes"): the host
      picks a map file in the lobby (Map + Biome rows); clients with the same file (id + content hash, data/maps or
      `downloaded_maps`) use it, the others download it from the host (32 KB chunks, 256 KB window, progress line,
      Ready off until verified; hash checked off-thread), net protocol 3 (old peers refused); net replays record the
      map; `Rts.Bench -- mp ... map=ID biome=X`; biomes temperate / desert / tundra / lava / tropical (map file header
      byte, generator/skirmish setting, `--biome`, setup + lobby rows; terrain, water, sky, minimap and preview
      palettes, biome trees and rocks; no effect on the sim); `mapexport --biome B`; 884 KB map in ~120 ms on loopback
      - [ ] later: resume a broken download (it restarts from zero); biomes for the pack maps (all Temperate now);
        a lobby map browser with thumbnails; a client-side cache limit for `downloaded_maps`

## Phase 4 — Scale and polish
- [x] 1024 maps with 4–8 players, 5k+ units at 60 FPS (wave 5m, 2026-10-16; ARCHITECTURE "Performance & scale"):
      Par worker pool without allocations, stage profiler (bench + client `--perf-log`), JIT warm-up thread + loops
      optimized at once (tick spikes gone: 8 AIs on 1024 max 12 ms, was 217), nav grids at load + parallel graph
      builds, goal-field array reuse (AI games 10 KB/tick, was ~125), intel 0.33 ms with 8 armies; client terrain
      chunk LOD + skirts (GPU 8.2 → 2.8 ms whole 1024 map), instanced particles, deposit/minimap culling (4.8k units
      in battle: CPU 1.6 ms/frame); 6/8-player maps on 512/1024 checked fair for every preset (`MapScaleTests`).
      - [ ] later: a region graph built mid-game (first unit of a new layer/size) costs ~14 ms on 1024; low-poly unit
            LOD (units:gather 0.8 ms + GPU 1.8 ms at 3.3k units drawn); snapshot build ~0.3 ms avg
- [x] Save/load, replays, desync detection (wave 4, agent i, 2026-10-14): automatic deep serializer of the whole sim
      (`Rts.Sim/Persistence`: IL codecs, shared refs, blueprint/terrain by id, per-type layout check, Brotli files;
      `[NoSave]` + `IAfterLoad` for caches), save → load → continue = identical state/hash (1 and 4 threads, test with
      every blueprint, AIs, missiles, nukes, upgrades, enhancements), coverage guard test (`SaveCoverageTests`).
      Replays = initial state + command log + `StateHash` every 10 ticks (≈0.01 ms/tick); `ReplayPlayer` with desync
      detection and backward seek (checkpoints). Client: every game recorded (written at the end and on quit), pause
      menu Save Game + F5/F6 quicksave/quickload, main menu Load Game / Replays lists, replay viewer (pause, 0.5×–16×,
      timeline seek, fog per army or all, DESYNC banner), sandbox setups saveable, clear errors for damaged/incompatible
      files; `Rts.Bench replay <file>` / `savebench`. Late game (512 map, 4 AIs, 25 min, 6.6k units): save 1.8 MB,
      capture 86 ms + background encode 99 ms, load 0.3 s; replay 165 KB, headless verify ≈150× real time.
      - [x] wave 5n: container version + migration steps (`SaveMigrations`, v2), pause menu "Load Game", F7 updates
            the replay view selector
      - [x] later: saves don't survive sim LAYOUT changes (done in 11a-2: field-level migration, see G41)
      - [ ] later: seek checkpoints cost a short hitch every 60 s of game time; multiplayer reuse (autosave: done wave 7a)
      - [ ] later: (11a-2) saves made before 11a-2 (state format 1, no blueprint table) keep the strict blueprint rule: any blueprint
            change refuses them; replays stay bound to the exact build (a migrated save restarts its replay log)
      - [ ] later: (11a-2) blueprint indices are still plain ints kept in a central field table (`BlueprintIndexFields`) guarded by a name
            heuristic; a typed `BlueprintId` would make a missed field a compile error. A removed blueprint id used by the save refuses it
            (no replacement mapping); no UI shows the migration report (only `LoadedGame.Migration`)
- [x] Lockstep multiplayer (2026-10-16, wave 5 o): new `src/Rts.Net` (no raylib). TCP length-framed protocol, host
      relays turns (star), LAN discovery (UDP 47625), join by ip:port; lobby with 8 slots (human/AI/open/closed),
      faction, team, color, AI level, ready, host map options + live preview, chat, kick; one turn per player per
      tick, input delay adaptive to ping (1..30 ticks), sim holds until every turn is in ("Waiting for X"); speed and
      pause negotiated; StateHash at load + every 10 ticks → desync banner + replay dump; drop after 10 s silence →
      AI takeover or defeat (host option), host lost → client continues offline; every MP game writes a normal
      replay. Client: Multiplayer menu (Host / Join / LAN list), lobby, net loading, in-game chat (Enter), players +
      pings panel, Esc menu without pause; CLI `--host [port]`, `--join ip:port`, `--name`, `--autostart`.
      Tests: Rts.Net.Tests (21: framing, codecs, lobby, factions, 2–4 peer loopback matches with random commands,
      drops, desync, speed, LAN), `Rts.Bench -- mp` (4 peers 1200 ticks in 1.3 s, all hashes equal; drop variant),
      two windows on one machine. Float determinism review in ARCHITECTURE "Multiplayer".
      - [ ] later: software trig in `DMath` (cross-OS games can desync: libm vs UCRT), reconnecting, observers,
            host migration, saving/loading MP games, lobby pings per player, chat sounds, NAT traversal/relay server
            (today: port forwarding), "Waiting for X" → vote to drop
- [x] Voice announcer (2026-11-13, wave 11b-1, gap G24; ARCHITECTURE "Voice announcer (11b-1: files)", DEV_GUIDE "Voice
      announcer"): 19 spoken Italian lines (on-screen text stays English) on top of the beeps and toasts: commander / base /
      units / ally under attack, structure lost, nuclear launch detected / strategic missile launched, tactical launch
      detected, enemy experimental detected, enemy / allied commander destroyed, enemy / ally defeated, experimental
      complete, enhancement complete, upgrade complete, mass / energy low, unit cap. Line table `data/audio/voice/lines.json`
      (text, priority, cooldown, maxWait) read by the game and by the generator `tools/voice/generate.py` (espeak `it+m3` +
      ffmpeg trim, band-pass, echo, loudness; 22050 Hz mono WAV, 1.5 MB). Queue: one line at a time, priority first, stale
      lines dropped, per-line cooldowns. Settings → Audio: Voice on/off + Voice volume. `--voice-test` plays every line.
      Tests: `VoiceTests` (10).
      - [ ] later: voice lines for victory / defeat, own commander lost, allied pings; a second language (the layout is
            per language: add `text.<lang>` + `languages`, regenerate, pick the language in settings); a nicer voice
            (espeak only; mbrola voices are listed but the mbrola binary is not installed)
