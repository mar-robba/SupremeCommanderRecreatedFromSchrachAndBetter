# Track C exit test, round 1 (2026-12-29): find what fails, repair nothing

> Part of [track C](track-C-cad-models.md). The 17 whole models of `modelli3dRTS/meccanica-3d/uscite/modelli`, copies, no hand work:
> `import_cad.py --all` → `--cad-recognize --write` (the drafted `model.json`) → `--cad-skeleton` → `simplify_cad.py --levels` →
> `--stage` of the original with the drafted manifest (sheets `screenshots/cad/exit_NAME.png`). Code of main 01b799cb.

**All 17 import, are recognized, get a skeleton and draw on the stage without an error.** None needed `esporta.py`. "Ran" is not "moves right": see the last columns.

Legend: aim = turret / gun follows the stage's "look" steps; walk = legs recognized (the gait itself was not judged: stills only);
G4 = tracks / wheels / torso stand still (paused module, "does not move here", not a failure).

| model | import | recognition (drivers; Unknown joints) | skeleton (bones) | light + levels | stage: what moves | visibly wrong or missing (module) |
|---|---|---|---|---|---|---|
| antiaerea_mk3 | ok | **0; 18 of 18** | 19 | ok: 152,548 → 32,966 triangles, levels 6,728 / 2,096 / 430 (62 s, 1 GB); not looked at | clips and joint parade only; **since the leg repair: walks** (`--cad-check` feet PASS, 0.05 %) | **no aim** (G2); no walk repaired |
| archer | ok | 8; 0 | 25 | not tested | aim | tracks (G4); no team colour (G2) |
| bastione | ok | 10; 0 | 27 | not tested | aim | tracks (G4); `corazza_uef*`, `insegna` grey (C1 palette) |
| busto_marine | ok | 4 (spin); 0 | 9 | not tested | miniguns spin | torso, head, arms do not aim (G4) |
| carro_hover | ok | 20; 0 | 19 | not tested | aim, team colour | nothing seen |
| castoro | ok | 3; 8 | 32 | not tested | "aims" with a crane arm | **construction arm taken for a gun** (G2); tracks (G4); `corazza_uef*` grey (C1) |
| centipiede | ok | 25; 0 | 134 | not tested | aim, spine bends, walk | gait not judged |
| centipiede_eroe | ok | 50; 0 | 259 | not tested | aim, spine bends, walk | **in the fight no shot of the model strikes** (136 m apart; G1b stage fight or G6, cause not looked for) |
| centipiede_tronco | ok | 10; 0 | 49 | not tested | aim, spine bends, walk | gait not judged |
| fennec | ok | 16; 22 | 36 | not tested | aim | wheels, suspension (G4); `corazza_uef*` grey (C1) |
| flapjack | ok | 2 (hatches); 7 | 34 | not tested | clips only | **missile launcher not recognized: no weapon, no aim** (G2); tracks (G4); `corazza_uef*`, `corazza_rossa` grey (C1) |
| maglio | ok | 4; 0 | 34 | not tested | mortar aims | tracks (G4); `corazza_uef*` grey (C1) |
| medusa | ok | 3; 0 | 32 | not tested | emitter aims | tracks (G4); `carica_emp`, `corazza_nera/rossa` grey (C1) |
| striker | ok | 8; 0 | 25 | not tested | aim | tracks (G4); `corazza_uef*` grey (C1) |
| tarantola | ok | 10; 0 | 23 | not tested | aim, walk | gait not judged |
| vedova | ok | 4; 0 | 21 | not tested | aim, walk | `corazza_nera/rossa` grey (C1); gait not judged |
| vespro | ok | 6; 15 | 25 | not tested | aim; **since the leg repair: walks** (feet PASS, 0.05 %) | `insegna` grey (C1); leg pistons not driven; clip `fuoco` turns the barrels at twice the `jumps` cap |

## Faults, by models hit

1. **No team colour: 16 of 17** (all but carro_hover). Recognition proposes no `team` glob (G2: it looks for paired sponson panels).
2. **New material names unknown to the palette: 9** (`corazza_uef`, `corazza_uef_secondaria`, `insegna`, `corazza_rossa`, `corazza_nera`,
   `carica_emp`): drawn as plain hull (C1, `CadManifest.Default`).
3. Paused G4, not a failure: tracks or wheels still on 8, torso on 1.
4. **Legs not recognized: 2** (antiaerea_mk3, vespro). antiaerea_mk3's femurs have axis Z = 0.37 and the leg rule wants ≤ 0.35 to call
   an axis horizontal (`CadRecognize.Rules.cs`, `ClassifyLegChains`); vespro's cause was not looked for.
   **Repaired** (branch owner/cad-fix-legs): tilted pitch axes and piston forks are legs, `--cad-check` feet fails on a leg-like limb
   that no leg walks, and the top walking speed comes from the forward stride. antiaerea_mk3, vespro and gambe_quadrupede walk.
5. **Weapon not or wrongly recognized: 3** (antiaerea_mk3 none, flapjack none, castoro a crane). antiaerea_mk3 has no `canna` material,
   which the gun rule needs (G2).
6. centipiede_eroe strikes nothing in the stage fight: 1. **Repaired:** its test unit turns 0.83 deg/s and its gun needs the hull,
   which with the cube behind could not come round within a phase of fire (15 s); the stage now puts the cube only as far round as the
   hull comes in 8 s (`StageFight.Bearing`). The sim rules are unchanged. Left: that turn rate is the gait's at walking speed
   (`CadTurnPace`, leg module), also while standing.

## Repairs, look and weapons (2026-12-29, general rules)

Faults 1, 2 and 5 below the table are repaired: team colour on all 17 (visible share, %), the name families have their shade,
antiaerea_mk3 and flapjack have a weapon, castoro's crane is none, fennec's wheels are no longer four extra guns.

| model | team % | weapon markers | model | team % | weapon markers |
|---|---|---|---|---|---|
| antiaerea_mk3 | 18 | 1 | fennec | 18 | 1 |
| archer | 23 | 2 | flapjack | 16 | 2 |
| bastione | 17 | 4 | maglio | 20 | 1 |
| busto_marine | 16 | 2 | medusa | 24 | 1 |
| carro_hover | 22 | 7 | striker | 19 | 1 |
| castoro | 19 | 0 | tarantola | 19 | 3 |
| centipiede | 18 | 10 | vedova | 25 | 2 |
| centipiede_eroe | 23 | 20 | vespro | 24 | 1 |
| centipiede_tronco | 23 | 4 | | | |

## Not covered

**The light copy and levels of 16 models** (all but antiaerea_mk3): the run was stopped at the session's context cap (vedova was
being made). To finish: copy each drafted `model.json` beside its glb, then `simplify_cad.py cadlab/NAME --dest cadlight --levels`, one at a time.

Moduli (6) and components (67) of the library; a gait video; the levels drawn (S3 second half, merged after this round); a game or
sandbox run; the test suites (no code changed).
