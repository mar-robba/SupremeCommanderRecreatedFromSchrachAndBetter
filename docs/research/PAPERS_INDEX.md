# Papers index — every PDF, section by section, with page numbers

Companion of [INDEX.md](INDEX.md) (start there: topic → sources). This file lists, for each PDF in `papers/`, its sections and
the **PDF page** where each starts, so an agent reads only the pages it needs. The catalogue with "why it matters here" is
[README.md](README.md); this file does not repeat it.

**How to read a part.** From `docs/research/`: `pdftotext -f FIRST -l LAST -layout papers/FILE.pdf -`. Page numbers here are
PDF pages (1 = first page of the file), not the page numbers printed in the book. A Game AI Pro chapter starts with its own
contents list on page 1.

**How this was made (2026-11-15, session 27adce04).** Section titles and pages were extracted from the text of each PDF
(`pdftotext`, headings matched by pattern, then checked by eye); the "Keys" lines come from those headings and the abstracts.
The papers were **not read in full**: whoever reads one and finds a line wrong corrects it here. A new PDF gets an entry in the
same shape (and a row in README.md and in the INDEX.md topic table).

Entry shape: **file** — authors, year, source · pages · Keys: words to search for · Sections: `page title` · Ours: the area doc
it informs.

## Pathfinding

**`pathfinding-flow-field-tiles-emerson-2013.pdf`** — E. Emerson, Game AI Pro 1 ch. 23 (Supreme Commander 2 movement) · 10 p
- Keys: sectors/tiles, cost field, integration field, flow field, line-of-sight pass, integrator, flow-field cache, cost stamps,
  movement types, island fields (connectivity), steering on flow fields, CPU footprint.
- Sections: 1 Introduction, Motivation · 2 World Layout, The Three Field Types (2 Cost, 3 Integration, 3 Flow) · 4 Path
  Requests, The Integrator (4 reset, 4 line-of-sight pass, 5 cost integration pass, 6 flow field pass) · 7 Flow Field Cache,
  Supporting Dynamic Environments and Queries · 8 Cost Stamp Support, Source Cost Data, Different Movement Types · 9 Steering
  with Flow Fields, Walls and Physics, Island Fields, Minimizing CPU Footprint · 10 Future Work, Conclusion.
- Ours: [pathing](../architecture/pathing.md) (cached region goal fields are a cousin of this design).

**`pathfinding-dhpa-shpa-kring-2010.pdf`** — Kring, Champandard, Samarin, AIIDE 2010 · 6 p
- Keys: hierarchical A* in dynamic worlds, cluster rebuild cost, DHPA* (cached intra-cluster paths), SHPA* (smaller memory),
  dynamic performance metric.
- Sections: 1 Abstract, Introduction · 2 Algorithms: DHPA* search, DHPA* build · 3 SHPA* build, SHPA* search, shared
  properties · 4 Dynamic performance metric, Empirical evaluation · 5 Conclusions and future work · 6 result plots (total /
  search / build time), references.
- Ours: [pathing](../architecture/pathing.md) (buildings appearing and dying on top of the region graph).

**`pathfinding-hpa-enhancements-jansen-buro-2007.pdf`** — Jansen, Buro, AIIDE 2007 · 4 p
- Keys: HPA* abstraction, faster path smoothing, lazy edge-weight computation, Dijkstra instead of repeated A* for inter-edge
  costs, sector sizes 5/10/20.
- Sections: 1 Introduction, Faster Path Smoothing · 2 Lazy Edge Weight Computation, Dijkstra's algorithm · 3 A* path length
  results · 4 results by sector size, Conclusion and Future Work.
- Ours: [pathing](../architecture/pathing.md) (string pulling, region graph build).

**`game-ai-pro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf`** — Game AI Pro 1 ch. 17 · 12 p
- Keys: precomputed all-pairs paths (Roy-Floyd-Warshall) and their compression, optimal vs suboptimal search, preallocation,
  overestimated heuristic, open-list sorting, no backtracking, successor caching, bad ideas (simultaneous and bidirectional
  searches).
