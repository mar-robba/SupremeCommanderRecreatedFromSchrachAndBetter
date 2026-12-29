# Track C — simplification: from the artistic CAD model to a light game model (modules S1-S4, L1)
> Part of [track C](track-C-cad-models.md) (section 0b there). Written 2026-12-22 as a plan; S1 (section 1b) and S2 are built, S3-S4 and L1 are not. Run by track C's
> orchestrator with its rules (section 0 there): tools and protocol, never a finished model, no playable unit.

**The owner's request (verbatim, 2026-12-22)**: "creare un sistema che conserva tutte le caratteristiche utili dei modelli ma che ne
semplifica moltissimo siccome tali sono fatti a fine estetico [...] invece di usare i giunti cad usa i giunti classici che si usano per i
videogiochi facendone una traduzione. anche, per esempio, inece di usare tutti quei volumi e policgoni intersecati fare solo un guscio
eserno eliminando le forme intersecante lasciandone il risultato". Then: "soprattutto considera quale parte del modulo di
semplificazione è meglio mettere [in] modelli3dRTS e quale in RTS".

## 1. What was measured (2026-12-22, trial scripts, copies of the models in `cadlab/`)
Trial = per rigid part (a joint, the static hull, each belt pad): exact boolean union of its solids (library `manifold3d` 4.0.0), solids with a box diagonal < 1 % of L dropped, enclosed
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

## 1b. What S1 gave (2026-12-22, `tools/models/simplify_cad.py`, tolerance 0.1 % of L, details under 1 % dropped)
| model | triangles | light (against the first S1) | trial | tolerance mm | gained p99 / max mm | lost p99 / max mm | time, peak memory |
|---|---|---|---|---|---|---|---|
| carro_hover | 739,500 | 32,504 (-0.9 %) | 31,930 | 14.70 | 8.02 / 26.39 | 8.19 / 28.32 | 58 s, 1.30 GB |
| busto_marine | 532,494 | 30,282 (+1.6 %) | 43,242 | 1.04 | 0.74 / 1.88 | 0.75 / 1.60 | 68 s, 2.26 GB |
| centipiede_tronco | 3,257,662 | 53,094 (-4.5 %) | 70,492 | 17.14 | 10.74 / 33.66 | 10.94 / 28.08 | 68 s, 0.81 GB |
| propulsione_lanciatore | 5,204,792 | 166,038 (-1.9 %) | 137,648 | 34.18 | 23.77 / 63.61 | 23.98 / 47.86 | 62 s, 1.35 GB |
| centipiede | 8,913,044 | 86,550 (-2.5 %) | 79,190 | 43.04 | 15.04 / 77.51 | 15.08 / 68.57 | 56 s, 1.06 GB |
| centipiede_eroe | 3,113,860 | 135,840 (-3.3 %) | 79,998 | 67.60 | 15.04 / 110.28 | 15.04 / 121.29 | 34 s, 0.53 GB |
| zampa | 31,862 | 8,622 (-3.8 %) | 11,132 | 3.07 | 1.84 / 6.04 | 1.89 / 5.45 | 8 s, 0.13 GB |
| torretta_binata | 23,844 | 8,492 (-2.6 %) | 9,416 | 5.00 | 3.60 / 8.91 | 3.82 / 7.87 | 8 s, 0.15 GB |
| minigun | 15,316 | 7,118 (+0.6 %) | 9,266 | 0.57 | 0.46 / 1.11 | 0.46 / 1.02 | 4 s, 0.20 GB |
| giunto_cardanico | 10,672 | 5,822 (+5.8 %) | 7,090 | 1.87 | 1.25 / 3.28 | 1.27 / 2.87 | 5 s, 0.13 GB |

Made again after the review of S1. Times on a busy machine (load 6-13); the limit is 120 s a model. No special case, no solid left open and no failed union in the ten models.
- **The largest deviation is now the true one**, searched over the whole surface by cutting faces, not the largest of some thousand samples: exact to 0.02 tolerances when it is
  over 1.5 tolerances, else it may be up to 1.5 tolerances. Every shell: p99 (of samples) ≤ its tolerance, max ≤ 2 ×. The first version said the same and it was not so.
