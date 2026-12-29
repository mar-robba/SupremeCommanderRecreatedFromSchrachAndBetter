# Track C — textures: from the CAD model to a textured game model (modules T1-T5)
> **State: on hold and under discussion (owner, 2026-12-29). No module of T1-T5 is to be started; the plan below may still change.** What the owner wants now: the laboratory makes the
> model (shape, optimisation, textures, motion), by hand too, and the game only shows it from its contract, its data and its images; no
> automatic UV, bake or paint. That is module **TX1**, plan in [track-C-lab-models.md](track-C-lab-models.md) (branch `owner/cad-textured`, written; review and merge to do).
>
> Part of [track C](track-C-cad-models.md) (section 0c there). Written 2026-12-29 as a plan: **nothing is built yet**. Run by track C's orchestrator with its
> rules (section 0 there): tools and protocol, no work by hand on any one model, no playable unit.

**The owner's request (verbatim, 2026-12-29)**: "dobbiamo creare il porting dei modelli con le texture: aggiungi un modulo o alla traccia C che estende il
sistema di generazione automatica dei modelli di gioco con le texture ? se non esiste nel gioco un modulo per generare modelli con texture allora bisogna
pianificare anche la propria creazione". This answers question 9 of ROADMAP2 section 14: yes, textures reach the game.

## 1. What exists and what does not (read 2026-12-29, main ca21d294)
| Piece | State |
|---|---|
| Textures in the library | **There are no image files to bring over.** `meccanica-3d/blender/texture_supcom.py` is a set of recipes (Blender nodes, no UV): per material name a colour, metal, roughness, a tone per piece, worn edges, dirty hollows, streaks, dust. They exist only inside Blender renders; the glb carries material names only. Not to be mistaken: `*_animato.glb` of five models (striker, castoro, fennec, maglio, vespro) hold two images, but they are the ground of the render scene (material `suolo`). |
| `texture_pbr/` (library) | An experiment that did bake maps for two parts (`flangia`, `pistone`: normal, AO, roughness, metal). Its method is a reference; it is not a tool for whole models with joints. |
| UV in the light models | None: no `TEXCOORD_0`, no image in any of the 16 copies in `cadlight/`. |
| The game's reader | `GlbReader` ignores `TEXCOORD_0` and reads no image. |
| The game's own textures | V3's detail atlas (rendering.md "Unit detail textures"): patterns laid automatically on the PROCEDURAL models. CAD models are built `Unskinned`, one plain colour per piece (decision D5). |
| The card | Textures by number, 4,096 places (`GpuDevice.Table.cs`). No block-compressed format in `GpuFormat`. |

So a generator of textured models does not exist, neither in the game nor in the library: T1-T3 create it, T4 draws its result, T5 proves it on all models.

**Measured** (trial script, light models of `cadlight/`, library `xatlas` 0.0.11, one thread, under 0.1 GB; equal solids unwrapped once):

| model | solids, different ones | surface m², different | charts, time | texels a metre at 1024 / 2048 | page used |
|---|---|---|---|---|---|
| carro_hover | 315, 175 | 519, 477 | 3,168, 1.3 s | 31 / 76 | 84 / 87 % |
| striker | 1,265, 169 | 292, 146 | 1,493, 1.1 s | 60 / 134 | 84 / 80 % |
| vespro | 384, 289 | 36, 34 | 3,239, 1.6 s | 108 / 266 | 83 / 82 % |

- Automatic unwrapping works on these three. Sharing equal solids halves the surface of a tracked vehicle (rollers, pads).
- **1024 is enough for the tank**: 31 texels a metre at 0.219 u/m is 141 a map unit, one texel a pixel at about 9 u from the camera (one pixel =
  0.00077 × distance at 1080 lines); normal play is around 45 u. So the page size is chosen from the model's size in the game, not fixed.
- **Not tried**: the bake in Blender (the machine had 2 GB free), an encoder for compressed maps, the other 14 models.

