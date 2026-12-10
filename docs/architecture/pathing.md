# Pathing and movement

How units find a route and move along it: clearance grids, slope classes, region graphs and goal fields
(`Pathfinding/`), the per-tick path requests (`PathSystem`) and the movement step (`MovementSystem`). The map's
pipeline rows for `PathSystem` and `MovementSystem` summarize the algorithms; the design notes are in
`Pathfinding/PathService.cs`.

**Contracts of this area**
- One question, one function: whether a unit fits somewhere is `PathService.Fits` / `NavGrid.Fits`, for the path
  search, the movement step, `FindNearestPassable` and teleport landing alike.
- A movement step never traps a unit: it is accepted iff `Clear(new) >= min(req, Clear(here))`.
- Grids, graphs and goal fields are pure functions of terrain + occupancy, so building them early or lazily (or
  rebuilding them after a load) gives the same result.
- Path solves per tick are capped deterministically: at most `MaxSolvesPerTick`, and no new batch once the tick's
  solves expanded `ExpandedBudget` cells (counted per solve, in request order).
- Nav data is built at setup and never saved: every graph a game can ask for exists before tick 0
  (`NeededGraphs`), and a load rebuilds grids and graphs from terrain + occupancy.
- Mobile `Radius` stays ≤ 3: it sizes every unit's separation query ([commander.md](commander.md)).
- The Orbital layer (satellites) never paths and never separates: every cell is passable for it
  (`Terrain.CanTraverse`, `PathService`, `PathSystem`), and its movement step is its own (`StepOrbital`).

Files and top-level types of this area: [index/pathing.txt](index/pathing.txt) (generated).

## The pipeline (`Pathfinding/PathService.cs`, `Pathfinding/PathService.Classes.cs`)

`PathService` (one per world) owns every piece below. Maps go up to 4096x4096 cells and most orders are formation
moves where every unit has its own slot, so there is no full-map flow field per goal; instead four levels:
a clearance grid per (layer, slope class), a region graph per (grid, clearance requirement), a goal field per (graph,
goal region), and a per-unit A* inside a corridor of the route. Everything that mutates (nav updates, path
assignment) runs in sequential phases; solves run in parallel on read-only data with thread-local scratch.

## Clearance grids (`Pathfinding/NavGrid.cs`)

- **One grid per surface layer** (Land, Hover, Amphibious, Water/Sub; Air needs none) and slope class, built at setup
  by `EnsureGrids` (every layer at the default slope, plus the steeper classes some blueprint uses). Grid slot = layer * 3 + class
  (`SlopeSlots` = 3), built only for slots a blueprint uses.
