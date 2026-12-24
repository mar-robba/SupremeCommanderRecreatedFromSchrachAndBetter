# Intel: fog of war, radar, stealth, jamming

What each team sees: vision, radar, sonar, omni, the explored grid, ghosts of structures, stealth and cloak, radar
jammers, identified contacts, the fog memory of props, and the filter that keeps unseen things out of the client's
snapshot.

**Contracts of this area**
- Intel is per team: allies share everything.
- `IntelSystem` recomputes everything each tick; its parallel work items write only their own rows.
- The snapshot is filtered by `IntelSnapshotWriter`: the client receives only what the view army sees, so picking and
  selection need no fog code. Global on purpose: nuke launches and `EffectKind.Nuke`.
- Queries are thread-safe. `IntelService.StealthMask` is null while no stealth is active (no cost for the queries).
- (M7) What a fogged snapshot holds about the enemy and the map is what the team knows: false blips of enemy jammers
  look like real blips (hashed ids), a blip carries a blueprint only while identified, props only in explored cells
  and in their last-seen state. Jammer blips are gameplay state (in `StateHash` while any exist); identities and prop
  memos are display state (saved, not hashed).

Files and top-level types of this area: [index/intel.txt](index/intel.txt) (generated).

## Intel model (fog of war, `Rts.Sim/Intel`)
- Intel is per TEAM (allies share everything). `IntelService` (`world.Intel`) keeps per team bitsets over a grid of
  2×2-unit cells: vision, radar, sonar, omni, plus an explored byte grid (0 unexplored / 128 explored / 255 visible).
- `IntelSystem` recomputes everything each tick: sequential gather of complete units (structures and aircraft
  included) counting-sorted by (team, row), then PARALLEL work items = (team, band of 16 rows), heaviest first; each
  item writes only its own rows (deterministic, no atomics). Coverage is padded by half a cell diagonal: a unit within
  VisionRadius of a viewer is always visible. Radar/sonar/omni with energy upkeep are off when paused, toggled off (M6 `Toggles`, Intel bit) or stalled.
- Queries (thread-safe): `IsVisible(army, unit)` (vision; submerged units also need sonar/omni), `IsDetected`
  (vision, or radar for land/air/surface/orbital, sonar for surface/sub, omni for all: a satellite is a radar blip and
  vision sees it like an aircraft), `IsBlip`, `IsPositionVisible/
  Explored/OnRadar`, `GetKnownStructures` (ghosts: last-seen enemy structures, forgotten when re-scouted dead).
  Own/allied units are always visible; `Intel.Enabled = false` reveals everything.
