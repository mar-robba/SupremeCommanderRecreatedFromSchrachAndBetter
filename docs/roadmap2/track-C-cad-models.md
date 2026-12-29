# Roadmap 2 — track C: the owner's CAD models in the game (the hover tank first)
> Part of [Roadmap 2](../ROADMAP2.md), but **outside its waves**: an owner session ("sessione straordinaria") of
> 2026-12-16. This file is the plan of the track and the specification of its modules: briefs are written from it.
> Where it and ROADMAP2 section 8 (rules of every brief) disagree, this file says so in the line itself; otherwise
> ROADMAP2 holds. An orchestrator with one agent per module follows it (section 0).

Plan written 2026-12-16 from the fact-finding of owner session 3887e3bf (the model library and main 5297be3 read,
scripts and measurements in the gitignored `.claude/notes/cad-plan/`), assembled in session b20be8ca. C1 done
2026-12-16 (session 1e1b7794), C2 done 2026-12-16, C3 done 2026-12-22, C4 done 2026-12-22. **C5-C8 as written in section 7 are
cancelled: the owner corrected the goal on 2026-12-22 (section 0a).**

**The owner's request (verbatim)**: "devi fare il porting di questo tipo di modello nel gioco in particolare
realizzalo per il carro armato come nuova entità giocabile. per ora concentrati solo sul porting, quindi non importa
se fa laggare un botto etc, mi raccomando con le animazioni fai un piano ben strutturato per questo compito che
sembra molto complicato poi spawnerò un orchestratore con sottoagenti che seguiranno tale piano".

**In one paragraph.** The owner models units in CAD (`/run/media/marco/RTSe3D/modelli3dRTS`, build123d): each model
is a glTF binary of rigid pieces plus a "kinematic sheet" of joints (pivot, axis, rest, limits) and clips. Track C
reads those two files at run time in the client (no sim dependency), draws every piece on its joint, and animates the
joints from the game state: the turret and barrels follow the weapons, barrels recoil, remote guns scan, the hatch
opens at rest, antennas sway, thrusters glow. The hover tank `carro_hover` becomes a playable UEF T3 unit,
`uef_t3_nitrous`. Performance is not a goal until C7: the model has 694,156 vertices and is drawn whole.

## 0a. The goal, corrected by the owner (2026-12-22): read this before anything below
**Verbatim**, about C5 (the playable unit): "questo passo non ha senso, il fine di questa traccia e costruire codice
generalizzato e il più automatico possibile o comunque anche protocolli teorici per portare un modello dalla propria
forma in 3d artistica alla propria natura nel gioco ma sempre da un punto di vista di motion graphic e non iserirlo già
dentro il gioco vero e proprio".

And on 2026-12-22, while G1 was being built: "non devi farmi tutti i modelli devi farmi gli strumenti per il porting non
voglio che mi fai i modelli". Tools and protocol only: the library's models are test inputs, none is tuned or finished here.

So: the product of track C is a **general method** (code as automatic as possible, plus written protocols) that takes ANY
model of the library from its artistic 3D shape to how it moves. Not in the track: blueprints, weapons, costs, balance,
factories, AI, a playable unit. Section 6 and the modules C5, C7, C8 of section 7 are kept only as history; C6 (edits in the
model repository) still needs the owner's OK. The tank is one test case, not the goal.

**Where we stand (measured 2026-12-22 with `import_cad.py`, copies in a temp folder).** The library moved to
`/run/media/marco/RTSe3D/modelli3dRTS/meccanica-3d/` and is now a git repository. 10 models have a kinematic sheet:

| model | joints | clip keys | read today | what it asks for |
|---|---|---|---|---|
| carro_hover | 11 | 55 | yes | done by hand in C2-C4 |
| torretta_binata | 5 (2 sliding) | 0 | yes | aim, recoil (joints already in the sheet) |
| minigun | 1 | 0 | yes | spinning barrels |
| giunto_cardanico | 2 | 0 | yes | two-axis joint |
| zampa | 4 | 0 | yes | a leg: inverse kinematics |
| busto_marine | 8 | 42 | yes | torso, head, two arms with miniguns |
| centipiede_tronco | 48 (4 sliding) | 3,486 | yes | legs, spine, turrets |
| centipiede | 133 (10 sliding) | 9,656 | yes | the same, whole |
| centipiede_eroe | 258 (20 sliding) | 0 | yes | the same, with no clip: the motion must be generated |
| propulsione_lanciatore | 147 | 366 | no (record `cingolo`); yes since G1 | tracks, steering, suspension |

General already: reader, pose tree, clips, markers, the driver grammar. Not general: `model.json` is written by hand for every
model (9 virtual joints, 20 drivers for the tank); the drivers read the game's weapons (`WeaponView`), so a model moves only when
it stands in for a unit; there is no motion for legs, spines, wheels, tracks or arms.

