# Sim core: world, determinism, performance

The skeleton of the deterministic simulation: the world and its stores, the worker pool, the deterministic math and
the snapshot the client reads. Threads and the tick pipeline are in the map ([ARCHITECTURE.md](../ARCHITECTURE.md)).

**Contracts of this area**
- The same commands give the same `StateHash` on every machine and with every thread count. Randomness only through
  `DetRandom`, every transcendental through `DMath`, no result that depends on `Dictionary` / `HashSet` order or on
  which thread summed first (CLAUDE.md hard rules 1 and 2).
- Parallel systems (`Par.For` over an `AliveList`) write only the unit they iterate. Effects on other units go
  through a `ChunkedBuffer<T>` merged in chunk order, or happen in a sequential step. Units are spawned and killed
  only in sequential code.
- A unit is referenced across ticks only by `UnitHandle` (index + generation).
- The client never touches `SimWorld` while the runner runs: it reads pooled `SimSnapshot`s and sends `Command`s.
- New per-unit state is a field in a module struct of `World/Components.cs`, set in the system's `InitUnit`, and
  saveable ([persistence.md](persistence.md) "Keeping new state saveable").

Files and top-level types of this area: [index/core.txt](index/core.txt) (generated).

## Data model (`Rts.Sim/World`)
- `UnitStore`: fixed-capacity SoA. The core arrays are `Pos`, `Heading`, `Health`, `Bp`, `Army`, `Flags` and
  `BuildFraction`. Module arrays of structs: `Move`, `Weapons` (unit × `MaxWeapons`), `Orders` (`OrderQueue`),
  `Builder`, `Factory`, `Econ` and (U1) `Deploy` (allocated by `AfterLoad` for a save older than it). `UnitHandle(Index, Generation)` detects recycled slots; use `IsActive(h)`.
- `ProjectileStore`: SoA, free list.
- `World/SimEvents.cs`: the per-tick event lists `SimEvents` (`DamageEvent`, `AreaDamageEvent`: parallel systems
  write them into `ChunkedBuffer`s that drain here, `DamageSystem` applies them; (M3) `AreaDamageEvent.DeathBlast`
  marks a death weapon, which spares the wreck at its own centre, combat.md "Death weapons"; (M4) `Falloff` = the edge
  factor, 0.5 unless a weapon sets it, so build one with `new AreaDamageEvent { ... }`, never `default`, and
  `SparesFriends` = a DamageFriendly = false splash, combat.md "Combat model"; (U1) `DamageType` on both = the
  armour-table row, combat.md "Armour and damage types") and the cosmetic `EffectEvent`s
  (`EffectKind`; (V6) `EffectKind.Beam` = a weapon beam, `Pos` muzzle → `EffectEvent.Pos2` end, Size = the pulse
  interval of a Beam weapon or 0, raised by `WeaponSystem.BeamFx` for every instant shot and Beam pulse; the fog
  filter shows it when either end is visible; (owner session 2026-12-15) `EffectEvent.Source` = the shooting unit of a
  MuzzleFlash, Overcharge or weapon Beam, default = none (generation 0), so the client moves them to the drawn barrel
  tip, rendering.md "Shots leave the barrel tip"), cleared by the snapshot writer, never read by gameplay code, not
  saved and not hashed. (V6) `UnitView.WorkTarget` (slot of the unit the build power works on, -2 = a prop,
  -1 = none) / `WorkPos` (its centre) feed the client's build beams (rendering.md "Build, reclaim and beam visuals").
  (M6) `UnitView.ToggleOff` (the unit's switched-off ability bits, `UnitStore.ToggleOff`, written by the
  `SnapshotWriter.Units.cs` loop) feeds the client's toggle buttons ([orders.md](orders.md) "Unit toggle commands").
- `Terrain` (immutable): heightmap at the corners of 1×1 cells, water level, `PassFlags` per cell, deposits,
  start positions. `OccupancyGrid` (mutable) marks the cells covered by structures.
- `BlueprintDb`: JSON blueprints. Categories become `UnitCategory` flags; `Builds` becomes `BuildIndices`.
  A new unit can add itself to existing build lists with `BuiltBy: [builder ids]` (appended to those builders'
  `BuildIndices` in load order; unknown builder ids are ignored). `UpgradesTo: "<id>"` declares an in-place
  structure upgrade (resolved to `UpgradesToIndex`, inverse `UpgradesFromIndex`; strict).