- **Why `giunto_cardanico` grew** (the only change over 5 %), measured: its old hull and `imbardata` shells were 2.63 tolerances off and are refused now (1.76); the third part has the
  same 1,380 triangles as before; the new tool without the exact search gives 5,150.
- **What counts as a void**: an inside-out closed surface wholly inside a larger solid of its mesh, or an enclosed cavity left by the union. An inside-out block that only stands
  in the mouth of another is a solid modelled inside out: it stays, turned. A mirrored node is read as a mirrored mesh, so it is not inside out.
- **What the manifest names stays**: pieces of `team`, `effects` and `markers`, and glowing materials, are never dropped as details, nor is the last solid of a material. A piece named
  only by a virtual joint's **pivot** may go: the pivot is written as numbers first, and the joint keeps place, axis and limits. When a union hides the last of a colour or of the team
  paint, its entry leaves the manifest and the report says so.
- **The output is checked before it replaces anything**, with the reader's rules for glb and sheet and those of `CadManifest.Check`; a refusal = exit code 1 and
  the old result untouched. Not checked: a field the source's own `model.json` lacks or misspells (`fallbackShape`): it is copied as it is, and the game refuses the source for it too.
- Same input = same bytes for glb, sheet and manifest; the report holds a time and a path.
What turned out different from the plan:
- **The simplifier, not the thin rule, was the cost.** `manifold3d`'s own simplifier hardly shrinks doubly curved surfaces (a thruster ring kept 1,200
  of 2,528 triangles at 14.7 mm, and 2,100 at the finer tolerance a thin part needs): the tank had 79,774 triangles, 58,052 of them in thin parts.
  `meshoptimizer` (quadric error, vertices kept from the original) does the same work in 33 k. `manifold3d` stays for solids and unions.
- **One rule for thickness** instead of a separate thin case: no solid moves by more than its thickness / 12 (99 % of its surface; twice that at most).
  Tank: / 12 = 33 k triangles (/ 8 gave 27 k, tried only with the solids over 4 tolerances left in the union); a rod keeps 4-6 sides, its ends and its length.
  Long models end ABOVE the trial: at 0.1 % of 67.6 m every solid thinner than 811 mm counts as thin, so 132,962 of the hero's 135,840 triangles (launcher: 153,510 of
  166,038) are in thin solids, which are joined among themselves by thickness but NOT with the body: their crossings with it stay. How much of the excess comes
  from the finer tolerance and how much from those crossings was not measured.