**New modules** (proposed and accepted by the owner on 2026-12-22, with one addition, verbatim: "solo anche con caratteristiche
tipo danno vita etc per poterne vedere una simulazione"): the stage also gives a model health, damage, range, speed, so that it can be
watched in a **simulation**. These are test values that live beside the model and exist only on the stage and in the sandbox: still no
blueprint in `data/blueprints`, no factory, no balance, no AI, no skirmish.
- **G1 Signals and stage**: the drivers read neutral signals (speed, turn, look direction, shot, rest, health) with two sources, a
  scripted choreography and the real simulation; a stage plays any model folder, with no hand-written `model.json` needed, and writes a
  contact sheet and a video; a test unit made in memory from the model + its test values fights in the sandbox.
- **G2 Recognition**: from tree, axes, limits, names and materials to the role of each joint, and a drafted `model.json` with a
  reason and a confidence per line. Check: the tank's hand-written file is the answer key; then the other nine.
- **G3 Legs and spine**: ground contact, gait and body follow for any number of legs (zampa, centipede).
- **G4 Tracks, wheels, spinning barrels, torso** (propulsione_lanciatore, minigun, busto_marine).
- **G5 The protocol**: the written method from shape to motion, what a modeller declares and what is inferred, automatic motion
  checks (limits, no jumps, feet that do not slide, pivots that hold). Acceptance: a model never used while building it.
- **G6 Aim before fire** (owner, 2026-12-28): a shot leaves only when the barrel that fires it points at the enemy; until then the model
  moves its own joints (turret, elevation) and, where they do not reach, itself by its own propulsion. Entry in section 7.

**Paused by the owner (2026-12-28), kept for a future implementation, not part of the running plan**: **G4** (tracks,
wheels, spinning barrels, torso: "it is looks") and **S4** (automatic checks of the light copy,
[track-C-simplify.md](track-C-simplify.md) section 5).

**Exit test, round 1** (2026-12-29, the 17 models of the library through every tool): [track-C-exit.md](track-C-exit.md).

## 0b. Simplification (asked by the owner on 2026-12-22): modules S1-S4 and L1
Turn the artistic model into a light one that keeps everything useful: one outer shell per joint instead of crossing solids, and
classic game bones translated from the CAD joints. Plan, measurements and what goes in which repository:
[track-C-simplify.md](track-C-simplify.md). In the pipeline it comes after G2 (roles are read on the original); S1 can be built before
or beside it. Contracts of G1-G5 hold: joint names, pivots, limits, clips, materials and markers do not change.

## 0c. Textures (asked by the owner on 2026-12-29): modules T1-T5, on hold and under discussion (owner, 2026-12-29)
The library's textures are Blender recipes, not images, and nothing in the game makes textured models: T1 gives the light models UV, T2 bakes geometry maps from
the original, T3 paints them by recipe, T4 draws them, T5 proves it on the 17 models. Plan, measurements, decisions and questions:
[track-C-textures.md](track-C-textures.md). They come after S1 and S3 and replace decision D5 (plain colours) for models that have maps.

## 0. How to run this track

- **Who writes the code** (owner, 2026-12-16: "il lavoro deve essere orchestratore e tutto agenti"): the session
  that runs this track is the orchestrator and writes no module code itself; every module is done by a sub-agent
  from its brief, and the orchestrator briefs, watches, reviews and merges. (C1 and the start of C2 were written in
  the owner's session directly: not again.)
- **Order**: C1 → C2 → C3 → C4 → C5, one agent per module, each merged before the next starts. C5 (blueprint, data,
  sim tests) may start once C2 is merged when a second agent slot is free; its battle screenshot then waits for C4.
  C6 needs the owner's OK (another repository). C7 and C8 come after C5, in either order.
- **Agents**: at most 2 at a time for this track's orchestrator, sub-agents counted; the owner's parallel sessions do not count (WORKFLOW, 2026-12-22). On 2026-12-16
  the session "tests that use the cores", branch `owner/test-parallel`, owns `tools/test/**`: track C does not edit
  it. `model: "sonnet"`, `effort: "medium"` for every module (owner, 2026-12-24; C1-C4 were built on Opus). Cap 200k, CHECKPOINT 165k, `--self` every 8 calls, WIP per step (AGENT_RULES, owner 2026-12-16). No sub-agents are expected (nothing in the track is
  separable content with a contract of its own); if an agent wants one, it is for tests on a written contract only.
- Each prompt carries its `CTX-TAG:` line (AGENT_RULES). The merge diff is read by a review agent that answers in 20 lines (WORKFLOW
  "Lifecycle of a wave" step 6).
- **Briefs** = the module's section 7 entry + sections 3-6 (the parts the module touches) + ROADMAP2 section 8 with
  this track's exception: **performance is printed, not gated, until C7** (rule 8.3), but rule 8.4 holds (a
  `GraphicsSettings` switch; Low = off = today's cost: the procedural Nitrous).
- **Worktree per module** from the current main (`isolation: "worktree"` or `git worktree add` by the
  orchestrator), merged by the orchestrator after `python3 -I tools/test/check.py merge` and `arch.py review`.
- **Files the track owns**: `src/Rts.Client/Rendering/Cad/**`, `src/Rts.Client/Rendering/UnitModels.Cad.cs`,
  `UnitRenderer.Cad.cs`, `EffectsRenderer.Cad.cs`, `data/models/cad/**`, `tools/models/**`,
  `tests/Rts.Client.Tests/Cad*Tests.cs` and `Fixtures/cad/**`, `screenshots/cad/`, the section "CAD models" of
  `docs/architecture/rendering.md`, the section "Bringing in a CAD model" of `docs/DEV_GUIDE.md`. Shared files get
  minimal, additive edits only (section 4.4).
- **The owner looks** at a contact sheet after C2 (static model), C3 (clips beside the Blender video), C4 (a fight)
  and C5 (the unit in a game). Agents read only their sheet, not every frame.

## 1. Facts

### 1a. The model library (read 2026-12-16; nothing in it was changed)
- `/run/media/marco/RTSe3D/modelli3dRTS`: Python 3.14 + uv (`.venv` present), build123d 0.14 → OCCT glb + "scheda
  cinematica"; basedpyright strict, ruff, pytest + Hypothesis; Blender 5.3.1 renders. **Not a git repository**:
  provenance is SHA-256 + size + mtime. Docs in Italian: `APPRENDIMENTI.md`, `apprendimenti/{animazione,
  caso-carro-hover,blender,metodo}.md`, `progettazioneDeiModelli3d/workflowModellazione.md` (section 10 = joints,
  poses, clips).
- Code: `src/meccanica/nucleo/assieme.py` (Pezzo, Assieme, `albero_cinematico`, `in_posa`, `esporta_glb(path,
  qualita)`; tessellation `bozza` 2.0 mm / 0.35 rad, `fine` 0.25 mm / 0.08 rad, `primo_piano` 0.08 mm / 0.04 rad),
  `nucleo/materiali.py` (10 slots: corazza, corazza_secondaria, metallo_scuro, metallo_lucido, canna, gomma,
  pericolo, luce, energia, sensore), `nucleo/animazione.py` (`Traccia.valore`, `scheda_cinematica`),
  `nucleo/giunti.py` (`trasformazione`: delta = valore − riposo), `blender/rig.py` + `render.py` (keys at frame
  `1 + t·fps`, fps 12).
- `strumenti/esporta.py NAME --qualita ...` writes **into** `uscite/<name>/` and would overwrite the owner's files.
  A re-export for the game calls the API instead (`carica_tutto()[name]()`, `assieme.esporta_glb(tmp, "bozza")`,
  `scheda_cinematica(assieme, animazioni_registrate()[name]())`) through `uv run --project <model repo>` into a temp
  folder of the game repo, with `PYTHONDONTWRITEBYTECODE=1`. Never the CLI.
- Other finished outputs (future candidates): `uscite/{antenna,botola,faro,lanciamissili,pistone,pod_sensore,
  propulsore_hover,torretta_remota}` (2-10 MB each).

**`uscite/carro_hover/`** (97 MB in all):
- `carro_hover.glb`: 27,985,280 B, OCCT 8.0, glTF 2 binary, SHA-256 `bd255484…a756a`
  (`.claude/notes/cad-plan/source-sha256.txt`). 149 nodes: root `carro_hover` with rotation quaternion
  [−0.7071, 0, 0, 0.7071] (−90° about X: CAD Z-up → glTF Y-up) and 148 children, one mesh each. Node name
  `<material>__<NNNN>__<path>`, e.g. `corazza__0000__scafo/nucleo`. Piece TRS in the **CAD frame, metres**
  (translation on 141 nodes, rotation on 63, no scale). 11,727 primitives (one per B-rep face), 40,260 accessors,
  POSITION / NORMAL / TEXCOORD_0, **all indices UNSIGNED_SHORT** (so every primitive < 65,536 vertices), tight
  strides, mode triangles. **694,156 vertices, 739,500 triangles.** 8 colour-only materials, no animations.
- `carro_hover.cinematica.txt` (7,915 B, SHA-256 `390d1eb0…e8cc`): section 4.2.
- `carro_hover_animato.glb` (Blender, 184,616 v, empties `.telaio` / `.moto`, 3 animations): **its clips play 2×
  fast** (dimostrazione 8 s → 4.04 s, 97 linear keys: 12 fps keys written as 24 fps). Not a source.
- `render/dimostrazione.mp4`: 960×600, **12 fps, 97 frames, 8.08 s, correct timing**: frame k ↔ t = k / 12 s. The
  visual reference for the clips (`ffmpeg` / `ffprobe` are installed).

**Semantics** (from `giunti.py`, `animazione.py`, `workflowModellazione.md` section 10): a revolute joint
(`rotazione`) is in degrees, a prismatic one (`traslazione`) in mm; the geometry is built at rest, so the motion is
value − rest; right-hand rule about the axis through the pivot; a joint's parent is the smallest joint that contains
it; a piece belongs to its innermost joint; pieces not listed are static (on the hull). Clip interpolation `morbida` =
smoothstep `u·u·(3 − 2u)`, `lineare` = u; before the first key = the first value, after the last = the last; a
cyclic flag per clip.

**Joints** (CAD mm; axes in the CAD frame: +X forward, +Y left, +Z up):

| joint | parent | pivot | axis | rest | min | max | pieces / vertices |
|---|---|---|---|---|---|---|---|
| (static hull) | - | - | - | - | - | - | 50 / 377,089 |
| torretta/brandeggio (turret yaw) | - | 0 0 2350 | +Z | 0 | −20 | 20 | 41 / 210,900 |
| torretta/elevazione (main barrels) | torretta/brandeggio | 2300 0 3400 | −Y | 0 | −8 | 25 | 9 / 3,188 |
| torretta/lanciamissili/elevazione | torretta/brandeggio | −2300 −2600 3750 | −Y | 8 | 0 | 30 | 8 / 40,422 |
| torretta/sensore/pod/brandeggio | torretta/brandeggio | 400 1150 4150 | +Z | 0 | −180 | 180 | 7 / 19,326 |
| torretta/botola/cerniera (hatch) | torretta/brandeggio | −1850 800 4405 | −Y | 0 | 0 | 110 | 3 / 22,240 |
| torretta/remota/brandeggio | torretta/brandeggio | −1300 −800 4150 | +Z | 0 | −180 | 180 | 3 / 2,612 |
| torretta/remota/elevazione | torretta/remota/brandeggio | −1300 −800 4473.4 | −Y | 6 | 0 | 15 | 7 / 4,385 |
| remota_sinistra/brandeggio | - | 3600 2625 2500 | +Z | 0 | −180 | 180 | 3 / 2,612 |
| remota_sinistra/elevazione | remota_sinistra/brandeggio | 3600 2625 2823.4 | −Y | 6 | 0 | 15 | 7 / 4,385 |
| remota_destra/brandeggio | - | 3600 −2625 2500 | +Z | 0 | −180 | 180 | 3 / 2,612 |
| remota_destra/elevazione | remota_destra/brandeggio | 3600 −2625 2823.4 | −Y | 6 | 0 | 15 | 7 / 4,385 |

Clips: `brandeggio` 6 s, `puntamento` 5 s, `dimostrazione` 8 s (all 11 joints, 4-6 keys each); all cyclic.

**Geometry**: model bbox [−6.1, −4.116, 0.525] .. [8.6, 4.116, 6.55] m; the hull is 12.2 m long and 8.232 m wide
(the same 12.2 m as the procedural Nitrous drawings), hovers 0.525 m above the ground; the main barrels reach
x = 8.6 m (2.5 m past the bow). Materials used: metallo_scuro 57 pieces, metallo_lucido 25, corazza_secondaria 22,
corazza 21, energia 11, canna 5, sensore 5, luce 2. **The 17 bolt pieces (`*/bulloni`) are 52 % of all vertices**
(361,760; 31,920 each for the thruster and remote rings), the antenna springs and whips another 11 %: the C7 lever.
Piece list (all 148: index, material, joint, vertices, path) in `.claude/notes/cad-plan/pieces.txt`; the groups:
0-1 hull core and engine deck, 2/15 sponsons, `sinistra|destra/propulsore_0..2/{cassa,anelli,emettitore
(energia),bulloni}`, 28-30 turret ring / core / bustle, 31 mantlet, 32-39 `torretta/cannone_sx|dx/{culatta,
rotaie (canna),bobine,nucleo (energia)}`, 40-48 missile pod (one `missili` piece holds every missile), 49-59 sensor
pod, 60-67 the static 2×2 roof launcher `torretta/sensore/missili/*`, 68-75 hatch, 76-87 turret remote gun,
88-105 two antennas `{piastra,bulloni,zoccolo,anima,molla,colletto,stilo,puntale,giunti}`, 106-129 the two hull
remote guns (`remota_sinistra|destra/*`, built like the turret one), 130-147 two headlights `faro_*` (`lenti` =
luce).

**Not in the model** (found, reported, worked around by the manifest): no team-colour slot, no anchor / marker
records (muzzles, exhausts), no recoil, thruster or antenna joints, no format version in the sheet; the turret
traverses only ±20°.

### 1b. The game side (main 5297be3)
- **Model frame**: forward +Z, up +Y, **+X = the unit's left**, origin on the ground in the footprint centre.
  `UnitRenderer.ModelMatrix` = `CreateScale(size) · CreateRotationY(π/2 − heading) · CreateTranslation(pos)`, then
  Transpose (hard rule 5). Sim heading h points along (cos h, sin h) in (x, z); model +X maps to (sin h, −cos h).
  A model-frame yaw of +v (turning toward +X) gives world yaw h − v: **turning left decreases the world angle**.
- **CAD → game frame**: (x_g, y_g, z_g) = (Y_c, Z_c, X_c) × scale: a cyclic permutation, det +1, so the right-hand
  rule, angle signs and triangle winding are kept. Axes map the same way: +Z_c → +Y_g (yaw, + = left), −Y_c → −X_g
  (pitch, + = barrel up: a rotation about −Y turns +X toward +Z). Pivots mm → m (÷ 1000) → × scale. The glb root's
  rotation is checked to be the −90° X quaternion and then ignored (anything else is refused).
- **Meshes**: `MeshBuilder.Upload` has 16-bit indices (≤ 65,535 vertices per mesh); `InstancedMesh.Draw` uses
  `Rlgl.DrawVertexArrayElementsInstanced` with GL_UNSIGNED_SHORT; per instance a mat4 + vec4 (team rgb + death fade)
  at locations 10-14, the V5 "wide" layout adds 15. Vertex alpha = material tag (255 metal, 0 team, 128 glow,
  `TagDark` 200, `TagGlass` 210, `TagTread` 220). `MeshBuilder.Plain` = no automatic skins (the Nitrous uses it).
  Baked AO (`UnitAo`) is costly on big meshes. `MeshLod` clusters ushort input only. `StlMesh.cs` +
  `data/models/fatboy.stl` (929 KB) are the precedent of a model file in `data/`.
- **Files**: `Rendering/UnitModels.cs` (`UnitModel`: Body, Turret, TurretPivots, Parts, Muzzles, ...; `Builders(bp)`
  = upload-free meshes + barrel tips, used by `HitboxFit` and tests; `case "nitrous"` and `NitrousRadius`),
  `UnitModels.Swap.cs` (`ShapeOf(bp)`, `--model-swap BP=SHAPE`: `cad:carro_hover` already parses as a shape),
  `UnitModels.Nitrous.cs` (fit `s = min(w / 5.4, l / 12.2)`), `UnitModels.Rigs.cs`, `UnitRenderer.cs` (ModelMatrix,
  shadow pass "units only", `AddUnit`, turret loop), `UnitRenderer.Parts.cs` (`BeginParts(fv, cur, prev, alpha)`,
  `_rigTick = prev.Tick + alpha`), `UnitRenderer.Muzzle.cs` (`RecordMuzzlePose`, `TryMuzzle`),
  `EffectsRenderer.Muzzle.cs` (`TakeBarrel`, `MuzzleMath.TakeBarrel(ref turn, tick, consume)`), `MuzzleTips.cs`,
  `HitboxFit.cs` (`--export-hitboxes` → `data/hitboxes.json`, Pitch / Recoil parts excluded; `HitboxFitTests` red
  when stale; hitboxes are sim data: every shot stops on the first enemy box), `UnitRig.cs` (`Recoil(sinceShot,
  distance)`, `HoverTilt`, `LerpAngle`, ...), `ModelStudio.cs` (`--scene studio:BP`), `ClientOptions.Parse.cs`,
  `Menus/GraphicsSettings.cs` (switch pattern `X.Preset = X.PresetOn(s.PostFxQuality, PostFx.SpecCli)`, CLI wins).
- **Snapshot**: `WeaponView { Yaw (world rad), Pitch (rad, + up), ShotTick (latest shot tick, −1 = none within its
  reload period) }`, `WeaponOf(k, wi)`, `UnitStore.MaxWeapons = 4`. With no target the sim slews the turret back to
  the hull heading and sets pitch 0 (`WeaponSystem.cs` ~97, ~124): there is no "engaged" flag.
- **Blueprints**: `WeaponBlueprint` YawMin / YawMax (default ±180; a target outside the arc is not acquired unless
  `HullAimed`: then the hull turns), `Muzzles` (U1, turret-space offsets fired in turn; no blueprint uses it yet),
  `Mount`. The Riptide `uef_t2_amphibious_tank`: Layer Hover, MaxSpeed 3.7, TurnRate 90, YawMin/Max ±10 +
  HullAimed, Size [1.2, 0.8, 1.7]. The Percival `uef_t3_heavy_bot`: 7,200 HP, 1,280 mass, 14,000 energy, 4,800
  build time, one gun 1,450 damage × 0.23/s (333 DPS), range 34. `uef_t3_land_factory` Builds 14 ids. Adding a
  blueprint has moved the reference hash before while the game stayed the same (12b-1, 12b-2).

## 2. Decisions

| # | Decision | Why |
|---|---|---|
| D1 | The source of truth is the OCCT glb + the kinematic sheet; the Blender glb is not used. | The Blender clips are mistimed and carry no limits. |
| D2 | A runtime loader in the client (pure C#, `System.Text.Json`, tested headless) reads the files from `data/models/cad/<name>/`; a stdlib Python tool copies and validates them. Ship the `fine` glb as is (28 MB); a `bozza` re-export is a C7 lever (Q6). | The owner's pipeline stays untouched; one format to read. |
| D3 | Rigid pieces on a joint tree; no skinning, no deformation. | The CAD model is rigid by construction. |
| D4 | Animation is client-only, driven by the snapshot; the sim gets only the new blueprint (C5) and one snapshot flag (D11). | Rule 3; replays and multiplayer cannot desync on a look. |
| D5 | Smooth normals from the glb, `Plain` look (no automatic skins), no AO bake at first; material slots map to the game palette by the manifest; team colour by manifest globs; the vertex layout of `MeshBuilder.Upload` (no new unit shader). | The unit shader, V3 materials and V7 lights keep working. |
| D6 | Performance ignored until C7; every module prints its numbers (load ms, vertices drawn, frame ms). | The owner's words. |
| D7 | Joint ↔ weapon mapping, virtual joints, markers and effects live in the manifest (data), never in code. | Rule 10 in spirit; C8 proves it. |
| D8 | The unit is `uef_t3_nitrous` "Nitrous", a UEF T3 heavy hover tank built by `uef_t3_land_factory`, no faction role (the AI does not build it), provisional numbers with a balance "Exceptions" row (Q2). | A new playable entity, outside the FAF roster. |
| D9 | Uniform scale = fit `Visual.Size` X / Z on the manifest's fit box (the static hull, 8.232 × 12.2 m): Size [1.8, 1.0, 2.7] → s = min(1.8 / 8.232, 2.7 / 12.2) ≈ 0.219 u/m (2.67 u hull, 3.2 u with barrels, 1.43 u high) (Q5). | The procedural Nitrous fits the same way. |
| D10 | A fallback shape (`nitrous`) when the asset is missing / invalid or the switch is off; switch `--cad on\|off` in the GraphicsSettings presets (Low = off). | Rule 8.4; a broken asset never breaks a game. |
| D11 | C4 adds `WeaponView.Engaged` (the weapon holds a target), snapshot only, written by `SnapshotWriter.Weapons.cs`. | Idle poses, scans and the hatch need it; no hash or save change. |
| D12 | The manifest speaks the sheet's language: names, CAD frame, mm and degrees. The loader converts once. | The owner can read it beside the sheet. |

## 3. The asset contract (what the game reads)

### 3.1 Folder `data/models/cad/<name>/`
`<name>.glb` and `<name>.cinematica.txt` copied byte for byte from `uscite/<name>/`; `model.json` (the manifest,
hand-written, section 3.4); `source.txt` (source paths, SHA-256 and size of both files, source mtime, import date,
model-repo tessellation quality, "the model repo has no git"). `*.glb binary` in `.gitattributes`.

### 3.2 The kinematic sheet (grammar)
(2026-12-22: the library is now in `modelli3dRTS/meccanica-3d/`, its sheets in `uscite/<name>/` there; the track records `cingolo` /
`pattino` that G1 reads are in rendering.md "CAD models".)
Tab-separated UTF-8 lines; `#` starts a comment line (the first line names the model and the units: "mm, gradi,
secondi; +X avanti, +Z su"). Numbers use a decimal point: parse with `CultureInfo.InvariantCulture` (this machine's
locale is Italian). Records:
```
giunto  NAME  PARENT|-  rotazione|traslazione  PX PY PZ  DX DY DZ  REST  MIN  MAX
pezzo   INDEX  JOINT
clip    NAME  DURATION  CYCLIC(0|1)
chiave  CLIP  JOINT  TIME  VALUE  lineare|morbida
```
(pivot and axis are one tab field each, three numbers separated by spaces). Refused with a message naming the line:
an unknown record or interpolation, a wrong field count, an unparsable number, a zero axis (others are normalised),
an unknown or cyclic parent, a duplicate joint / piece / clip, a piece index not in the glb, REST outside [MIN, MAX],
a key of an unknown clip or joint, a key time outside [0, DURATION]. Keys are sorted by time per (clip, joint).
Which key's mode governs a segment and how a cyclic clip wraps: as `Traccia.valore` does (C3's golden fixture pins
it).

### 3.3 The glb subset
Accepted: glTF 2.0 binary, one JSON + one BIN chunk, nodes with TRS or `matrix`, meshes of triangle primitives,
POSITION + NORMAL (TEXCOORD_0 ignored), indices UNSIGNED_SHORT / UNSIGNED_INT / UNSIGNED_BYTE, float components,
any byteStride. Refused: bad magic, version ≠ 2, `extensionsRequired`, sparse accessors, non-triangle modes, missing
NORMAL, unknown component types, a node name that does not parse as `<material>__<NNNN>__<path>`, piece indices
that are not 0..N−1 once each, a root rotation other than the expected −90° X.

### 3.4 The manifest `model.json`
```json
{
  "format": 1,
  "name": "carro_hover",
  "fitBox": "static",                       // the pieces fitted to Visual.Size: "static" = the hull pieces
  "fallbackShape": "nitrous",
  "materials": { "corazza": "hull", "corazza_secondaria": "hull_dark", "metallo_scuro": "dark",
                 "metallo_lucido": "metal_light", "canna": "barrel", "gomma": "black", "pericolo": "hazard",
                 "luce": "glow_warm", "energia": "glow_energy", "sensore": "glass" },
  "team": ["*/sponsone", "torretta/bustle"],  // path globs drawn in team colour (target 15-25 % of the visible surface)
  "virtualJoints": [
    { "name": "torretta/cannone_sx/rinculo", "parent": "torretta/elevazione", "kind": "traslazione",
      "pivot": "0 0 0", "axis": "-1 0 0", "rest": 0, "min": 0, "max": 650, "pieces": ["torretta/cannone_sx/*"] },
    { "name": "torretta/cannone_dx/rinculo", "...": "the same on the right" },
    { "name": "torretta/remota/arma/rinculo", "parent": "torretta/remota/elevazione", "kind": "traslazione",
      "pivot": "0 0 0", "axis": "-0.9945219 0 -0.1045285", "rest": 0, "min": 0, "max": 150, "pieces": ["torretta/remota/arma/*"] },
    { "name": "torretta/antenna_sinistra/oscilla_x", "parent": "torretta/brandeggio", "kind": "rotazione",
      "pivot": "top:torretta/antenna_sinistra/molla", "axis": "1 0 0", "rest": 0, "min": -12, "max": 12,
      "pieces": [] },
    { "name": "torretta/antenna_sinistra/oscilla_y", "parent": "torretta/antenna_sinistra/oscilla_x",
      "kind": "rotazione", "pivot": "top:torretta/antenna_sinistra/molla", "axis": "0 1 0", "rest": 0,
      "min": -12, "max": 12, "pieces": ["torretta/antenna_sinistra/stilo", "torretta/antenna_sinistra/puntale"] },
    { "name": "...", "...": "the two hull remotes' recoil joints and the right antenna's sway joints, the same way" }
  ],
  "markers": {
    "w0": ["tip:+x:torretta/cannone_sx/rotaie", "tip:+x:torretta/cannone_dx/rotaie"],
    "w1": ["tips:+x:torretta/lanciamissili/missili"],
    "w2": ["tip:+x:torretta/remota/arma/rotaie", "tip:+x:remota_sinistra/arma/rotaie",
           "tip:+x:remota_destra/arma/rotaie"],
    "w3": ["tips:+x:torretta/sensore/missili/missili"]
  },
  "drivers": {
    "torretta/brandeggio": "weapon:0:yaw",
    "torretta/elevazione": "weapon:0:pitch",
    "torretta/cannone_sx/rinculo": "weapon:0:recoil:0",
    "torretta/cannone_dx/rinculo": "weapon:0:recoil:1",
    "torretta/lanciamissili/elevazione": "weapon:1:pitch | rest",
    "torretta/remota/brandeggio": "weapon:2:yaw | scan:9:50:0",
    "torretta/remota/elevazione": "weapon:2:pitch | rest",
    "remota_sinistra/brandeggio": "weapon:2:yaw | scan:9:70:0.33",
    "remota_destra/brandeggio": "weapon:2:yaw | scan:9:70:0.67",
    "torretta/sensore/pod/brandeggio": "weapon:3:yaw | scan:7:60",
    "torretta/botola/cerniera": "state:hatch:80",
    "torretta/antenna_sinistra/oscilla_x": "sway:12",
    "torretta/antenna_sinistra/oscilla_y": "sway:12",
    "...": "the right antenna's two, the same way"
  },
  "effects": { "thrusters": "*/propulsore_*/emettitore", "lights": "faro_*/lenti" },
  "clips": { }
}
```
(Comments here are for the reader: the real file is plain JSON.) Every joint without a driver stays at rest. Rules:
names and globs match piece paths (`*` = one path segment, `**` = any); a virtual joint takes its pieces from their
sheet joint (the pieces must belong to the parent's subtree); pivots and axes are in the CAD frame, mm; a pivot may be
a literal or a marker (`top:PIECE`, `tip:±x|±y|±z:PIECE`); `tip` = the centre of the piece's rest-pose vertices
within 1 cm of its extreme along that axis, `tips` = the same for each connected solid of the piece,
then split into clusters by overlapping spans (the `MuzzleTips` rule: one round mouth = one tip; corrected by C3, section 11); markers move with their piece's joint. (S1) A marker may also be `at:X Y Z:JOINT`, a point already measured (mm, rest pose) that moves with JOINT
(virtual ones too; `-` = the static hull): the light models use it, their original pieces are gone; no pivot takes it. The loader refuses an unknown
key, joint, piece, material, glob that matches nothing, marker or driver (section 5.4), with the file and the key.
The real `team` globs and recoil travel are tuned by C2 / C4 on screenshots and written back here.

### 3.5 The import tool `tools/models/import_cad.py`
(G1: `--all SRC_ROOT --dest DIR` copies every model of the library at once; the copy for the stage is `<repo>/cadlab/`, gitignored:
`python3 -I tools/models/import_cad.py --all /run/media/marco/RTSe3D/modelli3dRTS/meccanica-3d/uscite --dest cadlab`.)
`python3 -I tools/models/import_cad.py SRC_DIR NAME [--dest data/models/cad] [--check]`, stdlib only: copies the
glb and the sheet, writes `source.txt`, validates both (the subset of 3.2 / 3.3, the same refusals as the C#
loader, which stays the authority), prints the stats of section 1a (pieces, vertices, triangles, per joint, bbox,
materials). `--check` = the copied files still match `source.txt` and the source folder (a re-export is visible). It
never writes the model repository. Optional `--quality bozza|fine` (C7) re-exports through the API into a temp
folder (section 1a), never with the CLI.

## 4. Runtime design

### 4.1 Files (new, `src/Rts.Client/Rendering/Cad/` unless noted)
| File | What | Module |
|---|---|---|
| `GlbReader.cs` | container, JSON, accessors → per piece: name, material, path, local TRS, triangles (positions, normals, int indices) | C1 |
| `KinematicSheet.cs` | the sheet → joints, pieces, clips, keys; refusals | C1 |
| `CadManifest.cs` | `model.json`, globs, markers, driver strings parsed to a small AST | C1 (parse), C2-C4 (use) |
| `CadFrame.cs` | P (CAD → model frame), mm / m, scale; pivots and axes once at load | C1 |
| `CadAsset.cs` | the CPU model: pieces in the model frame at rest, the pose tree (sheet + virtual joints), markers; cache by name; load timings | C2 |
| `CadMesh.cs` | GPU chunks: per pose node, its pieces packed into chunks of ≤ 65,535 vertices, one `InstancedMesh` each | C2 |
| `CadProxy.cs` | a rest-pose proxy ≤ 65,535 vertices (int-index vertex clustering), split as Body + Turret + a `barrel` part on the Pitch channel | C2 |
| `CadPose.cs` | joint values → local / world matrices of every pose node | C3 |
| `CadClip.cs` | clip sampling | C3 |
| `CadAnimator.cs` | per-unit state, layers, rate limits, blend, clamps (section 5) | C3 (L0, L3), C4 (L1, L2) |
| `CadDrivers.cs` | drivers and the aim solver | C4 |
| `UnitModels.Cad.cs` (`Rendering/`) | shape `cad:NAME`: fit scale, `UnitModel.Jointed`, fallback, `Builders` = the proxy | C2 |
| `UnitRenderer.Cad.cs` (`Rendering/`) | per pose node instance lists, shadow pass, posed muzzles | C2, C4 |
| `EffectsRenderer.Cad.cs` (`Rendering/`) | thrusters, headlights, flashes from posed markers | C4 |
| `CadDebug.cs` | `--cad-pose`, `--cad-clip`, `--cad-joints` overlay, `--cad-info` | C3 |

### 4.2 Load and build
`UnitModels.Build(bp)` with `ShapeOf(bp)` = `cad:NAME` → `CadAsset.Load(NAME)` (cached; parse, convert to the model
frame at the blueprint's fit scale, resolve the manifest) → `CadMesh` (GPU) + `CadProxy` → a `UnitModel` whose Body /
Turret / Parts / Muzzles are the proxy's and whose new field `Jointed` holds the CAD model. Every blueprint with a
`cad:` shape is loaded when a session starts (beside the other models), not at the first sight of a unit: a 28 MB
parse is a hitch of about a second. `Builders(bp)` (no GPU) returns the proxy, so `HitboxFit`, `MuzzleTips` and the
tests see the real look. On any refusal: one warning in the log naming file and key, then the `fallbackShape`.

### 4.3 Drawing
In `UnitRenderer.AddUnit` one hook: a unit whose model has `Jointed`, alive, built and drawn normally (not a
hologram, death, wreck, submerged, cloaked or status pass), with the switch on → `UnitRenderer.Cad.cs` computes its
pose (section 5) and adds, per pose node g, the instance `World_g · UnitMatrix` (row vectors, then Transpose) to the
lists of g's chunks; the unit's rigid Body / Turret are then not drawn. `UnitMatrix` is exactly the rigid path's
(the asset is built at the blueprint's size like every model; tilt, hover bob, heading, position), so body motion
comes free.
Chunks are drawn in the colour pass and the units' shadow pass; team colour and death fade go through the instance
vec4 as for every unit. Every other path (holograms, deaths, wrecks, status overlays, cargo, submerged, LOD, the
icon zoom) draws the proxy through the existing code. Jointed models are posed at every distance until C7 (no LOD,
no 110 u limit). `ModelStudio`'s draw path is checked to take the same hook.

### 4.4 Shared edits (minimal, additive)
`UnitModels.cs` (one `case` / prefix check for `cad:` in `Build` and `Builders`, one field `Jointed` in `UnitModel`),
`UnitRenderer.cs` (one hook in `AddUnit`, one call in the shadow pass), `ClientOptions.Parse.cs` (flags),
`Menus/GraphicsSettings.cs` (one preset line), `GameSession.cs` or the model preload point (one call), C4:
`Rts.Sim/Snapshot/SimSnapshot.Weapons.cs` + `SnapshotWriter.Weapons.cs` (D11), C5: blueprint JSON, the T3 land
factory's `Builds`, `data/hitboxes.json`, `docs/balance/README.md`.

## 5. Animation plan

### 5.1 The pose model
- **Pose nodes**: the static root (hull), each sheet joint, each virtual joint. Each node has a parent (root = none),
  a kind (rotation / translation), a pivot p and unit axis a in the model frame (scaled), rest, min, max, and a value
  v (degrees or mm). Nodes are stored in topological order (parents first): a child's driver reads its parent's
  world matrix of this frame.
- **Maths** (System.Numerics, row vectors, `v' = v · M`): rotation `Local = T(−p) · R(a, v − rest) · T(p)`;
  translation `Local = T(a · (v − rest) · mm · s)`; `World_k = Local_k · World_parent(k)`; root = identity. v is
  clamped to [min, max] (a ±180 joint wraps instead: its span is 360). v = rest everywhere → every World = identity
  → the drawn model equals the asset at rest (a test).
- **Sign pins** (tests): yaw +10 on `torretta/brandeggio` moves the barrel tip toward model +X (the unit's left);
  `torretta/elevazione` +10 raises it; a child follows its parent; a translation moves by (v − rest) mm along its axis.

### 5.2 Time and per-unit state
- Time = the render tick (`_rigTick`, × 0.1 s): frozen while paused, the same in replays and at any replay speed.
  dt = this frame's tick − the unit's last tick, clamped to [0, 0.25] s.
- `CadAnimator` keeps per unit (keyed by the unit handle: index + generation) the current value and velocity of each
  driven joint, the spring states, the hatch state, the last ShotTick per weapon and its barrel, the clip weight.
  Entries unseen for 2 s are pruned. A rewind (tick going back) or a jump of more than 10 ticks (seek, catch-up)
  snaps every joint to its target, clears springs and recoil.
- A new unit starts at its targets (no turret swinging in from rest when it leaves the factory).

### 5.3 Layers (evaluated per joint in node order)
1. **L0 rest**: v = rest.
2. **L1 gameplay**: the driver gives an absolute target; the joint moves toward it at its rate limit (wrap-aware for
   ±180 joints: the shortest arc). A joint that follows a sim angle (`weapon:N:yaw|pitch`) tracks it **exactly**
   while the sim angle is inside its limits, so shots leave the drawn barrel; its rate limit applies only when it
   changes source (engaged ↔ idle) or when the sim angle is outside its limits.
3. **L2 additive**: recoil (mm on the recoil joints), sway (degrees on the sway joints), added to L1.
4. **L3 clip override**: a playing clip sets v = lerp(L1+L2, clip value, w) per joint it keys (angle lerp on
   wrapping joints), w ramping 0 → 1 → 0 over 0.25 s at its start and end. Joints it does not key keep L1+L2.
5. **Clamp** last, then build the matrices (5.1).

### 5.4 Drivers (the manifest's grammar)
A driver alone always applies. `A | B` = A while A is active, else B (one level). A weapon driver on a weapon the
blueprint lacks gives its fallback, or rest (so the model can be swapped onto the Riptide, which has one weapon).
| driver | active (for `\|`) when | target | rate |
|---|---|---|---|
| `weapon:N:yaw` | weapon N engaged (`WeaponView.Engaged`, D11) | the aim solver's yaw value toward the weapon's world yaw (5.5) | exact; 90°/s on a source change |
| `weapon:N:pitch` | weapon N engaged | the solver's pitch toward the weapon's world pitch | exact; 60°/s on a source change |
| `weapon:N:recoil:B` | always | `UnitRig.Recoil(sinceShot, max)` when barrel B of weapon N fired (section 5.7) | none (L2) |
| `weapon:N:raise:V` (C4) | weapon N engaged | V (a missile weapon reports a flat pitch) | 60°/s |
| `scan:PERIOD:AMP[:PHASE]` | always | rest + AMP · sin(2π (t / PERIOD + PHASE + a share per unit)) | 40°/s until caught up, then exact |
| `state:hatch[:OPEN]` | always | OPEN (default 80°) when the hatch state is open, else rest (5.7) | 60°/s |
| `sway:AMP` | always | the damped spring of 5.7 (one driver on EACH sway joint) | none (L2) |
| `spin:RATE` | always | v += RATE · dt (deg/s), wrapped | none |
| `fixed:V` | always | V | 60°/s |
| `rest` | always | rest | 60°/s |
| `clip:NAME` | always | the clip on loop through L3 (debug, showcase) | — |
With `Engaged` false the sim still reports a yaw / pitch (slewing home, pitch 0): `weapon:N:yaw` alone follows it,
so the main turret returns home at the sim's own rate; a `| B` fallback lets a joint do something else when idle
(the launcher back to its rest 8°, the remotes scanning).

### 5.5 The aim solver (pure, tested)
Input: the weapon's world yaw Y and pitch P (snapshot, interpolated prev → cur with alpha like the rigid path), the
unit matrix (with tilt), the joint's parent world matrix of this frame. Desired world direction d = (cos Y cos P,
sin P, sin Y cos P) → into the model frame (inverse of the unit rotation) → into the joint's parent frame (inverse of
World_parent's rotation) → for a revolute joint: project on the plane ⊥ a and take the signed angle (right-hand
about a) from the joint's zero direction (+X_c, forward, in the parent's frame): value = that angle (degrees); a pitch
joint takes the elevation instead (C4: the projection flips while the mount is > 90° off). So with a level hull and an unturned parent a yaw joint gets v = deg(wrap(H − Y)) and a pitch joint
v = deg(P); the solver also handles tilt and stacked joints (the turret remote rides the turret yaw). A pitch joint
whose rest is not 0 (the launcher, rest 8) was built pointing at its rest elevation: value = elevation still holds;
C3 checks it on the launcher tube's long axis. Several joints of one weapon (the three remotes of w2) aim along the
same world direction (parallel; the snapshot has no target point).

### 5.6 The tank, joint by joint
| joint | driver | idle | notes |
|---|---|---|---|
| torretta/brandeggio | w0 yaw | home with the sim | ±20°; w0 has YawMin/Max ±20 + HullAimed, so the hull turns to the target (Q1) |
| torretta/elevazione | w0 pitch | 0 with the sim | −8..25 |
| torretta/cannone_sx/dx/rinculo | w0 recoil barrel 0 / 1 | 0 | virtual; 650 mm (tuned by C4), twin barrels in turn |
| torretta/lanciamissili/elevazione | w1 pitch | rest 8 | rides the turret; the sim reports pitch 0 for a missile weapon: `weapon:1:raise:V` while engaged |
| torretta/remota/brandeggio + elevazione | w2 yaw / pitch | scan, elev rest 6 | all round, 0..15 |
| remota_sinistra/destra brandeggio + elevazione | w2 yaw / pitch | scan with phases 0.33 / 0.67 | on the hull, all round |
| the three `*/arma/rinculo` | w2 recoil barrel 0 / 1 / 2 | 0 | virtual, ~150 mm; w2's shots leave the three tips in turn |
| torretta/sensore/pod/brandeggio | w3 yaw | `scan:7:60` | the sensor pod looks where the AA aims |
| torretta/botola/cerniera | `state:hatch:80` | — | 0..110 |
| antennas (2 × 2 sway joints) | `sway:12` | — | virtual |
| roof launcher `torretta/sensore/missili` | — | — | static on the turret; w3's missiles leave its tips |
`MaxWeapons` 4 is used up: w0 twin railgun, w1 missile pod, w2 remote railguns, w3 AA missiles.

### 5.7 Secondary motion
- **Recoil**: at every shot the effects count (`ShotTick` only for shots they missed) the barrel is the one `MuzzleMath.TakeBarrel` gives
  (peeked by the renderer, consumed by the effects as today: one shared turn per (unit, weapon), never a second
  counter); its recoil joint follows `UnitRig.Recoil(sinceShot, max)`. Visible near; a test checks the barrel in
  turn matches the flash's barrel.
- **Hatch** (state machine per unit): closed → opening when the unit has not moved (speed < 0.05 u/s from snapshot
  positions) and no weapon was engaged for 4 s (+ up to 1.5 s per unit); open → closing at once when it moves or a weapon engages. 60°/s.
- **Antenna sway**: per antenna a 2-axis damped spring (natural frequency ~1.5 Hz, damping ratio ~0.25) driven by
  the change of velocity of the antenna's foot in the world (hull, turret and tilt in one); clamped ±12°. Pure function, tested (step input → overshoot then settle; no input → rest).
- **Scans**: smooth, per-joint phase so the three remotes never move in step; a scan joint that becomes engaged
  slews to the solver's value at its rate, then tracks exactly.

### 5.8 Body motion and effects
- Hover tilt and bob come from the rigid path's unit matrix (the Riptide's look).
- Thrusters: per `effects.thrusters` piece (6 emitters) a glow sprite + downwash particles from its centroid along
  −Z_c, stronger with speed; existing `ParticleSystem` kinds, no shader change.
- Headlights: the `luce` lenses already glow by material; optionally one V7 point light per lamp (Lights switch).
- Muzzle flashes, projectiles and beams start at the **posed** markers: `UnitRenderer.Muzzle.cs` records the CAD
  unit's world tips per weapon and barrel, `TryMuzzle` returns them; the existing offset fade does the rest.

### 5.9 Clips
The sheet's clips play through L3: in the studio (`--studio-clip NAME[@T]`), with `--cad-clip`, and from a manifest
`clips` entry (optional, C4: e.g. `"onBuilt": "puntamento"` once when the unit leaves the factory; empty by default).
Sampling (pure): per (clip, joint) the keys; t wraps by DURATION when cyclic; before the first key the first value,
after the last the last; segment mode per `Traccia.valore`.

### 5.10 How the animation is checked
1. **Golden values from the model repo's own code** (C3): `tools/models/cad_golden.py` runs once through
   `uv run --project /run/media/marco/RTSe3D/modelli3dRTS` (reads only) and writes
   `tests/Rts.Client.Tests/Fixtures/cad/carro_hover.golden.txt`: joint values of every clip at 0.25 s steps
   (`Traccia.valore`), and 4 points fixed on each of 8 pieces (barrel tips, launcher, remote guns, hatch lid,
   sensor head) at rest and moved rigidly into 4 poses (`in_posa`; not the posed bbox centre: section 11, C3). The C# tests compare within 1e-3 deg / 1e-3 mm: this pins the semantics to
   the source of truth, not to our reading of it. Regenerated only on a re-import.
2. **Pure tests** (headless): section 7, C3 and C4 lists.
3. **Debug tools**: `--cad-pose JOINT=V,...`, `--cad-clip NAME[@T]` (loop, or hold at T s), `--cad-joints`
   (pivots, axes, names over the model), `--cad-info` (stats, parse / build ms).
4. **Beside the owner's video**: `--scene studio:BP --studio-clip dimostrazione@2,4,6` against
   `ffmpeg -ss T -i render/dimostrazione.mp4 -frames:v 1 OUT.png` (frames 24 / 48 / 72); the cameras differ, the poses
   must match by eye (turret, barrels, launcher, hatch, remotes). The sheet `screenshots/cad/clips_vs_video.png`.
5. **In a fight** (C4): the sandbox battle of section 8 at 1920×1080 with close cameras on the turret.

## 6. The playable unit (CANCELLED with C5: section 0a)
`data/blueprints/units/uef_t3_nitrous.json`: Id `uef_t3_nitrous`, Name "Nitrous", Description "T3 heavy hover tank:
twin railgun, missile pod, remote guns, AA.", Tech 3, Categories `Mobile, Land, DirectFire, Tech3` (as the Riptide
+ T3), no `SupComId` (no FAF counterpart). Visual: Shape `cad:carro_hover`, Size [1.8, 1.0, 2.7], Icon
`land_direct`. Movement copied from the Riptide (Layer Hover) and slowed: MaxSpeed ~2.8, Acceleration ~2.8,
TurnRate ~60. MaxHealth ~5,800 (the Percival × 0.8), cost ~1,150 mass / ~12,500 energy / ~4,300 build time, vision
~26, Radius from the hull. Weapons in this order (the manifest's w0-w3), each copied from a donor and scaled:
| w | name | donor | arc | notes |
|---|---|---|---|---|
| 0 | Twin Railgun | the Percival's gun | YawMin/Max ±20, HullAimed | about 2/3 of the unit's ground DPS, range ~32 |
| 1 | Missile Pod | the UEF T2 mobile missile launcher's weapon | ±20 (rides the turret) | range ≤ w0 + 8 |
| 2 | Remote Railguns | the T1 tank's gun | all round | short range, fast |
| 3 | AA Missiles | the UEF mobile AA's weapon | all round | Air only |
Target: ground DPS of the whole unit ≈ the Percival's 333 ± 15 %. `Muzzles` stay empty (the client's offset fade
covers the difference) unless the duel shows shots visibly bending. The T3 land factory's `Builds` lists it; no
faction role, so the AI does not build it (the coverage report lists it as never built: not a gate failure). A row in
`docs/balance/README.md` "Exceptions" (Unit | Check | Ours | FAF | Reason: "owner's CAD unit, no FAF counterpart,
provisional numbers"); `BalanceSheetTests` green. Hitboxes from the proxy with `--export-hitboxes`. A scenario
`data/scenarios/nitrous_duel.txt` (2 Nitrous vs 6 T1 tanks: the tanks die, a Nitrous lives). The unit card and the
unit database show it without code.

## 7. Modules

### C1 Asset reader, import tool and data folder (S, ~900 lines, prio 1)
- Goal: the game can read and validate the owner's model files, headless, with numbers that match the source.
- Must-haves: `tools/models/import_cad.py` (3.5) run on `carro_hover` → `data/models/cad/carro_hover/` (glb, sheet,
  `source.txt`, a first `model.json` with the materials, the fit box and the fallback, no drivers yet);
  `GlbReader`, `KinematicSheet`, `CadManifest` (parse only), `CadFrame` with every refusal of 3.2-3.4;
  `.gitattributes` line; `docs/architecture/rendering.md` section "CAD models" (the contract of section 3) and the
  `arch.py sync` indexes.
- Owns: `Rendering/Cad/{GlbReader,KinematicSheet,CadManifest,CadFrame}.cs`, `tools/models/import_cad.py`,
  `data/models/cad/**`, `tests/Rts.Client.Tests/CadReaderTests.cs`, `CadSheetTests.cs`, `CadManifestTests.cs`.
- Shared edits: none (`.gitattributes` one line).
- Depends on: nothing.
- Checks: the real asset reads as 148 pieces, 694,156 vertices, 739,500 triangles, names parse, indices 0..147 once,
  the root quaternion accepted; a synthetic one-triangle glb built in the test round-trips; every refusal has a test
  (bad magic, version, sparse, non-triangles, no NORMAL, bad name, duplicate index, wrong root); the sheet gives 11
  joints, 98 piece lines, 3 clips, 55 keys, parents and topological order, refusals, and parses under the Italian
  culture (`CultureInfo.CurrentCulture = it-IT` in the test); frame: the left remote's pivot at game +X, the barrel
  tips at +Z past the hull, the hull bottom at 0.525 m × s; parse time printed. `import_cad.py --check` passes.
- Risks: 28 MB in git (Q6); the reader's memory peak (stream the BIN chunk, no copies of 28 MB).
- Brief notes: do not run the model repo's CLI; the stats script `.claude/notes/cad-plan/stats.py` (main checkout)
  gives the expected numbers.

### C2 The jointed model drawn at rest (M, ~1,300 lines, prio 1)
- Goal: the tank stands in the game, the studio and a sandbox, at rest, in UEF colours with team colour, with its
  shadow; a broken asset or the switch off falls back to the procedural Nitrous.
- Must-haves: `CadAsset` (load + cache, model frame at the fit scale), `CadMesh` (pose nodes → chunks ≤ 65,535
  vertices; faces packed greedily per node), materials and team by the manifest (tune the team globs to 15-25 % of
  the visible surface on screenshots), `CadProxy` (≤ 65,535 vertices, int-index clustering at the coarsest cell that
  keeps the bbox within 1 %; Body + Turret at the turret pivot + a `barrel` part on the Pitch channel from the
  `torretta/elevazione` subtree, so `MuzzleTips.Find`, `HitboxFit` and V5 treat it like a rigged tank),
  `UnitModels.Cad.cs` (`cad:` shape, `Jointed`, fallback, `Builders` = proxy, cull radius from the posed extremes:
  barrels at max elevation, remote guns all round), `UnitRenderer.Cad.cs` drawing every node at its rest pose in
  colour and shadow passes, the preload at session start, switch `--cad on|off` (+ GraphicsSettings presets: on
  from Medium, off on Low), `--cad-info`, the studio sheet. Pose nodes are drawn with identity local matrices so C3
  only fills them in. (Owner, 2026-12-16) **a sandbox tab of its own for the CAD models**: tab "CAD" in the sandbox
  panel (`panel cad`, console `cad` lists them), one entry per asset of `data/models/cad/` (name, pieces, vertices,
  the blueprint it draws), a click places it like the Units tab: the blueprint whose shape is `cad:NAME`, or, while
  an asset has none (before C5), a stand-in blueprint drawn with the asset by a model swap for that session; C3 adds
  the clips there (play / hold a clip on the selected unit), C5 puts the Nitrous in it. `C1`'s `CadAsset` (in
  `CadManifest.cs`) moves to `CadAsset.cs` here.
- Owns: `Rendering/Cad/{CadAsset,CadMesh,CadProxy}.cs`, `UnitModels.Cad.cs`, `UnitRenderer.Cad.cs`,
  `Sandbox/SandboxPanel.Cad.cs`, `CadModelTests.cs`.
- Shared edits: `UnitModels.cs`, `UnitRenderer.cs`, `ClientOptions.Parse.cs`, `GraphicsSettings.cs` (4.4),
  `Sandbox/SandboxPanel.cs` (the `Cad` value of `SandboxPanelTab`, the tab button, the `panel cad` word).
- Depends on: C1.
- Checks: `dotnet run --project src/Rts.Client -- --model-swap uef_t2_amphibious_tank=cad:carro_hover --scene
  studio:uef_t2_amphibious_tank --screenshot screenshots/cad/studio.png` (the sheet), a sandbox screenshot of 3
  swapped Riptides beside procedural Nitrous ones (`--model-swap` both ways), a corrupt copy of the asset in a test
  folder → fallback + one warning; tests: chunks ≤ 65,535 vertices, every piece in exactly one node, vertex and
  triangle totals kept, team share, proxy limits and bbox, `Builders` headless; `--perf-log` numbers at 1920×1080
  with 1 / 10 / 50 units printed (not gated). The owner's contact sheet.
- Risks: the hook in `AddUnit` must not skip the other passes' needs (selection rings, status bars use the radius);
  V3's material pass on smooth normals may look different from the flat procedural models (tune in the palette, not
  in the shader); hologram / death paths with the proxy.