- New per-unit state: add a field to the module struct in `World/Components.cs` and initialize it in your
  system's `InitUnit` (called from `UnitLifecycle.OnSpawn`).
- `SimWorld.SpawnUnit` sets the elevation by layer: a complete Orbital unit (satellite) starts at its orbit height
  (max(`Altitude`, surface + 15), [pathing.md](pathing.md) "Orbital flight"), an unfinished one where its builder puts it.

## Snapshot (`Snapshot/SimSnapshot.cs`, `SnapshotWriter.cs`)
- Besides `Units`, each module writes its own view arrays after the units, so the fog filter applies to them:
  `Shields` / `Silos` (strategic), `CargoViews` (transport), `StationJobs[0..StationJobCount)` (`StationJobView` per
  working engineering station, by `StationSnapshotWriter`, [economy.md](economy.md) "Engineering stations").
- `SimSnapshot` is a partial class, one file per area: `SimSnapshot.cs` (header: tick, options, `Units`, `SlotToView`,
  `TryGetUnit`, `UnitView`), `SimSnapshot.Orders.cs` (`OrderView`, orders, factory queues, pings: `MapPingView` of
  `Snapshot/PingViews.cs`, written by `PingSystem.WriteSnapshot`),
  `SimSnapshot.World.cs` (`ProjectileView` (owner session 2026-12-15: `Source` = the firing unit, for the barrel
  tip), `PropView` with the wreck `Health`, projectiles, props, effects; (M3)
  `CrashView` / `Crashes[0..CrashCount)`: the falling bodies of killed aircraft, by `SnapshotWriter.World.cs`
  `WriteCrashes`, combat.md "Air crash"), `SimSnapshot.Armies.cs`
  (`ArmyView`, armies, sandbox status), `SimSnapshot.Economy.cs` (M2: `ArmyView.EconBreakdown`, who eats the economy,
  own army and allies only, [economy.md](economy.md) "Priorities"), `SimSnapshot.Intel.cs` (fog, blips, ghosts), `SimSnapshot.Strategic.cs`
  (shields, silos, launches with their `LaunchView.Kind`; strategic ones global, tactical ones to the launcher's team
  and to whoever sees the site), `SimSnapshot.Transport.cs` (cargo, ferries), `SimSnapshot.Stations.cs` (station jobs),
  `SimSnapshot.Rules.cs` (M8: `NoRushTicksLeft` and `IsRestricted(db, bp)`, computed from `Options` and `Tick`, no copied state),
  `SimSnapshot.Weapons.cs` (V5: `WeaponView` per weapon in a fixed block of `UnitStore.MaxWeapons` per unit view,
  `Weapons[k * MaxWeapons + wi]`: turret yaw, barrel pitch, `Engaged` (track C, C4: the weapon holds an active target or a ground-attack point, the test `WeaponSystem` aims by) and `ShotTick`, the shot counter = the tick of the latest
  shot derived from the cooldown (`SnapshotWriter.Weapons.cs`; no sim state, no save field), for the client's part rigs),
  `SimSnapshot.AiIntent.cs` (A8: `AiIntents`, the `AiIntentView`s of the AI armies `SimRunner.IntentArmy` selects (off
  by default, all AI armies or one): eco phase, army objective with own / required strength, main army state, eco
  ratios, latest factory / engineer choice + runner-up, last 5 decisions as text; set by `SimRunner` after the writer
  from an `AiIntentViewCache` rebuilt at 1 Hz (immutable, shared by snapshots), only where
  `AiIntentSnapshotWriter.Allowed`: no fog filter (observer, replay, reveal-all), sandbox or cheats on; a playing army
  under fog gets null; [ai.md](ai.md) "Intent log").
- `SnapshotWriter` is a static partial class: `SnapshotWriter.cs` holds `Write`, which calls the parts in a fixed
  order (intel `Begin`, header, units, projectiles, props, armies, strategic, transport, stations, pings, effects);
  `SnapshotWriter.Units.cs` (the unit loop), `SnapshotWriter.Orders.cs` (one unit's orders and factory queue),
  `SnapshotWriter.World.cs` (projectiles, props: every live prop without fog, else (M7) `PropFog.WriteProps` = the view
  team's explored props as last seen, intel.md "Fog memory of props"; effects), `SnapshotWriter.Armies.cs` (armies).
- (E4) **Snapshot streams**: props and fog travel as deltas, so the snapshot cost stops growing with the map.
  `Snapshot/SnapshotStream.cs` is the per-consumer state (owned by `SimRunner` as `Runner.Stream`, never saved, not sim
  state); `SnapshotWriter.Write(w, s, view, stream)` / `Simulation.WriteSnapshot(s, view, stream)` use it, and without
  a stream every write is full as before (tests, tools, bench). Every write gets `StreamSeq`; the client reports the
  snapshot it took (`SnapshotStream.Taken`, called by `SimRunner.TakeLatest`), and a write carries the current state
  of every prop and 16×16 fog tile that changed after that one (`PropBaseSeq`): changes **accumulate until taken**,
  so the snapshots `PublishSnapshot` drops at high game speed cost nothing and cannot leave the client stale (a
  gap-then-resend protocol would resend everything at ×4..×64). Delta fields (additive, `PropView` unchanged but for
  the display-only `FallTick`): `PropsFull`, `Props[0..PropCount)` = the changed props only, `PropRemoved[0..PropRemovedCount)`;
  `FogFull`, `FogRects[0..FogRectCount)` (`FogRect` x, y, w, h, offset) + their cells in `FogDelta` (`Fog` is not valid
  in a delta). A full write goes out on the first write, after a world swap (load, replay seek: `ReplaceSimulation` calls
  `RequestFull`), a change of the view army or of the fog filter, on `RequestFull`, or when the pending changes outgrow a
  quarter of the props / twice the tiles; it repeats until the client takes one. The prop changes come from
  `PropStore.StreamLog` ([NoSave], appended by every Spawn / Free / Touch / SetFlags, all sequential; M7's `ChangeLog`
  is cleared before the writer runs, so it cannot serve); under fog the stream keeps M7's rule (intel.md "Fog memory of
  props"). `Snapshot/SnapshotMirror.cs` (pure, in Rts.Sim so sim tests and `SimInvariants.Fog` use it too) is the
  consumer side: `Apply(s)` rebuilds on a full snapshot and patches on a delta, returns false on a delta that does not
  follow its state (the caller then asks `RequestFull`); it keeps the props (`Props`, `IndexOf`, `PropVersion`,
  `PropsReplaced`, `ChangedAt` / `ChangedKind` / `ChangedId` of the last apply) and the fog grid (`Fog`, `FogAt`,
  `FogVersion`, `FogReplaced`, `FogChanged`); `Diff(full)` compares it with a full write (tests, invariants). The
  client applies every snapshot it takes (`SnapshotInterpolator.Mirror`) and reads props and fog only from the mirror
  (rendering.md "Props", "Fog"). Numbers: tools.md `scale` (2048: fog 1 MB → a few KB per tick, props 0 when nothing changes).
- Where a new snapshot field goes: DEV_GUIDE "Where new code goes".

## Worker pool (`Core/ParPool.cs`, `Par.cs`)
- `ParPool` and `ParBody` are public (R3): the client owns a second pool for its pose table. The sim's own code goes through `Par`.

Persistent threads, the caller participates, no allocation per call. A call made while the pool is busy (nested, or
from a second thread such as the warm-up or a loading thread) runs inline on the caller with the same chunks, so
results never depend on it. Hot call sites pass static lambdas with the world as an argument
(`Par.For(n, chunk, w, static (w, c, a, b) => ...)`): a capturing lambda allocates.

## Performance & scale
Goal: 1024 maps, 8 armies, 5k+ units at 60 FPS on the Radeon 780M, sim tick < 10 ms. Numbers: DEV_GUIDE "Reference
numbers"; how to measure: DEV_GUIDE "Perf check" and "Profiling".
- **Profiling**: `Simulation.Profile` (`Core/SimProfile.cs`) times every tick stage (and, opt-in, its allocations);
  `Rts.Bench` prints stage avg/max, KB/tick, the first tick and the worst tick with their stage breakdown. Client:
  `FrameProfiler` (CPU laps per frame stage, `FrameProfiler.Sub("x")` splits a stage from inside a module; GPU timer
  queries per stage) printed by `--screenshot` runs and once per second by `--perf-log`.
- **JIT**: tier-0 code + on-stack replacement made the first ~30 s of a game spiky (10–30 ms ticks in loops that
  normally cost 0.05 ms). `Rts.Client` and `Rts.Bench` set `TieredCompilationQuickJitForLoops=false` (methods with
  loops are optimized at once), and the client starts `SimWarmup` at startup: a throwaway 2-AI skirmish with a small
  battle on a background thread, so the real game's first tick runs compiled code (first tick ~200 → ~15 ms on 1024).
  The warm-up world is separate; `ScalePerfTests` checks a game's hash is unchanged while it runs.
- **Navigation build**: `GameSetup.CreateSkirmish` builds the clearance grids (`PathService.EnsureGrids`, terrain pass
  parallel) at load instead of in the first tick; region graphs are still built on first use (they are saved state,
  so building all 16 up front would bloat saves) and several missing graphs are built in parallel
  (`PathService.EnsureGraphs`). Early vs lazy building gives identical results: grids and graphs are pure functions
  of terrain + occupancy, and later structures update them incrementally with the same functions.
- **Allocations**: ~0 per tick in combat; AI games ~10 KB/tick on 1024, mostly new goal fields. Goal fields reuse the
  Dist/Next arrays of evicted fields (`PathService.RentFieldArray`/`RecycleField`, safe because fields are read only
  during one tick's solves and evicted in sequential phases) and a per-thread Dijkstra heap.
- **Intel**: < 0.4 ms avg on 1024 with 8 armies.
- **Map size** (E1): `Rts.Bench -- scale <mapSize> [players] [unitsPerArmy] [ticks]` (tools.md "Scale probe") prints
  what one game of a size costs: bytes per structure (all / saved), setup stages, ticks, snapshot bytes per tick,
  save and load. Measured table for 1024 / 2048 / 4096: track E (`docs/roadmap2/track-E-engine.md`, "Scale against
  the original"); its rows: DEV_GUIDE "Reference numbers". The sim holds ~45-50 B per cell (~30-35 B saved), so memory and
  save size grow with the area, while the tick cost follows units and goal fields more than cells.
- **Client**: units are instanced (2 draw calls); particles are GPU-instanced (`ParticleInstances.cs`, one 52-byte
  instance per particle, the vertex shader builds billboard / ground quad / streak); terrain chunks (64×64) have
  LOD meshes at vertex strides 1/2/4/8 (`TerrainRenderer.Lod.cs`): a chunk uses the coarsest stride whose cell
  stays ≤ 5 px on screen, and every inner chunk edge has a skirt (depth = 2 × the largest stride error on that edge)
  so neighbours at different strides leave no cracks; `--terrain-lod N` forces a level. Deposit markers are
  frustum-culled and drawn as one flat square beyond 260 units; the minimap draws one dot per pixel and color.
- **Maps**: 6–8 players on 512/1024 for every preset are rotationally symmetric (non-quarter-turn counts carve one
  corridor profile and rasterize every rotated copy with it) and fair: `MapScaleTests` checks plateau heights,
  terrain symmetry, the nearest deposits of each start and the ground distances between starts.

## Deterministic math (cross-OS) (`Rts.Sim/Core/DMath*.cs`)
- Why: `MathF.Sin/Atan2/Pow/...` call the OS C runtime (glibc, Windows UCRT, macOS libSystem), which may differ in the
  last bit, so Linux and Windows lockstep peers could desync. Every transcendental the sim uses is computed in
  software from IEEE float `+ − × ÷` and bit casts only, bit-identical wherever .NET runs (x64 SSE2, ARM64 NEON; RyuJIT
  never contracts to FMA). `MathF.Sqrt` stays (IEEE correctly rounded everywhere).
- Functions: `Sin`, `Cos`, `SinCos` (`DMath.Trig.cs`: Cody-Waite 4-part π/2 reduction for |x| < 6000, Payne-Hanek with
  `UInt128` above, minimax polynomials); `Atan`, `Atan2`, `Asin`, `Acos` (`DMath.Inverse.cs`); `Exp`, `Log`, `Log2`,
  `Pow` (`DMath.ExpLog.cs`; pow keeps y·log2 x exact with Fast2Sum/TwoProduct). `Dir`/`HeadingOf` use SinCos/Atan2.
  `DMath.Lerp` (float, Vector2, Vector3) = `a + (b − a)·t` written out: `Vector2/3.Lerp` may use
  `MultiplyAddEstimate` (an FMA on some CPUs). NaN in → the constant `float.NaN` out (NaN payloads differ x86/ARM).
- (E12) Vector maths written out (`DMath.Vector.cs`): `DMath.Dot`, `Length`, `LengthSquared`, `Distance`,
  `DistanceSquared`, `Normalize` for Vector2 and Vector3, plain left-to-right float maths (+ IEEE-exact `MathF.Sqrt`), so
  no SIMD dot-product or FMA path chosen by the JIT per CPU. Bit-identical to System.Numerics on x64 (200 000 random
  inputs in `VectorMathTests`), so replacing every sim use (382 calls in 65 files) moved no hash; a zero vector
  normalizes to NaN as before (callers guard it).
- Accuracy vs double `Math` (sweeps in `DeterministicMathTests`, plus a golden-bits table and IEEE edge cases ±0, ±∞,
  NaN, subnormals): max ulp Sin 2, Cos 2, Atan 2, Asin 2, Acos 1, Atan2 2, Exp 1, Log 1, Log2 2, Pow 1 (4 when
  |y·log2 x| > 16). Cost < 1 % of the tick.
- Guard: `DeterministicMathTests.SimSourceUsesNoMathFTranscendentals` greps `src/Rts.Sim` (DMath*.cs excepted) for
  `Math(F).Sin|Cos|Tan|SinCos|Atan|Atan2|Asin|Acos|Sinh|Cosh|Tanh|Exp|Log|Log2|Log10|Pow|Cbrt|FusedMultiplyAdd(`,
  `Vector2/3/4.Lerp(` and `MultiplyAddEstimate`; `VectorMathTests.SimSourceUsesNoNumericsVectorMaths` greps it for
  `Vector2/3/4.Dot|Distance|DistanceSquared|Normalize(` and `.Length()` / `.LengthSquared()`. A function DMath lacks:
  add it there with golden-bit tests.
- Other sources of cross-OS drift, and why they are safe: no `HashCode`/`GetHashCode` in Sim/Net; sorts use ordinal or
  numeric keys; `Codecs` sorts `ConcurrentDictionary` keys with `Comparer<K>.Default` (culture for strings) but no
  such dictionary is sim state; AI `$"..."` floats only in trace strings; JSON parsing is invariant; float→int casts
  saturate alike on .NET 9+; Rts.Net's port `int.TryParse` is UI only. Rule: string comparisons in the sim use Ordinal
  and number parsing InvariantCulture (a culture-dependent one is a cross-machine desync).
- **Cross-OS check**: `CrossOsDeterminismTests.GoldenGameHashIsTheSameOnEveryMachine` (AI Hard UEF vs AI Normal
  Cybran, generated 256 map seed 20261112, a 60-unit brawl in the middle, 600 ticks, 2 threads): the terrain hash and
  `StateHash` literals were written on Linux x64. Red on another OS/CPU = a cross-OS desync; when the sim changes on
  purpose, update the literals (the message prints them) and say why in the commit. `StateHash` (Simulation.cs)
  mixes the module hashes; (M3) `AirCrash.Hash` (the falling aircraft bodies) only once one exists, so games
  without a crash keep their hash.
- Versioning: `DMath.Version` (now 1; bump when any DMath result changes) is written in every save/replay header as
  `GameInfo.MathVersion` (no field = 0 = the old MathF sim). Replays of another version are refused on open
  (`SaveGame.CheckReplayMath`, list tag "OLD VERSION", `Rts.Bench -- replay` exit 2). Old saves on generated maps:
  the generator uses DMath (MapSymmetry, noise), the regenerated terrain differs, the TerrainHash check refuses them
  with a clear message; old saves on map files or embedded terrain load and play on, but their replay log is dropped
  (recording restarts at the loaded tick). The multiplayer protocol version (`Msg.ProtocolVersion`) keeps builds
  with other sim results out of a game ([multiplayer.md](multiplayer.md)).

## Tests
- Determinism: `SimulationIsDeterministicAcrossThreadCounts` (`CoreTests`), `CrossOsDeterminismTests`,
  `DeterministicMathTests`.
- Scale: `ScalePerfTests` (warm-up isolation), `MapScaleTests` (fair big maps).
- Data: `BlueprintLinkTests` (`BuiltBy` / `UpgradesTo` links), `BlueprintFieldUseTests` (every blueprint field is
  read by some code); snapshot effects: `SnapshotFxTests`.
