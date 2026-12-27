# Roadmap 2 — track V: rendering, art direction and visual effects ("bellezza")
> Part of [Roadmap 2](../ROADMAP2.md), the map of the plan: goal, the order of the modules in waves 13-22, who owns
> the points where two tracks meet, the decisions and the owner's questions. This file is the audit of the track and
> the specification of its modules: briefs are written from it. Where the two disagree on order or ownership,
> ROADMAP2 holds. Lines marked **Plan:** were added when the plan was assembled (2026-11-16).

Audit of main on 2026-11-16 by agent rm2-vis-3a8d-v1. Read-only; 12 screenshots looked at (merge12b1-fa, merge_9b2_canyon,
merge_8b3, merge-8b1-props, merge-9b1-naval, merge-5l-cybran, main_strategic, merge_m_8p, 8a_merge_naval,
merge_g_experimental, demo_far, int_battle).

## 1. Where the project is (evidence)
- **Pipeline**: forward, straight into the 4x-MSAA LDR backbuffer (`GameApp.cs:283` `Msaa4xHint`). No render target
  anywhere in the client (grep `LoadRenderTexture`: none), so no HDR, tone mapping, bloom, colour grading, SSAO,
  soft particles, refraction or render scale. Frame order in `GameSession.cs:258-314` (terrain, units, props,
  overlays, water, submerged, status, effects, shields, icons, 2D).
- **Shaders**: GLSL 330 strings, `Shaders.cs` (613 lines: unit lit/holo/depth, terrain, water, sky, particles, icons)
  plus private ones in ShieldRenderer, FogRenderer, PropRenderer(.Nature), UnitRenderer.Submerged/.Status. Lighting =
  one sun, Blinn-Phong (exp 48, ×0.28), hemispheric sky/ground ambient, rim, distance haze, fog of war. No UBOs.
- **Unit models** (`MeshBuilder`, ~6,500 lines of `UnitModels*.cs`, 173 blueprints): flat-shaded convex primitives
  (Loft, Box, BevelBox, Cylinder, Sphere, Slab), vertex colour only, alpha = material tag (Metal/Team/Glow). No UVs,
  textures, normal or specular maps, no AO. T1 tank 296 triangles (LOD 82, `MeshLod` vertex clustering, 9b-2).
- **Animation**: `UnitModel` = Body + one Turret mesh (all pivots share one yaw, or `TurretMode.Spin`). Land units tilt
  to the slope, aircraft bank from turn rate, ships bob (`UnitRenderer.cs:13`). No part hierarchy, barrel pitch,
  recoil, treads, walking legs (only the Salem, `UnitRenderer.WalkingShip.cs`), factory arms (code: grep gait/stride/tread).
- **Instancing**: `InstancedMesh` (mat4 + vec4: team rgb + death fade/char), one draw per blueprint mesh;
  `ParticleInstances` (CPU `ParticleSystem`, 60k cap, 8 procedural shapes in one fragment shader, 3 blend lists).
- **Terrain**: 64×64-cell chunk meshes with LOD (5m); per-pixel procedural material: 8 biome colours mixed by height,
  slope and value noise (2× 4-octave fbm + 4 vnoise ≈ 12 vnoise per pixel), cavity AO + baked self-shadow in vertex
  colours (9b-2). No textures, no detail normals, 1 height sample per world unit, so cliffs show stretched stripes
  and plains read as blurry noise (merge_9b2_canyon, merge_8b3 desert = flat orange).
- **Water**: one translucent plane, value-noise normals, Fresnel reflection of the sky gradient only, depth tint from
  an R32F heightmap, shore foam bands, lava variant (8b-3); ship wakes (`EffectsRenderer.Naval.cs`). Sky = gradient.
- **Shadows**: one 2048² ortho map fitted to the visible ground (radius ≤ 260 u, quantized), 5-tap PCF; terrain
  self-shadows baked per vertex; the sun is fixed (`--sun-elevation` for tests). Trees and wrecks cast no shadow and
  props ignore terrain shadows (code: no shadow pass in PropRenderer, no `terrainShadow` in its shaders).
- **Effects**: projectile quads by `ProjectileVisual` (missile 28, laser 21, torpedo 14, flak 8, ...), particle
  recipes for muzzle / impact / explosion / death / build / reclaim, NukeFx (523 lines: flash, rings, shaded
  mushroom puffs, draped scorch), shields (fresnel + hex lattice + hit ripples), 9b death sequences, ACU warp-in,
  burnt wrecks with embers. Scorch decals = flat particles 0.07 above ground, 35 s life (`Particles.cs:156`).
- **Not drawn at all**: beam weapons (sim `WeaponKind.Beam` hits instantly, `WeaponSystem.cs:353`; the Monkeylord's
  heavy microwave laser shows only a muzzle flash + an impact: `EffectEvent` has one `Pos`), build beams / nano
  spray (construction = rising hologram only), tread marks, craters, damage smoke/fire, dynamic lights (code).
- **Strategic zoom**: SDF icon atlas, icons fade in 140→190 u, meshes dither out and stop at 260 u (`IconRenderer`).
- **Camera** (`RtsCamera.cs`, 166 lines): pan, zoom to cursor, yaw rotate; pitch is a function of zoom
  (0.70→1.40 rad); no free tilt, no unit tracking, no cinematic camera (code).