- Brief notes: read `MeshBuilder.Upload` for the vertex layout; `Plain`, no AO.

### C3 Joint poses, clips and the debug tools (S, ~900 lines, prio 1)
- Goal: every joint moves correctly, proven against the model repo's own numbers and the owner's video.
- Must-haves: `CadPose` (5.1), `CadClip` (5.9), `CadAnimator` with L0 and L3, the per-unit state and the time base
  of 5.2, the virtual joints and markers of the manifest (pivots by marker), `CadDebug` (5.10 point 3), studio
  `--studio-clip NAME@T[,T...]`, `tools/models/cad_golden.py` + its fixture (5.10 point 1), the sheet beside the
  video frames (5.10 point 4).
- Owns: `Rendering/Cad/{CadPose,CadClip,CadAnimator,CadDebug}.cs`, `tools/models/cad_golden.py`,
  `Fixtures/cad/carro_hover.golden.txt`, `CadPoseTests.cs`, `CadClipTests.cs`.
- Shared edits: `ClientOptions.Parse.cs` (flags), `ModelStudio.cs` (the clip option, one call).
- Depends on: C2.
- Checks: tests: pivot fixed under its own rotation, the sign pins of 5.1, child follows parent, translation by
  (v − rest) mm, rest = identity, clamps and wrap, the golden values and piece centres (within 1e-3), smoothstep at
  keys and midpoints, linear, before / after, cyclic wrap; the launcher's tube axis at rest within 1° of 8°
  elevation; screenshots: `--cad-joints`, `--cad-pose torretta/brandeggio=20,torretta/elevazione=25,torretta/botola/cerniera=110`,
  the clips-vs-video sheet. The owner's contact sheet.