- Sections: 1 Introduction · 2 Orders of magnitude, #1 high-quality heuristics (2 precompute every path, 4 lossless and lossy
  compression) · 5 #2 optimal search · 6 #3 preallocate memory · 7 #4 overestimating the heuristic · 8 #5 better heuristics,
  #6 open list sorting · 9 #7 don't backtrack, #8 caching successors, bad ideas (9 simultaneous searches, 10 bidirectional) ·
  10 Conclusion.
- Ours: [pathing](../architecture/pathing.md) (per-tick solve cap, request budget).

**`game-ai-pro/GameAIPro_Chapter18_Choosing_a_Search_Space_Representation.pdf`** — Game AI Pro 1 ch. 18 · 6 p
- Keys: grid vs waypoint graph vs navigation mesh; memory, path quality, dynamic changes.
- Sections: 1 Introduction · 2 Tasks · 3 Grids · 4 Waypoint Graphs, Navigation Meshes · 5 Conclusion.
- Ours: [pathing](../architecture/pathing.md) (`NavGrid`).

**`game-ai-pro/GameAIPro2_Chapter14_JPS_Plus_An_Extreme_A_Star_Speed_Optimization_for_Static_Uniform_Cost_Grids.pdf`** — Game AI
Pro 2 ch. 14 · 13 p
- Keys: jump point search, pruning, forced neighbours, primary / straight / diagonal jump points, wall distances, map
  preprocessing, uniform-cost static grid only.
- Sections: 1 Introduction · 2 Pruning Strategy · 3 Forced Neighbors · 4 Jump Points (4 primary, 4 straight, 6 diagonal) ·
  6 Wall Distances · 7 Map Preprocess Implementation · 9 Runtime Implementation · 12 Conclusion.
- Ours: [pathing](../architecture/pathing.md) (only for the static part of the map; our cells have slope costs).

**`game-ai-pro/GameAIPro3_Chapter22_Faster_A_Star_with_Goal_Bounding.pdf`** — Game AI Pro 3 ch. 22 · 8 p
- Keys: goal bounding, per-edge bounding boxes precomputed with Dijkstra, pruning, combined with JPS+.
- Sections: 1 Introduction, goal-bounding constraints · 3 Concept · 4 Runtime · 5 Precomputation · 7 Empirical Results,
  goal bounding + JPS+, similarities to previous algorithms · 8 Conclusion.
- Ours: [pathing](../architecture/pathing.md) (corridor A* speed-up on static terrain).

**`game-ai-pro/GameAIPro3_Chapter23_Faster_Dijkstra_Search_on_Uniform_Cost_Grids.pdf`** — Game AI Pro 3 ch. 23 · 6 p
- Keys: canonical ordering of grid paths, JPS decomposed, canonical Dijkstra (fast full-map distance fields).
- Sections: 1 Introduction, Decomposing JPS · 2 Canonical ordering of paths · 3 JPS and canonical orderings, Canonical
  Dijkstra · 6 Performance, Conclusion.
- Ours: [pathing](../architecture/pathing.md) (computing region goal fields).

## Crowds, steering, collision avoidance, formations

**`crowds-continuum-crowds-treuille-2006.pdf`** — Treuille, Cooper, Popović, SIGGRAPH 2006 · 9 p
- Keys: crowd as a continuum, density field, discomfort, speed field, unit cost, dynamic potential field (eikonal / fast
  marching), crowd advection, minimum distance enforcement, groups sharing a goal.
- Sections: 1 Abstract, Introduction · 2 Related Work · 3 The Governing Equations · 4 Optimal path computation (path length,
  time, discomfort, speed) · 5 Models of the future, Implementation (density conversion, unit cost) · 6 Dynamic potential
  field construction, crowd advection, minimum distance enforcement · 7 Results · 8 Discussion and future work · 9 References.
- Ours: [pathing](../architecture/pathing.md) (big blobs, formations).

**`collision-avoidance-orca-vandenberg-2011.pdf`** — van den Berg, Guy, Lin, Manocha, "Reciprocal n-body Collision Avoidance"
(ORCA), 2011 · 16 p
- Keys: velocity obstacle, reciprocal avoidance, ORCA half-planes, linear programming (2D and 3D LP), optimisation velocity,
  densely packed agents, static obstacles.