- **Cost** (DEV_GUIDE "Reference numbers", 780M, **960×540**, 4.8k tanks, 1024 map): GPU 3.5 ms (cam 110), 4.3 ms
  (cam 200), 3.1 ms (cam 700, terrain 2.1 ms); CPU 4.2 ms Release. A per-pixel R32F fetch in the terrain shader cost
  +0.55 ms at a full-map view (DEV_GUIDE l.182). **No 1080p measurement exists**: at 4x the pixels the pixel-bound
  stages (terrain, water) may already eat most of a 16.6 ms frame.

**Honest verdict.** The game reads as a clean, well-lit low-poly toy: readable, coherent, smooth at 60 FPS, nuke and
shields good, water decent. Against SupCom FA at max settings the distance is large and in this order: (1) units: grey
flat boxes vs. 1-5k-triangle meshes with albedo/normal/specular/team maps and moving parts; (2) terrain: noise colour
vs. textured strata, normal maps and decals; (3) image: no bloom/HDR, so explosions and glows are flat blobs; (4)
missing effects that a SupCom player expects (beams, build beams, scars). Most distance per unit of work: the HDR +
bloom pipeline (one module, every frame gains), generated unit material textures (texture-space detail without
re-authoring 173 models), terrain strata textures, then animation.

## 2. Gaps against Supreme Commander / Forged Alliance
| # | Gap | Source | What exists now (evidence) | Module | Prio |
|---|---|---|---|---|---|
| 1 | Bloom on emissive / explosions, HDR lighting | FA (bloom setting) | none; LDR backbuffer (code) | V1 | 1 |
| 2 | Unit surface detail: albedo + normal + specular + team-colour maps | SC1 | vertex colour per face (code) | V3 | 1 |
| 3 | Unit mesh detail (bevels, greebles, 1-5k tris) | SC1 | convex primitives, tank 296 tris (code) | none in the waves: the model library, then track C (ROADMAP2 section 5a) | - |
| 4 | Moving parts: legs, barrel pitch + recoil, treads, rotors, factory arms, mex pistons | SC1 | Body + one turret yaw; Salem legs only (code) | V5 | 1 |
| 5 | Beam weapons drawn (Monkeylord laser, Cybran pulse/beam weapons) | SC1 | only flash + impact; no event with both ends (code) | V6 | 1 |
| 6 | UEF build beams, Cybran nano-spray, reclaim / capture streams | SC1 | hologram + spawn particles (code) | V6 | 1 |
| 7 | Terrain strata textures with normal maps blended by masks | SC1 | 8 colours mixed by noise (code) | V2 | 1 |
| 8 | Terrain decals: scorch, craters, tread marks that stay | SC1 | scorch particle 35 s, flat (code) | V8 | 2 |
| 9 | Water reflecting units and shores, refraction, shore waves | SC1 | sky-gradient reflection only (code) | V9 | 2 |
| 10 | Textured emitters: lit smoke, sparks, debris, missile trails, contrails | SC1 | procedural shapes, unlit; trails on projectiles (code); aircraft contrails (verify) | V7 | 2 |
| 11 | Damage states (smoke / fire on damaged units) | SC1 (verify) | none: no HealthFrac use in renderers (code) | V7 | 2 |
| 12 | Camera: tilt independent of zoom, follow unit | SC1 / FAF | pitch tied to zoom, no follow (code) | V11 | 2 |
| 13 | Sky with clouds and a sun; cloud shadows | SC1 skyboxes | gradient (code) | V9 | 3 |
| 14 | Terrain shapes with erosion-like detail (hand-made maps) | SC1 maps | noise + plateaus, no erosion (code: `MapConnectivity.Erode` is a mask erode) | V12 | 2 |
| 15 | Shadow quality at close zoom, trees / wrecks casting shadows | SC1 | one 2048² map, props cast none (code) | V10 | 3 |
| 16 | Wreckage, nuke, shield ripples, strategic icons, fog look | SC1 | present (code) | none | - |
| 17 | Land-unit dust, hover spray, structure idle animation (radar spin exists) | SC1 | radar `TurretMode.Spin` only (code) | V5 / V7 | 3 |

## 3. Where we can do better than Supreme Commander
Judgement of the candidates (keep / change / reject) and our own:
- **PBR with image-based ambient: keep, "lite".** SupCom has one Blinn lobe and no environment light, so metal looks
  plastic in shade. GGX + Schlick, roughness/metal from the generated textures, diffuse ambient from SH9 of the
  procedural sky and a 6×32² prefiltered sky cube per biome, computed in C# at load. Cost ≈ the current lobe. V3.
- **Time of day / per-map sun: change.** Per-map and per-biome sun angle and colour (map file field or biome preset,
  e.g. golden hour) = yes. A sun moving during play = reject: terrain shadows are baked (30 ms), readability is a
  feature, and lockstep replays must look the same. V2.
- **Soft cascaded shadows: change.** Only 260 u are ever shadowed; 2 cascades (0-90, 90-260) with stable texel-snapped
  fitting and a rotated 8-tap Poisson PCF, not 4 cascades or PCSS. V10.