- Risks: the segment-mode and cyclic-wrap reading (the golden fixture settles it); the model repo's environment
  (`uv run` must work; if it does not, the fixture is written from a hand computation of 3 poses and the gap noted).

### C4 Gameplay drivers and secondary motion (M, ~1,500 lines, prio 1)
- Goal: in a fight the turret, barrels, launcher and remote guns aim where the shots go, barrels recoil in turn, the
  remotes and sensor scan when idle, the hatch opens at rest, antennas sway, thrusters glow, flashes leave the drawn
  tips.
- Must-haves: `WeaponView.Engaged` (D11; snapshot only, no hash change: say so in the commit), `CadDrivers` (5.4)
  with the aim solver (5.5), L1 and L2 in `CadAnimator` with rate limits and wrap, recoil through the shared barrel
  turn (5.7), hatch, sway, scans, the manifest's drivers and tuned recoil travel for `carro_hover` (5.6), posed
  muzzles in `UnitRenderer.Muzzle.cs` / `TryMuzzle`, `EffectsRenderer.Cad.cs` (thrusters, optional headlight lights),
  the optional `clips.onBuilt`.
- Owns: `Rendering/Cad/CadDrivers.cs`, `EffectsRenderer.Cad.cs`, `CadDriverTests.cs`, `CadMotionTests.cs`; L1 / L2
  in `CadAnimator.cs`; the `drivers` / `virtualJoints` / `markers` / `effects` of `model.json`.