- **Clearance field** (`NavGrid.Clear`): squared Euclidean distance in half cells from a cell center to the nearest
  blocked cell (terrain for the grid's layer + slope, structures, map border), `ax^2 + az^2` with `ax = max(0, 2|dx| - 1)`,
  capped at `MaxClearance` = 34. Computed separably (row distance, then column combine) inside a window of
  `Reach` = 4 cells. The terrain test (`Traversable`) is read once per cell into a row buffer while a row is
  computed: no per-cell terrain copy is kept, a grid is its `Clear` byte per cell.
- **Requirement of a unit**: `NavGrid.ClearanceFor(radius)` = the smallest value Clear can take that is
  >= (2 (r - 0.25))^2 (the disc may overlap a blocked cell by at most 0.25; a W-cell gap admits r when W >= 2r + 0.5,
  never when W < 2r - 0.5); r < 0.75 -> 1 = any free cell. Values: 0.8 -> 2, ACU 1.2 -> 9, 3.0 -> 34.
  `PathService.Fits(bp, p)` / `NavGrid.Fits(p, req)` is used by the path search (graph per requirement),
  `MovementSystem` (after separation, before a position is accepted), `FindNearestPassable` and teleport landing.
- **Slope classes**: `Movement.MaxSlope` (default 0.75 = `Terrain.DefaultMaxSlope`) grouped into at most 3 classes
  (`BuildSlopeClasses`: the distinct values >= 0.75 of mobile Land/Hover/Amphibious blueprints; class 0 is always 0.75,
  which the map generator guarantees connectivity for, so nothing is stricter). Today: 0.75 and 1.2 (bots, both ACUs
  and SCUs, Monkeylord). The three AI callers `GraphFor(layer, ClearanceFor(r))` get slope class 0.
- **Structure changes**: each tick `PathSystem` first applies `OccupancyGrid.Version` changes: the cells of the occupancy
  change log (`OccupancyGrid.LogRect`: every rectangle `Stamp` / `Clear` writes, with its old values; a cell changed
  iff its value differs from the first old value logged since the last update; no copy of the occupancy is kept),
  `RecomputeAround` the changed cells (the same `Reach` window as the build), then the affected
  sectors of every graph are relabelled.

## Region graphs (`Pathfinding/NavGraph.cs`)

- **Region graph** (`Pathfinding/NavGraph.cs`, one per grid slot and clearance requirement, index = slot *
  `GraphStride` + req): HPA*-style, the map cut into `S`×`S`-cell sectors (`S` = 16), the cells of a sector that fit
  the requirement split into 4-connected regions, regions of touching sectors linked by portal edges; connected
  components give O(1) reachability (`CanReach`). Mutated only in sequential phases, read concurrently by the solvers.
- **Storage**: labels per sector (`_secLabel`): a sector with no fitting cell (-1) or only fitting cells (-2, one
  region) stores nothing, a mixed one a byte per cell in a shared pool of 256-byte blocks (`_labels`, free list).
  Regions are flat arrays in sector order (`SectorBase`, `RegSector`, `RegRep`, `RegComp`, a 2-byte local bounding box),
  portals 3 bytes (`Port`: the local region on each side, the midpoint) per border (`_portStart`), edges CSR.
  `LabelOf(cell)` reads a label; `LabelStats()` counts mixed / uniform sectors and label bytes (scale probe).
- **Built at setup**: `NeededGraphs` = for every mobile surface blueprint of a faction in play (every blueprint when no
  army has a faction) its (slot, requirement) and the same requirement at its layer's default slope, plus the AI's
  fixed questions (Land radius 0.6, Amphibious radius 0.5, Water requirement 2). A graph outside the set is still
  built on demand and counted in `PathStats.MidGameGraphBuilds` (0 in AI matches, `NavSetupTests`). The constructor
  runs parallel passes over sectors (classify, labels, region infos, borders), each writing only its own sectors.
- **Structure changes**: the dirty sectors are relabelled in place; regions move (`Relayout`) only when a sector's
  region count changes, borders are rescanned in place when their portal counts hold; edges and components are
  rebuilt and `Version` bumps. Region, portal and edge order equal a full build's
  (`IncrementalNavUpdateMatchesFullRebuild`), so a graph rebuilt after a load gives the same paths.

## Goal fields (`GoalField` in `Pathfinding/NavGraph.cs`)

- A `GoalField` is a Dijkstra over the region graph from the goal region (`Dist`, `Next` per region): a region-level
  flow field, cached and shared by every unit of the same graph heading to the same goal region. It records the
  `GraphVersion` it was built from.
- The cache (key = graph slot + goal region) is not saved: a field is a pure function of its graph version and goal
  region. `TrimFields` evicts the least recently used fields (`LastUsedTick`) beyond `MaxGoalFields` = 1024 or beyond
  `GoalFieldByteCap` (4 bytes per map cell, clamped to 16-64 MB; `FieldBytesOver` trims in the same tick), down to
  three quarters of both; evicted arrays are recycled into a pool bounded to a quarter of the byte cap. Eviction only
  affects speed.

## Path requests and solves (`Pathfinding/PathSystem.cs`, `Pathfinding/PathSolver.cs`, `Pathfinding/Congestion.cs`)

- **Requests** (`PathSystem`, each tick): (1) apply structure changes and rebuild the congestion table (sequential,
  below); (2) gather, in parallel per unit, units with a goal and no path, a stuck unit (`StuckTime` >= 1 s, checked
  every 10 ticks per unit) whose next waypoints enter a packed sector (`Congestion.WantsReroute`), a goal that drifted beyond tolerance, a repath request (blocked / stuck), a path
  invalidated by structures, or a partial path within `PartialRefreshDistance` 14 of its end; (3) sort by
  (first-request tick, unit index); (4) group: requests with the same graph, start block (`StartBlock` 32 cells) and
  goal block (`GoalBlock` 48 cells) share one solve, the first is the leader (full solve), the others are followers
  that splice the leader's path with line-of-sight checks (at most `MaxSplicesPerTick` 8192); failed splices are
  solved individually (deduped by exact start / goal cell). At most `MaxSolvesPerTick` = 128 solves per tick, run in
  request order in parallel batches of `SolveBatch` 64 (a tick expands at most the budget plus one batch); no new batch starts once the tick's solves expanded
  `ExpandedBudget` (`DefaultExpandedPerTick` 1,000,000) cells (`PathStats.CellBudgetTicks`). The rest (and the
  followers of a cut leader) wait, oldest first, steering straight at their goal meanwhile; (5) solve leaders, then splice followers, in
  parallel; (6) assign results sequentially in request order.
- **Path solve** (`Pathfinding/PathSolver.cs`, one `PathSolver` per worker thread via `ForThread`, results never
  depend on the thread): straight line when the goal is in sight; a blocked or unreachable goal becomes the nearest
  reachable cell; the region route comes from the cached `GoalField` and its first `MaxRouteRegions` (40) regions
  (dilated by one sector) form a corridor; octile A* inside the corridor with integer costs and deterministic
  tie-breaks; then string pulling. Long routes are solved in such windows and extended as the unit nears the window's
  end. Output `PathResult` (points, `Partial`, `ToNearest`, `Failed`), read by `PathSystem`.
- **Congestion cost** (E5, `Congestion`, the congestion maps of GAP2-17): per 16 x 16 sector the number of surface
  units with a goal and no progress for `JamStuck` 0.5 s; a sector with `Packed` 10 or more is packed and costs
  `30 x count` more. Rebuilt sequentially at the start of every `PathSystem.Run` from saved unit state (`StuckTime`,
  `HasGoal`, positions), `[NoSave]`. A solve whose goal-field route window enters a packed sector other than its
  start / goal sector runs a region A* with the penalised costs (heuristic = the field's distance, admissible; at
  most 4096 regions); a different route becomes the corridor, which skips packed sectors next to it, so the fine A*
  cannot go back through the jam. Goal fields stay pure (shared by all solves, independent of who asked first); the
  AI's route probes pass no table. Coverage keys `CongestionDetour`, `CongestionReplan`.
- Builder goals next to a structure resolve to the nearest reachable fitting cell (`PathToNearest`) and the arrive
  radius shrinks by that gap (as ships near shores).

## Movement step (`Systems/MovementSystem.cs`, `Systems/MovementSystem.Steering.cs`, `Naval/NavalMotion.cs`)

`MovementSystem` is PARALLEL and double-buffered: new positions go to `UnitStore.ScratchPos`, then are committed, so
every unit reads its neighbours' positions (and last tick's velocity / moving snapshot) from the same moment.
- **Surface units** (land, hover, amphibious, naval) follow the `PathService` waypoints with speed-dependent corner
  lookahead, brake along the remaining path length, turn-rate limited; they collide with impassable cells (axis
  sliding); stuck / blocked detection requests a repath and gives up near a crowded destination (E5: a ship near
  it that gains nothing on its goal counts as stuck: its turning circle would make it orbit the point forever).