- **Water with depth colour, caustics, unit foam, persistent wakes: keep.** True depth from the V1 depth texture
  (units under water too), screen-space refraction from the HDR copy, procedural caustics on the sea bed in the
  terrain shader, a client wake/foam texture (ping-pong FBO) that ships and hover units write and that decays over
  ~20 s. SupCom wakes vanish fast and its shores have no foam that reacts. V9.
- **Battle scars: keep as decals, reject real deformation.** A map-wide scar texture written by GPU stamps (scorch,
  crater rims as normal tilt, glassed nuke ground, tread ribbons) that persists the whole game and fades slowly.
  Real deformation would change sim heights (pathing, LOS, determinism, saves): not worth it; SupCom does neither
  well (decals fade, few tread marks). V8.
- **Volumetric-looking smoke and lit explosions: change.** Lit billboards (sphere normal from the quad uv + noise,
  sun + fire-glow light, soft edges against the depth buffer), not ray marching (fill rate on a 780M). V7.
- **Projectile and explosion lights: keep.** ≤ 256 point lights per frame in a world-XZ light grid texture (RTS view is
  near top-down, so a 2D grid is a cheap forward+ without compute), read by terrain, unit and water shaders. SupCom has
  none: its shots do not light the ground. V7.
- **Unit damage states: keep.** Smoke < 50 % HP, fire + sparks < 25 %, scorched-panel darkening in the unit shader
  (HealthFrac is already in `UnitView`). V7.
- **Smooth LOD to icon: keep what exists, add dithered LOD crossfade** (the 9b-2 switch pops; **Plan:** now R7 of track R)
  and a contact-shadow blob per unit that stays to the icon distance (V10).
- **Cinematic replay camera: keep.** Spline paths and an auto-director that picks the hottest fight from effect
  density (BAR `camera_player_tv` idea) for replays and observers. V11.
- **Our own**: render scale 50-100 % with an edge-adaptive upscale + contrast-adaptive sharpening (FSR1-style,
  re-implemented in GLSL 330), which SupCom never had and an iGPU needs (V1); per-biome colour grading by a generated
  16³ LUT (V1); procedural material textures applied by object-space triplanar projection, so no UV unwrap is needed
  for 173 models (V3).

