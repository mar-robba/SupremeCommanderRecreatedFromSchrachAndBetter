# Save/load, replays, save migration

The serializer behind saves, replays and seek checkpoints, the file formats, migration of old saves, and the client's
recording, save lists and replay viewer. Multiplayer saves are in [multiplayer.md](multiplayer.md).

**Contracts of this area**
- One serializer for everything: it walks every instance field reachable from the `Simulation` and every per-world
  `ConditionalWeakTable<SimWorld, T>`.
- Sim state must be saveable (CLAUDE.md hard rule 9): plain fields, arrays and collections, no static mutable state,
  no stored delegates; caches get `[NoSave]`. `SaveCoverageTests` and `PersistenceTests` enforce it (section
  "Keeping new state saveable").
- Save → load → continue gives the same `StateHash` as the uninterrupted game.
- Saves survive layout and blueprint changes (section "Save migration"). Replays stay bound to the exact sim build,
  blueprints and math version.
- A capture happens only on the sim thread or with the runner stopped.

Files and top-level types of this area: [index/persistence.txt](index/persistence.txt) (generated).

## The serializer (`Rts.Sim/Persistence`)
- One serializer for saves, replays and seek checkpoints: `WorldState.Capture(sim)` writes the whole object graph
  reachable from the `Simulation` plus every static `ConditionalWeakTable<SimWorld, T>` of Rts.Sim (per-world system
  state, discovered automatically) — every instance field (private/readonly too) through generated IL (`Val.cs`,
  `Codecs.cs`, `GraphIO.cs`), object identity/shared references kept, unmanaged arrays block-copied. The immutable
  `BlueprintDb` and `Terrain` are not stored in the state: references into them become ids (`ExternalSet`); the
  terrain travels beside it (next section: embedded in saves, named for map files). `WorldState.Restore`
  rebuilds the identical graph: save → load → continue gives the same `StateHash` and the same bytes as the
  uninterrupted game (`PersistenceTests`, 1 and 4 threads).
- Foundations: `Persistence/Attributes.cs` (`NoSaveAttribute`: a field or type left out of saves and of the
  state-equality checks, only for data that never changes future results; `IAfterLoad` rebuild hook;
  `SaveFormatException` and its `IncompatibleSaveException`); `Persistence/ByteBuffers.cs` (`ByteWriter` /
  `ByteReader`: little-endian primitives, LEB128 varints, UTF-8 strings, bounds-checked reads; `Hash64` for payload
  corruption checks and content fingerprints); `Persistence/TypeLayout.cs` (`TypeNames`: stable assembly-version
  independent type names, `Resolve` / `TryResolve` through `SaveRenames.Types`; `TypeLayout`: cached saved / skipped
  fields, raw-copy eligibility, the field-layout `Signature` that drives migration).
- Coverage: `Persistence/SaveCoverage.cs` (run by `SaveCoverageTests`) walks every type reachable from the saved roots
  and every concrete `Command`, and reports field types with no codec, mutable static fields in Rts.Sim and weak
  tables not keyed by `SimWorld`.

## Keeping new state saveable
The rule for every feature: sim state lives in plain fields of sim classes/structs, arrays,
`List`/`Dictionary`/`HashSet`/`Queue`/`Stack`, or a per-world `ConditionalWeakTable<SimWorld, T>`.
No static mutable state, no stored lambdas/delegates (store an enum/id and dispatch in code; a cached delegate to
your own method = `[NoSave] Action? _f;` + `_f ??= Method`), no framework interfaces (`IList<T>`, `IEnumerable<T>`)
or `object` as field types. Caches, scratch buffers and wall-clock timings: `[NoSave]` (auto-properties
`[field: NoSave]`), rebuilt lazily or in `IAfterLoad.AfterLoad()`; never `[NoSave]` anything that affects future
ticks. `SaveCoverageTests` walks every reachable field type and fails with the field path and the fix;
`PersistenceTests.SaveLoadContinueMatchesUninterruptedGame` proves the round trip on a rich game (AIs, every
blueprint spawned, missiles, nukes, upgrades) — extend that scenario if your feature has state it doesn't reach.
How to change a saved type without breaking old saves: DEV_GUIDE "How to change a saved type".