- **Normals**: a corner in the middle of a rounded edge shaded the whole flat beside it (seen on the tank's nose, no distance check can find it). A triangle that lies on
  a flat of the original now keeps the flat's normal.
- A dropped detail may stand far from what is left of its own part (launcher 659 mm, 1.9 % of L; the centipede's muzzle brakes 263 mm): the report lists
  them all by name, furthest first; `--detail` lowers the limit. S3 decides per level.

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

A channel keeps the CAD joint's name, so clips, drivers, G3 and G4 do not change.

**The channel contract (S2 → G4).** `CadUnitState.Values` stays one value per CAD joint; S2 changes what goes to the card, never what is animated.
A channel is one number that moves several joints: `value(joint) = rest + ratio · (channel − channel rest)`. A belt's channel is named after the
belt, counts mm of travel and has its rest, min and max (`CadChannels`, `CadChannel.Spread`). S2 derives and proves the channels and drives nothing:
G4 computes the value from the ground speed and writes it into the joints as the lowest layer, so clips, drivers and held values still win. Wheels
without a belt have no channel (G4 decides them); pads stand on the belt's parent bone until G4 moves them.

Drawing: one mesh per model and LOD, each vertex carries ONE bone
number (rigid, no blending), the bone matrices of all units go in one buffer: one draw call per LOD instead of one or more per joint (the
tank: 27 today).

## 5. Modules
### S1 Shell tool (RTS, M, ~1,200 lines, first)
- `tools/models/simplify_cad.py` (offline Python; needs `manifold3d` and `numpy`: DEV_GUIDE "Tools"; the game gets no new dependency).
- Steps: weld → solids → equal solids once → drop details → union per rigid part (joint, hull, `pattino`) with the material as identity → drop cavities → simplify → write.
- Thin parts (antennas, pipes) are recognised by thickness and simplified along their length only. A solid that is not closed is kept as it is and reported.
- Hard edges keep their normals (split by angle). Same input = same bytes (glb, sheet, manifest).
- Accept: tank ≤ 35 k triangles at 0.1 %, p99 ≤ tolerance, max ≤ 2 × tolerance, exact distance, in BOTH directions (dropped details listed apart); antennas whole; the ten models run without a special case,
  each in ≤ 120 s on a quiet machine (60 s in the plan; the exact largest distance costs the rest); the stage plays the result.
### S2 Game skeleton (RTS, M, ~1,300 lines, after G2 or beside it)
- The table of section 4 as pure C# with a reason per joint (kept / merged / shared / welded); bone palette drawing in the CAD renderer.
- Done (S2): `CadSkeleton`, `CadRoundness`, `CadChannels`, `--cad-skeleton`; on Vulkan only the skeleton's bones are sent. On the ten models no joint
  is welded (their wheels have spokes or holes) and every joint has geometry, so the bones equal the nodes: the launcher keeps 148 for 12 channels.
- Accept: every clip gives the same point positions as today's pose code within 0.005 mm (golden fixture of C3); draw calls per LOD = 1.
### S3 LODs and budgets (RTS, S, ~700 lines, after S1 + S2)
- Three levels at about 0.1 / 0.4 / 1 % of L, switched by pixel size, taking the place of `CadProxy`. Replaces the suspended C7.
- Accept: 50 tanks at 1920×1080 ≥ 60 fps (today 27); no visible jump at a switch.
**What was built, first half (2026-12-28): offline levels, nothing draws them.** `simplify_cad.py --levels`, `CadLevels` (rendering.md "CAD models").
Triangles / error mm per level (error = bound of the distance from the original in any pose, sampled, frozen motions added up: rendering.md "CAD models";
level 1 = S1's light model, its exact largest deviation):

| model | L1 | L2 | L3 | L4 | L5 |
|---|---|---|---|---|---|
| giunto_cardanico | 5822 / 3 | 1142 / 58 | 80 / 750 |  |  |
| zampa | 8622 / 6 | 2306 / 32 | 766 / 58 | 88 / 326 |  |
| minigun | 7118 / 1 | 2334 / 6 | 454 / 27 | 92 / 53 |  |
| torretta_binata | 8492 / 9 | 1986 / 55 | 370 / 173 | 98 / 600 |  |
| busto_marine | 30282 / 2 | 8120 / 10 | 408 / 92 | 80 / 241 |  |
| carro_hover | 32504 / 28 | 4832 / 163 | 1818 / 320 | 388 / 1241 | 94 / 5203 |
| centipiede_tronco | 53094 / 34 | 7082 / 150 | 2198 / 585 |  |  |
| centipiede | 86550 / 78 | 6454 / 624 | 2454 / 16262 |  |  |
| propulsione_lanciatore | 166038 / 64 | 16182 / 783 | 5782 / 1087 | 16 / 11162 |  |
| centipiede_eroe | not made: the run is ended by a signal (exit 143, twice; probably the memory watchdog of the machine) | | | | |

Open: memory (propulsione_lanciatore peaks at 7.9 GB, earlier 6.7); centipiede's last level is far coarser than the one before
(624 mm, then 16 m).
**Second half (2026-12-29): the levels are drawn** on Vulkan and on the stage (rendering.md "CAD models").
FPS (Debug build, 1920x1080, 50 `carro_hover`, no vsync; load < 2, profile performance, mains): original heavy model 14 fps
(37.0 M triangles, GPU 71 ms); light model with `--unit-lod off` 111 fps at camera 40, 104 at 90; with levels 116 at 40 (still level 1, shadows
coarser: GPU sun shadow 0.67 -> 0.13 ms), about 150 at 90 (level 2, 241k triangles instead of 1625k, GPU 9.3 -> 6.2 ms).

### S4 Checks and protocol (RTS, S, ~500 lines, feeds G5)
**PAUSED by the owner (2026-12-28): do not build it now; kept for a future implementation.**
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