- Shared edits: `SimSnapshot.Weapons.cs`, `SnapshotWriter.Weapons.cs` (one field), `UnitRenderer.Muzzle.cs` (the CAD
  branch of the pose record), `EffectsRenderer.Muzzle.cs` (peek of the barrel turn if needed).
- Depends on: C3.
- Checks: tests with a level hull at heading 0: target 45° left → turret clamps at +20; 10° left → +10 and the barrel
  tip direction within 1° of the target; pitch 12° → elevazione 12; hull 0, turret +15, target 90° left → turret
  remote +75; a tilted hull still within 1°; launcher idle → 8; hatch timeline (still 4 s → opens, moves → closes);
  recoil on the barrel in turn = the flash's barrel; rate limit and wrap across ±180; blend ramp; clamps; a seek
  snaps. Screenshots: the sandbox battle (section 8) with `--frames` at several points, close cameras on the turret
  and remotes; `--hitboxes` to see the boxes under the posed model. The owner's contact sheet.
- Risks: the twin-barrel turn shared with the effects (one counter, or the flash and the recoil disagree); muzzle
  tips vs `MuzzleYawTolerance` (0.35 rad) when the turret is clamped at ±20 and the sim yaw is not; the Riptide swap
  with one weapon (the other drivers fall back: test it); `Engaged` for missile weapons.