## Files and the container (`SaveFiles.cs`, `SaveStore.cs`, `SaveMigrations.cs`)
- Layout: magic + version + JSON header (`GameInfo`: map settings, players, local army, sandbox, opaque client
  config, length, winner, build) + Brotli payload. `saves/*.rtssave` = state + the replay so far;
  `replays/*.rtsreplay` (newest 50 kept). Menu lists read only the headers. Save payload = state block · replay flag
  (+ log) · terrain block; replay payload = log · terrain block.
- Terrain (E13, `SaveGame.TerrainFor`): a save embeds every terrain not from a map file (generated maps and custom /
  scene terrain) as `MapFile.Encode` bytes (`SaveGame.EmbeddedTerrainBytes`: lossless; generated heights are not
  multiples of 1/256, so they are stored as exact float bits, `HeightBits` 0), encoded in `SaveGame.Encode` off the
  sim thread and cached per `Terrain` object; loading uses it and never regenerates, so a save survives a changed map
  generator (`SaveMigrationTests.SavesOfGeneratedMapsSurviveAGeneratorChange`). Cost (`savebench`): 512 map +0.66 MB
  (1.23 → 1.89 MB), 1024 map +2.0 MB (2.3 → 4.3 MB); load is faster (no generation: 557 → 395 ms cold on 512).
  Replays of generated maps keep only the settings (they need the exact build anyway) and regenerate; replays of
  custom terrain embed it. Map-file games name the file (`MapFile` + `MapFileHash`) and embed nothing: the pack is
  immutable data with a content hash, a changed map is a new id, and a missing / different file is refused with a
  clear message ([map.md](map.md) "Map files"). The multiplayer rejoin transfer (`NetGame.Rejoin`) drops the embed for
  generated maps (the joiner runs the same build and regenerates); multiplayer saves embed it. Order on load:
  embedded block → regenerate from `GameInfo.Map` (v2 and older saves) → the named map file; then the
  `TerrainHash` check.
- Refusals: every type is written once with its name + field-layout signature; a different layout or changed
  blueprints are migrated field by field (section "Save migration"), a different terrain or a change that cannot be
  migrated → `IncompatibleSaveException` naming the type / field / blueprint id; damaged files →
  `SaveFormatException` (magic, version, payload length + hash, bounds-checked reads); another math version
  (`GameInfo.MathVersion`) → replays refused, see [core.md](core.md) "Deterministic math (cross-OS)".
- Container versions (`SaveMigrations.cs`): the container version (`SaveContainer.Version`, now 3; files ≥
  `MinVersion` load) is upgraded on load one step at a time: a header-JSON step (also for file lists) and a payload
  step per version (v1→v2: players without a faction get `FactionDb.DefaultFaction`; v2→v3: a non-empty terrain block,
  the serializer graph of a custom terrain, becomes map-file bytes; an empty one stays, so v2 saves of generated maps
  still regenerate and are refused if the generator changed); `GameInfo.FileVersion` = the
  version read. To change the format: bump the version, add a `Steps` entry + a `case`, extend `SaveMigrationTests`
  (writes old-version files from a current game with `SaveContainer.EncodeRaw` and `SaveMigrationTests.AsVersion`, which
  also rewrites the payload into the old shape). The payload's field layouts are
  migrated per type (next section); replays still need the exact sim build and blueprints.