## 2. Decisions
| # | Decision | Why |
|---|---|---|
| TD1 | Maps are **baked per model from the ORIGINAL onto the light one**. | S1 drops small details (striker: 353,588 triangles of bolts, springs, joints): the normal map gives them back without triangles. The cost a pixel is fixed. |
| TD2 | Not V3's automatic patterns on the CAD models. | The library tried photographed panels and dropped them: "le loro fughe tagliavano i pezzi a caso". |
| TD3 | Not the recipes computed in the shader. | Several noises a pixel, and it cannot give back the dropped details. |
| TD4 | **Two steps**: first the geometry maps (slow, Blender), then the paint (fast, plain Python). | A change of colour or wear repaints in seconds without a new bake, and the paint is tested without Blender. |
| TD5 | The recipes are a data file of RTS, started from the library's values. Nothing in RTS imports the library's code; the library is only read. | The rule of [track-C-simplify.md](track-C-simplify.md) section 2. |
| TD6 | A page per level of detail, each half the side of the one before, each baked from the original. | Coarse levels have other triangles: no UV to carry over, no seams that block the simplifier. About one third more memory. |
| TD7 | Three maps a page: colour; slope of the surface (two numbers); occlusion + roughness + metal. Block-compressed, with all smaller sizes. | Computed: about 4 MB a model at 1024, 5.3 with its levels, about 90 MB for 17 models; uncompressed four times that. |
| TD8 | Team paint and lights stay in the corner's material tag, as today; under team paint the colour map holds only light and dark. | Armies change colour without another map; recognition of team pieces is unchanged. |
| TD9 | UV and a skin chosen by pattern never meet in one corner, so the UV goes into the 16 bytes of `SkinVertex` that exist, as 2 × 16-bit whole numbers. | No larger corner. Half floats are too coarse for a page of 1024. |
| TD10 | Everything is optional: no maps, maps of another glb, or the switch off = the plain colours of today, with one warning. | A model without textures is never a broken model. |

## 3. The pipeline
`import` → G2 roles → S1 light + S3 levels → **T1 UV** → **T2 geometry maps** → **T3 paint** → stage / sandbox / game (**T4**).

Written beside the light model, in the same folder: the glb of each level now with `TEXCOORD_0`; `NAME.maps.bin` (all pages, compressed); `texture.txt` (SHA-256 of
the glbs and recipes the maps were made for, sizes, checks, times). The reader takes the UV only if `NAME.maps.bin` belongs to that glb. The large geometry maps and
the PNG previews stay out of git and out of the game's data.

**Kept, always**: positions, triangles, joints, pivots, clips, material names, team pieces, markers. A corner may be split by a seam, never moved.

## 4. Modules
### T1 UV for the light models (RTS, S, ~700 lines, first)
- `tools/models/cad_uv.py`: equal solids share one place on the page (mirrored ones too) → unwrap (`xatlas`) → pack → glb with `TEXCOORD_0`, for every level. New
  library in `requirements.txt`; the game gets no dependency.
- Page side 256 / 512 / 1024 / 2048 from the model's size in the game, by the rule of section 1; surfaces never seen from outside get fewer texels.
- Gap between charts wide enough for the smaller sizes of the page (at least 4 texels at level 1).
- `GlbReader` reads `TEXCOORD_0`; a checkerboard page on the stage to look at the result.
- Accept: all 17 models without a special case; no two different surfaces on one place; positions and triangles unchanged; page used ≥ 70 %; same input = same bytes;
  at most 60 s a model.

### T2 Geometry maps (RTS, M, ~1,200 lines, after T1)
- `tools/models/bake_cad.py` starts Blender without a window (5.3.1 is installed) on original + light model and writes, per page: slope from the original, occlusion,
  distance from the nearest sharp edge, hollows, number of the original piece (for its tone), place on the model.
- **Joint by joint**: a light part sees only the original pieces of its own joint, so no neighbour is printed on it and a turned turret leaves no shadow on the
  hull. Equal parts once. This also bounds the memory (the centipede has 8.9 M triangles).
- The first step is a trial on `carro_hover` and `striker`: time, peak memory, errors. If Blender cannot do it inside the limits, stop and report before building the rest.
- Accept: bolts dropped by S1 are seen again in the light of the stage; no texel without a hit inside a chart, or it is reported; peak memory ≤ 4 GB; two runs differ by
  at most 1 of 255; at most 5 minutes a model on a quiet machine.