- **Facing requests** (a unit without a move goal, in this order, the last one wins): the arrival facing of a line
  FormationMove or (E6) a box Move / AttackMove (order `Aux`, `QueueEditSystem.SteerFacing`), then a hull-aimed weapon's target (`Combat/WeaponArcs.SteerHull`, M4: the
  unit turns in place so the weapon's arc centre points at the target; it reads only its own weapon slots and the
  target's committed position).
- **Never trapped**: the step is accepted iff `Clear(new) >= min(req, Clear(here))`: a unit that already does not fit
  (left a factory, a structure built next to it, an old save) can always move to a cell that fits it at least as
  well; on a blocked cell (Clear 0) it walks out freely. Idle units that do not fit walk to the nearest fitting cell
  unless they are building from where they stand.
- **Separation** with priorities (`MovementSystem.Steering.cs`, `AddSurfacePush`, also used by the hull visitor):
  units with a goal push through idle friendly units, idle units yield sideways out of the way of moving friends; air
  units only separate from air units. The query radius is bounded by the largest mobile `Radius`. (E6 perf) The
  visitor walks the grid through `VisitNear`: the same cells in the same order, a cell wholly beyond the reach
  skipped, a unit rejected by its distance in `PathService.SepPosByEntry` (the `Sep` positions copied into the
  spatial grid's entry order by `FillSepByEntry`, sequentially, before the parallel step) before its `Sep` entry is read: results unchanged.
- **Anticipation and waiting** (E5, surface units with a goal, same visitor, reads only the `Sep` snapshot: `Dir` =
  the heading of a moving surface unit): a friend going my way (`cos > 0.7`) in my lane (lateral < 0.95 r), ahead
  along my heading + its own (never both "ahead": no mutual waits) within 1.5 caps my speed at its speed along my way
  + 2 x the gap, floored at 0.85 x my desired speed (a full stop clogs a choke: the pressure from behind breaks the
  arches at its mouth); a friend behind me pressing makes me a queue head that ignores the formation pace (it runs at
  `freeSpeed` = the group's slowest max speed). Oncoming friends and enemies: time-to-collision avoidance (GAP2-19:
  the heading bends away from the predicted closest approach, keep right); crossing friends are not anticipated
  (it doubled the overlap of crossing groups). While waiting the stuck timer runs at 0.25 x. Tunables `SteerTune`.
  Lanes (followers leaning out of the leader's wake) and a contact slide were measured and dropped: both jam a
  6-cell gap (`movebench`, below).
- **Formation pace**: a non-queued formation order to several surface units forms a group (CommandSystem calls
  `MovementSystem`); every member moves at remaining / T, T = the time the slowest member needs, so the group arrives
  together at the slowest member's speed. Other orders clear the group. A group Move / AttackMove also gets a moving
  formation (next section): its members steer to slots instead while they are near them.
- **Air** units never stop and do not path: section "Aircraft flight".
- **Channels** (`NavalMotion.HullVisitor.HeadOn`): a moving hull ahead, coming the other way (headings dot < -0.5)
  on a colliding line, makes the ship steer to its own right (both do: they pass port to port) and the higher unit
  index also brakes, so in a one-lane channel it queues. Query radius + 6 cells. Closest centers 1.53-3.91 in
  `NavalChannelTests`, no deadlock.
- An arrival (also at the nearest reachable point of an unreachable goal) is what OrderSystem uses to complete orders.

## Formations (`Orders/Formations.cs`, `Systems/MovementSystem.Formation.cs`)

(E6) A group order keeps its shape on the way, at the slowest member's pace, folds into a column through a choke and
unfolds after it, arrives together and faces the order direction (GAP2-20 "virtual entity"; Recoil's
formation front order and BAR's custom formations were read for ideas only).
- **Slots** (`Formations`, pure): `RoleRank` from categories and weapons (0 front = direct fire, 1 middle = anti-air
  only, shields, engineers, commanders, intel, unarmed, 2 back = artillery / indirect fire); `Layout` = a box of
  ceil(sqrt(2n)) columns centred on the target, rows by (rank, position along the facing, lateral position, id), each
  row spaced by its own largest radius + `Gap` 1.2; `Facing` = centroid -> target. `BoxOffsets` gives every group
  Move / AttackMove / Patrol its goals (CommandSystem; `TransportOrders` spreads drop points with it); box Moves and
  AttackMoves of non-builders face the order direction on arrival (`FacesOnArrival`, order `Aux`). The line formation
  (`FormationMoveCommand`, `QueueEditSystem.LineOffsets`) keeps its own slots and gets the same leader.
- **Virtual leader** (`FormationLeader`, one per motion layer of a new, non-queued group Move / AttackMove with 2+
  land / hover / amphibious members; ships keep their hull motion; `BeginFormation` in the command phase): it waits up
  to 20 ticks for the lead's first path (lead = the front row's most central member), copies it and moves along it at
  the group's slowest speed (`GroupPace.MinSpeed`: one pace for every layer), turning at a rate the wings can follow.
  It slows (down to `FormMinPace` 0.3) while a member that keeps up is more than `FormLagFree` 2.5 behind its slot
  (members > `FormLagIgnore` 24 away, stuck, or ahead do not count), but only once it has cleared a narrow way by its
  depth (the tail files out first). The layer leaders of one group are synced: a leader nearer its end than the
  farthest one goes at most that one's last speed x their remaining ways' ratio (`LayerSync`: UEF engineers are
  amphibious, a layer of their own). On an attack-move it holds while a member engages and counts a re-form after.
  It ends when it reached its path's end and turned: members finish on their own paths.
- **Slot steering** (`SteerToSlot`, parallel, reads only its own entries of `PathService.SlotTarget / SlotVel /
  SlotTick`, written by `UpdateFormations` sequentially after `ComputeGroupPace`): slot = leader pose + the member's
  box slot rotated by the leader heading; a member within `SlotFollowRange` 8 with line of sight steers at leader
  velocity + `SlotGain` x error, never backwards (ahead of its slot it waits, not counted as stuck); farther, it
  follows its own path with E5's steering, and when it is ahead of its slot along the leader's way it goes at
  `AheadPace` 0.8 x the leader's speed so the slot catches up (else it arrived early).
- **Column fold** (`UpdateFold`): points every 4 along the leader's path, from 3 ahead to 3 + half the width + the
  depth (at least 23), measure the free width across the path in the leader's grid; a narrower way limits the columns
  (`Cols` > 0: members leave their slots and file through on their own paths, E5's crowd steering); the box comes
  back after the leader moved its depth + 2 slots with the way wide again. Coverage events `FormationFormed`,
  `FormationColumn`, `FormationReformed`.
- Known limits (seed 1, `movebench`): the column bunches at the gap's mouth instead of a clean single file (a fold
  rank by rank is a follow-up); the box layout gives every tank of a crowd another slot than before, so
  `gap6_200` has 11 units stuck > 3 s (was 10).

## Aircraft flight (`Systems/MovementSystem.Air.cs`, `Systems/MovementSystem.Vtol.cs`, `Data/UnitBlueprint.Air.cs`)

Fixed-wing aircraft move in `MovementSystem.StepAir` (PARALLEL like the other steps, writes only its own unit; a
target's position is its committed `Pos`, its velocity the separation snapshot `PathService.Sep`, never its live
`MoveState`). `StepAir` hands VTOL transports to `StepVtol`, satellites to `StepOrbital`, gunships to `StepGunship`.
- **Roles** (E8): `UnitBlueprint.FlightRole` = the JSON field `AirRole` (enum `AirRole`) when set, else derived
  (`Auto`, the default): not an Air-layer unit = None; a VTOL carrier or the Transport category = Transport; the
  Gunship category = Gunship; the Bomber category or a bomb weapon (Ballistic, MuzzleVelocity 0) = Bomber (the
  fighter-bombers too: runs on ground targets, passes on air targets); anything else (fighters, scouts) = Fighter.
  Data sets it only where the derivation is wrong (no unit today). Never by unit id.
- **Turn radius**: `MinTurnRadius` = MaxSpeed / turn rate (rad/s), at least 1 (wide bomber turns follow from the
  data); the idle orbit radius `OrbitRadius` = 1.25 × 0.8 MaxSpeed / turn rate, at least 3.
- **What it attacks** (`AirTarget`): the front Attack order's target (its position while the army sees it, else the
  order's last known position; attack-ground = the point), NOT the weapon's target, which targeting drops out of
  range while a run flies past; else an engaged weapon target while the movement goal is within 4 of it (attack-move /
  patrol chase, the idle chase of `IdleAirEngage`); bombers prefer their bomb's target, gunships a ground weapon's. A
  move order past an enemy keeps flying to its destination.
- **Bomber runs** (`AttackRun`, `MoveState.AirPhase` 0 approach / 1 overshoot / 2 turn back), at full speed: steer at
  the target led by its velocity (flight time, at most 3 s); the bomb drops when its free-fall impact fits
  (`WeaponSystem.UpdateBomb`); once the target is behind (or inside the turn circle more than ~45° off the nose) fly
  straight on until `BomberRunLength` = 2.5 turn radii + the forward travel of a falling bomb, then turn at the turn
  rate until the target is within ~14° of the nose: the next run is straight when it drops. No orbit over the target.
- **Fighter passes**: the same phases (a bomber on an air target too): intercept with lead, overshoot, break
  `FighterBreakRadii` 2 turn radii past the target, turn back. Not attacking: fly to the goal, then orbit it.
- **Gunships** (`StepGunship`): the VTOL braking profile with three hold points. Attacking: a point on the standoff
  ring (`GunshipStandoff` = 0.6 × the shortest ground weapon range, at least 3) 0.5 rad ahead in `OrbitDir`, nose on
  the target, `GunshipCircleSpeedFraction` 0.35 × MaxSpeed (at least 1.5) on the ring (`AirPhase` 3 = circling, within
  25 % of the ring). A move goal: the goal (arrives within its arrive radius). Idle: hovers over `OrbitCenter`.
- **Air groups**: `AssignGroup` gives the aircraft of a formation order (every non-queued Move / AttackMove / Patrol
  to several units, the AI's too) except VTOL transports their own group id, allocated after the surface group's;
  `ComputeGroupPace` (sequential) gives T = the slowest member's time; a grouped aircraft flies to its goal at
  remaining / T, at least max(0.5 × its own top speed, 0.5 × the slowest member's speed), so the group arrives together.
- **Altitude layers**: altitude eases (max(4, Altitude / 2) per second) to surface + `Movement.Altitude` +
  `AltitudeOffset`: fighters +1.5 above bombers (gunships fly low by data), -0.5 / 0 / +0.5 by unit index so a group
  is not one dot. No terrain collision.
- Coverage: `BomberRunTurn`, `FighterPass`, `GunshipCircle`, `AirGroupFormed`; scenario `bomber_run` (since U4 the only guard of `FighterPass`: the standard matrix has no fighter pass at FAF numbers).
- Saved: `MoveState.AirPhase` (a byte; 0 = approach in older saves).
- Sources (rules only, no code): Recoil `StrafeAirMoveType` (turn radius proportional to speed, overshoot near the
  goal, fighters lead), `HoverAirMoveType` FLY_ATTACKING (circle points around the target), BAR
  `unit_airunitsturnradius` (wide bomber turns). SC1 / FAF numbers (break distance, standoff) are not verified.

## Orbital flight (`Systems/MovementSystem.Orbital.cs`)

Satellites (`MotionLayer.Orbital`) move in `MovementSystem.StepOrbital` (PARALLEL like the other steps, writes only
its own unit); `StepAir` hands them over, so fixed-wing aircraft keep their own code (they circle, satellites do not).
- **No pathing, no separation**: every cell is passable (`Terrain.CanTraverse`, `PathService.Fits` / `CanStand` / `CanReach`,
  `PathSystem` skips the layer), the separation table gives them `KindNone`, and they are not grouped into
  formations (`Groupable`). Only `Terrain.Clamp` (the map edge) limits them.
- **Hover**: the hold point is the goal while the unit has one, else `MoveState.OrbitCenter` (the last goal, or the
  home an idle chase returns to, `IdleAirEngage`). It flies straight at it with a braking profile (desired speed
  min(MaxSpeed, √(2·a·d), d / dt); the velocity changes by at most Acceleration × dt per tick) and stops over it: no
  circling. It `Arrive`s when within the goal's arrive radius (at least 0.5) and then settles over the goal.
- **Attack**: once an engaged weapon target (a unit, or an attack-ground point) is within `OrbitalHoldRangeFraction`
  0.5 × that weapon's range on the ground plane, it stops where it is (hold point = its position; a chase goal on
  that target counts as reached), so it hovers with the target well inside range (Novax beam: 6 of 12).
- **Facing**: it turns (TurnRate) toward its weapon target, else toward its velocity while moving, else keeps its
  heading. `UnitFlags.Moving` only while its speed is above 0.05.
- **Altitude**: `Movement.Altitude` is ABSOLUTE (not above the ground): target height = max(Altitude, surface +
  `OrbitalMinClearance` 15), climb / descent `OrbitalClimbRate` 6 /s. `SimWorld.SpawnUnit` puts a complete one at
  that height at once; an unfinished one sits on its center's pad and climbs once complete.
- Novax satellite: speed 6, acceleration 3, turn rate 60, altitude 38.

## Saved state

- Unit paths are saved; grids, graphs, goal fields and the diff scratch are `[NoSave]`: `AfterLoad` always calls
  `EnsureGrids`, which rebuilds them from terrain + occupancy. Saved nav state: `_navBuilt`, `_gridVersion` (each
  grid slot's `NavGrid.Version`, restored after the rebuild: units compare `MoveState.PathNavVersion` with it) and the
  occupancy change log (`OccupancyGrid.TrackChanges`, `ChangeRects`, `ChangeOld`). A load with pending log entries
  undoes them, builds from the cells as the nav data last saw them and puts the cells back, so the next `UpdateNav`
  applies them as the uninterrupted game does (`NavSetupTests.SaveMidGameLoadsWithRebuiltNavAndStaysInSync`).
- `PathService.NavFormat` (saved int, `CurrentNavFormat` = 2; a save without the field reads 0): another format
  resets the nav state and the unit paths (units re-path). Saves before E2 still hold their graphs: they are read and
  dropped (the portal struct is now `Port`, so the old `NavGraph+Portal` reads as a type that no longer exists).
- The congestion table (`Congestion`, per-world `ConditionalWeakTable`) is `[NoSave]`: rebuilt from saved unit state
  before every use (first thing in `PathSystem.Run`), so a load solves as the uninterrupted game (`CongestionTests`).
- (E6) `PathService.Formations` (the `FormationLeader` list: plain fields, saved) moves on after a load as the
  uninterrupted game (`FormationTests.AFormationSavedMidMoveLoadsIntoTheSameGame`); a save without it loads an empty
  list (`AfterLoad`: its groups move as pace groups). The per-unit slot arrays are `[NoSave]`, rewritten every tick.
- A `[NoSave]` tunable with a non-zero default keeps the default in a getter (`ExpandedBudget`): a load does not run
  field initialisers, the field reads 0.

## Tests

- `PathClearanceTests` (requirement values and cap, gaps, Fatboy/battleship not pushed into a cliff/shore,
  slope walker vs tank, slope classes, nav-format reset, save/load 1 + 4 threads), `NavalChannelTests` (5 channels),
  `NovaxTests` (Move, Attack, idle engage, climb, `TheSatelliteHoldsPositionOverItsGoal`: < 0.5 drift over 50 ticks),
  `AirFlightTests` (roles, a bomber's two separate runs on a structure, a gunship on its ring for 20 s, two fighter
  trios exchange passes, an air group arrives together, altitude layers),
  `StationNovaxStateTests`.
- (E5) `CrowdSteeringTests` (head-on tanks pass without touching, a faster tank behind a slower friend follows
  instead of pushing, 200 tanks through a 6-cell gap beat main's numbers), `CongestionTests` (jammed units make a packed sector, a packed choke sends a later solve through the second
  gap, save / load same hash), `MoveBenchTests` (the overlap metric, a free twin passes every unit, a gap slows a crowd but all get through), scenario `choke_crowd` (50 + 50 tanks
  head-on through a 6-cell gap). `Rts.Bench -- movebench <scenario|all> [--seed N] [--diag]` (`Testing/MoveBench.cs`
  scenarios with free-flow twins, `tools/Rts.Bench/MoveBench.cs` targets; code setups because the A2 format cannot
  carve a wall with a gap into the terrain): gap 6 / 12 cells x 50 / 200 tanks, crossing groups, a column through an
  idle blob, a base exit, ships in a strait, two gaps; per scenario t90, ratio to free flow, overlap-seconds, units
  stuck > 3 s, repaths, units through the second gap. Main before E5 -> E5 (seed 1): gap6_200 ratio 0.82 -> 0.93,
  overlap 3529 -> 2335, stuck 10 -> 8 (targets 0.80 / 1764 / 0: overlap and stuck missed, exit 1); twogap_200 alt 13
  (target 14: no sector ever packs, missed); every other scenario better or equal.
- (E6) `FormationTests` (role ranks, rows by role, row spacing by each row's radius, arrival facing, a box on open
  ground: slot error <= 1.5, arrival spread <= 2 s; a box through a 6-cell gap folds and re-forms within 10 s; a save
  mid-move = the same hash), scenario `formations` (a mixed box, 30 tanks through a 6-cell gap, an attack-move that
  re-forms). Movebench `box_open` / `box_gap6` (40 mixed UEF units: tanks, artillery, mobile AA, engineers, moved 100
  cells; targets slot error 1.5 cells, arrival spread 2 s, re-formed 10 s after the unfold), seed 1: box_open slot
  error 0.29, spread 1.3 s; box_gap6 0.79, 1.7 s, re-formed 5.0 s. Free twins of the crowd scenarios got slower
  (200 tanks t90 19.0 -> 21.1 s: members ahead of their slot wait for it); the walled runs are unchanged.