## 4. Modules
Frame budget for all of track V (780M, **1920×1080**, 5k units, 1024 map, cams 110 / 200 / 700, Release): GPU ≤ 13 ms
(vsync margin). Indicative split: terrain 3.0, units + unit shadows 3.0, water 1.0, particles + lights 1.8, post 1.2,
scars 0.4, UI 0.6. Each module measures before and after with the DEV_GUIDE "Big client scene" at `--size 1920x1080
--novsync --perf-log` (GPU timer stages) and writes the numbers to DEV_GUIDE "Reference numbers". Every new feature
gets a switch in `GraphicsSettings` (static, live) and a place in a Low / Medium / High / Ultra preset (the settings
screen rows are track I's; the switches are ours). Low must stay at today's cost.
**Owner, 2026-11-28** (WORKFLOW "Owner decisions"): model look modules (V5, V13, ...) use one generic rule per
family of shapes, never model-by-model work, with the effort of any other module; what a family rule does not cover
is a follow-up.

### V1 HDR frame pipeline: render targets, tone mapping, bloom, render scale (M, prio 1)
- Goal: every frame is rendered to an HDR target and composed with tone mapping, bloom and grading; glows and fire
  finally look hot; a render-scale setting keeps 60 FPS on the iGPU.
- Must-haves: (1) the 1080p baseline numbers first (no code change); (2) split `Shaders.cs` into per-area shader files
  with a tiny `#include`-style concatenation (stops five modules colliding in one file); (3) scene FBO RGBA16F +
  depth texture, multisampled 4x with a `glBlitFramebuffer` resolve (raw GL entry points the way `GpuTimer.cs` gets
  them) and FXAA fallback; (4) linear-light convention for all world shaders, emissive tags > 1; (5) ACES-fit or AgX
  tone map, exposure per biome; (6) bloom: threshold + 5-mip dual-filter down/up chain at half resolution; (7) generated
  16³ grading LUT per biome; (8) render scale 0.5-1.0 + edge-adaptive upscale and RCAS-style sharpen; (9) UI, cursor,
  `--screenshot` after the composite; menus and the menu backdrop still work; (10) a `PostFx` stage in the profiler.
- Owns: new `Rendering/PostFx*.cs`, `Rendering/Shaders/*.cs`; shared: `GameSession.cs` (Begin/End of the scene
  target), `GameApp.cs` (window flags), `Menus/GraphicsSettings.cs`.
- Depends on: nothing. Research: none (Recoil `engine/rts/Rendering/` for FBO handling only if stuck).
- Checks: screenshots of `--scene strategic:nuke`, `--scene deaths`, `--demo` before/after; GPU post ≤ 1.2 ms at 1080p,
  ≤ 0.5 ms at scale 0.67; a test that every shader compiles headless is impossible (GL), so a client test of the shader
  file assembly (includes resolved, `#version` first).
- Risks: every shader's output range changes (glow ×1.6, additive particles, fog colours) → retune by screenshot;
  NukeFx overlay and the minimap draw paths; no sim, save or hash effect.

### V2 Terrain strata: generated texture arrays, height blending, per-map sun (M, prio 1)
- Goal: ground that looks like SupCom strata: grass, dirt, rock, sand, snow, ash with real texture and relief,
  rock that wraps cliffs without stripes.
- Must-haves: generated at load (C#, deterministic seed per biome, cached on disk under the user dir if slow): 8
  strata × 512² albedo+height and normal+roughness in two `GL_TEXTURE_2D_ARRAY`s with mips (raw GL, as V1); material
  textures from noise + Worley + ridged generators with texel-density rule 64 texels / world unit at camera 10;
  splat weights per vertex from slope / height / curvature / biome rules (vertex attributes are free, DEV_GUIDE l.182)
  plus a map-wide 1025² RGBA8 macro mask for breakup; height-based blend between strata; triplanar only where slope >
  0.5 (cliffs); far LOD: one baked colour texture of the whole map (no per-pixel noise); per-map sun direction and
  colour from biome presets or a map-file field (the bake re-runs per game: it already does).
- Owns: `TerrainRenderer*.cs`, new `Rendering/Materials/TerrainTextures*.cs`; shared: map file reader (only if the sun
  becomes a map-file field: map area, version bump, read old files).
- Depends on: V1 (shader split, linear light). Research: `CDLOD-Strugar` p2-8 only if the LOD seams move; Recoil
  `engine/rts/Map/SMF/` (SMF splat/detail texture shading) for the splat layout.
- Checks: screenshots of each biome (`--biome temperate|desert|tundra|lava|tropical`, canyon + archipelago presets) close
  and far; terrain GPU at 1080p cam 700 ≤ today's measured value (the 12-vnoise ALU goes away), ≤ 3.0 ms at cam 110;
  load-time generation ≤ 400 ms (print it).
- Risks: texture fetch cost on the 780M (fade detail with distance as the current detail noise does); VRAM (≈ 45 MB);
  `BiomeVisualsTests` expectations; no sim effect unless the sun goes into the map file.
- **Plan:** V2 shades from textures (height, normal, strata weights), not from vertex attributes, so that V14
  (wave 18) can replace the terrain geometry for 40 and 81 km maps without touching the strata.

### V3 Unit materials: generated texture atlases, object-space triplanar, PBR-lite, baked AO (M, prio 1)
- Goal: every one of the 173 models gains panel lines, rivets, grime, edge wear, team-colour panels and emissive
  lights from textures, without touching its shape code.
- Must-haves: per faction one generated material array (UEF: plated panels, hazard stripes, rivets; Cybran: angular
  plates, red emissive circuitry, ribbed pipes) with albedo / normal / roughness-metal-AO / team-mask-emissive; the
  vertex material tag selects the layer (extend tags: metal, dark metal, team, glow, glass, tread); object-space
  triplanar mapping scaled by the model's Visual.Size (texel-density rule shared with V2); GGX + Schlick + SH9 sky
  ambient + prefiltered sky cube (generated per biome); baked per-vertex AO at model build (hemisphere rays against
  the model's own triangles, 32 rays, ≤ 2 ms per model, cached with the model); edge darkening on bevel faces; LOD
  meshes and units beyond ~110 u use a 1-fetch path; hologram, cloak, submerged and wreck shaders take the same
  material inputs.
- Owns: `Shaders/Unit*.cs`, `MeshBuilder.cs` (tags + AO), new `Rendering/Materials/UnitMaterials*.cs`,
  `UnitRenderer.cs` binding; `PropRenderer.cs` (wreck shader).
- Depends on: V1. Research: none.
- Checks: `--scene cybran`, `--scene fa`, `--scene units8a`, `--gallery` screenshots close (camera 15-30) and at 110;
  units GPU at 1080p cam 110 ≤ 1.5× today's, cam 200 ≤ 1.2×; model build time printed; `CybranModelTests` and LOD tests
  green.
- Risks: model build time × 173 (AO) → build lazily as LOD is today; a material tag change touches every model file
  only if tags are re-assigned (keep old tag values meaning the same: append).

### V4 Model detail generator and the iconic models — OUT OF THE PLAN (2026-12-22)
- **Plan:** not built, no brief is written from it. The owner's model library makes the shapes, track C the light shell and
  the motion, R7 of track R the levels of detail ([ROADMAP2](../ROADMAP2.md) section 5a). The text below is kept as a record.
- Goal: silhouettes with bevels, greebles, vents and antennae; the 25 most-seen models redone to SupCom-level shape.
- Must-haves: `MeshBuilder` detail passes: auto-bevel of boxes (chamfer ∝ size), panel insets, vent / rivet-strip /
  antenna / hatch greeble library placed by seeded rules on large faces; triangle budget per tier (T1 600-1,200, T2
  1,200-2,500, T3 2,500-4,000, experimental 8,000-16,000, ACU 4,000) with a test; LOD chain of 2 levels (today 1);
  rework list: both ACUs, T1-T3 tanks and bots, engineers, land/air/naval factories, mex, power, Fatboy, Monkeylord,
  Megalith, Soul Ripper, Atlantis, the T1 bomber and fighter of each faction.
- Owns: `MeshBuilder*.cs`, `MeshLod.cs`, the reworked `UnitModels.*.cs` partials (one faction per sub-agent pass).
- Depends on: V3 (materials decide how much geometry is needed), V5 part names for the reworked models.
- Checks: per-model triangle counts in a test; screenshots of the scenes; units GPU at cam 200 within V3's budget
  (the LOD does the work beyond ~106 u).
- Risks: L if all models are reworked: cut by faction (V4 UEF, then a second pass for Cybran) if it grows.

### V5 Part hierarchy and code-driven animation (M, prio 1)
- Goal: Cybran bots and experimentals walk, barrels elevate and recoil, treads roll, rotors spin, factory arms build,
  mex pistons pump.
- Must-haves: `UnitModel` parts (name, parent, pivot, channel: yaw, pitch, recoil slide, spin, leg, tread-scroll), each
  part an instanced mesh; channels driven from snapshot data only; procedural leg gait (generalise the Salem's) with
  ground IK on the terrain height; aircraft pitch on climb and a hover tilt; tread scroll as a shader phase from
  distance travelled (instance data grows to 2 × vec4); factory arms and build lights while `WorkMode` builds.
- Sim/snapshot needs (name them to the sim tracks): `UnitView` per-weapon turret yaw + pitch (sim `WeaponState`
  already has `TurretHeading` per weapon; pitch from the aim solution) and a per-weapon shot counter (recoil and
  muzzle sync; `EffectEvent` carries no unit id today). Snapshot only: no save or hash change.
- Owns: `UnitModels.cs` (`UnitModel`), new `Rendering/UnitRig*.cs`, `UnitRenderer*.cs`, `InstancedMesh.cs`;
  shared: `SimSnapshot.cs`, `SnapshotWriter` (additive fields).
- Depends on: V3 (shared shader + instance layout). Research: BAR gadget `unit_death_animations` (not needed);
  none for gait (the Salem code is the template).
- Checks: pure tests of the rig maths (gait phase, IK, recoil curve) like `WalkingShipRenderTests`; screenshots of
  `--scene cybran:land`, `--scene fa:megalith`; draw calls at 5k units ≤ 3× today; CPU gather ≤ +1 ms at 5k units.
- Risks: CPU cost per part per unit (gather on the main thread) → parts only for units within ~110 u, rigid beyond;
  merge conflicts in `UnitRenderer.cs` with V3 (run after it).
- **Plan:** V5 adds these snapshot fields itself (additive, wave 15) and fixes the part names; U1's `Mount` and
  `Muzzles` (wave 16) use those names.

### V6 Construction, reclaim, capture and beam weapon visuals (M, prio 1)
- Goal: SupCom's builder look: UEF engineers and factories project build beams, Cybran units spray nanite streams,
  reclaim pulls matter in, and beam weapons are drawn from muzzle to target.
- Must-haves: build beams from emitter points (named in V5 parts, fallback: model top) to the build target (front
  `OrderView` or factory build site) with a scanning hit point over the hologram; Cybran nano-stream particles with
  curl noise; UEF factory scaffold / build-bay lights; reclaim stream with matter blobs flying to the engineer; capture
  pulse; beam weapons: an `EffectKind.Beam` (append-only) with muzzle and end point and a duration, drawn as a layered
  HDR ribbon + impact scorch, continuous beams (Monkeylord) refreshed per shot.
- Sim needs: `EffectEvent` gets an end point (`Pos2`) and `EffectKind.Beam` raised by `WeaponSystem` for instant shots
  (combat area; effects are not saved and not hashed, check `StateHash`); the build/assist target of a builder in
  `UnitView` if the front order does not give it (economy area).
- Owns: new `Rendering/EffectsRenderer.Build.cs`, `EffectsRenderer.Beam.cs`; shared: `SimEvents.cs`, `WeaponSystem.cs`
  (one raise line), `EffectsRenderer.cs` (dispatch line), audio hook stays in track I.
- Depends on: V1 (HDR beams), V5 (emitter points; may start with the fallback). Research: none.
- Checks: screenshots of a sandbox scene (engineers building, reclaiming, a Monkeylord firing: `--exec`); a sim test
  that a beam shot raises one Beam event with both ends; particles ≤ 3k for 50 builders.
- Risks: replay/MP: effect events are local cosmetic output, but adding an enum value is append-only; golden hash
  unaffected if effects stay outside the hash (verify).
- **Plan:** V6 adds the sim-side pieces it lists itself (`EffectEvent.Pos2`, `EffectKind.Beam`, the builder's target
  in `UnitView`); U1's `Beam` weapons raise the same event.

### V7 Lit effects, dynamic lights, damage states (M, prio 2)
- Goal: explosions light the ground and nearby units, smoke has volume and catches the sun, damaged units smoke and
  burn, missiles and aircraft leave trails.
- Must-haves: world-XZ light grid (≤ 256 lights per frame, 32×32 cells over the view, float texture + index texture,
  rebuilt on the CPU each frame) read by terrain, unit, water and prop shaders; lights from explosions, muzzle flashes,
  projectiles (laser, missile, plasma), burning wrecks and trees, nuke; lit smoke (normal from uv + noise, sun + glow
  terms), soft particles against the V1 depth texture; ribbon trails for missiles and aircraft contrails above an
  altitude; debris shards as instanced meshes with gravity and a bounce; damage states from `UnitView.HealthFrac`
  (smoke < 50 %, fire + sparks < 25 %, panel char in the unit shader); land-unit dust on dry biomes, hover spray.
- Owns: `Particles.cs`, `ParticleInstances.cs`, `EffectsRenderer*.cs` (not Build/Beam), new `Rendering/Lights*.cs`;
  shared: the shader include files (light function).
- Depends on: V1; V3 (unit shader). Research: Recoil `engine/rts/Sim/Projectiles/ExplosionGenerator`, `game/effects/`
  for recipe structure only.
- Checks: `--fxtest` and `--scene deaths` screenshots; lights stage ≤ 0.5 ms GPU at 1080p with 256 lights; particle
  count cap unchanged; a pure test of the light grid binning.
- Risks: per-pixel light loop cost (cap lights per cell at 8); no sim change.

### V8 Battle scars: persistent terrain decals and tread marks (S, prio 2)
- **Plan:** (2026-12-22) if track R's ground cache got its "go" (decision D3) before this starts, the scars are stamped into it
  instead of a map of their own ([track R](track-R-render-core.md) R12); otherwise as written.
- Goal: a battlefield that remembers the fight: scorch, craters, glassed nuke ground, tread marks, burnt forest.
- Must-haves: map-wide scar texture (RGBA8, 2 texels / unit, capped 2048²; R = burn, G = crater tilt X, B = tilt Z,
  A = wetness/tread) written by GPU stamps into an FBO; stamps from explosions (by size), wreck spawn, nuke, burnt
  trees; tread ribbons from moving land units (client sampling of interpolated positions, every 0.5 u); slow global
  fade (one full-texture pass every 5 s); terrain shader reads it once per pixel only below camera 400, the far colour
  map (V2) gets it baked; replay seek clears it (as `DeathAnimator`); not saved (client state) and rebuilt from wreck
  positions after a load.
- Owns: new `Rendering/ScarMap*.cs`; shared: `TerrainRenderer` shader hook, `GameSession.cs` (one call).
- Depends on: V2. Research: Recoil `engine/rts/Rendering/Env/Decals/`, BAR widget `gfx_decals_gl4` (stamp lifetime,
  atlas layout).
- Checks: screenshot after `--exec "spawn ...; nuke ..."` and a tank column drive; scar stage ≤ 0.4 ms GPU at 1080p.
- Risks: the +0.55 ms fetch lesson (gate by camera distance); none for sim.

### V9 Water and sky (M, prio 2)
- Goal: water that reflects shores and ships, shows the sea bed through shallow water, foams where ships and shores
  meet it; a sky with clouds and a sun.
- Must-haves: refraction from the V1 HDR copy with true depth (depth texture, units under water too); reflection:
  screen-space ray march (16 steps, half res) with fallback to the prefiltered sky cube of V3, planar reflection
  rejected (second scene pass at 5k units); shore waves from a distance-to-shore field baked at load; procedural
  caustics on the sea bed (terrain shader, depth-faded); wake/foam texture (ping-pong FBO) written by ships, hover
  units, torpedo hits, splashes, decaying over ~20 s; sky dome with sun disc, two fbm cloud layers drifting, cloud
  shadows on terrain (one ALU noise or a 256² texture), per-biome sky.
- Owns: water and sky parts of `TerrainRenderer*.cs`, `EffectsRenderer.Naval.cs` (foam writes), new `Rendering/Water*.cs`.
- Depends on: V1; V2 (shares `TerrainRenderer`: run after it or agree on files). Research: Recoil
  `engine/rts/Rendering/Env/` (water kinds: `BumpWater`), none else.
- Checks: `--scene naval`, archipelago preset screenshots; water ≤ 1.0 ms GPU at 1080p full-map archipelago.
- Risks: SSR artefacts at screen edges (fade); lava variant must keep working.

### V10 Shadows, contact shadows (S, prio 3)
- **Plan:** (2026-12-22) the crossfade between levels of detail and the rule "no shadow for the smallest units" left this module: they
  are R7's ([ROADMAP2](../ROADMAP2.md) section 5a). If R4 is merged first, the cascades are extra views of its selection.
- Goal: crisp, stable shadows up close, grounded units at every zoom.
- Must-haves: 2 cascades with stable texel-snapped fit and rotated Poisson PCF; props (trees, rocks, wrecks) in the
  shadow pass and darkened by terrain shadows (first-plan leftover); per-unit contact blob shadow (instanced quad)
  up to icon distance.
- Owns: `ShadowMap.cs`, the shadow pass of `UnitRenderer*.cs`, `PropRenderer*.cs` shadow hooks.
- Depends on: V1 (shader split). Research: Recoil `engine/rts/Rendering/ShadowHandler.cpp`.
- Checks: close screenshots of a forest (`--scene props`) and a tank column at cams 20 / 110 / 200; shadow pass ≤ 1.0 ms.
- Risks: shadow pass cost with trees (thousands of instances: cap by distance).

### V11 Camera: free tilt, follow, cinematic director (S, prio 2)
- Goal: the player can tilt and track a unit; replays and observers get a cinematic camera that films the fight.
- Must-haves: tilt independent of zoom (Ctrl + wheel / Alt + middle drag vertical, clamp 25-89°, the strategic zoom
  still goes top-down as SupCom), follow selected unit (hotkey; ends on pan), cinematic mode: Catmull-Rom spline through
  bookmarks, auto-director scoring screen cells by recent effect events and deaths (BAR `camera_player_tv` idea),
  smooth cuts, letterbox; optional depth-of-field from V1 depth only in cinematic mode.
- Owns: `RtsCamera.cs`, `CameraSettings.cs`, new `Rendering/CinematicCamera*.cs`; shared: `Input/Hotkeys` (track I).
- Depends on: nothing (DoF after V1). Research: BAR widget `camera_player_tv` (INDEX "Spectator camera").
- Checks: pure tests of the spline and the director scoring; `--replay` run with `--cinematic --screenshot`.
- Risks: hotkey conflicts (track I owns the binding list).

### V12 Eroded terrain in the map generator (moved into track E, module E9)
- **Plan:** built as part of E9 (wave 20), after E13 makes saves embed their terrain. The text below stays as its
  specification; V2 (wave 14) works without the flow mask and reads it when E9 delivers it.
- Goal: generated maps with valleys, ridges, talus and river beds instead of noise blobs; better cliffs to texture.
- Must-haves: deterministic hydraulic (droplet, `DetRandom`) + thermal erosion pass in `MapBuilder` after the shape,
  before deposits and checks; strength per preset; ≤ 1.5 s for 1025² (print it); a sediment/flow mask exported to the
  client for V2 strata (river beds, scree) through the map data, not the sim state.
- Owns: `src/Rts.Sim/Map/MapErosion.cs` (new), one call in `MapBuilder.cs`.
- Depends on: nothing; V2 uses its mask if present. Research: none in INDEX (classic droplet erosion; no paper on disk).
- Checks: `mapexport --scan` pass rates per preset not lower; `MapChecks`; golden terrain hash updated on purpose.
- Risks: every generated map changes: `GoldenTerrainHash`/golden state hashes, the map pack regenerated, seeds in docs;
  saves and replays of generated maps keep working only if they store the heights or the generator version (check
  persistence) → bump a generator version and keep the old path.

### V13 Art direction pass and visual regression set (S, prio 2)
- Goal: one coherent look across factions and biomes, judged by a fixed set of screenshots.
- Must-haves: a scripted shot list (10 scenes × close/mid/far, fixed seeds and cameras) run by one command; palettes:
  UEF navy-grey and white panels, Cybran gunmetal and red emissive, team colour on masked panels only; per-biome
  exposure, grading and sun presets tuned with V1-V3; a side-by-side contact sheet image for the orchestrator; numbers
  of each shot (GPU ms) beside it.
- Owns: `tools/` script or a client `--shotlist` option (client area), docs `architecture/rendering.md` "Art direction".
- Depends on: V1, V2, V3 (run last of the first block, again at the end). Research: none.
- Checks: the contact sheet itself; no GPU stage over the section-4 budget.
- Risks: subjective: the owner reviews the sheet (section 6).

### V14 The client at 40 and 81 km: streamed terrain (M, prio 1)
- **Plan:** added when the plan was assembled, from track E's scale table (the row "Client: terrain mesh ..."), and
  widened on 2026-11-16 after the owner's answer ("le mappe anche 80*80 devono essere"): 4096 maps are a full size.
- **Plan:** (2026-12-22) same place; the props of big maps left this module (R9, [ROADMAP2](../ROADMAP2.md) section 5a). Track R has
  two requests for the brief (nodes, one ground-material function): [track R](track-R-render-core.md) section 8. This module is
  written for Vulkan only, after the restart point ([ROADMAP2](../ROADMAP2.md) section 5b).
- Goal: 2048 and 4096 maps are drawn inside the frame budget of this section, with client memory that does not grow
  with the map area and no hitch when the camera crosses the map.
- Must-haves: terrain geometry in the CDLOD way: one grid patch mesh instanced per quadtree node, heights read from
  a height texture in the vertex shader (4097² texels = 32-67 MB), morph between levels, nodes chosen by distance
  and frustum; no CPU mesh per chunk kept (today's stride-1 meshes would be hundreds of MB at 4096). V2's strata
  shading stays as it is, but terrain AO and the self-shadow lit factor still live in the vertex colours (V2 report,
  HISTORY "Wave 14"): carry them into the height-texture path or move them into V2's macro mask, never drop them;
  V2's strata build takes 382 ms of 400 at 1024, so at 2048 / 4096 it must be tiled or cheaper. Terrain shadow bake in tiles, off the frame, with a coarser texel on big maps; fog texture
  and minimap sized by the map (fog updated from E4's dirty rectangles); props drawn as today (cells of 32
  units, every cell tested each frame: 16,384 at 4096), their CPU and GPU cost printed at each size for R9; water, sky,
  strategic zoom, camera limits and far plane for 81 km;
  mouse picking on the height data gives the same result as today. Client memory and GPU stages printed at 1024,
  2048 and 4096. Measured by E1 (2026-11-25, Debug, `--map N --demo`): first frame 5.5 / 19 s and RSS 1.4 /
  4.5 GB at 2048 / 4096 (shadow bake 0.27 / 1.14 s, strata weights 0.8 / 2.5 s); the setup screen's map preview
  takes seconds at these sizes: build it from a coarser height sample.
- Owns: `TerrainRenderer.cs`, `TerrainRenderer.Lod.cs`, `TerrainShadowBake.cs`, `FogRenderer.cs`, `UI/Minimap*.cs`
  (sizes), camera limits.
- Depends on: V2 and V9 (same files: after them, never beside them), E1 (the limits it reports), E4 (fog deltas).
  Research: INDEX "Terrain LOD" (`CDLOD-Strugar` p2-8 LOD function, morph, quadtree selection;
  p9-13 settings, memory, timings).
- Checks: `--map 2048` and `--map 4096 --players 8` screenshots at three zooms, and a camera sweep (frame sequence)
  without seams or popping; GPU stages at 1920×1080 with 5k units inside the budget on both sizes (props
  apart: if they alone break it, the report says so and R9 is the answer); client memory at
  4096 ≤ 1.5 GB (provisional: fixed from E1's table before the start); terrain ready ≤ 5 s after the sim setup; the
  1024 pictures of V13's shot list unchanged.
- Risks: the terrain is under every picture: regressions at 1024; the height fetch in the vertex shader on the
  integrated GPU (measure it first, before the rest).

**Plan:** the waves of the modules are in ROADMAP2 section 6 (V12 inside E9, V14 after V9).

**Order.** V1 first and alone (shader split + target + baseline). Then in parallel V2 ∥ V3 ∥ V11 ∥ V12 (different
files). Then V5 (after V3) ∥ V7 ∥ V9 (after V2) ∥ V13 first pass. Then V6 (after V5) ∥ V8 (after V2) ∥ V10
(V4 is out of the plan). V13 again at the end. Shared-file hot spots: `GameSession.cs` frame order (V1, V7, V8), `TerrainRenderer*.cs`
(V2, V8, V9: never together), `UnitRenderer.cs` + `InstancedMesh.cs` (V3, V5, V10: in that order), shader include files.

## 5. Leftovers of the first plan in this track
| Leftover (source line) | Still open? (evidence) | Module or "drop: why" |
|---|---|---|
| Trees cast no shadows (ROADMAP l.822, HISTORY l.906) | yes: no shadow pass in `PropRenderer*.cs` (code) | V10 |
| Trees, rocks, wrecks not darkened by terrain shadows (HISTORY l.1132) | yes: no `terrainShadow` in prop shaders (code) | V10 |
| The sun is fixed (HISTORY l.1132) | yes, `SetSunElevation` for tests only (code) | V2 (per-map sun) |
| Per-model break-apart, parts flying off (ROADMAP l.517-518, HISTORY l.1082) | yes: no debris from model parts (code) | V7 (shards), after V5 parts: V5 |
| Particle / sound when a wreck settles after a shallow-water sink (ROADMAP l.517) | not checked in code (docs) | V9 (splash + foam) |
| Death sequence for units dying inside transports (ROADMAP l.518) | docs; the cargo is not in the snapshot when it dies | drop: invisible inside the transport; the transport's own death covers it |
| A fallen tree that ignites replays its fall (ROADMAP l.822) | docs; needs a sim `FallTick` | track E (map props, sim field); V7 only draws it |
| LOD meshes built on first far view: small hitch (HISTORY l.1133) | yes (`UnitModel.LodState`, code) | R7 of track R (levels made while loading, off the frame) |
| Commander death blast whites out nearby sequences (HISTORY l.1082) | docs | V1 (tone mapping + exposure fixes the clipping) |
| Terrain shadows / effects by game speed / wreck rendering (ROADMAP l.650) | done (9b-2, 9b-1, PropRenderer) | drop: done, the line is stale |

## 6. Questions for the owner
1. **Look target.** SupCom's "grey military realism" or a cleaner stylised look with the same detail (readable at
   strategic zoom, kinder to procedural art)? Recommendation: realistic materials (PBR-lite, textures) with a slightly
   stylised palette and strong team colours; procedural art reaches "clean realism" far more easily than gritty realism.
2. **Minimum hardware and resolution.** The 60 FPS rule is unmeasured at 1080p. Is the rule "60 FPS at 1080p on High"
   or "60 FPS on the default preset, with render scale allowed"? Recommendation: default preset = 1080p at render
   scale 0.75 + sharpen; High/Ultra may drop below 60 on the 780M with 5k units.
3. **Map changes from erosion (V12).** It changes every generated map and the map pack. Accept that (old saves keep
   their generator version)? Recommendation: yes, in a wave without other map work.
4. **Screenshot review.** Agents judge beauty only by their own screenshots. Will the owner look at one contact sheet
   per wave (V13) and say "keep / redo"? Recommendation: yes; it is the only human check this track needs.

**Plan:** question 1 is decided under the owner's rule (ROADMAP2 section 13, item 8); questions 2, 3 and 4 are the
owner questions 1, 6 and 2 of ROADMAP2 section 14
(answered on 2026-11-16: the defaults stand).