### T3 Paint and package (RTS, M, ~1,200 lines, after T2; its tests can start on made-up maps)
- `tools/models/paint_cad.py` + `tools/models/cad_recipes.json`: per material name colour, metal, roughness, tone per piece, light edge, bare metal on edges, streaks,
  dirt in hollows. Values from `texture_supcom.py`. It has none for `corazza_rossa`, `corazza_nera`, `carica_emp` (3 of the 17 models use them): theirs come from
  `blender/materiali.py`. An unknown name takes its family's recipe (the families of `CadManifest`) with a warning, never a stop.
- Scales of wear follow the model's size, noise is laid on the place on the model, so it crosses seams unseen.
- Compression to blocks and `NAME.maps.bin`; the encoder is chosen here by a comparison (quality, licence, same bytes each time), noted in DEV_GUIDE "Tools".
- One command for UV + bake + paint of a model or of a whole folder; `--paint-only` for a new recipe.
- Accept: a recipe change repaints one model in ≤ 20 s without Blender; same input = same bytes; the material shares of the page agree with those of the glb.

### T4 The game draws them (RTS, M, ~1,300 lines, after T1, beside T2 and T3 with the checkerboard)
- `Rts.Gpu`: two block-compressed formats, upload of ready-made smaller sizes, a check at start that the card can do it.
- Loading of `NAME.maps.bin`, one set a model for the whole game; the numbers of its three maps in the model's row.
- Shaders: a third kind of surface beside plain and pattern, near and small path (`units-lit.glsl`, `units-small.glsl`): colour, lean, roughness, metal and occlusion go into
  the same light (`Lit`). The slope is used with screen steps, as the patterns are today, so no tangents. If seams show, tangents go in the free fields of `SkinVertex`.
- The far levels do not read `SkinVertex` today: textured ones must. To be measured first, by the rules of gpu.md.
- All that draws a CAD model shows them: game, stage, sandbox, building, cloak, wreck, hologram; damage soot and team colour lie on top. **Vulkan only** (the stage's
  Vulkan path too), nothing new on OpenGL.
- Switch `--cad-textures on|off` and its place in the presets (Low = off = today's cost).
- Accept: with the switch off the picture is the same to the byte; 50 textured `carro_hover` at 1920×1080 stay ≥ 60 fps (S3 measured 116-150 without textures, Debug build); the pass
  "world" at most 1.3 times the plain one; no jump of colour at a change of level.

### T5 All models, checks, protocol (RTS, S, ~600 lines, last)
- The one command on all 17 models; a check like `--cad-check` for textures: empty texels, seams (colour on the two sides), page used, share of team paint, brightness at play
  distance, memory.
- Contact sheet for the owner: plain | textured | the library's own render, near and at 45 u.
- A chapter "Textures" in [CAD_MOTION.md](../CAD_MOTION.md) or a page beside it: what a modeller declares (material names), what is made, what to do when a check fails.
- Accept: 17 of 17 with no work by hand; a deliberately broken page (moved UV, wrong glb, missing material) is caught each time; the owner says "keep".

## 5. Order and meeting points
```
T1 ─► T2 ─► T3 ─► T5
  └──► T4 ────────┘
```
- T1 starts when the light copies of the 17 models are final (track C is remaking those whose draft changed): maps belong to exactly one glb.
- The session that gives CAD models to units of the game copies from `cadlight/`: after T5 it copies the same folders again, with nothing else to change.
- T2 is heavy: one at a time, `machine.sh work`, never beside a light copy with levels.
- G4 (tracks, paused): pads are parts of their own, so their maps move with them already.

## 6. Risks and questions
| Risk | Answer |
|---|---|
| Hundreds of thin parts waste the page (`centipiede_eroe`: 132,962 of 135,840 triangles are in thin solids) | T1 measures all 17; thin parts share or get fewer texels; 2048 for the giants |
| Bake too slow or too large for this machine (14 GB) | joint by joint; the trial opens T2 |
| Equal parts share occlusion and tone | accepted; dust by height is added by the shader, not painted |
| Repository grows by a few MB a model | same question as Q6 and S-Q2 of the track |
| Dark library colours unreadable from play distance | T-Q1; brightness check in T5 |

Questions for the owner (the default stands unless the owner says otherwise):
- **T-Q1** The colours: those of the library's renders (dark, used military paint), or today's lighter game colours with the wear added? Default: the library's, lightened only
  where a unit cannot be read from play distance; team colour as today.
- **T-Q2** Do the game's own procedural models get baked textures too? Default: no. They have V3's patterns, and library models take their place over time.