### C5 (CANCELLED by the owner, section 0a) The playable unit (S, ~800 lines + data, prio 1)
- Goal: a UEF player builds the Nitrous at the T3 land factory and fights with it, in single player, sandbox,
  replays and multiplayer.
- Must-haves: section 6: the blueprint, the factory's `Builds`, the balance "Exceptions" row, `--export-hitboxes`
  (`data/hitboxes.json` updated), the scenario, the unit card / database check, a sandbox group (optional),
  DEV_GUIDE "Bringing in a CAD model" (import → manifest → shape → blueprint → hitboxes → checks), ROADMAP / HISTORY.
- Owns: `data/blueprints/units/uef_t3_nitrous.json`, `data/scenarios/nitrous_duel.txt`, DEV_GUIDE section.
- Shared edits: `uef_t3_land_factory.json`, `data/hitboxes.json`, `docs/balance/README.md`.
- Depends on: C2 (the proxy for hitboxes); the battle screenshot on C4.
- Checks: `BalanceSheetTests`, `HitboxFitTests` current, `MuzzleTipsTests` for the new unit, `duel uef_t3_nitrous
  uef_t3_heavy_bot 6000` over 3 seeds within 35-65 % (provisional numbers), `scenario nitrous_duel`, `fidelity.py`
  lists the unit as without a FAF counterpart, `rebless.py --check` and the reference match: a new blueprint may move
  the hash while the game stays the same (12b-1, 12b-2) → one re-baseline commit with that reason (ROADMAP2 rule
  8.2), the section 8 battle run with `--write-replay` plays back in sync (`Rts.Bench -- replay FILE`), `check.py
  merge` green.
- Risks: the balance tests' bands for a unit outside FAF (the Exceptions row is the escape, not a loosened band);
  `HullAimed` with a ±20 arc feeling sluggish (Q1); `restrict=not3` and other lobby filters must hide it (test).

### C6 Model-repository follow-ups (S, Python in the other repo, prio 3; needs the owner's OK, Q4)
- Goal: the model library describes what the game now writes in the manifest by hand.
- Must-haves (each a small change in `/run/media/marco/RTSe3D/modelli3dRTS`, with its tests and its `APPRENDIMENTI`
  note): a `squadra` (team) material slot; `punto` anchor records in the sheet (muzzles, exhausts, lights); recoil,
  thruster and antenna joints in `carro_hover`; a `gioco` export quality and an output-folder option in
  `strumenti/esporta.py`; the 2× fps defect of the Blender glb; a `formato 1` line in the sheet. Then a re-import and
  the manifest shrunk to what is still game-only.
- Depends on: C5. Checks: the model repo's own suite (pytest, basedpyright strict, ruff), the game's C1-C4 tests on
  the re-imported asset.
- Risks: another codebase with its own rules (Italian docs, its `metodo.md`); a re-import adds 28 MB to git history.