- Targeting only acquires and keeps targets the army detects (`CombatState.CanSee`), forced Attack targets included.
- Snapshot: `SimRunner.ViewArmy` (client sets the local army; -1 = no fog). The runner's own first snapshot is unfiltered: a session replaces it
  before anyone takes it (`GameSession.Watch`, which also says who sees everything: a replay, an observer), or what remembers from it tells where the enemy stands. `IntelSnapshotWriter` filters the snapshot:
  `Units` only has units the view army sees (enemy orders/queues stripped), radar contacts go to `Blips` (position,
  army, velocity; no type/handle so they can't be selected or targeted as units), `Ghosts`, enemy projectiles and
  effects only in vision ((V6) an `EffectKind.Beam` when either end, `Pos` or `Pos2`, is in vision: a beam fired from
  the fog shows where it lands), and the explored grid in `Fog` (`FogCols × FogRows`, `FogVersion`). (M7) `BlipView.Id` is a
  hash of (slot, generation, k) (k = 0 real, 1.. false blip), `BlipView.Bp` the blueprint of an identified contact
  (-1 unknown; the client draws its role glyph and tech pips, `FogRenderer.DrawIdentified`); props are filtered by
  `PropFog.WriteProps` (below).
- (E4) Fog on the client: the client's snapshot stream (core.md "Snapshot streams") sends the explored grid whole only
  on a full write (first, load, seek, view switch, `RequestFull`); otherwise `SnapshotStream.WriteFog` compares the team
  grid with its copy of the last write, marks changed 16×16 tiles and sends the tiles changed since the client's last
  taken snapshot as row runs (`FogRects` + `FogDelta`; 2048 map: 1 MB → ~2 KB per tick). The client reads the grid only
  from its `SnapshotMirror` (`Fog`, `FogAt`, `FogChanged` = the rectangles of the last apply): `FogRenderer` uploads
  only the changed rows (rendering.md "Fog"), the minimap and `WreckFogMemory.FogAt` read the mirror's copy.

## Radar jamming (M7, `Intel/JammerSystem.cs`)
- Blueprint `Intel.JamBlips` (FAF `JammerBlips`), `Intel.JamRadius` / `JamRadiusMin` (FAF `JamRadius.Max/Min`); 0 = no
  jammer (default). Enhancements set them by data (`Effects.JamBlips/...`, replaced when > 0): the UEF SCU
  `RadarJammer` (10 blips, 26 / 26, upkeep 100 E/s, FAF 3810). Pausable like the other intel (`PauseSystem`) and with its own Jamming toggle (M6 `Toggles`), High
  economy priority, listed in `UnitAbilities`.
- `JammerSystem.Run` (sequential, end of `IntelSystem.Run`): every active jammer (`StealthSystem.IsPowered`: complete,
  on the map, not paused, energy) owns `JamBlips` `FakeBlip`s in `JammerState.Blips` (per-world, saved, sorted by
  jammer slot and k; a stopped jammer loses them, a new life of the slot gets new ones). Each wanders toward a target
  point of the annulus [JamRadiusMin, JamRadius] at `WanderSpeed` 4 u/s and picks a new one on arrival or after 2-6 s
  (`DetRandom.For(seed, tick, slot, salt)`). Wander speed and retarget times are ours (not in the reference sheet).
- Shown (`IntelSnapshotWriter.AddFakeBlips`) to an enemy team whose radar covers the jammer and the blip, unless omni
  covers either or vision the blip; allies never see them. Recoil (research row "Sight, radar, sonar, cloak") has
  per-allyteam jammer maps (jammers hide units from radar); we took only "allies unaffected, off when inactive or
  carried". SupCom's false blips are the model.

## Identified contacts (M7, `Intel/Identification.cs`)
- Per team `TeamIntel.IdentGen[slot]` = the generation of an enemy unit the team identified: visible to it
  (`IsVisible`: vision, stealth, submersion), or inside its omni (assumption, not verified against SC1). Kept while the
  unit stays detected without a break (any tick undetected forgets it). Updated per team in the parallel team pass
  (writes only that team's array); null in saves older than M7 (created in `IntelSystem.Run`).

## Fog memory of props (M7, `Intel/PropFog.cs`)
- `PropStore.ChangeLog` ([NoSave], emptied every tick) gets every `Spawn`, `Free`, `SetFlags` and `Touch(i)` (called
  before in-place writes: reclaim, tree fall / ignite / burn-out, wreck damage) with the state before it. The map setup
  and the first tick are not logged (props existing at the start are known in explored cells); a loaded game logs from
  its first tick (`PropStore.AfterLoad` creates the log), so its memos match the game that went on.
- `PropFog.Flush` (sequential, end of `Simulation.Step`, before any snapshot): per team that neither sees the prop's cell
  nor has it unexplored, the first change creates a `PropMemo` in `TeamIntel.PropMemos` (spawn = Hidden, change / free
  = the state before); a free of a Hidden memo drops it. `PropFog.DropSeen` (per team, parallel team pass) forgets
  memos of cells in vision and appends each to the team's `TeamIntel.MemoDrops` feed ((slot, id) in order, [NoSave],
  capped like `PropStore.StreamLog`: the snapshot streams read it with a cursor).
- `PropFog.WriteProps` (fogged snapshot): in vision = live; unexplored = absent; explored = the memo (Hidden = absent)
  or live (unchanged since seen); plus memos of props freed out of sight. `SimInvariants` checks `fog.prop`. The
  client's `WreckFogMemory` only picks the wrecks out (incrementally: per mirror apply it visits the changed ids).
- (E4) The stream sends the same view as deltas: dirty = the props of `PropStore.StreamLog`, the memos of
  `TeamIntel.MemoDrops` (forgotten: the live state shows, or nothing for a freed prop) and the props of fog cells that
  became explored (fog tile compare + a grid query: a cell never goes back to unexplored). Every source is a feed read
  with a cursor, so the result does not depend on how often a consumer writes (inferring memo drops from fog compares
  failed for sparse writers: a cell in and out of vision between two writes). Per candidate `PropFog.ViewOne` gives the
  view by the rules above (false = absent = a removal). Over-sending is harmless (the mirror applies the current view). `SimInvariants.Fog` keeps its own stream and
  mirror ([NoSave]): `fog.mirror` fails on a gap or when the mirror differs from a full write, and the `fog.prop` leak
  rule is checked over the mirror's props. Mass / hydro deposits are terrain data known to every player
  (as in SupCom); the client hides those of never-explored cells (`WreckFogMemory.FogAt`).

## Stealth, cloak, stealth fields (from "Cybran faction & stealth/EMP", wave 5l)

**Stealth, cloak, stealth fields** (`Intel/StealthSystem.cs`, `Intel/StealthState.cs`). Blueprint `Intel.RadarStealth`,
`Intel.SonarStealth`, `Intel.Cloak`, `Intel.StealthFieldRadius`; ACU/SCU enhancements set the same via `Effects.*`
(upkeep `Effects.MaintenanceEnergyAdd`). Units in data (U5, FAF 3810): radar stealth on the Gemini, Revenant, Spook and
Soul Ripper; cloak on the Mole (`cybran_t1_scout`); the Monkeylord's own radar + sonar stealth field (radius 28);
jammers (`JamBlips`) on the UEF frigate, Broadsword, Ambassador, Blackbird and SP3 sonar.
- Radar stealth: enemy radar doesn't detect the unit; sonar stealth: enemy sonar doesn't. Cloak = no vision either
  (implies radar + sonar stealth, so no blip). Enemy **omni** beats all of them (blip on omni; full sight of a cloaked
  unit only inside omni). A field gives radar + sonar stealth to every unit of the generator's team within the radius.
- Active while complete, on the map (not carried), not Paused (intel toggle), its Stealth / Cloak toggle on (M6 `Toggles.StealthBits`) and, with upkeep, while the army's energy
  efficiency ≥ `StealthSystem.MinPowerEfficiency` (energy stall switches it off).
- `StealthSystem.Run` (sequential, start of `IntelSystem.Run`) rebuilds a per-slot byte mask; `IntelService.StealthMask`
  is null while nothing is active (zero cost for intel queries), and without any stealth blueprint the update is one
  check. Ghosts respect it (`HiddenFromTeam`: no ghost of a cloaked unit; one in sight is forgotten). Snapshot: `UnitView.Status` (`UnitStatus` flags RadarStealth,
  SonarStealth, Cloaked, Stunned, StealthField) from `StealthSystem.StatusOf`.
