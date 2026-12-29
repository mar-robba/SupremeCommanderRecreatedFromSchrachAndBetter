# Roadmap 2 — toward Supreme Commander (waves 13-22)

Written 2026-11-16 by the orchestrator at the owner's request, from six audits of `main` (one per track, each by its
own agent, against the code, the data and the architecture docs). **This file is the map: goal, order, waves, rules,
decisions, questions.** The module specifications (must-haves, files owned, checks, risks, and the pages of the
technical documentation in [research/](research/INDEX.md) each module builds on) are in [roadmap2/](roadmap2/), one
file per track. [ROADMAP.md](ROADMAP.md) holds the current state only: "▶ NEXT STEPS", the
"Waves at a glance" table and the open "later" items.

State: waves 13-17 closed, wave 18 in progress (each module's state: section 6). **Since 2026-12-24 the development of the AI is not to be done**: A9-A13 stay
written here, marked ⛔, and nobody starts them; A14, a simple roster check, does their part of the testing (section 3). The owner read the plan on 2026-11-16 and
answered its questions (sections 13 and 14). **Adapted on 2026-12-22** to the owner's model library and to tracks C and R:
what they do has left the waves (section 5a).

## 1. Goal and yardstick

The owner, 2026-11-16: the first roadmap is finished; the next one is "un lavoro mastodontico" that brings the project
"quanto più possibile alla tecnica e bellezza e compiutezza di Supreme Commander", inside the standing rules (two
factions, no more). Where we can build something better than what Supreme Commander had, we build the better thing
and do not copy the worse one.

Three yardsticks, each with numbers measured today and the number the plan ends on (section 9):
- **Technique**: scale (map size, unit count, tick cost, threads), movement, LAN, saves, tests.
- **Beauty**: the picture and the sound: frame pipeline, terrain, unit models and animation, effects, water, HUD,
  audio.
- **Completeness**: every Supreme Commander 1 and Forged Alliance unit, ability, rule, order and lobby option of UEF
  and Cybran, with Supreme Commander's numbers.

The reference for rules and numbers is Forged Alliance as played today (FAF, balance 3810); "SupCom" below means that
unless a row says SC1.

## 2. Where the project stands (the audits in ten lines)

| Track | Verdict of the audit (evidence in the track file, section 1-2) |
|---|---|
| V visuals | Frames go straight to an LDR backbuffer: no HDR, bloom or tone mapping. Units are flat-shaded untextured primitives with one turret yaw. Terrain is a colour mix of 12 noises. Beam weapons and build beams are not drawn. Every 60 FPS number was measured at 960×540; 1080p is unmeasured. |
| M mechanics | The sim plays as SupCom on most rules. Missing: silo assist, full adjacency, volatile deaths, air-crash damage, wreck health, per-weapon target priorities, turret arcs, SupCom area damage, jamming, share conditions, unit restrictions, no-rush. |
| U units | The SC1 roster is complete except the two T2 torpedo launchers; 13 Forged Alliance units and the Megalith eggs are missing. Economy numbers are SupCom's; combat numbers are invented (median drift from FAF: mass 22 %, health 26 %, range 18 %; Megalith 24k health against 110k). Abilities are flattened. |
| I interface, audio | Order queues are 1 px lines without glyphs; no context cursors; developer text in the top bar, no game clock; one stats line per unit. Audio: no faction identity, no engine sounds, no unit responses, one music mood, and no objective test of any synthesized sound. |
| E engine | 4k units cost 1.7-2.1 ms per tick, but 1 → 15 threads gives only 2.6×, and nothing is measured above 6k units or 1024 maps. 52 of 64 bytes of sim state per map cell are saved nav data (a 2048 save would be 218 MB raw). All aircraft orbit; formations hold shape only at the destination; a generator change kills old saves; the host is a single point of failure. |
| A AI, tests | An AI match of 16 game minutes runs in 2.1 s and finds integration, determinism and load defects, but the AI issues 6 of 31 command types and ignores most mechanics added since wave 5. No tool says which mechanics a test run exercised. |

## 3. The AI decision (2026-12-24: no AI development; before it, 2026-11-16: the rule of 2026-11-11 lifted)

**In force since 2026-12-24** (owner: "lo sviluppo dell'ai verrà ignorato: non cancellarla dal piano semplicemente segna che non deve essere fatta. in
più devi compensare con un altro sistema di testing (non deve essere troppo complicato)"):
- **A9, A10, A11a, A11b, A12 and A13 are not to be done.** Their texts stay, marked ⛔; only the owner takes the mark away.
- **The AI of today stays in the game and in the tests as it is**: its matches still run in the merge gate and at night (crashes, determinism, saves, speed). A module
  that makes them crash, desync or hang repairs that. A worse share of wins or more stalled games is written in the report and not repaired (the orchestrator's reading).
- **What testing loses.** A11a and A11b would have made the AI use every unit and ability. Measured on 2026-12-24 (`coverage standard`, 7 matches): the AI never builds
  **70 of the 162 units that can be built** (34 of 80 Cybran, 36 of 82 UEF), nearly all of T3, the big ships and the experimentals.
- **What takes its place: A14, the roster check** (wave 18, first; [track A](roadmap2/track-A-ai-tests.md)): a test without AI in which every unit is built, moves, shoots
  and dies, then all of them fight in one battle. The rest was never the AI's job: scenarios (A2), fuzz (A3) and the replay corpus (A6) go on as they are.

The text of 2026-11-16, kept as the record:


The owner asked to judge whether the AI serves the tests, and if so to put it back in the program and remove the rule
that forbade it. **Verdict: yes, in part, so the rule is lifted** (WORKFLOW "Owner decisions", 2026-11-16).
- **As a test instrument the AI is worth keeping and extending**: AI matches are an almost free soak, integration and
  determinism check (A4). They do not cover new mechanics, because the AI does not use them. That coverage comes
  cheaper from three instruments built first: a coverage report that names what a run exercised (A1), scripted
  scenario players (A2) and a fuzz player with sim invariants (A3).
- **As an opponent the AI returns** (A8-A13): a SupCom-like game needs an opponent that uses the roster, retreats,
  breaks a fortified front and has personalities. It returns under a rule that cures what made the wave-5 tuning
  expensive (LESSONS, the (k) agents): **each of A8-A13 has an acceptance number fixed before it starts, one agent,
  at most 3 measuring rounds that read only the 10-line matrix summary; a module that misses its number is reverted
  or merged switched off, never handed to a successor.** The wave-5 AI stays selectable as preset `Classic` and is
  the baseline every new AI module must beat.
- Order: the harness (A8) early, the opponent work late (waves 20-22), after the changes that move the balance
  (weapon rules, SupCom numbers, movement, new maps), so the AI is tuned once.

## 4. Principles of order

1. **Instruments and foundations first** (wave 13): coverage, fuzz, scenarios, test tiers, the reference sheet of
   SupCom numbers, the HDR frame, the interface style, the split of the hot shared files. Every later module is
   measured by them.
2. **Every wave mixes the three yardsticks**, so each wave ends with something the owner can see, hear or play.
3. **Two lanes.** At most two agents run at a time for each orchestrator (WORKFLOW): usually one module of the sim lane (sim, tools, data,
   net) beside one of the client lane (rendering, interface, audio). Each wave lists its safe pairs and the modules
   that must never run together.
4. **Chains are kept**: M3 → M4 → U1 → U4 / U5; E1 → E2 → E5 → E6 → E7; V1 → V3 → V5 → V6; A1 → A8 → A9 →
   A10 (section 6).
5. **What moves the balance lands before what is tuned on it**: weapon rules (M4), numbers (U3, U4), flight and
   movement (E5-E8), maps (E9) come before the AI opponent (A9-A13, ⛔ since 2026-12-24); aircraft flight (E8) before the air numbers (U4).
6. **What breaks old data lands behind its guard**: saves embed their terrain (E13, wave 14) before the generator
   changes (E9, wave 20); seed-robust AI tests (A7, wave 15) before the movement changes (E5, wave 17).
7. Process rules unchanged (WORKFLOW): modules of about 1,500 lines, one agent per module with successors, context cap
   200k, orchestrator and agents on Sonnet at medium effort (owner, 2026-12-24), one reference-hash re-baseline per merge with the reason in the commit.
8. **One owner per job** (2026-12-22): what the model library, track C or track R does is not built in a wave too (section 5a). No
   wave waits for them: until their part arrives the game keeps what it has today.

## 5. The tracks

| Track | File | Modules | Lines (est.) | When it is done |
|---|---|---|---|---|
| V visuals | [track-V-visuals.md](roadmap2/track-V-visuals.md) | V1-V3, V5-V11, V13, V14 (V12 moved into E9; V4 left the waves: section 5a) | 14,800 | HDR frame, textured terrain and units, animated parts, build beams, lit effects, scars, water and sky, shadows, terrain for 40 and 81 km maps, one art pass |
| M mechanics | [track-M-mechanics.md](roadmap2/track-M-mechanics.md) | M1-M9 | 12,700 | Every SupCom rule of economy, weapons, wrecks, intel, orders, lobby; priorities, area commands and smart targeting on top |
| U units | [track-U-units.md](roadmap2/track-U-units.md) | U1-U10 | 12,600 | Every SC1 + FA unit of the two factions, FAF numbers, abilities, enhancements, hull sizes (new units with a simple model: section 5a) |
| I interface, audio | [track-I-interface-audio.md](roadmap2/track-I-interface-audio.md) | I1-I5, I6a, I6b, I7-I12 | 17,900 | SupCom's HUD and order feedback, unit database, map browser, replay timeline, faction sound, own mixer, adaptive music |
| E engine | [track-E-engine.md](roadmap2/track-E-engine.md) | E1-E16 | 20,800 | 40 and 81 km maps, 16k units at full speed, crowd movement, formations, aircraft flight, fair generated maps, host migration, durable saves |
| A AI, tests | [track-A-ai-tests.md](roadmap2/track-A-ai-tests.md) | A1-A8 (instruments), A14 (roster check); ⛔ A9-A13 (the opponent; A11 = A11a + A11b): not to be done | 11,100 | Coverage, fuzz, scenarios, tiers, perf history; every unit of the game proven at every merge without the AI |
| C CAD models (owner session 2026-12-16, outside the waves; **G4 and S4 paused by the owner 2026-12-28**: not to be done now, kept for later) | [track-C-cad-models.md](roadmap2/track-C-cad-models.md) | C1-C4 done, C5 cancelled, G1-G6 (G5 done: the method, [CAD_MOTION.md](CAD_MOTION.md), and `--cad-check`; G6 done: no shot before the barrel points at the enemy; 2026-12-29: `--cad-check` lets rotors turn fast, recoil kicks toward its travel; G1 done: the stage, the test unit that fights, the simulation on the stage; G2 done: joint-role recognition and draft `model.json`), S1 done (shell tool), S2 done (game skeleton), G3 done (legs and spine), S3 done (levels of detail, drawn by size on screen), S4 + L1 ([simplification](roadmap2/track-C-simplify.md)), TX1 done, T1-T5 on hold and under discussion ([textures](roadmap2/track-C-textures.md), 2026-12-29) | 6,500 | The owner's CAD models read at run time (glTF + kinematic sheet) and a general, automatic method that gives motion to any of them; no playable unit (its section 0a) |
| R render core on Vulkan (owner session 2026-12-22, outside the waves) | [track-R-render-core.md](roadmap2/track-R-render-core.md) | VK1-VK8 (the base: window, input, 2D, shaders and frame on Vulkan, then OpenGL and raylib deleted), R1 and R3-R13 (the speed), of which R10 and R12 only if measured numbers ask for them; **R1, R3 and VK1 to VK4 merged 2026-12-23** | 26,800 | One drawing path on Vulkan, tested without a screen; 16k units on screen, the strategic zoom, 81 km maps and crowds of CAD models inside 60 FPS with the same pictures |
| Effects laboratory (owner session 2026-12-25, outside the waves) | no plan file: architecture/rendering.md "Effects of the laboratory" | shots, beams, hits, explosions, deaths ✅ merged 2026-12-25 (HISTORY, owner session of that day); not taken over: nukes, building, naval, strategic missiles, teleporter | - | The common weapons of the game draw the owner's own effects on Vulkan; new looks come by export and import, without code |

75 modules: 44 merged, **25 to do**, 6 not to be done (A9, A10, A11a, A11b, A12, A13); without those six about 90,200 lines (section 10; 2026-12-24). Tracks C and R are not counted: they run outside the waves, each on its own order (C: its section 0; R: its
section 7).

### 5a. What the model library and tracks C and R do, and the waves no longer do (2026-12-22)
The **model library** is the owner's own repository, `/run/media/marco/RTSe3D/modelli3dRTS`: `meccanica-3d/` makes the shapes in CAD code with
their joints and clips, `texture_pbr/` is its laboratory of textures and materials. It has its own rules and is not edited from here without the
owner's yes. Track C turns its models into light ones that move; track R changes how everything is drawn.

| Work | Was in | Done by | Where it stands there (2026-12-22) | What stays in the waves |
|---|---|---|---|---|
| Shape and detail of the unit models: bevels, vents, antennas, the 25 most-seen models redone | V4 | **Library** (the shapes), then **track C** (S1 light shell, G1-G5 motion) | ten models with joints; drawings of a few UEF T1 units and Cybran walkers; C's tools in progress | nothing: **V4 is out**. The procedural models stay as they are |
| Detailed models of the new units: 8 naval, 7 land / air, 4 eggs, 2 mobile AA | U6, U7, U8 | **Library**, then track C | none of these units is in the library yet | numbers, roles, rules, tests, and one simple model each from the existing shape families. The 12 support factories stay variants of today's factories |
| Models redrawn at new proportions | U10 | **Library** | — | the data: hull length, radii, sizes, the scale test |
| Levels of detail for every model, crossfade between them, lighter material when small, no shadow for the smallest units | V4, V10 | **R7** (with S3 for the CAD models) | planned, not started | V10 keeps the shadow cascades, the shadows of trees and wrecks, the contact shadow |
| Drawing the props of a 40 / 81 km map without visiting every cell at every frame | V14 | **R9** | planned, not started | V14 leaves the props drawn as today and prints what they cost |
| Textures painted or baked for one model | nobody (V3 generates materials for all) | **Library** (the recipes), then **track C** (T1-T5: baked for the game) | recipes in Blender by material name; T1-T5 on hold and under discussion (owner, 2026-12-29) | V3's generated materials and V13's palettes, for the procedural models |

Not moved, because the other side is only a possibility: **V8** (battle scars) stays in wave 20 with its own map; it stamps into track R's ground
cache only if decision D3 said "go" before V8 starts.

**Two jobs that no plan had** (questions 8 and 9 of section 14):
- **Giving a library model to a unit of the game.** Track C stops before it, by the owner's words ("non iserirlo già dentro il gioco vero e
  proprio"); its test units live only on the stage and in the sandbox. So with V4 out, no module makes the units of a normal game more detailed.
- **Bringing the library's textures into the game.** Since 2026-12-29 it has one: modules T1-T5 of track C
  ([track-C-textures.md](roadmap2/track-C-textures.md)).

### 5b. The engine first, and the RESTART POINT (owner, 2026-12-22)
The owner: "ora fai un segnaposto nella roadmap dove gli altri compiti del progetto possono rincominciare a correre, fino ad allora deve essere prima
fatto il motore". So one job at a time: the base of [track R](roadmap2/track-R-render-core.md), then everything else.

```
 R1 ─► VK1 ∥ VK2 ─► R3 ∥ VK3 ─► VK4 ∥ VK5 ─► VK6 ∥ R4 ─► VK7 ∥ R5 ─► R6 ─► VK8 switch ─► ⚑ RESTART POINT (NOW) ─► waves 18-22, track C, tests
        only the engine moves                                                                     └► OpenGL deleted, R7-R13 (speed) beside them
```
- **⚑ The restart point is the merge of the first part of VK8, the switch**: Vulkan draws everything and is the game's normal engine. Why there: before
  it, what draws would be written twice and about 200 client files change under everybody; after it, the ground no longer moves. Two things run beside
  the others from then on: the second part of VK8 (after a week of the owner's play, OpenGL and raylib are deleted: files nobody else uses) and the
  speed modules R7-R13. **Paused by the owner since 2026-12-24** (WORKFLOW "Owner decisions"): no R module starts until they say so.
- **⚑ Passed on 2026-12-24** by the owner's word: the switch is in main without its long tests (to be done in future: track file, VK8 "Not tested yet"), other work goes on.
- **What waited** until then: every open module of waves 18-22 (simulation, tools and AI too: the owner said the engine first, and they share its usage window and
  its quiet machine), track C (G, S, L modules), the session on faster tests. **What did not wait**: a fault that stops the game or the engine, and
  what the owner asks for by name.
- **Work already open** (2026-12-22, night) is not thrown away. E3 (`worktree-agent-a503471695c2d6f35`), I6a (`worktree-agent-a7126b974a1c8ec48`), the last
  step of G1 (`owner/cad-g1b`), S1 (`owner/cad-s1`): the step in progress ends at a clean commit, and no new step starts. A module that is finished,
  reviewed and green may still be merged **until VK1 starts**; the others stay on their branches. Nobody removes those worktrees.
- **At the restart point, in this order**: (1) ROADMAP "NEXT STEPS" and this section say that the way is open; (2) every waiting branch takes main in and
  runs VK1's script on itself; (3) the briefs already written are read again: file names under `Rendering/`, screenshots and perf rows have changed;
  (4) wave 18 goes on from E3, I6a, V14 (now written for Vulkan only), and track C from its own plan, with S2 and S3 on the tables of R4.
- About 19,200 lines come before it (VK1-VK8, R1, R3-R6): some ten full usage windows, **one to two weeks** if nothing else runs (est.).
  State 2026-12-24: R1, R3-R6, VK1-VK7 and VK8's sound are in main, VK8's switch too (not tested to the end); at VK5's merge about 9,700 lines with tests were left, 3 to 4 windows (est.; track file, section 7).

## 6. The waves

Lanes: **S** = sim lane (sim, tools, data, net), **C** = client lane. "Needs" = modules that must be merged before
(from earlier waves unless marked "same wave"). The state of a module is marked after its name (▶ in progress,
✅ date and commit); no mark = planned.

### Wave 13 — Instruments and a new frame
| Module | Size | Lane | Delivers | Needs |
|---|---|---|---|---|
| E14 Docs and shared-file health ✅ 2026-11-17 (d2c6d68) | M | S | Engine docs by system, no undocumented file; `GameApp`, `GameSession`, `SnapshotWriter`, `SimSnapshot` split into partial files, so the 70 modules after it conflict less | a quiet window: first, nothing else open on those files |
| U2 Reference sheet, fidelity tool ✅ 2026-11-17 (201ce68) | S | S | `docs/balance/` table of FAF 3810 numbers, `fidelity.py` drift per unit, `BalanceSheetTests` (cost bands, dominated units) | — |
| A1 Mechanic coverage and gate ✅ 2026-11-17 (9609a9e) | M | S | Every headless match prints which commands, orders, abilities and blueprints did real work; a gate fails when a required one never fires; `BlueprintFieldUseTests` (already added by E14, 2026-11-17) | E14 |
| V1 HDR frame pipeline ✅ 2026-11-17 (b15dc0f) | M | C | Render targets, tone mapping, bloom, grading, render scale; shader split; the first 1080p numbers | E14 |
| A3 Fuzz player and invariants ✅ 2026-11-18 (f47b74f) | M | S | A player sending random valid and invalid commands of every type; an invariant checker for fuzz, soak and AI matches | A1 |
| A2 Scenario players ✅ 2026-11-18 (a2144b7) | M | S | One scenario file = a sim regression test, a bench check and a screenshot scene | A1 |
| A4 Test tiers ✅ 2026-11-18 (659702f); faster gate 2026-12-28: selection by change, `--all`, picture tests apart and client tests side by side, receipt + git hooks; three tiers merge / medium / mega 2026-12-28, measured inside their times 2026-12-29 | S | S | `tools/test/check.py fast | merge | nightly`: the merge checks done by hand today become one command | A1, A3 (placeholders allowed) |
| I5 Look of the interface ✅ 2026-11-17 (abec97e) | M | C | One font, sharp text at every scale, one panel style, UEF and Cybran skins, colour-blind-safe team colours, layouts proven at four resolutions | V1 (shader files) |

Pairs: E14 ∥ U2, then A1 ∥ V1, A3 ∥ I5, A2 ∥ A4. Never together: V1 and I5; anything with E14.
The owner sees: glowing fire and lasers, a designed HUD with faction colours, and one command that says "green".

### Wave 14 — Ground, materials, first rules
| Module | Size | Lane | Delivers | Needs |
|---|---|---|---|---|
| E13 Durable saves, instant seek ✅ 2026-11-18 (68dceb6) | M | S | Saves embed their terrain and survive generator changes; replay seek back ≤ 0.3 s, play at 64×; the migration report shown on load | — |
| E12 Desync tooling, cross-OS proof ✅ 2026-11-25 (a374adf) | S | S | A desync names the system and the first differing field; the Windows golden run; an 8-player one-hour soak | — |
| E1 Scale probe, 2048 maps ✅ 2026-11-25 (5f86252) | S | S | `Rts.Bench -- scale`: memory and time per structure at 1024 / 2048 / 4096; generator, map files and setup accept 2048 and 4096 | — |
| M1 Economy rules completion ✅ 2026-11-28 (3decd3c) | M | S | Assisting a silo speeds it up, the full adjacency table, energy from reclaimed units; launches carry their kind | A1 |
| M3 Wrecks, volatile deaths, crashes ✅ 2026-11-28 (2ec1484) | M | S | Power plants explode in chains, falling aircraft hurt what they hit, wrecks have health and give cover, rebuilding on a wreck refunds it | A1 |
| V2 Terrain strata ✅ 2026-11-25 (cfd7c3b) | M | C | Generated texture arrays for grass, dirt, rock, sand, snow, ash with relief; cliffs without stripes; a sun per map | V1 |
| V3 Unit materials ✅ 2026-11-28 (6889ac0) | M | C | Panel lines, rivets, grime, edge wear, team-colour panels, emissive lights and baked occlusion on all 173 models | V1 |

Pairs: E13 ∥ V2, E12 ∥ V3, E1 ∥ M1, M3 beside any client agent. V2 ∥ V3 is safe (terrain / unit renderer).
The owner sees: textured ground and hulls; bases that blow up in chains.

### Wave 15 — Weapons from data, moving parts
| Module | Size | Lane | Delivers | Needs |
|---|---|---|---|---|
| M4 Weapon rules from blueprints ✅ 2026-11-29 (6e5bc3a) | M | S | Target priorities, turret arcs, SupCom area damage, damage over time, friendly fire and missile behaviour as blueprint data | M3 |
| M2 Economy priorities ✅ 2026-11-29 (c0be18f) | M | S | A stall throttles Low-priority consumers first; the data of "who eats the economy" | M1 |
| U3 Fidelity A: structures ✅ 2026-11-30 (c5fe9a8) | M | S | Every structure at its FAF numbers, strategic weapons at their SupCom cost and reach, Cybran no longer a mirror of UEF | U2, M1; after M4 (same wave) |
| E2 Nav data for big maps ✅ 2026-11-30 (c6a5c96) | M | S | Path graphs built at load in parallel, out of the saves, compact; no mid-game build; a path budget in cells | E1 |
| A7 Test helpers, suite hygiene ✅ 2026-11-30 (0f1cc07) | M | S | A sim test in 10-20 lines; AI tests on thresholds over seeds, not on one lucky seed; the suite under 3 minutes | A1, A4 |
| A5 Performance history ✅ 2026-12-01 (9ac40b2) | S | S | Every merge stores the tick cost per stage for standard loads and flags a stage that got 10 % slower | A4 |
| V5 Parts and animation ✅ 2026-11-28 (4102244) | M | C | Bots and experimentals walk, barrels elevate and recoil, treads roll, rotors spin, factory arms build | V3 |
| I9 Sound identity, audio tests ✅ 2026-11-29 (37ab118) | M | C | Every synthesized sound measured by tests (level, spectrum, length), `--audio-dump`; UEF and Cybran sound different; engines; unit responses | — |

Also here: the **first pass of V13** (the fixed shot list and the palettes) ✅ 2026-11-30 (41bb80f), as the closing piece of V5's agent or a
short agent of its own; from this wave on every wave ends with the contact sheet.
Pairs: M4 ∥ V5, M2 ∥ E2, U3 ∥ I9, A7 ∥ A5. Never together: M4 and U3 (weapon blueprints); V5 fixes the part names
that U1 uses.
The owner sees: walking bots, turrets that aim up and recoil, two factions that sound different.

### Wave 16 — Schema, air war, lobby
| Module | Size | Lane | Delivers | Needs |
|---|---|---|---|---|
| U1 Blueprint schema v2 ✅ 2026-12-01 (fafd82d) | M | S | Salvos, beams, muzzles and mounts, deploy, armour types, the derived abilities list | M4, V5 (part names) |
| M7 Intel completion ✅ 2026-12-02 (b19e8f3) | M | S | Jammers make false blips, identified contacts stay identified, wrecks and deposits remembered in the fog (and no longer leaked in the snapshot) | A3 |
| M8 Lobby rules ✅ 2026-12-01 (fd8e57b) | M | S | Share conditions, unit restrictions, no-rush, AI resource and build multipliers | A1 |
| E8 Aircraft flight ✅ 2026-12-02 (23a1634) | M | S | Bombers fly runs, fighters fight in passes, gunships hover and circle, air groups fly together in altitude layers | A7; not beside U1 |
| A8 AI intent log and harness ✅ 2026-12-02 (4e7b59a) | M | S | Each AI army records why it acts; an overlay shows it; `aimatrix` prints the 10-line summary that judges A9-A13 | A1 |
| V7 Lit effects, damage states ✅ 2026-12-02 (cca0544) | M | C | Explosions light the ground and units, smoke with volume, damaged units smoke and burn, trails | V1, V3 |
| I3 In-world feedback ✅ 2026-12-02 (cfc9d08) | M | C | Order lines with glyphs, build ghosts, context cursors, selection brackets, health bars by zoom | I5 |
| V11 Camera ✅ 2026-12-01 (b38b04c, 7855068) | S | C | **First (owner 2026-12-01, "lo zoom rende il gioco inutilizzabile"): the wheel zoom recentres on the cursor** — zooming in on a point at the side of the screen moves the camera towards that point so it ends at the centre of the view (today `RtsCamera` keeps the point under the cursor, so the view stays on the same side); zooming out keeps the current centre; a client test on the focus after N wheel steps. Then free tilt, follow a unit, a cinematic director for replays and observers | — |

Pairs: U1 ∥ V7, M7 ∥ I3, M8 ∥ V11, E8 ∥ A8 (after U1 is merged). Never together: U1 and E8 (`WeaponSystem`).
The owner sees: bombing runs, explosions that light the battlefield, cursors and order lines as in SupCom.

### Wave 17 — SupCom's numbers, armies that flow
| Module | Size | Lane | Delivers | Needs |
|---|---|---|---|---|
| U4 Fidelity B: mobile units ✅ 2026-12-03 (5d10cea) | M | S | Land, air, naval units and experimentals at FAF numbers and weapon sets | U1, U3, M4, E8 |
| U5 Abilities restored ✅ 2026-12-09 (c516caa) | M | S | Titan shield, Loyalist EMP and deflection, ships with their AA and missile defence, Cybran air stealth, deploying artillery | U1, M4, M7; after U4 or split by faction |
| E5 Crowd movement ✅ 2026-12-08 (af58d30) | M | S | 200 tanks stream through a gap in lanes; jams clear; a second choke gets used; `movebench` | E2, A7 |
| M5 Smart targeting, veterancy, ACU ✅ 2026-12-09 (72dcf5f) | M | S | Target presets, no overkill by slow weapons, mass-based shared veterancy, auto-Overcharge | M4, U1 |
| A6 Replay corpus, contact sheet ✅ 2026-12-08 (f2e27ca) | M | S | When the reference hash moves, a corpus says which behaviours changed; a cheap image check catches black scenes and missing models | A2 |
| V6 Build and beam visuals ✅ 2026-12-03 (1eace09) | M | C | Build beams and nanite sprays, reclaim and capture visuals, beam weapons drawn muzzle to target | V1, V5 |
| I1 Top bar and avatars ✅ 2026-12-03 (32c4af0) | M | C | Game clock, players and score strip, control-group bar, commander and idle avatars, the stall panel | I5, M2 |
| I10 Mixer and adaptive music ✅ 2026-12-08 (66bcb1b) | M | C | Distant battles sound distant, the announcer is always heard, layered music that follows the battle, ambience per biome | I9 |

Pairs: U4 ∥ V6, E5 ∥ I1, M5 ∥ I10, U5 ∥ A6. Never together: U4 and U5 on the same blueprint files; E5 with any
other change of `MovementSystem`.
The owner sees: a Monkeylord that takes SupCom's punishment, armies that do not shuffle at a chokepoint.

### Wave 18 — Command and scale
> ⚑ **The restart point is passed (2026-12-24, section 5b)**: what is not marked ✅ here, and waves 19-22 whole, may start again. Which one comes first: the owner's word.

| Module | Size | Lane | Delivers | Needs |
|---|---|---|---|---|
| M6 Orders and automation ✅ 2026-12-09 (8f7dcbb) | M | S | Every SupCom order, area commands, engineer attack-move, toggles, factory queue edits | M1, M2 |
| E6 Formations that hold ✅ 2026-12-10 (d1d3165) | M | S | Shape kept on the way, slowest speed, roles in the slots, a column through a choke, arrival together | E5 |
| A14 Roster check ✅ 2026-12-29 (e83bd5ae) | S | S | Without AI: every unit of both factions is built, moves, shoots and dies; then all of them fight in one battle, equal on 1 and 4 threads; every scenario-only key fires | A1-A4 |
| E3 Sim throughput (passed to track R by the owner, 2026-12-29) | M | S | 16k units on a 2048 map at avg ≤ 12 ms and p99 ≤ 30 ms per tick; 1 → 16 threads ≥ 5× | E2; after E6 and A14 (same wave) |
| E4 Snapshot streams ✅ 2026-12-22 (d52c9c2) | S | S | Props and fog sent as deltas: the snapshot cost stops growing with the map | E1 |
| V9 Water and sky ✅ 2026-12-09 (15966e8) | M | C | Water reflecting shores and ships, the sea bed in the shallows, foam; clouds and a sun | V1, V2 |
| V14 The client at 40 and 81 km | M | C | Streamed terrain: 2048 and 4096 maps drawn inside the frame budget, with client memory that does not grow with the map; shadow bake, fog and minimap at those sizes (props: R9, section 5a) | V2, E1; after V9 and E4 (same wave) |
| I4 Unit card and database ✅ 2026-12-09 (0ac003b) | M | C | SupCom's unit view with per-weapon rows, damage per armour class, abilities; an in-game unit database | U1 |
| I6a Build input | M | C | Hotbuild key scheme, grid menu option, build grids, wall drag, saved templates. **Part 1 merged 2026-12-29** (0a86f7ce: line, rectangle and wall drags, gap key); **part 2 merged 2026-12-29** (cd5ae786: hotbuild scheme); left: templates, grid menu | — |

Order of what is left (2026-12-29: A14 done, E3 is track R's): **I6a, then V14**. As planned on 2026-12-24: A14 ∥ I6a, then E3, then V14. A14 comes before E3 because E3 rewrites the parallel stages, and A14's battle checks them with the units no
AI match fields; E3 also wants a quiet machine.
Pairs: M6 ∥ V9, E6 ∥ I4, E3 ∥ E4, A14 ∥ I6a. Never together: E6 and E3 (group pace code); V9 and V14 (terrain
renderer).
The owner sees: formations, 40 km maps and a first look at an 81 km one, water worth looking at, a base built from
the keyboard.

### Wave 19 — Hulls, 81 km and control surfaces
| Module | Size | Lane | Delivers | Needs |
|---|---|---|---|---|
| E7 Ground and naval handling | M | S | Ships turn in arcs and collide as hulls, big units shove small ones, hovers drift, slopes and shores slow units, short moves reverse | E6, U4 |
| U10 Hull sizes and scale | S | S | Hull length, radii and sizes of ships, experimentals and big aircraft at SupCom's proportions (the data E7's capsules read); no model is redrawn | E7 (same wave), U4 |
| M9 Air logistics | S | S | Staging repair cost, refuel thresholds, a ferry that needs fewer clicks than SupCom's | M6 |
| E10 Map scoring, metadata, pack | M | S | A fairness score per map with its reasons, map file v2 with expansion / choke / naval markers, a pack that rebuilds byte-equal | E13 |
| E16 81 km maps in the sim | M | S | An 8-player game on a 4096 map (SupCom's largest) sets up, holds 10 ticks per second with 16k units, saves, loads, replays and runs on the LAN | E1, E2, E3, E4, E13; not beside E10 |
| U9 Enhancement completion | S | S | SupCom's enhancement menus for ACUs and SCUs (drone, Billy, jammer) | M7, U2, (12b-2) |
| I2 Orders grid, construction bars | M | C | A button with state for every order and toggle, queue strips with completion times, greyed items that say why | M2, M5, M6, M8, I1 |
| I8 Menus | M | C | Map browser with thumbnails, the new lobby rows, a loading screen with map and players, graphics presets | M8; the graphics switches merged so far (later V modules add theirs) |

Pairs: E10 ∥ I2, E16 ∥ I8; E7, M9, U9 and U10 beside a client agent if one is open, else alone. Never together: E16 and E10
(map files). V4 (model detail) was here until 2026-12-22: section 5a.
The owner sees: ships that handle like ships, the SupCom order grid, a real map browser, and 81 km maps as a full size of
the game.

### Wave 20 — New units, new maps
| Module | Size | Lane | Delivers | Needs |
|---|---|---|---|---|
| U6 Missing naval units | M | S | Cooper, Bulwark, Neptune, Barracuda, Mermaid, HARMS and both T2 torpedo launchers, each with a simple model (section 5a) | U2, U1 |
| U7 Missing FA land and air units | M | S | Mongoose, Sparky, Spearhead, Jester, Corsair, Fire Beetle (with its detonate order), Soothsayer, the Megalith eggs, each with a simple model (section 5a) | U2, U1, M3 |
| U8 FAF additions | M | S | T3 mobile anti-air (simple models); HQ and support factories (the rule, the blueprints, variants of today's factory models) | U3 |
| E9 Generator: layouts and erosion | M | S | Mirror and team layouts, expansion sites, designed chokes and ramps, reclaim fields, eroded relief (V12) | E13, E10 |
| A9 AI map knowledge ⛔ not to be done (owner, 2026-12-24) | M | S | Zones and layered threat / influence maps from the map markers; expansion, defence and attack routes from one structure | A8, E10; after E9 (same wave) |
| V8 Battle scars | S | C | Scorch, craters, glassed nuke ground, tread marks that stay | V2 |
| I6b Selection and order input | M | C | Area command drag, smart box select, auto-groups per factory, camera keys, the keys-editor leftovers | M6, V11, I6a |
| I12 Unit portraits | S | C | Build buttons, selection panel and database show a picture baked from each model, made again by itself when a model changes | I5 |

Pairs: U6 ∥ I6b, U7 ∥ V8, U8 ∥ I12, E9 beside a client agent. U6 ∥ U7 is safe (new files only).
The owner sees: the full Forged Alliance roster (the new units with simple models), mirrored team maps with eroded valleys, a
battlefield that keeps its scars.

### Wave 21 — Reliability, replays, shadows (was "The opponent": its AI modules are not to be done)
| Module | Size | Lane | Delivers | Needs |
|---|---|---|---|---|
| A10 AI engagement, retreat, siege ⛔ not to be done (owner, 2026-12-24) | M | S | Armies fight when they would win, pull back when they would lose, break a fortified front: lopsided games end | A8, A9 |
| A11a AI roster by niche ⛔ not to be done (owner, 2026-12-24) | M | S | Every role of both factions is built and used | A8, A9, U6-U8 |
| A11b AI abilities ⛔ not to be done (owner, 2026-12-24) | M | S | The AI uses every ability and mechanic through small handlers | A11a, A10 (same wave), U5 |
| E11 Host migration | M | S | The host can leave or crash and the game goes on; the reconnect and load-lobby leftovers | — |
| E15 Packaging and crash reports | S | S | "Report a problem" writes one bundle an agent can replay; the package tests itself | E12 |
| V10 Shadows | S | C | Crisp stable shadows up close, trees and wrecks cast and receive them, a contact shadow under each unit (crossfade between levels: R7, section 5a) | V1 |
| I7 Replays, observers, end screen | M | C | Replay timeline with event markers and graphs, observer panels, end-screen tabs | I5, A8, V11; not beside E11 |
| I11 Announcer completion | S | C | Every SupCom announcement, in a radio voice | M1 |

Pairs: E11 ∥ V10; E15 ∥ I7; I11 beside any sim agent.
The owner sees: a game that survives the host, a replay timeline, crisp shadows.

### Wave 22 — Closing (the personalities and the allied AI are not to be done)
| Module | Size | Lane | Delivers | Needs |
|---|---|---|---|---|
| A12 Personalities and difficulty ⛔ not to be done (owner, 2026-12-24) | M | S | Rush, Turtle, Tech, Balanced, Adaptive at Easy / Normal / Hard, optional labelled AIx multipliers, with their lobby rows | A8, A11a, M8 |
| A13 The AI as an ally ⛔ not to be done (owner, 2026-12-24) | M | S | An allied AI answers pings, shares overflow, joins attacks and says what it does | A8, A9 |
| V13 Art direction, second pass | S | C | One coherent look across factions and biomes (palettes, exposure, sun; no model is redrawn), judged on the fixed shot list | every V module of the waves |

Closing of the plan (orchestrator): the nightly tier, both release packages, the fidelity, coverage and performance
reports into `docs/`, section 9 filled with the measured numbers.

## 7. Dependency chains (what blocks what)

```
A1 ─► A3, A2 ─► A4 ─► A5, A7 ─► E5, E8          A2 ─► A6        A1-A4 ─► A14 ─► E3, U6-U8        (⛔ A9-A13: not to be done)
M1 ─► M2 ─► M6 ─► M9        M3 ─► M4 ─► U1 ─► U4 ─► E7 ◄─► U10        M4, U1 ─► M5, U5        M7 ─► U5, U9
U2 ─► U3 ─► U4, U8          U1 ─► U6, U7                              E8 ─► U4
E1 ─► E2 ─► E3, E5 ─► E6 ─► E7        E1 ─► E4        E13 ─► E10 ─► E9              E12 ─► E15
E2, E3, E4, E13 ─► E16      V2, V9, E1, E4 ─► V14       (81 km maps: E16 + V14)
V1 ─► V2 ─► V8, V9          V1 ─► V3 ─► V5 ─► V6        V3 ─► V7    V1 ─► V10
VK8 ─► V14 ─► R9, R11       S1 ─► R7        (track R: its own chain is in its section 7; the waves wait for VK8's switch, section 5b, and for nothing else of R, C or the library)
I5 ─► I1, I3, I7, I12       I9 ─► I10        M2, M5, M6, M8 ─► I2        M6, V11, I6a ─► I6b        M8 ─► I8
```
The longest chain is M3 → M4 → U1 → U4 → E7 / U10 (waves 14-19), then the units on top of it (20).
A module that slips moves its chain, not the whole wave: the modules beside it have other needs.

## 8. Rules every brief of this plan carries

Besides AGENT_RULES and the track file section of the module:
1. **Coverage and scenario** (from wave 14): a module that adds or changes a sim mechanic adds its `CoverageEvent`
   ids and one A2 scenario that exercises it; the coverage gate then keeps it alive. A new or changed unit passes the roster check (from A14).
2. **Reference hash**: one re-baseline per merge, the reason in the commit; from A6 on, the replay corpus says
   which behaviours changed: the re-baseline commit runs `python3 -I tools/test/rebless.py` and the report names the moved entries.
3. **Performance**: sim modules print the standard bench before and after (budget ±10 % unless the module says
   otherwise); client modules print the GPU stages at 1920×1080 with `--perf-log`; A5 stores both.
4. **Client**: every new visual feature has a switch in `GraphicsSettings` and a place in the Low / Medium / High /
   Ultra presets (Low stays at today's cost); every key goes in `Input/Hotkeys.cs`; layout and maths are pure
   functions tested without raylib; screenshots at 1280×720 and 1920×1080.
5. **Data**: roles, never unit ids, in code; a new blueprint field defaults to today's behaviour; a number comes from
   the reference sheet or is listed in `docs/balance/` "Exceptions" with its reason.
6. **AI**: no module changes how the AI plays (owner, 2026-12-24; section 3). Every module keeps AI matches running (no crash, no desync, no hang)
   and writes no "the AI should use X" line; that a new unit or mechanic works is proven by the roster check and by its scenario.
7. **Sound and picture are judged by instruments first** (audio metrics, image checks, the shot list), then by the
   owner on the contact sheet of the wave.
8. **Nothing of section 5a is built in a wave.** A new unit gets one simple model from the builders of its shape family
   (`UnitModels.*`), without per-model work; levels of detail are left as they are today.

Where two tracks meet, one owns the work:

| Meeting point | Owner | The other side |
|---|---|---|
| AI resource / build multipliers | M8 (the sim multiplier, the option) | (A12, ⛔ not to be done: personalities, difficulty, the lobby label) |
| HQ and support-factory rule | U8 | — (no M module) |
| Fire Beetle detonate order | U7 | I2 gives it a button |
| Turret yaw and pitch per weapon, shot counter in the snapshot | V5 (additive snapshot fields) | U1 names the same parts in `Mount` / `Muzzles` |
| Beam and build-beam events (`EffectEvent.Pos2`, `EffectKind.Beam`, the builder's target in `UnitView`) | V6 | — |
| Models of the new units | U6, U7, U8: one simple model each on the conventions of V3-V5; the support factories are variants | the detailed ones: the owner's library, then track C (section 5a) |
| Capsule hulls: code / data | E7 / U10 | — |
| Veterancy thresholds per unit | U1 (the field) | M5 (the rule) |
| Snapshot leak of wrecks and deposits | M7 | A3 detects it |
| Eroded terrain (was V12) | E9 | V2 reads the flow mask when it exists |
| Map markers | E10 | I8 reads them (A9 is not to be done) |
| Launch kind in the snapshot | M1 | I11 uses it |
| Migration report on load; load-lobby read-only panels; chat during catch-up | E13; E11; E11 | I8 only styles |
| Lines of structures | done (`Input/PlacementShapes.cs`) | grids, walls, templates: I6a |
| Rows for a new option in setup and lobby | the module that adds the option (M8) | I8: the map browser and the layout |
| Bench loads at 2048 / 16k units | E3 adds them to A5's set | — |
| Cross-OS golden run | E12 (tool and instructions) | A4 (`check.py golden`), E15 (package smoke test) |
| Maps of 40 and 81 km | sim: E1 (limits, probe), E2, E4, E16; client: V14 | A5 (bench loads), I8 (the sizes in setup and lobby) |
| How units, props, icons and ground are drawn; levels of detail | track R (section 5a here; the details in its section 8) | V8, V10, V14, I12, S2, S3; a wave module keeps only the part section 5a leaves it, whether its partner in track R is merged or not |

## 9. Targets (today → end of the plan)

| Yardstick | Today (measured, 2026-11-16) | Target | Proved by |
|---|---|---|---|
| Frame | 60 FPS numbers only at 960×540 | GPU ≤ 13 ms at 1920×1080 on the Radeon 780M with 5k units (question 1 fixes the preset) | V1, every V module |
| Look | flat-shaded primitives, noise terrain | the V13 shot list accepted by the owner | V13 |
| Units at full speed | 4k units 1.7-2.1 ms; nothing above 6k | 16k units on 2048: avg ≤ 12 ms, p99 ≤ 30 ms | E3 |
| Threads | 1 → 15 threads = 2.6× | 1 → 16 threads ≥ 5× | E3 |
| Map size | 1024 (20 km) | 2048 (40 km) and 4096 (81 km, SupCom's largest) as full sizes: 8 players, 16k units, 10 ticks per second, sim and client together inside 8 GB | E1, E2, E4, E16, V14 |
| Saves | 52 B per cell of nav data saved | nav data out of saves; save size −50 % on the standard case | E2 |
| Chokepoint | no test | 200 tanks through a 6-cell gap at ≥ 80 % of free flow, none stuck > 3 s | E5 |
| Roster | 2 SC1 structures, 13 FA units and the eggs missing | none missing | U6, U7 |
| Numbers | median drift from FAF: mass 22 %, health 26 %, range 18 % | drift only in the listed exceptions | U3, U4 |
| Mechanics exercised by tests | unknown (AI: 6 of 31 command types) | every command type, order and ability fires in the merge gate or in a scenario | A1, A2, A14 |
| Units exercised by tests (2026-12-24) | 92 of 162 built in the AI matrix | all of them built, moving, shooting and dying at every merge | A14 |
| Lopsided AI games that stall | 21 of 69 | ⛔ dropped with A10 (was ≤ 6 of 69; finished games ≥ 80 of 96) | — |
| AI roster | most units since wave 5 unused | ⛔ dropped with A11 (was every role built, every ability fired ≥ 3 times in the soak); the units are A14's row | — |
| Sound | no test | every buffer inside its level, spectrum and length window | I9 |
| Units on screen (track R) | 4,794 units: 4.2 ms of CPU per frame; 16k never measured | 16k units: CPU frame ≤ 4 ms, units ≤ 4 ms GPU, a fight at 60 FPS (track R section 10) | R1, R3-R7, R13 |
| LAN | the host's loss ends the game; mixed OS unverified | host migration; a desync names its field; the Windows run recorded | E11, E12 |

Measured at the closing of wave 13 (2026-11-18; HISTORY "Wave 13" reports): **Frame** (V1) the first 1080p numbers,
High preset: `--demo` 3.79 ms frame / 2.99 ms GPU, the big client scene 6.51 / 5.51 ms; render scale 0.67 `--demo`
2.05 / 1.24 ms. **Mechanics exercised by tests** (A1, A2): the merge gate requires 61 keys and all fire; the 17
scenarios fire 31 of the 41 scenario-only keys; still never fired: the commands CancelUpgrade, DeleteWaypoint,
FactoryDequeue, FactoryRepeat, RemoveEnhancement and the events CloakActive, Crush, FiredBeam, NovaxShot,
StationDroneWork. **AI games** (A4's first nightly, NvN 96): 62 of 96 finished, lopsided games stalled 30 of 77 (a
larger matrix than the 69 games of the "Today" column).

Measured at the closing of wave 16 (2026-12-02; HISTORY "Closing of wave 16"): **Frame** the shot list at 1920×1080
(High), every shot 3.1-9.8 ms GPU (naval close 9.8, burning base close 9.2; V7's lights cost 1.2-3.1 ms of it in
battle scenes); `perf.py --client` `--demo` 7.11 ms GPU. **Mechanics exercised by tests**: the merge gate requires 74
keys and all fire. **AI games** (`aimatrix nvn`, 96 games): 78 finished, lopsided games stalled 21 of 76, roster use
32 % of the faction roles per game (40 roles never built), max tier mean 2.13, T3 reached by 36 % of the AIs.

## 10. Size and cost

- 75 modules (6 of them not to be done since 2026-12-24), about 98,500 lines when planned: the same order as the whole first plan (about 110,000 lines in waves 1-12, 37
  days).
- At the cost measured on waves 6-11 (6-9 $ per 1,000 lines at list price): about
  **600-900 $ at list price**, on the subscription a matter of usage windows. One module takes 2-4 agents.
- Waves are larger than before (7-9 modules) and fewer (10), because each closes with a full gate and a contact sheet.
- The audits themselves: six agents on Opus 5.5 (the owner allowed stronger ones; these sufficed), each inside the
  200k context cap; this document by the orchestrator.

## 11. Better than Supreme Commander (what the plan adds on purpose)

- **Economy**: High / Normal / Low priorities and a "who consumes" breakdown (M2, I1); completion times on queues
  (I2).
- **Orders**: area reclaim / repair / capture / attack, engineer attack-move, ferry automation (M6, M9, I6b); target
  presets, overkill avoidance, auto-Overcharge (M5); build grids, wall drag, templates, hotbuild (I6a).
- **Information**: unit cards computed from the blueprints with damage per armour class, an in-game unit database
  (I4); "why can't I build it" (I2); replay timeline with event markers and graphs, observer panels (I7).
- **Movement**: anticipatory steering and lanes through chokes, formations that fold and unfold (E5, E6): SupCom
  shuffled and jammed here.
- **Scale**: a parallel sim holding full speed at 16k units, where SupCom slowed down, on maps up to SupCom's 81 km
  (E3, E16, V14).
- **Maps**: a generator scored for fairness by numbers, with team layouts (E9, E10).
- **Reliability**: reconnect (done), host migration, desyncs that name their cause, saves that survive every
  change, one-click problem reports (E11, E12, E13, E15).
- **Sound and picture**: adaptive layered music instead of hard track switches, distance filtering (I10); persistent
  battle scars, a cinematic replay camera (V8, V11).
- **AI**: an intent overlay that shows why the AI acts (A8, done). Personalities and an ally that answers pings (A12, A13): ⛔ not to be done.

## 12. Not planned, and why

| Item | Why not |
|---|---|
| More factions, campaign, tutorial, map editor, localization, online outside the LAN, mod support, split screen | owner decisions (WORKFLOW) |
| Terrain deformation | not in SupCom; it would invalidate paths, saves and line of sight; craters are decals (V8) |
| Moving sun, planar reflections, ray-marched smoke | cost on the integrated GPU for little gain (track V section 3) |
| Shield overspill, emergency unload, units that dodge or kite by themselves | not SupCom rules; kept as SupCom |
| Big wrecks that block movement | SupCom does not; every wreck would dirty the nav data; wrecks block shots (M3) |
| Flow-field tiles for every goal, ORCA avoidance | our region fields already share the route; ORCA is a cost and determinism risk at 16k units (E5 does anticipation instead) |
| A unit cap above 16,384 | already above SupCom's; the effort goes to full speed at the cap |
| Replays playable across builds | would need a copy of the old sim per build; saves do migrate |
| Ping wheel, freely draggable HUD | Alt-click pings are faster; three fixed layouts are testable, free dragging is not |
| Detailed unit models written in the game's code (V4 until 2026-12-22) | the owner's library makes them in CAD; the same work twice (section 5a) |
| Unreal or Unity as the engine, Nanite clusters, Lumen-style light, GPU particles, temporal upscaling | track R section 9: the reason for each, and what would reopen it |

## 13. Decided under the owner's rule

"As close as possible to Supreme Commander, better where we can" already answers these questions of the audits.
**The owner read them on 2026-11-16 and changed one (item 9): 81 km maps must exist.** The others stand.
1. Numbers: FAF 3810 for every unit, with a short written list of exceptions. The game becomes slower and heavier,
   as SupCom is (experimental health ×2-4.6, nukes and T3 artillery ×3-12 dearer, aircraft cost energy).
2. Veterancy by mass of what was damaged, shared by damage (FAF), not by last shot (SC1).
3. Area damage: SupCom's full damage inside the radius, as a per-weapon field.
4. Teams locked for the whole game; share condition default Full Share, Share Until Death selectable.
5. HQ and support factories (FAF) as the factory rule; the plain upgrade stays possible on the HQ.
6. AIx multipliers: resources and build rate only, labelled in the lobby, never map vision.
7. The AI back in the program, under the rule of section 3. (**Overruled by the owner on 2026-12-24**: no AI development.)
8. Look: realistic materials with a slightly stylised palette and strong team colours.
9. Map sizes: **40 km and 81 km, both full sizes of the game** (owner, 2026-11-16: "le mappe anche 80*80 devono
   essere"; the draft had 81 km decided at the end from measured numbers): modules E1, E2, E4, E16 and V14. Unit
   cap unchanged; replays stay bound to their build.
10. Keys: today's SupCom-like keys stay the default; hotbuild and the grid menu are one-click options. Units answer
    orders with short sounds, as in SupCom (a setting turns them off).

## 14. Questions only the owner can answer

**Answered on 2026-11-16: "le scelte vanno bene quelle di default". The default of each question below is now the
decision** (WORKFLOW "Owner decisions"); the questions stay here as the record of what was asked.
1. **The 60 FPS rule at 1080p.** It was never measured at 1080p. Is it "60 FPS on the default preset, which may
   render at a lower internal resolution and sharpen" or "60 FPS at full 1080p on High"? Recommended and default:
   the first (default preset = render scale 0.75 on the Radeon 780M; High and Ultra may drop below 60 with 5k units).
2. **One look and one listen per wave.** Agents judge beauty only from their own screenshots and sound only from
   measurements. Will the owner look at one contact sheet per wave (and listen once after I9 and I10, about ten
   minutes) and say "keep" or "redo"? Recommended: yes. Default: the sheet is made every wave either way.
3. **Nightly test runs.** May this machine run the 30-60 minute tier at night on a user-level timer (no system
   package; it skips when a session is building)? Recommended: yes. Default: no timer; the orchestrator runs it at
   every wave closing.
4. **A Windows PC, ten minutes per release.** Mixed Linux / Windows LAN games are proven in sync only by one run of
   the packaged Windows build. Recommended: yes, once per release. Default: mixed-OS play is marked "unverified".
5. **The table of FAF numbers in `docs/balance/`.** Numbers only, with their source; FAF states no licence for its
   unit database. Recommended and default: keep it (otherwise every fidelity check needs a download).
6. **Generated maps change.** Erosion and the new layouts (E9, wave 20) change every generated map and the map
   pack; old saves keep loading (E13). Recommended and default: accept.
7. **A font file in the game.** Today the game uses whatever font the machine has. Shipping one free font (DejaVu
   Sans or Noto Sans) is the first asset not made by code. Recommended and default: ship one.

**Open since 2026-12-22** (from section 5a; the default stands until answered):

8. **When does a library model take the place of a unit's procedural model in a normal game?** Default: not planned; every unit keeps its
   procedural model. Recommended: decide after G5 and S3, when a model comes in without hand work and is light enough.
9. ~~Should the library's textures reach the game?~~ Answered 2026-12-29: yes, by modules T1-T5 of track C ([track-C-textures.md](roadmap2/track-C-textures.md), with its own
   two questions).

Whether track R may start is its own question (R-Q1, [track R](roadmap2/track-R-render-core.md) section 11): until it does, levels of detail and
the props of big maps stay as they are.

## 15. How this plan is kept

- **Status**: the state of a module is marked after its name in its wave table here (▶ in progress, ✅ date and
  commit) at every merge, together with ROADMAP "▶ NEXT STEPS"
  (WORKFLOW "Lifecycle of a wave" step 7). Briefs and reports go to HISTORY.
- **Briefs** are written from the module's section in its track file plus section 8 here. A track file is edited
  when a module's scope changes; a finished module keeps its section, marked done.
- **Changes to the plan** (a module moved, cut, added, an answer of the owner) are a dated line below, never a
  silent edit of a wave table.
- **Closing of a wave**: `check.py merge` green (from wave 13), architecture check, the numbers of section 9 that
  the wave moved, the contact sheet.

### Changes to the plan
- 2026-11-16: written. V12 (erosion) moved into E9; V14 (client at 40 km) added from track E's scale table; the
  sim multiplier of the AI homed in M8, the support-factory rule in U8, the Fire Beetle order in U7.
- 2026-11-16, the owner's answers: the defaults of the seven questions of section 14 stand; **81 km maps must
  exist**. So: E1 accepts 4096 in generator, map files and setup; new module E16 (81 km maps in the sim, wave 19);
  V14 widened from S to M (streamed terrain for 2048 and 4096, wave 18); the row "81 km maps as a promise" left
  section 12. 74 → 75 modules, about 97,000 → 100,000 lines.
- 2026-12-01, the owner: the wheel zoom must recentre the camera on the point under the cursor (not keep that point
  under the cursor); added as the first item of V11 (wave 16, client lane), to start first in wave 16.
- 2026-12-16, owner session: track C (the owner's CAD models in the game, the hover tank first as a playable
  unit) added outside the waves, in [track-C-cad-models.md](roadmap2/track-C-cad-models.md); its module C1 (the asset
  reader) done the same day.
- 2026-12-22, owner session: track R (render core, the drawing part of the custom engine) added outside the waves, plan
  only, in [track-R-render-core.md](roadmap2/track-R-render-core.md). No module of the waves moves; V4, V8, V10 and V14
  carry a note on what changes for them if their partner in track R comes first. Its questions are in its section 11.
- 2026-12-22, the owner: the plan adapted to the model library and to tracks C and R, "togliendo quello che sarebbe fatto dagli altr[i]
  modul[i]" (new section 5a, principle 8, rule 8 of section 8). This replaces the line above where it said that no module moves. Out: V4
  whole; the detailed models of U6, U7 and U8 (a simple one each stays); the redrawn models of U10; the crossfade of V10; the props of V14.
  I12, U6 and U7 no longer need V4. 75 → 74 modules, about 100,000 → 98,500 lines. New questions 8 and 9. No module changed wave.
- 2026-12-22, night, the owner: the engine moves to Vulkan ("impongo un mega refactoring verso vulcan"). Track R founded again: modules VK1-VK8 added,
  R2 dropped, 14,500 → 26,800 lines; Vulkan left section 12. Which modules of the waves wait for it was question R-Q6 of track R.
- 2026-12-22, night, the owner: the engine first, everything else waits at a restart point (new section 5b: VK8's switch to Vulkan). It answers R-Q6 and
  goes further. No module changed wave.
- 2026-12-24, the owner: **no AI development** ("lo sviluppo dell'ai verrà ignorato: non cancellarla dal piano semplicemente segna che non deve essere fatta"): A9, A10,
  A11a, A11b, A12, A13 marked ⛔, texts kept (section 3); the two AI targets of section 9 dropped. In exchange "un altro sistema di testing (non deve essere troppo
  complicato)": new module **A14 Roster check** (S), first in wave 18. 74 → 75 modules, 25 left to do. **Orchestrator and agents on Sonnet at medium effort** (section 4,
  item 7; WORKFLOW "Owner decisions").
- 2026-12-25, owner session: the owner's laboratory of effects (shots, lasers, explosions) and its way into the game added outside the waves (row in section 5). No module moves.
- 2026-12-29, the owner: textured models ("dobbiamo creare il porting dei modelli con le texture"). Track C gets T1-T5 (UV, bake, paint, drawing, checks); question 9 answered. No module of the waves moves.