- Sections: 1 Introduction · 3 Previous Work · 4 Problem Definition, Reciprocal Collision Avoidance (4 preliminaries, 6 ORCA) ·
  8 n-body collision avoidance: basic approach · 10 choosing the optimisation velocity · 11 densely packed conditions · 12 static obstacles
  · 13 Experimental Results · 15 Conclusion, References.
- Ours: [pathing](../architecture/pathing.md) (separation is a priority push today). A lockstep version needs the deterministic
  maths of [core](../architecture/core.md).

**`game-ai-pro/GameAIPro3_Chapter19_RVO_and_ORCA_How_They_Really_Work.pdf`** — Game AI Pro 3 ch. 19 · 12 p
- Keys: RVO history and guarantees, sidedness, ORCA in practice, cornering, gradient methods, weights, substepping, time
  horizons, progress penalties, energy minimisation, building a practical system.
- Sections: 1 Introduction · 2 History, introducing RVO · 3 Examining RVO's guarantees · 5 States, solutions and sidedness ·
  6 ORCA · 7 Cornering · 8 Gradient methods revisited (8 weights, 8 substepping, 9 time horizons) · 10 Progress and penalties
  (10 sidedness back in, 11 energy minimisation) · 11 Putting it all together · 12 Conclusion.
- Ours: [pathing](../architecture/pathing.md). Read this before the ORCA paper.

**`game-ai-pro/GameAIPro2_Chapter19_Guide_to_Anticipatory_Collision_Avoidance.pdf`** — Game AI Pro 2 ch. 19 · 14 p
- Keys: time to collision, time horizon, avoidance force, agent forces, parameter tuning, guaranteed avoidance, herding.
- Sections: 1 Introduction · 2 Key Concepts (2 agent state, 3 predicting collisions: time to collision, 4 time horizon) ·
  5 Prototype Implementation (5 agent forces, 6 avoidance force, 8 runtime performance, 8 parameter tuning) · 9 Advanced
  Approaches (9 human motion, 10 guaranteed collision avoidance, 13 herding) · 14 Conclusion.