### C7 (suspended, section 0a) Performance (S, ~700 lines, prio 2)
- Goal: a battle of 30 Nitrous at 60 FPS on the default preset (render scale 0.75, Radeon 780M).
- Must-haves: per-node distance LOD (the proxy beyond ~110 u, posed parts only near, like V5); bolts and springs
  dropped or baked into a lighter node beyond ~40 u (52 % + 11 % of the vertices); merged static chunks; the `bozza`
  asset measured (size, vertices, look in the studio) and adopted if it looks the same at game zoom (Q6); optional AO
  bake cached to disk.
- Depends on: C5. Checks: `--perf-log` GPU stages at 1920×1080 before / after with 1 / 10 / 30 / 100 units, the
  shot list for the new scene, A5 client perf line recorded.
- Risks: LOD popping on the barrels; the AO bake time.

### C8 (replaced by G1-G5, section 0a) A second CAD model end to end (S, ~400 lines, prio 3)
- Goal: prove the contract is generic: `torretta_remota` as a UEF point defence (or another of section 1a's outputs
  the owner picks), with no code change outside data and, at most, a new driver kind.
- Must-haves: import, manifest, a structure blueprint (no AI role), drivers (yaw / pitch / recoil), hitboxes.
- Depends on: C5. Checks: its studio sheet, a sandbox fight, the C1-C4 tests on the second asset.

### G6 Aim before fire (M, ~900 lines, prio 1; done 2026-12-28)
- **Asked by the owner** (2026-12-28), trying the hover tank with the enemy behind it. Verbatim: "quello che si vuole è che l'unità non gli partano
  i colpi a caso da qualsiasi parte : deve avere il vincolo di come il colpo deve partire : le canne devono essere allineate col nemico etc e poi
  l'unità pima di far partire il colpo deve muoversi fino a soddisfare quella condizione; muoversi vuole dire muovere le proprie articolazioni: ad
  esempio per il carro muovere quella dall'alto al basso, e la testa rotante; muovere se stessa in base al metodo di propulsione tipo girarsi su se
  stessa usando le ruote".
- Goal, for any model: (1) **the condition**: a weapon fires only when its barrel, as drawn, points at the aim point in yaw and in elevation, within the
  tolerance, and the shot starts at that barrel's mouth; (2) **the motion that satisfies it**: first the joints between barrel and hull, inside
  their limits and at their speed; for what they do not reach, the hull turns by its propulsion; (3) while it cannot be satisfied, no shot.
- **Cause, read in the code on 2026-12-28, not yet reproduced** (step 1 does that): `CadTestUnits.Make` gives a model with drivers weapons that
  turn all round (`YawMin` / `YawMax` ±180, `HullAimed` false), whatever its joints allow. The tank's turret stops at ±20°, so the simulation aims
  behind and fires while the drawn turret looks ahead; `CadMuzzles.Find` then refuses the drawn tip and the shot starts at the simulation's muzzle,
  the barrel's offset turned by 180°: behind the tank. The rule for the tank was written (5.6 and Q1: ±20° + `HullAimed`) but belonged
  to C5, cancelled, and G1's test unit never got it.
- Design:
  1. **Limits from the model.** Per weapon, from its marker up to the hull through the drivers: the yaw arc, the elevation arc and which joints carry
     it. The joint limits of the sheet are the only source, no number by hand. An arc that is not all round = `HullAimed`. No yaw joint = the hull aims.
  2. **The simulation decides, the client only draws** (hard rules 1 and 3): the simulation never asks the drawn pose; it gets the same limits and
     speeds as blueprint data, so both reach the same angle. Yaw exists (`Combat/WeaponArcs.cs`: `Slew`, `SteerHull`). Elevation does not:
     `WeaponSystem` sets `TurretPitch` at once and never checks it. New optional weapon fields: elevation limits and speed; the
     shot waits for the elevation too. A target too high or too low for the arc is not fired at.
  3. **Weapons that ride another one's mount.** The launcher (w1) has no yaw of its own and sits on the turret w0 turns: it fires where the
     turret points, so only when w0's mount is on w1's target. New optional field "rides weapon N". A launcher that fires upwards (guided
     missiles) needs the bearing, not the elevation.
  4. **Several barrels on separate mounts for one weapon** (w2, three remote guns): the barrel whose turn it is must be aligned, or the turn waits.
     An idle remote scans, so at a new target it starts from another angle than the simulation's: either the simulation's angle covers that way
     too, or the shot waits the longest way; the drawing never fires from a barrel still on its way.
  5. **The hull turns by its propulsion.** The simulation turns it at `TurnRate`; the drawing shows how: jets (hover), tracks one against the other and
     wheels (G4), steps on the spot (G3). G6 gives the turn as a neutral signal, G3 and G4 answer it. With a move order the path decides
     the heading, as today: a weapon out of its arc is silent until the unit stops or the path brings the enemy into it.
- **What must not change**: every field is optional and its absence is today's behaviour to the bit (the reference values do not move, no
  `rebless`). No unit of `data/blueprints/units` gets them in this module: whether normal units should wait for the elevation too is a
  question for the owner afterwards. No blueprint, no balance (section 0a holds).
- Files: `Rendering/Cad/CadTestUnits.cs`, `CadMuzzles.cs`, `CadDrivers.cs`; additive in the simulation: `Data/UnitBlueprint*.cs`,
  `Combat/CombatCatalog.cs`, `WeaponArcs.cs`, `WeaponSystem.cs`, `TargetingSystem.cs`. Docs: combat.md "Turret arcs and hull aim", rendering.md "CAD models".
- Steps: (1) reproduce: a red test with the tank's test unit and an enemy at 180°, and pictures on Vulkan; (2) limits from the model, yaw and
  hull; (3) elevation; (4) mounts that carry others, separate barrels; (5) the stage's fight shows it, docs, suites.