## Save migration (`Persistence/SaveLayout.cs`, `SaveMigrationCodecs.cs`, `SaveBlueprintIndices.cs`, `WorldState.cs`)
Saves survive sim layout changes and blueprint edits; replays do not (they stay bound to the exact build).
- **Format.** The graph stream is unchanged: each type is written once as (stable name, signature); the signature
  already lists every saved field as `name:type` (structs inline, `#rawN` for raw blocks), so `SaveLayout` parses it,
  no extra table. `WorldState.FormatVersion` 2 adds after the old header: the blueprint table (count, then id +
  per-blueprint hash `WorldState.BlueprintHashes`) and the offset of an external-key table written after the graph
  (saved external id → stable path, `ExternalSet.PathOf`: `#0` db, `#1` terrain, `bp:ID/Field[i]…`, `empty:T[]` for
  `Array.Empty` shared by the sim's `= []` fields). Cost: +1.4 % file size (714 → 724 KB on `savebench 8 256 2`).
- **Fast path.** `GraphReader.ReadType`: a type whose saved signature equals this build's (and holds no blueprint index
  to translate) reads through the generated codecs, at full speed. Any other type gets a read plan
  (`MigrationContext.CodecFor`): saved field → current field by name (then `SaveRenames.Fields`), field gone → its
  bytes skipped (`SkipPlan`; a gone class/array is read as a `DroppedObject` so object numbering stays right), field new
  → the parameterless constructor's / initializer's value, retyped → `SaveLayout.CanConvert` (integer widening,
  float → double, enum ↔ its underlying integer) else refused `Type.Field: saved X, now Y`. Structs in arrays, lists and
  dictionary values are read element by element. Type renames: `SaveRenames.Types` (old stable name → new), also
  inside generic arguments. After loading, `ISaveMigrated.OnMigrated(info)` runs on every migrated object
  (`info.Defaulted` / `Dropped`), before `IAfterLoad`; e.g. a new version field takes its initializer's value on an
  old save (`PathService.NavFormat`). Unit arrays added after a save format (`UnitStore.Deploy`, (M5) `TargetPresets`,
  `VetLevel`, `VetExperience`, (M6) `ToggleOff`: missing = every toggle on) are not readonly and `UnitStore.AfterLoad` allocates them; (M5) a missing `VetLevel` sets
  `UnitStore.VetFromKills` and `WorldState.Restore` runs `Veterancy.MigrateKills` right after the after-load hooks (old
  kill counts → veterancy levels, reported). Derived data stays out of the saves when a load can rebuild it from saved
  state: the nav grids and graphs are `[NoSave]` and rebuilt in `PathService.AfterLoad` (format 2, pathing.md
  "Saved state"); a `[NoSave]` field reads 0 / null after a load (initializers do not run).
- **Gone types.** An object of a type that no longer exists may only land where a plan drops it (a dropped field, or a
  reference field read by a plan → null, reported); anywhere else (inside an unchanged container) the load is refused
  naming the type (`GraphReader.ReadRef` + `AcceptDropped`).
- **Per-world state** (`WorldState.Tables`): a saved key this build lacks is read with `Skipping` and dropped
  (reported); a new key starts fresh.
- **Blueprints.** Ids differ → every saved blueprint index is translated by id (`MigrationContext.SetBlueprintMap`).
  Chosen way: a central field table, not a typed wrapper: `BlueprintIndexFields.Indices` (36 fields incl.
  `FactoryState.Queue` and (M3) `CrashingUnit.Bp`) + `IndexTypes` (every int field of `AiRoster`); `RemapPlan` translates them. A renamed
  blueprint (E13): `SaveRenames.Blueprints` (old id → current id; enhancement variants "old+X" follow their base;
  `SaveRenames.Blueprint` / `BlueprintPath`) is applied to the saved id table (`WorldState.ReadBlueprintTable`) and to
  the saved external paths "bp:ID/…" (`ReadExternalKeys`), and reported ("blueprints renamed (n): a -> b"). A blueprint
  the save uses that is gone (and not in the table) → refused with its id; an unused gone id is fine
  (`SaveBlueprintMigrationTests.RenamedBlueprintLoadsUnderItsNewIdAndTheReportSaysSo`). Any blueprint differs: `Derived` types
  (`CombatCatalog`) are rebuilt from the new db, `DerivedTables` (torpedo `DefenseTable`) dropped and rebuilt on use,
  `PerBlueprint` arrays (`AiView.Count/Complete/Queued`, `AiPlacement._failUntil`, `IntelService._canSubmerge`)
  reordered by id. Health above the new maximum (veterancy included) is clamped and reported. A weapon count change is
  safe (per-unit weapon state is `MaxWeapons` wide, loops bound by `bp.Weapons.Length`). `SaveCoverageTests`:
  `EveryBlueprintIndexFieldIsRemapped` (name heuristic `Bp`/`Blueprint` on int-like fields: list it in `Indices` or
  `NotIndices`) and `BlueprintDerivedStateNamesStillExist` (every name in the tables resolves).