- Ours: [pathing](../architecture/pathing.md), [naval](../architecture/naval.md) (collisions between big ships, owner's notes).

**`game-ai-pro/GameAIPro2_Chapter18_Context_Steering_Behavior-Driven_Steering_at_the_Macro_Scale.pdf`** — Game AI Pro 2 ch. 18 ·
11 p
- Keys: context maps (interest / danger slots), chase and avoid behaviours, combining and parsing maps, subslot movement,
  racing-line example, post-processing, optimisations; no solver.
- Sections: 1 Introduction · 2 When steering behaviors go bad (3 flocks vs groups, 3 lack of context) · 4 Toward why, not how,
  context maps · 5 Context maps by example (5 chase, 5 avoid, 6 combining and parsing, 7 subslot movement) · 7 Racing with
  context (7-9: coordinates, racing line, avoid, drafting, processing) · 10 Advanced techniques (post-processing,
  optimisations) · 11 Conclusion.
- Ours: [pathing](../architecture/pathing.md) (vehicles with turn limits; easier to keep deterministic than ORCA).

**`game-ai-pro/GameAIPro2_Chapter17_Advanced_Techniques_for_Robust_Efficient_Crowds.pdf`** — Game AI Pro 2 ch. 17 · 9 p
- Keys: congestion maps, path planning aware of crowd density, path smoothing, flow fields with congestion and Theta*,
  benefits / drawbacks, performance.
- Sections: 1 Introduction · 2 Pathfinding's utopian worldview · 3 Congestion map approach, augmenting path planning with
  congestion maps · 5 Path smoothing, flow fields with congestion maps and Theta* · 6 Current alternatives · 7 Benefits,
  Drawbacks, Performance considerations · 8 Future work, Conclusion.
- Ours: [pathing](../architecture/pathing.md) (army traffic jams at chokepoints).

**`game-ai-pro/GameAIPro2_Chapter20_Hierarchical_Architecture_for_Group_Navigation_Behaviors.pdf`** — Game AI Pro 2 ch. 20 · 15 p
- Keys: flocks, formations, social groups, navigation pipeline, leader vs virtual group entity, hierarchical entities, boids,
  slot assignment, formation following, group collision avoidance, velocity correction, formation adaptation.
- Sections: 1 Introduction · 2 Group navigation (2 flocks, 2 formations, 3 social groups) · 4 Navigation pipeline architecture
  · 6 Group-to-members model (6 leader, 6 virtual group entity, 7 hierarchical entity) · 8 Pathfinding · 9 Emergent group
  structure (boids) · 10 Choreographed formations (10 design, 11 slot assignment, 12 autonomous following) · 13 Group
  collision avoidance (velocity correction, formation adaptation) · 14 Conclusion.
- Ours: [pathing](../architecture/pathing.md), [orders](../architecture/orders.md) (formation members splice a leader path).

**`game-ai-pro/GameAIPro_Chapter21_Techniques_for_Formation_Movement_Using_Steering_Circles.pdf`** — Game AI Pro 1 ch. 21 · 7 p
- Keys: formation paths with minimum turning radius, steering circles, tangent points (c1, c2, exit / enter), points along
  the path.
- Sections: 1 Introduction, Generate the path · 2 calculating c1 and c2 · 3 calculating c1_exit and c2_enter · 5 points along
  the path, Navigate the formation · 6 The demo · 7 Conclusion.
- Ours: [pathing](../architecture/pathing.md), [naval](../architecture/naval.md) (ships, big experimentals).

## Multiplayer, lockstep, determinism

**`network-lockstep-aoe-1500-archers-2001.pdf`** — Bettner, Terrano, "1500 Archers on a 28.8", GDC 2001 (Gamasutra print) · 18 p
(no section headings in the print; topics by page)
- Keys: simultaneous simulation, communications turns, turn length tuned to latency, speed control, "Turn Done" messages,
  out-of-sync checksums, sync bugs, command metering, testing on modems, peer topology, sync logging (`syncRandCode`),
  synchronous console commands.
- Pages: 1-2 Age of Empires engine and goals · 3-5 simultaneous simulation, communications turns, speed control · 6 turn length
  vs latency, out-of-sync · 7 checksums and how desyncs were traced · 8-9 metering, lessons learned · 10 testing on real
  connections, debugging · 11 RTS3 multiplayer goals · 12-13 RTS3 communications architecture, peer topology · 14-16 network
  library layers (BANG!), time sync · 16-17 sync debugging tools, sync calls, synchronous console commands.
- Ours: [multiplayer](../architecture/multiplayer.md) (`Lockstep/LockstepHooks.cs`), [persistence](../architecture/persistence.md)
  (replays are command lists).

**`network-deterministic-lockstep-mieschke.pdf`** — P. Mieschke, Stuttgart Media University · 10 p
- Keys: deterministic lockstep vs state synchronisation vs snapshot interpolation, OSI model, architecture model,
  hot-join / reconnect, lockstep + snapshot-interpolation hybrid, UDP packet evaluation.
- Sections: 1 I. Introduction (scientific question) · 2 contributions, II. Related work, III. State synchronisation overview
  · 3 IV. Implementation (3 OSI model integration, 4 architecture model, 6 hot-join / reconnect, 7 lockstep + snapshot
  interpolation hybrid) · 7 V. Evaluation (7 packets, 7 setup, 8 results) · 9 VI. Conclusion · 10 References.
- Ours: [multiplayer](../architecture/multiplayer.md) (reconnect G37: page 6).

**`determinism-cross-platform-frontier-gdc2024.pdf`** — B. Pollard (Frontier), GDC 2024 slides (Realms of Ruin) · 53 slides,
little text
- Keys: why determinism (network, replays, anti-cheat), desyncs, component compiler and reflection to protect programmers,
  deterministic parallelism (schedule graph), random numbers per system, floating point (no quantising), data model
  differences, evaluation order, padding bytes (the most common desync), desync detector, dedicated server, latency,
  redundant retransmission, command buffering, rollback (future), beta and release post-mortems.
- Slides: 2 outline · 6-10 why determinism, network sync, replays, anti-cheat, desync considerations · 12-23 protecting the
  programmer (component compiler 17, reflection 19, template metaprogramming 21) · 24-28 parallelism and the schedule graph ·
  29-30 random numbers · 32-37 floating point, data model, evaluation order, padding bytes · 38-39 tooling, desync detector ·
  41-45 dedicated server, latency, redundant retransmission, buffering, rollback · 47-50 post-mortems · 51 key takeaways.
- Ours: [core](../architecture/core.md) (float determinism review, `GoldenStateHash`), [multiplayer](../architecture/multiplayer.md).

## Skirmish AI

The AI is back in the plan since 2026-11-16 (WORKFLOW "Owner decisions"; ROADMAP2 track A, modules A8-A13): these are
the papers for those modules.

**`game-ai-pro/GameAIPro3_Chapter25_Combat_Outcome_Prediction_for_Real-Time_Strategy_Games.pdf`** — Game AI Pro 3 ch. 25 · 8 p
- Keys: engagement decision, scripted behaviour vs simulation, Lanchester attrition models (linear / square laws), strength
  values chosen or learned, logistic regression.
- Sections: 1 Introduction · 2 The engagement decision (scripted, simulations) · 3 Lanchester's attrition models · 4 model
  parameters (4 choosing strength values, 5 learning them, 6 logistic regression) · 7 Experiments, Conclusions.
- Ours: [ai](../architecture/ai.md); also usable for balance checks with `Rts.Bench -- duel`.

**`game-ai-pro/GameAIPro2_Chapter30_Modular_Tactical_Influence_Maps.pdf`** — Game AI Pro 2 ch. 30 · 22 p
- Keys: influence map, propagation, base maps, templates, working maps, map combinations, targeting, positioning, area-of-effect
  target, safer spot, nearest battlefront.
- Sections: 1 Introduction · 2 Influence map overview · 6 Propagation · 7 Architecture (7 base map structure, 8 types of base
  maps, 8 templates, 10 working maps) · 11 Population of map data · 12 Information retrieval (12 values at a point, 12
  combinations, 13 special functions) · 14 Usage (14 information, 15 targeting, 18 positioning) · 19 Examples (20 AoE attack
  location, 20 safer spot, 20 nearest battlefront) · 22 Conclusion.
- Ours: [ai](../architecture/ai.md) (threat maps).

**`game-ai-pro/GameAIPro2_Chapter29_Escaping_the_Grid_Infinite-Resolution_Influence_Mapping.pdf`** — Game AI Pro 2 ch. 29 · 16 p
- Keys: point-based influence, fast queries, temporal propagation, obstacles and topologies, optimisation queries, 3D.
- Sections: 1 Introduction · 2 Influence mapping · 3 Limitations · 4 Point-based influence · 5 Making queries fast · 7 Temporal
  influence propagation · 9 Obstacles and nontrivial topologies · 10 Optimization queries · 13 Third dimension · 14 Example
  implementation, Suitability (source density, query density, update frequency, precision) · 15 Conclusion.
- Ours: [ai](../architecture/ai.md).

**`game-ai-pro/GameAIPro2_Chapter31_Spatial_Reasoning_for_Strategic_Decision_Making.pdf`** — Game AI Pro 2 ch. 31 · 24 p
- Keys: region generation, scouting, attack places, unit positions, region path caching, distance estimates, chokepoints and
  cul-de-sacs, influence propagation, force estimates per region, borders, scent of death, high-traffic areas, avenues of
  approach, flanking, attackable obstacles, counterattacks.
- Sections: 1 Introduction · 2 Spatial partitioning (3 region generation) · 5 Working with regions (6 scout, 6 attack, 6 unit
  positions, 7 path planning, 7 distance estimates, 8 region path caching, 9 cul-de-sacs and chokepoints) · 11 Influence maps
  (11 basics, 13 propagation, 14 force estimates, 16 illusion of intelligence, 17 borders) · 19 Spatial characteristics (19
  scent of death, 19 high-traffic, 19 avenues of approach, 21 flanking, 21 attackable obstacles, 22 counterattacks) · 23
  Conclusion.
- Ours: [ai](../architecture/ai.md), [map](../architecture/map.md) (chokepoint analysis of generated maps).

**`rts-combat-model-based-heuristic-search-churchill-2017.pdf`** — Churchill, Lin, Synnaeve, AIIDE-17 workshop · 7 p
- Keys: unit micro scripts, SparCraft combat simulator, Portfolio Greedy Search (PGS), StarCraft interface (TorchCraft), deep
  RL player, combat scenarios.
- Sections: 1 Introduction and background, RTS unit micro scripts · 2 SparCraft simulator, PGS, StarCraft engine interface ·
  3 Deep RL player, combat scenarios · 4 Results and discussion (experiments 1-2) · 6 Experiment 3, Conclusion and future work.
- Ours: [ai](../architecture/ai.md), [combat](../architecture/combat.md).

**`rts-combat-fast-random-genetic-search-clark-2017.pdf`** — Clark, Fleshner, AIIDE-17 · 7 p
- Keys: static vs dynamic AI, Portfolio Greedy Search baseline, Fast Random Genetic Search (FRGS), large-scale combat, search
  parameters, SparCraft scenarios.
- Sections: 1 Introduction and background, Related work · 2 Static AI, Dynamic AI · 3 Portfolio Greedy Search, Fast Random
  Genetic Search · 5 Search parameters, experiments, SparCraft scenarios and units · 6 Conclusion and future work.
- Ours: [ai](../architecture/ai.md).

**`game-ai-pro/GameAIPro3_Chapter30_Hierarchical_Portfolio_Search_in_Prismata.pdf`** — Game AI Pro 3 ch. 30 · 8 p
- Keys: AI design goals, hierarchical portfolio search (HPS), portfolio of scripts, state evaluation, difficulty settings.
- Sections: 1 Introduction · 2 AI design goals, Prismata gameplay overview · 3 HPS (3 components, 4 portfolio creation, 5 state
  evaluation, 5 algorithm, 6 difficulty settings) · 7 Evaluation of playing strength · 8 Conclusion.
- Ours: [ai](../architecture/ai.md).

**`game-ai-pro/GameAIPro3_Chapter28_Pitfalls_and_Solutions_When_Using_Monte_Carlo_Tree_Search_for_Strategy_and_Tactical_Games.pdf`**
— Game AI Pro 3 ch. 28 · 12 p
- Keys: MCTS in strategy games, restructuring the search space, expansion order, partial results, pruning action sets,
  iterator-based expansion, abstract simulation, backpropagation, selection.
- Sections: 1 Introduction · 3 The problem · 4 Expansion (4 restructure the search space, 5 expansion order, 7 partial
  results, 7 pruning, 7 iterator-based) · 8 Simulation (better information, abstract simulation) · 9 Backpropagation,
  Selection · 11 Conclusion.
- Ours: [ai](../architecture/ai.md).

**`game-ai-pro/GameAIPro2_Chapter25_Monte_Carlo_Tree_Search_and_Related_Algorithms_for_Games.pdf`** — Game AI Pro 2 ch. 25 · 17 p
- Keys: multi-armed bandits, online UCB1, regret matching, offline UCB1, UCT, implementation details, enhancements.
- Sections: 1 Introduction, Background · 2 Online UCB1 (4 applying to games) · 6 Regret matching (7 applying) · 9 Offline UCB1 ·
  12 UCT (15 implementation details, 15 enhancements, 16 applying) · 16 Conclusion.
- Ours: [ai](../architecture/ai.md).

**`game-ai-pro/GameAIPro_Chapter09_An_Introduction_to_Utility_Theory.pdf`** — Game AI Pro 1 ch. 9 · 14 p
- Keys: utility vs value, normalised scores, maximum expected utility, decision factors, response curves (linear, quadratic,
  logistic, piecewise linear), picking an action, inertia.
- Sections: 1 Introduction, Utility · 2 consistent scores, maximum expected utility · 3 Decision factors · 4 Calculating utility
  (5 linear, 5 quadratic, 6 logistic, 7 piecewise linear) · 8 Picking an action · 10 Inertia, Demo (10 decision factors, 13
  decision making and gameplay) · 13 Conclusion.
- Ours: [ai](../architecture/ai.md).

**`game-ai-pro/GameAIPro3_Chapter13_Choosing_Effective_Utility-Based_Considerations.pdf`** — Game AI Pro 3 ch. 13 · 12 p
- Keys: considerations, tactical movement (evade danger), skill selection, response curves, interleaving decision scores.
- Sections: 1 Introduction · 2 Architecture · 3 Tactical movement (3 evade dangerous areas, 4 melee when invisible) · 5 Skill
  selection (5 charge, 6 side and rear attacks) · 7 Guiding principles (8 inputs, 9 response curves, 10 interleaving scores) ·
  11 Choosing effective considerations · 12 Conclusion.
- Ours: [ai](../architecture/ai.md).

**`game-ai-pro/GameAIPro_Chapter12_Exploring_HTN_Planners_through_Example.pdf`** — Game AI Pro 1 ch. 12 · 19 p
- Keys: hierarchical task network, world state, sensors, primitive / compound tasks, domain, plan runner, recursion, world
  changes not caused by tasks, higher-priority plans, simultaneous behaviours, partial plans.
- Sections: 1 Introduction · 2 Building blocks (2 world state, 4 sensors, 4 primitive tasks, 5 compound tasks) · 6 Putting
  together a domain · 7 Finding a plan · 8 Running the plan · 9 Recursion · 10 World-state changes not controlled by tasks ·
  12 Higher-priority plans · 15 Simultaneous behaviours · 17 Partial plans · 19 Conclusion.
- Ours: [ai](../architecture/ai.md) (build orders as tasks).

**`game-ai-pro/GameAIPro_Chapter13_Hierarchical_Plan-Space_Planning_for_Multi-unit_Combat_Maneuvers.pdf`** — Game AI Pro 1 ch. 13
· 15 p
- Keys: planning for multiple units, hierarchical plan-space planning, A* through plan space, plan of tasks, planner methods,
  efficiency.
- Sections: 1 Introduction · 2 Planning for multiple units · 4 Hierarchical planning in plan-space: the ingredients, Planner
  main loop (A* through plan-space) · 5 A plan of tasks · 7 Planner methods · 10 Plan-space · 12 Making planning more efficient
  · 14 Conclusion, Future work.
- Ours: [ai](../architecture/ai.md).

## Performance, level of detail, scale

**`game-ai-pro/GameAIPro3_Chapter34_1000_NPCs_at_60_FPS.pdf`** — Game AI Pro 3 ch. 34 · 8 p
- Keys: action selection (propositional planner, then daily scripts), action queues, open-loop action performance, pathfinding
  over a simplified model.
- Sections: 1 Introduction, about the game · 3 Action selection (3 propositional planner, 4 daily scripts) · 6 Action
  performance (6 action queues, 7 pathfinding over a simplified model) · 8 Conclusions.
- Ours: [core](../architecture/core.md) (performance), [pathing](../architecture/pathing.md).

**`game-ai-pro/GameAIPro_Chapter14_Phenomenal_AI_Level-of-Detail_Control_with_the_LOD_Trader.pdf`** — Game AI Pro 1 ch. 14 · 16 p
- Keys: AI level of detail, criticality and probability, observability, attention, memory, return time, cost models, LOD
  trader, expansion queue, pruning, heuristics, multiple resources.
- Sections: 1 Introduction · 2 Defining the problem (3 X-space) · 4 Criticality and probability · 5 Modeling criticality (5
  observability, 6 attention, 7 memory, return time, duration, costs) · 7 LODs and BIRs · 8 The LOD trader (9 multiple
  features, 11 expansion queue, 12 pruning, 12 heuristic, 13 multiple resources, 14 putting it together, 14 extensions) · 15
  In practice · 16 Conclusions.
- Ours: [core](../architecture/core.md) (spending sim time where it matters; the sim must stay deterministic, so any LOD there
  must not depend on the camera).

## Rendering

**`rendering-cdlod-terrain-strugar-2010.pdf`** — F. Strugar, "CDLOD", 2010 · 15 p
- Keys: continuous distance-dependent LOD, LOD function, morph between levels in the vertex shader, quadtree node selection, LOD
  distances and morph areas, streaming, granularity, memory, CPU / GPU timings.
- Sections: 1 Introduction · 2 LOD function, LOD transition · 3 Data organisation and streaming, quadtree and node selection ·
  4 LOD distances and morph areas, quadtree traversal · 7 Rendering, morph implementation · 9 Settings, granularity,
  streaming and quadtree storage · 10 Quadtree data · 11 Example code (StreamingCDLOD), Comparison · 12 CPU and GPU performance
  · 13 Memory use · 14 Older hardware · 15 References.
- Ours: [rendering](../architecture/rendering.md) (terrain LOD, `--terrain-lod`).