- Checks: in a small `SimWorld`, enemy at 0, 45, 90, 180° and higher / lower: at **every** shot the drawn barrel is within the tolerance of the aim point
  and the shot starts at its mouth (0 exceptions, 0 falls back to the simulation's muzzle), and the first shot does come; the same rule on all the library's models that
  have weapons; enemy straight above the elevation limit: no shot; under a move order with the enemy behind: no shot from the turret; same result with 1
  and N threads; save and load half way through a turn. `--stage` starts its fight with the target behind. All pictures on **Vulkan** (owner, 2026-12-28).
- Depends on G1 and G2 (merged). Needs neither G3 nor G4: the hover tank is complete without them; legs, tracks and wheels turn the hull from the first day and
  look right when G3 / G4 are in. Place in the order: the orchestrator's, not at the same time as another module that edits `CadDrivers.cs`.
- Open, for the owner (the default stands unless they say otherwise): **Q7** a vehicle with steered wheels cannot turn on the spot in reality. Default: it turns
  on the spot like the others; the alternative is a manoeuvre back and forth, which is new movement code in the simulation.
- Risks: the hull has one heading and several weapons may ask for different ones: the first hull-aimed weapon with a target wins, as today, the others
  wait; a tolerance so tight that a unit on a slope never fires (the simulation's hull is level, the drawn one tilts): measured in step 1.

### S1-S4, L1 Simplification (section 0b)
S1 shell tool, S2 game skeleton, S3 LODs and budgets (replaces C7), S4 checks; L1 = the library's part, only after the owner's yes. Entries and
acceptance: [track-C-simplify.md](track-C-simplify.md) section 5.

### T1-T5 Textures (section 0c)
T1 UV, T2 geometry maps, T3 paint and package, T4 drawing, T5 all models and checks: [track-C-textures.md](track-C-textures.md) section 4.

## 8. Track acceptance
- `dotnet run --project src/Rts.Client -- --sandbox --exec "spawn uef_t3_nitrous 3 me at 140,56; spawn uef_t1_tank
  6 enemy at 165,56" --screenshot screenshots/cad/battle.png --frames 400 --size 1920x1080 --camera 150,56,40`: the
  tanks hover, turret, barrels and remotes track, barrels recoil, missiles fly, shots leave the tips, the enemies die.
- The studio sheet and `--studio-clip dimostrazione@2,4,6` beside the video frames 24 / 48 / 72.
- The T3 land factory lists the Nitrous in a skirmish; a replay of the battle (`--write-replay`) plays back in sync
  (`Rts.Bench -- replay FILE`); the animation is client-only, so lockstep play adds no risk beyond the replay.
- `check.py merge` green, `arch.py check`, `rebless.py --check` (or the re-baseline commit), the balance tests.
- The owner looks at the contact sheet `screenshots/cad/track_c_sheet.png`.

## 9. Risks
| Risk | Effect | Answer |
|---|---|---|
| 28 MB binary in git, more per re-import | a heavier clone and release package | Q6; C7's `bozza`; re-import only on purpose |
| Load and GPU memory (694k vertices, ~25 chunks) | a hitch at session start, ~20 MB GPU | preload; numbers printed; C7 |
| The turret's ±20° traverse | the hull must turn to aim | HullAimed like the Riptide (Q1) |
| Team colour without a slot | the wrong pieces in team colour | manifest globs tuned on screenshots; C6 adds the slot |
| Drawn muzzles vs sim muzzles | shots seem to bend | the existing offset fade; optional `Muzzles` in C5 |
| The decimal comma of the Italian locale | wrong numbers | InvariantCulture everywhere; a test under it-IT |
| Paths that assume Body + Turret (death, hologram, status, cargo, studio) | missing or wrong drawings | the proxy is a normal Body + Turret model |
| Balance tests for a unit outside FAF | a red gate | the "Exceptions" row, provisional numbers |
| Merge conflicts in `UnitRenderer.cs` / `UnitModels.cs` | lost edits | one-line hooks; the track runs one module at a time |
| The model repo changes under us | a stale copy | `source.txt` hashes, `import_cad.py --check` |

## 10. Questions for the owner (the default stands unless the owner says otherwise)
- **Q1** The turret traverses only ±20° as modelled. Default: keep it; the weapon is `HullAimed`, so the hull turns
  toward the target (like the Riptide's ±10°). Alternative: widen the joint in the model (C6) or in the manifest.
- **Q2** The unit: `uef_t3_nitrous` "Nitrous", UEF T3, built by the T3 land factory, not used by the AI. Default: yes.
- **Q3** The look: the UEF palette + team colour (default), or the CAD colours of the owner's renders.
- **Q4** May agents edit the model repository (C6)? Default: no in this track; the manifest works around it and the
  defects are only reported.
- **Q5** Scale 0.22 u per metre: 2.7 u long (the Percival is 2.0, the Riptide 1.7). Default: yes.
- **Q6** The 28 MB `fine` glb goes into git as is. Default: yes; C7 measures a `bozza` export and switches to it if
  it looks the same at game zoom.

## 11. Changes to this plan
- 2026-12-16: written (owner session, sessions 3887e3bf + b20be8ca).
- 2026-12-16, the owner ("continua sulla traccia c", session 1e1b7794): no answer changed a default of section 10,
  so Q1-Q6 stand as written; the plan was committed and merged, and C1 started.
- 2026-12-16, C1 done (session 1e1b7794): the reader, the import tool, `data/models/cad/carro_hover/`, 122 tests;
  rendering.md "CAD models". `CadAsset.Load` (the three files read and checked) sits in `CadManifest.cs` for now.
- 2026-12-16, the owner ("posso già vedere il modello in gioco ? i modelli così fatti me li metti un una sesione
  dedicata del sandbox"): not yet (C1 only reads; C2 draws); the CAD models get their own sandbox tab, a must-have of
  C2 (with clips from C3 and the Nitrous from C5).
- 2026-12-16, session 7874549c: C2 started in the owner's session (about 900 uncommitted lines in the worktree
  `owner/cad-c2`: `CadAsset`, `CadMesh`, `CadProxy`, `UnitModels.Cad.cs`, `UnitRenderer.Cad.cs`,
  `MeshBuilder.Indexed.cs`; the manifest key `standIn`), then stopped by the owner: the track runs with an
  orchestrator and sub-agents only (section 0, "Who writes the code"); the C2 agent continues from those files.
- 2026-12-16, C2 done (agents trackC-C2-1 + trackC-C2-2 from the WIP above): as section 7 "C2" asked, with three
  changes. (1) The proxy keeps the finest grid cell whose total stays ≤ 65,535 vertices, not "the coarsest cell
  that keeps the bbox within 1 %": clustered positions snap to their group's bounding planes, so the bbox is kept at
  any cell and the 1 % rule would pick the coarsest cell of all (63,676 vertices today). (2) The team globs are the
  sponsons only (`*/sponsone`: 22.2 % of the visible surface; with the bustle 29.9 %, over the 15-25 % band). (3)
  `CadAsset` moved to `CadAsset.cs` with the pose tree. Not a frame bug: sandbox spawns face the map centre and a
  group spawned on it faces +X (test `TheModelFacesPlusZLikeEveryUnitModel`). Performance printed, not gated
  (rule 8.3): 739k triangles a unit, 1 / 10 / 50 units at 1920×1080 = 183 / 84 / 27 fps (50 procedural Nitrous
  199 fps): C7's work.
- 2026-12-22, C3 done (agents trackC-C3-1 + trackC-C3-2): as section 7 "C3" asked, with these changes. Design errors
  of this plan, corrected in their lines: (1) 5.10 point 1 compared the centre of the posed bounding box; a rotated solid's
  box is not the rotated box, so the golden points are reference points moved by the piece's rigid motion. (2) 3.4's
  `tips` rule (one band of 1 cm for the whole piece) found only the 2 lowest of the launcher's 6 missiles, because the pod
  is tilted 8° at rest; the band is measured per connected solid. Tolerance of the points 0.005 mm, not 0.001 (largest
  error 0.0007 mm). Added: `CadMarkers.cs`; the animator's requests per unit and per model; clip controls in the
  sandbox (asked by the owner on 2026-12-16); `--studio-clip NAME@FROM-TO:FPS` for a frame sequence; a warning for
  joints and clips a model lacks. For C4: L1 / L2 go at the marked line of `CadAnimator.Animate`; `CadMarkers.OfWeapon` gives the
  points and `CadPose.Point` moves them; a request made in a pause shows after it (time = the render tick).
- 2026-12-22, C4 done (parts a and b, several agents): as section 7 "C4" asked, without the optional headlights; the tank has no
  `onBuilt` clip. Design errors of this plan, corrected in their lines: (1) 5.5 pitch by projection flips while the mount is more
  than 90° off: the elevation is used. (2) 5.6 `fixed:20` while engaged could not be written in the grammar: `weapon:N:raise:V`. (3) 5.4
  a scan limited to 40°/s is slower than the peak of `scan:9:70`: the rate holds only until the joint has caught up. (4) 3.4 the remotes'
  recoil axis: the guns are modelled 6° up, `-1 0 0` slides them 15.7 mm off their line; the sway joints lacked the pieces `colletto` and
  `giunti`. (5) 5.4 / 5.7 one driver cannot serve two sway joints: one each. (6) 5.7 `ShotTick` marks only the first shot of a salvo (and may
  be a tick early): recoil follows the effects' turn. Tuned on screenshots: main barrels 480 → 650 mm. Chosen: the flash sits
  at the drawn tip, recoil included; a barrel hit while returning goes back from where it is; the hatch is shut after a seek. Added:
  `--live TICKS`. Seen: from play distance (45 u) the flashes read, recoil and dust do not. Open, in the sim, not changed: with
  `RackReload` > 0 `ShotTick` lies in the future (one late extra recoil; no CAD model has such a weapon).
- 2026-12-22, the owner corrects the goal (session 91850b5c): a general, automatic method and protocols for the motion of any
  model, not a playable unit. C5 cancelled, C7 suspended, C8 replaced; new section 0a with the state of the library and the
  proposed modules G1-G5. Accepted the same day, with test values (health, damage, ...) on the stage so that a simulation can be watched.
- 2026-12-22, G1 part a built (signals, default manifest, belts as data, the stage). `--stage all`: the ten models (15 k to 8.9 M triangles,
  0.6 to 68 m) in 10 s and 1.8 GB, one at a time; load + chunks + upload 2.6 s for the heaviest, a picture of 960x720 2-25 ms. What they show, by
  kind of motion: (aim, recoil, arms, torso, head) without a manifest a joint moves only in the parade, one group after the other: which
  is the turret and which the barrel is G2's; (spin) the minigun's barrels turn as a plain joint, not with the shots: G2 + G4; (legs, spine)
  a foot holds nothing: when a knee stretches the leg hangs in the air over its shadow, and "all joints together" lifts and curls the
  centipede: G3; (tracks, wheels) a belt's pads stand still on it, nothing ties them to the ground speed: G4. A clip plays where it was made: no model moves over the
  ground by it, so sliding feet cannot be judged before G3.
- 2026-12-22, G1 part a and the simplification plan merged (fdd69e3, ac3724e). Simplification (section 0b): S1 shell per joint, S2 game bones, S3 LODs
  (replaces C7), S4 checks in RTS; L1 declarations in modelli3dRTS, only after the owner's yes. The owner said yes to two agents at once, one for G1
  part b and one for S1 (they touch different files): an exception to section 0 "each merged before the next starts".
- 2026-12-22, S1 built: the shell tool, the marker form `at:` (3.4), a second library (`meshoptimizer`) because `manifold3d` simplifies curved parts badly;
  numbers and what differed from the plan: track-C-simplify.md section 1b. The shipped tank is still the original: whether the light one takes its place is the owner's decision.
- 2026-12-22, G1 part b: the test unit that fights (`--cad-test`, `test.json`, the CAD tab). Found on the way, for every model: a drawing's origin
  may be anywhere, so the game now lifts what would stand in the ground. Left to later modules: legs, tracks and turrets of a model
  without `model.json` stand still while it moves and shoots (roles: G2), and the hull has to aim for them.
- 2026-12-22, G1 part b merged (b64ba47). Next in G1: the stage's last step, a small real `SimWorld` with the model's test unit.
- 2026-12-22, G1 part b, last step done, so G1 is complete: `--stage NAME` ends with a simulation (rendering.md "CAD models"): the test unit drives, shoots
  at a cube, is shot at, with health and damage written on the picture. All ten models of the library strike and are struck. Its cost, once per
  model: 0.1-0.6 s (Debug). `--stage all` has no simulation and is unchanged: same sheet to the byte, 10.7 → 10.9 s, 1.61 → 1.59 GB. Design
  error of its brief, corrected: shots were to start at the sim's muzzle "as in the game"; the game draws them from the drawn barrel. Found on the way:
  the stage darkened a model at any loss of health, the game only below half of it; the stage now has the game's rule. Left to later modules: without
  `model.json` nothing but the hull aims and no leg, wheel or track moves while the model drives (G2-G4).
- 2026-12-27, G1 merged whole (2d0455ae), after the repairs of its review (Q1, Q2, Q9) and the port of its step 5 to Vulkan. No second full review
  (owner, the same day).
- 2026-12-27, S1 merged (921e36ef). The shipped tank is still the original (question S-Q2 stays open).
- 2026-12-27, G2 merged (00be9c47): `CadRecognize` (`CadRecognize.cs`, `CadRecognize.Rules.cs`), headless `--cad-recognize` CLI and `CadRecognizeTests`. Checks against the hand-written `carro_hover/model.json` answer key (20/20 drivers exact, 9/9 virtual joints, 4/4 marker weapons, 1/1 effects, 1/1 team) and classifies all 611 joints of the 10 `cadlab/` models with 0 `Unknown` joints (all drafts validated by `CadManifest.Parse` + `Check`). Legs and spine are tagged for G3; wheels, belts, steering, suspension, torso/head/arms and fire-gated barrel spin for G4. Gate: 15 pass, 0 fail (at 9fadd7ad).
- 2026-12-28, G6 added (owner: "aggiungi il modulo da programmare"): a shot waits until the barrel points at the enemy, joints first, then the hull. To do.
- 2026-12-28, G6 done (branch `owner/cad-g6`): yaw and elevation arcs from the joint limits, the hull aims for the rest, weapons that ride
  another's mount (`RidesWeapon`), a wait for barrels with their own scan (`AimDelay`), and the stage's fight starts with the target behind.
  All new weapon fields are optional and only the CAD test units set them; no blueprint or reference value changed. Not done: whether normal
  units should wait for the elevation too is a question for the owner.
- 2026-12-28, S2 merged (39410a94): the skeleton keeps a bone only where there is geometry whose motion is seen, one channel a belt (launcher: 12 channels, 132/132 wheels), `--cad-skeleton`. On the ten library models it removes NO bone: fewer bones far away is S3's job. The skeleton costs at most about 0.5 s at load (launcher). Limits: a flanged wheel; roundness tolerance 0.5 mm in CAD units; `CadChannels.Of` is not cached (G4). Reviewed, gate 15 pass, 0 fail (at 9c0e3aa6).
- 2026-12-28, G3 merged (fe6d7668): distance-driven gait with feet fixed on the ground, leg IK, bending spine, walker pacing on the stage and for test units. Limits: stop of bodies with a spine slides 1.25 %, 2.2 % on 30 % slopes, a biped without coxa slides in turns, long bodies turn very slowly (accepted by the owner), first-use hitch 0.2-0.6 s (Debug), in the real game only test units are paced (`WalkSpeedShare`). Feet on real slopes not yet seen on screen. Reviewed, gate 15 pass, 0 fail (at 6c290c6c).
- 2026-12-29, G5 (branch `owner/cad-g5`): the method is [CAD_MOTION.md](../CAD_MOTION.md); `--cad-check` (`CadCheck.cs`, `CadCheck.Pivots.cs`,
  `CadCheckTests`) runs limits, jumps, planted feet and pivots on any model folder, headless. No one-command pipeline (offered to the owner, not answered).
- 2026-12-29, the owner asks for the port of textured models: modules T1-T5 added (section 0c, [track-C-textures.md](track-C-textures.md)). Plan only.