- **Report.** `LoadedGame.Migration` (`SaveMigrationReport.Lines`): renames, dropped / defaulted fields, conversions,
  blueprints changed, rebuilt state, clamps. `Migrated` → the replay log restarts at the loaded tick (`Replay = null`),
  like an old-math save; replays stay strict (exact sim build and blueprints; `ReplayPlayer` refuses a migrated
  initial state, the replay menus keep the blueprint-hash check). Menus check a file header with
  `SaveGame.BlueprintMismatch` (replays only), the loader decides for saves. For the player:
  `LoadedGame.ChangeReport()` = the file format step (an older container version) + these lines + "replay dropped"
  (at most 12 lines); `FileLoadingScreen` shows it in a `MessageBox` ("Loaded from another version", Continue / Back)
  before a converted save starts.
- **Older saves** (state format 1, without a blueprint table): field layouts migrate the same way, but any blueprint
  change refuses them ("older save without a blueprint table").

## Replays (`Replay.cs`, `ReplayPlayer.cs`, `ReplayCheckpoints.cs`)
`SimRunner.Hooks = ReplayRecorder` stores the initial state (first tick), each tick's command list and a `StateHash`
every 10 ticks (≈0.02 ms/tick). `ReplayPlayer` (as the runner's hooks or headless) re-simulates from the initial state
with the recorded commands (incoming ones are ignored) and compares the hashes → `DesyncTick`. A loaded save keeps
recording into its replay, so a replay always covers the whole game. Headless check: `Rts.Bench -- replay <file>`;
timings/sizes: `Rts.Bench -- savebench`.
- **Seek checkpoints.** Without a ring (headless, bench) the player itself captures a compressed (Brotli fastest)
  state every `CheckpointInterval` = 600 ticks while it plays, and `SeekTo` backwards restores the nearest one (or the
  initial state) and re-simulates.
- **The checkpoint ring (E13).** `ReplayPlayer.StartCheckpoints()` (the replay viewer calls it; `StopCheckpoints` /
  `Dispose` ends it) starts `ReplayCheckpoints`: a shadow `ReplayPlayer` built from the same file data (its own world,
  no shared mutable state; its `Par` calls run inline while the pool is busy, same chunks → same results) runs to the
  end on a below-normal background thread and stores a compressed state every 100 ticks; the viewed player stops
  capturing (`CheckpointInterval = 0`), so the thread that steps the viewed replay never captures. Memory budget
  256 MB: over it every second checkpoint is dropped, oldest first, never the first or the newest (old parts get a
  coarser spacing; a 40-minute 2-AI replay keeps all 239 in ~120 MB). `SeekTo` restores `Nearest(tick)` of the ring
  when the target is behind, or more than `RestoreAhead` = 200 ticks ahead of, the current tick, then re-simulates
  ≤ 99 ticks once the shadow has passed the target (before that: from the ring's newest checkpoint, or from the
  player's own checkpoints / the initial state while the ring is empty).
  Measured (Debug test build): backward seeks ≤ ~0.2 s on a 40-minute replay and on the rich sandbox world.

## Threading
`SaveGame.Capture` only on the sim thread (a `SimRunner.Post` job; jobs also run while paused) or with the runner
stopped; `SaveGame.Encode` (compression) and file writes run on a background task.

## Client: recording, menus, replay viewer (`Rts.Client/Persistence`, `Menus/{SaveListScreen,FileLoadingScreen,ReplayScreen,InGameSaveUi,MessageBox}`)
- **Recording.** `GameRecording` (owned by `GameSession`) sets the recorder as runner hooks for every game, captures
  saves through a runner job and writes files on a worker (toasts); the replay is written when a team wins and again
  on quit/restart (same file; games under 5 s are dropped; app exit waits for pending writes). `ClientGameData` = the
  client config stored in `GameInfo.ClientData` (rebuilds names/colors/sandbox on load).
- **Menus.** Pause menu "Save Game" dialog, F5/F6 quicksave/quickload; main menu "Load Game" / "Replays" lists (header
  only; damaged/incompatible files greyed with the reason; load errors in a message box).
  `Rts.Client/Persistence/SaveText.cs`: the pure texts of these menus (game length, local file date,
  `DefaultSaveName`, `Overwrites`; unit-tested); `Rts.Client/Persistence/Toasts.cs`: the short "Game saved" notices
  at the top (`Show` from any thread, the save writers run on workers; `Draw` on the render thread).
- **Replay viewer.** `GameSession` over `ReplayPlayer.Sim` with `GameContext.ReadOnly` (no order/build/enhancement UI,
  commands ignored by the player anyway): play/pause, speed 0.5×–64× (`SimRunner` steps back to back when a tick
  takes longer than the interval, so 32× / 64× run as fast as the sim allows; the status line shows the measured
  `real ×R` = game seconds per wall second over ~0.5 s), timeline seek (`ReplaySeeker`: a runner job on the sim thread,
  `SeekTo` + `ReplaceSimulation`; backward, or forward past a ring checkpoint more than 200 ticks ahead = one jump,
  other forward seeks in 50-tick chunks the view follows), fog view per army or all, DESYNC banner, other-build
  warning. The viewer starts the checkpoint ring when it opens. `--replay FILE [--seek TICK] [--replay-speed X]`.

## Autosave (`Rts.Client/Persistence/Autosave.cs`)
Pure + `AutosaveTests`; wired in `InGameSaveUi.AutosaveStep` from `InGameScreen`'s Playing state. Every 3000 ticks of
GAME time (5 min; counted from the first snapshot tick seen, so a loaded game waits a full interval and a paused game
never autosaves) the normal save path writes `autosave_N` (N = 1..3: first empty slot, else the oldest file, never
the slot this game wrote last; other saves untouched), toast "Autosaved", listed as "Autosave N". Only with the
setting on (`AppSettings.Autosave`), a recording, not replay/sandbox/scene/multiplayer (`NetInGameScreen` has none),
not after a defeat or the end of the game, not in `--screenshot` runs unless `--autosave-every TICKS` (test option:
interval, forces it on).

## Tests
- Round trip: `PersistenceTests` (save → load → continue, 1 and 4 threads, the rich scenario).
- Saveability: `SaveCoverageTests` (codecs, static state, weak tables, blueprint-index fields).
- Migration: `SaveMigrationTests` (container versions), `SaveLayoutMigrationTests` (synthetic old/new types through a
  temporary rename), `SaveBlueprintMigrationTests` (reordered / removed / changed blueprints on the rich scenario),
  `SaveFixtureTests` (a real save written before a `Pathfinding` and blueprint change loads and plays 200 ticks).
- Replays: `ReplayTests` (re-simulation to identical hashes, tampered command → desync, damaged files, a save keeps
  its replay; (E13) the checkpoint ring: 10 random backward seeks equal a straight run, on a 300-tick 2-AI replay
  (fast), the rich world (slow) and a 40-minute replay (slow, each seek ≤ 0.3 s)).
- Client: `AutosaveTests`, the `SaveText` tests.
- (Track C, G1b) A sandbox with CAD test units (`--cad-test`) writes no save, autosave or replay (`GameRecording.NoFiles`): their blueprints exist only in
  that run. A save that names one is refused by its id in any other database, never read as another unit.
