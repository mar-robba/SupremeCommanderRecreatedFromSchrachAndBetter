# Track C — simplification: from the artistic CAD model to a light game model (modules S1-S4, L1)
> Part of [track C](track-C-cad-models.md) (section 0b there). Plan only, written 2026-12-22; no code exists yet. Run by track C's
> orchestrator with its rules (section 0 there): tools and protocol, never a finished model, no playable unit.

**The owner's request (verbatim, 2026-12-22)**: "creare un sistema che conserva tutte le caratteristiche utili dei modelli ma che ne
semplifica moltissimo siccome tali sono fatti a fine estetico [...] invece di usare i giunti cad usa i giunti classici che si usano per i
videogiochi facendone una traduzione. anche, per esempio, inece di usare tutti quei volumi e policgoni intersecati fare solo un guscio
eserno eliminando le forme intersecante lasciandone il risultato". Then: "soprattutto considera quale parte del modulo di
semplificazione è meglio mettere [in] modelli3dRTS e quale in RTS".

## 1. What was measured (2026-12-22, trial scripts, copies of the models in `cadlab/`)
Trial = per rigid part (a joint, the static hull, each belt pad): exact boolean union of its solids (library `manifold3d` 2.5.5), solids with a box diagonal < 1 % of L dropped, enclosed
cavities dropped, then simplified within a tolerance of 0.1 % of L (L = the model's longest side).

| model | L | triangles | after the trial | time |
|---|---|---|---|---|
| carro_hover | 14.7 m | 739,240 | 31,930 (0.05 %: 44,668; 0.2 %: 20,364) | 30 s, all variants |
| busto_marine | 1.04 m | 531,918 | 43,242 | 27 s, all variants |
| centipiede_tronco | 17.1 m | 3,210,434 | 70,492 | 57 s, 4 variants |
| propulsione_lanciatore | 34.2 m | 5,204,792 | 137,648 | 26 s |
| centipiede (whole) | 43.0 m | 8,783,708 | 79,190 | 34 s |
| centipiede_eroe | 67.6 m | 3,103,016 | 79,998 | 51 s, 4 variants |
| zampa / torretta_binata / minigun / giunto_cardanico | 0.6-5 m | 11-32 k | 11,132 / 9,416 / 9,266 / 7,090 | 1-5 s |

- **The solids are closed**: 97.5-100 % by an edge count, and `manifold3d` refused none in the ten models.
- **The union alone is not the saving**: it removes 28-38 % of the surface on the big models but leaves 75-89 % of the triangles (minigun: 118 %,
  cuts add edges). The saving comes from simplifying AFTER it, when no hidden face or crossing edge blocks the work.
- **Small solids** (< 1 % of L: bolts above all) are 60 % of the tank's triangles, 45 % of the trunk's, 63 % of the launcher's, 77 % of the hero's.
- **Repeats** (five models measured): 50-94 % of the triangles belong to a solid equal to an earlier one (same counts, area, volume; mirrored copies count): compute once.
- **Error**, shell to original, exact point-to-triangle distance of random samples: tank p99 4.3 / max 6.1 mm (tolerance 14.7), leg 0.7 / 1.0 (3.1),
  launcher 11.3 / 12.1 (34.2; only 60 samples). The other direction, what the shell LOST, was not measured: S1 must report it.
- **A belt pad is a rigid part of its own.** The first trial read only the `pezzo` records and left the pads (`pattino`) in the hull: fused together, they were
  simplified into faces across the belt, 716 mm off. One shell per pad: 12 mm on the 40 worst samples. The distance check found it, the image did not.
- **Seen on the images**: hull, turret, guns, legs keep their shape. At 0.2 % the tank's antennas break up, and at 0.1 % the tip of one
  already comes off: thin parts need a rule of their own.
- **What is visible**: FovY 45, 1080 lines: one pixel = 0.00077 × distance. The tank is 3.2 u long in the game, so 0.1 % of L is under a pixel
  beyond ~4 u, 0.4 % beyond ~17 u, 1 % beyond ~42 u. Tolerances are therefore set in game units from the distance, not in mm.

Scripts, logs, before / after images: `.claude/notes/cad-simplify/` of the main checkout (gitignored; trial code, not to be merged).

## 2. Which repository does what
**Rule: the library declares what only the source knows; RTS derives everything that depends on the game.**

| Part | Where | Why |
|---|---|---|
| Union, shell, dropping details, simplifying, LODs | **RTS** `tools/models/` | Works on any glb, also one not made with build123d. Tolerances depend on camera and scale. Virtual joints (recoil) live in RTS's `model.json`, and they cut a joint's pieces before the shell is made. |
| CAD joints → game bones | **RTS** | The target is the game's renderer, animator and clips. The library's joints are right as they are: its renders and tests use them. |
| Checks, budgets, before / after sheet | **RTS** | They judge the look at game distance, on the stage. |
| Coarser tessellation for the game | **modelli3dRTS** (L1) | Only the B-rep can give fewer triangles on curves without error on flats. `bozza` (2 mm, 0.35 rad) exists; what lacks is an export to a folder outside `uscite/`. |
| "This piece is a detail", "this piece is a copy of that", anchor points | **modelli3dRTS** (L1) | The code knows it (`generatori/bulloni.py`, parts copied with `.moved()`); in the glb it can only be guessed. |
| Light result (glb, sheet, manifest) | **RTS** `data/models/cad/` | The game ships it. The 28 MB original can then leave the game's data; the library stays its only home. |

- RTS must work **without** L1: every declaration is optional and only replaces a guess. Nothing in RTS imports the library's code; the only link is
  the files (glb + sheet), as today. The beauty model and its Blender renders never change.
- The union could also be made in the library on the B-rep (OCCT). Not chosen: it would serve build123d models only and would bring game
  thresholds into the library. Its speed on thousands of solids was not measured.
- L1 edits another repository: it waits for the owner's explicit yes (section 10, Q4 of the track plan), and follows that repository's rules.

## 3. The pipeline
`import` → **G2** roles, on the ORIGINAL model (names and bores are its evidence, a shell erases them) → **S2** bones → **S1** shell per bone →
**S3** LODs → **S4** checks → stage / sandbox. Building order differs: S1 needs only the sheet's joints, so it can be built before or beside G2.

**Kept, always**: joint names, pivots, axes, limits, rest; clips; one rigid part per joint and per belt pad; materials by name, team paint, glow; marker points
(resolved to numbers BEFORE the shell, since their pieces vanish); outline within the tolerance.
**Never**: a shell across two joints or two pads (it opens holes when they move).

**Output = the contract of today** (glb + sheet + `model.json`), one piece per (joint, material), named `<material>__<NNNN>__<joint>/guscio`,
team paint apart as `<joint>/guscio_squadra`. So reader, animator, stage and sandbox work on it unchanged, and before / after is one switch.

## 4. Translating the joints
| In the CAD sheet | In the game | Found in the library |
|---|---|---|
| `rotazione` | bone with one turning channel (hinge) and its limits | most |
| `traslazione` | bone with one sliding channel (recoil, piston) | 0-20 a model |
| two joints on one pivot, crossed axes | ONE bone with two channels (yaw + pitch) | 10 of 133 centipiede, 20 of 258 eroe, 1 of 2 cardanico |
| wheels and rollers of one belt | a bone each, ONE shared channel = belt speed | 132 of the launcher's 147 joints → 12 channels |
| joint whose parts are round about its own axis | welded to the parent: its turning cannot be seen | to be measured by S2 |
| `cingolo` + `pattino` | belt: pads as instances near, a band with a moving texture far | 12 belts (built with G4) |
| motion under a pixel at a LOD's distance | frozen in that LOD only | to be measured by S2 |

A channel keeps the CAD joint's name, so clips, drivers, G3 and G4 do not change. Drawing: one mesh per model and LOD, each vertex carries ONE bone
number (rigid, no blending), the bone matrices of all units go in one buffer: one draw call per LOD instead of one or more per joint (the
tank: 27 today).

## 5. Modules
### S1 Shell tool (RTS, M, ~1,200 lines, first)
- `tools/models/simplify_cad.py` (offline Python; needs `manifold3d` and `numpy`: DEV_GUIDE "Tools"; the game gets no new dependency).
- Steps: weld → solids → equal solids once → drop details → union per rigid part (joint, hull, `pattino`) with the material as identity → drop cavities → simplify → write.
- Thin parts (antennas, pipes) are recognised by thickness and simplified along their length only. A solid that is not closed is kept as it is and reported.
- Hard edges keep their normals (split by angle). Same input = same bytes.
- Accept: tank ≤ 35 k triangles at 0.1 %, p99 ≤ tolerance, max ≤ 2 × tolerance, exact distance, in BOTH directions (dropped details listed apart); antennas whole; the ten models run without a special case,
  each in ≤ 60 s; the stage plays the result.
### S2 Game skeleton (RTS, M, ~1,300 lines, after G2 or beside it)
- The table of section 4 as pure C# with a reason per joint (kept / merged / shared / welded); bone palette drawing in the CAD renderer.
- Accept: every clip gives the same point positions as today's pose code within 0.005 mm (golden fixture of C3); draw calls per LOD = 1.
### S3 LODs and budgets (RTS, S, ~700 lines, after S1 + S2)
- Three levels at about 0.1 / 0.4 / 1 % of L, switched by pixel size, taking the place of `CadProxy`. Replaces the suspended C7.
- Accept: 50 tanks at 1920×1080 ≥ 60 fps (today 27); no visible jump at a switch.
### S4 Checks and protocol (RTS, S, ~500 lines, feeds G5)
- A sheet original / light / difference at game distances; joints swept over their limits to find holes; outline and colour share compared; a written protocol.
- Accept: a deliberately broken shell (a hole, a lost joint, a lost material) is caught each time.
### L1 What the library declares (modelli3dRTS, S, optional, ONLY after the owner's yes)
- Quality `gioco` and an output folder for the export; optional sheet records `dettaglio INDEX`, `copia INDEX OF`, `punto NAME JOINT X Y Z`. The RTS reader
  refuses unknown records today, so S1 teaches it these three first. Accept: the library's own suite; old sheets still read.

## 6. Risks and questions
- A surface hidden at rest but shown by motion: S1 removes only what is inside solids of the SAME joint. Removing what other joints hide needs all
  poses sampled: later, only if the budget asks for it.
- Dropped bolts leave flat plates: if it shows up close, S3 may keep them in the nearest level. Baking them into a normal map is not planned (no UVs today).
- Questions for the owner (default stands): **S-Q1** may agents edit modelli3dRTS for L1? Default: no. **S-Q2** should the original 28 MB glb leave the
  game's data once the light one is accepted? Default: decide after S3.
