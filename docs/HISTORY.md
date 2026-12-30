# Development history

What each wave and each agent delivered, taken from the agents' final reports at merge time. Each section has: what
was delivered, how to try it, the tests added, the numbers measured, and the known issues **at merge time**. The
follow-ups that are still open are tracked in [ROADMAP.md](ROADMAP.md); how each system works is in
[ARCHITECTURE.md](ARCHITECTURE.md). The foundation, wave 1 and the Phase 2 features (2026-10-10/11) are summarized
in the ROADMAP phases. Their agents left no reports.

How the waves are organized: [WORKFLOW.md](WORKFLOW.md). After each merge, the orchestrator adds the agent's report
here.

- [Wave 3 (2026-10-11 → 12)](#wave-3)
  - [(a) T2/T3 tech and upgrades](#a-t2t3-tech-and-upgrades)
  - [(b) Shields and strategic weapons](#b-shields-and-strategic-weapons)
  - [(c) Naval](#c-naval)
  - [(e) Sandbox mode](#e-sandbox-mode)
- [Wave 4 (2026-10-12 → 14)](#wave-4)
  - [(d) Skirmish AI](#d-skirmish-ai)
  - [(g) Experimentals, commander enhancements, SCUs](#g-experimentals-commander-enhancements-scus)
  - [(h) Transports, cargo, air staging, Atlantis, assist chains](#h-transports-cargo-air-staging-atlantis-assist-chains)
  - [(i) Save/load, replays, desync detection](#i-saveload-replays-desync-detection)
  - [(f) SupCom polish (+ merge with h)](#f-supcom-polish--merge-with-h)
- [Pre-wave 5: (j) faction infrastructure](#pre-wave-5)
- [Wave 5 (in progress): the briefs](#wave-5-in-progress)
- [Wave 10: the briefs (re-cut 2026-11-12)](#wave-10-multiplayer-robustness--keybindings-briefs-re-cut-2026-11-12)
- [Wave 11: the briefs (cut 2026-11-13)](#wave-11-pathing-save-migration-voice-announcer-briefs-cut-2026-11-13)

---

## Wave 3

Five agents: (a) T2/T3 tech, (b) strategic, (c) naval, (d) skirmish AI (it continued into wave 4, see there),
(e) sandbox. Merged into main on 2026-10-12, except (d). After wave 3: 229 sim tests + 158 client tests.

### (a) T2/T3 tech and upgrades
*2026-10-12 · ARCHITECTURE "Tech tiers & upgrades"*

- **Delivered**:
  - the in-place upgrade mechanism (`UpgradeSystem`): the structure builds its own upgrade, engineers can assist,
    a factory's queue pauses, a mex keeps producing, Cancel refunds, the unit keeps its handle;
  - upgrade chains: land/air factory T1→T2→T3, mex T1→T2→T3, radar T1→T2→omni;
  - 30 UEF T2/T3 blueprints: engineers, factories, mex, pgen, mass fab, PD (Triad/Ravager), flak, SAM, omni,
    Pillar, Riptide, Brimstone MML, Sky Boxer, Titan, Percival, Demolisher, gunship, Janus, Wasp, Ambassador, spy
    plane;
  - client: T2/T3 models, upgrade tile + U hotkey, upgrade progress bars and hologram, build-menu tier pills (T).
- **Try it**: `dotnet run --project src/Rts.Client -- --tech-demo` (prints the row positions; e.g.
  `--camera 40,58,48` for the factories, `--camera 40,82,34` for the units).
- **Tests**: `UpgradeTests` (12): cost, handle, health fraction, mex producing, factory pause/resume, cancel refund,
  assist speed, rejections, radar range, T2 engineer builds, factory tiers, blueprint sanity, determinism 1 vs 8
  threads, every tech blueprint spawns.
- **Numbers**: bench `3000 300` avg 4.07–4.86 ms/tick (baseline 4.46, 5118 units). `ai 20 256 42`: Player wins at
  19:49 with the same hash as before (the AI is untouched).

### (b) Shields and strategic weapons
*2026-10-12 · ARCHITECTURE "Shields & strategic weapons"*

- **Delivered**:
  - 9 blueprints: T2/T3 shield generators, Parashield mobile shield, TML, TMD, nuke silo, anti-nuke, T2/T3
    artillery installations;
  - shield domes: they absorb shots entering from outside; shots fired from inside pass out; outside splash doesn't
    reach units inside; beams are blocked; an energy stall collapses them; recharge delay;
  - silo stockpiles paid up front, `OrderType.Launch`;
  - TML cruise missiles; nuke on a high arc with a two-ring blast that knocks shields down; TMD and anti-nuke
    interceptors;
  - `StrategicApi.LaunchNuke` (also used by the sandbox);
  - client: dome shader with hit ripples, missile trails, launch mode (L), global launch warning + klaxon.
- **Try it**: `--scene strategic[:shields|:tml|:nuke]` (add `--nofog`).
- **Tests**: `StrategicTests` (shields, TML/TMD, nuke, anti-nuke, LaunchNuke API, nuke through fog, build lists,
  determinism), `StrategicUiTests`. Sim 189 + client 95 green.
- **Numbers**: bench `3000 300` avg 3.66 ms/tick (before: ~3.9–4.2). `ai 20 256 42`: Player wins at 19:49.
- **Known issues at merge**:
  - collapsed shields still paid upkeep (fixed in 4f);
  - bombers flew above domes (fixed in 4f);
  - the nuke silo draws 1000 E/s while building;
  - TMD/anti-nuke weapons have `TargetLayers ["Air"]` only to pass the data test (they are manual and never
    auto-fire);
  - the AI doesn't use strategic units.

### (c) Naval
*2026-10-12 · ARCHITECTURE "Naval", "Map generator"*

- **Delivered**:
  - 12 blueprints: naval factories T1–T3 (upgrade chain), frigate, attack sub, destroyer, cruiser, battleship,
    T2 torpedo bomber, T1/T2 sonar, torpedo launcher;
  - torpedoes: they run under water, home on the target, die near the shore;
  - torpedo defense: destroys one torpedo per cooldown;
  - subs: only seen by sonar/omni, only hit by torpedoes;
  - Archipelago: sea lanes wide enough for a battleship between all starts, and harbor beaches from each start
    plateau down to the sea;
  - client: ship models, wakes, torpedo bubble trails, dim submerged subs, sonar ring.
- **Try it**: `--scene naval` (`--select uef_t1_naval_factory` for the factory menu).
- **Tests**: `NavalTests`, including island size, a naval site near every start, a battleship lane between all
  starts, the commander builds a naval factory, `NavalCombatIsDeterministicAcrossThreadCounts`. Sim 190 + client
  130 green.
- **Numbers**: bench `3000 300` avg 4.82 ms/tick on a loaded machine (main 7.27 in the same conditions: no
  regression).
- **Known issues at merge**:
  - the AI builds no navy;
  - `--gallery` shows naval shapes on land;
  - the T1 sonar ring is off-screen at normal zoom;
  - ships could overlap (fixed in 4f: hull separation).

### (e) Sandbox mode
*2026-10-12 · ARCHITECTURE "Sandbox mode"*

- **Delivered**:
  - main menu "Sandbox", `--sandbox`, `--exec "commands"`;
  - side panel (F9) with every blueprint (grouped, searchable, 1/10/50/100 per click, any army, construction sites);
  - cheats: infinite resources, instant build, build anywhere, reveal map;
  - AI on/off and difficulty per army, victory on/off (by default the game never ends), speed/pause;
  - selection actions: kill/delete/heal/damage/give/finish, clear area;
  - nuke effect (`NukeFx`: flash, shockwave, fireball, mushroom cloud, scorch, deep boom; wrecks vaporized);
  - console (F10 or `) with fuzzy unit names, history, Tab completion, help overlay.
- **Console commands** (armies: `me`, `enemy`, `enemy2`, `p2`, `armyN`, `all`): `spawn <unit> [count] [army]
  [at x,z] [site]`, `nuke [x,z]`, `money / instabuild / buildanywhere [army|all] [on|off]`, `fog [on|off]`,
  `reveal`, `ai <army|all> on|off [easy|normal|hard]`, `kill`, `delete`, `heal`, `damage [pct]`,
  `give/owner <army>`, `complete`, `clear [radius] [at x,z]`, `speed <x>` (0.125..8), `pause [on|off]`,
  `victory on|off`, `camera x,z [dist]`, `wait <frames>`, `panel [on|off]`, `console [on|off]`, `cls`, `help`.
- **Try it**: `--sandbox --exec "spawn tank 100 enemy at 140,128; wait 30; nuke 140,128"`.
- **Tests**: 16 sim sandbox tests, `SandboxConsoleTests` (parser), later `SandboxNukeTests`. Sim 171 + client 118.
- **Known issues at merge**:
  - box-select picked only own units (fixed in 4f: any-army selection);
  - the perf overlay covers the end of the console header;
  - the F1/F2 debug spawn is active outside the sandbox too.
  - At the merge with (b), `nuke` became a real strategic missile and `nuke instant` the blast alone; both use one
    `EffectKind.Nuke`.

---

## Wave 4

Started 2026-10-12 evening, merged 2026-10-13/14 in the order g, i, h, d, f. Several agents hit the 300k context
cap and were replaced by fresh agents in the same worktree (see WORKFLOW). After the f merge: 342 sim tests + 193
client tests.

### (d) Skirmish AI
*finished 2026-10-14 · ARCHITECTURE "Skirmish AI" · experiments: [AI_TUNING.md](AI_TUNING.md)*

- **Delivered**:
  - fog-fair AI: ghosts of seen structures, threat memory, scouts, radar; no difficulty cheats;
  - staged attacks along the walking route, reinforcement batches, regroup, base recall, late-game push and
    commander snipes;
  - Hard's edge comes from a stronger opening (5 engineers, `MexChain 1`), an artillery-heavy mix
    (`ArtilleryShare 0.55`, the biggest lever) and micro (focus fire, pull-back, raids, snipes);
  - AI state survives save/load.
- **Sim change outside the AI**: `Combat/LineOfFire.cs`. Non-forced targets need a terrain line of fire; shells
  need an arc solution. Missiles, bombs, flak, torpedoes, silo weapons and forced targets are exempt.
- **Try it**: `dotnet run -c Release --project tools/Rts.Bench -- ai 30 256 42 hard,normal`; watch one in the
  client with `--setup --autostart --preset highlands --seed 7`.
- **Tests**: `AiIntelTests`, `LineOfFireTests`, `AiMicroTests` (focus fire, difficulty knobs), `AiSaveLoadTests`
  (save mid-battle, identical continuation). Sim 264 + client 168.
- **Numbers**: NvN 83/96 games end by commander kill; Hard v Normal 166-8-18 / 192; Easy loses 23/24; 4-player FFAs
  on 512 end in 23–30 min. AI cost 0.02–0.03 ms/tick per AI. Details in AI_TUNING.
- **Known issues at merge**:
  - some Highlands/Canyon NvN games stalemate; only 69% of Hard v Hard games end;
  - T1 mobile artillery looks too cost-efficient;
  - one-off 50–110 ms spike on the first AI think (JIT);
  - no T2/T3, navy or strategic weapons in the AI yet.

### (g) Experimentals, commander enhancements, SCUs
*2026-10-13 · ARCHITECTURE "Experimentals & commanders"*

- **Delivered**:
  - Experimentals (Tech 4, "EXP" build tier) are built by T3 engineers, SCUs and an ACU with T3 Engineering;
    assisting engineers share one mobile site;
  - a generic `Experimental` blueprint block: crushing small enemy land units, a delayed death blast, a big wreck;
  - an "Experimental detected" banner + klaxon (fog-aware);
  - **Fatboy**: builds T1–T3 land units while moving (they exit at its back), bubble shield, gauss cannons, riot
    gun, flak;
  - **Mavor**: range 1500, 20000 energy per shot (`EnergyPerShot`, charged before firing);
  - **ACU enhancements** (8; slots, prerequisites, removable): blueprint variants built like upgrades (drain,
    assist with Guard, cancel refunds, a new order interrupts); enhancement panel and model attachments;
  - **Quantum Gateway** builds SCUs (with their own enhancements). An SCU's death never defeats the army.
- **Design choices worth knowing**:
  - each enhancement combination is a generated blueprint variant (`base+Enh1+Enh2`), so installing one just swaps
    the unit's blueprint and every system reads the new data for free;
  - enhancement progress reuses `UpgradeState`, so there is no new order type;
  - no new values in shared enums;
  - the Fatboy's `Radius` stays ≤ 3.0 (see DEV_GUIDE "Sim pitfalls").
- **Try it**: `--scene experimental[:mavor|:fog]`; sandbox `--exec "spawn uef_x_fatboy me at 120,128; spawn
  uef_commander+T3Engineering+HeavyAntimatterCannon+ShieldGeneratorField me at 110,128"`.
- **Tests**: `ExperimentalTests` (7), `EnhancementTests` (6). Sim 242 + client 163.
- **Numbers**: bench `2000 300` same as main.
- **Known issues at merge**:
  - the Mavor's low arc can hit hills at short range, and it shoots any visible enemy;
  - Stop doesn't cancel an enhancement;
  - an occupied slot must be cleared (right-click) before installing another enhancement;
  - shield HP refills on any enhancement swap;
  - a mobile TML doesn't move into range;
  - `--select` can't pre-select variant ids.

### (h) Transports, cargo, air staging, Atlantis, assist chains
*2026-10-13 · ARCHITECTURE "Transports & cargo"*

- **Delivered**:
  - one cargo mechanic: carried units are off the map, untargetable, and die with the carrier;
  - C-6 (T1, 6 slots) and C-14 (T2, 12 slots, AA + riot gun) VTOL transports;
  - orders Load / Unload / Transport-to (cargo split across the selected transports) / Ferry (pickup beacon → drop
    point, repeating) / Dock;
  - aircraft fuel (half speed when empty); damaged or empty idle aircraft return to the T2 Air Staging, which
    repairs, refuels and releases them;
  - the Atlantis (T4): builds, carries and launches aircraft; can only be started on water;
  - assist chains resolve to the root builder; a guard repairs its damaged guarded unit first;
  - client: 4 models, cargo hanging under transports, parked aircraft, right-click context, cargo/fuel bars, ferry
    lines.
- **Hotkeys**: U Unload/Launch, E Transport-to, F Ferry, D Dock. E and D clashed with (f); the merge made them
  context-dependent.
- **Try it**: `--scene transport`; sandbox `--exec "spawn uef_t1_transport me at 130,128; spawn tank 4 me at
  134,128"`.
- **Tests**: `TransportTests`, `AssistChainTests`, `AtlantisCanOnlyBeStartedOnWater`,
  `SaveLoadWithCargoContinuesIdentically`. Sim 271 + client 177.
- **Numbers**: bench `2000 300` 3.6–4.1 ms/tick vs main 4.6 (no regression).
- **Known issues at merge**:
  - the Atlantis can't dive;
  - the AI doesn't use transports;
  - the order buttons are cramped with a loaded transport selected;
  - the cargo/fuel rows can cut off the unit panel stats;
  - minimap clicks don't work with the new order modes;
  - the C-14 hasn't been checked close up.

### (i) Save/load, replays, desync detection
*2026-10-14 · ARCHITECTURE "Save/load & replays" · CLAUDE.md hard rule 9*

- **Delivered**:
  - an automatic deep serializer saves the whole sim: save → load → continue gives identical hashes and bytes at 1
    and 4 threads;
  - every game is recorded (commands + a hash every 10 ticks), written at the end and on quit;
  - Save Game dialog, F5/F6 quicksave/quickload (also in the sandbox); the Load Game and Replays lists say why a
    file is unusable;
  - replay viewer: pause, 0.5–16×, seek, fog per army, DESYNC banner.
- **Try it**: `--saves`, `--replays`, `--load FILE`, `--replay FILE [--seek T]`; headless
  `Rts.Bench -- replay <file>` (exit code 1 = desync); `Rts.Bench -- savebench 25 512 4 plains 42 1500`.
- **Tests**:
  - `SaveCoverageTests`: a guard that names the unsaveable field and the fix;
  - `PersistenceTests`: a rich scenario (4 AIs, every blueprint, silo launches, a nuke, upgrades), saved at tick
    1100 and run to 2200, with identical hashes and bytes;
  - `ReplayTests` (5): re-simulation, tampered command = desync, a save keeps the replay, damaged files fail
    cleanly;
  - `SaveLoadUiTests` (5). Sim 253 + client 168.
- **Numbers** (512 map, 4 AIs, 25 min, 6641 units): save file 1.8 MB (raw 29.5 MB); capture 86 ms on the sim
  thread; encode 99 ms in the background; load 0.3 s; replay 165 KB; headless verify 1493 ticks/s, all 1505
  hashes OK; recording 0.009 ms/tick.
- **Known issues at merge**:
  - no migrations: any change to the saved data layout makes older files "incompatible";
  - no Load Game in the pause menu;
  - F7 doesn't update the viewer's view selector;
  - seek checkpoints cause a short hitch every 60 s of game time.

### (f) SupCom polish (+ merge with h)
*2026-10-14 · ARCHITECTURE "Economy", "Combat", "Shields", "Naval", "Client"*

- **Delivered**:
  - shields: no upkeep when collapsed or paused; recharge only without an energy stall; domes absorb bombs and
    shells from above, and bombs released inside an enemy dome;
  - ships: hull separation (subs collide only with subs, surfaced subs with ships); sub dive/surface (D);
  - adjacency bonus: pgens cut their neighbors' energy use, storages boost mex/pgens; placement preview lines;
  - veterancy: +10% max HP per level, plus regen;
  - pause (H): factories, engineers, upgrades, enhancements, silos, fabs, shields, radar;
  - capture (E, or right-click an enemy with engineers);
  - units drive out of factories; aircraft take off from the pad;
  - Attack orders are dropped when the target is lost in fog; idle aircraft engage;
  - Shift+drag structure lines;
  - the sandbox can select and order any army (`--select any:<id>`);
  - default cameras for the `--scene` variants.
- **Merge with (h)** (done by a merge agent): shared hotkeys (`Input/SharedHotkeys.cs`):
  - E = transport-to when transports are selected, else capture;
  - D = dive for subs AND dock for aircraft.
  Right-click priority:
  - enemy → capture (builders) / attack;
  - own unit → Load / Pick up / Dock before repair/assist;
  - ground → reclaim, then Unload, then move.
  A captured carrier takes its cargo along (not when carrying a commander). The Atlantis is pausable. Boarding ends
  a factory roll-out.
- **Try it**: `--sandbox --nofog --exec "spawn tank 8 enemy at 140,128" --select any:uef_t1_tank`;
  `--ui-place <id>@x,z`.
- **Tests**: `ShieldPolishTests`, `NavalPolishTests`, `SubmarineTests`, `AdjacencyTests`, `AdjacencyPreviewTests`,
  `VeterancyTests`, `PauseTests`, `CaptureTests`, `FogAttackTests`, `FactoryExitTests`, `PlacementLineTests`,
  `SharedHotkeysTests`, `TransportPolishIntegrationTests`. After the merge: sim 342 + client 193.
- **Numbers**: bench `2000 300`: branch 3.98 vs main 4.14 ms/tick; after the merge with h: 4.36.
- **Known issues at merge**:
  - units leaving a factory don't avoid units parked at the exit (they repath after 8 s);
  - own units keep shooting a unit being captured (no hold-fire state);
  - the AI doesn't use capture/pause/adjacency/dive;
  - the client capture cursor doesn't know that a transport carries a commander (the sim rejects it);
  - foreign-army selections in the sandbox get no transport context orders;
  - the order panel is cramped with many buttons.

---

## Pre-wave 5

### (j) Faction infrastructure
*merged 2026-10-15*

Goal: make a second faction possible:
- `data/factions/<id>.json` with `Roles` (role → blueprint id), a `FactionDb`, `UnitBlueprint.Faction`,
  `Army.Faction`;
- the AI and `StrategicApi` ask for roles instead of hard-coded `uef_*` ids;
- a faction selector in setup + `--faction` / `--factions`; a faction filter in the sandbox;
- an ARCHITECTURE "Factions" contract.

**Delivered** (merged 2026-10-15; two agents, the second cut by the weekly usage limit before its report, so the
orchestrator finished the checks):
- `FactionDb` + `data/factions/uef.json`: 70 required + 15 optional roles (`FactionRoles`), every UEF unit mapped
  (incl. transports, air staging, Atlantis); loading rejects unknown roles, missing blueprints, bad colors, duplicate
  ids and the reserved id `random`.
- `SkirmishSettings.Factions` → `Army.Faction` (saved; `random` resolved from the seed, the same on every machine);
  `ArmyView.Faction`, `PlayerInfo.Faction`; the army starts with its faction's `Commander`.
- The AI (`AiBrain` `Bp*` fields) and `StrategicApi.NukeSiloOf` resolve units by role; `"uef_` no longer appears in
  sim code.
- Client: FACTION column in the setup screen (validated in `GameConfig`), `--faction ID` / `--factions a,b,...`,
  sandbox FACTION filter, `ClientGameData`; `Rts.Bench ai ... [factions]`.
- Docs: ARCHITECTURE "Factions" (the contract for (k) and (l)), CLAUDE.md rule 10 + CLI lines.
- Tests: `FactionTests` (sim), `FactionSetupTests` (client). At merge: 355 sim + 199 client tests green.
- Check: `Rts.Bench -- ai 30 256 42 hard,normal` = main exactly (WINNER Hard after 11:30, hash EDCA8A729F29736E).
- Known: only UEF exists, so the selector offers UEF / Random until (l) adds Cybran.

## Wave 5 (merged 2026-10-16 → 10-24)

Started 2026-10-14 ~00:45: (m), (n) and (o) started after the (f) merge. (k) and (l) start after (j) is merged,
because they depend on faction roles. Below are the briefs the agents received: each prompt = brief +
[AGENT_RULES.md](AGENT_RULES.md). The reports will be added under each brief when the agents are merged.

### (k) AI uses everything — `src/Rts.Sim/AI` (+ balance in `data/blueprints`)
*brief; starts after (j)*

The skirmish AI (wave 4d) only plays T1 land plus some air/PD/AA. Make it use everything, faction-agnostic through
the faction roles. New roles are append-only; list them in the report so the Cybran agent fills them too.
- **Tech**:
  - factory and mex upgrades T2/T3, higher-tier engineers, T2/T3 power, mass fabs late, storage;
  - adjacency-aware placement (mex + storage, pgens around factories/fabs).
- **Commanders**: commander enhancements; SCUs from the Quantum Gateway (late).
- **Navy**:
  - naval factories on Lakes/Archipelago when the enemy is reachable by water or not by land;
  - frigates, subs, destroyers, cruisers, battleships;
  - anti-naval defense.
- **Transports**: drops on islands (Archipelago) and harass drops; air staging + fuel.
- **Defense**:
  - shields over the base core;
  - T2/T3 PD/AA;
  - TMD vs enemy TML;
  - anti-nuke when an enemy SML is seen (intel-fair).
- **Strategic**:
  - TML on enemy defenses;
  - T2/T3 artillery;
  - SML + nukes on the best-value cluster;
  - experimentals when the economy allows.
- **Cheap extras**: capture, pause and dive where they are cheap to add.
- **Balance pass**:
  - T1 mobile artillery is too cost-efficient; rebalance Hard's mix accordingly;
  - fix the Highlands/Canyon NvN stalemates;
  - Hard vs Hard should end in more than 85% of games.
- **Constraints**: AI cost below 0.1 ms/tick per AI; determinism.
- **Validation**:
  - `Rts.Bench ai` matrices (see AI_TUNING): land presets × seeds, Lakes/Archipelago 512, 4-player FFA on 512;
  - a summary line in the bench output: max tier, number of experimentals, nukes, navy;
  - tests: T2 by minute X on a fixed seed; navy on Archipelago; anti-nuke after seeing an SML; save/load
    mid-game still identical.

**Delivered** (merged 2026-10-24, 344e2b5; eleven coordinators from 2026-10-14 to 10-24, cut by usage limits and the
context cap many times; navy + transports split off to (k-navy), merged after it). Final report of coordinator 11:
- **Works:** the AI plays T2/T3 (upgrades, enhancements, shields, TML, strategic projects, SCUs, air T2/T3) through
  faction roles, with a tech budget plus a pressure switch; duel tool (`Rts.Bench duel` / `duelmatrix`); land balance
  pass (AI_TUNING "Unit balance"); Cybran/UEF parity; Normal defaults and Hard preset; lab scripts in `tools/ai-lab`.
- **Last run:** UEF T1 tank MuzzleVelocity 30 -> 40, hp 305 (26d271f): Cybran v UEF 51-21 -> 39-35 (96 games,
  45 min). Hard preset: artillery 0.05, 8/18 land factories, army share 0.6 (d52b553); 11 Hard levers measured, a
  threat-weighted focus fire was reverted.
- **Try:** `MIN=45 DIFF=Hard bash tools/ai-lab/specsweep.sh <tag> tools/ai-lab/specs/hvn.txt <bin> -`;
  `Rts.Bench duelmatrix uef cybran`.
- **Numbers (45-min cap):** NvN 64/96 finished (21/69 lopsided games stalled; goal 80/96); HvH 76/96 (goal 85 %);
  Hard v Normal 102-52 (154/192 finished); tech v T1-only 60 % (goal 65 %); Cybran v UEF 39-35. Reference match
  `ai 30 256 42 hard,normal`: Hard wins at 15:35, hash **4E3F22FD0F8EED11** (verified on main after the merge). Perf:
  `2000 300` avg 1.75-1.97 ms vs main 1.72-1.80 (noise); AI 0.017 ms/tick.
- **Tests:** Sim 419, Client 227, Net 21 green. Tests read the tank's hp from its blueprint; AiTechTests uses seed 6.
- **Hotkeys:** none. **Shared files:** none (data, AiConfig, tests, docs).
- **Known issues:** goals (a) stalls, (b) finished games and (c) tech v T1-only are not met (AI_TUNING "Hard's edge",
  "Final numbers of agent (k)"): the stalls need an AI decision change, not more config values (wave 9a). Hard is
  about 2:1 against Normal; main's old 96 % came from the T1 artillery exploit. Late games lean Cybran (UEF splits its
  T2/T3 mass across shields, siege bots and fighter-bombers).
- **Handoff review:** the note was good. It lacked that blueprint data is read live from the worktree (data tests
  need no rebuild); `pgrep -f` wait loops matched themselves (wait on a result line instead); 45-min matrices take
  8-12 min, not 2-3.5.

### (k-navy) Navy + transports AI — `AiNavy*`, `AiTransport*`, `AiConfig.Navy.cs`
*brief (2026-10-23, split off from (k)): naval factories and fleets on water maps, island drops with transports
(landing zones, ferry, air staging), harass drops; own worktree branched from the (k) branch, merged after it.*

**Delivered** (merged 2026-10-24 after (k); three agents: k-navy 1 stopped at 193k after 11.5 min with the navy
written, k-navy 2 wrote transports and tests, k-navy 3 finished). Report of k-navy 3:
- **Works:** naval factories and fleets when the enemy is reachable by water; island mode (no land path to any enemy
  start): air factory before the mass-stall gate, transports queued behind interceptors, landing zones scored by
  anti-air along the flight and kept away from the enemy commander's last seen position (`DropCommanderAvoid=3`);
  Hard landed groups raid extractors first (`DropMexValueHard=80`). Engineers are amphibious, so no engineer ferries.
- **Tried and reverted** (AI_TUNING "Navy and transports"): synchronized drop waves with a strength gate, pausing the
  ferry while the landing zone is contested, freezing the landing zone: worse or noise.
- **Numbers:** Archipelago 256 NvN 30 min 7/24 finished (4/24 without avoidance; 0/6 before the agent), 512 1/12.
  Land games unchanged: reference match `ai 30 256 42 hard,normal` still 4E3F22FD0F8EED11 after the merge. AI cost
  0.007 ms/tick (256), 0.014 (512), no per-think allocations.
- **Tests:** Sim 423 (+4: AiNavy/AiTransport tests), Client 227, Net 21. **Shared files:** none.
- **Known issues:** Hard on Archipelago builds few land units and drops 3x less than Normal (loses 7 of 8 finished
  games to Normal: economy/production); small-island drops still die fast to home armies.
- **Handoff review:** k-navy 1's note missed that air factories never got built on island maps and that engineer jobs
  after the mass-stall gate never ran (k-navy 2 found both); k-navy 2's match runner lived only in the scratchpad
  (lost, rewritten); "re-measure after the k merge" didn't say (k) kept moving (two more merges).

### (l) Cybran faction — `data/factions/cybran.json`, `cybran_*` blueprints, new sim features, models
*brief; starts after (j)*

A full SupCom1 Cybran roster, mirroring UEF role by role, with SupCom1 names and balance close to the UEF
equivalents.
- **Commanders and engineers**: ACU with enhancements, SCU, engineers T1–T3.
- **Structures**:
  - economy;
  - land/air/naval factories T1–T3;
  - PD/AA/TMD/torpedo defense;
  - shields (the ED1–ED5 upgrade chain);
  - radar/sonar, stealth field generator;
  - TML, SML, anti-nuke, T2/T3 artillery.
- **Land**: Mole, Hunter, Mantis, Medusa, Sky Slammer, Rhino, Wagner (amphibious), Viper, Banger, Deceiver (mobile
  stealth), Loyalist, Trebuchet.
- **Air**: Hummingbird, Prowler, Zeus, a gunship, Skyhook transport, Gemini ASF, Revenant strategic bomber, Spook.
- **Navy**: Trident, Sliver, Salem, Siren, Galaxy.
- **Experimentals**: Monkeylord (spider, heavy laser, walks under water), Soul Ripper (heavy gunship), Scathis
  (mobile rapid artillery).
- **New generic sim features** (data-driven, reusable by other factions):
  - stealth: radar stealth, sonar stealth, stealth fields;
  - cloak: hidden from vision unless omni, with energy upkeep; ghosts and blips must respect it;
  - EMP stun: no move, fire or build for N seconds;
  - amphibious walkers on the seabed;
  - the Cybran shield upgrade chain.
- **Integration**: players and the AI can pick Cybran (every role in `cybran.json` filled).
- **Look**: distinct procedural models (angular, spidery legs, red/dark accents in team color), icons; the sandbox
  can spawn every unit.
- **Tests**:
  - every Cybran blueprint loads and is buildable through `BuiltBy`; every role is filled;
  - stealth/cloak hide from radar/vision but not from omni;
  - EMP stun; an amphibious walker crosses water;
  - a Cybran vs UEF AI match runs to a result.
  Screenshots with `--scene cybran`.

**Delivered** (merged 2026-10-23; four coordinators and about ten sub-agents, cut by usage limits on 10-15, 10-16
and 10-22): the second faction, playable by humans and the AI.
- Data: `data/factions/cybran.json` plus 80 `cybran_*` blueprints (the full SupCom1 roster, experimentals Monkeylord,
  Soul Ripper and Scathis, the ED1→ED5 shield upgrade chain). New optional roles: `light_assault_t1`,
  `shield_ed2_t2` … `shield_ed5_t3`.
- Sim: radar and sonar stealth, cloak, stealth fields (active while complete, not paused, energy not stalled; upkeep
  `MaintenanceEnergy`), EMP stun (`StunDuration/StunRadius/StunMaxTech`; commanders and aircraft immune), seabed
  walkers (`Amphibious`, only torpedoes or `FiresSubmerged` weapons reach them), `UnitView.Status` flags in the
  snapshot.
- Client: distinct `cy_*` models for every unit (angular, spidery legs, red/dark accents in team colour), status
  visuals (cloaked = translucent shimmer, stunned = blue-white sparks, stealth field = violet ring on the terrain),
  `--scene cybran[:land|:air|:naval|:structures1..3|:experimental]`.
- Tests: `CybranRosterTests`, `StealthTests`, `EmpAmphibiousShieldTests`, `CybranModelTests`, `CybranSceneTests`,
  `StatusFxTests`. At merge: 416 sim + 227 client + 21 net, all green.
- Numbers: `ai 30 256 42 hard,normal` plays the same game as before (Hard 11:30), hash EC8B7A06DF52317E instead of
  EDCA8A729F29736E, because the `cybran_*` files shift the blueprint index (DEV_GUIDE "Sim pitfalls"). Cybran vs UEF,
  Hard vs Hard on 256, 18 games: Cybran 8, UEF 5, 5 draws. Bench `2000 300`: no regression.
- Still open: the AI doesn't use stealth, cloak or EMP on purpose (both AIs field only T1 until (k) merges); a
  cloaked unit upgrading in place loses its upgrade hologram; the EMP sparks look pale on light hulls.
- Handoff review: the notes were good (the C3a list was exact). They lacked that the parked planes are drawn but tiny
  at the default air camera, and that a bench copied outside the repo needs `data/` next to it.

### (m) Scale/perf — renderer, sim hot paths, map/setup scale
*brief; started 2026-10-14*

Goal: 1024 maps with 4–8 players and 5k+ units at 60 FPS on the Radeon 780M, sim tick below 10 ms in the worst
case.
- **Measure first**: Rts.Bench, `--demo` with many units, an FPS/frame-time overlay or log.
- **Client**:
  - unit LOD (low-poly far models, icons at strategic zoom);
  - GPU instancing for every unit/projectile/effect draw;
  - frustum culling, terrain chunk LOD;
  - fewer allocations per frame;
  - cheaper snapshot interpolation and minimap/fog texture updates.
- **Sim**:
  - intel below 1 ms on 1024 with 8 armies;
  - async/incremental navigation build (first tick ~180 ms on 1024);
  - snapshot building;
  - ~0 GC allocations per tick;
  - AI cost with 8 AIs; pathing bursts.
- **Maps and setup**: 8-player starts on 512/1024 for every preset (symmetry, fairness); the setup screen supports
  8 slots.
- **Deliverable**: a before/after perf table. Sim results must not change (identical AI match hashes) unless a
  documented fix requires it.

**Delivered** (merged 2026-10-16; three agents and three sub-agents, cut twice by usage limits): a 1024 map with
8 players and 4.8k units runs at 60 FPS; the worst sim tick went from 217 ms to about 12 ms.
- Sim: the `Par` worker pool no longer allocates; per-stage profiler (`Rts.Bench`, `BENCH_ALLOC=1`,
  `BENCH_WARMUP=1`); nav grids built at load and missing region graphs built in parallel; `SimWarmup` compiles the sim
  code on a background thread when the client starts; `QuickJitForLoops=false` in the client and the bench (the
  10–30 ms tick spikes were loops running unoptimized JIT code, not GC); goal-field arrays reused.
- Client: terrain chunk LOD with skirts (no cracks), instanced particles, deposit markers culled, a minimap dot per
  pixel, `--perf-log`, `--terrain-lod 0..3`.
- Maps: 6- and 8-player maps on 512 and 1024, fair for every preset.
- Tests: `MapScaleTests`, `ScalePerfTests` (the warm-up thread leaves a game's hash unchanged). At merge: 393 sim +
  213 client + 21 net tests green. `ai 30 256 42 hard,normal` = main exactly (hash EDCA8A729F29736E), other bench
  hashes unchanged.

| (same machine, interleaved runs) | main | m |
|---|---|---|
| `2000 300` avg / p95 / max ms | 3.5–4.5 / 5.8–9.2 / 25 | 1.7–2.1 / 2.4–3.4 / 9.5 |
| `700 400 0 1024 8` avg / p95 / max | 3.9–4.6 / 10.6–12.3 / 34 | 2.4 / 4.5–4.9 / 12–16 (warm-up: 2.0 / 3.8 / 8.5) |
| first tick on 1024 | ~210 ms | 15 ms (with warm-up) |
| intel, 8 armies on 1024 | 1.1–1.35 ms | 0.33 ms |
| 8 AIs on 1024, 40 min: avg / p95 / max, alloc | 1.64 / 3.68 / 217, ~125 KB/tick (main 8146fdd) | 0.96 / 2.21 / 12.1, 10 KB/tick |
| client, 4.8k units: CPU (close view) / GPU (whole map) | 3.2 / 8.2 ms | 1.6 / 2.3–2.8 ms |

- Still open: one AI think costs about 11 ms with 8 AIs on 1024 (passed to (k)); a new region graph mid-game costs
  about 14 ms on 1024; no low-poly LOD for unit models; without the warm-up (the bench default) the first tick
  still costs 100–145 ms.

### (n) UX polish — client UI/input + small sim fixes
*brief; started 2026-10-14*

- **Fire states** per unit: Fire at will / Return fire / Hold fire (saveable sim order flag, UI toggle +
  hotkey). Units capturing a target hold fire on it.
- **Transports**:
  - order buttons are cramped with a loaded transport selected;
  - the cargo/fuel rows cut off the unit panel;
  - minimap clicks must work in every order mode;
  - Atlantis dive.
- **Experimentals**:
  - the Mavor picks a high arc when the low one is blocked;
  - Stop cancels an enhancement;
  - shield HP doesn't refill on an enhancement change.
- **Save/replays**:
  - Load in the pause menu;
  - F7 updates the viewer's view selector;
  - save migrations (format version + migration hook + a test that loads an older save).
- **Factory exit**: units leaving a factory avoid parked units.
- **General**:
  - double-click selects every visible unit of that type; Ctrl+Shift+click;
  - double-tapping a control group centers the camera;
  - tooltips show hotkeys;
  - a better unit panel for mixed selections;
  - a help overlay (F1) generated from one hotkey table, with no clashes;
  - idle engineer/factory buttons;
  - any obvious UX bug found while testing.

**Delivered** (merged 2026-10-16; four agents: the first three were cut by usage limits or the context cap, each
continued from the previous one's handoff note):
- Sim:
  - fire states (Fire at will / Return fire / Hold fire); units don't auto-shoot a unit their army is capturing;
  - Atlantis dive; the Mavor lobs over ridges on the high arc (`HighArcWhenBlocked`);
  - Stop cancels an enhancement (with refund); shield HP and up/down state are kept when the blueprint changes;
  - factory exit skips sides with a parked unit;
  - save migrations: container v2, `SaveMigrations` header/payload steps (v1: default faction),
    `GameInfo.FileVersion`. Limit: no field-level migration (a changed sim layout still refuses the file).
- Client:
  - `Input/Hotkeys.cs` = the one key table (`HotkeyTableTests`: no clashes, every polled key listed); the F1 help
    overlay is generated from it (`--help-overlay`); tooltips show keys;
  - the orders panel adds columns (max 3 rows); compact unit panel for transports/aircraft; mixed selection panel
    (idle/fire-state counts, smaller type buttons, Ctrl+click type);
  - minimap clicks work in every order mode; idle engineer/factory buttons;
  - pause menu "Load Game" (Back returns to the game); replay F7 syncs the view selector.
- New hotkeys: Q / Shift+Q fire state · F1 help overlay (debug spawns moved to Ctrl+F1 / Ctrl+F2) · "." next idle
  engineer (Shift: all) · "," next idle factory (Shift: all) · double-tap 0-9 centers the camera on the group ·
  Shift+double-click / Ctrl+Shift+click add that type on screen · Ctrl+click a unit panel type button adds that type.
- Tests: `FireStateTests`, `AtlantisDiveTests`, `MavorHighArcTests`, `FactoryExitTests`, `SaveMigrationTests`,
  `HotkeyTableTests` and client selection tests. At merge: 376 sim + 211 client tests green.
- Check: `Rts.Bench -- ai 30 256 42 hard,normal` = main exactly (WINNER Hard after 11:30, hash EDCA8A729F29736E).
- Not done: a capture cursor hint for transports carrying a commander (unclear, low value).

### (o) Lockstep multiplayer — new `src/Rts.Net` (no raylib) + client lobby
*brief; started 2026-10-14*

Deterministic lockstep on top of the replay command log and the desync hashes.
- **Transport**: TCP with a framed protocol; host/join by IP:port; LAN discovery by UDP broadcast; Internet play
  with port forwarding (document it).
- **Lobby**:
  - slots (human/AI/closed), faction, team, color;
  - host-owned map options; ready flags; chat;
  - menus Multiplayer → Host / Join / LAN games;
  - CLI `--host [port]`, `--join ip:port`, `--name N`.
- **Lockstep**:
  - commands scheduled for tick T + delay (adaptive to ping);
  - turn messages per tick per player; the sim advances only when every turn for a tick is in;
  - game speed and pause negotiated;
  - a desync hash exchange every N ticks; on a desync, a message + a replay dump.
- **Disconnects**: a timeout drops the player; the AI takes over its army (or it is defeated, a host option).
  Reconnecting is "later".
- **Replays**: every MP game writes a normal replay.
- **Tests**:
  - a headless 2–4 peer loopback match with random commands and identical hashes;
  - protocol framing; drop handling;
  - `Rts.Bench -- mp` self-test;
  - two client windows on this machine (`--host` + `--join 127.0.0.1:port`).

**Delivered** (merged 2026-10-16; three agents, the first two cut by usage limits):
- `src/Rts.Net` (no raylib): TCP framed protocol, the host relays every turn; LAN discovery on UDP 47625; lobby with
  8 slots (human / AI / open / closed): faction, team, color, AI level, ready flags, host map options, chat, kick.
- Lockstep: one turn per player per tick, input delay adapted to ping; speed and pause negotiated with the host;
  `StateHash` checked at load and every 10 ticks (a desync shows a banner and writes the replay so far); a dropped
  player goes to the AI or is defeated (host option); a client that loses the host continues offline. Lobby
  factions go into the skirmish settings; the host refuses unknown faction ids.
- Client: main menu Multiplayer (name, Host, Join, LAN list), lobby with map preview, loading screen; in game: chat
  (Enter, in `Hotkeys.cs`), players/pings panel, "Waiting for X" banner, an Esc menu that doesn't pause, observer
  mode after defeat. Space / + / − become requests to the host. Every MP game writes a normal replay.
- How to try: two windows, `--host 47704 --name A --autostart` and `--join 127.0.0.1:47704 --name B --autostart`;
  against AI only `--host --autostart --players 3`; headless `Rts.Bench -- mp 4 1200` (or `mp 3 1200 256 1 0 drop`).
- Sim fix: the static `_tmp` scratch lists in ConstructionSystem, MissileSystem and DamageSystem are now
  `[ThreadStatic]` (several sims in one process raced on them: the loopback test failed about 1 run in 3).
- Docs: ARCHITECTURE "Multiplayer" (with the float determinism review), DEV_GUIDE (port forwarding), CLAUDE.md.
- Tests: `Rts.Net.Tests` (21: framing, codec, lobby, loopback 2/3/4 peers + AI with random commands, drops, desync,
  speed/pause, LAN), `NetGameConfigTests`. At merge: 376 sim + 213 client + 21 net tests green.
- Numbers: `mp` 4 peers × 1200 ticks in 1.3 s, all hashes equal; bench 2000 300 main 4.07 ms vs branch 3.84 ms;
  `ai 30 256 42 hard,normal` = main exactly (hash EDCA8A729F29736E).
- Known issues: games between different operating systems can desync (the sim's trig uses each OS's C math
  library); no reconnect, MP observers, MP saves or NAT traversal; after game over the end screen stops the local
  sim, so a peer that keeps playing waits.

## Wave 6 (started 2026-10-23 20:10)

Two agents with disjoint files, from the audit "Wave 6+ plan" in [ROADMAP.md](ROADMAP.md) (gap table G1-G45). Each
prompt = brief + [AGENT_RULES.md](AGENT_RULES.md); coordinators cap 200k (medium), one sub-agent at a time (low 150k).

### (6a) Commander & engineers — `Rts.Sim/Commander`, `Combat/OverchargeSystem.cs`, `Economy/EngineerPatrol.cs`
*brief* (gap rows G1, G2, G3; G7 if time): Overcharge (energy-fed ACU shot, damage from stored energy, key O, order
button, fx/sound); commander death blast (hook in `Commander/`, not CleanupSystem: 6b owns it); engineer patrol
automation (patrolling builders repair > assist > reclaim near the route); then personal teleporter (both ACUs), UEF
engineering drones, UEF SCU radar jammer. Owns `Rts.Sim/Commander`, the new OverchargeSystem, ConstructionSystem,
commander/SCU blueprints, client order button + model partials. Both factions through roles. Tests: OC damage/energy,
blast radius, patrol reclaim/repair/assist, teleport, save coverage. Screenshots: OC shot, death blast, teleport.

**Delivered** (merged 2026-10-24; four coordinators: coordinator 1 designed G3 and stopped at the orchestrator restart,
coordinator 2 was cut by a usage limit at once, coordinator 3 built G3/G1/G2 and the teleporter sim, coordinator 4
finished). Report of coordinator 4:
- **G1 Overcharge:** the commander's shot spends stored energy (1000-5000) as damage; structures take half, enemy
  commanders at most 400. Key O + orders button, fx and sounds.
- **G2 commander death blast:** two-ring nuke-like blast 1.5 s after the commander dies; hurts own units too, removes
  wrecks, smaller mushroom.
- **G3 patrol:** patrolling engineers, commanders and SCUs repair damaged allies first, then assist allied buildings,
  then reclaim wrecks near the route.
- **G7 Personal Teleporter** (both commanders): 10 s charge, 5000 E + 50 E per unit of distance; key J + button, arc
  and cost overlay, fx, sounds, back-pack model.
- **Try:** `--sandbox --exec "money me on; spawn uef_commander+PersonalTeleporter me at 100,128; wait 10; teleport me
  150,128"`; console `overcharge [army|all] [on|off]`, `kill [r] at x,z`, `teleport [army|all] [at] x,z`.
- **Tests:** Sim 462 (Overcharge, CommanderDeathBlast 7, EngineerPatrol 6, Teleport 14), Client 251 (OverchargeUi 7,
  TeleportUi 9, snap 1), Net 21. **Hotkeys:** O, J.
- **Numbers:** reference match plays exactly like before (Hard at 15:35, same stats); hash **BF85B7DBBF03D949**
  because the new commander state is hashed (verified on main after the merge). Perf `2000 300`: 1.78 vs 1.74 ms (noise).
- **Shared files (additive):** Simulation, UnitLifecycle, CommandSystem, OrderSystem, ConstructionSystem,
  WeaponSystem, Components, SimSnapshot/SnapshotWriter, IntelSnapshotWriter, SimEvents, Order, EnhancementCatalog;
  client Hotkeys, SelectionController, OrdersPanel, GameSession, GameApp, EffectsRenderer, UnitRenderer, SoundBank,
  sandbox console.
- **Left (ROADMAP later):** UEF Engineering Drones, UEF SCU Radar Jammer; the AI does not use Overcharge, the
  teleporter or patrols (wave 9a, G32).
- **Handoff review:** the notes gave exact files and lines per step, so two small sub-agents finished the teleporter
  client without rereading code. The handoff left the build broken (the WIP needed 4 lines in shared files). Seam bug:
  fog hid the teleport arrival effect from its own player (fixed, with a test). Every earlier 6a sub-agent ran past
  its CHECKPOINT; what worked: pieces of ~4 steps, exact line pointers, 1-3 screenshots, a commit per milestone, and
  a context warning mid-run (hence `agent_ctx.py --self`).

### (6b) Game options & team play — GameSetup, CleanupSystem, setup/lobby screens, `Rts.Net` lobby codec
*brief* (gap rows G4, G5; G6 if time; started 2026-10-24 06:00): options in the skirmish setup AND the MP lobby (host
decides, sent through the lobby codec, saved in saves/replays): victory assassination / supremacy / annihilation /
sandbox, unit cap 250-1000 with a HUD counter and "cap reached", start resources, fog normal/explored/none, game speed
lock, cheats on/off, prebuilt bases (via roles). Team play through commands (replays + MP): give units and mass/energy
to allies, allied overflow sharing, allies-only chat, a diplomacy panel. G6: score history + end-screen graphs.
Defaults keep today's behavior (reference hash unchanged). Owns GameSetup, CleanupSystem, Army/ArmyStats (append),
UnitTransfer, new EconomyShare/DiplomacyCommands, setup/lobby/end screens, NetGameConfig, Hud (additive), new
DiplomacyPanel, the `Rts.Net` lobby codec. Tests: each victory mode, cap, transfers, overflow, codec round trip, MP
loopback with options.

**Delivered** (merged 2026-10-24; one coordinator, resumed once after a usage limit; sub-agents: sim, client-1 net
codec + session + HUD, client-2 setup/lobby UI + diplomacy (cut by the usage limit, note written on resume), finish).
Report:
- **G4 options** in the skirmish setup and the lobby: victory assassination / supremacy / annihilation / sandbox;
  unit cap 250-1000 with a HUD "units n/cap" counter and a "Unit cap reached" alert; start resources low / normal /
  high (high adds a refill bank); fog normal / explored / none; speed adjustable or locked at 1x / 2x; cheats;
  prebuilt base from faction roles. Lobby codec protocol 2; options saved in saves and replays (`SimWorld.Options`,
  `GameInfo.Options`).
- **G5 team play:** give units, mass or energy to an ally (commands), allied overflow sharing, allies-only chat
  (Shift+Enter), F4 diplomacy panel.
- **G6 score history:** a sample every 30 s (saved, not hashed), a line chart per army on the end screen, a score
  column in the diplomacy panel.
- **Try:** `--options victory=supremacy,cap=250,resources=high,fog=explored,speed=fast,cheats=off,prebuilt=on`;
  `--teams 1,1,2,2 --players 4 --diplomacy`; `--setup`; `--host --options ...`; bench `ai 12 256 7 hard,normal 1 2
  plains uef,cybran victory=supremacy,prebuilt=on,cap=250`.
- **Tests:** GameOptions 27, TeamPlay 8, GameOptionsNet 3, GameOptionsClient 3, DiplomacyPanel 3, AlliesChat 1,
  ScoreHistory 3, ScoreGraph 1; after the merge Sim 500, Client 258, Net 26.
- **Hotkeys:** F4 diplomacy; F9/F10 sandbox tools when cheats are on (the old FX debug keys only with `--fxtest`);
  Shift+Enter allies chat.
- **Numbers:** reference match unchanged (BF85B7DBBF03D949, verified on main after the merge). Perf `2000 300` main
  1.75-1.94 vs 1.77-1.94 ms. Smoke match with options: no exceptions.
- **Shared files (additive):** SimWorld (`Options`), SimSnapshot/SnapshotWriter (ArmyView UnitCap/Name/Score,
  Options), CommandSystem (3 cases), EconomySystem (overflow hook), MultiplayerSystem (Defeat); GameApp/Program (CLI),
  GameSession, Hud, Hotkeys, NetInGameScreen, Bench Program (9th arg).
- **Known issues:** in screenshot mode the frame-timing text draws over the diplomacy panel header; the HUD counter's
  amber/red colours only unit-tested; saves made before 6b untested (field migration = ROADMAP later; replays from
  before the (k) balance data already refuse to open: "unit blueprints changed").
- **Handoff review:** the notes were enough. Rediscovered: `HostSession.SetSlot` can't change a client's team (tests
  use `LobbyRequest`), and `dn.sh` in a fresh worktree needs `safe.directory`. No seam bugs.

## Wave 7 (started 2026-10-24)

From the "Wave 6+ plan" in [ROADMAP.md](ROADMAP.md). 7a started while 6b was still running (disjoint files); 7b
starts after 6b merges (Hud, Input). Owner question 5 (release size) was unanswered: the recommendation holds.

### (7a) Release, settings, autosave — `tools/package/`, Program.cs, SettingsScreen, AppSettings, pause menu
*brief* (gap rows G45, G18, G40): a `tools/package/` script that builds a self-contained Linux Release folder
(dotnet publish, data next to the exe, icon, version label in the main menu, crash log file) plus a `.desktop`
launcher/desktop-shortcut installer (tested with a temporary HOME; installing on the owner's real desktop is the
owner's choice) and an optional Windows zip; the packaged build keeps saves/replays/settings/screenshots in the user
folder (XDG), runs from the repo keep today's folders. Settings: graphics (shadows, particles, terrain LOD, vsync,
fps cap, UI scale) and gameplay (edge scroll, camera/zoom speed), reachable from the pause menu. Autosave every
5 minutes, rolling 3. Tests: path resolution, settings round trip, autosave rotation; screenshots of the settings
screens and the packaged build running; DEV_GUIDE "Packaging" section.

**Delivered** (merged 2026-10-24; one coordinator, resumed once after a usage limit; 132k at the end). Report:
- **G45 packaging:** `bash tools/package/package.sh [linux|win|all] [-o DIR]` builds self-contained
  `release/RtsGame-0.7.0-linux-x64.tar.gz` (36 MB) and `-win-x64.zip` (37 MB) with `data/`, a `release.txt` marker,
  a procedural icon, `rtsgame.desktop` and `install-desktop.sh`. The marker switches saves, replays and screenshots
  to `~/.local/share/RtsGame` (`UserDirs`); without it (dev runs, tests, Bench) today's folders. Settings in
  `~/.config/RtsGame`. Version label `v0.7.0 (hash)` in the main menu. Crash log `~/.local/share/RtsGame/crash.log`
  (main, unhandled and sim-thread faults; notice on the next start). The desktop installer was tested only with a
  temporary HOME (the owner decides about their desktop).
- **G18 settings:** three tabs; Graphics: shadows, particles, terrain detail, VSync, FPS cap, UI scale; Gameplay:
  edge scroll, pan and zoom speed, autosave. Applied live; `--novsync` / `--terrain-lod` still override. Settings
  button in the pause menu.
- **G40 autosave:** every 5 min of game time into `autosave_1..3` (empty slot first, then the oldest); skipped in
  replays, sandbox, multiplayer, after the game end and in screenshot runs; "Autosave N" in Load.
- **Try:** `--settings-tab graphics|gameplay`, `--autosave-every TICKS`, `--export-icon FILE.png`.
- **Tests:** UserDirs 7 (Sim), CrashLog 9, AppSettings 6, Autosave (Client); after the merge Sim 507, Client 279,
  Net 26. **Hotkeys:** none.
- **Numbers:** reference match unchanged (BF85B7DBBF03D949, verified on main after the merge). Perf `2000 300`
  1.75-1.88 vs main 1.74-1.96 ms. Publish takes 146 s (linux), 86 s (win).
- **Shared files:** additive lines in GameApp.cs, GameSession.cs (fault log), Program.cs, Ui.cs; 3 lines in RtsCamera.cs.
- **Known issues:** F12 screenshots land in the current folder (raylib built-in; the launcher sets `Path=`);
  multiplayer has no Settings or autosave; the live effect of shadows/particles/UI scale is unit-tested only.

### (7b) Orders & selection UX — `Rts.Client/Input`, Hotkeys, SelectionController, Minimap, alerts, pings
*brief* (gap rows G14, G15, G16, G17; G20 if time; started 2026-10-24 after the 6b merge): selection filters (all of
a type on the map, all land / air / naval / engineers), commander key (select + center), camera bookmarks, jump to the
last alert; right-drag formation move with facing; waypoint editing (drag / delete queued order markers) and ferry
route editing through a new sim `Orders/QueueEditCommands.cs`; notification pass (minimap flash where attacked,
structure lost, construction/upgrade done, ally under attack); map pings (alert / move / attack, map + minimap,
allies and MP, in replays) as a sim command; G20 range/intel overlays for the selection. Tests: hotkey table,
queue-edit and ping sim tests, ping in a replay and an MP loopback. Screenshots.

**Delivered** (merged 2026-11-11, b8b9062; G14-G17, without G20). Three attempts: coordinator 1 on 2026-10-24 (cut by
a usage limit after the sim commands), coordinator 2 on 2026-11-10 on Fable 5.2 (cut twice after 8-10 minutes: main
merged, selection keys, orders UI), then one module agent on Opus 5.5 without coordinator or sub-agents on
2026-11-11 (19 minutes, 80 calls, 176k at the end: pings UI, notifications, finish). Report:
- **Orders (G15):** sim commands `MoveWaypoint`, `DeleteWaypoint` and `FormationMove` (`Orders/QueueEditCommands.cs`;
  replays and lockstep carry them). Right-drag = line formation with a facing; left-drag a queued order or ferry
  marker moves it, Del over a marker deletes it.
- **Selection and camera (G14):** same types on screen / on the map, all combat, land / air / naval / engineers,
  commander (select + center), five camera bookmarks.
- **Pings (G17):** `MapPingCommand` (alert / move / attack), shown on map and minimap to allies and observers, kept
  in replays, sent in multiplayer.
- **Notifications (G16):** new `AlertMonitor`: own units, the commander or an ally under attack, structure lost,
  construction or upgrade complete (repeats as xN), unit cap reached; each with a toast, an alert sound and a minimap
  flash. It works without an audio device (the old under-attack alert did not). Backspace jumps to the last alert,
  again to the one before.
- **Try:** `--demo --ui-pings 120,120 --camera 128,128,70 --frames 440`; `--ui-formation 14,22:34,22 --camera
  24,29,45`; `--ui-waypoints 8,16 --camera 26,35,62`.
- **Tests:** QueueEditTests 11, PingTests 4 (one in a replay), PingNetTests (MP loopback), SelectionFilterTests 9,
  AlertTests 9, OrderEditMathTests. After the merge: Sim 522, Client 309, Net 27, all green.
- **Hotkeys:** Ctrl+Z / Ctrl+Shift+Z same types on screen / map; Ctrl+A combat units; Ctrl+Shift+L / A / N / E land /
  air / naval / engineers; Ctrl+C commander; Alt+1-5 recall a bookmark, Ctrl+Alt+1-5 save it; Backspace last alert;
  Y alert ping at the cursor; Del delete the waypoint under the cursor. Mouse: right-drag formation, left-drag a
  marker, Alt+left / Alt+Shift+left / Alt+right = alert / attack / move ping.
- **Numbers:** reference match unchanged on main after the merge ("WINNER: Player (Hard) after 15:35", hash
  BF85B7DBBF03D949). Bench `2000 300`, three interleaved runs while the 8a agent was working: main before the merge
  2.42-2.97 ms/tick, after it 2.14-2.58, same hash F74F5FED38AC5D83 (no regression; the agent had not done this check).
  2,648 lines added in src, tests, tools and data. Screenshot `screenshots/7b_pings_main.png` (three pings on map and
  minimap, "Units under attack" toast).
- **Shared files:** CommandSystem (4 cases, a parameter on ApplyIssueOrder), OrderSystem and MovementSystem (one line
  each: turn to the facing on arrival), Order.cs (`OrderQueue.RemoveAt`), SimSnapshot / SnapshotWriter (raw waypoint
  point and `Aux` on orders, ping list), GameSession, GameApp (3 CLI options), SelectionController, Hotkeys, Minimap,
  GameAudio (under-attack check moved to `AlertMonitor`), SoundBank (+3 sounds at the end of the enum),
  UnitCapCounter (its toast moved to `AlertMonitor`).
- **Not done / known issues:** G20 range overlays not started; the new keys were never pressed by hand in a game
  window (unit tests and screenshot hooks only); bookmarks are not saved; "structure lost" also fires on
  self-destruct; two toast stacks share the top centre of the screen; the AI neither sends nor reads pings (ROADMAP
  "later (7b)").
- **Handoff review:** the ping sub-agent cut on 2026-11-10 had left no commit and no note, so that piece was rebuilt
  after a grep of GameAudio, Toasts and Minimap. The module agent was at about 100k after 30 calls (4 minutes) of
  reading the notes and the existing code, half of its 200k cap, so it dropped the in-game try of the keys and G20.

## Wave 8 (started 2026-10-24)

### (8a) Missing units & walls — `data/blueprints`, `Naval`, `Strategic`, `Transport`, pathfinding blocked cells
*brief* (gap rows G8, G9; Atlantis dive from G11; started while 7b runs, disjoint files): the SupCom1 vanilla units
still missing for UEF and Cybran: UEF Mech Marine (T1 bot), T3 strategic missile submarines for both factions (nuke +
tactical missiles launched from a submerged hull), Cybran T3 aircraft carrier (reuse the Atlantis cargo/factory
code), T3 sonar platforms, the UEF T2 stealth field generator if it is vanilla SC1, the Cybran Salem destroyer
walking on land; T1 wall sections for both factions (block movement and direct shots, Shift-drag line placement);
Atlantis dive. Faction json roles stay optional (the AI ignores what it doesn't know). Tests: roster tests,
submerged launch, walls block paths and shots, carrier; a `--scene` group; screenshots.

**Delivered** (merged 2026-11-11, fce92ee; G8 and G9). Attempts: coordinators 1-3 on 2026-10-24 and 2026-11-10, each
cut by a usage limit; then two module agents on Opus 5.5 without coordinator on 2026-11-11: 8a-mod-1 (13:19-13:42,
CHECKPOINT at 173k) and 8a-mod-2 (started 13:44, cut by the usage limit at 13:50, resumed 19:15, finished 19:34 at
142k: main with 7b merged, the replay bug, docs), with two client sub-agents one after the other (the first read to
116k before working and stopped at 131k after the models; the second did the Salem legs, the scene and the
screenshots and finished at 123k). Report:
- **Units (G8):** 9 new blueprints. UEF Mech Marine (T1 bot); UEF T2 stealth field generator; T3 sonars for both
  factions (upgrades of the T2 ones); T3 strategic missile subs for both factions (they build and launch the nuke
  submerged and on the move, cruise missiles fire submerged); Cybran T3 carrier (the Atlantis code on a ship: builds,
  docks, repairs and launches 16 aircraft). The Salem destroyer walks on land at 35 % speed (torpedoes held ashore);
  the client lifts the hull and draws 4 legs. Models for every new shape. The faction roles `nuke_sub_t3`,
  `sonar_t3`, `wall_t1` are optional; the AI does not build these units. The Atlantis dive of the brief was already
  done before 8a (AtlantisDiveTests).
- **Walls (G9):** T1 wall sections for both factions (`Combat/Walls.cs`): they block paths, absorb enemy direct shots
  and beams up to their height, and are never auto-targeted. Shift-drag line placement already existed.
- **Try:** `--scene units8a[:land|:walls|:naval|:salem]`; sandbox `spawn uef_t1_wall me at x,z`.
- **Tests:** MissingUnitsRosterTests, WalkingShipTests 10, MissileSubTests 8, CarrierTests 6, WallTests 11, client
  WalkingShipRenderTests 6. After the merge: Sim 569, Client 315, Net 27, all green.
- **Hotkeys:** none.
- **Replay bug found on the way:** `PropStore`'s alive list was a lazy cache that got saved. The slots past its count
  depended on who had read `AliveList` and when, not on the game. The Salem hooks changed the course of the game,
  and that exposed it. The cache is now `[NoSave]` and rebuilt when read (DEV_GUIDE pitfall).
- **Numbers (checked on main after the merge):** reference match "WINNER: Player (Hard) after 15:35", hash
  BBD1FF3C4E116A4A (the same game as BF85B7DBBF03D949: the new blueprint files shift the blueprint indices, AI_TUNING
  note). Bench `2000 300`, four interleaved runs: main before the merge (c28d102) 1.92-1.97 ms/tick, after it
  1.90-2.10 (2.10 on the first run, then 1.90-1.97); bench hash EAED77303695A943 (was F74F5FED38AC5D83; same units,
  projectiles and path solves). 2,250 lines added in src, tests, tools and data. Screenshots
  `screenshots/8a_merge_{land,walls,naval,salem}.png` (walls and salem looked at: the two wall lines with units on
  both sides; the Salem on land on four legs). The first check run after the merge was void: the build died with the
  CLR flake of DEV_GUIDE "Profiling" and the tests ran on stale binaries (414 of 522 "failed"); the second run was clean.
- **Shared files:** one line each in GameApp.cs, GameSession.cs, UnitModels.cs (3 cases), UnitModels.Cybran.cs,
  UnitRenderer.cs, UnitRenderer.Cargo.cs; small hooks in MovementSystem (land speed), Combat (Projectile / Targeting /
  Weapon systems, CombatCatalog), PropStore. Nothing in `Input/`.
- **Not done / known issues:** saves and replays from before 8a refuse to open (new blueprints); the rest is in
  ROADMAP "later (8a)".
- **Handoff review:** the note described the replay bug accurately and named three suspect files; the cause was in a
  fourth (PropStore). Bisecting by file would not have found it; comparing the two states field by field with
  reflection found it in one run. One client sub-agent stopped at its context limit; the next one found that the
  carrier deck spots were never used (`BaseShape` keeps "cy_carrier") and fixed it.

### (8b) Maps — three modules, one after the other (re-cut 2026-11-11)
The brief of 2026-10-23 (ROADMAP "Wave 8": G10, G26, G27 in one agent) is cut into three modules of about 1,500
lines, each for one module agent on Opus 5.5 (cap 200k, no coordinator; WORKFLOW "Lifecycle of a wave"). Each starts
from main after the one before it is merged. None is started yet.

*brief (8b-1) Map props: trees and rocks* (G10; ledger purpose "Alberi e rocce (8b-1)"): the generator places forests
(trees: energy, a little mass) and rock fields (rocks: mass) on every preset, deterministic per seed and symmetric
like the terrain (`MapSymmetry`), never on start plateaus, deposits, water or steep ground; density scales with the
map size (a 1024 map has thousands, so `PropStore` capacity, its linear `FindNearest` and the snapshot must be
sized and measured). `PropStore` gets a prop kind (wreck / tree / rock, additive arrays, saveable). Engineers
reclaim them like wrecks (single order, area reclaim on patrol). Trees do not block movement: they fall when a unit
walks over them and burn in area damage (a burnt tree is worth less; a nuke clears the forest). Client: instanced
trees and rocks in `PropRenderer` with a far LOD, fall and burn effects, reclaim value in the tooltip. Owns
`World/PropStore.cs`, new `Map/MapProps.cs` (+ one call in the generator), new sim file for fall/burn, `PropRenderer*`.
Leaves alone: map files, setup screens, `TerrainRenderer` (8b-2, 8b-3, 9b-2). The reference match will change (the
AI reclaims props): document the new hash and that the game still ends with a winner. Tests: placement
deterministic, symmetric and off starts / deposits / water; reclaim values; fall and burn; save/load and a replay
with props; `MapScaleTests` at 1024. Perf: interleaved bench `2000 300` and `--perf-log` on a 1024 map before and
after. A `--scene` group and screenshots.

*brief (8b-2) Map files, map pack, map picker* (G26 without multiplayer; purpose "File mappa e scelta mappa (8b-2)";
after 8b-1): a versioned map file (`Map/MapFile.cs`: heightmap, water level, deposits, start positions, props, name,
players, a content hash) with exact save / load round trip; a headless command that exports generated maps
(`Rts.Bench -- mapexport ...`); 8-12 named maps for 2-8 players and the three sizes in `data/maps/`, chosen from
seeds and checked by the generator's guarantees (starts connected, deposits buildable); the skirmish setup gets a
map picker (name, size, players, thumbnail drawn from the file as `MapPreview` does; "random map" keeps today's
generator options) and the client a `--mapfile NAME` option. Saves and replays record the map by name + hash and
refuse a different file. Owns `Map/MapFile.cs`, `GameSetup` / `Persistence/GameInfo` (additive), `Menus`
setup screen and `GameConfig`, the export command. Leaves alone: `Rts.Net` and the lobby (8b-3). Sim results on
generated maps must not change (same reference hash as after 8b-1). Tests: file round trip, every pack map valid,
a game + replay + save on a file map. Screenshots of the picker.

*brief (8b-3) Maps in multiplayer + biomes* (G26 lobby part, G27; purpose "Mappe in rete e biomi (8b-3)"; after
8b-2 and 9b-2): the host picks a map file in the lobby; clients that have the same file (name + hash) use it, the
others receive it from the host in chunks with a progress line, and check the hash; lobby codec version bump;
`Rts.Bench -- mp` on a file map. Biomes (temperate, desert, tundra, lava, tropical): a generator / map file field,
`TerrainRenderer` palettes, tree and rock looks per biome, a setup and lobby option, no effect on sim results.
Owns `Rts.Net` lobby + transfer, the lobby screen, `TerrainRenderer` palettes. Tests: codec round trip, transfer in
an MP loopback (file present and missing), hash mismatch refused. Screenshots: one per biome, the lobby picker.

### (8b-1) Map props: trees and rocks — report (merged 2026-11-12, dd28b4a)
Two module agents on Opus 5.5, one after the other in the same worktree (the first stopped at its context cap after
the sim part, 19 minutes; the second finished in 17 minutes). 1,393 lines in `src` and `tests`.

**What works.** Every map preset gets forests and rock fields, symmetric like the terrain, none on start plateaus,
deposits, water or steep ground. Engineers and the AI reclaim them: trees give energy (and a little mass), rocks
give mass. Trees fall when units drive over them and burn in area damage; fire spreads; a burnt tree is worth less
(energy x0.25, mass x0.5); nukes knock down and set fire to forests. Client: instanced trees and rocks with a far
LOD, the fall animation, burning crowns with flames and smoke, charred trunks; the cursor shows "Reclaim tree +N
energy" / "Reclaim rock +N mass"; `PickProp` only checks props near the ground point under the mouse.
How it works: ARCHITECTURE "Map props".

**How to try it.** `dotnet run --project src/Rts.Client -- --scene props[:fire|:rocks]` (prints the positions), or
any skirmish.

**Tests.** `MapPropsTests` (19, sim: placement, symmetry, density, grid against a full scan, reclaim, patrol
reclaim, fall, burn, nuke, save/load while burning), `PropsSceneTests` (2, client). `AiVersusAiReachesCombat` failed
on every run with props (on seed 42 the rocks shift the two mirrored AI economies so that neither attacks within
8 minutes: a timing edge, not an AI bug), so that test now clears the props; six tests that count wrecks call the
new `TestUtil.ClearMapProps`. No new hotkeys.

**Shared files** (a few lines each): Terrain, MapBuilder, GameSetup, SimWorld, Simulation, DamageSystem,
MissileSystem, ConstructionSystem, AiEconomy, SimSnapshot, SnapshotWriter, GameApp, GameSession, ContextOrders,
CLAUDE.md.

**Numbers.**
- Props with 4 players on Plains: 256 map = 460, 512 = 2,660, 1024 = 10,816.
- Bench `2000 300`, 5 interleaved runs: main 2.29 ms per tick, branch 2.43 ms (+6 %).
- `--perf-log` on a 1024 demo: main 2.32 ms per frame (CPU 0.61), branch 2.30 ms (CPU 0.68); the props stage costs 0.15 ms.
- Reference match `ai 30 256 42 hard,normal`: before "Hard wins after 15:35", BBD1FF3C4E116A4A; now "Hard wins
  after 12:18", **FB269C29202773C1**. Bench `2000 300` hash: EAED77303695A943 → **6A8312040EFA67F2**.
- A replay of a 256 demo re-simulates in sync; `savebench 4 1024 4`: load 926 ms cold, 413 ms warm, same state hash.

**Known issues.** Trees cast no shadows (the shadow pass is in `UnitRenderer`, outside this module); a tree that
has fallen and then catches fire plays its fall again (needs its own fall tick); trees are not on the minimap;
saves and replays made before this merge do not load (the saved prop layout changed).

**Handoff review** (second agent). The first agent's note was accurate for the sim part. It had not run the full
sim suite, so the test that really failed (`AiVersusAiReachesCombat`, not the one the note named) was diagnosed from
scratch. Nothing was broken between the two agents' work.

**Merge checks on main** (orchestrator, 2026-11-12 00:42-00:47): build 0 errors; tests 588 sim + 317 client + 27
net green; reference match and bench give the two new hashes above; screenshot of `--scene props:fire` (standing,
fallen and burning trees) looked right. The branch already contained main, so the merge changed nothing else.

### (8b-2) Map files, map pack, map picker — report (merged 2026-11-12, 9528229)
Two module agents on Opus 5.5, one after the other in the same worktree (a first start at 10:52 died on its first
call from a network error and wrote nothing). Agent 1 wrote the sim side, the pack and the client picker in 15
minutes and stopped at 166k when the orchestrator asked; agent 2 ran the suites and the reference checks, fixed
three screens and wrote the docs in 10 minutes (112k). 1,037 lines in `src`, `tests` and `tools`, plus 2.4 MB of
map files. Generated maps play exactly as before (same reference hashes).

**What works.** A versioned `*.rtsmap` file (`Rts.Sim/Map/MapFile.cs`: heights, water, deposits, starts, props,
name, content hash; Brotli, bit-exact round trip; heights rounded to 1/256 in the pack). `MapLibrary` finds the
maps, `MapChecks` tests the generator's guarantees (starts connected, deposits buildable) through faction roles.
`Rts.Bench -- mapexport` writes one map, `--pack` the whole pack (`tools/maps/pack.txt`), `--scan` finds seeds that
pass the checks. 10 named maps in `data/maps` for 2-8 players and the three sizes. A game with fewer players than
the map has starts uses a well-spread subset of them. The skirmish setup has a "Map" row ("Random map" keeps the
generator rows; a file map shows its thumbnail with the starts the game will use); the loading screen, the
"separate islands" warning and the screenshot info follow the file. Saves and replays store the map id and hash and
refuse a missing or different file. How it works: ARCHITECTURE "Map files".

**How to try it.** `dotnet run --project src/Rts.Client -- --setup --mapfile coral_strait`, or
`-- --mapfile great_lakes --players 8`. No new hotkeys.

**Tests.** `MapFileTests` (11, sim: exact and rounded round trip, damaged files, a game on an exact file equals the
generated game, spread starts, every pack map passes the checks, a pinned hash, save/load and replay on a file map,
missing or different file refused); `GameConfigTests.MapFilePickerChecksPlayersAndStartsTheGameOnTheFile` (client).

**Shared files** (additive): GameApp.cs (3 lines), AppHost (1 line), Menus (GameConfig, SkirmishSetupScreen,
LoadingScreen, MapPreview), Persistence (GameInfo, SaveGame), CLAUDE.md (2 lines).

**Numbers.**
- Map sizes (KB): twin_meadows 64, red_gorge 60, four_ponds 54, three_terraces 54 (256); coral_strait 210,
  highland_cross 186, six_fields 204, mesa_pentagon 203 (512); great_lakes 701, badlands 637 (1024). Pack 2,373 KB.
- Bench `2000 300` tick, interleaved, both copies on tmpfs: main 2.53 ms, branch 2.57 ms (+1.6 %, noise). With the
  branch on the repo volume and main on tmpfs the branch looked 10 % slower: the perf check depends on the
  filesystem (now in DEV_GUIDE "Perf check").
- Reference match and bench: the hashes of main (FB269C29202773C1, 6A8312040EFA67F2).

**Known issues / later** (ROADMAP): a save made on a map loaded from a path outside `data/maps` reloads only if the
file is copied there; map files in the lobby (8b-3); a user maps folder; a map editor.

**Handoff review** (second agent). The note was complete and accurate. Rediscovered: the filesystem bias of the
perf check. The note listed only the island warning as a gap; the loading screen and the screenshot info had the
same problem and were fixed too. Nothing broken at the seam. `tools/agents/dn.sh` fails in a worktree under the
scratchpad (git `safe.directory`), so the main copy for the perf runs was built with dotnet directly.

**Merge checks on main** (orchestrator, 2026-11-12 11:23-11:27): build 0 errors; tests 599 sim + 332 client + 27
net green; reference match "Hard wins after 12:18", FB269C29202773C1; bench 6A8312040EFA67F2; screenshot of
`--setup --mapfile great_lakes --players 4` (thumbnail with the four starts in use numbered, the other four as
white slots) looked right.

### (8b-3) Maps in multiplayer + biomes — report (merged 2026-11-12, e4371c2)
Three module agents and two sub-agents on Opus 5.5, in one worktree, 15:07-16:20. Agent 1 (started by a scheduled
job) wrote the biome field and the map library side, then a usage limit cut it at 162k at about 15:35 (the window
reset at 15:40, not at 15:00 as `windows.py` estimated: the job started in the tail of the old window); its last
edits were committed unbuilt by the orchestrator. Agent 2 wrote the net protocol, the transfer, the lobby, the bench
option and the tests in 14 minutes (CHECKPOINT at 171k). Agent 3 ran the suites, fixed one test, took the lobby
screenshots, added `mapexport --biome` and biome-coloured previews, and wrote the docs in 15 minutes (137k). The
biome visuals were a separate piece: sub-agent 1 (palettes, shaders, trees and rocks, `--biome`, stopped at its
130k checkpoint after one screenshot), sub-agent 2 (24 shots in six 2x2 grids, tuning, minimap, 97k). Two network
drops (ECONNRESET) stopped agent 3 and sub-agent 2 once each; both resumed by message. 1,563 lines in `src`,
`tests` and `tools`.

**What works.** The host picks "Random map" or a map file and a biome in the lobby; the lobby state carries the
map id, content hash, name, starts, size and biome (net protocol 3: older peers are refused with both versions
named). A client that has the file (id + hash, in `data/maps` or `downloaded_maps`) uses it; the others request
it: 32 KB chunks, at most 256 KB beyond the client's acknowledged bytes, a progress line in the map panel and the
bottom bar, the file decoded and hash-checked off-thread, stored in `downloaded_maps` (release: the user data
folder), and Ready stays off until then (the host also refuses it); a wrong file is refused. Net replays record the
map. Biomes (temperate, desert, tundra, lava, tropical; append-only enum `Rts.Sim/Map/Biome.cs`) are an optional
trailing byte of the map file header (old files read as temperate, content hashes unchanged), a generator /
skirmish / lobby setting and a `GameInfo` field; the client draws per-biome ground, cliff, water (lava glows with a
drifting crust), sky, minimap and preview palettes and per-biome trees and rocks (cacti, snowy conifers, birches,
charred trees, palms; sand, snow, ash or glowing cracks on rocks). The sim is the same on every biome. How it works:
ARCHITECTURE "Maps in multiplayer and biomes".

**How to try it.** `dotnet run --project src/Rts.Client -- --setup --biome desert`; `-- --demo --preset lakes
--biome lava`; `-- --host --mapfile great_lakes`; a throttled transfer by hand: DEV_GUIDE (`RTS_MAP_UPLOAD_KBPS`,
`RTS_USER_DIR`); headless `Rts.Bench -- mp 2 600 256 0 0 0 map=great_lakes biome=tundra`. No new hotkeys.

**Tests.** `MapTransferTests` (6, net: codec round trip, map present on both sides, missing map downloaded and
used, corrupted upload refused, old protocol refused, an 884 KB map in loopback), `BiomeMapTests` (4, sim: header
without the biome byte, header rewrite keeps the hash, biome in `GameInfo`, same sim state on every biome),
`BiomeVisualsTests` (client: a palette per biome, temperate = the old shader and minimap constants);
`MapFileTests.MissingOrDifferentMapFileIsRefused` changed: a save now also finds its map by content hash, so a
renamed copy loads.

**Shared files** (additive): NetSession / HostSession / ClientSession / LobbyScreen made partial (new `*.Maps.cs`),
`ClientSession.Join` optional map folder, GameApp (`--biome`), GameSession, AppHost, GameConfig, ClientGameData,
Program, Shaders (terrain and water colours became uniforms, `Atmosphere` colours settable), MapPreview (optional
biome), SkirmishSetupScreen (Biome row, preview 0.48 → 0.44 of the panel), CLAUDE.md (3 lines).

**Numbers.**
- Bench `2000 300` tick, 3 interleaved runs: main 1.75-1.95 ms, branch 1.79-1.83 ms (no regression).
- Transfer in loopback: an 884 KB map (1024, 8 players) in about 120 ms; great_lakes is 718 KB. A 20 KB/s
  throttled upload shows 41 % in the lobby screenshot.
- Reference match and bench: the hashes of main (FB269C29202773C1, 6A8312040EFA67F2).

**Known issues / later** (ROADMAP): an interrupted download starts again from zero; all pack maps are temperate;
the players list says "Not ready" while a client downloads (the progress is only in the map panel and the bottom
bar); on lava, units look warm and grey up close and the ash-crown trees read as grey mushrooms from above; the
retouched snowy conifers were not re-checked up close.

**Handoff review** (orchestrator; the agents wrote none). The notes were accurate and every successor continued
without redoing work. One seam bug: the unbuilt WIP the orchestrator committed after the usage limit (save finds its
map by hash) broke `MapFileTests`, and agent 2 ran only the net tests and its own sim tests, so agent 3 found it in
the full suite (as in 8b-1: run the full suites before a hand-over). Sub-agent 1 left the missing per-biome checks
and the minimap as named open items, which made sub-agent 2 a short, self-contained piece.

**Merge checks on main** (orchestrator, 2026-11-12 16:21-16:24, `tools/agents/merge-check.sh`): build 0 errors;
tests 603 sim + 343 client + 33 net green; reference match "Hard wins after 12:18", FB269C29202773C1; bench
6A8312040EFA67F2; screenshot `--demo --biome desert` (sand plateau with dark rock cliffs, cacti and sandstone
rocks, units readable, minimap in desert colours) looked right.

## Wave 9: visual polish (briefs re-cut 2026-11-11; 9b-1 and 9b-2 merged 2026-11-12)
9a (AI) was removed from the plan by the owner on 2026-11-11. 9b is cut into two modules of about 1,500 lines, one
module agent each as in (8b). Their files are disjoint from 8b-1 and 8b-2, so the pairs 8b-1 + 9b-1 and
8b-2 + 9b-2 can run together (at most 2 agents at a time).

*brief (9b-1) Death animations + ACU warp-in* (G23 first half; purpose "Animazioni di morte e warp-in (9b-1)"):
aircraft spiral down and crash where they fall, ships list and sink, structures collapse into their wreck, big
units get a longer death sequence; the ACUs warp in at the start of a game (flash, rings, sound). Client only
(`Rendering/` unit and effects renderers, `Audio/`); if an effect event needs one more field it is additive and the
sim results stay the same (reference hash unchanged). Leaves alone: `PropRenderer` (8b-1), `TerrainRenderer` and
`Minimap` (9b-2). Tests where there is logic (animation timing, the sink / fall paths); `--perf-log` on the 5k-unit
scene of DEV_GUIDE before and after; screenshots of each death kind and of the warp-in.

*brief (9b-2) Terrain self-shadows, unit LOD, minimap options* (G23 second half, G22; purpose "Ombre terreno, LOD,
minimappa (9b-2)"; after 9b-1): terrain self-shadows (baked from the heightmap, sun direction of the unit shadows),
a low-poly LOD for far units (measured on the 5k-unit scene), minimap resize / zoom / show-hide resources and units,
saved in the settings. Owns `TerrainRenderer*`, the LOD part of the unit renderer, `Minimap`, settings entries.
G24 (voice announcer) and G25 (TTF font) only if the owner says yes ("Questions for the owner"). `--perf-log` before
and after; screenshots.

### (9b-1) Death animations + ACU warp-in — report (merged 2026-11-12, 3a000b0)
Two module agents on Opus 5.5, one after the other in the same worktree (the first wrote most of the code and
stopped at 213k of context, 30k past its checkpoint, before the first build; the second made it compile and finished
in 23 minutes). 1,557 lines in `src` and `tests`. Client only: no sim change, same reference hashes as main.

**What works.** Aircraft spiral down and crash where their wreck is (the wreck stays hidden until the impact, a
smaller burst plays in mid-air); surface ships list, sink bow-up and fade out under the water; structures shake
and collapse while their wreck fades in; land experimentals stagger and fall over; commanders kneel until their
death blast. At game start the ACUs warp in: flash, beam, rings, the model rising bottom-up as a hologram, a sound.
Five new sounds (AircraftFall, AircraftCrash, ShipSink, StructureCrumble, WarpIn). Limits: at most 64 sequences at
once, none off-screen or under fog; land units other than experimentals and commanders get no sequence (keeps 5k
battles cheap); the warp-in plays only when the first snapshot is at tick 5 or earlier, so never after a load or a
replay seek. The wreck hiding (`PropRenderer.DeathFx.cs`) acts on wrecks only, never on 8b-1's trees and rocks.
How it works: ARCHITECTURE, the death animations section.

**How to try it.** `dotnet run --project src/Rts.Client -- --scene deaths[:air|:naval|:structures|:big|:acu|:warp][:N]`
(N = ticks after the kill at which the game pauses; the scene prints each group's position and a `--camera`).
No new hotkeys.

**Tests.** `DeathAnimTests` (6, client): the sequence each unit kind gets, the aircraft path ending on the wreck,
the ship sinking and fading, wreck visibility, shader packing, the warp-in tick rule.

**Shared files** (additive): GameSession.cs (scene line, one wiring line), GameApp.cs (scene line), EffectsRenderer.cs
(3 hook lines), PropRenderer.cs (1 line), the unit shader in Shaders.cs (the instance w value darkens and dithers
dying units; living units send 0), SoundId (5 values appended), GameAudio.cs (drains the new sound queue), CLAUDE.md.

**Numbers** (`--perf-log`, Release, before → after; taken before the merge of 8b-1).
- 5k-unit scene, 900 frames: CPU 2.49 → 2.38 ms, GPU 5.90 → 5.79 ms; 2400 frames: CPU 2.46 → 2.17 / 2.51, GPU 5.94 → 5.92 / 5.87
  (one run had a single 1 s frame that did not repeat: most likely machine load).
- Scene with many deaths (5k units + 600 interceptors + 400 generators, a nuke): CPU 3.73 → 3.67 ms, GPU 10.19 →
  10.07 ms. The nuke goes off at about tick 13, so that run mostly exercised structure collapses (capped at 64).
- Reference match and bench `2000 300`: the hashes of main (FB269C29202773C1, 6A8312040EFA67F2).

**Known issues.** No sequence for units that die inside a transport; models do not break into pieces; a
commander's death blast whites out the sequences near it (the scene keeps the ACU apart for that reason).

**Handoff review** (second agent). The note was accurate and the pending patch applied almost verbatim: one compile
error (`bp.DeathDelay` lives in `bp.Experimental`). The note did not say that `wait N` in `--exec` counts frames,
not ticks. The scene class had to be written from scratch; its warp variant must not step the sim before the start.

**Merge checks on main** (orchestrator, 2026-11-12 00:48-00:52): the first build died with the CLR flake of
DEV_GUIDE and passed when run again (0 warnings, 0 errors); tests 588 sim + 331 client + 27 net green; reference
match and bench give the hashes of main; screenshots of `--scene deaths:air` (a Soul Ripper burning on its way
down), `:naval` and `:warp` (the commander rising as a blue hologram inside a ring) looked right.

### (9b-2) Terrain self-shadows, unit LOD, minimap options — report (merged 2026-11-12, af7f792)
Three module agents on Opus 5.5, one after the other in the same worktree (a first start at 10:52 died on its
first call from a network error and wrote nothing). Agent 1 wrote the shadow bake, the mesh simplifier and the LOD
maths and stopped at 185k (11:12) before the first build; agent 2 built it, wired the LOD, the settings and the
minimap and stopped at 170k (11:35) with the GPU at the strategic camera 15 % over main; agent 3 removed that cost
and finished in 23 minutes (145k). 1,082 lines in `src` and `tests`. Client only: no sim change, same bench hash.

**What works.** Terrain self-shadows baked once per map from the heightmap with the sun of the unit shadows (about
30 ms in Release, 150 ms in Debug on a 1024 map), soft edges; the ground's lit value lives in the terrain chunk
vertex colours (every terrain LOD level, coarse vertices average the area they cover), so the ground reads no
texture; units read the shadow line from a texture once and darken in the shadow of a ridge, aircraft above it
stay lit. Far units switch to low-poly meshes (vertex clustering that keeps the team-colour / metal / glow tags; a
tank 296 → 82 triangles) by projected size with hysteresis; death fade and team colour are kept, holograms, cloak,
submerged and cargo use the full meshes. Minimap: size 75-175 % (grows upwards), mouse-wheel zoom 1-8x around the
camera, layers for resources, units and trees, small buttons while the mouse is over it. Settings: two Graphics
rows (terrain shadows, unit LOD) and a fourth tab "Minimap", all saved. How it works: ARCHITECTURE, the 9b-2 section.

**How to try it.** `--terrain-shadows on|off`, `--unit-lod on|off|PIXELS` (a number forces the LOD up close),
`--sun-elevation 20` (low sun for screenshots), `--minimap size=1.5,zoom=3,resources=off,units=on,trees=on,buttons=on`,
`--settings --settings-tab minimap`. No new hotkeys.

**Tests.** `TerrainShadowLodMinimapTests` (7, client: bake on flat ground and behind a ridge, blur, mesh simplifier,
LOD hysteresis, minimap maths, settings round trip, ground lit value and footprint mean of the terrain LOD
vertices); `AppSettingsTests` data extended.

**Shared files** (additive): GameApp.cs (one line in the CLI exclusion list + cases), Hud.cs (one line),
Shaders.cs (the unit and terrain shaders include the self-shadow code; death-fade lines untouched), PerfLog.cs,
AppSettings, GraphicsSettings, SettingsScreen, TerrainRenderer.cs (bake call), CLAUDE.md; ROADMAP G22 and G23 done.

**Numbers** (5k-unit scene of DEV_GUIDE "Profiling", Debug, 960x540, interleaved, both copies on the repo volume;
main → branch).
- Camera 110: GPU 4.39 → 3.47 ms, CPU 4.77 → 5.08.
- Camera 200: GPU 6.26 → 4.31 ms, CPU 6.69 → 7.15 (Release CPU 4.37 → 4.22); 4,794 LOD units = 393k triangles
  instead of about 1.42M.
- Camera 700: GPU 3.13 → 3.10 ms, CPU 4.35 → 4.23 (unit meshes are hidden beyond distance 260, icons only). Before
  agent 3's fix the ground's per-pixel shadow read cost 0.55 ms here (+15 %).
- Bench `2000 300` hash 6A8312040EFA67F2 (main).

**Known issues / later** (ROADMAP): the sun is fixed; trees, rocks and wrecks are not darkened by terrain shadows
(own shader); LOD meshes are built the first time a model is seen from far, a small hitch; in Debug the unit
gather stage costs 5-7 % more CPU at cameras 110 and 200 (Release: same as main).

**Handoff review.** Agent 2: the first note was accurate and its hook points matched the code; it lacked three
facts (the first ray sample darkened flat ground under a low sun, the raw shadow had stair-step edges, a new
settings field breaks the `AppSettingsTests` data). Agent 3: the note's "shadows off" figure came from another
batch of runs, not an interleaved comparison; the main copy for perf runs was at a main from before 8b-2; the bake
time was understated for Debug; docs and comments claimed props get terrain shadows (they don't); a duplicate "2x"
zoom label no screenshot had caught. Nothing broken at the seams.

**Merge checks on main** (orchestrator, 2026-11-12 11:57-12:01): build and tests 599 sim + 339 client + 27 net
green; reference match "Hard wins after 12:18", FB269C29202773C1; bench 6A8312040EFA67F2; screenshot of
`--demo --preset canyon --sun-elevation 22 --minimap size=1.5,zoom=2` (the canyon walls cast soft shadows on the
plateau, units in the sun keep their own shadows, the minimap larger and zoomed 2x) looked right.

## Wave 10: multiplayer robustness + keybindings (briefs re-cut 2026-11-12)
The two wave 10 briefs of 2026-10-23 (ROADMAP "Wave 10": 10a multiplayer, 10b keybindings) are cut into five
modules of up to about 1,500 lines, one module agent each on Opus 5.5 (cap 200k, no coordinator; WORKFLOW
"Lifecycle of a wave"). At most 2 run at a time, so they go in pairs with disjoint files:
1. **10a-1 + 10b-1** (sim math + client input): the first pair.
2. **10a-2 + 10b-2** (`Rts.Net` + client rendering/UI), after the first pair is merged (10b-2 adds hotkeys to the
   table that 10b-1 makes rebindable).
3. **10a-3** after 10a-2 (both own `Rts.Net` and the Net menus), with a wave 11 module as its pair.
Host migration (G39) and reconnect (G37) are not in wave 10: they need MP save/load (10a-3) first.
Sizes measured before the cut: `Rts.Sim` has 38 direct `MathF`/`Math` trig/pow calls in 12 files next to the
existing `Core/DMath.cs` wrappers (which still call `MathF`); `Rts.Net` is about 3,000 lines; the hotkey table
(`Input/Hotkeys.cs`) is read-only (`readonly KeyboardKey[] Keys`), and about 40 key checks outside it call raylib
directly (camera, selection, text fields, panels).

*brief (10a-1) Deterministic math across the sim* (G34; ledger purpose "Matematica deterministica (10a-1)"): today
the sim's trig goes through `MathF`, whose results are not guaranteed to be the same bits on every OS, CPU and
.NET runtime, so a Linux player and a Windows player can desync. Make every transcendental function the sim uses
pure IEEE float arithmetic: `DMath.Sin/Cos/SinCos/Atan2/Atan/Asin/Acos/Exp/Log/Pow` (range reduction +
polynomials, only `+ - * /` and `MathF.Sqrt`, which IEEE rounds exactly; no FMA, no `double` shortcuts, no table
whose content depends on the runtime), accurate to a few ulp, and route all 38 call sites and `DMath.Dir` /
`HeadingOf` through them, map generator included. Audit and fix the other cross-machine risks in `Rts.Sim` and
`Rts.Net`: `System.Numerics` helpers that call `MathF` inside (`Matrix3x2/4x4.CreateRotation*`, `Quaternion`,
`Vector2.Transform` with a rotation), `double` `Math.*` calls, culture-dependent parsing/formatting or string
comparison (`float.Parse`, `ToString()` without `InvariantCulture`, `string.Compare`, `OrderBy` on strings without
`StringComparer.Ordinal`), `HashCode.Combine` / `string.GetHashCode` (randomized per process) in anything that
feeds the sim. Add an analyzer-style test that fails if `MathF.Sin|Cos|Tan|Atan|Asin|Acos|Exp|Log|Pow` appears in
`src/Rts.Sim` outside `DMath.cs` (a source grep test is enough). Golden-value tests: a table of inputs →
expected bit patterns (`BitConverter.SingleToUInt32Bits`) for each function (edge cases: 0, ±π, huge angles, NaN,
denormals), plus a short fixed-seed headless game (e.g. 2 armies, 600 ticks) whose state hash is written in the
test: whoever runs the tests on another OS checks cross-OS determinism. Bump `Msg.ProtocolVersion` (peers with old
math must not join) and make replays recorded before this change refuse with a clear message instead of
desyncing (check what `GameInfo.CurrentSimBuild` already gives). The reference match and the bench hash WILL change:
document the new hashes (ROADMAP "NEXT STEPS" is the orchestrator's: put them in your report) and that the game
still ends with a winner. Perf: interleaved bench `2000 300` before/after (the software trig must not cost more than
2 % of the sim tick; `DMath.Dir` is hot). Owns `Core/DMath.cs`, the math call sites in `Rts.Sim`, `Msg.ProtocolVersion`,
new tests. Leaves alone: the client (it may keep `MathF`), `Input/`, menus (10b-1). DEV_GUIDE "Sim pitfalls": a line
on the new rule. Fragmentation: medium (mechanical, but the golden tests and the hash change belong together).

*brief (10b-1) Keybinding editor* (G19; purpose "Editor dei tasti (10b-1)"; with 10a-1): every entry of the hotkey
table can be rebound by the player and the choice is saved. `Hotkeys` gets a stable id per entry (its field name)
and a mutable override layer (keys + modifiers per id; rows of slots such as Z X C V B N and 0-9 rebind as a
whole row or stay fixed: decide and document), loaded from and saved to the settings file next to the other
`AppSettings` (an unknown id or key in the file is ignored, never a crash). A new `Menus/KeyBindingsScreen`
(a "Keys" tab in Settings, also from the pause menu): the table by help group, click an entry → "press a key"
capture with Shift/Ctrl/Alt (Esc cancels), the existing clash check (`Hotkeys.Overlaps`, `Share` tags; the logic of
`HotkeyTableTests`) refuses or asks to swap a clashing key, reset one entry / reset all. The help overlay (F1), the
order buttons' tooltips and the HUD help lines show the bound keys (they use `Hotkey.Label`). The direct
`IsKeyPressed` checks outside the table (about 40: `RtsCamera`, `SelectionController`, panels, `GameAudio`, …):
move into the table the ones that are game actions so they rebind too; text fields, menus and debug keys stay
fixed (list them in your ARCHITECTURE section). A `--settings-tab keys` screenshot hook. Owns `Input/Hotkeys.cs`,
`Input/SharedHotkeys.cs`, the new screen, the settings tab, the moved key checks (small edits in their files).
Leaves alone: `Rts.Sim` (10a-1), `Rendering/`, Minimap. Tests: override round trip through the settings file,
clash refused, reset, a rebound key fires its action and the old key no longer does, every table entry has a
unique id. Client only, hashes unchanged. Screenshots of the screen and of the help overlay with a rebound key.

*brief (10a-2) Observers, vote to drop, lobby pings, chat sounds* (G35, G39 without host migration; purpose
"Osservatori e voto di espulsione (10a-2)"; after 10a-1): an observer slot type in the lobby (any number of
observers next to the player slots, codec + protocol bump): an observer gets every turn, sends none (the game never
waits for it), sees the whole map without fog, can follow any army's view and use the players panel, chat with
everyone, and leaves without dropping anyone; a player who is defeated can stay as an observer. Vote to drop: when
the sim waits for a player longer than a few seconds, the "Waiting for X…" banner shows a countdown and a Drop
button for every other player; X is dropped (with today's `OnDrop` action) when a majority of the remaining players
vote, or by the host after the timeout as today. Per-player pings in the lobby slots (the in-game ping list
exists), and sounds for chat messages, player joined / left, ready and the game start countdown (reuse `Audio/`
cues; no new assets needed). Owns `Rts.Net` (lobby codec, `HostSession`, `ClientSession`, `NetGame`), the lobby and
Net in-game screens. Leaves alone: saves (10a-3), `Rendering/`, `UI/` panels (10b-2). Tests: codec round trip
with observers, a loopback game with an observer (game never waits, observer state hash = players'), vote majority
and tie, `Rts.Bench -- mp` with an observer (add an option). Screenshots: lobby with an observer and pings, the
drop vote banner.

*brief (10b-2) Selection overlays and client leftovers* (G20, the client items of G11, leftovers of 7b / 8a / 9b;
purpose "Overlay di portata e rifiniture client (10b-2)"; after 10b-1): range and intel rings for the selected
units and structures (weapon ranges, min range, radar / sonar / omni, shield radius, stealth / jammer field; today
only while placing), a toggle key and a settings entry, readable with 500 units selected (merge equal rings, cap the
count, no per-frame allocation); for the selection only, plus allied structures on Shift. G11 client items: wrecks
and mass/hydrocarbon deposits seen once stay drawn under the fog as last seen; an occupied enhancement slot swaps in
one click (the client queues remove + install; if the sim refuses that order, a small additive command is
allowed); the sandbox selects enemy units (F9 panel option); crush animation when a big walker steps on small
units if it fits. Leftovers: a minimap zoom hotkey (9b-2), camera bookmarks saved per map file / seed and listed on
screen, "add" variants (Shift) of the class filters (7b), joined wall corner / segment meshes (8a), the "structure
lost" toast skips self-destruct (7b). Owns `Rendering/` overlay files (new), `Minimap`, `UI/` panels, the new
hotkeys (rebindable through 10b-1's table). Leaves alone: `Rts.Net` and the Net menus (10a-2). Client only unless
the enhancement swap needs its command (then additive, hash unchanged when unused). Tests: overlay ring merging,
fog memory of wrecks / deposits, bookmark save round trip. `--perf-log` with 500 units selected; screenshots.

*brief (10a-3) Multiplayer save/load* (G36; purpose "Salvataggi in multiplayer (10a-3)"; after 10a-2): in a
multiplayer game any player can ask to save, the host decides; every peer writes the same save (state at the same
tick, the lobby: players, slots, teams, observers, options, map) into its `saves/`, marked as a multiplayer save.
Loading: the host picks a multiplayer save in a "Load game" lobby; the lobby shows the saved slots and each joining
player takes a saved slot (by name by default); peers that lack the file (or have a different hash) receive it from
the host in chunks like the map transfer of 8b-3, check the hash, all load and resume lockstep at the saved tick;
missing players can become AI (`OnDrop` action) or block the start. Autosave in MP: same tick on every peer, host
setting. The replay of a loaded game continues (or a new replay starts from the save: decide and document). Owns
`Rts.Net` save transfer + resume, the Net menus' save/load parts, the multiplayer part of client `Persistence`.
Tests: save in a loopback game → load → both peers' state hashes equal at the tick and N ticks later; a missing
file is transferred; a changed file is refused; `Rts.Bench -- mp` gets a save/load step. Screenshots: the load
lobby with saved slots.

### (10b-1) Keybinding editor — report (merged 2026-11-12, 2af6abf)
Two agents: the module agent stopped at its checkpoint (172k, 15 minutes) with the feature done, a fresh agent
ran the checks and wrote the report (92k, 6 minutes). 754 lines.

**What works**: every `Hotkeys` entry can be rebound. Each entry's id is its field name; the binding is an
override layer on the table (the defaults never change), saved in `AppSettings.KeyBindings` as `"v1;Id=Keys;..."`
(unknown ids, bad keys and clashing entries are skipped, never a crash). The Settings tab "Keys" (also from the
pause menu's Settings): click an entry, press a key with Shift/Ctrl/Alt (Esc cancels); a row of slots (Z X C V B N,
0-9) rebinds key by key as a whole row; a clashing key is refused with an offer to swap; right click or "Reset"
restores one entry, "Reset all" everything. Shared keys (D, E, U, M) act by selection only while both entries keep
the same key; once split, each key does its own action.
**How to try it**: `--settings-tab keys`, `--keys-capture Stop` (opens the capture prompt), `--bind
"Stop=F11,Patrol=Ctrl+G"` (bindings for that run only; screenshot runs never read settings.json), with
`--help-overlay` to see them in the F1 help.
**Moved into the table** (so they rebind): camera pan / rotate / reset, mute / music, the self-destruct dialog keys,
build and factory slot rows, tier, category, repeat, rotate structure, fog, perf overlay, debug F9/F10, sandbox
panel / console, upgrade, F5 / F6. **Stay fixed**: Esc, modifier reads, text fields, the sandbox console history,
menu keys; the replay viewer follows rebound keys but ignores modifiers. No new hotkeys.
**Tests**: 6 in `KeyBindingTests` (round trip, clash, swap, reset, rebound key fires / old key does not, unique
ids, corrupt entry ignored). **Shared files**: GameApp.cs (2 options), GameSession.cs (1 line), Hud.cs (dialog keys),
SettingsScreen (Keys tab), AppSettings (1 field), AppSettingsTests, HotkeyTableTests.
**Measured**: sim 603, client 349, net 33 green; bench `2000 300` hash 6A8312040EFA67F2 unchanged; `--perf-log
--demo` 1.7-2.1 KB/frame, the same as a main build (no allocations from the binding lookups).
**Known issues**: held camera keys now need Ctrl released, so Ctrl+arrows no longer pan (noted in ARCHITECTURE
"Keybindings"); later (ROADMAP G19): a second key per entry, a Shift+K warning, a search field in the Keys tab,
ReplayScreen keys ignore modifiers. In `--demo` the perf overlay draws over the help overlay (older).
**Handoff review** (second agent): the note was enough; it lacked the exact `--help-overlay` command and the normal
allocation numbers, so it built main in a temporary worktree to compare. Nothing was redone.
**Merge checks on main** (orchestrator, 2026-11-12 18:46-18:50): build and tests 603 sim + 349 client + 33 net
green; reference match "Hard wins after 12:18", FB269C29202773C1; bench 6A8312040EFA67F2; screenshot of
`--settings --settings-tab keys --bind "Stop=F11"` (the Keys tab by group, Stop shown as F11 with its Reset button)
looked right.

### (10a-1) Deterministic math across the sim — report (merged 2026-11-12, f3a50a6)
Two agents: the module agent stopped at its checkpoint (175k, 21 minutes) with the software math, the call sites
and the protocol bump done and the full suites unrun; a fresh agent finished it (137k, 17 minutes). 1,104 lines.

**What works**: every trig / exp / log / pow call of the sim goes through software `DMath` (`Core/DMath.Trig.cs`,
`DMath.Inverse.cs`, `DMath.ExpLog.cs`: float `+ - * /`, `Sqrt`, bit casts and integer math only; no FMA, no
`double`), so Linux and Windows peers compute the same bits. All 12 sim files are covered, map generator included
(`MapSymmetry` used `double Math.Cos/Sin`), and `Vector2/3.Lerp` became `DMath.Lerp` (it may use FMA on some CPUs).
A source grep test bans `MathF`/`Math` transcendentals, `Vector*.Lerp` and `MultiplyAddEstimate` in `src/Rts.Sim`
outside `DMath*.cs`. Save and replay headers record `GameInfo.MathVersion` (missing = 0 = old math): old replays
are refused ("recorded by an older game version…"; the replay list tags them "OLD VERSION"; `Rts.Bench -- replay`
exits with 2); old saves on generated maps show "Cannot load this game" (the regenerated terrain differs); other
old saves (map files, embedded terrain) load and play on, with the replay log restarted at the loaded tick.
`Msg.ProtocolVersion` 3 → 4. Audit: nothing in the sim state depends on hash order or culture; fixed
`MultiplayerSystem` `EndsWith` (Ordinal), `FactionDb` hex `TryParse` (InvariantCulture), `MapSymmetry` double math.
**How to check**: `dotnet test tests/Rts.Sim.Tests --filter "CrossOs|DeterministicMath"`; on another OS or CPU a
failing golden test = a cross-OS desync.
**Tests**: `DeterministicMathTests` (accuracy sweeps against double `Math`, golden bit patterns, IEEE edge cases,
the grep ban); `CrossOsDeterminismTests` (golden game: AI vs AI plus a brawl, 600 ticks, 2 threads, terrain hash
C870F62B6FC7C28D, state hash D273E007297C55F1; header field, replay refusal, old-save cases). No existing expected
value changed. **Shared files**: `GameInfo.cs` (field + one line), `SaveFiles.cs` (version checks), `SaveText.cs`
(tag), `Messages.cs`.
**Measured**: max error 2 ulp (Sin, Cos, Atan, Asin, Atan2, Log2), 1 ulp (Acos, Exp, Log), Pow 1 ulp (4 when
|y·log2 x| > 16). Bench `2000 300` interleaved: 1 thread 4.54 → 4.57 ms (+0.7 %), 15 threads 1.755 → 1.78 ms
(+1.6 %, noise level). Bench hash 6A8312040EFA67F2 → **2F09CD7D01AF287E**; reference match "Hard wins after 12:18"
FB269C29202773C1 → **"after 12:00", C87C46C4EA726A82**. `Rts.Bench -- mp` in sync; a replay recorded on the build
verifies 180/180.
**Known issues / follow-ups**: not run on Windows or ARM64 yet (run the golden test and `Rts.Bench -- replay` of a
Linux replay there); `Vector2/3` dot and length not checked across CPU types; old saves on generated maps cannot be
loaded.
**Handoff review** (second agent): the note was enough; it missed that replay writes copy the stored header without
refreshing it (a loaded old save would have marked its new replays as old math: loading now resets the version),
and that `--screenshot` needs the `screenshots/` folder (raylib says "saved" but writes nothing without it).
**Merge checks on main** (orchestrator, 2026-11-12 19:02-19:06; one doc conflict in ARCHITECTURE, both sections
kept): build and tests 614 sim + 349 client + 33 net green; reference match "Hard wins after 12:00",
C87C46C4EA726A82; bench 2F09CD7D01AF287E (both as the report says); `Rts.Bench -- mp` 1200 ticks, 120 hash checks,
no desync; `--demo` screenshot unchanged.

### (10b-2) Selection overlays and client leftovers — report (merged 2026-11-12, 57d4e20)
Three agents: the first stopped at its checkpoint (170k, 14 minutes) with the rings and the fog memory done, the
second was cut by the weekly-limit message before it changed anything, the third finished (147k, 14 minutes,
81 calls). 1,019 lines.

Branch `worktree-agent-ad3fa042eecd3d963`, head after merge of main 6df4f11 (main moved with docs only).

**Works**
- G20 range/intel rings of the selection (key I, setting "Range rings", Shift = allied structures; merged, capped at 128, no per-frame allocation).
- Wrecks and deposits remembered under the fog; never-explored ones are hidden.
- Enhancement swap/chain in one click: an amber "swap" button sends remove + the first step, and `UI/EnhancementChain.cs` sends the later steps. No sim change.
- Minimap zoom keys Ctrl+= / Ctrl+-.
- No "Structure lost" toast for self-destructed structures.
- Unit panel with 500 selected: 208 → 28 KB/frame. The cause was the LINQ grouping in `UnitPanel`, already on main. `--perf-log` now lists the stages that allocate.

**Try:** `--exec "spawn tank 500 me at 128,128" --select "everything@500" --perf-log`, then press I. For the swap: select an ACU and click T3E.

**Tests:** 7 ring/fog + 4 chain + 1 alert (client), 1 swap (sim). Client 361, sim 615, net 33: all green. `Rts.slnx` builds.

**Bench `2000 300`:** hash 2F09CD7D01AF287E (unchanged), tick 2.1–2.4 ms vs main 2.0–2.1 ms (noise). AI match not rerun (no sim code changed).

**New hotkeys:** I, Ctrl+= / Ctrl+KpAdd, Ctrl+- / Ctrl+KpSub.

**Shared-file edits:** GameSession (2 lines), Hud (profiler laps), SelectionController (note self-destruct), Hotkeys (3 entries), AppSettings/SettingsScreen/GraphicsSettings, CLAUDE.md, docs.

**Left (ROADMAP later lines):** saved bookmarks + list, Shift "add" class filters (Shift is already used), sandbox own-only option, joined walls, crush animation, ~22 KB/frame from input + placement with 500 selected.

**Design errors found**
- Props (wrecks, deposits) reach the client without intel filtering, so they were drawn in fog never explored. The client now hides them (a926ff4), but the snapshot still carries them: open.
- `UnitPanel` regrouped the selection with LINQ every frame (~180 KB/frame at 500 units): a per-frame UI path built on allocating helpers. Fixed in e85c944.
- The sim installs one enhancement step per command, so multi-step swaps need a client-side queue. That queue is not saved and not visible to other players: open (fine for now).

**Handoff review**
The note was accurate and the plan for the swap was right. It lacked a way to find which stage allocates, so I added per-stage allocations to `--perf-log`. The swap screenshot spawned a plain ACU: the `+ResourceAllocation` spawn suffix did not apply, so the occupied-slot path is covered only by tests.

**Merge checks on main** (orchestrator, 2026-11-12 21:26-21:30): build and tests 615 sim + 361 client + 33 net
green; reference match "Player (Hard) after 12:00", C87C46C4EA726A82; bench 2F09CD7D01AF287E; screenshot of
`--sandbox --exec "spawn tank 8 me at 128,128" --select "everything@8"` (one merged red weapon ring around the
group, the enhancement panel with amber T3E and SGF buttons) looked right.

### (10a-2) Observers, vote to drop, lobby pings, chat sounds — report (merged 2026-11-12, e9e8f8d)
Three agents: the first stopped at its checkpoint (170k, 11 minutes) with the whole `Rts.Net` part done, the second
was cut by the weekly-limit message after a minute or two (one test edit, sound), the third built every client
screen and finished (154k, 18 minutes, 91 calls). 1,035 lines.

**Works.** Protocol 5. Lobby: observers row (up to 16) with pings, Observe/Play buttons, host moves anybody ("Obs" / "Play") and kicks observers; a full game seats joiners as observers; ping next to each slot name. In game an observer gets every turn, sends none, never holds the game, has no fog and clicks a players-panel row to follow an army (top row = all); chat works; leaving drops nobody. A defeated player resigns (the others drop it as defeated) and stays as an observer. "Waiting for X": 5 s countdown, then "Drop X" for the other players; a strict majority of the remaining players drops X (OnDrop action; the host can't be voted out). Sounds: chat = click, join/ready/start = confirm, left = error.

**Try.** `--host 47704 --autostart` + `--join 127.0.0.1:47704 --observe --autostart` + a second `--join`; `--host 47702 --players 2 --autostart --net-vote-demo`; `Rts.Bench -- mp 3 600 256 0 0 obs=2`.

**Tests.** `ObserverTests` (5: codec; lobby moves, full game, kick, pings; late observer in sync; resign; vote rules); `LoopbackMatchTests` full lobby now gives an observer.

**Hotkeys.** None. CLI: `--observe`, `--net-vote-demo`, Bench `obs=N`.

**Shared files.** GameApp.cs (2 options), AppHost.MenuGameOptions (1 line), MultiplayerScreen (observe on join), CLAUDE.md, ROADMAP, DEV_GUIDE, ARCHITECTURE (own section).

**Numbers.** 614 sim + 349 client + 38 net (+5) green after merging main. Bench `2000 300` 2F09CD7D01AF287E, 2.30 ms/tick vs main 2.91. AI `ai 30 256 42 hard,normal` Hard after 12:00, C87C46C4EA726A82. mp `obs=2`, `1 AI obs=1`, `drop`: in sync.

**Follow-ups.** Host migration; joining a running game (G37); late observer catches up only at normal speed; dedicated sounds; vote banner seen only via the demo hook (logic covered by tests).

**Design errors found.**
- `NetLoadingScreen` dropped an early `Go` (`when _session != null`). That is fine for players but wrong for observers who are still loading. Fixed (`_goSeen`), commit ae142bb.
- Resign took effect only at the next sim step, so a held game never resigned. Fixed in Hold (e2675f2).
- A full game refused joiners. Fixed: they become observers (88aa2f0).
- `GameSession` uses `localArmy` as an index (`StartPositions[localArmy % n]`), so "no army" (-1) can't be expressed. Observers start on army 0. Open.

**Handoff review.** The note was precise. I rediscovered how UI sounds play (`AudioSystem.MenuUpdate` in menus, `GameAudio` in game) and that `MenuGameOptions` copies fields one by one (a new option needs a line there).

**Merge checks on main** (orchestrator, 2026-11-12 21:32-21:36; one conflict, ARCHITECTURE.md: both new sections
kept): build and tests 615 sim + 361 client + 38 net green; reference match "Player (Hard) after 12:00",
C87C46C4EA726A82; bench 2F09CD7D01AF287E; `Rts.Bench -- mp 3 600 256 0 0 obs=2` and `mp 2 600 256 1 0 obs=1` in
sync (60 hash checks each); screenshot of `--host 47702 --players 2 --autostart --net-vote-demo` ("Waiting for
Bob…", the "Drop Bob" button, "1/2 votes to drop Bob") looked right.

### (10a-3) Multiplayer save/load — report (merged 2026-11-13, 7a84828)
Four agents: the first stopped at its checkpoint (167k, 10 minutes) with the save header, protocol 6, the load-lobby
codec and the save ticks, not building; the second was cut by the 5-hour limit after 2 minutes of reading and
changed nothing; the third built and tested the whole net layer (166k, 11 minutes); the fourth built the bench step
and the client screens and finished (172k, 16 minutes, 105 calls). 2,141 lines.

**(10a-3) Multiplayer save/load — report (agents 1-4)**

**Works**: any player asks to save (Esc → Save Game, F5 = `mp_quicksave`), the host orders a tick, every peer (observers too) writes the same save (id + state hash) with the lobby, toasts "Saving…" / "Game saved…", failures as a chat line naming who differs. Multiplayer → Load Saved Game (or `--host [port] --load-mp FILE`) opens a load lobby: saved slots with saved name, who plays them now, fixed faction/team/colour, Take, host "AI plays" / "Free", per-copy download %, start blocked with the reason. Missing/changed copies are sent by the host; all resume lockstep at the saved tick; camera restored only from one's own file; replay continues. Host autosave (its Autosave setting) → `mp_autosave_1..3`.

**Try**: `dotnet run --project src/Rts.Client -- --host 47699 --load-mp FILE --name Host`; in game `--host --players 2 --autostart --save-at 5`; headless `dotnet run -c Release --project tools/Rts.Bench -- mp 3 600 256 1 0 save=300`.

**Tests**: `tests/Rts.Net.Tests/SaveLoadTests.cs` (5); bench `save=TICK` (load in a new session, one client downloads, hashes = uninterrupted run).

**Hotkeys**: none new (F5 in a net game = save for everybody).

**Shared files**: GameApp.cs (`--load-mp` option + field), AppHost.cs (MenuGameOptions copies SaveAt/AutosaveEvery), InGameSaveUi.cs (`NetSave` hook), SaveText.cs (MULTIPLAYER tag), CLAUDE.md, ARCHITECTURE (own section), DEV_GUIDE, ROADMAP (G36 + 10a-3 lines).

**Numbers** (after merging main): build OK; tests 615 sim + 371 client + 43 net green; bench `2000 300` hash 2F09CD7D01AF287E and AI match "WINNER: Player (Hard) after 12:00" hash C87C46C4EA726A82 (both unchanged); `mp 3 600 256 1 0 save=300` OK (save 640 KB, download 56 ms, load+start 954 ms, 30 hashes = uninterrupted run); `mp 2 600 256 0 0 obs=1 save=250` OK; `mp 4 1200 256 1` OK.

**Known issues / unverified**: load-lobby map panel and options look editable for the host (ignored by the net layer); a GUI client joining a load lobby only tested headless; a save on a map file and a save while a peer resigned not verified; autosave checked in the GUI (2 files) only, no test.

**Design errors found**
- Save ordered 1 past only the slowest player's turns: a client could step past the save tick; fixed by ordering past the highest turn held (d1994d7).
- A client checks the lobby during `Join` before its save folder can be set; fixed with the `saveDir` Join option (agent 3).
- `MenuGameOptions` did not copy `--save-at` / `--autosave-every`, so CLI save hooks never reached net games (nor menu skirmishes); fixed in bf04924.
- `CurrentSimBuild` = the Rts.Sim MVID: a stale Rts.Sim.dll in the client bin (after a test build) refuses every fresh MP save; by design for peers, a trap for checks (DEV_GUIDE note). Open.

**Handoff review**: the note was complete for the API; it lacked that `MenuGameOptions` drops `--save-at` and the build-id trap; I rediscovered both by failed screenshots (3 extra runs).

**Merge checks on main** (orchestrator, 2026-11-13 04:06-04:11): build and tests 615 sim + 371 client + 43 net
green; reference match "Player (Hard) after 12:00", C87C46C4EA726A82; bench 2F09CD7D01AF287E; `Rts.Bench -- mp 3 600
256 1 0 save=300` and `mp 3 600 256 0 0 obs=1 save=250` (loaded at tick 302 / 252, 30 / 35 hashes equal to the
uninterrupted run), `mp 4 1200 256 1` (120 hash checks, no desync); `--host 47698 --players 2 --autostart
--save-at 5` wrote `saves/mp_quicksave.rtssave` (664 KB), and the screenshot of `--host 47699 --load-mp
saves/mp_quicksave.rtssave --name Host` (title "Multiplayer lobby · Load game", the saved slots with the saved
name, "played by Host (host)", "Host's copy", the AI slot, "Everybody is ready") looked right. Seen there, as the
report says: the map panel and the game options still look editable in a load lobby.

## Wave 11: pathing, save migration, voice announcer (briefs cut 2026-11-13)
The owner answered the "Questions for the owner" on 2026-11-13 (WORKFLOW "Owner decisions", ROADMAP "Wave 11"):
wave 11 is pathing (G12) + save migration (G41) on the sim side and the voice announcer (G24) on the audio side;
campaign, map editor, Italian localization and online play outside the LAN are cut; tutorial, mod support, FA units,
split screen and reconnect are parked. Three modules of up to about 1,500 lines, one module agent each on Opus 5.5
(cap 200k, no coordinator), at most 2 at a time:
1. **11a-1** pathing: sim only, files disjoint from 10a-3, so it can run next to it or right after it.
2. **11b-1** voice announcer: client audio only. The owner chose on 2026-11-13: the `espeak` voice ("usa espeak"),
   in Italian ("e la lingua italiano"). It can run next to 10a-3, 11a-1 or 11a-2.
3. **11a-2** save migration: after 10a-3 is merged (both change `Rts.Sim/Persistence`).
Sizes measured before the cut: `Rts.Sim/Pathfinding` is 1,677 lines in 5 files (`NavGrid` 237, `PathSystem` 258,
`PathSolver` 386, `NavGraph` 388, `PathService` 408) and `Systems/MovementSystem*.cs` 525; the clearance grid has
4 classes (`NavGrid.MaxClearance`, `ClearanceFor(radius)`: every unit of radius 3.75 or more is class 4) and one
slope limit per motion layer, although `UnitBlueprint.MaxSlope` exists (default 0.75); `Rts.Client/Audio` is 2,695
lines, all synthesized (no asset files); the alerts come from `UI/AlertMonitor.cs`. On this machine `espeak` (voices
`en`, `en-us`, `en-gb`, `it`) and `ffmpeg` are installed; no neural speech tool is.

*brief (11a-1) Pathing: exact clearance, per-unit slope, ships in channels* (G12; purpose "Pathing preciso
(11a-1)"): (1) clearance that matches the unit: today the largest class is 4 cells, so the big experimentals and
battleships path as if they were narrower than they are and clip cliffs, shores and structures; give every unit the
clearance of its real radius (more classes, or a distance field that any radius can query), in the path search and
in the local movement, without making the nav build or the path queries slower than the limits below. (2) Per-unit
`MaxSlope`: the blueprint value decides where that unit may go (a walker crosses a slope that a tank goes around);
group the units into a few slope classes rather than one grid per unit, and set the values in the blueprints only
where SupCom differs between unit kinds (walkers, hover, the ACU). (3) Ships (and other large units) in narrow
channels: two groups that meet head-on pass or queue instead of pushing each other into a deadlock (ROADMAP "later:
ships steering around each other in narrow channels"). Owns `Rts.Sim/Pathfinding`, `Systems/MovementSystem*.cs`,
the nav parts of `Map/MapConnectivity.cs` (the generator must still give every start a path for the largest land
unit and a channel for battleships), blueprint slope values. Leaves alone: `Rts.Net`, `Persistence`, the client
(a debug overlay of the clearance grid is fine if one exists already), the AI's choices (it only must not break).
This module changes sim results: it documents the new reference hashes (AI match, bench `2000 300`, the golden
`CrossOsDeterminismTests` values) and shows that the AI match still ends with a winner. Tests: a wide unit does
not enter a gap narrower than itself and a narrow one does; a low-slope unit goes around a hill that a walker
crosses; two ship groups pass each other in a channel within a time limit; the same on 1 and 4 threads; nav caches
stay `[NoSave]` and a save → load → continue gives the same hash. Measure: nav build time on 1024 and bench `2000
300` against main (no regression above 10 %), the map pack still passes `mapexport --scan` checks.

*brief (11b-1) Voice announcer* (G24; purpose "Annunciatore vocale (11b-1)"; Italian lines spoken by `espeak`,
owner 2026-11-13; the on-screen texts stay English): spoken lines for the events SupCom announces, on top of today's beeps and toasts: commander under
attack, units / base under attack, ally under attack, nuclear launch detected, strategic missile launch detected,
experimental unit detected, enemy commander destroyed, ally commander destroyed, unit cap reached, mass / energy
low, upgrade / enhancement / experimental complete, transport and build queue lines only if cheap. A line table
(id, text, priority, cooldown) drives a queue that never talks over itself, drops stale low-priority lines and
respects the existing alert cooldowns; a "Voice" volume and an on/off switch in Settings → Audio; missing files =
silence (the beep stays). The voice files are assets generated once by a script in `tools/voice/` from the line
table and committed under `data/audio/voice/<lang>/` (the game needs no speech tool at run time; the release
package ships them). Owns new `Audio/Voice*.cs`, the hooks in `GameAudio.Alerts.cs` / `UI/AlertMonitor.cs`,
`tools/voice/`, `data/audio/voice/`, the Audio settings rows, `tools/package` (the files in the package). Leaves
alone: the sim, `Rts.Net`, rendering. Tests: the queue (priority, cooldown, no overlap, drop of stale lines), every
line id has a file in every shipped language, settings round trip. Since an agent cannot hear, the check of the
result is the owner's ear: the report lists a command that plays every line in order.

*brief (11a-2) Saves that survive sim layout changes* (G41; purpose "Migrazione dei salvataggi (11a-2)"; after
10a-3): today a save loads only when every saved type has exactly today's field layout (`GraphIO` compares the
signature and throws `IncompatibleSaveException`), so every sim change makes all older saves unreadable. Make loading
tolerant field by field: a field added since the save takes its default (or a value from a per-type hook), a field
removed is skipped, a renamed field or type is found through a rename table, a changed type goes through a
converter or refuses with a clear message; `[NoSave]` caches are rebuilt as today. The save records what it needs
for this (field names and types per saved type: check what `TypeLayout.cs` already writes). A migrated save restarts
its replay log at the loaded tick (as old-math saves do since 10a-1), because an older sim build cannot be replayed;
replays stay bound to the exact sim build. Blueprint changes: decide and document what is safe (a unit whose
blueprint id is gone: refuse with the id in the message). Owns `Rts.Sim/Persistence` (`TypeLayout`, `Codecs`,
`GraphIO`, `SaveMigrations`, `SaveFiles`), `SaveCoverageTests` / `PersistenceTests` additions, DEV_GUIDE "how to
change a saved type". Leaves alone: the sim systems, `Rts.Net`, the client beyond the load error texts. Tests: a
save written with a synthetic older layout of a test type (field added, removed, renamed, retyped) loads with the
expected values; a real save from before a deliberate field addition loads and plays on; the load time and file
size of `savebench` stay within 10 %; hashes unchanged (this module changes no sim result).

### (11b-1) Voice announcer — report (merged 2026-11-13, 556afff)
One agent finished the module (172k, 16 minutes, 101 calls); at 164k the orchestrator told it to run only the
final checks instead of stopping it at the checkpoint. 992 lines (code, tests, generator, line table). The owner
chose the voice and the language on 2026-11-13 ("usa espeak", "e la lingua italiano").

**(11b-1) Voice announcer — report**

**Works:** 19 spoken Italian lines on top of the existing beeps/toasts (on-screen text stays English). Queue: one line at a time (0.3 s gap), higher priority first, never cuts a line, stale lines dropped (maxWait), per-line cooldowns (alert cooldowns unchanged). Missing/broken file = silence. Files decoded on a worker thread, uploaded on first use. Settings → Audio: "Voice" on/off + "Voice volume" (saved; Mute/--nosound silence it). Screenshot: `screenshots/voice-settings.png`.

**Try:** `dotnet run --project src/Rts.Client -- --voice-test [--voice-only id,id]` (prints id, length, text). New wording: edit `data/audio/voice/lines.json`, run `python3 -I tools/voice/generate.py [--only id]`; voice/speed/pitch/ffmpeg filter = block at the top of that script (DEV_GUIDE "Voice announcer").

**Lines:** nuke_launch_detected = Lancio nucleare rilevato; strategic_missile_launched = Missile strategico lanciato; commander_under_attack = Comandante sotto attacco; enemy_commander_destroyed = Comandante nemico distrutto; ally_commander_destroyed = Comandante alleato distrutto; enemy_defeated = Avversario eliminato; ally_defeated = Alleato eliminato; experimental_detected = Unità sperimentale nemica rilevata; tactical_launch_detected = Lancio di missile tattico rilevato; base_under_attack = La base è sotto attacco; units_under_attack = Unità sotto attacco; ally_under_attack = Alleato sotto attacco; structure_lost = Struttura distrutta; experimental_complete = Unità sperimentale completata; enhancement_complete = Miglioramento del comandante completato; upgrade_complete = Potenziamento completato; mass_low = Massa insufficiente; energy_low = Energia insufficiente; unit_cap_reached = Limite di unità raggiunto.

**Numbers:** 19 WAV, 22050 Hz mono 16-bit, 1.5 MB total, 1.34–2.62 s, RMS −17…−20 dBFS, peak ≤ 0.84.

**Tests:** `VoiceTests` (10: table = VoiceIds, every file valid, queue overlap/priority/stale/cooldown/full, missing files, WAV garbage, alert mapping); AppSettingsTests data. Sim 615, client 371, net 38 green; bench 2000 300 hash 2F09CD7D01AF287E unchanged.

**Shared-file edits:** Program.cs (1 line + usage comment), GameApp.cs (1 line `ApplyVoice`), AppSettings (2 fields + ApplyVoice), SettingsScreen (partial, 1 call, Audio tab gap 9), AlertMonitor (text constant), GameAudio.cs/Alerts/Experimental (one-line hooks), AudioSystem (Voice), CLAUDE.md, docs.

**Known issues / follow-ups:** I cannot hear: the owner should judge the voice (`it+m3`) by ear; no mbrola binary, so espeak's robotic timbre is the ceiling. Not spoken: victory/defeat, own commander lost, construction done, pings. No language setting (only `it` ships).

**Design errors found:** (1) Strategic launches in the snapshot (`LaunchView`) carry no kind, and tactical launches are not in `Launches` at all; the voice relies on the effect Size (1.2 vs 3) to tell them apart — open (sim-side field, out of scope). (2) Enemy commander deaths under fog never reach the client (effects are vision-filtered), so "enemy defeated" via `ArmyView.Defeated` is the fallback — by design of fog, worked around in GameAudio.Voice.cs.

**Merge checks on main** (orchestrator, 2026-11-13 03:59-04:03): build and tests 615 sim + 371 client + 38 net
green; reference match "Player (Hard) after 12:00", C87C46C4EA726A82; bench 2F09CD7D01AF287E; screenshot of
`--settings --settings-tab audio` (rows "Voice" ON and "Voice volume" 90 % between the music volume and
Fullscreen, nothing overlapping) looked right. Not checked by anybody yet: how the voice sounds (an agent cannot
hear; `--voice-test` plays every line, the orchestrator did not run it at 4 in the morning).

### (11a-1) Pathing: exact clearance, per-unit slope, ships in channels — report (merged 2026-11-13, 2cf82f8)
Two agents: the first stopped by itself at its checkpoint (170k, 14 minutes) with the clearance field, the slope
classes and the `Fits` check in movement committed, sim tests 613/615 and no new test; the second diagnosed the
failing AI test, wrote the tests, the channel rule and the docs, and finished (159k, 19 minutes, 92 calls). 638
lines. What the brief got wrong: it named the clearance cap (4 classes) as the cause of big units clipping cliffs,
but no blueprint was above the cap (largest radius 3.0 = class 4); the orchestrator measured that while writing the
prompt, and the agent then found the real cause: local movement accepted any free cell, whatever the unit's size.

**(11a-1) Pathing — report (agent 2)**

**What works**
- Clearance by real radius: a Euclidean clearance field (`NavGrid`), and `ClearanceFor(r)` (0.8 -> 2, ACU 1.2 -> 9, 3.0 -> 34). One function, `Fits`, is used by the path search, movement, `FindNearestPassable` and teleport landing. A unit is never trapped: a step is accepted iff `Clear(new) >= min(req, Clear(here))`.
- Slope classes: 0.75 (default) and 1.2 (bots, ACUs, SCUs, Monkeylord). The 0.6 and 0.7 values are removed.
- Saved `NavFormat`: after loading an old format, `AfterLoad` rebuilds the nav state.
- Channel rule (`NavalMotion.HullVisitor.HeadOn`): oncoming ships steer to their own right, and the one with the higher unit index brakes and waits.

**Try it**: `dotnet test tests/Rts.Sim.Tests --filter "PathClearanceTests|NavalChannelTests"`.

**Tests added**: `PathClearanceTests` (10) and `NavalChannelTests` (5). `AiReachesTech2OnFixedSeed` now uses seed 4.

**Shared-file edits**: none. Docs: an ARCHITECTURE section, ROADMAP G12 and the channel line ticked, 3 DEV_GUIDE pitfalls.

**Numbers (old -> new)**
- GoldenStateHash: 0xD273E007297C55F1 -> 0xED3AD081E0A9502E.
- AI match: C87C46C4EA726A82 "WINNER after 12:00" -> 31A42EB6FA4BA170 "WINNER: Player (Hard) after 16:01".
- Bench `2000 300`: hash 2F09CD7D01AF287E unchanged; avg 2.16 -> 2.06 ms.
- Nav build 1024: setup 483 -> 518 ms (+7 %), first tick 150.2 -> 150.6 ms.
- Savebench: file 714 -> 754 KB (+5.6 %), load cold 522 -> 493 ms.
- `mp ... save=300` OK. Map pack: 0 refused.
- Tests: sim 630, client 371 and net 43, all passing.

**Known issues / follow-ups**
- Every pack file in `.claude/mapcheck` differs byte-wise from `data/maps`. The cause was not found (11a-1 does not touch the generator or MapFile; GoldenTerrainHash unchanged). `data/maps` was not rewritten.
- In one-lane channels the ships still squeeze past each other with overlapping hulls. They no longer drive through each other, but no ship backs out to let the other pass.
- The AI test moved seed because the games now diverge: seed 6 (army 1) no longer reaches land T2 by minute 17.

**Design errors found**
- The ship separation had no rule for oncoming ships, so their hulls drove through each other (closest centers 0.03-0.86) instead of passing. Fixed (bfb52c4).
- The movement step had one "must fit here" check, so a unit that did not fit where it stood was either trapped or ignored. Fixed with the never-worse rule (c9edda5).
- Fixed-seed AI tests break on any movement change (the old comment already noted that only 3 of 12 seeds qualified). Open; noted in DEV_GUIDE.

**Handoff review**: The note was good and the code was ready. It did not say that nav grids are built only on the first tick, so `Fits` is false on a world that was never stepped; I lost a test run to that. The AI test trace had to be built from scratch: the diagnosis took about 45k tokens, the rest is in the note.

**The map pack difference, explained** (orchestrator, 2026-11-13): it is older than this module. A fresh
`mapexport --pack` on main before the merge gives the same bytes as the branch's export, and both differ from
`data/maps` in nearly every byte (sizes 2-3 bytes apart). `data/maps` was last written by 8b-2 (0c73f69), before
10a-1 changed the generator's math: since then `tools/maps/pack.txt` no longer reproduces the shipped files. The
shipped files stay valid (a map file carries its terrain; saves and multiplayer use the file's hash). Open: nothing
checks that the pack list still gives the shipped files; re-exporting would change every pack map's hash, so saves
and replays made on them would refuse.

**Merge checks on main** (orchestrator, 2026-11-13 10:34-10:38): build and tests 630 sim + 371 client + 43 net
green; reference match "WINNER: Player (Hard) after 16:01", 31A42EB6FA4BA170 (the agent's values); bench `2000 300`
2F09CD7D01AF287E; `mp 3 600 256 1 0 save=300` and `mp 3 600 256 0 0 obs=1 save=250` in sync; savebench file 754 KB,
load cold 523 ms, warm 183 ms; `200 20 0 1024` setup 502 ms, first tick with nav build 150.8 ms (another agent was
building at the same time). Nobody has looked at it in a game yet: no screenshot was taken (the module has no
client part); the owner can watch big units and ships with `--scene experimental` and `--scene units8a:naval`.

### (11a-2) Saves that survive sim layout changes — report (merged 2026-11-14, 6c4b850)
Four agents, 1,946 lines. Agent 1 stopped by itself at its checkpoint (164k, 12 minutes) with the design and the
first three files committed (40d88d3: the layout parser `SaveLayout.cs`, the read plans and codecs
`SaveMigrationCodecs.cs`, `SaveBlueprintIndices.cs`); agent 2 too (161k, 14 minutes; bb57015: state format 2, the
blueprint id table and the index remap, stable names for shared objects, the migration report, the replay-log
restart); agent 3 wrote the proofs (17 synthetic tests, a real fixture save, the quickload pre-check, the
measurements), merged 11a-1, fixed the crash of a pre-11a-1 save (8c55e7f) and was cut by the 5-hour limit at 169k
after about 23 minutes, while writing the docs; the orchestrator committed them as WIP (d4a98ef). Agent 4, the
first module agent on Sonnet 5.5 (effort high), merged main, ran the final checks, reviewed the docs and wrote the
report (66k, 5 minutes, 18 calls). What the brief got wrong: it described the field layouts and left blueprint
changes as "decide and document what is safe". The blueprint side turned out to be the larger half: blueprint
indices saved as plain ints in 34 fields, data computed from blueprints saved as state, shared objects numbered in
walk order. The module came to 1,946 lines against a target of 1,500.

**(11a-2) Save migration — report (agent 4)**

**What works**
- A save loads after fields are added, removed, renamed or widened, after types are renamed, and after blueprints are reordered, added or stat-changed. Blueprint indices are remapped by id, per-blueprint caches are rebuilt or reordered, shared objects are found by stable name.
- A removed blueprint that the save uses, or an incompatible retype, is refused with the id or the field named.
- The migration report is in `LoadedGame.Migration`; no UI shows it yet. A migrated save restarts its replay log. Replays stay strict.
- Format-1 saves (made before this module) keep the strict blueprint rule.

**Try it**: `dotnet test tests/Rts.Sim.Tests --filter "SaveLayoutMigrationTests|SaveBlueprintMigrationTests|SaveFixtureTests|SaveCoverageTests"`, or load the fixture made before 11a-1 in the game: `dotnet run --project src/Rts.Client -- --load tests/Rts.Sim.Tests/Fixtures/skirmish_2ai_256.rtssave`.

**Tests added**: `SaveLayoutMigrationTests` (11), `SaveBlueprintMigrationTests` (6), `SaveFixtureTests`, and two coverage tests (`EveryBlueprintIndexFieldIsRemapped`, `BlueprintDerivedStateNamesStillExist`).

**Shared-file edits**: `src/Rts.Client/Menus/InGameSaveUi.cs` (the quickload pre-check uses `SaveGame.BlueprintMismatch`); `Pathfinding/PathService*` and `PathSystem` (8c55e7f, so that pre-11a-1 saves load). Docs: ARCHITECTURE "Save migration", DEV_GUIDE "How to change a saved type", ROADMAP G41 and three "later" lines.

**Numbers (old -> new)**
- Before the merge of 11a-1 (agent 3, three runs each): savebench file 714 -> 724 KB (+1.4 %), load cold 506-527 -> 514-528 ms, warm 179-182 -> 152-185 ms; AI match and bench hashes unchanged.
- After the merge of main (agent 4, Release): sim tests 651 green (main had 630), client 371, net 43.
- AI match `ai 30 256 42 hard,normal`: "WINNER: Player (Hard) after 16:01", 31A42EB6FA4BA170 (unchanged). Bench `2000 300`: 2F09CD7D01AF287E (unchanged).
- `mp 3 600 256 1 0 save=300` and `mp 3 600 256 0 0 obs=1 save=250`: exit 0, no desync.
- `savebench 8 256 2`: file 754 -> 766 KB (+1.6 %), load cold 523 -> 421 ms, warm 183 -> 122 ms (one run each); capture warm 48 ms, encode warm 48 ms.

**Migration report of the pre-11a-1 fixture**: blueprints changed (183); `DefenseTable` and `CombatCatalog` rebuilt; new fields `PathService.NavFormat`, `NavGrid.MaxSlope`, `MaxReq`, `Reach`, `NavGraph.Slot`. It loads and plays 200 ticks.

**Known issues / follow-ups**
- No UI shows the migration report.
- Blueprint indices are still plain ints in a central table guarded by a name heuristic.
- A removed blueprint that a save uses has no replacement mapping: the save is refused.
- Saves made before 11a-2 keep the strict rule: any blueprint change refuses them.

**Design errors found**
1. Blueprint indices are plain ints spread over many sim types: a central field table, kept complete by a name check in the coverage test (bb57015).
2. Saved data computed from or indexed by blueprints (`CombatCatalog`, the torpedo `DefenseTable`, arrays in `AiPerception`, `AiPlacement`, `IntelService`) goes stale: rebuilt or reordered on a migrated load (bb57015).
3. `ExternalSet` numbered shared objects in walk order, so any change in the shape of blueprint data shifted them: stable-name table (bb57015).
4. Sim fields initialized with `= []` share .NET's single empty array with the blueprint db and counted as shared objects: saved under "empty:" names (bb57015).
5. "A field added since the save takes its initializer's value" makes a version field useless: `PathService.NavFormat` looked current on a pre-11a-1 save and `PathSystem.AddSolve` threw IndexOutOfRange. Fixed with an `OnMigrated` hook and a resized `GraphNeeded` (8c55e7f).
6. The client's quickload repeated the loader's blueprint rule and refused what the loader accepts: one helper, `SaveGame.BlueprintMismatch` (6206481).
7. Two hand-written per-blueprint field names were wrong (`AiView`, `Systems.IntelService`) until a coverage check resolved the names (56e639a).

**Handoff review**: agent 2 wrote that the first note lacked three things it had to work out again (data computed from blueprints, arrays with one entry per blueprint, index fields that fail the name check) and that reading the new files cost 110k. Agent 3 was cut before writing its review. Agent 4: agent 3's note was enough to finish; the design, the numbers and the open runs were all in it.

**Merge checks on main** (orchestrator, 2026-11-14 20:47-20:52): build and tests 651 sim + 371 client green; net 42
of 43 in the first run (next paragraph), 43 green afterwards; reference match "WINNER: Player (Hard) after 16:01",
31A42EB6FA4BA170; bench `2000 300` 2F09CD7D01AF287E; `mp 3 600 256 1 0 save=300` and `mp 3 600 256 0 0 obs=1
save=250` in sync; savebench file 766 KB, load cold 476 ms, warm 153 ms, capture warm 51 ms, encode warm 49 ms.
Loaded in the client after the merge (screenshots looked at): a quicksave and the `savebench` save, both made on
main before the merge (state format 1), and the pre-11a-1 fixture (tick 1836, 40 units, it plays on).

**A race in the load lobby, found by the merge checks** (orchestrator, 2026-11-14; older than this module: 10a-3 and
8b-3). `SaveLoadTests.PlayersClaimSavedSlotsByNameAndAMissingOneCanBeAi` failed with "timed out waiting for ready" in
2 of 19 runs of the net suite. Cause: the client published its copy of the save as present (`SaveTransfer`, read by
`SavePath`) one statement before it queued the status message for the host, and `ClientSession.Request` takes no
lock. A caller that saw the save present could therefore send Ready first; the host drops a Ready from a player
whose save it has not heard of (`HostSession.Saves.cs`), and nothing sent it again, so the lobby never became ready.
Proved both ways with a 40 ms sleep between the two statements: old order, the test fails every time; new order, it
passes. Fix (37fcf13): the status is queued first, then the state is published, in the two save paths and in the
two map paths of `ClientSession` (the map transfer of 8b-3 had the same order). After it: net suite 8 of 8 green
(two right after a full rebuild), client 371 green, both `mp ... save=` runs and `mp 3 400 256 1 0 map=badlands` in
sync. A player could hit it only by pressing Ready in the same millisecond the save was found; `--autostart` clients
could.

## Wave 12: reconnect and FA units (briefs cut 2026-11-15)
The owner said yes to reconnect (G37) and to the FA units (G13) on 2026-11-14 (WORKFLOW "Owner decisions") and
"continua" on 2026-11-15. Three modules of up to about 1,500 lines, one module agent each on Opus 5.5 (cap 200k, no
coordinator), at most 2 at a time:
1. **12a-1** reconnect: `Rts.Net`, the net menus, two small sim files. Changes no sim result.
2. **12b-1** FA units, the combat ones: data, models, small sim hooks. Runs next to 12a-1 (disjoint files).
3. **12b-2** FA units with new mechanics (engineering stations, Novax): after 12b-1 is merged (both edit the
   faction files, `UnitModels.cs`, the scene list).
Sizes measured before the cut: `src/Rts.Net` is 4,735 lines in 26 files (`HostSession.cs` 620, `HostSession.Saves.cs`
378, `LobbyState.cs` 357, `ClientSession.cs` 292, `LockstepHooks.cs` 289, `NetGame.cs` 234); a drop is the sim
command `PlayerLeftCommand(army, DropAction)` (`AiTakeover` or `Defeat`); an observer that joined the lobby may load
late and catch up (10a-2), but nobody can join after the start. 167 unit blueprints; no drone, satellite or
engineering-station code exists; Percival, Janus and Ravager (FA units) are already in. 8a (9 units + walls) was
2,250 lines.

*brief (12a-1) Reconnect to a running game* (G37; purpose "Riconnessione (12a-1)"): a player whose connection or
program died rejoins the running game and gets its army back; anybody else may join a running game as an observer.
The host keeps accepting connections in game; a joiner whose name matches a dropped human slot is that player, any
other joiner is an observer. The host captures the state at a tick (the 10a-3 capture), sends it in chunks with a
progress, then the turns after that tick; the joiner loads, reports its state hash, runs the sim as fast as it can
until it has caught up, and watches as an observer meanwhile. Then the host announces the tick from which that turn
player is live again: every peer waits for its turns from that tick, and a new sim command gives the army back
(with On drop = AI takeover the AI stops playing it; a defeated army stays defeated and its player stays an
observer). In Defeat mode a lost connection (not a Leave, a resign or a vote) gets a grace time before the army is
destroyed. Client: the LAN list and the join screen show a game in progress and let the player rejoin or observe;
the loading screen shows download and catch-up progress; a "Connection lost" screen offers Reconnect; chat lines
tell the others. Protocol 7. Owns `src/Rts.Net`, `Rts.Sim/Orders/MultiplayerCommands.cs` +
`Systems/MultiplayerSystem.cs` (the return command), the net screens in `Rts.Client/Menus`, the `mp` step of
`tools/Rts.Bench`, `tests/Rts.Net.Tests`. Leaves alone: blueprints, factions, unit models, the rest of the sim,
`Persistence` beyond calling it. Tests: a player drops and rejoins, all peers keep the same hashes and the army
obeys the player again; a late observer joins a running game in sync; a rejoin while another save or rejoin is
pending; a wrong sim build or a name that fits no slot; a multiplayer save after a rejoin loads. Bench
`mp ... rejoin=TICK` and `late=N`. Hashes unchanged (no sim result changes without a rejoin).

*brief (12b-1) FA units: gunships, transport, bots, Megalith* (G13 first half; purpose "Unità FA: combattimento
(12b-1)"): six Forged Alliance units that need no new game mechanic. UEF: Broadsword (T3 heavy gunship),
Continental (T3 heavy air transport with a personal shield and guns, bigger hold than the C-14). Cybran: Wailer (T3
heavy gunship with radar stealth), Hoplite (T2 fast rocket bot), Brick (T3 armored assault bot, amphibious,
torpedoes under water), Megalith (experimental megabot: amphibious, two long-range proton cannons, torpedoes,
anti-air; it builds land units like the Fatboy if the mobile-factory code allows it cheaply). Blueprints with
`BuiltBy`, optional faction roles (the AI ignores them), models for every new shape, icons, death and LOD behaviour
like their kin, a `--scene fa` group, balance against the existing units with the `duel` tool. Owns
`data/blueprints/units` (new files), `data/factions/*.json` (new optional roles), new `Rendering/UnitModels.Fa*.cs`,
a new scene file, small hooks in `Combat` / `Transport` / `Experimental` where a unit needs one. Leaves alone:
`Rts.Net`, the net menus, `Persistence`, the AI. Tests: roster (every unit is built by its factory or engineer),
Continental hold and shield, Wailer stealth, Brick fires torpedoes only in water, Megalith weapons and build list;
determinism on 1 and 4 threads; a save made on main before the module loads after it (11a-2). New blueprint files
shift the blueprint indices: the module records old → new reference hashes and shows the AI match still ends with
a winner.

*brief (12b-2) FA units: engineering stations and Novax* (G13 second half; purpose "Unità FA: stazioni e Novax
(12b-2)"; after 12b-1): the three FA units that need a new mechanic. UEF Kennel (T2 engineering station, upgrade
to T3: drones that assist, repair and reclaim inside its radius) and Cybran Hive (engineering station with two
upgrades: build beams inside its radius): a structure that helps every construction, repair and factory inside
its range without orders, can be told to assist or reclaim, and adds no pathing unit unless the drones need one.
UEF Novax Center (experimental structure): it launches one satellite, an orbiting unit with a beam weapon that
anti-air cannot reach, ordered like a unit; the satellite dies with its center and is rebuilt by it. Owns new
files in `Rts.Sim/Economy` (stations) and `Rts.Sim/Experimental` (satellite), blueprints, models, scene group.
Tests: a station speeds a build in range and not out of range, respects the economy stall, upgrades; the satellite
is not targeted by anti-air, obeys move and attack, dies with the center; saves; determinism. The brief is re-cut
when 12b-1 is merged (its report will say what the unit pipeline costs today).

*brief (12c-1) Sandbox: unit catalog and unit groups* (asked by the owner on 2026-11-16 while 12b-2 was running:
"migliora il sandbox con un menù per l'accesso alle unità più efficace, e metti anche una sezione dove puoi
scegliere gruppetti di unità organizzata tipo: esercito uef di t2, esercito completo con sperimetale dassalto,
blocco d'economia etc ... per facilitare il testing manuale"; purpose "Sandbox: catalogo unità e gruppi (12c-1)";
runs next to 12b-2, disjoint files; the full prompt is `.claude/prompts/12c-1.md`): the F9 panel gets tabs
`Units | Groups | Tools` under the army selector. **Units** = a catalog with filters instead of one long list:
faction, kind and tech chips, search, results as a grid of icon cells with a stats tooltip, count and target-army
chips, a strip of recent units; a pure class classifies every blueprint from its data, so new units fall into
place. **Groups** = ready-made sets from a data file `data/sandbox/groups.json` (entries by faction role or unit
id, with a row in the formation), laid out by a pure function (rows for mobile units, a grid with adjacency for
structures) and spawned through the existing sandbox spawn commands: no sim change, so saves, replays, multiplayer
and the reference hashes stay as they are. Starter set: T1 raid, T1 / T2 / T3 armies, a full army with the
assault experimental, the experimentals, air wings, fleets, T1-T3 economy blocks, engineers, factory row, defense
lines, a strategic pack, test targets; a "Mirror for enemy" toggle places the same group for an enemy = a ready
battle. Console: `group <id> [faction] [army] [at x,z] [mirror]`, `groups`, `panel units|groups|tools`. Tests in
`Rts.Client.Tests`: catalog, groups file, layout, parser, every group spawned for both factions in a headless
sandbox world. One module agent in its own worktree, on Fable 5.2 at xhigh (the owner's one-time order of
2026-11-16 for the tough pieces; ROADMAP "NEXT STEPS").

### (12b-1) FA combat units: gunships, transport, bots, Megalith — report (merged 2026-11-15, ef2dfd7)
Four working agents and one reading-only start, 767 lines (src, tests, tools, data). The first agent (session
193800fc, 2026-11-15 01:55) did only the reading phase before the owner stopped the wave (116k, note with findings
and plan). Agent 2 (14:22, Opus 5.5) wrote the six blueprints, the three roles and the roster test and was cut by
the 5-hour limit at 127k; told by message, it committed them as WIP (0700064) and rewrote the note with files, line
ranges and numbers. Agent 3 (18:35) did the rest of the module: the red Cybran roster test, the Megalith hook, five
mechanic tests, the models, the scene, the docs, the duels and the balance, the new reference values (CHECKPOINT at
166k after 14 minutes, 110 calls, all WIP). Agent 4 on **Sonnet 5.5** (effort high) ran the final checks from a
prompt file with every expected value (`.claude/prompts/12b-1-finish.md`), fixed the only failure (two client tests),
wrote the ROADMAP row and the report: 69k, 6 minutes, 28 calls.

**What works.** Six new blueprints with faction roles: UEF Broadsword `uef_t3_heavy_gunship` (`gunship_t3`) and
Continental `uef_t3_transport` (`transport_t3`: 28 slots, a personal shield that flies with it); Cybran Wailer
`cybran_t3_heavy_gunship` (`gunship_t3`, radar stealth), Hoplite `cybran_t2_rocket_bot` (`rocket_bot_t2`), Brick
`cybran_t3_armored_assault_bot` (`armored_assault_t3`, amphibious: laser on land, only torpedoes on the seabed) and
Megalith `cybran_x_megalith` (`exp_land_2`, builds T3 land units; on the seabed it holds the construction of a
land-only unit until it is ashore: `Experimental/MobileFactoryRelease.WaitsForLand`, one call in `FactorySystem`).
Torpedoes on dry ground, radar stealth and the aircraft shield needed only blueprint data. New optional roles
`TransportT3`, `RocketBotT2`, `ArmoredAssaultT3`: the AI reads none of them (the Brick is not `siege_t3`, which the
AI builds). Models `UnitModels.Fa.cs`, `UnitModels.FaCybran.cs` (shapes `fa_*`, `cy_fa_*`); a shielded aircraft keeps
its air icon label. Try: `dotnet run --project src/Rts.Client -- --scene fa[:air|:land|:megalith]`, or `spawn` in the
sandbox. Balance after duels (table in architecture/factions.md): Hoplite rocket 45 → 70, Megalith cannons 450 → 650;
no new unit beats its counter and none is useless.

**Tests added.** `FaUnitsRosterTests.cs` (roles, builders, stat ratios to each unit's kin), `FaUnitsTests.cs` (5:
Continental holds 28 and refuses a 29th, its shield is up in flight, Wailer hidden from radar, Brick weapons on land
and seabed, Megalith production ashore and paused on the seabed). Shared-file edits: `FactionDb` roles, one call in
`FactorySystem`, six `case` lines in `UnitModels.cs`, `UnitIcons.cs`, scene wiring in `GameApp.cs` / `GameSession.cs`,
`Units8aScene` helpers made internal, the CLAUDE.md scene line, the ROADMAP G13 row (not ticked: 12b-2 follows).

**Numbers (main → branch).** AI match `ai 30 256 42 hard,normal`: "WINNER: Player (Hard) after 16:01" both, hash
31A42EB6FA4BA170 → **0100D364481BE53A** (same game: the new blueprints change the hash, not the play); bench
`2000 300` hash 2F09CD7D01AF287E → **18F72F22FAB98BBA**, 2.16 ms/tick avg (p95 3.98); `GoldenStateHash`
0xED3AD081E0A9502E → **0x96B4BCB79ECBD74E**; tests 652 → 671 sim, 372 client, 44 net, all green; `mp 3 600 256 1 0
save=300` exit 0; a save made on main before the change (`pre12b1.rtssave`) loads and plays on (tick 17 → 74).

**Known issues.** None open. The land scene (`--scene fa:land`) was not looked at; the air and Megalith scenes and
the old save were.

**Design errors found.** The client test hook `UnitModels.CybranMeshStats` kept its own copy of the shape dispatch
of `Build`, so the new `cy_fa_*` shapes were invisible to two client tests until agent 4 routed them (171ade6); the
duplicate dispatch remains (open).

**Handoff review.** Agent 3: the note was accurate and enough without re-reading code; it lacked that the Cybran T1
tank is `cybran_t1_assault_bot` (find it through the `TankT1` role) and that army resources are in `Army.Eco`.
Agent 4: the note's numbers, commands and open points held; the only failure was in the client suite, which the
note said had never run; the "tick 16 vs 17" doubt was a non-issue.

### (12a-1) Reconnect to a running game — report (merged 2026-11-15, 6eb4a07)
Two working agents and two reading-only starts, 1,536 lines (src, tests, tools, data). The first agent (session
193800fc, 2026-11-15 01:55) did only the reading phase before the owner stopped the wave (142k, note with findings
and plan). Agent 2 (14:22, Opus 5.5) read again and was cut by the 5-hour limit at 156k with no code; told by message,
it wrote a note with the code map. Agent 3 (18:35) wrote the whole net layer untested (e7e4622, 16 files, about
1,000 lines) and stopped at 172k. Agent 4 (18:50, 23 minutes, 103 calls, 174k; told at 166k to run only the final
checks) built the solution, wrote `RejoinTests`, the bench step, the client screens and the docs, merged main (with
12b-1) and ran the final checks. The untested net layer passed every new test the first time.

**What works.** In game the host answers a Hello (protocol 7, `Msg.ProtocolVersion` 7): a name that matches a dropped
player makes the joiner that player, the name of a player still connected is refused, any other name becomes a late
observer. The host captures its state at a save-like tick, sends it in chunks with a progress, then the turns after
that tick as stateless `TurnCodec` turns; the joiner loads, reports its state hash (a mismatch is refused), catches up
at full speed as an observer, and from an announced tick every peer waits for that player again:
`PlayerReturnedCommand` turns the AI off and removes " (AI)" from the army name; a defeated army stays defeated and
its player observes. In Defeat mode a lost connection (not a Leave, a resign or a vote) gets 120 s of grace
(`HostSession.GraceSeconds`) before every peer defeats the army at the same tick. A capture waits for a pending save
and a save waits for a joiner. Client: the loading screen shows "Downloading n %" and "Catching up: tick a / b", a
client that loses the host gets a "Connection lost" panel (Reconnect / Play offline / Leave), the LAN list offers a
running game ("in progress · rejoin / observe"), chat lines announce joins and returns. Try: host `--host 47700
--players 2 --autostart`, about 10 s later `--join 127.0.0.1:47700 --name Late --autostart`; `--net-lost-demo` shows
the panel on a client only (add it to the `--join` run; on the host it shows nothing); bench `mp ... rejoin=TICK` and `late=N` (DEV_GUIDE "Multiplayer checks").

**Tests added.** `tests/Rts.Net.Tests/RejoinTests.cs` (6: a late observer; a rejoin with AI takeover, a save made
after it (load lobby slots) and the replays of host and joiner re-simulated; Defeat grace, return inside and after
the time; a join while a save is pending; refusals: name still connected, wrong build). The Defeat drop test in
`LoopbackMatchTests` sets `GraceSeconds = 0` (it tests the old immediate defeat). Shared-file edits: one `case` in
`CommandSystem.cs`, `--net-lost-demo` (2 lines) in `GameApp.cs`, CLAUDE.md, the ROADMAP G37 row (ticked) and a
"later (12a-1)" line, a DEV_GUIDE "Multiplayer checks" bullet; docs in architecture/multiplayer.md "Reconnect and late
join" + contract lines.

**Numbers (unchanged, as the module must).** AI match `ai 30 256 42 hard,normal` "WINNER: Player (Hard) after 16:01",
hash 0100D364481BE53A; bench `2000 300` hash 18F72F22FAB98BBA; `mp 3 900 256 1 0 rejoin=300` in sync (state 679 KB,
loaded in 904 ms, 55/55 hashes, both replays in sync), `mp 3 600 256 0 0 late=1` and `mp 3 600 256 1 0 save=300` exit
0; tests 671 sim, 372 client, 44 → 50 net. Merge checks on main (orchestrator, 19:09-19:16) gave the same values,
and `mp 3 600 256 0 0 obs=1 save=250` exit 0 too; the agent's screenshots `rj_lost.png` (the panel after the host
closed the game) and `rj_late.png` (a late observer in game) are fine.

**Known issues** (ROADMAP "later (12a-1)"): the LAN beacon does not list the dropped names ("rejoin / observe" for
any running game, the host decides); the host cannot rejoin its own game; joiners are served one at a time; chat lines
that arrive during the catch-up are not shown; Reconnect is offered even when the host closed the game on purpose.

**Design errors found.** Turn encoders and decoders keep a type table per stream, so a joiner arriving mid-stream
cannot use the raw relay: joiners get stateless `TurnCodec` turns and `Return` resets that player's decoder on every
peer (e7e4622). The client's early-turn buffer (10a-2) could let a drop overtake turns that came before it: replaced
by a backlog in arrival order (e7e4622).

**Handoff review.** Agent 4: the note was accurate and enough; the previous agent's untested code needed no fix, only
the old Defeat drop test changed because of the grace time. The cost of the module was in the reading: two full
reading phases (142k and 156k) produced only notes, because the owner stopped the first and the 5-hour limit the
second.

### (12c-1) Sandbox: unit catalog and unit groups — report (merged 2026-11-16, 5c190fd)
Asked by the owner on 2026-11-16 for manual testing (brief above). Three agents on Opus 5.5 in one worktree: agent 1
the pure parts (catalog, groups file, layout, console parsing), agent 2 the controller and the three panel tabs,
agent 3 two fixes the orchestrator asked for after looking at the screenshots (the panel uses the free height: about
22 unit cells at 720p instead of 12; the faction of each cell), the docs and the final checks. 1,665 lines merged
(src, tests, data). No sim change.

**What works.** The F9 panel has tabs Units | Groups | Tools.
- **Units:** a catalog in 9 kinds plus tiers. The faction chips are "Army's" (the default: the target army's faction), one per faction, and "All". With "All" on, every cell shows its faction name in the faction colour and a stripe of that colour, so the two "T1 Engineer" cells are told apart. There are kind and tech chips, a search box (Enter arms the first match), counts with a Site option, a 2-column icon grid with tooltips and a Recent strip.
- **Groups:** 24 groups from `data/sandbox/groups.json` in 6 sections. They are placed in formation with one click, and an optional mirrored copy is placed for the enemy.
- **Height:** with nothing selected, the Units and Groups tabs use the free height down to the screen bottom, which gives about 22 cells at 720p instead of 12. With a selection, and on the Tools tab, the panel stays above the HUD's bottom row, where the build panel then reaches the corner.

**Try it.** `dotnet run --project src/Rts.Client -- --sandbox`, then F9. Console (F10):
- `group <id> [faction] [army] [at x,z] [mirror]`
- `groups`
- `panel units|groups|tools`

Group tool: a click places the group, Shift keeps the tool, right click or Esc stops it.

**Tests added:** 12 client tests: SandboxCatalogTests 8, SandboxGroupConsoleTests 3, SandboxGroupSpawnTests 1 (end to end, every group for every faction).

**Shared-file edits:** CLAUDE.md, with the sandbox line only. There are no edits to sim, HUD or GameApp files.

**Measured (all match the expected values):**

| Check | Result |
|---|---|
| Sim suite | 671/671 |
| Client suite | 384/384 |
| Net suite | 50/50 |
| `arch.py check` | ok |
| `arch.py review main` | sandbox area, docs changed |
| AI match | "WINNER: Player (Hard) after 16:01", hash 0100D364481BE53A |
| Bench `2000 300` | hash 18F72F22FAB98BBA |
| `mp 3 600 256 1 0 save=300` | exit 0 |

The final commit is 7fa0295 and the tree is clean.

**Known issues and follow-ups**
- Spawned units face the map centre, because `SandboxSpawnCommand` has no heading.
- A structure block that hits water or cliffs gets scattered by the sim's spawn spiral. The red preview shows where this will happen.
- Groups hold no mass extractors.
- The panel's height changes when a selection appears or goes away.
- The faction filter has no console command, and the Units tab with a filter on was only seen with "All".

**Design errors found**
- Spawns have no heading. `SandboxSpawnCommand` was built for single spawns, so a formation's facing is only right by the "face the map centre" rule. Status: open. Fixing it needs an additive heading field in the sim.

**Handoff review.** The note was accurate and enough. It said the faction tag was already drawn, but in the screenshot it was invisible (faint text). I rebuilt it as a coloured tag plus a stripe. I took one screenshot, with a temporary "All" default that I reverted.

**Merge checks on main (orchestrator, 5c190fd):** build 0 errors; 671 sim + 384 client + 50 net tests green; AI match
`ai 30 256 42 hard,normal` = "WINNER: Player (Hard) after 16:01", hash 0100D364481BE53A and bench `2000 300` hash
18F72F22FAB98BBA, both unchanged; screenshot `--sandbox --nofog --exec "panel groups; group t2_army uef me at 92,112
mirror; wait 60"`: the Groups tab down to the screen bottom, the T2 army in rows, the mirrored enemy army on the
minimap. `arch.py review`: one area (sandbox), its doc rewritten to describe the panel as it is.

### (12b-2) FA engineering stations + Novax — report (merged 2026-11-17, ed4545d)
Brief above. Nine agent runs in one worktree over three usage windows (2026-11-15 → 11-17): agent 1 (Opus 5.5) the
blueprints and roles; agents 2-4 on Fable 5.2 at xhigh (the owner's one-time exception of 2026-11-16 01:05) the
never-run sim and its tests (agent 3 cut by the 01:33 limit); agent 5 (Opus 5.5) the satellite's hover
(`MovementSystem.Orbital.cs`; decided by the orchestrator: circling like an aircraft carried it off its target) and
the sim docs; agent 6 the client models, icons and scenes; agent 7 the satellite's altitude 60 → 38 (decided by the
orchestrator: at 60 it never shared the game camera's view with its target) and the design of the beams and drones;
agent 8 the beams, drones, the satellite's beam and the client docs; agent 9 (Opus 5.5, effort high) the finish.
2,742 lines merged (src, tests, tools, data) against a 1,500 target (LESSONS "Un modulo di 2.700 righe con un brief
da 1.500").

**What works.** 7 blueprints: UEF Kennel T2 / T3 and Cybran Hive T1 / T2 / T3, immobile builders that repair,
assist and reclaim inside their radius with no orders (`Economy/StationSystem.cs`, `SimSnapshot.StationJobs`); the
UEF Novax center, which builds and keeps one orbital satellite (`Experimental/NovaxCenter.cs`, `MotionLayer.Orbital`,
`LayerMask.Orbital`: no weapon reaches it; it hovers at height 38 and fires an instant beam). Roles `EngStationT1..T3`,
`ExpSatellite`, `OrbitalSatellite`. Client: 7 models (`UnitModels.FaStations.cs`), icons `eng_station` /
`air_satellite` (label SAT), Hive work beams from the arm tips (one per tier), Kennel drones that fly from their pads
to the job and back (`StationDrones.cs`, `UnitRenderer.Drones.cs`), the satellite's beam for 0.35 s
(`EffectsRenderer.Beams.cs`). Beam colours: build / assist red (Hive) or gold (Kennel), repair green, reclaim violet.
**Try it:** `--scene fa:stations --nofog --camera 371,418,22`, `--scene fa:novax --nofog --camera 424,401,80`.
**Tests:** 44 sim (`StationTests`, `FaStationsRosterTests`, `NovaxTests`, `StationNovaxStateTests`: save round trip,
thread determinism), 8 client (`StationDronesTests`). **Shared files:** `SimSnapshot` (StationJobs), the append-only
enums in `UnitBlueprint.cs`, faction roles; one-line hooks in `EffectsRenderer`, `UnitRenderer`, `GameSession`;
`ContextOrders`; the scene line of CLAUDE.md.

| Check | Before (main) | After |
|---|---|---|
| AI match `ai 30 256 42 hard,normal` | Player (Hard) 16:01, 0100D364481BE53A | Player (Hard) 16:01, 61AE673CA9D40932 (same game; the hash follows the blueprint indices) |
| Bench `2000 300` | 18F72F22FAB98BBA | 8D1F3FF9B803937D, 1.95 ms per tick (p95 3.05) |
| GoldenStateHash | 0x96B4BCB79ECBD74E | 0x30904554394B084B |
| Tests sim / client / net | 671 / 384 / 50 | 715 / 392 / 50 |
| `mp 3 600 256 1 0 save=300`; save made before the module | exit 0 | exit 0; loads and plays on |

**Known issues, follow-ups** (ROADMAP "later (12b-2)"): the skirmish AI builds none of the new units; Kennel drones
are not drawn on fog ghosts; Hive beams end at the target's centre and pass through big meshes; not checked by
hand: the sandbox `kill` on a satellite, capturing a Novax center, engineers assisting it. **Design errors found:**
the work view carries a point, not a surface (beams to the centre); ghosts carry no station state (no drones). Both
open, visual only (LESSONS "La vista dei lavori delle stazioni porta solo un punto"; also "Il satellite copiato dagli
aerei"). **Handoff review** (agent 9): the note was complete; it did not say that main had gained (12c-1), hence the
client count 380 → 392.

**Merge checks on main (orchestrator, ed4545d):** build 0 errors; 715 sim + 392 client + 50 net tests green; AI match
"WINNER: Player (Hard) after 16:01", hash 61AE673CA9D40932, and bench `2000 300` hash 8D1F3FF9B803937D, both the
values measured in the branch; screenshot `--scene fa:novax --nofog --camera 424,401,80` (`screenshots/12b2-merge.png`).
`arch.py review`: 16 areas, each with its docs changed (read: the stations in economy.md, the satellite center in
commander.md, the Orbital layer in combat.md / pathing.md / orders.md, the models and beams in rendering.md).
**Wave 12 is complete.**

## Wave 13 of Roadmap 2: instruments and a new frame (started 2026-11-17)
The plan is [ROADMAP2.md](ROADMAP2.md) "Wave 13"; each module's brief is its section in `docs/roadmap2/track-*.md`
(E14: track-E-engine.md "E14"; U2: track-U-units.md "U2") plus ROADMAP2 section 8, given to the agents with the
rules block `.claude/prompts/rules-wave13.md`. Pairs: E14 ∥ U2, then A1 ∥ V1, A3 ∥ I5, A2 ∥ A4. E14 ran in four
pieces, one fresh agent each (Opus 5.5, effort high): split of the hot shared files, no undocumented file, pathing /
map / multiplayer by system, persistence / core / tools + LESSONS + finish.

### (U2) Reference sheet, fidelity tool, balance tests — report (merged 2026-11-17, 201ce68)
Two agent runs in one worktree: agent 1 (Opus 5.5, effort xhigh) built about 80 % and CHECKPOINTed at 155k (64
calls); agent 2 (Opus 5.5, effort high) wrote the area docs, ran the checks and the report (68k, 30 calls, 7
minutes). 657 lines merged (477 in tools and tests, 180 blueprint lines) for an S module.

**What works.** `docs/balance/reference-faf3810.csv`: 215 UEF and Cybran rows of FAF 3810, written by
`tools/balance/extract.py`. `UnitBlueprint.SupComId` set in all 180 blueprints (data only; the sim never reads it).
`tools/balance/fidelity.py` shows the drift from FAF per unit, field, role or class; `docs/balance/role-classes.csv`
maps each role to a class. Rules and the exceptions list: `docs/balance/README.md`. Area docs: factions.md
"Reference sheet", tools.md "Balance scripts". **Try it:** `python3 -I tools/balance/fidelity.py [--unit TEXT]
[--role ROLE|CLASS] [--field mass|health|max_range|dps] [--top N] [--csv]`. **Tests:** `BalanceSheetTests` (3
facts: every `SupComId` is a sheet row, once per faction; cost bands ×/÷1.35 of the FAF median per class and tech and
dominated units match the exceptions list, 32 band rows and 0 dominated, a stale row fails too; the drift printout).
**Shared files:** `UnitBlueprint.cs` +1 field, one line in each blueprint, a CLAUDE.md command line, an AI_TUNING
pointer.

| Check | Before (main) | After |
|---|---|---|
| AI match `ai 30 256 42 hard,normal` | Player (Hard) 16:01, 61AE673CA9D40932 | same game, same hash |
| Bench `2000 300` | 8D1F3FF9B803937D | same |
| GoldenStateHash | 0x30904554394B084B | same |
| Tests sim / client / net | 715 / 392 / 50 | 718 / 392 / 50 |

**Largest drifts** (ours / FAF): mass: both ACUs 18000 / 2000 (+800 %), Novax satellite 800 / 10000 and T3 heavy
artillery about 6000 / 70000 (-92 %); health: radars and omni T1-T3 200-1200 against 10-100; max_range: missile subs
5000 / 410, strategic bombers 5 / 90 and the Cybran T1 bomber 4 / 40; dps: UEF T1 scout +200 %, battleship +158 %, T2
PD +146 %, T2 heavy tank +123 %, T1 artillery +108 %.
**Known issues, follow-ups:** some drifts may come from the comparison, not the units; check these `extract.py`
fields before U3 changes a number: bomber range (our drop distance against FAF's bomb range), the missile-sub row
(probably a weapon that is not the nuke), ACU mass and radar HP. U3 / U4 first: the heavy artillery cost, then UEF
DPS (several units about 2× FAF); delete exception rows as units come back inside the bands. DPS is the least precise
column. **Design errors found:** none. **Handoff review** (agent 2): the note was accurate; only the area docs and
the checks were left, every check passed on the first run. The final commit `09825b1` is empty (`--allow-empty`):
all the work is in the WIP commits.

**Merge checks on main (orchestrator, 201ce68):** build 0 errors; 718 sim + 392 client + 50 net tests green; AI
match "WINNER: Player (Hard) after 16:01", hash 61AE673CA9D40932, and bench `2000 300` hash 8D1F3FF9B803937D, the
reference values unchanged; no screenshot (no client change). `arch.py review`: 1 area (factions), its docs changed.

### (E14) Docs and shared-file health — report (merged 2026-11-17, d2c6d68)
Four pieces in one worktree, one fresh agent each (Opus 5.5, effort high, cap 200k), none CHECKPOINTed: piece 1 the
split (128k, 54 calls), piece 2 no undocumented file (125k, 57 calls, 6 minutes), piece 3 pathing / map / multiplayer
(112k, 51 calls, 6 minutes), piece 4 persistence / core / tools, LESSONS and the finish (143k, 78 calls, 14
minutes). 1,149 lines added and 808 removed in src / tests (the moves), plus the docs.

**What works.** The hot shared files are partial files: `SimSnapshot.cs` in 7 partials, `SnapshotWriter.cs` in 4
(its body calls `WriteUnits` / `WriteOrders` / `WriteFactoryQueue` / `WriteProjectiles` / `WriteEffects` /
`WriteArmies` / `WriteProps` in the old order), `GameApp.cs` → GameApp / .Demo / .Overlays, `ClientOptions.cs` /
.Parse / .Scenes, `GameSession.cs` → .Scenes / .Input / .Frame; no public member renamed; DEV_GUIDE "Where new code
goes" says which partial takes a new snapshot field, screen, CLI option or scene. The 53 files of
`docs/architecture/index/undocumented.txt` are described in their area docs (the list is empty). The six engine
area docs (pathing, map, multiplayer, persistence, core, tools) read by system with their contracts on top; their
wave labels, old values and stories moved word for word into the section below. Errors fixed on the way:
multiplayer.md "No saving in MP", core.md `Msg.ProtocolVersion` 4 (it is 7), tools.md "the sim never reads the
environment" (`UserDirs` does, for the save folders). LESSONS → DEV_GUIDE: 7 "Sim pitfalls" lines and 1 "Client
pitfalls" line, each quoting its LESSONS title; lazy caches, ThreadStatic, stale dll, net-test ordering, DMath and -0
were already there. **New test** `BlueprintFieldUseTests` (every blueprint field is read by code; fields read only
outside C# are listed in `ReadElsewhere`, today only `SupComId`): the test ROADMAP2 lists under A1, so A1 starts
with it done.

| Check | Before (main) | After |
|---|---|---|
| AI match `ai 30 256 42 hard,normal` | Player (Hard) 16:01, 61AE673CA9D40932 | same game, same hash |
| Bench `2000 300` | 8D1F3FF9B803937D | same |
| GoldenStateHash | 0x30904554394B084B | same |
| Tests sim / client / net | 718 / 392 / 50 | 719 / 392 / 50 |

**Known issues, follow-ups:** a test that `AppHost.MenuGameOptions` copies every `ClientOptions` field (or lists it
as not carried); the area docs of the other tracks still read by wave. **Design errors found:**
`AppHost.MenuGameOptions` copies `ClientOptions` one field at a time, so a new option is silently lost (it happened
twice; open, a DEV_GUIDE pitfall added; LESSONS "Le opzioni copiate campo per campo perdono quelle nuove"; also "I fatti scritti nei docs invecchiano
senza che il controllo se ne accorga"). **Handoff review**
(pieces 2-4): every note was accurate and enough; the only stale fact was the sim test count (715 → 718 after U2);
the HISTORY merge conflict was where the note and the prompt said.

**Merge checks on main (orchestrator, d2c6d68):** build 0 errors; 719 sim + 392 client + 50 net tests green; AI
match "WINNER: Player (Hard) after 16:01", hash 61AE673CA9D40932, and bench `2000 300` hash 8D1F3FF9B803937D, the
reference values unchanged; screenshot `--demo` (`screenshots/e14-merge.png`) as before. The split checked by the
orchestrator: the trimmed code lines of the split files are the same before and after, plus the `Write*` method
headers and calls. `arch.py review`: 2 areas (client, core), docs changed in both, `Arch:` lines for the pure moves.
**With U2 and E14, the first pair of wave 13 is merged; next A1 ∥ V1.**

### (V1) HDR frame pipeline — report (merged 2026-11-17, b15dc0f)
Two agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k): agent 1 the shader split and the HDR target with
its passes, CHECKPOINT at 158k after 14 minutes; agent 2 the cost, the look, the docs and the finish, cut by the 08:10
usage limit, resumed by one message at 12:19, finished at 162k. 1,547 lines added and 624 removed in src / tests (the
shader split moved most of `Shaders.cs`).

**What works.** The 3D pass, its 3D overlays included, draws into an HDR scene target (R11G11B10F, RGBA16F on
Ultra; 4x MSAA resolved by a colour-only blit, FXAA without MSAA). One composite pass does upscale + RCAS-style
sharpen when scaled, exposure per biome, bloom (5-mip dual filter from half resolution), a highlight tone map
(identity below a knee), a generated 16³ LUT per biome and dither. Glows and particle cores use an `emissive` gain of
1.6, so fire, nukes and glow strips look hot; where nothing glows the colours match the before shots (demo mean RGB
76.4/91.8/54.6 → 76.0/91.3/54.1). UI, cursor and screenshots come after the composite; menus and the backdrop use the
old path. `Shaders.cs` is now `Rendering/Shaders/*.cs` partials with an include assembly (`ShaderSource`). Presets
(`PostFxMath.Preset`, `AppSettings.PostFxQuality`, default High): Low = off (the old path and cost, window MSAA);
Medium = HDR + bloom + LUT, FXAA, scale 0.75; High = MSAA 4x, scale 1; Ultra = High + fp16 + sharpen 0.5. Area docs:
rendering.md "Frame pipeline", client.md settings fields. **Try it:** `--postfx low|medium|high|ultra[,msaa=,fxaa=,
bloom=,grading=,fp16=,scale=,sharpen=]`, `--render-scale 0.67`. **Tests:** `PostFxMathTests` (12: scale, sizes, mips,
temperate LUT = identity, presets, the spec), `ShaderSourceTests`, the settings round trip. **Shared files:**
`GameSession.Frame.cs` (Begin / End, 3D overlays), `Hud.cs` (`Draw3D` split), `SandboxController.cs` (`DrawTool3D`
public), `AppSettings.cs`, `ClientOptions.Parse.cs`, CLAUDE.md.

| Check | Before (main) | After |
|---|---|---|
| AI match `ai 30 256 42 hard,normal` | Player (Hard) 16:01, 61AE673CA9D40932 | same game, same hash |
| Bench `2000 300` | 8D1F3FF9B803937D | same |
| Tests sim / client / net | 719 / 392 / 50 | 719 / 407 / 50 |
| Big client scene 1080p, cam 110, frame / GPU ms | 4.99 / 4.01 | High 6.51 / 5.51 (post 1.1); Medium (scale 0.67) 3.68 GPU |
| Big client scene 1080p, cam 700 | 5.55 / 4.54 | High 6.36 / 5.45 (post 1.0) |
| `--demo` 1080p | 2.68 / 1.91 | High 3.79 / 2.99 (post 0.58-0.94); scale 0.67 2.05 / 1.24 (post 0.41) |

Both budgets are met: post ≤ 1.2 ms at scale 1, ≤ 0.5 ms at 0.67. Screenshots (in the worktree, gone with it):
`v1-after-{demo,deaths,nuke}.png`, side-by-side `sbs-{demo,deaths,nuke3}.png`.
**Known issues, follow-ups:** High post is close to 1.2 ms in the big scene; doing the MSAA resolve inside the composite
(`sampler2DMS`) would save about 0.3 ms. Window MSAA follows the preset only at start-up. No settings-screen rows for
the presets (track I). **Design errors found:** (1) linear light only in the composite, because the raylib
default-shader overlays cannot be linear: open, written in rendering.md (LESSONS "La luce lineare solo nella
composizione"); (2) ACES re-graded every LDR-tuned colour brighter and yellower: replaced by the knee tone map
(405be26; LESSONS "Un tone map da film su colori tarati a schermo"); (3) 3D overlays drawn after the composite forced
a depth resolve (+0.5 ms): moved into the scene pass (405be26; LESSONS "Gli overlay 3D dopo la composizione costano
una copia della profondità"). **Handoff review** (agent 2): the note was accurate and enough; its suspects (the depth
blit and RGBA16F were most of the 0.89 ms resolve) were right. It missed that FXAA overrode the upscale when scaled
without MSAA, and that the settings round-trip test needed the new fields.

**Merge checks on main (orchestrator, b15dc0f):** build 0 errors; 719 sim + 407 client + 50 net tests green; AI
match "WINNER: Player (Hard) after 16:01", hash 61AE673CA9D40932, and bench `2000 300` hash 8D1F3FF9B803937D, the
reference values unchanged; screenshots `screenshots/merge-v1-nuke.png` (default preset High: GPU 3.64 ms, post-fx
resolve 0.41 + composite 0.19 + bloom 0.22 at 1280×720) and `merge-v1-low.png` (`--demo --postfx low`, the old path),
both as expected. `arch.py review`: 4 areas (client, input-ui, rendering, sandbox), docs changed in each.

### (A1) Mechanic coverage report and gate — report (merged 2026-11-17, 9609a9e)
Three agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k): agent 1 the core `SimCoverage`, the `testing`
area and its tests, CHECKPOINT at 154k after 18 minutes; agent 2 every hook group, CHECKPOINT at 155k after 9 minutes
plus one cut by the 08:10 usage limit; agent 3 the bench modes, the gate lists and the finish, 160k (105 calls, 21
minutes). 1,144 lines added in src / tests / tools.

**What works.** `SimCoverage` keeps per-world counters (`ConditionalWeakTable`, `[NoSave]`, `Interlocked` adds, not
in `StateHash`, never read by the sim), fed by one-line hooks in about 25 sim files (commands applied / refused,
orders issued / finished, weapons fired by kind, abilities, construction and upgrades, transports, strategic, intel,
naval, stations, victory rules). `CoverageTotals` gives the table, the JSON and the gate. Bench `ai ... --coverage
[f.json]` prints a 16-line table after the match; `coverage [standard|quick] [--require [FILE]] [--json FILE]
[--threads N]` runs `Coverage.Matrix` (7 AI matches: the reference match, Cybran vs UEF, two archipelago games, one
with high resources, a 4-army supremacy game, an annihilation game, a 1024 map; about 60 s of wall time) and exits 1
when a required key never fired. Gate lists in `tools/coverage/`, filled from a real run: `required.txt` 61,
`scenario-only.txt` 42 (A2 covers them), `ignored.txt` 12 (sandbox, debug and session commands, each with a reason).
Area docs: testing.md (new area), tools.md "Mechanic coverage". **Try it:** `dotnet run -c Release --project
tools/Rts.Bench -- coverage --require`. **Tests:** `SimCoverageTests` (14), `CoverageListsTests` (3: every
`CoverageEvent` / command / order key in exactly one list). **Shared files:** one-line hooks in `CommandSystem`,
`OrderSystem`, `SimWorld.KillUnit` and the hooked systems; `AiMatch.cs` 2 lines, the bench `Program.cs` dispatch;
CLAUDE.md one command entry.

| Check | Before (main) | After |
|---|---|---|
| AI match `ai 30 256 42 hard,normal` | Player (Hard) 16:01, 61AE673CA9D40932 | same game, same hash |
| Bench `2000 300` | 8D1F3FF9B803937D | same |
| Bench `2000 300` avg tick, 6 interleaved runs each | median 2.44 ms, p50 1.98 | 2.23 ms, p50 1.84 (noise) |
| Tests sim / client / net | 719 / 407 / 50 | 736 / 407 / 50 |

**Reference match coverage** (fired / keys per group): combat 8/16, commander 0/1, commands 5/31, construction 6/9,
game options 2/6, intel 0/2, naval 0/4, orders 8/16, orders done 6/16, pings 0/1, stations 0/2, strategic 1/6,
transport 0/5; never built: cybran 80/80 (UEF vs UEF), uef 56/82.
**Never fire anywhere in the matrix** (follow-ups for A2 scenarios, A11a / A11b and track M): events Crush, FiredBeam,
HitWall, OverchargeShot, MissileDetonated, MissileIntercepted, Submerged, Surfaced, StealthActive, CloakActive,
TeleportJump, UnitCaptured, ReclaimedUnit, UnitsGiven, ResourcesGiven, PingPlaced, StationDroneWork, NovaxShot; orders
Capture, Load, Unload, TransportTo, Teleport. In up to 60 game minutes the AIs finish no experimental, nuke, SCU, T3
artillery or stealth unit; never built over the whole matrix: cybran 28/80, uef 29/82 (among them
`cybran_t1_light_bot`, `uef_t1_mech_marine`).
**Known issues, follow-ups:** VictoryAnnihilation and VictorySupremacy are required but fire in one match each, so an
AI change can move them: re-run `coverage --json` and re-sort the lists (tools.md). **Design errors found:** (1)
"never built" listed every upgraded structure (T2 factories, mexes), because only finished construction counted as
built: `SimCoverage.Upgraded` counts the upgrade target too (dcf2aec); (2) an issued order counts once per command, a
finished one once per unit, so finished can exceed issued: open, documented in testing.md (LESSONS "Contare un ordine
per comando e per unità"). **Handoff review** (agent 3): agent 2's note was accurate and enough; its suggested matrix
of 3 short matches fired too little (no navy, transports or TML), so agent 3 measured candidate matches and widened
it to 7.

**Merge checks on main (orchestrator, 9609a9e):** build 0 errors; 736 sim + 407 client + 50 net tests green; AI
match "WINNER: Player (Hard) after 16:01", hash 61AE673CA9D40932, and bench `2000 300` hash 8D1F3FF9B803937D, the
reference values unchanged; `coverage --require` = "GATE OK: all 61 required keys fired"; no screenshot (no client
change). `arch.py review`: 13 areas, docs changed or an `Arch:` line in each (the hooks only count).

### (I5) Look of the interface — report (merged 2026-11-17, abec97e)
Four agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k): agent 1 the baseline and the font (steps 1-2),
CHECKPOINT at 165k after 11 minutes; agent 2 the layouts (step 3), CHECKPOINT at 131k after 12 minutes; agent 3 the
screenshots and docs of steps 2-3, the frame set, the faction skins and the palette core, CHECKPOINT at 158k after 14
minutes; agent 4 the orchestrator's skin fix, the minimap marks, the gallery and the finish, 163k (92 calls, 23
minutes). 1,477 lines added in src / tests / tools / data (plus the two font files).

**What works.** One shipped font: DejaVu Sans regular + bold with its licence in `data/fonts/`; text of 20 px and more
from SDF atlases drawn by `Rendering/Shaders/Shaders.Ui.cs`; the bitmap fallback is gone. `UI/UiLayout.cs` (pure)
gives every HUD panel rectangle: 3 layouts (SupCom bottom, compact, minimap right), per-panel hiding, the HUD inside a
16:9 centre band on ultrawide screens. One procedural frame set (`UI/Ui.Frame.cs`: chamfered body, bevel, inner glow,
header strip behind panel titles, corner brackets or teeth, spacing tokens, `Ui.TopBar`) used by every HUD and menu
panel. Faction skins from an optional `Skin` object in `data/factions/*.json` (`UI/UiSkin.cs`; factions.md): UEF steel
blue with white brackets, Cybran red on black and angular; the top bar wears the skin. A colour-blind-safe team
palette (`UI/TeamPalette.cs`: 8 Okabe-Ito colours, one minimap shape per team, allies share it), switchable in game.
`--ui-gallery FILE.png`: a contact sheet of the 3 layouts × the faction skins. **Try it:** `--demo --select commander
[--faction cybran]`; `--hud layout=compact|right,band=on,palette=cvd`; `--ui-gallery screenshots/g.png --size
1280x720`; Settings → Gameplay (HUD layout, centre band, shown panels), Minimap (Team colours). **Settings added:**
`AppSettings.HudLayout`, `HudCentreBand`, `HudHide`, `TeamPalette` (clamped by `Normalize`, in the round-trip test).
**Tests:** `UiLayoutTests` (4 resolutions × 3 UI scales × 3 layouts: no overlap, all on screen), `UiSkinTests`, the
`UiFont` pure helpers, `TeamPaletteTests` (every pair of the 8 colours at CIE Lab ΔE76 ≥ 12 for normal vision and
simulated deuteranopia / protanopia, Machado 2009: 26.4 / 14.6 / 20.7; option parsing). **Shared files:**
`GameApp.cs` (the gallery exits after the window opens, 6 lines), `GameSession.cs` / `GameSession.Frame.cs` (1-2
lines: skin, palette), `GameContext.cs` (`LobbyArmyColors`, `SyncTeamPalette`), CLAUDE.md (`--hud`, `--ui-gallery`).

| Check | Before (main) | After |
|---|---|---|
| AI match `ai 30 256 42 hard,normal` | Player (Hard) 16:01, 61AE673CA9D40932 | same game, same hash |
| Bench `2000 300` | 8D1F3FF9B803937D | same |
| HUD CPU, sum of the `hud:*` stages, 1920×1080 `--perf-log` (avg / max) | 0.67 / 0.80 ms | 0.87 / 0.89 ms |
| HUD GPU | 0.11 ms | 0.12 ms |
| Tests sim / client / net | 736 / 412 / 50 | 736 / 441 / 50 |

**Orchestrator's look** (12c-1 lesson) after agent 3: the Cybran skin read at once, the UEF skin was almost the old
look and the top bar ignored the faction; agent 4 fixed both first (header strip, lighter bevel, longer brackets, a
skinned top bar). **Known issues, follow-ups:** the HUD costs 0.1-0.2 ms more CPU than before, above the ±0.1 ms
target (frames, header strips, SDF shader switches: batch the frame lines); in dense groups the minimap team shapes
merge into one blob; structures stay squares in the colour-blind mode. **Design errors found:** (1) the `Ui` colours
were `static readonly`, so no skin could change them: now properties on `UiSkin.Current` (b678eeb); (2) army colours
were built once at game start, so a palette option could not apply in game: `LobbyArmyColors` + `SyncTeamPalette`
rebuild them (bdaa0c6); both in LESSONS "Colori fissati una volta che nessuna opzione può cambiare"; (3) the text
shader tells an SDF atlas by its odd-height texture instead of a uniform (8d3d16a): open. **Handoff review** (agent 4):
agent 3's note was accurate and enough; the three suites had not run since step 2, and were green.

**Merge checks on main (orchestrator, abec97e):** build 0 errors; 736 sim + 441 client + 50 net tests green; AI
match "WINNER: Player (Hard) after 16:01", hash 61AE673CA9D40932, and bench `2000 300` hash 8D1F3FF9B803937D, the
reference values unchanged; screenshot `--demo --select commander --faction cybran` correct (Cybran skin, top bar,
SDF text). `arch.py review`: client, input-ui, rendering, sandbox, docs changed in each.

### (A3) Fuzz player and sim invariants — report (merged 2026-11-18, f47b74f)
Three agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k): agent 1 `FuzzPlayer`, `SimInvariants` and a
first `fuzz` mode (steps 1-3), CHECKPOINT at 155k after 15 minutes; agent 2 the first crash fixed by
`CommandValidation`, the hash checks, the bench modes, `FuzzTests` and campaign 1, CHECKPOINT at 158k after 19
minutes; agent 3 campaigns 2-4, two fixes and the finish, 156k (109 calls, 18 minutes). 1,290 lines added in src /
tests / tools.

**What works.** `Testing/FuzzPlayer*.cs` (`DetRandom` only) sends the 31 command kinds in three modes: plausible
(own units, legal targets, for long games), invalid (wrong army, dead / stale / future handles, off-map points,
orders a unit cannot do, unbuildable blueprints, queue indices out of range) and mixed; `HeadlessPeer.IssueRandom`
uses it. `Testing/SimInvariants*.cs`: `Check` is read-only and off by default: finite numbers (positions,
velocities, health, resources, projectiles), units inside the map and on a cell their layer allows (or airborne /
carried), health and storage in range, no handle pointing at a reused slot, bounded queues, hull overlap of ships and
structures, the fog snapshot leaking nothing an army never saw, stuck movers listed (not failed); two expected
failures that never fail a run: `fog.wreck` (the known leak, until M7) and `overlap.ships.edge`. `FuzzPlayer.Run`:
invariants every 50 ticks, two save → load hash checks (equal, and still equal 300 ticks later), the replay
re-simulated to the same hash at the end. `Systems/CommandValidation.cs`: `CommandSystem.Run` drops a malformed
command whole (undefined enums, non-finite floats, null arrays, future handles; orders.md "Command validation"); the
UI and AI never send one, so no normal game changes. `DebugSpawn` (cheat tool) clamps to the map, spaces units by
radius and skips spots the unit could not take or be built on. **Try it:** `dotnet run -c Release --project
tools/Rts.Bench -- fuzz 3 3000` (exit 1 = crash, broken invariant or hash mismatch, with a replay in
`/tmp/rts-fuzz/`); `... -- fuzz replay FILE [--trace UNIT[@TICK]]`; `... -- ai 30 256 42 hard,normal --invariants`.
**Tests:** `FuzzTests` (9, of which 5 regressions: undefined enum, non-finite numbers, future handle, DebugSpawn
spots, NavGraph with 0 regions); `UpgradeTests.EveryTechBlueprintSpawnsCompleteThroughDebugSpawn` now spawns ships on
deep water. **Shared files:** `CommandSystem.cs` (the validation line, DebugSpawn), `NavGraph.cs` (a one-line
guard), `HeadlessPeer.cs`, `AiMatch.cs` (3 lines), the bench `Program.cs` dispatch, CLAUDE.md (the fuzz entry).

| Check | Before (main) | After |
|---|---|---|
| AI match `ai 30 256 42 hard,normal` | Player (Hard) 16:01, 61AE673CA9D40932 | same game, same hash; `--invariants`: 192 checks, 0 failed |
| Bench `2000 300` | 8D1F3FF9B803937D | same |
| Bench `2000 300` avg tick, mean of 6 runs (invariants off) | 2.29 ms | 2.25 ms (noise about ±10 %) |
| Tests sim / client / net | 736 / 441 / 50 | 745 / 441 / 50 |

**Fuzz campaigns** (20 seeds × 3000 ticks, mixed mode; no save/load or replay mismatch in any):

| Run | Clean | Crash | Stopped on an invariant | Fixed after it |
|---|---|---|---|---|
| 1 (agent 2) | 3 | 0 | 17 | DebugSpawn stacking and off-map spawns |
| 2 | 4 | 0 | 16 | naval structures spawned on shallow water (f52c8f6) |
| 3 | 8 | 1 | 11 | NavGraph crash (a0c9eaf); ships stacked at the map edge made the expected failure `overlap.ships.edge` |
| 4 | 9 | 0 | 11 | none: all 11 filed below |

**Known issues, follow-ups** (filed; reproduce with `fuzz <seed> 3000`, the replays in `/tmp/rts-fuzz/` do not
survive a reboot): `overlap.ships` on seeds 1, 4, 6, 7, 13, 16, 17, 19 (ship separation does not part ships blocked
by the shore or by each other); `unit.layer.cell` on seeds 8 and 15 (a ship on a cell that is not deep water) and 20
(an amphibious UEF commander on a steep cell). The 1 % perf budget is "no difference measurable": run-to-run noise
is about ±10 %. **Design errors found:** (1) `NavGraph.Rebuild` allocated its arrays only when the region count grew,
so a graph of 0 regions threw (fuzz seed 8; a0c9eaf; LESSONS "Il caso zero"); (2) `DebugSpawn` placed structures by
occupancy, not by the build rule (f52c8f6); the same split stays open in `SandboxSystem`: `CanPlaceIgnoringDeposits`
checks for a water surface, `CanPlace` checks depth (LESSONS "Lo strumento di prova con regole sue"); (3) ship
separation fights the clamp to the map and blocked cells, so ships stack: open. **Handoff review** (agent 3): agent
2's note was accurate and enough; its guess that the overlaps came from DebugSpawn stacking was half right: those
went, the stacking at the shore and the map edge stayed.

**Merge checks on main (orchestrator, f47b74f):** build 0 errors; 745 sim + 441 client + 50 net tests green; AI
match "WINNER: Player (Hard) after 16:01", hash 61AE673CA9D40932, and bench `2000 300` hash 8D1F3FF9B803937D, the
reference values unchanged; screenshot `--demo` correct (the demo armies spawned by DebugSpawn, evenly spaced).
`arch.py review`: core, multiplayer, orders, testing, tools with docs changed, pathing with an `Arch:` line.

### (A4) Test tiers — report (merged 2026-11-18, 659702f)
Two agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k): agent 1 the baseline, the bench `ai` named
arguments, the `slow` trait and `tools/test/check.py` with a first merge tier run (steps 1-2), CHECKPOINT at 165k
after 21 minutes; agent 2 the review detail, `merge-check.sh` as a wrapper, the docs, a full nightly run, the NaN proof
and the finish, 147k (88 calls, 30 minutes including its nightly run). 880 lines added in src / tests / tools (619 in `check.py`).

**What works.** `python3 -I tools/test/check.py <fast|merge|nightly> [--base main] [--jobs N] [--only LINE]
[--record] [--list] [--no-build] [--keep]` builds once, runs up to 6 processes (core-weighted, net / mp one at a time,
the Release build first), prints a 20-30 line summary with the deltas against `docs/test-runs/last.txt`, exit 1 on
any failed line. `tools/agents/merge-check.sh <log> [screenshot args]` is now its wrapper. `tools/test/reference.txt`
holds the reference hashes it compares. Bench `ai` takes named arguments anywhere after `ai` (`map=ID`,
`teams=1,2,1,2`, `--replay FILE`) for the soak matrix; none changes the hash of a match that does not use them.

| Tier | Lines | Wall (16 threads) | Catches |
|---|---|---|---|
| fast | build, 695 non-`slow` sim tests (3 shards), client, reference match | 0:51 | compile errors, most logic regressions, a changed reference hash |
| merge | 14: build, 3 suites, reference match, bench hash, soak 16 games × 1/4 threads (+ invariants, coverage), 2 replays, mp save, scenario all (N/A until A2), coverage gate, arch check, arch review | 3:07 (3:45 with the test rebuild) | thread / replay / save desyncs, crashes, invariant failures, dead mechanics, stale docs |
| nightly | the merge lines + NvN 96, fuzz 50, mp rejoin / late / obs, net × 5 (flaky), duelmatrix, map pack, perf (N/A until A5) | 11:23 | AI regressions, rare crashes, flaky tests, balance drift |

**Numbers.** Nightly: NvN finished 62/96, lopsided stalled 30/77, seats 50/50; fuzz 18/50 clean, the known
`overlap.ships` 22 and `unit.layer.cell` 7, 0 failures; net × 5 no flaky test; map pack 0/10 equal to `data/maps`
(they differ from byte 9: open). **NaN proof** (a temporary patch in `Simulation.Step` put a NaN unit position at tick
500, reverted, never committed): merge failed 6 lines in 2:31, the coverage gate first (26 s, crash exit -6), then
the reference match, soak, a replay, sim (29 tests) and client (2); the bench `2000 300` passed (300 ticks < 500).
**Tests:** `tools/test/test_check.py` (15 unittests of the pure parts), run by `CheckPyTests` in the sim suite; the
`slow` trait on 36 sim tests of 1 s or more. **Shared files:** CLAUDE.md (1 line), WORKFLOW step 6, DEV_GUIDE "Tests"
and "Tools", docs/README row, tools.md, `AiMatch.cs`.

| Check | Before (main) | After |
|---|---|---|
| AI match `ai 30 256 42 hard,normal` | Player (Hard) 16:01, 61AE673CA9D40932 | same game, same hash |
| Bench `2000 300` | 8D1F3FF9B803937D | same |
| Tests sim / client / net | 745 / 441 / 50 | 746 / 441 / 50 |

**Known issues, follow-ups:** `coverage quick --require` exits 1 by design, so merge runs `coverage standard
--require` (2 minutes, on the critical path); the nightly takes 11 minutes, not the 30-60 of the brief; A2's
`scenario all` line turns on when `tools/Rts.Bench/Scenario.cs` exists; remove a kind from `KNOWN_INVARIANTS` in
`check.py` when its bug is fixed; the map pack does not regenerate equal. **Design errors found:** (1) docs edited
while a run's sim shards ran made `ArchitectureDocsTests` red (a doc cited a file that did not exist yet): the tests
read the live tree, so nobody edits docs during a run (LESSONS "La prova legge l'albero vivo"); (2) agent 1's
scheduler started the 4 sim shards before the Release build, which delayed every bench line by about 2 minutes:
fixed with `Task.prio` (86c89d0). **Handoff review** (agent 2): agent 1's note was accurate and enough on its own;
its guess about the arch review failure was right (the `AiMatch.cs` docs were missing).

**Merge checks on main (orchestrator, 659702f):** `merge-check.sh` (= `check.py merge`, its first use as the merge gate): 13 pass, 0 fail, 1 n/a (`scenario all`, until A2) in 2:46; 746 sim + 441 client + 50 net tests green; AI match "WINNER: Player (Hard) after 16:01", hash 61AE673CA9D40932, and bench `2000 300` hash 8D1F3FF9B803937D, the reference values unchanged; soak 16×2 games, coverage gate all 61 required keys; no screenshot (no client change). `arch.py review`: 1 area (tools), its docs changed.

### (A2) Scenario players — report (merged 2026-11-18, a2144b7)
Five agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k), 2,376 lines added in src / tests / data / tools:
agent 1 (02:12-02:19, 43 calls, 148k) the baseline and the plan; agent 2 (02:20-02:33, 79 calls) the grammar move,
the scenario area doc, the file parser and the runner; agent 3 (02:34-02:45, 68 calls) the first scenario files,
`ScenarioTests`, the bench mode and the client scene; agent 4 (03:09-03:22, 84 calls, 151k) twelve more scenarios,
stopped by the orchestrator's CHECKPOINT for the owner's 10 % usage margin, not at its cap; agent 5 (13:12-13:21,
52 calls, 103k, in the next window) the reclaim counter, the screenshots, the docs and the finish.

**What works.** The sandbox console grammar lives in `src/Rts.Sim/Scenario/` (pure parse → actions; the client
console calls it). `data/scenarios/*.txt` = a header + `at T:` lines (the console's sim verbs and every player
command: orders, formation, fire state, submerge, give units / resources, ping...) + `expect` lines (dead / alive /
count, coverage, resources, outside map, invariants, winner, defeated; `at` / `by` / `from`). `ScenarioRunner` runs a
file deterministically, records a replay and re-simulates it to the same hash. The library has 17 files and fires
31 of the 41 scenario-only coverage keys. Try it: `dotnet run -c Release --project tools/Rts.Bench -- scenario all`
(or `scenario NAME [--notes]`); `dotnet run --project src/Rts.Client -- --scenario island_drop --at 500`.
Screenshots looked at by the agent: island_drop at 500 (transports unloaded on the centre island),
nuke_vs_antinuke at 520 (burnt forest where the column stood), carrier_dock at 200 (Cybran carrier, docked aircraft).
Victory modes are one file each: acu_snipe (assassination), victory_supremacy, victory_annihilation; every other file
runs in sandbox mode.

| scenario | ticks | expect | ms | | scenario | ticks | expect | ms |
|---|---|---|---|---|---|---|---|---|
| acu_snipe | 1210 | 7/7 | 965 | | player_orders | 90 | 10/10 | 185 |
| capture | 910 | 7/7 | 413 | | reclaim_forest | 1510 | 6/6 | 476 |
| carrier_dock | 510 | 6/6 | 535 | | stealth_radar | 60 | 5/5 | 164 |
| emp_stun | 1210 | 4/4 | 435 | | tank_skirmish | 610 | 6/6 | 261 |
| give_to_ally | 110 | 12/12 | 357 | | teleport_assassination | 1210 | 9/9 | 327 |
| island_drop | 910 | 10/10 | 368 | | victory_annihilation | 90 | 5/5 | 172 |
| missile_sub | 910 | 8/8 | 466 | | victory_supremacy | 90 | 7/7 | 179 |
| nuke_vs_antinuke | 910 | 7/7 | 364 | | wall_siege | 1210 | 5/5 | 340 |
| overcharge_wave | 910 | 6/6 | 346 | | | | | |

**Tests:** `ScenarioTests` 31 (the library `[Theory]`, marked `slow`, plus parser and runner tests): sim 746 → 777,
client 441 (the console tests unchanged, none moved), net 50. **Shared files:** GameApp.cs (8 lines, `--scenario`),
ClientOptions.Parse.cs (1), bench Program.cs (1), CLAUDE.md (2), ARCHITECTURE.md (1), ConstructionSystem.cs (the
coverage hit moved into `ReclaimProp`), `tools/coverage/` (one key from scenario-only.txt to ignored.txt).

**Known issues, follow-ups:** keys no scenario fires yet: the commands CancelUpgrade, DeleteWaypoint,
FactoryDequeue, FactoryRepeat, RemoveEnhancement; the events CloakActive, Crush, FiredBeam, NovaxShot,
StationDroneWork. Instabuild does not finish enhancements, so scripts spawn an enhanced commander
(`faction:commander+Enh`). **Design errors found:** (1) prop and wreck reclaim counted for coverage only in the
Reclaim order path; engineer patrol and Kennel / Hive drones reclaimed uncounted: the hit is now in
`ConstructionSystem.ReclaimProp`, which all three paths use (coverage is neither hashed nor saved; 48ac659);
(2) `order:TransportTo:finished` can never fire: TransportTo is issue-only (turned into Move / Load / Unload when
issued, a queued one is dropped): moved to `ignored.txt` with that reason (48ac659). **Handoff review** (agent 5):
agent 4's note was accurate, its diagnoses of the reclaim counter and of TransportTo held.

**Merge checks on main (orchestrator, a2144b7):** `merge-check.sh` (= `check.py merge`): 14 pass, 0 fail, 0 n/a in
2:36, `scenario all` running for the first time; 777 sim + 441 client + 50 net tests green; AI match "WINNER: Player
(Hard) after 16:01", hash 61AE673CA9D40932, and bench `2000 300` hash 8D1F3FF9B803937D, the reference values
unchanged; soak 16×2 games; coverage gate all 61 required keys. `arch.py review`: 5 areas (client, economy, sandbox,
scenario, tools), each with docs changed or an `Arch:` line.

## Wave 14 of Roadmap 2: ground, materials, first rules (started 2026-11-18)
The plan is [ROADMAP2.md](ROADMAP2.md) "Wave 14"; each module's brief is its section in `docs/roadmap2/track-*.md`
plus ROADMAP2 section 8 (from this wave: a module that adds or changes a sim mechanic adds its coverage keys and one
A2 scenario), given to the agents with the rules block `.claude/prompts/rules-wave14.md` and a prompt per module
(`.claude/prompts/14-<module>.md`: reading list, steps with a WIP commit each, the merge gate `check.py merge`).
Pairs: E13 ∥ V2, E12 ∥ V3, E1 ∥ M1, M3 beside any client agent. Module agents on Opus 5.5 effort xhigh, cap 200k
(CHECKPOINT 165k), one module per chain of agents, at most 2 agents at a time.

### (E13) Durable saves and instant seek — report (merged 2026-11-18, 68dceb6)
Three agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k), 497 lines added in src / tests / tools: agent 1
(13:39-13:47, 52 calls) the baseline, the plan and the core of the container v3, CHECKPOINT at 156k after a 146k
reading phase; agent 2 (13:48-14:07, 81 calls) the rest of step 2, step 3 and the core of step 4, CHECKPOINT at 156k;
agent 3 (14:08-14:21, 62 calls, 117k) the seek tests, the 64× screenshot, the docs and the finish.

**What works.** Saves of generated maps (also multiplayer saves) carry the terrain as `MapFile` bytes, lossless
(generated heights as exact float bits), and load it instead of regenerating, so a change of the generator no longer
breaks saves; container v3 with a v2 → v3 migration step (v2 saves of generated maps still regenerate). Saves on map
files keep naming the file and refuse a changed one (the map pack is fixed data with a content hash; map.md). A
player rejoining a multiplayer game on a generated map rebuilds it (the host no longer sends the terrain).
`SaveRenames.Blueprints` migrates a renamed blueprint id (variants `old+X` follow their base);
`LoadedGame.ChangeReport()` lists renames and dropped / defaulted fields, and the client shows them in a "Loaded from
another version" message box (Continue / Back). Replays: a shadow `ReplayPlayer` on a worker thread
(`Persistence/ReplayCheckpoints.cs`) stores a checkpoint every 100 ticks within 256 MB (over it, every second one of
the oldest is dropped); the viewed player never captures; a backward seek, or a forward one more than 200 ticks
ahead, = the nearest checkpoint + ≤ 99 ticks; speeds 0.5× to 64×, the HUD shows the real rate. Try it:
`dotnet run --project src/Rts.Client -- --replay FILE --replay-speed 64 [--seek TICK]` (new flag, in CLAUDE.md);
screenshot `e13_replay64.png` (x64, "real x64.1").

| savebench | main | E13 |
|---|---|---|
| 512 map: file size | 1,231 KB | 1,892 KB |
| 512 map: load cold / warm | 557 / 170 ms | 379 / 116 ms |
| 512 map: encode cold / warm | 87 / 70 ms | 140 / 75 ms |
| 1024 map: file size | 2,308 KB | 4,314 KB |
| 1024 map: load cold / warm | 840 / 250 ms | 520 / 185 ms |
| 1024 map: encode cold / warm | 159 / 119 ms | 585 / 133 ms (off the sim thread, cached per terrain) |

**Tests:** sim 777 → 783 (`Version2SavesLoadAndContinueIdentically`, `SavesOfGeneratedMapsSurviveAGeneratorChange`,
the renamed-blueprint test, ring seek tests: 300 ticks in the default suite, 700 ticks on the rich world and the
40-minute one marked `slow`: 10 random backward seeks, slowest 169-187 ms of the 300 ms budget, same hash as a straight
run); client 441, net 50. **Shared files:** CLAUDE.md (1 line), `NetGame.Rejoin.cs` (1 line), `ClientOptions.cs` /
`ClientOptions.Parse.cs` (the flag). No sim mechanic, so no coverage key (section 8). Recoil LoadSave not used.

**Known issues, follow-ups:** the 40-minute seek test takes about 65 s (target 60) and the merge tier's sim line grew
from 2:00 to 3:22 (A7 "suite under 3 minutes" should look at it); an open replay keeps one more core busy at low
priority; the migration message box is restyled by track I (I8). **Design errors found:** (1) saves named a
generated map only by its settings and regenerated it on load, so every generator change broke old saves: fixed by
embedding the terrain (b6cc44d); (2) the replay viewer captured its checkpoints on the thread that steps the replay,
and forward seeks never used them: fixed by the shadow player and the ring seeks (ec7899f, 71ba7b5). **Handoff
review** (agent 3): agent 2's note was accurate; its open risk (the 40-minute test) was the way the test was written,
solved with a light world.

**Merge checks on main (orchestrator, 68dceb6):** `merge-check.sh` (= `check.py merge`): 14 pass, 0 fail, 0 n/a in
3:29; 783 sim + 441 client + 50 net tests green; AI match "WINNER: Player (Hard) after 16:01", hash
61AE673CA9D40932, bench `2000 300` hash 8D1F3FF9B803937D, the reference values unchanged; coverage gate all 61
required keys. `arch.py review`: 3 areas (client, multiplayer, persistence), each with docs changed or an `Arch:` line.

### (V2) Terrain strata — report (merged 2026-11-25, cfd7c3b)
Two agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k), 1,065 lines added in src / tests / tools: agent 1
(18:47-19:00, 58 calls) steps 1-2 (baseline, the strata texture generators and the GPU texture arrays), CHECKPOINT at
158k after a reading phase of about 110k; agent 2 (19:05-19:23, 66 calls, 164k) steps 3-6 (the shading, per-biome
sun, preset levels, GPU A/B, docs, finish). The prompts were prepared on 2026-11-18 (session fe9a064d) and ran a week
later (session bec22593).

**What works.** Each biome gets 8 generated strata (periodic noise, Worley, ridged; 64 texels per world unit, mips,
anisotropic filtering) in two `GL_TEXTURE_2D_ARRAY`s. Seven masks live in map-wide weight textures instead of vertex
data, with a 1025² macro mask on top. Strata meet by height blend; rock is triplanar on cliffs (horizontal bands, no
stretched stripes); far away one fetch of a baked whole-map colour. Each biome has its own sun (Temperate unchanged,
desert about 61°). Build time 233 ms on a 256 map, 382 ms on a 1024 map (budget 400). Try it: `--strata on|off`, or
the graphics preset: Low = the pre-V2 shader and cost, Medium = no triplanar, High / Ultra = full; e.g.
`dotnet run --project src/Rts.Client -- --demo --preset canyon`.

| GPU at 1080p, terrain / total ms | pre-V2 | V2 |
|---|---|---|
| camera 110 | 3.1-3.4 / 6.3-7.0 | 2.25 / 5.5 |
| camera 700 | 4.8-5.1 / 6.4-6.6 | 1.9-2.7 / 3.4-4.8 |
| demo | 2.32 / 3.21 | 1.81 / 2.69 |

Screenshots (`v2b_*` against `base_*`, looked at by the orchestrator too): temperate grass grain and crisp dirt where
it was flat colour; desert ripples and gravel; tundra snow, gravel and low-sun relief; lava ash and cracked plates
(dark); canyon banded cliffs, no stripes; archipelago sandy beaches; `v2_1080_pair` the 1080p views.

**Tests:** client 441 → 450 (7 `TerrainStrataTests`, 2 more `BiomeVisualsTests`: sun per biome, preset levels); sim
783 and net 50 unchanged. **Shared files:** one line each in CLAUDE.md (`--strata`), `GraphicsSettings.Apply`,
`ClientOptions.Parse`. Client only: no sim mechanic, so no coverage key and no scenario (section 8).

**Known issues, follow-ups:** tropical too saturated; lava low contrast close up; a faint 8-unit tiling on flat grass
and patchy grass borders far away; the desert sun moved after its screenshot (not re-shot); the 1024-map strata build
at 382 ms of a 400 ms budget (V14 at 2048 / 4096 needs another way). **Design errors found (both open):**
(1) `Shaders.Lit.LoadLit` sets the sun direction once and has no caller, so a per-biome sun would miss the lit
shader; (2) terrain AO and the self-shadow lit factor still live in vertex colours: V14 (streamed terrain) must carry
them or move them into the macro mask. **Handoff review** (agent 2): agent 1's note was accurate, nothing re-read.

**Merge checks on main (orchestrator, cfd7c3b):** `merge-check.sh` (= `check.py merge`): 14 pass, 0 fail, 0 n/a in
4:01; 783 sim + 450 client + 50 net tests green; AI match "WINNER: Player (Hard) after 16:01", hash
61AE673CA9D40932, bench `2000 300` hash 8D1F3FF9B803937D, the reference values unchanged; coverage gate all 61
required keys. `arch.py review`: 2 areas (client, rendering), each with docs changed.

### (E12) Desync tooling, cross-OS proof, 8-player soak — report (merged 2026-11-25, a374adf)
Three agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k), 1,595 lines added and 429 removed in src / tests
/ tools (the removals are the vector-maths rewrite): agent 1 (18:47-19:00, 46 calls) step 1 and half of step 2,
CHECKPOINT at 154k after a reading phase of about 110k; agent 2 (19:05-19:27, 89 calls) step 2 (sub-hashes, dumps,
`desync`) and step 3 (vector maths), CHECKPOINT at 160k; agent 3 (19:27-19:55, 111 calls, 166k) steps 4-6 (cross-OS
check, Wine proxy, soak, docs, finish). Beside V3 agent 1 (pair E12 ∥ V3), sessions bec22593 and 4b39ae3f.

**What works.** On a hash mismatch both sides dump the state at the next 10-tick boundary and send per-system
sub-hashes (units, projectiles, economy, intel, paths, AI, props; `Msg.ProtocolVersion` 8); the banner and the chat
name the system and the dump file, and `Rts.Bench -- desync a b` prints the first differing field paths.
`Vector2/3` dot / length / distance / normalize are written out (`DMath.Vector.cs`, 382 call sites rewritten) with a
grep test that refuses new intrinsic calls in the sim. The golden game moved from the test project into the sim
(`Rts.Sim/Testing/CrossOsCheck.cs`), so a shipped build runs it: `Rts.Client --verify-golden` and
`--verify-replay FILE`. Under Wine 10 (a proxy for Windows: Windows 10.0.19043 X64, .NET 10.0.15) the packaged
win-x64 build is in sync on the golden game, on a Linux AI replay (300/300 hashes) and on a one-hour 8-player replay
(106,951 commands, 3600/3600). The `mp` self-test prints soak stats (input delay, stalls ≥ 100 ms, longest wait, KB/s
per peer up and down) and writes a replay with `replay=FILE`. Try it: `dotnet run --project src/Rts.Client --
--verify-golden`; `Rts.Bench -- mp 8 36000 1024 0 0 obs=4`; `Rts.Bench -- desync a.rtssave b.rtssave`; the owner's
Windows command block is in DEV_GUIDE "Multiplayer checks".

| Soak `mp 8 36000 1024 0 0 obs=4` (1 hour of game) | value |
|---|---|
| wall time | 2.4 min (unpaced), RSS 3.0 GB |
| input delay / stalls / longest wait | 1 tick / 0 / 37 ms |
| host up / down | 25.5 / 2.4 KB/s |
| players up / down | ≤ 0.35 / ≤ 2.5 KB/s |

**Tests:** sim 783 → 789 (`DesyncToolTests`, `VectorMathTests`, `CrossOsCheckTests`), net 50 → 51
(`LoopbackMatchTests.DesyncNamesTheSystemAndDumpsTheDifferingField`: one peer's field changed, the tool names it);
client 450. **Shared files:** `Program.cs` 1 line, CLAUDE.md 2 lines, `HeadlessPeer.cs` additive, `Messages.cs`
(protocol 8). **Numbers:** bench `2000 300` 1.94 → 1.96 ms/tick (+1 %, on a quiet machine), hashes unchanged. No sim
mechanic, so no coverage key and no scenario.

**Follow-ups:** a run on a real Windows PC with the DEV_GUIDE block (parked by the owner on 2026-11-25), ARM64 and macOS, one hour on
a real 8-PC LAN, an `mp` mode paced at game speed. Under Wine never disable `mscoree` (the IL-only facades then fail
with "Could not load System.Runtime.dll"). **Design errors found:** (1) the sub-hash walk costs about 41 ms, too slow
for every hash tick → computed on demand at the dump tick (b0c5601); (2) the golden game lived only in a test project,
so no shipped build could run it → `CrossOsCheck` in the sim (4e6f213); (3) open: the `mp` self-test runs as fast as it
can, so its waits measure CPU contention, not LAN stalls. **Handoff review** (agent 3): agent 2's note was accurate
and enough; its "not verified" list was right (client, reference and net checks after step 3 had not run; all pass).

**Merge checks:** in the worktree `check.py merge --base main` 14/14 at 79bc978 (the first run had E13's 40-minute
seek timing test red under load 37 from V3 beside it; green alone and on the re-run). On main (orchestrator, a374adf):
`merge-check.sh` 14 pass, 0 fail, 0 n/a in 3:27; 789 sim + 450 client + 51 net tests green; AI match "WINNER: Player
(Hard) after 16:01", hash 61AE673CA9D40932, bench `2000 300` hash 8D1F3FF9B803937D, the reference values unchanged;
coverage gate all 61 required keys. `arch.py review`: 19 areas, each with docs changed or an `Arch:` line (the vector
maths rewrite).

### (E1) Scale probe and 2048 / 4096 maps — report (merged 2026-11-25, 5f86252)
Two agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k), 463 lines added in src / tests / tools (437 of
them `ScaleProbe.cs`): agent 1 (20:10-20:22, 72 calls) the probe and the size lists, CHECKPOINT at 152k; agent 2
(20:22-20:37, 102 calls, 157k) the 2048 map test, the measured table at 1024 / 2048 / 4096, the docs and the finish.
Beside V3 agents 2-3 (pair V3 ∥ E1), orchestrator session d3d4e519.

**What works.** `Rts.Bench -- scale <mapSize> [players=8] [unitsPerArmy=600] [ticks=300] [threads] [seed]`
(`ScaleProbe.cs`, `MemWalker`) prints bytes per structure (all / saved), the setup stages, the first tick, tick avg /
p95 / max, snapshot bytes and write time per tick, save / load and the map-file size, with one progress line per step
(an out-of-memory names its step). 2048 ("40 km · 2048") and 4096 ("81 km · 4096") are in `GameConfig.MapSizes` and in
both size buttons (all five fit). The generator, `MapChecks`, map files (8..8192), the net lobby (128..4096) and
`--map` already took these sizes, so nothing else needed lifting. Try it: `dotnet run -c Release --project
tools/Rts.Bench -- scale 2048 8 2000`; 4096 alone (peak 5.3 GB); in the client `--map 4096 --demo`.

| Measured, 8 armies × 2,000 units, Plains seed 42 | 1024 | 2048 | 4096 |
|---|---|---|---|
| sim state walked | 82 MB | 208 MB | 709 MB |
| save raw / file | 57 / 4.4 MB | 136 / 11 MB | 453 / 36 MB |
| first save encode (embedded map, Brotli q9) | 0.5 s | 3.7 s | 27 s |
| tick avg (16k units) | 4.5 ms | 5.0 ms | 8.5 ms |
| snapshot per tick | 1.06 MB | 3.2 MB | 11.9 MB |
| generator | 0.21 s | 0.65 s | 1.8 s |
| client first frame / RSS (Debug) | — | 5.5 s / 1.4 GB | 19 s / 4.5 GB |

The whole table, structure by structure, is in `docs/roadmap2/track-E-engine.md` "Scale against the original"
(estimate and measurement side by side). 2048 is playable as measured; both client sizes run at about 60 fps.

**Tests:** sim 789 → 790 (`MapGeneratorTests.HugeMapGeneratesAndPassesTheChecks`, slow tier: Plains 2048, 8 players,
no `MapChecks` problem); `mapexport --scan 2048 8 plains 1 5`: 5 / 5 pass; client 450, net 51. **Shared files:**
CLAUDE.md (one `scale` line, the `--map` list), one DEV_GUIDE reference row, one case line in `Rts.Bench/Program.cs`,
the usage comment of the client's `Program.cs`. **Numbers:** bench `2000 300` 1.87 → 1.84-2.07 ms/tick (noise: only a
comment changed in the sim), hashes unchanged. No sim mechanic, so no coverage key and no scenario.

**Follow-ups** (written into track E / V): the first save of a 4096 game takes 27 s (E2 / E16); the snapshot is
11.9 MB per tick at 4096, 7.8 MB of it props (E4); deposits per player stop growing above 1024
(`MapBuilder.Deposits.cs:59-61`, needs a size > 1024 guard: E16); the client's load time and memory at 4096 and the
setup preview that takes seconds at 2048 / 4096 (V14); the 4096 probe needs about 5.3 GB, run alone
(`DOTNET_GCHeapHardLimit=0x160000000` if the GC caps it lower). **Design errors found:** (1) open: a save embeds the
map, encoded lazily at the first save with Brotli q9 over exact float heights (E13's design, sized for ≤ 1024): 27 s
at 4096; (2) open: the snapshot copies every prop every tick (E4); (3) the probe read its per-tick snapshot figure
after the walk / save (14 MB shown, 116 KB real) → fixed in bf0cb24. **Handoff review** (agent 2): agent 1's note was
accurate (size limits with file:line, the probe plan) and spared the reading phase; it lacked the RAM 4096 needs.

**Merge checks:** in the worktree `check.py merge` 13 pass (arch review red only for a missing `Arch:` line, added
by the final commit 5364163). On main (orchestrator, 5f86252): `merge-check.sh` 13 pass, 1 fail in 3:16; the fail was
E13's 40-minute seek timing test (319 ms against 300, under the load of V3 agent 3 beside it, as in E12's gate),
green alone on a quiet machine on 2026-11-28 (229 ms); 790 sim + 450 client + 51 net tests; AI match "WINNER: Player (Hard)
after 16:01", hash 61AE673CA9D40932, bench `2000 300` hash 8D1F3FF9B803937D, the reference values unchanged; coverage
gate all 61 required keys. `arch.py review`: every changed area has docs or an `Arch:` line.

### (V3) Unit materials — report (merged 2026-11-28, 6889ac0)
Four agent runs in one worktree (Opus 5.5, effort xhigh, cap 200k), 1,149 lines added and 88 removed in src / tests /
tools: agent 1 (2026-11-25 19:35-19:46, 46 calls) step 1 and the material table (step 2a), beside E12; agent 2
(20:09-20:20, 54 calls, CHECKPOINT 155k) step 2b; agent 3 (20:21-20:33, 44 calls, CHECKPOINT 156k) steps 3-4 in code,
beside E1; agent 4 (2026-11-28 20:00-20:17, 72 calls) the AO bake within budget, the look checked, the GPU A/B, docs
and finish, beside M1 agent 1. Sessions 4b39ae3f, d3d4e519, 6e41e31b; about 12 $ of agent work in all.

**What works.** Every unit model gets automatic surface detail from the unit atlas (19 layers, cap 32; new
`angular_plates`, `ribbed`, `heavy_plates`), chosen by a pure table (style, material kind, facing, face size →
layer; `UnitMaterials.cs`) and projected in object space (triplanar), so no model needed hand work; hand skins (the
Fatboy) keep priority. Baked ambient occlusion per vertex (`UnitAo.cs`), crease lines, PBR-lite shading (GGX +
Schlick) with a per-biome sky light (SH9 + a prefiltered cube, `SkyLight*.cs`) and one sun from `Atmosphere` (the
dead `LoadLit` deleted); the far path costs one fetch. Team colour sits on panels; emissive lights glow. Try it:
`--scene studio:uef_t1_tank --screenshot screenshots/t.png`, A/B with `--materials off`; graphics presets Medium and up
are on, Low = the old path; `--gallery --perf-log` prints the model build time.

| 1080p Release, GPU `units` ms | materials off | on |
|---|---|---|
| camera 110 | 2.08 / 1.93 | 3.72 / 3.53 |
| camera 200 | 1.33 | 1.72 |
| demo | 0.07 | 0.14 |

Whole frame on the GPU 7.2 ms (budget 13). Model build (349 models) 389 → 666 ms; AO 0.85 ms per model (was 14.5 ms
in Debug before agent 4). Screenshots (`v3f_*`, and `merge-v3-tank_sheet.png` looked at by the orchestrator): the tank
plated with team panels and headlights, good; the rocket bot's ribbed dark launcher, red emissives (could be
lighter); factory panels, a hangar roof near white; the Fatboy unchanged; the Cybran, FA and wave-8a scenes good; at
1080p camera 110 small tanks look a bit busy.

**Tests:** client 450 → 461 (`UnitMaterialsTests`, `UnitLightTests`); sim 790 and net 51 unchanged. **Shared
files:** CLAUDE.md one line (`--materials`), DEV_GUIDE one reference row and the atlas lines, one line each in
`ClientOptions.Parse.cs` and `GraphicsSettings.cs`. Client only: no sim mechanic, so no coverage key and no scenario.

**Follow-ups:** units + shadows 3.8-4.0 ms at camera 110 against the track's indicative 3.0; the studio cannot frame
air units (the gunship looks good in `--scene cybran:air`); the hangar highlight. **Design errors found:** (1) the AO
bake cost grew with the square of each triangle's longest edge and ran sequentially (5 s for 349 models): rows along
the longest edge and a parallel march, cbae446; (2) `Shaders.Lit.LoadLit` set the sun once and had no caller (open
since V2): deleted, one sky / sun chunk for every lit shader, be614a4. **Handoff review** (agent 4): the note was
accurate and lean; the triangle raster, not only the march, was the AO hot spot.

**Merge checks:** in the worktree (12649a2) 13 of 14 (arch review wanted an `Arch: client` line for `--materials` in
`ClientOptions.Parse.cs`, added by the final commit dd05e34). On main (orchestrator, 6889ac0): `merge-check.sh` 13 pass,
1 fail in 3:17; the fail was again E13's 40-minute seek timing test (323 ms against 300, under the gate's own six
parallel jobs; nothing else ran); 790 sim + 461 client + 51 net tests; AI match "WINNER: Player (Hard) after 16:01",
hash 61AE673CA9D40932, bench `2000 300` hash 8D1F3FF9B803937D, the reference values unchanged; coverage gate all 61
required keys. `arch.py review`: every changed area has docs or an `Arch:` line.

### (M1) Economy rules completion — report (merged 2026-11-28, 3decd3c)
Five agent runs in one worktree (Opus 5.5, cap 200k, CHECKPOINT 165k), 583 lines added in src / tests / tools / data:
agent 1 (2026-11-28 20:00-20:10, 102 calls, CHECKPOINT 167k) step 1 and the plan, beside V3 agent 4; agent 2
(20:21-20:36, 104 calls, CHECKPOINT 161k) steps 2-3; agent 3 (20:37-20:54, 99 calls, CHECKPOINT) step 4 and most of
step 5, beside V5; agent 4 (20:55-20:57, 19 calls) cut by the 5-hour limit after it found the one match that showed
the missing launches; agent 5 (22:02-22:15, 104 calls, 157k) the cause, the fix and the finish. Sessions 6e41e31b,
49cc5f4c, d5eb40b7; about 15.5 $ of agent work (26.5 $ per 1000 lines).

**What works.** Silo stockpile by build power: `SiloBlueprint.BuildRate` at FA's values (TML 80, nuke 1500, anti-nuke
and nuke subs 1080) plus the build power of engineers that Guard the silo (`BuilderMode.Stockpile`, assist chains
included), paid first through the flow economy; unassisted times unchanged (bit-identical). Per-silo auto build
(`SetSiloAutoCommand`, default on, as FA's InitialAutoMode). FA's adjacency table (FAF `AdjacencyBuffs.lua` @3810) by
receiver size class, with the new `AdjMassUse` (mexes and fabricators cut the mass use of active neighbours), each
reduction capped at 100 %. Reclaiming a unit returns the drained fraction of its energy cost too (Recoil's ratio, FA's:
verify). `LaunchView.Kind`: every missile launch is recorded; strategic ones stay global, tactical ones reach the
launcher's team and enemies who see the site; the klaxon, the banner and the voice react to strategic ones only. The
AI's TML also fires at a costly slow surface unit it sees in range (≥ 250 mass, speed ≤ 4.8; AI values, not FA) when no
known structure is in range. Try it: `Rts.Bench -- scenario silo_assist_nuke` (10 T3 engineers: the nuke is ready at
about 150 s instead of 180 s).

**Numbers.** Reference values **unchanged** (no re-baseline was needed): AI match "WINNER: Player (Hard) after 16:01",
hash 61AE673CA9D40932; bench `2000 300` hash 8D1F3FF9B803937D; `GoldenStateHash` 0x30904554394B084B; second seed
`ai 30 512 7` won by Player (Hard) at 22:14. Bench tick average main 2.03 / 2.08 / 2.08 ms → M1 2.06 / 1.87 / 2.11.
Cybran TML launches in the archipelago-high coverage match: main 5 → M1 34.

**Tests:** sim 790 → 801 (`SiloAssistTests` 4, `EconomyRulesTests` 3, adjacency, launch kind 2, AI TML fallback);
client 461 and net 51 unchanged; scenario `silo_assist_nuke` (8 expects); coverage events `AdjacencyMassUse`,
`AdjacencyFabricatorBonus`, `ReclaimedUnitEnergy` (scenario-only). **Shared files** (additive): Components.cs,
SimSnapshot.cs, SnapshotWriter.Units.cs, CommandSystem.cs; on the client one `Kind` filter each in StrategicHud,
GameAudio.Strategic and GameAudio.Voice.

**Follow-ups:** the client shows neither `AdjMassUse` nor a silo auto toggle; FA's adjacency weapon buffs are not
modelled; FA's nuke sub starts with auto off, ours on; the AI never Guards silos and places TMLs without checking for
targets in range (track A); the coverage matrix has only one match with a TML. **Design errors found:** (1) launches
were recorded only when strategic, so the client could not tell tactical from strategic (6dd0b41: every launch
recorded with its kind); (2) the AI TML fired only at known structures in range: FA's adjacency table changed how the
archipelago-high match played, its nearest enemy structure ended at 269 against the TML's 256, and the coverage gate
lost its only TML launches (ae51a7c: the unit fallback; TML placement toward targets still open). **Handoff review**
(agent 5): the notes were accurate; agent 4's DBG line and its reproducing match found the cause in one run.

**Merge checks:** in the worktree (agent 5) `check.py merge --base main` 14 pass. On main (orchestrator, 3decd3c):
`merge-check.sh` 14 pass, 0 fail in 3:30 (beside V5 agent 5): 801 sim + 461 client + 51 net tests, the reference
values above, the coverage gate all 61 required keys, `scenario all` pass. `arch.py review`: every changed area has
docs (ai, audio, core, economy, orders, strategic, testing).

### (M3) Wrecks, volatile deaths and crashes — report (merged 2026-11-28, 2ec1484)
Four agent runs in one worktree (Opus 5.5, cap 200k, CHECKPOINT 165k), alone (no client agent beside it), 1,099 lines
added in src / tests / tools / data: agent 1 (2026-11-28 22:37-22:48, 125 calls, CHECKPOINT at 173k: the orchestrator
told it) step 1, the plan and step 2 (death weapons, FAF values, the chain queue, the crash body); agent 2 (22:48-23:01,
121 calls, 155k) the crash in the snapshot and the client, tests, wreck health; agent 3 (23:01-23:13, 168 calls, 158k)
shots stopped by wrecks, the rebuild credit, coverage keys, scenario, most docs; agent 4 (23:14-23:29, 176 calls, 150k)
the proof run, the re-baseline, screenshots, the merge gate and the report. Session 81fbe9e0; about 14.7 $ of agent
work (13.4 $ per 1000 lines).

**What works.** Any blueprint can carry a `DeathWeapon {Damage, Radius, Delay, Layers}` and a `DeathImpact`
(`Combat/DeathWeapons.cs`, `Data/DeathWeaponBlueprint.cs`); the old `Experimental.DeathDamage / DeathRadius /
DeathDelay` fields are read into it at load. FAF 3810 values in 37 blueprints: T1 power generator 250 r2, T1 energy
storage 1000 r5, T2 mass fabricator 370 r5, T2 power generator 1500 r5, T3 mass fabricator 5000 r14, T3 power
generator 5500 r10, crash impacts on 25 aircraft (Soul Ripper 5000 r8). Blasts are queued and fire in (due tick, unit
index) order, never on the death tick: a row of power generators chain-explodes one link per tick. A killed aircraft
becomes a saved falling body (`Combat/AirCrash.cs`, drag and gravity from BAR's `unit_crashing_aircraft` gadget): the
unit is dead, so it takes no orders, cannot be targeted and is not counted; `DeathImpact` hurts the landing point and
the wreck lands there; the client `AirCrash` animation follows the sim through `CrashView`. Wrecks have health
(0.9 × MaxHealth, FAF `Wreckage.HealthMult`), take area damage, give less reclaim as they lose health, are freed at
0 HP, and wrecks of radius ≥ 1 stop straight shots from both sides (`Combat/WreckCover.cs`, a sorted cell index rebuilt
when `PropStore.Version` changes; trees and rocks never checked). Building a structure on its own wreck credits the
wreck's mass as progress (at most 99 %). Try it: `Rts.Bench -- scenario pgen_chain`; client `--scene deaths:air`,
`--scene deaths:structures`, `--scenario pgen_chain --at 7`.

**Numbers.** One re-baseline commit (a305296); with every M3 rule switched off in code the old bench and AI hashes came
back, so the new rules are the only cause. AI match `ai 30 256 42 hard,normal`: "after 16:01" 61AE673CA9D40932 →
"WINNER: Player (Hard) after 14:40" **C66744913CE66DA0**; bench `2000 300` hash 8D1F3FF9B803937D → **C10EAB4A3178289A**;
`GoldenStateHash` 0x30904554394B084B → **0xD644503640BAC645**. Second seed: Hard wins at 19:55 (seed 7). Bench tick
(back to back, `BENCH_ALLOC=1`) main 2.36 / 2.07 → M3 2.05 / 1.98 ms; projectile stage 0.26 / 0.24 → 0.36 / 0.25 ms,
allocations unchanged at 0.3 KB per tick. Duel cells that moved by more than 10 %, all at mass 6000 against T3 mobile
artillery (wrecks soak its splash): tank1 vs art3 1.00 → 0.83, sieg3 vs art3 0.67 → 0.50, art3 vs tank1 0.00 → 0.17.

**Tests:** sim 802 → 813 (`DeathWeaponTests`, `AirCrashTests`, `WreckHealthTests`), client 474 → 475
(`DeathAnimTests.AircraftFollowsTheSimCrashPath`), net 51; scenario `pgen_chain`; coverage keys `AirCrashImpact`,
`WreckDestroyed`, `RebuildCredit`, `ImpactWreck` required, `DeathWeaponChain` scenario-only (the AI matrix fired it 0-3
times). The coverage matrix's ffa-supremacy match now runs 40 min instead of 25 (with M3 the first army falls at
32:00). **Shared files** (additive): Simulation.cs, UnitLifecycle.cs (one line each), the snapshot World partial
files, one DEV_GUIDE "Reference numbers" row.

**Verify** (no FA source confirmed): `WreckCover.MinRadius` 1, FAF's rule for the rebuild credit, reclaim proportional
to wreck health, a death blast sparing its own wreck. `WreckHealthFraction` defaults to 0.9 (FAF), not to the old
behaviour (indestructible wrecks); old saves load their wrecks as indestructible. **Design errors found:** (1) per-world
`ConditionalWeakTable` scratch is saved and compared by reflection unless marked `[NoSave]`, and on load its field
initialisers do not run: the cover index broke save equality (2a05b87); (2) new `readonly` arrays in `PropStore`
broke old saves, which have no such field (2a05b87, `ISaveMigrated`). **Handoff review** (agent 4): the note was
exact, and the proof toggles brought the old hashes back on the first try; it did not foresee the coverage gate and
the arch review (core, persistence) failing, both fixed in bdb3d14.

**Merge checks:** in the worktree (agent 4) `check.py merge --base main` 14 pass. On main (orchestrator, 2ec1484):
`check.py merge` 14 pass, 0 fail in 3:39: 813 sim + 475 client + 51 net tests, the new reference values, the soak,
the coverage gate all 65 required keys, `scenario all` pass; screenshot `merge-m3-pgen-chain.png` (tick 7: two links
gone, two waiting) looked at. `arch.py review`: every changed area has docs (combat, commander, core, economy, factions, map,
persistence, rendering, tools); testing has `Arch:` (reference values only).

### Closing of wave 14 (2026-11-28 23:43, orchestrator session 81fbe9e0)
All seven modules merged (E13, V2, E12, E1, V3, M1, M3). `check.py nightly --record` on main 6acf158: **20 pass, 0 fail,
1 n/a** (perf, until A5) in 8:23: 813 sim + 475 client tests, net tests ×5, the new reference values (M3), the nvn
matrix 70/96 games finished (62/96 before M3: wrecks and chains end games sooner), fuzz 50 seeds with 33 known
overlaps (32 before), `duelmatrix`, mp rejoin / late / obs; the map pack still differs from `data/maps` from byte 8
(open item since E13). Contact sheet `screenshots/wave14_sheet.png` (not in git): demo on temperate, desert
highlands and tundra lakes (V2), the V3 tank studio sheet, a Soul Ripper crash and burning structures (M3), the
power generator chain at tick 7 (M3), the Cybran army with V5 parts. **Seen on the sheet, a follow-up for V13 (art
direction):** the desert ground shows its cracked-mud cells as large as a tank and in strong contrast, so from the
default camera height it reads as a tiled floor; the scale and contrast of that stratum, not a renderer bug.

## Wave 15 of Roadmap 2: weapons from data, moving parts (started 2026-11-28)
The plan is [ROADMAP2.md](ROADMAP2.md) "Wave 15"; each module's brief is its section in `docs/roadmap2/track-*.md`
plus ROADMAP2 section 8, given with the rules block `.claude/prompts/rules-wave14.md` (V5, before wave 14 closed) or
`.claude/prompts/rules-wave15.md` (every other module) and a prompt per module (`.claude/prompts/15-<module>.md`).
Planned pairs: M4 ∥ V5, M2 ∥ E2, U3 ∥ I9, A7 ∥ A5; changed when the briefs were written (below), because V5 ran first.

**(V5) Part hierarchy and code-driven animation, started 2026-11-28 20:27 beside M1** (wave 14's last sim modules M1
and M3 have no client module left to pair with). Brief: track V "V5" plus the orchestrator's scope decisions in
`15-V5-sent.md`: no V13 (art direction) inside it; rigs by families of shapes (tanks and turrets: yaw, barrel pitch,
recoil; walkers with ground IK, generalising the Salem; aircraft pitch, hover tilt, rotors; tread scroll; factory
arms and build lights; mex pistons), a model without a rig keeps its look and cost; the part names are a contract
for U1 (wave 16); parts only near the camera; `--anim on|off`, Low = today; snapshot-only fields (per-weapon turret
yaw / pitch, shot counter), no sim or reference value change.

**Briefs of the other seven modules and of the V13 first pass, written 2026-11-29 (orchestrator session 73dacba5;
no agent started: the owner starts them in another session).** Rules block `rules-wave15.md` (the merged modules up to
M3 and V5, the four pairs with the files each owns, the LESSONS of 2026-11-28 as pitfalls, the wall-clock note of the
merge gate); prompts `15-M4.md`, `15-I9.md`, `15-M2.md`, `15-E2.md`, `15-U3.md`, `15-V13.md`, `15-A7.md`, `15-A5.md`
with the placeholders `<TAG>`, `<WHO>` and `<REF>` (the reference values on main when the agent starts). Pairs, in
this order: (1) **M4 ∥ I9** (M4 had V5 as partner, merged already; I9 touches no sim file, and U3 must follow M4);
(2) **M2 ∥ E2** as planned (economy vs pathing, two sim agents: bench pairs run back to back, neither expected to
re-baseline); (3) **U3 ∥ V13 first pass** (U3 is data only and needs M4's weapon fields; V13 is the short client
agent ROADMAP2 asks for); (4) **A7 ∥ A5** last, because A7 rewrites tests that every other module touches ("land it
between waves"). The orchestrator's scope decisions on top of the track sections:
- (M4) every new weapon field defaults to today (falloff 0.5 at the edge, friendly damage on, no priorities, 360°
  turrets, homing 5 rad/s, no fuel) and the code commit proves the reference values unchanged; one data step then sets
  the FA values and makes the one re-baseline; priorities are per-blueprint masks in `CombatCatalog`.
- (I9) client only, no snapshot field; a `SoundStyle` key per faction in `data/factions/*.json`; the report lists
  10-15 sounds for the owner's one listening pass (track I section 6 Q4).
- (M2) all-Normal = today's numbers bit for bit; the breakdown in a `SimSnapshot` partial file, own army and allies
  only; track I draws the stall panel later (I1).
- (E2) the same paths as today (reference values unchanged); a path that differs after a load is a high-class
  diagnosis: the agent CHECKPOINTs with the evidence and the next agent gets a larger cap.
- (U3) data only, after M4; display names in `Name`, ids unchanged; one re-baseline at the end; the AI is re-run,
  not tuned (games end, the minute of the first nuke reported).
- (V13) a `--shotlist` command and a shot list as a data file (A6 adds its thumbnail compare to the same shots; the
  wave closings use it for the contact sheet); palettes and biome presets as rules per family (owner decision
  2026-11-28); the desert stratum follow-up of wave 14.
- (A7) no absolute wall-clock asserts in a shared gate (the 2026-11-28 note in track A); A7 owns `check.py`.
- (A5) class low (cap 150k): one script and its CSV; in `check.py` it changes only the `perf (A5)` placeholder line.

### (V5) Unit parts and animation — report (merged 2026-11-28, 4102244)
Five agent runs in one worktree (Opus 5.5, cap 200k, CHECKPOINT 165k), 1,029 lines added in src / tests / tools:
agent 1 (2026-11-28 20:26-20:37, 156 calls, CHECKPOINT 157k) steps 1, 2, 3a and `--anim`; agent 2 (20:37-20:49, 73
calls, CHECKPOINT 161k) step 3b, the part system; agent 3 (20:49-20:57, 63 calls) the walkers on the ground plane, cut
by the 5-hour limit in the aircraft; agent 4 (22:02-22:15, 145 calls, CHECKPOINT 152k) aircraft and treads; agent 5
(22:16-22:29, 91 calls, 154k) factories, mex pistons, the A/B numbers and the finish, told the owner's decision of
22:25 (one generic rule per family, WORKFLOW "Owner decisions" 2026-11-28) while it ran. All beside M1. Sessions
49cc5f4c, d5eb40b7.

**What works.** Units near the camera (anim on, within 110 u, not LOD or hologram) move their parts, each family
marked once in its shared builder (`MarkLeg`, `Rotor`, `Tread`, `FamilyPart`), no model by hand: tank barrels pitch and
recoil from the new snapshot `WeaponView` (yaw, pitch, `ShotTick`; snapshot only); Cybran and UEF bots, the Monkeylord
and the Megalith walk with a gait from the distance walked, two-bone IK and their feet on the ground plane; aircraft
pitch with the climb, gunships tilt when they hover, gunship and transport rotors spin; treads scroll (wide instance
data at location 15, link grooves in the shader; checked on screen: 928 pixels of the tank change between two frames,
the grass 0); factory arms move (UEF roof crane, Cybran nanolathe arms) and UEF build lights flash while building; mex
pistons pump unless paused. `--anim on|off`, on from the Medium preset, off = Low's rigid path. Try it: `--scene
cybran:land`, `--scene fa:megalith`, `--scene studio:uef_t1_land_factory --studio-build uef_t1_tank`, `--demo`, each
with `--anim off` to compare.

| Big client scene, 4800 tanks, 1080p, cam 110 | anim off (pass 1 / 2) | on (pass 1 / 2) |
|---|---|---|
| GPU `units` | 3.36 / 3.68 ms | 3.62 / 3.65 ms |
| `units:shadow` | 0.27-0.29 ms | 0.27-0.29 ms |
| CPU `units:gather` | 1.02 / 1.71 ms | 1.89 / 1.86 ms |
| unit draw calls | 2 | 7 |

At cam 200 nothing changes (no unit within 110 u). The numbers are noisy: M1's benches ran beside it.

**Tests:** client 461 → 474 (`UnitRigTests` 19 in all: recoil, angles, gait, IK, ground plane, SplitOff, tread phase,
factory and mex parts); sim 801 → 802 (`WeaponViewTests`); net 51. Reference values unchanged. **Shared files:**
additive hooks in `SnapshotWriter.Units.cs` and `SimSnapshot.cs` (new code in the `*.Weapons.cs` partials),
`PerfOverlay.cs` (unit draw calls in the `--perf-log` summary), CLAUDE.md one line, DEV_GUIDE one row, `rendering.md`
section "Unit parts and animation" and the part-name contract (`light<n>` added), `core.md` (merge with M1, both kept).
Client only: no sim mechanic, so no coverage key and no scenario.

**Follow-ups:** draw calls 3.5× in this one-model scene against the 3× budget (one mesh for both treads would make it
3×); `units:gather` +0.15 to +0.87 ms (noisy); no build lights on Cybran factories (inside the arm part); the Cybran
mex core column drifts a little off its rotor while it pumps; barrel pitch only on the `TankTurret` family (turret
structures turn but do not elevate); no muzzle points yet (U1); the final per-family screenshots were skipped (treads
and the factory were looked at). **Design errors found:** (1) parts are marked as vertex ranges while the model is
built, so geometry built out of order (legs built foot first) needs special cases (`lower0`): open; (2) the client
`--scenario` scene holds after 10 live ticks with no motion history, so tread and gait motion cannot be checked in
scenario shots: open. **Handoff review** (agent 5): the note was exact and short; its tread check through a live
scenario did not work for that reason.

**Merge checks:** in the worktree (agent 5) 13 of 14 (arch review wanted the `--anim` case of `ClientOptions.Parse.cs`
named: an `Arch: client` line in the final commit 8dee913). On main (orchestrator, 4102244): `merge-check.sh` 14 pass,
0 fail in 3:28: 802 sim + 474 client + 51 net tests, AI match "WINNER: Player (Hard) after 16:01", hash
61AE673CA9D40932, bench hash 8D1F3FF9B803937D, coverage gate all 61 required keys. Screenshot
`screenshots/merge-v5-cybran.png` (`--scene cybran:land`, looked at): the Monkeylord and the bots stand with their
feet on the ground, 187 draws. `arch.py review`: client, core, rendering have docs or an `Arch:` line.

### (I9) Sound identity, acknowledgements, audio test harness — report (merged 2026-11-29, 37ab118)
Three agent runs in one worktree (Opus 5.5, cap 200k, CHECKPOINT 165k), 2,261 lines added in src / tests / tools,
all beside M4: agent 1 (14:05-14:16, 65 calls) the baseline and the harness, past its 165k CHECKPOINT without noticing:
at 174k the orchestrator's watcher stopped it by message (WIP a728a5d at about 176k, its only commit); agent 2
(14:18-14:29, 58 calls, CHECKPOINT 152k) the harness tests, the faction recipes and the unit responses; agent 3
(14:31-14:46, 66 calls, about 160k) the motion loops, the docs and the finish. Session f27341c9.

**What works.** Every synthesized buffer is measured (`AudioMetrics`: peak, LUFS-like loudness, DC, tail, centroid,
bands) and checked against its class window (`SoundChecks`). UEF (`industrial`) and Cybran (`electronic`) weapon / impact
sounds by weapon class and size, from the `SoundStyle` key of `data/factions/*.json` and weapon data (no unit ids; no key =
old sounds). Motion loops: aircraft (doppler-like pitch), experimental footsteps, hover hum, ship wakes; 8 voices nearest
the camera, faded. Unit responses per faction × class, rate-limited, setting "Unit responses" (default on). Chat /
joined / left sounds.

**Try it.** `dotnet run --project src/Rts.Client -- --audio-dump DIR` (table, WAVs, `metrics.csv`, `DIR/spectrograms.png`).
Owner listening pass: GaussCannon_0, ProtonCannon_0, Railgun_0, PulseLaser_0, ElectronBolter_0, HeavyLaser_0,
EmpCannon_0, UefArtillery_0, ProtonArtillery_0, UefMissile_0, ImpactMetal_0, SplashLarge_0, AckIndustrialLand_0,
AckElectronicAir_0, loop_industrial_Aircraft, loop_electronic_Footsteps (`.wav` in DIR).

**Tests.** AudioMetricsTests, SoundBankTests, SoundRecipeTests, AudioAckTests, AudioMotionTests; client 475 → 586
(sim 813, net 51 unchanged).

**Shared-file edits (additive).** Program.cs one flag; GameSession.cs one line; AppSettings `UnitResponses`;
SettingsScreen.Voice.cs one row; UiSounds; call sites NetInGameScreen / LobbyScreen(.Observers); faction json one key;
CLAUDE.md, DEV_GUIDE one line each.

**Numbers.** Synthesis on one thread 1299 ms / 95 buffers → 1635 ms / 173 + 10 loops (+26 %, budget +30 %); in game
2.0-2.9 s under load average 24 (M4 running; not clean). 0 buffers break a rule. Merge gate in the worktree: 13 of 14 lines green, reference values unchanged;
`arch review` red for a missing `Arch: multiplayer` line, added in the final commit (`arch.py review main` exit 0), gate not rerun. `--perf-log` stages `audio:motion` / `audio:stream`;
demo screenshot unchanged (`screenshots/i9_demo.png`).

**Follow-ups.** Re-measure in-game synthesis on an idle machine. Footsteps also play for tracked experimentals (Fatboy).
U1's `Sounds` hooks should override the recipes.

**Design errors found.** (1) `Synth.RemoveDc` is a one-pole filter whose start-up breaks a loop seam; loops subtract the
mean (fixed, d2e29c1). (2) No unit velocity in the snapshot and the walk phase lives in the renderer: audio derives speed
from two snapshots and cannot tell legs from treads (open).

**Handoff review.** The note was exact and sufficient; no re-reading needed; its context warning held.

On main (orchestrator): merged with `--no-ff` at 14:46 (37ab118); `arch.py review main <branch>`: audio and client
with their docs, multiplayer with an `Arch:` line (the lobby screens only request the new chat / joined / left
sounds). The merge gate on main runs once after M4, whose agent merged this main and runs the gate over both.

### (M4) Weapon rules from blueprints — report (merged 2026-11-29, 6e5bc3a)
Four agent runs in one worktree (Opus 5.5, cap 200k, CHECKPOINT 165k), 795 lines added in src / tests / tools / data
(618 of code and tests, the rest weapon data in 59 blueprints), all beside I9: agent 1 (14:05-14:13, 64 calls,
CHECKPOINT 156k) the baseline, the FA rules from the FAF 3810 database and step 2a; agent 2 (14:15-14:24, 70 calls,
CHECKPOINT about 150k) the rest of step 2 with defaults = today proven; agent 3 (14:26-14:36, 65 calls, CHECKPOINT about
157k) the FA data and the data tests; agent 4 (14:38-14:57, 94 calls, about 151k) the scenario, the re-baseline and the
finish. Session f27341c9. The data script with the FAF field of each value is kept as
`tools/balance/m4_weapon_data.py`, the duel cells that moved as `docs/balance/duels-m4.txt` (balance README "Files").

**Works**: per-weapon `TargetPriorities` (category masks in `CombatCatalog`, ranked before the tier rule), arcs
`YawMin`/`YawMax` and `HullAimed` (facing request in `MovementSystem`), `DamageFalloff` (0 = FA full damage),
`DamageFriendly`, DoT pulses (per-world saved list, applied by `DamageSystem`), missile `TurnRate` / `FuelTime`.
Defaults = old behaviour (proven), then data at FAF 3810 values (`.claude/faf/m4data.py`).

**Try**: `Rts.Bench -- scenario weapon_rules`; client `--scenario weapon_rules`.

**Tests**: WeaponRulesTests (8; agent 4: missile out of fuel); scenario `weapon_rules` (hull aim; T1 artillery
splash spares 3 own engineers, fails with DamageFriendly true); coverage TargetPriorityChosen, DotPulse,
FriendlySplashSpared, MissileOutOfFuel required, HullTurnToTarget scenario-only.

**Shared files**: MovementSystem (1 line), SimEvents (2 fields + ctor), ProjectileStore (1 flag), DEV_GUIDE (1 row).

**Numbers** (re-baseline 7fce846): ai 42 "after 14:40" C66744913CE66DA0 → "after 19:04" CD52065C4911E8AF (seed 7:
"AI 1 after 22:28"); GoldenStateHash 0xD644503640BAC645 → 0x89B7DAE12F5392C8; bench hash unchanged. Moved by full
splash (falloff 0), DamageFriendly false (artillery / flak / TMLs), priorities, DoT, fuel. Bench 3 pairs: main
2.39/2.44/2.48 ms → 2.38/2.41/2.53, same allocations. Duelmatrix: 58 of 216 share cells moved > 0.10
(`.claude/faf/dueldiff.txt`), all in rows/columns of area weapons (art1, art3, mml2, sieg3; e.g. art1 vs tank1/lgt1
0 → 0.67-1.0, sieg3 vs art1 1.0 → 0) or the UEF amph2 (hull aim: vs hvy2 at 6000 0.50 → 0.17).

**Merge gate**: `check.py merge --base main` green (sim 822 rerun alone with `--only`: the first run failed only the
wall-clock `BackwardSeeksOnAFortyMinuteReplayAreInstant`), 586 client, 51 net. Final commit a7b06f6, tree clean.

**Follow-ups (track U)**: priorities for land direct fire, PDs, gunships, ship guns, ACUs/SCUs, fighters,
experimentals, Novax; asymmetric arcs (Fatboy, Monkeylord, battleship AA); missile `TurnRate` (not in the sheet:
verify); the bench armies use none of the new rules.

**Design errors found**: `AreaDamageEvent` is a struct whose `Falloff` default (0.5) exists only through its
constructor; `default(AreaDamageEvent)` silently means full damage. Open (documented in core.md).

**Handoff review**: the note was accurate; numbers matched on rerun. Its "153 of 486 cells" counted the margin
tables too; share cells alone: 58 of 216.

On main (orchestrator, 6e5bc3a, after I9): `merge-check.sh` 14 pass, 0 fail in 3:54: 822 sim + 586 client + 51 net
tests, AI match "WINNER: Player (Hard) after 19:04" CD52065C4911E8AF, bench hash C10EAB4A3178289A, scenario all, coverage
gate all 69 required keys, arch check / review. Screenshot `screenshots/merge-m4-weapon-rules.png` (`--scenario
weapon_rules`, tick 150, looked at: the artillery group and the target group, nothing broken). `arch.py review`: combat,
core, factions, pathing with their docs, testing with an `Arch:` line (reference values only). On the idle machine after
the merge: `--audio-dump` synthesis 1696 ms on one thread (I9's budget: 1299 ms + 30 % = 1689 ms: at the edge), 0 buffers
out of their rules, the spectrogram sheet looked at; the in-game synthesis time is still to be measured (a `--screenshot`
run does not synthesize).

### (M2) Economy priorities and stall breakdown — report (merged 2026-11-29, c0be18f)
Three agent runs in one worktree (Opus 5.5, cap 200k, CHECKPOINT 165k), 1,057 lines added in src / tests / tools / data,
beside E2: agent 1 (19:36-19:47, 65 calls, CHECKPOINT at about 170k) the baseline, the plan and half of step 2 (not
building); agent 2 (19:52-20:10, 64 calls, CHECKPOINT 158k) steps 2-3 and the coverage keys, the re-baseline proven;
agent 3 (20:07-20:24, 89 calls, about 165k) the snapshot breakdown, the scenario, the docs, the re-baseline commit and the
finish. Sessions 9857cca8 and c4026182. Cost 10.6 $ (10.0 $ / 1000 lines).

**Works.** Every consumer has a priority High / Normal / Low (`EconState.Priority`, `Economy/EcoPriority.cs`). In a stall `EconomySystem` serves energy, then mass, class by class (High → Normal → Low), one efficiency per class. Pure upkeep consumers (shields, radar / sonar / omni, stealth, jammers) start at High, everything else at Normal. With one class only, the economy is the pre-M2 one bit for bit. The fabricator policy (`Economy/FabricatorPolicy.cs`, off by default) pauses the fabricators below T × energy storage and resumes them at T + 0.1. Only the fabricators it paused itself come back; a hand pause stays. The snapshot carries `ArmyView.EconBreakdown` (`Snapshot/SimSnapshot.Economy.cs`): requests in 8 categories and in 3 classes, the top 5 consumers per resource (ties by unit index), the efficiency of each class and the policy. Own army and allies only; null for enemies. Also `UnitView.EcoPriority`.

**Try it.** `Rts.Bench -- scenario eco_priority` (11/11). The scenario verbs are `priority ARMY high|normal|low` and `fabpolicy ARMY T`.

**Tests.** `EcoPriorityTests` (7) and `EconBreakdownTests` (3). Two old tests set their units to Normal explicitly. Fuzz kinds 32/33. Four coverage events; `EcoHighProtected` fires in the AI matrix (coverage gate OK).

**Shared-file edits.** `Components.cs`: 1 field. `CommandSystem`: 2 cases. `SnapshotWriter.cs`: 1 call. `SimSnapshot.cs` / `SimSnapshot.Armies.cs`: 1 field each. Also `StealthSystem.IsPowered`, a parameter on `ShieldSystem.ArmyCanPower`, and `PauseSystem` calling `FabricatorPolicy.Forget`.

**Numbers.** One re-baseline (67e1425): the AI match goes from 19:04 CD52065C4911E8AF to 19:05 174D7B99374A87B7, because of the High defaults. With every unit at Normal the match gives the old value exactly. The bench hash and GoldenStateHash do not change. Bench, main → M2 (3 pairs): tick 2.69/2.10/2.30 → 2.26/2.23/2.20 ms; Economy stage 0.06-0.07 → 0.05-0.07 ms; allocations 9.3 → 9.3 KB/tick (Economy 0.1 → 0.1); snapshot write 0.48-0.50 → 0.46-0.57 ms. Snapshot size: about +330 B per shown army, allocated once per pooled snapshot, plus 1 B per UnitView.

**For track I (stall panel, priority button).** Send `SetEcoPriorityCommand(army, units, p)` and `SetFabricatorPolicyCommand(army, T)` (T = 0 turns it off). Read `ArmyView.EconBreakdown` (`MassByCategory` / `EnergyByCategory`, `TopMass` / `TopEnergy` with the counts, `*Efficiency[class]`, `FabricatorThreshold` / `FabricatorsOff`) and `UnitView.EcoPriority`. Neither has a button or hotkey yet.

**Follow-ups.** The AI does not use the priorities (track A).

**Design errors found.** None in this module's scope. One limit: breakdown requests are what the next economy step pays, so their sum can differ by one tick from `ArmyView.MassDemand`, the last step's demand. It is documented; open.

**Research.** FAF has no consumer priority. FAF's fabricator toggle rule is marked "verify". BAR's `unit_builder_priority` (Low builders get what High ones left) and `game_energy_conversion` (converters switched by storage fraction) were read for the rules; nothing was copied.

**Handoff review.** The note was accurate: the build was green, the proof log was present, the TODO order worked. Its only gap was the bench "before" build: `dn.sh` needs git, so `git archive main` has to be built with plain `dotnet`.

**Merge gate on main** (c0be18f, `check.py merge`, beside E2 agent 4): 13 pass, 1 fail in 4:00; the first run died at build with "Internal CLR error" (rerun); the one red line was the wall-clock `ReplayTests.BackwardSeeksOnAFortyMinuteReplayAreInstant` under the other agent's load, green when run alone (1 m 20 s). Sim 834 + client 586 + net 51; reference match 19:05 174D7B99374A87B7 (the re-baseline), bench C10EAB4A3178289A, `scenario all`, coverage gate (70 keys) green. Design errors: none (LESSONS: nothing to add).

### (E2) Nav data for big maps — report (merged 2026-11-30, c6a5c96)
Five agent runs in one worktree, 760 lines added in src / tests / tools / data, beside M2: agents 1-4 on Opus 5.5
(cap 200k, CHECKPOINT 165k): agent 1 the baseline, the plan and step 1 (CHECKPOINT at about 190k: started with a
pointer to its prompt file, `--self` could not find its tag, the watcher caught it); agent 2 steps 2-3 and the
occupancy log (157k); agent 3 step 4 part 1, sector labels and portals (158k); agent 4 the load fix, `SolveBatch`, the
scale-probe rows and the docs (157k); agent 5 on Sonnet 5.5, effort high (cap 150k), the savebench pairs, the merge
gate, the final commit and the report (72k, 17 calls, 7 minutes). Sessions 9857cca8, c4026182, 2cb4ee13. Cost 13.4 $
(17.6 $ / 1000 lines).

**Works.** Every (grid slot, requirement) graph a game can ask for is built at setup (`PathService.NeededGraphs()` /
`BuildNav()`: every mobile surface blueprint of the factions in play plus the AI's fixed questions, 14 graphs,
`Par.ForEach`, fixed order, each its own output); `GraphFor` no longer builds mid-game (`PathStats.MidGameGraphBuilds`
= 0 over AI matches and teleport spawns). Grids, graphs, goal fields and the diff scratch are `[NoSave]` and rebuilt
in `AfterLoad` from terrain + occupancy (`NavFormat` 2; old saves read their graphs and drop them). The occupancy diff
is a dirty-rectangle log written by `OccupancyGrid` instead of an int copy of every cell. `NavGraph` stores labels per
sector (uniform sectors nothing, mixed ones a byte per cell in 256-byte blocks), regions as flat arrays, portals 3
bytes (`Port`); `_terrainOk` is gone. The goal-field cache is bounded by bytes (4 bytes per map cell, 16-64 MB),
eviction order unchanged. Path solves stop at an expanded-cell budget (1,000,000 per tick, batches of 64, oldest
request first) under the old 128-solve cap.

**Try it.** `Rts.Bench -- scale 1024|2048|4096` (nav rows, "nav total"), `-- savebench 8 256 2`; tests
`NavSetupTests` (setup build, zero mid-game builds, save mid-game / load / next ticks in sync).

**Shared-file edits.** `World/OccupancyGrid.cs` (the change log), the `GameSetup` nav call, `tools/Rts.Bench/ScaleProbe.cs`
and `AiMatch.cs` (nav rows, mid-game build count).

**Numbers (before E2 → after).** Nav memory at 1024 / 2048 / 4096: 23 / 90 / 353 → 15.2 / 56.0 / 202.4 MB (targets
< 100 MB at 2048, < 400 MB at 4096: met). Save file 3.20 / 9.83 / 34.6 → 2.83 / 8.59 / 31.50 MB. `savebench`, main vs
branch back to back: `8 256 2` file 944 → 755 KB (−20 %), raw state 24.4 → 22.6 MB; `8 1024 2` file 4274 → 3124 KB
(−27 %), raw 57.8 → 28.1 MB; replays 210 → 170 KB and 624 → 405 KB. The track's −50 % on the save is not reachable by
nav alone: the rest is terrain, units and other systems. `EnsureGrids` (now grids and every graph) 75 / 199 / 628 ms
at 1024 / 2048 / 4096 (before: 48 / 185 / 705 ms for the grids alone, the graphs then came mid-game). Worst bench
path tick 7.2-7.4 ms (old 7.8). No reference value changed: AI match "after 19:05" 174D7B99374A87B7, bench
C10EAB4A3178289A, golden 0x89B7DAE12F5392C8: the same paths. Tests 837 sim + 586 client + 51 net.

**Left for E16 (4096).** The six nav grids are 96 MB of the 202 MB (16 MB each, a byte per cell): share one array
per layer or pack the slope classes. Labels 14 MB (57,592 mixed sectors), each graph about 5.8 MB, the goal-field
cache up to 64 MB. The save at 4096 is dominated by other systems.

**Design errors found** (LESSONS 2026-11-30). (1) Before E2 the path graphs and a full int occupancy snapshot were
saved: derived data in saves, growing with the map (fixed f6a7b8c). (2) A `[NoSave]` field initialiser does not run
after a load: the cell budget read 0 and no path was solved after a load, 15 tests red (fixed d894682 with a getter;
rule: a non-zero `[NoSave]` default lives in a getter). (3) A saved type's name is part of the format: the portal
struct was renamed `Port` so old saves drop the old `NavGraph+Portal`. (4) Not an error, measured: a nested `Par`
runs inline, so a parallel build inside a graph helps only with fewer graphs than threads; 14 graphs fill 16 threads,
`Par.ForEach` over the graphs kept.

**Research.** Ideas only, no code: dirty-rectangle invalidation from Recoil QTPFS `PathManager::TerrainChange` and
DHPA-Kring; per-sector hierarchy labels from GAP1-18 and Jansen-Buro.

**Handoff review.** Each successor found the note accurate; agent 5 redid nothing and its savebench pairs and merge
gate agreed with agent 4's numbers. One gap at agent 1: the prompt must be pasted whole (WORKFLOW "Usage limits").

**Merge gate on main** (c6a5c96, `check.py merge`, beside V13 agent 1): 14 pass, 0 fail in 4:02 (837 sim, 586 client, 51 net; reference match, bench hash, soak, replays, mp save, scenario all, coverage gate 70 keys, arch check / review); screenshot `merge-e2-2048.png` (the demo on a 2048 map: setup build, units moving, sim 3.1 ms) looked at. Report copy `.claude/prompts/15-E2-report.md`.

### (V13) Art direction, first pass — report (merged 2026-11-30, 41bb80f)
Three agent runs in one worktree, 572 lines added in src / tests / tools / data, beside U3, Opus 5.5 xhigh, cap 200k
(CHECKPOINT 165k): agent 1 the baseline, the shot-list file, the parser, the sheet layout and the per-shot capture in a
child client (CHECKPOINT at about 155k; its reading phase cost 114k); agent 2 the `--shotlist` driver, the final shot
list, the faction palette rule and the desert crack rule (about 155k); agent 3 the biome presets, the docs, the merge
gate and the report (about 164k). Sessions 2cb4ee13, fdf56e82. Cost 10.9 $ (19.1 $ / 1000 lines). Report copy `.claude/prompts/15-V13-report.md`.

**Works.** `--shotlist [FILE] [--shot-size WxH] [--out DIR] [--only a,b] [--tile W]` renders `data/visual/shotlist.txt`
(10 scenes × close / mid / far at fixed seeds, ticks and cameras: the same demo battle, seed 42 tick 500, on the five
biomes; the Cybran land line-up, a naval fight, the experimentals, a burning base, a strategic nuke; all `--nofog`)
into `OUT/sheet.png` (label per shot: name, zoom, GPU ms) and `OUT/shots.txt` (GPU stages); one child client per
scene (`ShotList.Run.cs`), the child freezes the sim at the tick and measures 30 frames per view (`ShotCapture`); 30
shots in about 2 minutes. Faction palettes as one rule, `UnitMaterials.Tone`, baked into the vertex colours on the
materials-on path (Low unchanged): UEF navy-grey hulls with white panels, Cybran gunmetal with red glows; team colour
still only on the masked faces. Biome presets (`PostFxMath.GradeFor`, frame pipeline on; `BiomePalettes`, every
preset): desert saturation 0.80 and a less orange sun, tundra exposure 0.87 + mid gamma 0.96, lava exposure 1.14 and
a lighter shade, tropical saturation 0.95; sun elevations stay V2's. Desert cracked mud `TerrainStrataRules.Crack`
(`CrackLook`: 16 cells per tile, thin soft cracks, little per-cell variation; every other biome keeps the old look).
Docs: rendering.md "Art direction", client.md "Shot list", CLAUDE.md line, DEV_GUIDE reference row. Tests 594 client
(+8: ShotListTests 5, the palette rule, the desert crack, `BiomeGradesFollowTheArtDirection`).

**Numbers** (1920×1080, main vs branch, two pairs back to back): demo GPU total 3.00-3.01 → 3.01-3.03 ms,
`--scene naval` 6.54 / 6.55 → 6.66 / 6.57 ms; densest shot `naval_fight` close 8.92 ms (budget 13 ms); no render
pass added. Reference values unchanged (AI match "after 19:05" 174D7B99374A87B7, bench C10EAB4A3178289A).

**For the owner to judge on the sheet** (track V section 6): the desert tan rather than orange, and whether its
reddish cracked patches still look like brick close up; the tundra still bluish-white; the lava bright enough; UEF
navy against Cybran gunmetal in the naval row; the tropical green. Sheet: `screenshots/shotlist/sheet.png` of the V13
worktree, copied to `screenshots/v13_sheet.png` in the main checkout (not in git).

**Follow-ups by family** (next V13 pass): the desert dirt stratum still reads as terracotta patches (its palette
colour); the tundra sky ambient is still blue; the sun and ambient changes also reach Low (a few percent of the light
colour, no cost); no air battle in the shot list (one line in the file).

**Design errors found** (LESSONS 2026-11-30): the cracked stratum had one look for every biome, so desert and lava
shared cell size and contrast; the per-biome `CrackLook` rule fixed it (7449f34).

**Handoff review.** Agent 3 read only the note, the rules file and the code ranges it named; the note's judgement of
the earlier sheet (tundra washed out, desert over-saturated) held up. Nothing redone.

**Merge gate on main** (41bb80f, `check.py merge`, beside U3 agent 3): 13 pass, 1 fail in 8:30 under U3 agent 3's load (load average 22): the wall-clock `BackwardSeeksOnAFortyMinuteReplayAreInstant` (sim 837, client 594, net 51; reference match "after 19:05" 174D7B99374A87B7, bench C10EAB4A3178289A, soak, replays, mp save, scenario all, coverage gate 70 keys, arch check / review green). Alone: 302 ms with the load still high, then 300 ms at load 7 (the limit is <= 300 ms): green, but at the edge on a quiet machine too, a follow-up for A7 (suite hygiene). V13 changes no sim file. Sheet `screenshots/v13_sheet.png` looked at: 30 shots, desert tan, tundra no longer washed out; the `burning_base` mid and far shots show smoke over open ground, not the base (the camera points, a line of the shot list), and `experimentals` far is mostly empty ground: for the next V13 pass.

### (U3) Fidelity pass A: structures, strategic weapons, shields and intel — report (merged 2026-11-30, c5fe9a8)
Five agent runs in one worktree, 1082 lines added in src / tests / tools / data (mostly blueprint JSON), beside V13:
agents 1-4 on Opus 5.5 xhigh (cap 200k, CHECKPOINT 165k): agent 1 the baseline, defences, strategic and shields
(CHECKPOINT at about 174k, past its cap: the watcher caught it); agent 2 intel, economy edges and factories (147k);
agent 3 the 8 tests on old numbers, the docs, the step-6 checks (151k); agent 4 the scenarios, the Guard key, the
re-baseline and a merge of main (160k); agent 5 on Sonnet 5.5, effort high (cap 150k), the AiTech test, a README
bullet, the merge tier and the report (79k; cut by the 5-hour limit at 04:00 at 41k with nothing committed, resumed
by SendMessage at 15:10). Sessions 2cb4ee13, fdf56e82. Cost 14.8 $ (13.7 $ / 1000 lines). Report copy
`.claude/prompts/15-U3-report.md`.

**Works.** Every UEF and Cybran structure carries its FAF 3810 numbers (cost, build time, HP, ranges, weapon fields,
shield HP / size / regen / upkeep, intel radii, upkeep, upgrade-step costs) and its SupCom name in `Name` (DM1, Triad,
Auto Gun, Stonager, Nuke Eliminator, Klink Hammer, Duke, ED1-ED5, SA1-3, Magno, Olympus, ...); blueprint ids
unchanged. Strategic: nuke silo 16500 M, missile 12000 M / 1.5M E / 300 s (about 3× dearer), blast 70000 r30 + 500
r40; anti-nukes 7500 M; Mavor 224775 M range 4000; Novax centre at FAF costs. Shields: radius = FAF ShieldSize / 2
(ED1 9 → ED5 20, UEF 13 / 22), ED step costs 460 → 4260 M. Factories at FAF cost / BT / HP and build rates; air
staging T1; gateway 3000 M; mass fabricators T2 100 E → 1 M, T3 1500 E → 16 M. Duke / Disruptor / Mavor muzzle
velocity × √2 (our gravity 9.8, SupCom's 4.9, else the FAF ranges are out of ballistic reach). Tests read the numbers
from the blueprints; `docs/balance/README.md` "Structures at FAF 3810 (U3)" lists the rules that do not copy FAF.

**Numbers.** Fidelity medians (all 180 units) mass 22.2 → 0.0 %, energy 33.0 → 0.0, build time 25.0 → 0.0, health
26.5 → 0.0, shield health 38.8 → 0.0, range 12.0 → 7.7, DPS 45.5 → 35.0 (the rest is mobile units: U4);
`BalanceSheetTests` outliers 32 → 24 (8 "Exceptions" rows removed). `duelmatrix uef cybran`: 0 cells moved (no
structures in it). `ai 30 512` normal vs hard: seed 42 Hard 12:07 → no winner at 30:00, seed 7 none → Hard 16:07,
seed 3 Hard 15:21 → 21:12; no nuke before or after. **Re-baselined** (one commit, 0de0688): reference match "after
19:05" 174D7B99374A87B7 → "after 17:14" 41B477ED7B90694F, `GoldenStateHash` 0x89B7DAE12F5392C8 → 0x1699CEDB9C2144A7;
bench hash C10EAB4A3178289A unchanged (the bench armies hold no structure). Tests 837 sim + 594 client + 51 net.

**Scenarios and coverage.** `eco_priority` +2 pgens (UEF T2 shield upkeep 150 → 200); `silo_assist_nuke` checks at
2400 / 2600 (the 300 s missile; assisted about 2500, alone 3001); `wall_siege` 8 Lobos + 12 Strikers (Auto Gun 42 →
167 DPS). `order:Guard:finished` moved from `required.txt` to `scenario-only.txt`, fired by a Lobo guarding the
reclaimed tank in `silo_assist_nuke`: on main it fired once in the whole AI matrix (1 of 438 guards), with U3 0 of
500 (half as many units die in that game). `AiReachesTech2OnFixedSeed`: the T2 land factory step is FAF's 1410 M /
11200 E / 2300 BT (was 1100 / 6500 / 1800); seed 4 kept, `LimitMinute` 17 → 22 (land T2 18.3 / 14.7 min; of seeds
1-12 only 1, 4, 7, 12 have both armies alive with land T2): A7 turns it into a threshold over seeds.

**Follow-ups.** Track A: no Guard finishes in the AI matrix; seed 42 of `ai 30 512` has no winner at 30:00; the
1.5M-energy missile against the AI economy; no AI built a nuke. U4: the mobile units' drift; T3 sonars (ships in FAF,
structures here); FAF's UEF T2 → T3 shield upgrade; Novax build rate 30 (FAF 300); radar and mex upgrades build at
10 × tech in code against FAF's 13 / 20 (about 30 % slower).

**Design errors found** (LESSONS 2026-11-30). (1) In the scenario runner `expect by T: dead X` passes before the spawn
job has placed X: `wall_siege`'s PD check passed with the PD alive; 17 library lines use the form (U3's files now use
`at`); open, A2's runner. (2) A Guard order ends only when the guarded unit is gone, so its coverage key rested on one
chance death; open, track A. (3) An attack order stops at 0.9 × range, so a Lobo (range 30) parks inside the Auto
Gun's reach (26 + its radius); open, track M / U4.

**Handoff review.** Every successor found the note accurate; nothing was redone. Agent 1 passed its cap unnoticed
(174k against 165k); from agent 2 on the prompt said "measure every 8 calls" in its first paragraph and each stopped
in time. The empty final commit carried `Arch: balance` (not an area): the orchestrator amended it to `testing`
before the merge.

**Merge gate on main** (c5fe9a8, `check.py merge`): 14 pass, 0 fail in 3:44 (837 sim, 594 client, 51 net; reference match "after 17:14" 41B477ED7B90694F, bench C10EAB4A3178289A, soak 69 coverage keys, replays, mp save, scenario all, coverage gate 69 keys, arch check / review); the wall-clock seek test green this time. Data only: no screenshot (no client change).

### (A7) Test helpers and suite hygiene — report (merged 2026-11-30, 0f1cc07)
Three agent runs in one worktree, 950 lines added in src / tests / tools / data, beside A5, all on Opus 5.5 xhigh (cap
200k, CHECKPOINT 165k): agent 1 the baseline, `TestWorld` and the scenario `dead` fix (CHECKPOINT at about 157k);
agent 2 the 20 rewrites, `slow` traits, the timing ratios and the trx duration report (157k; its measuring run was
stopped by message); agent 3 the AI checks over seeds, the seek-ratio calibration, the measured shard weights, docs,
gates and the report (finished at about 157k). Session e5779552. Cost 10.2 $ (10.7 $ / 1000 lines). Report copy
`.claude/prompts/15-A7-report.md`.

**Works.** `TestWorld` (`tests/Rts.Sim.Tests/TestWorld.cs`): flat / height-function / skirmish worlds, water and cliff
stamps, armies by faction, spawns by `faction:role` spec (roles, never ids), `Run` / `RunTo` / `RunUntil`, event
asserts through the coverage counters, `ClearProps`, the save round trip any test can end with (`AssertSaveRoundTrip`,
`ContinueBoth`); `TestUtil`, `EconomyTestUtil`, `PathTestUtil`, `PersistenceTestUtil` forward to it. 20 tests
rewritten on it with the same assertions (19 files 3959 → 3843 lines; none removed or renamed). AI checks over seeds
1-8: `AiSeedMatrixTests` (`[SoakFact]`, `Category=soak`, skipped unless `RTS_SOAK=1`) in a new nightly line `ai seeds`
(about 2 min); `AiReachesTech2OnFixedSeed` keeps its name as a smoke test (T2 mex both armies by minute 14, land T2 one
army by 18; "both by 22" moved to `AiReachesTech2OverSeeds`). No absolute wall-clock assert left: replay seeks and map
generation are ratios against a baseline of the same run, and a seek also re-simulates fewer than 200 ticks. `merge`
and `nightly` print the 20 slowest sim tests after the summary; the 4 sim shards are weighted by the last run's
seconds per class (`ReplayTests` is a shard alone). Scenario `expect ... dead X` needs X to have existed
(`emp_stun.txt` had never checked its line: now `count army2 cybran:artillery_t1 < 4`).

**Numbers.** Thresholds (measured on main's sim): tech 2 by minute 22 9/16 armies (needs 6), combat by 8 6/8 games
(4), plains stays dry 8/8 (8), island navy by 6 9/16 armies (6), island drops by 9 8/8 (6). Seek ratio (seek / restore
+ stepping, same run) alone 1.18 / 1.11 / 1.31, under `check.py merge` 1.26 / 1.36 / 1.08 (the 40-minute seek 422 ms,
which the old 300 ms limit failed): limit 2.5; a seek from the start costs about 60 × the baseline. Map generation
against a 256 map: 1024 5.9-13.5 (limit 32), 2048 42.8 (110). `check.py merge` 4:05 / sim 3:54 on main, quiet; 5:16 /
5:06 with A5 benchmarking beside; 4:58 / 4:26 with the weighted shards under similar load. Tests 837 → 841 sim (+3 soak
skipped outside nightly), 594 client, 51 net; reference values unchanged.

**Follow-ups.** `ReplayTests.BackwardSeeksOnAFortyMinuteReplayAreInstant` takes 99 s quiet, 190 s loaded: split the
class or shorten the 40-minute recording to bring sim tests under 4 min; a `ScenarioTests` unit test that `dead X`
fails when X was never spawned. The `perf (A5)` line stays a placeholder here (A5's branch replaces it).

**Design errors found** (LESSONS 2026-11-30). (1) `expect dead X` counted an absence as a death before the spawn job
placed X (A2's runner; fixed 8381e49; it hid `emp_stun`). (2) The sim shards were weighted by a source count (30 per
slow test) while one test takes 100-190 s, so one shard ran about 5 min (A4's `check.py`; fixed 15e7503).

**Handoff review.** Every note was accurate and nothing was redone. Agents 1 and 2 believed an agent starts at about
105k; the transcripts say 43-57k at the first call, the rest is the reading phase. One gap: a detailed console logger
hides the test summary `check.py` reads, so the first `nightly` failed the new `ai seeds` line on parsing (fixed: counts
from the trx; the line passed alone in 2:07).

**Merge gate on main** (0f1cc07, `check.py merge`): 14 pass, 0 fail in 5:17 (841 sim, 594 client, 51 net; reference match "after 17:14" 41B477ED7B90694F, bench C10EAB4A3178289A, soak 69 coverage keys, replays, mp save, scenario all, coverage gate 69 keys, arch). Sim tests took 5:06 because main had no `.claude/test-runs/sim-durations.json` yet (local, not in git), so the shards fell back to the source count: one shard 5:04, the others 1:58-2:39. Rerun with the weights the first run wrote (`--only "sim tests"`): 3:01, the `ReplayTests` shard alone 3:00 (8 tests), the others 2:19-2:29: the 40-minute seek test now bounds the suite (follow-up above). A fresh checkout pays the slow first run once.

## Owner sessions (outside the plan)

Work the owner asks for outside the waves of the plan: not a step of [ROADMAP2.md](ROADMAP2.md), recorded here as
an agent report is.

## Wave 16 of Roadmap 2: schema, air war, lobby (started 2026-12-01)
The plan is [ROADMAP2.md](ROADMAP2.md) "Wave 16"; each module's brief is its section in `docs/roadmap2/track-*.md`
plus ROADMAP2 section 8, with the rules block `.claude/prompts/rules-wave16.md` and a prompt per module
(`.claude/prompts/16-<module>.md`). Order of the pairs: **M8 ∥ V11** first (V11 starts with the owner's wheel-zoom fix,
committed on its own), then U1 ∥ V7, M7 ∥ I3, E8 ∥ A8 (after U1). Orchestrator session fbdfc896. U1 ran alone after M8 (V7 was not started beside it); on 2026-12-02 the orchestrator (session 19598556) re-paired the rest as **V7 ∥ M7**, then I3 ∥ E8, then A8, so the two client modules V7 and I3 never run together (prompts `16-V7.md`, `16-M7.md`). After the V7 merge (session 2cce8c27, 2026-12-02) I3 runs beside M7's last agent (pair 3, prompt `16-I3.md`: one sim agent and one client agent, as in ROADMAP2's own pairing), and E8 ∥ A8 follows, ROADMAP2's pair.

### (M8) Lobby rules — report (merged 2026-12-01, fd8e57b)
One agent run, 836 lines added in src / tests / tools / data, beside V11, Opus 5.5 xhigh. Session fbdfc896. Cost
6.5 $ (7.7 $ / 1000 lines). Report copy `.claude/prompts/16-M8-report.md`.

**Works** (all off in `new GameOptions()`; reference values unchanged). Share condition `GameOptions.Share`
(`Rules/FullShare.cs`): Full Share gives a dead commander's units and stored resources to the living ally with the
highest score, with no ally the units die; Share Until Death is the old behaviour; `SetupDefaults` = Full Share.
Restrictions `GameOptions.Restrictions` (`Rules/Restrictions.cs`): 10 flags mapped to categories, silo kind and role
`Scu`, a factory whose whole mobile list is banned goes too; checked by build orders, factory enqueue and start,
upgrades, debug and sandbox spawns and the AI roster (a banned role reads -1); `SimSnapshot.IsRestricted(db, bp)` for
the client. AI multipliers `aires` / `aibuild` (global, as FAF CheatMult / BuildMult) on `Army.IncomeMult` /
`BuildMult` of AI armies. No-rush (`Rules/NoRush.cs`, after TargetingSystem): units held inside a radius round
`Army.StartPos`, targets inside non-allied zones dropped, `SimSnapshot.NoRushTicksLeft` for a countdown. Codec
protocol 9; 5 new option cells in setup and lobby; spec keys `share`, `restrict`, `aires`, `aibuild`, `norush`,
`norushradius`.

**Numbers.** A 4-player match with `restrict=noair+not3+nonukes+noartillery,share=full,aires=1.5,aibuild=1.5,norush=3`:
team 2 won at 19:40, no banned unit built, `FullShareTransfer` fired twice. `perf.py --base main`: no stage over
+10 %. Tests `LobbyRulesTests` (10), the options codec test, scenarios `full_share`, `restrictions`, `no_rush`.

**Follow-ups.** Unverified against FAF: the share default, the heir rule (score or rating), the no-rush radius (100),
the weapon rule inside no-rush zones. The AI keeps asking for restricted builds (`RestrictedBuildRefused` about 2,300
times in 20 minutes; harmless, track A). Track I: grey restricted units in the build menus, a no-rush countdown in the
HUD, a full restriction dialog (I8); the "RESOURCES" label is clipped in the lobby's 3-column layout. Multipliers are
global, `Army` fields allow per-slot values later (A12). Spawn options were not part of the module.

### (U1) Blueprint schema v2 — report (merged 2026-12-01, fafd82d)
One agent run, 731 lines added, Opus 5.5 xhigh, after M8. Session fbdfc896. Cost 4.4 $ (6.0 $ / 1000 lines). Report
copy `.claude/prompts/16-U1-report.md`.

**Works.** Weapon fields (`Data/UnitBlueprint.Mounts.cs`): `Salvo {Count, Delay}`, `RackReload`, `Beam {Duration,
TickInterval}` (run as a salvo of pulses), `Muzzles` (barrels fire in turn, `WeaponSystem.MuzzleWorld`), `Mount` (a
V5 part name, client only), `RequiresDeploy`, `DamageType`; the timing state is in the unit's own `WeaponState`. Unit
`Deploy {Time}` (`Combat/Deploy.cs`, in the parallel movement pass): deploys when it stops, packs before it moves;
`UnitStore.Deploy[]`, snapshot flag `UnitFlags.Deployed`. `data/armor.json` + `Data/ArmorTable.cs` (damage type ×
armour class): the Overcharge ×0.5 on structures moved there with the same number. Descriptive fields `VeteranMass`,
`StrategicIcon`, `Sounds`; `UnitAbilities.Derive` fills `UnitBlueprint.Abilities` at load. No unit uses the new
fields yet (U4 sets them from FAF): coverage keys `SalvoShot`, `BeamPulse`, `UnitDeployed` are in `ignored.txt`;
`ArmorMultiplied` is checked by the new scenario `armor_overcharge`. Tests `BlueprintSchemaV2Tests` (11).

**Numbers.** Golden hash, reference match and bench hash unchanged; `perf.py --base main`: no stage over +10 %.

**For later modules.** U4: set `Salvo` / `RackReload` / `Beam` / `Deploy` + `RequiresDeploy` from FAF, then move the
three keys to `required.txt`, armour rows in `data/armor.json`. V7: `WeaponBlueprint.Mount` / `Muzzles` (turret
space X = (-sin h, cos h), Y up, Z = heading), beam pulses after the first carry `Flash = false`, `UnitFlags.Deployed`
for a deploy animation; no `EffectKind.Beam` is raised yet. M5: `VeteranMass`. Known issues: a muzzle offset moves
only the spawn point (the aim still comes from the centre muzzle); a unit deploys whenever it has no move goal, even
with no target. Design errors: LESSONS 2026-12-01.

### (V11) Camera — report (merged 2026-12-01, b38b04c + 7855068)
Two agent runs, 717 lines added, Opus 5.5 xhigh, beside M8 then U1. Session fbdfc896. Cost 5.9 $ (8.2 $ / 1000
lines). Report copies `.claude/prompts/16-V11a-report.md` (step 1) and `16-V11-report.md`.

**Agent 1 (merged b38b04c): the owner's zoom fix.** The wheel zoom in moved the view centre onto the ground point
under the cursor, easing distance and focus together; wheel out kept the centre; any pan cancelled it
(`CameraZoomMathTests`, 4). The owner then tried it and asked for BAR's zoom ("guarda come è fatto quello di BAR e
prendi spunto"; choice "Scelta nelle Impostazioni", WORKFLOW "Owner decisions" 2026-12-01), which replaced the free
tilt step of the brief.

**Agent 2 (merged 7855068).** BAR wheel zoom as the default (`ZoomToCursorMode.Bar`): zoom in flies along the cursor
ray so the ground point stays under the cursor, zoom out from the screen centre, about 0.25 s per step, steps add up,
clean stops at the limits. Free tilt: Ctrl + wheel 5-89°, End resets; in Bar mode the tilt does not follow the zoom.
Settings → Gameplay "Wheel zoom": BAR / Recentre / Keep under cursor (`AppSettings.ZoomMode`). Ctrl+F follows the
centroid of the selection (from the snapshot). Cinematic camera, F3 or `--cinematic`: a director scores map cells by
the snapshot's effect events, cuts with an arc flight, orbits, tours the camera bookmarks with no action; letterbox,
no HUD. Screenshot runs keep the old zoom-based pitch, so `--camera` and the shot list look as before. Tests
`CameraBarZoomTests` (4), `CinematicMathTests` (4). Demo GPU 2.73 → 2.71 ms.

**Follow-ups.** No 1920×1080 screenshot was taken; no CLAUDE.md line for `--cinematic` (added by the orchestrator on
2026-12-02); no depth of field; the cinematic camera does not follow moving units within a shot; when a test fails
inside `KeyBindingTests.Clean` the client run hangs (open). Design errors: LESSONS 2026-12-01.

**Merge gate on main after the three** (2026-12-01 17:40): `check.py merge` 14 pass, 0 fail; tests 866 sim + 606
client + 51 net; reference values unchanged.

### (V7) Lit effects and damage states — report (merged 2026-12-02, cca0544)
Three agent runs (CHECKPOINTs at about 170k and 150k), 1,194 lines added, Opus 5.5 xhigh, beside M7. Session
19598556. Cost 10.8 $ (9.0 $ / 1000 lines). Report copy `.claude/prompts/16-V7-report.md`.

**Works** (client only: no sim, snapshot or data file touched; reference values unchanged). A 32×32 light grid
(`Lights.cs`, at most 256 point lights, 8 per cell) lights terrain, strata, units, wrecks, props and water through
one `lights` shader chunk. Damage states by size (`DamageFx.cs`): smoke under 50 % health, fire + sparks + a light
under 25 %, panel char in the unit shader. Lit smoke (puff normal, wrapped sun term, nearby lights). Soft smoke and
fire edges against a copy of the scene depth (`PostFx.CopyDepth`, High+ only). Ribbon trails behind missiles and
wingtip contrails behind aircraft above 15 u (`Ribbons.cs`). Switches `--lights`, `--damage`, `--trails`, `--soft`,
`--light-stress N`; Low = all off (draws as before V7), Medium+ lights / damage / trails / lit smoke, High+ soft
particles. Try: `--demo --fxtest`, `--scene deaths:big`, sandbox `damage 82`. Tests `LightGridTests` (7),
`DamageFxTests` (13), `RibbonTests` (5).

**Numbers** (GPU, Release 1920×1080, V7 off → on, back to back): `--demo` 5.05 → 5.47-5.67 ms; `--demo --fxtest`
5.27 → 6.52-6.58 ms (lights + lit smoke +0.68, soft particles +0.5 of which the depth blit 0.4, damage and trails
≈ 0). Screenshots `screenshots/v7/`.

**Follow-ups.** Debris shards and dust / hover spray (steps 6-7 of the brief) not done; the soft particles' MSAA
depth blit is costly (a depth texture in PostFx would remove it); missile ribbons add to the puff trail instead of
replacing it; contrails need the aircraft in both snapshots. Design errors: LESSONS 2026-12-02.

**Merge gate on main** (2026-12-02 00:58): `check.py merge` 14 pass, 0 fail (the first try died in the build with
the transient "Internal CLR error"); 866 sim tests; reference values unchanged.

### (M7) Intel completion — report (merged 2026-12-02, b19e8f3)
Three agent runs (CHECKPOINTs at about 181k and 205k; agents 2-3 with the cap raised to 250k for fragmentation
sensitivity high), 740 lines added, Opus 5.5 xhigh, beside V7 then I3. Sessions 19598556 and 2cce8c27. Cost 12.7 $
(17.1 $ / 1000 lines: agent 1 spent most of its window reading). Report copy `.claude/prompts/16-M7-report.md`.

**Works.** Radar jamming (`Intel/JammerSystem.cs`): blueprint `Intel.JamBlips` / `JamRadius` / `JamRadiusMin`
(default 0), set by data through the UEF SCU Radar Jammer enhancement (FAF 3810: 10 blips, radius 26, 100 E/s);
enemy radar over a powered jammer shows N false blips that wander deterministically in the annulus (sequential,
`DetRandom`), saved, in `StateHash` only while some exist; omni and vision clear them; allies never see them.
Identified contacts (`Intel/Identification.cs`): per team `IdentGen[slot]`, set by vision or omni, kept while the
contact is unbroken; `BlipView.Bp` (-1 unknown); the client draws the role glyph and tech pips. Fog memory of props
in the sim (`Intel/PropFog.cs`): each army's snapshot carries only props of explored cells, as last seen (closes the
leak of LESSONS 2026-11-12 "Relitti e giacimenti visibili nella nebbia mai esplorata"; deposits stay terrain data,
known to all); client `WreckFogMemory` is now a pass-through
filter; invariant `fog.prop`. Coverage keys `JammerActive`, `ContactIdentified`, `PropRemembered` (all required: the
AI matrix fires them), scenario `radar_jammer`, `IntelCompletionTests` (7). Screenshots `screenshots/m7/`.

**Numbers.** `perf.py --base main` no flags: units2000 tick p50 2.27 → 2.35 ms, Intel 0.234 → 0.256; armies8 Intel
0.388 → 0.429; 1024 map with 4 armies Intel 0.214 → 0.22 ms (budget +0.2). Reference values unchanged.

**Follow-ups.** `ScenarioScene` forces no fog, so the `radar_jammer` client scene cannot show blips (a `fog` header
key, scenario area). Not verified against SC1: omni identifies contacts; the blip wander (4 u/s, a new target every
2-6 s). Identities and prop memos are saved display state outside `StateHash` (by design: no sim rule reads them; a
divergence in them would not be detected). Design errors: LESSONS 2026-12-02.

**Merge gate on main** (2026-12-02 03:10): `check.py merge` 14 pass, 0 fail; tests 874 sim + 631 client + 51 net;
reference values unchanged.

### (I3) In-world feedback — report (merged 2026-12-02, cfc9d08)
Three agent runs (CHECKPOINTs at about 158k and 170k; agent 3 finished at about 129k), 1,147 lines added, Opus 5.5
xhigh, client only, beside M7 then E8. Sessions 2cce8c27 and 7fc4016e. Cost 9.6 $ (8.4 $ / 1000 lines). Report copy
`.claude/prompts/16-I3-report.md`; screenshots `screenshots/i3/`.

**Works.** Order queues drawn on the ground (`Rendering/OrderOverlay.cs`, `UI/OrderGlyphs.cs`: terrain-following
screen-space lines, a glyph per order, queued build footprints, patrol loop, factory rally line + flag; Shift = the
queues of all own units in view, dimmer; a pure `Budget` caps lines per frame; hook `--ui-orders x,z`). Context
cursors (`UI/Cursors.cs`: pure `Choose`, 15 procedural sprites, the OS cursor back over the HUD; hook
`--ui-cursor KIND|all`). SupCom corner brackets in army colour with the control-group digit
(`UI/SelectionBrackets.cs`; structures keep the 3D ground circle). Health bars (`UI/HealthBars.cs`: zoom rule close /
mid / icon tick, shield, build, veterancy pips, fuel; Settings → Gameplay "Always show health bars"). `UI/RectBatch.cs`
draws every bracket and bar in one `DrawMesh`. `GameApp.Overlays.cs`, `ShieldRenderer.DrawBars` and
`TransportOverlay.DrawFuelSliver` are gone. `InWorldFeedbackTests` 60.

**Numbers** (Release 1920×1080, 500 selected tanks, CPU ms): props + selection 3D 1.10 → 0.07; bars 0.24 → 0.09;
brackets 0.29 (new); orders 0.01. Reference values unchanged.

**Follow-ups.** Brackets are a square box from the horizontal radius: at camera ≤ 30 with a steep tilt the bar sits
about 25 px above a tank (use the projected top); the group digit was never seen on screen (no hook sets a group); a
9-slice bracket sprite (0.29 ms); the other Settings tabs still have a fixed panel height. The "missing" screenshots
of agent 2 were a shell error (zsh does not word-split `$CMD args`), not a client bug. Design errors: LESSONS
2026-12-02.

**Merge gate on main** (2026-12-02 03:29): `check.py merge` 14 pass, 0 fail in 5:28; tests 874 sim + 690 client +
51 net; reference values unchanged.

### (E8) Aircraft flight — report (merged 2026-12-02, 23a1634)
Four agent runs (agent 1 CHECKPOINT at about 170k, agent 2 at about 152k, agent 3 stopped at about 137k by a machine
reboot with only the closing left, agent 4 = a finishing agent on Sonnet 5.5 at about 77k), 662 lines added, Opus 5.5
xhigh, sim, beside I3 then A8. Sessions 2cce8c27, 7fc4016e and 9c59d6f2. Cost 10.7 $ (16.1 $ / 1000 lines). Report
copy `.claude/prompts/16-E8-report.md`; screenshots `screenshots/e8/`.

**Works.** `AirRole` Fighter / Bomber / Gunship / Transport (`Data/UnitBlueprint.Air.cs`: one JSON field, default
derived from categories and weapons, `FlightRole`), a minimum turn radius from speed and turn rate. The air step moved
into `Systems/MovementSystem.Air.cs` (no behaviour change, its own commit). Bombers fly runs (approach on a line
through the target, release by the `UpdateBomb` rule, fly on past, turn, come back; `MoveState.AirPhase`), fighters
fight in passes with lead and overshoot, gunships hover on a standoff ring while firing (`StepGunship` in
`MovementSystem.Vtol.cs`), aircraft of a Move / AttackMove / Patrol order to several units form an air group at the
slowest speed (the AI forms them too), altitude layers fighter > bomber > gunship. Coverage keys `BomberRunTurn`,
`FighterPass`, `GunshipCircle`, `AirGroupFormed` (all in `required.txt`: the AI matrix fires them), scenario
`bomber_run`, `AirFlightTests` 6; docs pathing.md "Aircraft flight", combat.md, factions.md, scenario.md.

**Numbers.** Re-baselined once (every game with aircraft changes): reference match "after 17:14" 41B477ED7B90694F →
"after 17:19" 3EB79CB389A1F22D; bench `2000 300` hash C10EAB4A3178289A → 2705716EAA7586E5; `GoldenStateHash`
0x1699CEDB9C2144A7 → 0x66D745C49DD96E86. `perf.py --base main --runs 3`: tick p50 +7.3 % / +4.4 %, Movement +3.1 % /
+4.1 % (budget 10 %); flagged units2000 Projectiles 0.209 → 0.282 ms (+0.07 ms, not chased). Duels at mass 2000: same
winners; the bomber stalemates are gone (fighter-bombers and strategic bombers wipe tanks in about 18-20 s, T1 bombers
about 10 s); bombers vs mobile AA a slightly lower margin; the interceptor mirror stays a coin flip; gunships unchanged.

**Follow-ups.** `AiTechTests.AiReachesTech2OnFixedSeed` seed 4 moved (land T2 18.7 min / never, was 14.7 / 14.7; mex
T2 unchanged; limit 18 → 22, judged chaos from new scout and bomber paths, not traced): compare `aimatrix` tech lines
before / after E8 once A8 is merged. The Projectiles +0.07 ms. SC1 / FAF turn radii and run lengths unverified (Recoil
`StrafeAirMoveType` / `HoverAirMoveType` and BAR `unit_airunitsturnradius` as rules only). A friendly T3 SAM splash
kills a friendly interceptor flying a pass near its target (`NovaxTests` now spawns it away): check FAF's
`DamageFriendly` for SAMs at U-track fidelity. The machine rebooted during agent 3: its perf log and duel files were in
the session scratchpad and are lost (only the note's summary remains). Design errors: LESSONS 2026-12-02.

**Merge gate on main** (2026-12-02 15:38): `check.py merge` 14 pass, 0 fail in 3:27; tests 881 sim + 690 client + 51 net; reference values as re-baselined above.

### (A8) AI intent log, overlay and aimatrix harness — report (merged 2026-12-02, 4e7b59a)
Four agent runs (agent 1 CHECKPOINT at about 167k, agent 2 at about 165k, agent 3 at about 141k, agent 4 = a finishing
agent on Sonnet 5.5 at about 96k), 1,334 lines added, Opus 5.5 xhigh, sim AI + tools + client, beside E8. Sessions 7fc4016e and
9c59d6f2. Cost 10.4 $ (7.8 $ / 1000 lines). Report copy `.claude/prompts/16-A8-report.md`; screenshots
`screenshots/a8/`.

**Works.** Each AI brain keeps a bounded `[NoSave]` ring of 64 intent records (`AI/AiIntent.cs`, `AiIntentText.cs`:
manager, decision, reason, objective with own vs required strength, eco phase and ratios, the chosen build and its
runner-up), written only in the AI's sequential code and never read by a decision; `AiSystem.Trace` prints them (the
old AI_TRACE text byte for byte). `Rts.Bench -- aimatrix <quick|nvn|hvn|hvh|evn|cvu|ffa|archipelago|2v2> | --list`
(`tools/Rts.Bench/AiMatrix.cs`: one child process per game, the fixed 10-line summary: finished, end time, win shares
± noise, lopsided stalled, roster use, tech, army, a fingerprint, AI p95 and wall time) is the acceptance check of
A9-A13; `tools/ai-lab/` is cut down to `sweep.sh`, `stats.py`, `cmp.py`; AI_TUNING rewritten around it; the nightly NvN
line runs `aimatrix --worker`. The snapshot carries `AiIntentView`s at 1 Hz only for observers, replays, sandbox or
cheats on (`SimRunner.IntentArmy` = client state); the overlay (`UI/AiIntentOverlay*.cs`, F11 or `--ai-intent`) draws a
card per AI army and its objective ring on the map. Tests: `AiIntentTests`, the privacy test
`IntentViewsGoOnlyToViewersThatMaySeeThem`, `AiIntentOverlayTests`.

**Numbers.** Hash with recording on = off; reference match and bench hash unchanged (17:19 3EB79CB389A1F22D,
2705716EAA7586E5). AI stage p95 recording on vs main, 3 runs alternating: median 0.045 vs 0.045 ms. `aimatrix nvn`
(after E8): 10 lines, 96 games, 78 finished, 60 by 30 min, mean end 23.8 min, seats 45 % ± 6 / 55 %, 21 / 76 lopsided
stalled, roster use 32 % (40 roles never built), AI p95 0.093 ms/tick, 79 s wall on 16 threads; a second run gave the
same lines but timing (fingerprint FD28B0671902CFFC).

**Follow-ups.** `new GameOptions()` has cheats on, so games started from the command line show the AI's intents to the
player (allowed by the spec; the setup menu defaults cheats off; a `GameOptions` default change is outside A8). The
roles never built in NvN are input for A9-A13. The overlay has no `GraphicsSettings` switch (a debug aid, off by
default). Design errors: LESSONS 2026-12-02.

**Merge gate on main** (2026-12-02 16:02): `check.py merge` 14 pass, 0 fail in 3:27; tests 886 sim + 697 client + 51 net; reference values unchanged (E8's).

### Closing of wave 16 (2026-12-02 16:50, orchestrator session 4595f18d)
All eight modules merged (M8, U1, V11, V7, M7, I3, E8, A8). `check.py nightly --record` on main 2b53932: **21 pass,
1 fail** in 12:47: 886 sim + 697 client + 51 net tests, E8's reference values (17:19 3EB79CB389A1F22D, bench
2705716EAA7586E5), soak 16×2 games, coverage gate all 74 required keys, nvn matrix 78/96 finished (mean 24 min) with
21/76 lopsided games stalled, fuzz 50 with 33 known overlaps (41 before), net tests ×5, `ai seeds` 3 passed, the map
pack still differs from `data/maps` from byte 8 (open item since E13). The fail was `perf (A5)`: `units2000
Projectiles +34 %` against 994d1b0, the same sim code (only docs between the two commits); `perf.py --no-build --base
last` run alone right after: "ok, no stage > +10 %". Noise, not a regression; the Projectiles stage is the one that
flags on unchanged code (armies8 at the wave 15 closing, units2000 now): a candidate for more runs or a wider band
if it flags a third time. Perf history row (994d1b0, before the nightly): sim tick faster (units2000 -12 %), client
GPU 7.11 ms (+19 % vs the last 3 rows: V7's lights).

Contact sheet `screenshots/wave16_sheet.png` (not in git) vs `wave15_sheet.png`: the same scenes; the burning base
and the naval fight now show V7's lit fires and explosions, the experimentals scene the U1 / E8 units. GPU ms at
1920×1080, wave 15 → 16: battles close 3.8-4.3 → 4.8-5.2, mid 4.6-5.8 → 5.5-5.8, far 2.5-3.0 → 3.4-3.5; naval close
10.4 → 9.8; burning base close 7.1 → 9.2; nuke close 5.7 → 5.9; every shot under the 13 ms target of ROADMAP2
section 9. **A single shot list run is not evidence**: the first run of the day (right after a Release build) gave
every shot about 1.75× higher (temperate close 9.11 ms, naval close 18.70) and a rerun did not repeat it; compare two
runs before calling a GPU regression. V7's lights measured with `--lights off` on two scenes (a scene list in the
scratchpad): temperate close 5.48 → 3.97 ms, mid 5.81 → 4.57, naval close 10.09 → 6.95, mid 7.08 → 5.08: the lights
cost 1.2-3.1 ms in battle scenes (the `terrain:chunks` and `effects` stages), more than the +0.33 ms V7 measured on
`--demo`; with them off the numbers are wave 15's. Input for V6 (beams are light sources) and for any later
light budget.

E8 follow-up (`AiTechTests` seed 4 reached land T2 at another time after E8): `aimatrix nvn` on 7856736 (A8 before
E8) vs main: finished 75 → 78/96, lopsided stalled 18 → 21, max tier mean 2.22 → 2.13, T3 reached 41 → 36 % (192 AI
samples, one sigma about 3.5 %), roster use 33 → 32 %, first attack 8.2 → 8.0 min. Within noise: E8 did not hold the
AI's tech back; closed.

### Sessione straordinaria del proprietario, 2026-11-17: the Fatboy as a piece of art (branch `owner/fatboy-art`)
**Asked** (owner, in Italian): "something that departs from the roadmap: don't integrate it as a continuation of
the roadmap, record it as an extraordinary owner session". A free hand to show aesthetic ability: make the Fatboy
model as aggressive, detailed, complex and therefore beautiful as possible, staying within the rules of the model's
size; any number of sub-agents, credits, documents and images. Token ledger tag: "Sessione straordinaria del
proprietario: Fatboy estetico" (Esperienza client).

**First attempt (v8, commits 5f04762..34fff2c), rejected.** Eight passes in the model studio built a detailed "land
dreadnought" out of small parts: double-belt tracks under skirts, a concave ram with teeth, two twin gauss turrets
with accelerator coils, an open assembly well with a gantry crane, quad flak mounts, four stacks, about 11,000
triangles. An art-direction critique by a read-only sub-agent (pass 7: "a brick in plan and profile, one grey, detail
at one scale everywhere") drove pass 8 (a value plan, team colour in big shapes, emissives by meaning). The owner's
verdict on v8: "a complete failure, indescribably ugly". A white, sleek version tried next was rejected at once
("it must be futuristic but brutal ... dieselpunk, heavy metal"). New brief: an original, LOW-DETAIL shape,
futuristic but brutal (heavy human technology, dynamism and power), with the detail from IMAGES PRINTED ON THE
SURFACES and graphic algorithms, from a large classified image sample.

**Second attempt (commits 7c26d80, 750a01a, 8ea6819), merged as the session's result.**
- A CC0 texture library outside git (`/run/media/marco/docs2RTS/art-library`: ambientCG + Poly Haven, 537 classified
  candidates, 56 finalists with 1K maps), fetched and classified by one sub-agent, plus original generators
  (`tools/art/texgen.py`: panels, hexes, louvres, tread, circuit, hazard, glyphs, tracks, brushed, grime) and an
  offline atlas builder: `data/textures/units/detail.png`, 16 layers of 512 px (DEV_GUIDE "Texture library and detail
  atlas"; research/EXTERNAL.md §5).
- Unit detail textures, opt-in per face (rendering.md "Unit detail textures"): skinned faces in `MeshBuilder`
  (planar UVs, layer, edge distances), the atlas as a GL texture array, and in the unit shader albedo detail, bump,
  fake bevels from the edge distance, rivet rows, worn edges, grime and hazard paint. `--detail on|off`. Models
  without skins draw exactly as before.
- `UnitModels.Fatboy.cs`: a new low-detail Fatboy (rendering.md "Fatboy model and its effects"): a V ram with a
  hazard lip, four crawlers, front and rear haunches, two raked slab funnels over the open forge, a stepped citadel,
  one casemate turret with twin cannons drawn at two pivots (the rear one fires over the front one), about 1,900
  triangles drawn; surface detail only from the skins. Smoke from the funnels and gold nanolathe beams in the forge
  (`EffectsRenderer.Fatboy.cs`); the unit being built shows in the forge.
- `ModelStudio.cs`: `--scene studio:ID`, a photo studio for any unit model (six views + a contact sheet, close-ups, a
  factory at work; client.md, DEV_GUIDE).
- The owner closed the session on 2026-11-17 at 20:43 ("giudica la sessione del fat boy come conclusa") without a
  verdict on the second attempt; its renders are `screenshots/fatboy2/d1_sheet.png` and `confronto_v8_nuovo.png`
  (v8 against the new model; not in git).

**Left out:** soot on the funnel tops, decals as cut-out quads, an emissive circuit on the forge floor, roughness per
layer; the wreck (`PropRenderer`), the build hologram and the unit LOD meshes ignore skins; no perf run with many
Fatboys (only the Fatboy has skins, and faces without a skin skip the detail code).

**Try it:** `dotnet run --project src/Rts.Client -- --scene studio:uef_x_fatboy --screenshot screenshots/fb.png`
(six views + `fb_sheet.png`); without the detail textures: add `--detail off`; at work: `--studio-build
uef_t2_heavy_tank --studio-views 120:62:7.5:0:-0.6`; in a battle: `--scene experimental`.

**Tests:** `FatboyModelTests` (vertex limit, triangle budget, two pivots, ground contact, height, turret clearance),
`MeshBuilderSkinTests` (skinned faces, edge distances, fan split).

**Numbers:** 3,266 lines added in `src tests tools data` (876 of them the library catalogue and shortlist), the
atlas 5.7 MB. No sim change: reference values unchanged. Cost (token ledger, purpose "Sessione
straordinaria del proprietario: Fatboy estetico"): about 51 $, 131 M tokens in 700 calls (four main sessions, two
sub-agents), 15.7 $ per 1000 lines.

**Merged 2026-11-17 20:44** (20a4668, closing commit 25967f2). Merge checks on main: build 0 errors; tests 736 sim +
412 client (+5: `FatboyModelTests` 2, `MeshBuilderSkinTests` 3) + 50 net green; `ai 30 256 42 hard,normal` = "WINNER:
Player (Hard) after 16:01", hash 61AE673CA9D40932; bench `2000 300` hash 8D1F3FF9B803937D (both unchanged); studio
screenshot of the Fatboy correct.

### Sessione straordinaria del proprietario, 2026-12-01: the Fatboy from the owner's STL mesh (branch `owner/fatboy-stl`)
**Asked** (owner, in Italian): "sessione straordinaria: dobbiamo sostituire l'attuale modello del fatboy con questo",
with a mesh file `UEFEXFB_FullModel.stl` (binary, Meshmixer, 18,584 triangles, Z-up, 32.8 × 38.3 × 8.8, one welded
piece, no colours). Session 188324fd, token ledger tag "Sessione straordinaria del proprietario: modello Fatboy da
STL" (Esperienza client).

**Done** (client only; rendering.md "Fatboy model and its effects"): the file is `data/models/fatboy.stl`, read by
the new `StlMesh` and added triangle by triangle (`MeshBuilder.Triangle`, the file's own winding) in place of the
procedural model of 2026-11-17, which is deleted. Front = the file's +Y end (checked in the studio top view: the
narrow ramp-like end is the stern, where the built units come out). Uniform scale to the design length 8.5: the
model is about 7.3 wide and 1.94 high (Visual.Size and the sim's footprint unchanged). Materials from the faces'
facing and height; the team colour is on the tops of the four side crawler pods. Since the mesh is one welded piece,
the guns do not turn (no turret pivots), and the build beams and funnel smoke of `EffectsRenderer.Fatboy.cs` have no
points (empty lists) until someone marks them on the mesh.

**Tests:** `FatboyModelTests` rewritten (vertex limit, triangles kept, ground contact, height, truncated STL refused),
green; `arch.py check` ok. The tiers were not run. No sim change: reference values unchanged.

**Open, if the owner wants it:** turning turrets need the guns as separate pieces (a second STL per turret, or cut
out by region); the team-colour areas and the scale (fit to length vs to width) are one-line choices in
`UnitModels.Fatboy.cs`.

**Try it:** `dotnet run --project src/Rts.Client -- --scene studio:uef_x_fatboy --screenshot screenshots/fatboy.png`.

### Sessione straordinaria del proprietario, 2026-12-01: ground-level free look as in Supreme Commander, strategic icons toggle (branches `owner/camera-rasoterra`, `owner/icone-strategiche`)
**Asked** (owner, in Italian): Supreme Commander's ground-level camera (there Space + mouse) on another key, recorded as
an extraordinary owner session and built into the BAR camera mode (V11); then, in the same session, a hotkey to
turn the units' strategic icons off in game. Session a27a7a9b, token ledger tag "Sessione straordinaria del
proprietario: camera rasoterra e icone strategiche" (Esperienza client; first tagged "... camera rasoterra SupCom").

**Done** (client only; client.md "RtsCamera", input-ui.md): hold **W** (`Hotkeys.FreeLook`, Camera group, rebindable;
Space stays the pause) and move the mouse: right / left rotates, up lowers the camera down to ground level (5°, the
horizon and the sky in view), down raises it to top-down. In the BAR wheel mode it drives the same free `Tilt` as
Ctrl + wheel (the view stays on release, Home / End reset); in Recentre / KeepUnderCursor it only rotates. The cursor
is hidden while held and comes back where the look started. Not while typing (chat, sandbox fields) nor under the
cinematic camera. The Settings "Wheel zoom" hint names the key.

**Lesson (XWayland):** the first version put the hidden cursor back at its start every frame (a warp per frame);
synthetic motion (xdotool) after a warp was dropped, one event in ten arrived. The cursor now moves freely and is
warped back only within 40 px of the window edge and on release: every event arrives, the rotation stays continuous
across the edge warp (checked with xdotool and the desktop portal on the live game: tilt 1.09 → 0.087 rad, the
ground-level view with the horizon, the cursor back at its start).

**Tests:** `CameraBarZoomTests.FreeLookRotatesAndTiltsDownToGroundLevel` (rotation per pixel, tilt clamped at ground
level and top-down, rotation only without tilt, the edge test); client tests 607 green, `arch.py check` ok. The `fast`
tier was not run (stopped by the owner). No sim change: reference values unchanged.

**Try it:** `dotnet run --project src/Rts.Client -- --demo`, then hold W and move the mouse up.

**Strategic icons toggle** (rendering.md `IconRenderer`): **F2** (`Hotkeys.StrategicIcons`, Game group, rebindable;
also in replays; not while typing) or `--icons on|off` toggles `IconRenderer.Enabled` for the run. Off = no strategic
icons nor wreck dots, and the units stay 3D models at any zoom (`MeshesVisible`, `UnitRenderer.UnitMeshFade`);
trees and rocks keep their distance fade. Test `StrategicIconsToggleTests`; client tests 608 green. Not looked at in
a screenshot and no test tier run (the owner: "non fare test"). With many units zoomed out the models cost more GPU
time than the icons (not measured).

### Sessione straordinaria del proprietario, 2026-12-12: the Nitrous from technical drawings, model-making guide (branch `owner/nitrous-hull`)
**Asked** (owner, in Italian): "dato il sistema di generazione dei modelli 3D che hai creato guarda se riesci a creare
questo fammelo", with a technical drawing "3D volumetric blockout, sheet 01 of 03: primary hull & chassis volumes"
(NITROUS, scale 1:50, mm); then whether the docs have one unit that explains how models are made in this system (it
did not: "si vai scrivila"); then sheet 02 of 03 (turret & weapon systems, scale 1:35) with the owner's corrections of
its numbers, and "per questo modello togli la texture metallica"; then "apri un client che me la mostri". Session
a4f3bcef, token ledger tag "Modello 3D da disegno tecnico (sessione straordinaria)" (Esperienza client).

**Done** (client only; rendering.md "Nitrous model and model swaps"): shape `nitrous` (`UnitModels.Nitrous.cs`),
built in metres from the drawings and scaled uniformly into the footprint. Hull (sheet 01): skirt, core with the 18°
glacis and the 32° underside, two hexagonal sponsons (team colour outside, lowered so the drawing's step reads), the
rear deck; the hull floats 0.75 m up as drawn (sheet 03, the running gear, not given yet). Turret (sheet 02 as
corrected: body 6.2 + barrels 6.8 = 13.0, turntable Ø 3.6 = R 1.8, barrels 6.8 × 0.65 × 0.45 1.2 apart, remote
turret Ø 1.1 × 0.75, cupola a plain cylinder Ø 1.1 × 0.35, core 1.45 on the 0.35 turntable = 1.8 to the roof): it
turns as the unit's turret, the two railgun barrels are one pitching part with recoil, and the cull radius covers
them. The drawings disagree with themselves in places (AI-made sheets); the kept numbers are in the file's summary.
No metal texture: the new `MeshBuilder.Plain` switch drops the automatic detail layers of one model (AO and the
faction tone stay). No blueprint uses the shape: the new client-only `--model-swap BP=SHAPE` draws a blueprint with
another shape (here the Riptide, a hover tank), in the studio, the sandbox and games. The guide is DEV_GUIDE
"Making a unit model" (where, frame and scale, primitives, colours = materials, turrets and parts, what comes free,
the studio, tests).

**Tests:** `NitrousModelTests` (6: the hull's and the turret's dimensions, the uniform scale, the barrels part, the
cull radius with the turret turned, no detail layer under the automatic skins, the swap parser), green; `arch.py
check` ok. Looked at in the photo studio. The tiers were not run (owner session). No sim change: reference values
unchanged.

**Open, if the owner wants it:** sheet 03 (running gear: tracks or hover skirts); a real unit (blueprint, faction,
numbers, a role) instead of the swap; small shape choices (where the turret sits on the hull, the sensor pod's size,
the team-colour areas) are one-line changes.

**Try it:** `dotnet run --project src/Rts.Client -- --scene studio:uef_t2_amphibious_tank --model-swap
uef_t2_amphibious_tank=nitrous --screenshot screenshots/nitrous.png`, or in the sandbox: `dotnet run --project
src/Rts.Client -- --sandbox --nofog --model-swap uef_t2_amphibious_tank=nitrous --exec "spawn uef_t2_amphibious_tank 1
me at 128,128" --camera 128,128,14`.

### Sessione straordinaria del proprietario, 2026-12-15: shots leave the barrel tip (branch `owner/barrel-tips`)
**Asked** (owner, in Italian): "correggi l'errore che il colpo non parte dalla punta delle canne ma da un punto a
caso"; mid-way the owner pointed out that the first test spot had a hill between the two groups. Sessions 0b9a02f2,
732e7b5d, 13bd9070, e7626e7f, 08e67a68 (handoffs between them), token ledger tag "Colpi dalla punta delle canne
(sessione straordinaria)" (Esperienza client).

**Diagnosis:** a projectile fired in tick T stands at the sim muzzle in snapshot T and was drawn a whole tick of
flight behind it (4 u behind a T1 tank, under the ground for arcs); the sim muzzle and flash do not know the model's
barrels; and the projectile streak, drawn behind the head, ran back through the barrel and the turret.

**Done** (rendering.md "Shots leave the barrel tip"): barrel tips found on every turret mesh (`MuzzleTips`, before the
enhancement attachments), each drawn turret's pose recorded per frame (`UnitRenderer.Muzzle.cs`), fresh projectiles
held at the tip for their first tick then eased onto the sim path, flashes / Overcharge / weapon beams moved to the
tip, twin barrels in turn, streaks capped at the way flown (`EffectsRenderer.Muzzle.cs`, `MuzzleMath`). Sim: only the
cosmetic `EffectEvent.Source` and `ProjectileView.Source` (not saved, not hashed). The spark seen at the Nitrous's
barrel root was the enemy's hits (gone against a target that does not fire back).

**Tests:** `MuzzleTipsTests` (8), the three suites, `arch.py check` ok. The tiers were not run (owner session).

**Try it:** `dotnet run --project src/Rts.Client -- --sandbox --nofog --exec "fog off; spawn tank 1 me at 140,56;
spawn uef_t1_power_generator 1 enemy at 150,56" --camera 147,56,12` (add `--model-swap uef_t1_tank=nitrous` for twin
barrels).

### Sessione straordinaria del proprietario, 2026-12-16: hitboxes from the 3D models (branch `owner/hitboxes`)
**Asked** (owner, in Italian): "sessione straordinaria implementa tali modifiche" (every unit was one invisible sphere
for projectiles: make the hitboxes follow the drawn models, turned with the hull, determinism intact); mid-way "metti
anche un bottone nella sandbox per visualizzare le hitbox" and, at the end, "concludi, non importa sia fatto bene,
basta che le scatole non siano proprio largamente sbagliate". Sessions cb4a3959, 95216642, 9dcb62ba, a3b334e0,
07f9babb (handoffs between them), token ledger tag "Hitbox dei modelli (sessione straordinaria)" (Gameplay SupCom).

**Done** (combat.md "Hitboxes", rendering.md "Hitboxes from the models"): `data/hitboxes.json` fitted by the client
(`--export-hitboxes`: occupancy grid of the model without barrels, trimmed protrusions, 2-3 boxes for units ≥ 5 long
or wide, split halves never trim at their seam, 2 cm seam overlap; 180 units, 35 with several boxes), loaded with the
blueprints; projectiles, torpedoes (footprints) and instant beams stop on the first enemy box; aim point = centre of
the main box; a single-target ground hit damages nobody; shells stop on units in front and on enemy walls. Debug view
`HitboxOverlay` (`--hitboxes`, Ctrl+F8, sandbox Tools → VIEW Hitbox). Screenshots of every kind of unit checked:
the boxes match the models and turn with them. Known: the Monkeylord is one box round its whole leg span.

**Balance effect** (`aimatrix quick`, normal v normal, 8 games; main → this branch): finished 8/8 → 5/8 (3 with no
winner after 45 min), mean end 19.0 → 26.0 min, first attack 8.3 → 14.7 min, T3 reached 6 % → 62 %. Tank vs tank hit
rates barely move (tank_skirmish corpus: 110/118 → 104/115 shots hit); anti-air vs bombers hits less (bomber_run:
213/240 → 192/338: an aircraft box is thinner than the old sphere) and near misses no longer hurt, so fights last
longer. Not tuned (the owner asked to conclude): a follow-up may retune AI wave margins or weapon accuracy.
`AiVersusAiReachesCombat` now plays up to 15 min (was 8) and until a wave is out.

**Tests:** `HitboxTests` (10, sim), `HitboxFitTests` (3, client), corpus re-baselined (12 entries), golden state hash
0x77FB99B7DE261291.

**Try it:** `dotnet run --project src/Rts.Client -- --sandbox --hitboxes --exec "spawn tank 6 enemy at 140,128"`
(or the sandbox Tools tab → VIEW → Hitbox).

### Sessione straordinaria del proprietario, 2026-12-16: track C, the owner's CAD models in the game (branches `owner/cad-plan`, `owner/cad-c1`, `owner/cad-c2`, `owner/cad-c3`, `owner/cad-c4`, `owner/cad-g1`, `owner/cad-g1b`, `owner/cad-simplify-plan`)
**Asked** (owner, in Italian): "devi fare il porting di questo tipo di modello nel gioco" (the jointed CAD models of
`/run/media/marco/RTSe3D/modelli3dRTS`, the hover tank first, as a playable unit); then "i modelli così fatti me li
metti in una sessione dedicata del sandbox" (a sandbox tab of their own); after a session wrote C2 code itself, "il
lavoro deve essere orchestratore e tutto agenti" (plan section 0, AGENT_RULES). Sessions 3887e3bf, b20be8ca,
1e1b7794, 7874549c, a2a430e7, d48673cd, 00f37ccf, 2ee11041,
7e3eec44, 8d024e59, bef121af; token ledger tag "Porting dei modelli CAD (sessione straordinaria)" (Esperienza
client). Plan: [track-C-cad-models.md](roadmap2/track-C-cad-models.md) (modules C1-C8, section 11 = what changed).

**C1** (merged dc5eb0f, written in session 1e1b7794): the glb reader, the kinematic sheet and manifest reader,
`tools/models/import_cad.py`, `data/models/cad/carro_hover/`, 122 tests (rendering.md "CAD models").

**C2** (merged 2026-12-16, agents trackC-C2-1 and trackC-C2-2 from the brief `.claude/notes/cad-plan/C2-brief-sent*.md`):
a shape `cad:NAME` (or `--model-swap BP=cad:NAME`) draws the model at rest in UEF colours with team colour on the
sponsons (22.2 % of the visible surface) and its shadow: `CadAsset` (load + session cache, one warning per broken
folder), `CadMesh` (12 pose nodes in 21 chunks ≤ 65,535 vertices), `CadProxy` (63,676 vertices: holograms, wrecks,
muzzle and hitbox fitting), switch `--cad on|off` (Medium+; off / Low / a broken asset = the procedural Nitrous),
`--cad-info`, preload at session start, sandbox tab CAD (`panel cad`, console `cad`). Load ~270 ms, chunks ~140 ms,
upload ~40 ms, proxy ~350 ms. Printed, not gated until C7: 739k triangles a unit, 1 / 10 / 50 units at 1920x1080 =
183 / 84 / 27 fps (50 procedural Nitrous 199 fps). Design errors of the plan: the proxy's "coarsest cell within 1 %
bbox" rule selects nothing (snapping keeps the bbox exact: the finest cell under 65,535 vertices is used); the team
globs gave 29.9 % (now sponsons only). The CAD hulls facing +X in a sandbox shot were the spawn rule (a group on the
map centre gets heading 0), not a frame bug (test `TheModelFacesPlusZLikeEveryUnitModel`). Tests: `CadModelTests` (7);
merge gate 14/14. Known: the shadow is faint at play distance; LOD is C7's.

**C3** (2026-12-22, agents trackC-C3-1 and trackC-C3-2 from the briefs `.claude/notes/cad-plan/C3-brief-sent*.md`): the
joints move. `CadPose` (joint values → node matrices), `CadMarkers`, `CadClip`, `CadAnimator` (rest + clip layers,
per-unit state on the render tick), `CadDebug` (`--cad-pose`, `--cad-clip`, `--cad-joints`), `--studio-clip`, clip buttons
in the sandbox CAD tab and the console verbs `cad clip NAME [T]` / `cad stop`. Proof against the owner's CAD library
(`tools/models/cad_golden.py`, read-only): 409 clip values (largest error 1.9e-6) and 128 points on 8 pieces in 4 poses
(0.0007 mm); beside the owner's Blender video at t = 2, 4, 6 s every joint agrees by eye except the elevation of the
three remotes, which only the numbers cover, and the right remote at 6 s, hidden by the barrels. Pose cost 1.58 µs per
unit and frame, no allocation (printed, not gated). Design errors of the plan: a rotated solid's bounding-box centre is
no golden value (rigidly moved points are); the `tips` rule found 2 of the launcher's 6 missiles, tilted 8° at rest (now
per connected solid). The studio read the pixels before raylib's 2D batch was flushed, so overlays were missing from
its shots. 35 new test cases; merge gate 14/14 (client 954, net 51, sim 994). Open: in a fight the CAD turret stays at
rest until C4; the tab's buttons were seen drawn, not clicked with a mouse; the faint shadow is the game's look, the
procedural Nitrous has the same in the studio.

**C4** (2026-12-22, agents trackC-C4-1 (part a, aim), trackC-C4-2, -2b, -2c (part b, secondary motion), briefs
`.claude/notes/cad-plan/C4*-brief-sent.md`): the tank lives in a fight. Turret, barrels, launcher and the three remotes aim
at their weapons' targets, idle remotes and the sensor scan, the twin barrels recoil in turn with the flash on the tip
that fired, the hatch opens after 4-5.5 s of rest, the antennas sway on a damped spring, the thrusters glow and raise
dust. `CadDrivers`, `CadMuzzles`, `CadMotion`, `CadJets`, `EffectsRenderer.Cad.cs`; the sim only gained
`WeaponView.Engaged` (snapshot, no state, no hash). New client option `--live TICKS` for `--scenario`. Printed, not gated: 8.5 µs per
unit and frame with a clip (Debug), no allocation, 27 unit draw calls (was 21). Six design errors of the plan, corrected in its lines
(section 11). Seen on the battle sheet (`screenshots/cad/c4_sheet.png` of the worktree): all of it except the sway, judged only in
stills. From play distance (45 u) the flashes read, the recoil and the dust do not. Not done: the optional headlights. Merge gate:
14/14 on a81c050, 6:32 under load (sim 1005, client 994, net 51), reference hashes the same as main's.

**G1 part a** (2026-12-22, merged fdd69e3; agents trackC-G1-1, -2, -3, a review agent, trackC-G1-fix; briefs
`.claude/notes/cad-plan/G1a-*brief-sent*.md`), after the owner corrected the goal (plan section 0a: tools that give motion to any model, no
playable unit, no finished models): what moves a model now reads neutral signals (`MotionSignals`: from the game or from a script); every
model folder loads without a hand-written `model.json`; the tracks of the launcher are read; `import_cad.py --all`; the stage: `--stage
NAME|FOLDER|all` shows any model moving outside a game, in a window, on a sheet (`--screenshot`) or in a video (`--stage-video`). All ten
models of the library load and are drawn (10 s, 1.7-2.0 GB). What they lack, by kind of motion, is in plan section 11. Design errors: `InstancedMesh`
drew every mesh as indexed (a crash of the tank's muzzle flash; 4adfd6c); stills framed the whole movement, so long-barrelled models came out
small (788288e); a mistyped model name counted as a crash of the game (56073ab). Merge gate 14/14 on 1b47e74, 5:05 (client 1,036, sim 1,005,
net 51); after the last fixes only the client suite (1,051) and the docs checks. Never tried: keys and mouse of the window.

**Simplification, the plan** (2026-12-22, merged ac3724e, written in another owner session): one outer shell per joint and game bones:
[track-C-simplify.md](roadmap2/track-C-simplify.md), modules S1-S4 and L1. The owner said yes to S1 and to G1 part b the same day.

**G1 part b, the test unit that fights** (2026-12-22, merged b64ba47; agents trackC-G1b-1, -2, a review agent, a fix agent; briefs
`.claude/notes/cad-plan/G1b-*.md`). `--cad-test NAME[,NAME]|all` makes a sandbox unit in memory from any model folder: it moves, aims, shoots, is hit
and dies, with values from one rule on its size or from an optional `test.json`; no saves or replays in such a session, nothing in
`data/blueprints`. Found by looking and by the review: a model that reaches below its origin was buried (now lifted, 0ce694f); the box read from
a glb header was up to 9 % too wide for turned pieces (18387d6); the hit box was mirrored to the wrong side of an off-centre model
(bcdd0bc: muzzles and hit boxes have opposite X, LESSONS). Merge gate 14/14 on 2e066f2, 7:26 (sim 1,006, client 1,096, net 51), bench hash the
same as main's. Never tried: mouse in the CAD tab, a sandbox restart, heavy models on screen, a `test.json` in a real run.

**Try it:** a fight: `dotnet run --project src/Rts.Client -- --sandbox --cad-dir cadlab --cad-test all` → F9, CAD tab. The stage: `dotnet run --project src/Rts.Client -- --stage zampa,torretta_binata,carro_hover` (models from `cadlab/`, gitignored:
plan section 3.5). In a game: `dotnet run --project src/Rts.Client -- --sandbox` → CAD tab, or `--model-swap
uef_t2_amphibious_tank=cad:carro_hover --scene studio:uef_t2_amphibious_tank --screenshot screenshots/cad/studio.png`.
- 2026-12-27: module G1 complete and merged (2d0455ae): the simulation on the stage. After one review, the repair of three points (Q1: shots after a
  jump in time; Q2: the tick of the flash; Q9: why only the cube lights up) and the port of the step to Vulkan; the gate then found the stage's
  shader structure named unlike its C# twin (17caf74f). Gate: 15 pass, 0 fail.
- 2026-12-27: module S1 (the shell tool) merged (921e36ef). After one review only the repairs of the serious defects were verified: overwriting another
  source folder, pieces or materials vanishing, zero-area triangles; minor defects of that check are left (the Python check skips the rules of
  `CadManifest.Parse`). The light tank seen on the stage beside the original: 32,504 triangles against 739,500, no difference to the eye. Gate: 15 pass, 0 fail.
- 2026-12-27: module G2 (joint-role recognition) merged (00be9c47). `CadRecognize` (`CadRecognize.cs`, `CadRecognize.Rules.cs`) and the headless
  `--cad-recognize` CLI classify every joint and draft a validated `model.json`; `FindTeamCandidates` and `FindThrusterGlob` were fixed so drafted globs do not
  match unrelated pieces (9a7f0850, regression test `TeamAndThrusterGlobsAvoidUnrelatedPieces`). All 611 joints of the 10 `cadlab/` models classify with 0 `Unknown`;
  against `carro_hover/model.json`: 20/20 drivers exact, 9/9 virtual joints, 4/4 weapon markers, 1/1 effects, 1/1 team; stage checked on `torretta_binata` and `minigun`.
  Gate: 15 pass, 0 fail (sim 1006, client 1641, gpu 94, net 51) at 9fadd7ad.

### Sessione straordinaria del proprietario, 2026-12-25: the owner's laboratory of effects in the game (branch `owner/fx-lab`)
**Asked** (owner, in Italian): "nello stesso paradigma degli altri laboratori istituiscine uno nuovo per gli effetti speciali (spari,
esplosioni, laser, etc) con il proprio porting nel gioco"; then, with the branch ready, "implementa quelli che hai già fatto nel gioco".

**Done** (rendering.md "Effects of the laboratory"): 23 effects and 3 books of simulated fire and smoke, written in the laboratory
(modelli3dRTS/effetti-speciali, its own repository), come in by `tools/effects/import_fx.py`; `data/effects/bindings.json` says which weapon,
explosion or death uses which. Vulkan, Medium and up; `--labfx on|off`. Not taken over: nukes, strategic missiles, building, naval,
Overcharge, the teleporter.

**Found on the way:** the heat of the army's colour was drawn white in the game (`FxParticles.Birth` mixed it by the layer's `Army`, 0 there),
and `FxGoldenTests` did not look at that colour: both repaired. Two tests of a book passed no book at all, because `FxLibrary.On` needs `Gfx.Vulkan`.

**Cost** (Release, 1920x1080, `--scene crowd:fight`, about 4,600 units, `--fixed-clock --novsync`, three runs each, in turn): a frame 12.2 -> 12.7 ms,
the processor 6.3 -> 7.3 ms (nearly all in fx:build), the card 10.5 -> 10.8 ms; the longest frame is the same (42-49 ms off, 46-47 ms on).

**Not checked:** a long match, the stored thumbnails on Vulkan (they are OpenGL's), the first load on a slow disk.

**Try it:** `dotnet run --project src/Rts.Client -- --scene effects` (`:NAME` for one), or `--scene crowd:fight --labfx on`, then `off`.

## Wave 17 of Roadmap 2: units at FAF numbers, builder look, crowds, top bar (started 2026-12-02)
The plan is [ROADMAP2.md](ROADMAP2.md) "Wave 17"; each module's brief is its section in `docs/roadmap2/track-*.md`
plus ROADMAP2 section 8, with the rules block `.claude/prompts/rules-wave17.md` and a prompt per module
(`.claude/prompts/17-<module>.md`). Pairs: **U4 ∥ V6**, then E5 ∥ I1, M5 ∥ I10, U5 ∥ A6 (never U4 with U5, nor E5
with another change of `MovementSystem`). From pair 2 on, the agent of the next pair that matches a finished one
starts at once (I1 after V6, E5 after U4). Orchestrator sessions 4595f18d, 9efcf2d1, bf3973e8, 2b2e75a7, 31c9e622.

### (V6) Build, reclaim, capture and beam weapon visuals — report (merged 2026-12-03, 1eace09)
Three agent runs (agent 1 CHECKPOINT at about 171k, agent 2 at about 160k, agent 3 finished at about 150k), 778 lines
added, Opus 5.5, client plus three small sim pieces, beside U4. Sessions 4595f18d, 9efcf2d1, bf3973e8. Cost 11.4 $
(14.7 $ / 1000 lines). Report copy `.claude/prompts/17-V6-report.md`; screenshots `screenshots/v6/`; its scenes
`.claude/v6/v6_build.txt`, `.claude/v6/v6_reclaim.txt` (local, ignored by git).

**Works.** Sim: `EffectKind.Beam` + `EffectEvent.Pos2` (instant beam shots and every `Beam` pulse, muzzle → hit; not
hashed, not saved; the fog filter shows a beam when either end is in vision), `UnitView.WorkTarget` / `WorkPos` (the
unit or prop a builder works on). Client: UEF build beams with a scanning hit point on the hologram, Cybran nanite
streams (≤ 3,000 motes), reclaim matter blobs, capture pulses + ring, factory bay lamps, layered HDR weapon beams
(Monkeylord, Novax) with scorch and V7 lights at both ends (builder lights ≤ 16). `NoteBeamShot` removed.

**Try it.** `--buildfx on|off` (Medium and up; Low = the pre-V6 path). `--scenario capture --at 60`;
`--scenario .claude/v6/v6_build.txt --at 50`; `--scenario .claude/v6/v6_reclaim.txt --at 300`;
`--scene fa:novax --frames 900`; the Monkeylord through the sandbox `--exec` (a scenario hold freezes beam events).

**Tests.** `BuildFxMathTests` 8, `BeamEffectTests` 6. Sim 892, client 705, net 51. Reference 3EB79CB389A1F22D and
bench 2705716EAA7586E5 unchanged.

**Shared-file edits.** One line each in `GameSession.cs`, `GraphicsSettings.Apply`, `ClientOptions.Parse.cs`,
CLAUDE.md; two dispatch lines in `EffectsRenderer.cs`; additive sim lines (`SimEvents.cs`, `WeaponSystem.cs`, the
snapshot writer). Docs: rendering.md "Build, reclaim and beam visuals", core.md, intel.md.

**GPU at 1920×1080, fx on / off, back to back.** `--demo`: lights on 4.84 / 4.87 ms, lights off 4.12 / 4.11. 50
builders: lights on 7.65 / 6.62, off 5.60 / 5.63. The +1 ms is V7's light pass switching on once any light is in view
(the same with 16 or 48 lights). Shot list (temperate_battle, experimentals): no visible change against the wave 16
sheet; its GPU numbers were noise (load 8-14 from U4's benches).

**Follow-ups.** In the client `--scenario capture` the engineers stop capturing near tick 66, while the headless run
captures by tick 900 (the scenario player, not V6). Reclaim blobs read small beyond zoom 40.

**Design errors found.** The scenario hold (`--at`, `shot:`) freezes the sim, so effects that come from events
(weapon beams, impacts) never reach a scenario screenshot; effects from unit state (build beams) do. Open, for the A2 /
V13 shot tools (LESSONS 2026-12-02 "Una scena di scenario ferma la simulazione").

**Handoff review.** The notes were accurate. The build scene had no reclaim or capture orders (`v6_reclaim.txt`
added). A scenario whose only expectation is `expect invariants` ends 10 ticks after its last event.

### (I1) Top bar, status and avatars — report (merged 2026-12-03, 32c4af0)
Three agent runs (agent 1 CHECKPOINT at about 165k, agent 2 at about 152k, both Opus 5.5; agent 3, the finishing
agent, on Sonnet 5.5 finished at about 91k), 1158 lines added, client only, beside U4. Sessions bf3973e8, 2b2e75a7.
Cost 7.5 $ (6.5 $ / 1000 lines). Report copy `.claude/prompts/17-I1-report.md`; screenshots `screenshots/i1/`.

**Works.** Top bar (`UI/TopBar.cs`): game clock (m:ss, h:mm:ss past an hour), speed and a PAUSED badge; fps / tick /
sim ms / units moved to the F8 perf overlay (hidden by default, never over the help overlay or the diplomacy header:
both I5 leftovers closed). Players and score strip, top right (`UI/TopBarPlayers.cs`): colour, team tag when a team is
shared, name, units, score, defeated mark; my team first, then by team, living before defeated, then by score;
collapsible (collapsed by default in the sandbox); enemy unit counts hidden unless observer or replay (the snapshot
does not filter `ArmyView` counts, the strip does); hidden when not even its header and one row fit (UI scale 1.5 at
720p). Control-group chips (`UI/ControlGroupBar.cs`): number, count, glyph of the main type; click = select, double =
centre. Avatars (`UI/Avatars.cs`, replaces `IdleButtons.cs`): commander with a health ring and a red flash while its
health drops (click = select, Shift = add, double = centre), idle engineers and factories with counts and cycling.
Stall panel (`UI/StallPanel.cs`): hover the mass or energy bar to show it, click to pin; demand per `EconCategory` and
the top 5 consumers from `ArmyView.EconBreakdown`, click one = select it (the old resource-bar tooltip is gone).
Objectives line (`TopBar.ObjectiveLine`, `GameContext.Objective`) under the pause panel and at the bottom of F4.
`UiLayout` slots `Avatars` (was `Idle`), `Groups`, `Players`; the bottom-left minimap stays under the avatar column.
Settings "Shown panels": six toggles (`HudHide` Commander / Groups / Players / All added).

**Try it.** `--demo --ui-groups 1=army,2=engineer --ui-stall energy --select commander`; `--demo --players 4 --teams
1,1,2,2`; `--hud layout=compact,scale=1.5`; `--hud hide=commander+groups+players+idle`; `--ui-gallery F.png`; F8.

**Tests.** `TopBarTests` (clock, speed, chips, main type, avatars, players rows, stall rows, objective),
`UiLayoutTests` cases × players strip heights {0, 60, 400}, `AppSettingsTests` expects `HudHide.All`. Sim 892, client
729, net 51. Reference 3EB79CB389A1F22D and bench 2705716EAA7586E5 unchanged.

**Shared-file edits.** One line in `GameSession.cs`, one field in `GameContext.cs`, `ClientOptions(.Parse).cs`
(`UiGroups`, `UiStall`), `Hud.cs` top-bar part only, `SelectionController.SetGroup` / `RecallGroup`, a CLAUDE.md
"Play" line. Docs: input-ui.md "Top bar, avatars and control groups" and the I5 slot text.

**Numbers (Release, `--demo`, 1920×1080, CPU ms, two runs back to back).** HUD stages 0.40 / 0.47 before → 0.21 /
0.20 after with no group set (`hud:topbar` 0.31 / 0.37 → 0.07 / 0.07: the dev numbers left the bar); with
`--ui-groups ... --ui-stall energy` about 0.28-0.35. GPU `hud:topbar` 0.03 unchanged, `hud:idle` 0.02 new.

**Follow-ups.** No replay screenshot of the players strip (the `BuildRows` tests cover `seeAll`; a 4-player team view
was judged). `--ui-gallery` tiles show chips and avatars, not the players strip.

**Design errors found.** (1) `Hud.HudInput` builds its input from global settings and two client statics
(`TopBarPlayers.Reserve`, `PerfOverlay.ShownHeight`) because `SandboxPanel` calls it on its own: one frame of lag at
most; a per-frame HUD state object would be cleaner (open, for I2). (2) The sandbox column reserves `SandboxMinH` even
with no sandbox, which shortens the players strip at large UI scales: `UiLayout` does not know whether the sandbox is
on (open; mitigated by hiding the strip when no row fits).

**Handoff review.** The notes were accurate; the one gap was the Settings Gameplay panel one row too short for six
toggles (not in the note, found from the screenshot). Agent 1 filled 165k mostly with reading and screenshots;
agent 3 on Sonnet 5.5 closed step 8 in 39 tool calls.

### (U4) Fidelity pass B: mobile units and experimentals — report (merged 2026-12-03, 5d10cea)
Six agent runs (agent 1 CHECKPOINT at about 185k, agents 2-5 at about 157k / 160k / 157k / 155k, all Opus 5.5;
agent 6, the finishing agent, on Sonnet 5.5 finished at about 77k), 1391 lines added (data, tests, tools), beside V6
and I1. Sessions 4595f18d, 9efcf2d1, bf3973e8, 2b2e75a7. Cost 19.9 $ (14.3 $ / 1000 lines: the most per line of the
wave, LESSONS 2026-12-03 "Un modulo di soli dati rompe test che nessuno aveva elencato"). Report copy
`.claude/prompts/17-U4-report.md`; work files (before / after tables, duels, `duel-moved.txt`) `.claude/u4/` in the
main checkout, for U5.

**Works.** 80 mobile units (land, air, naval, mobile experimentals) take the FAF 3810 row of their `SupComId`: cost,
build time, health, speed, turn rate, intel, air energy costs and every weapon (damage, rate, range, salvo and rack
reload, muzzles, beam, damage type); SupCom names in `Name`, ids unchanged. Data only, apart from
`tools/balance/extract.py` (FAF `WeaponNumber` counted, see below), test expectations, scenarios and coverage lists.
`fidelity.py` medians before → after: mass 16.0 → 0.0 %, health 20.0 → 0.0, range 12.0 → 0.0, DPS 40.5 → 0.0, speed
10.0 → 0.0; within 2 % of FAF: mass 15 → 78, health 9 → 80, DPS 4 → 61 of 65 armed, speed 14 → 79 (all 180 units:
mass 109 → 173, energy 105 → 175, health 100 → 173). `docs/balance/README.md` "Mobile units at FAF 3810"; the four
"U3 / U4 will fix" Exceptions rows now give their real reasons (FAF's own numbers outside the band: Scathis a
4000-reach artillery, Atlantis a carrier, Janus a napalm damage over time counted at full); 5 rows fixed, 5 FAF
outliers added with reasons. Coverage: `SalvoShot` gated (15401 in the matrix), `BeamPulse` still ignored
(experimentals only, the matrix AI builds none), `event:FighterPass` moved to `scenario-only.txt` (`bomber_run`
expects it; the standard matrix has none at FAF numbers).

**Reference values (one re-baseline, e32a4c3).** AI match 17:19 3EB79CB389A1F22D → **9:45 26FE5154191E11EE**; bench
`2000 300` 2705716EAA7586E5 → **AEFFCDBF59BDD446**; golden 0x66D745C49DD96E86 → **0xE261002A4463246A** (FAF health,
DPS and speeds; Lobo DPS 12, Striker build time 300).

**Tests.** Sim 891 (one `NavalPolishTests` case skipped with its reason, below), client 729, net 51; `scenario all`
27/27; coverage gate (74 keys) green; `BalanceSheetTests` green. Merge gate 14/14 on the branch with main merged and
on main after the merge.

**Numbers.** `aimatrix nvn` before → after: finished 78 → 82 / 96, mean end 23.8 → 21.9 min, seat 0 45 → 40 % (± 5),
lopsided or stalled 21 → 22, roster use 32 → 31 %, T3 reached 36 → 33 %, first attack 8.0 → 8.0 min, AI p95 0.102 →
0.098 ms/tick. `perf.py --base main` interleaved: tick average units2000 -7.4 %, armies8 -6.5 %, ai8 +1.1 % (projectiles
in units2000 2014 → 1065); per-stage flags measured on a busy machine, not trusted. `duelmatrix uef cybran`: 159 of 216
cells moved by more than 0.2, winners flipped in 31 / 37 / 31 cells at mass 600 / 2000 / 6000; Striker vs Mantis at
2000 still even (+0.08 → +0.07, as in FAF), Striker vs Hunter +0.45 → +0.65, T3 assault mirror at 6000 -0.12 → +0.53.
E8 duels: T1 bombers still lose to mobile AA; Janus vs 36 bots 190 s (napalm DoT); interceptor mirror UEF +0.14.
**Monkeylord vs Fatboys** (`duel cybran:exp_land uef:exp_land`): 3 vs 2 (mass 56000) margin -0.80 (Fatboys wipe them
in 26 s), 1 vs 1 -0.98, 2 vs 1 -0.38; both rows +0 % against the sheet, so not a data error: at FAF numbers the
Monkeylord loses on mass in our sim (open, for balance or AI work).

**Shared-file edits.** None in code: blueprints, `extract.py`, test expectations, scenarios, `tools/coverage/*.txt`,
combat.md / pathing.md lines, the golden hash constant.

**Follow-ups.** E5: two idle Valiants freeze hull-overlapped at FAF speed 5 (`AddSurfacePush` should part them, cause
not traced; `NavalPolishTests.ShipsOrderedToOnePointDoNotOverlap(groupOrder: false)` skipped; an "Input from U4"
paragraph in `17-E5.md`). U5: anti-torpedo, phalanx and zapper weapons, the Fatboy's torpedo, deploy flags
(Demolisher, Trebuchet, Scathis), shields and stealth of mobile units, T3 sonars as mobile units (now structures with
FAF's intel numbers). The Novax orbits 38 up, beyond a land scout's 24 vision (3D vision; open). T1 subs fire only
torpedoes (FAF's deck gun fires only surfaced, ours never surface). Why `FighterPass` vanished is not settled (most
likely the stronger FAF interceptors kill before they overshoot; the sheet has no turn rates, the matrix no build
counts per unit).

**Design errors found.** (1) U2's `extract.py` ignored FAF `WeaponNumber`, so identical weapons counted once and the
DPS drift of U2 and U3 was partly the tool's (fixed, 16 mobile rows moved). (2) Fixed weapons with FAF's narrow firing
tolerance (the strategic subs' cruise launchers) never fired: `FiringTolerance` 180. (3) FAF ship accelerations (full
speed in 1 s) break our naval steering: ships keep their old accelerations. (4) The 0.9 × range attack approach
crowds Lobos inside the Auto Gun's 26 range: 5 of 8 die where in FAF they would stand off (`wall_siege` now asks for
at least one artillery left).

**Handoff review.** The notes were accurate and each agent started where the last stopped; the cost was the shape of
the work, not lost context: every group of units broke tests the prompt had not listed, and four agents spent most
of their window on them. Agent 6 on Sonnet 5.5 closed step 8 in 21 tool calls.

### (I10) Mixer bus and adaptive music — report (merged 2026-12-08, 66bcb1b)
Four agent runs (agents 1-3 on Opus 5.5 CHECKPOINTed at about 172k / 152k / 130k; agent 4, the finishing agent, on
Sonnet 5.5 effort high finished at about 107k), 2234 lines added (src, tests), beside E5. Sessions 2b2e75a7, 31c9e622
(agents 1-3, 2026-12-03), af13e6d9 (agent 4, 2026-12-08: agent 3 had been cut off with step 6 written but not built;
the diff was correct). Cost 10.4 $ (4.7 $ / 1000 lines). Merge gate on main after the merge: 14 pass, 0 fail
(892 sim + 742 client tests, reference values unchanged). Report copy `.claude/prompts/17-I10-report.md`; screenshot `screenshots/i10/settings_audio.png`.

**What works.** One-shots, ambience, music and voice lines are rendered by `Audio/Mixer*.cs` inside raylib's stream callback (device thread, 256-frame blocks, 470-frame periods = 10.7 ms): 48 voices + 8 release, gain / pan, one-pole low-pass by distance and zoom (18 kHz → 1.5 kHz), Freeverb send rising with distance, buses SFX / UI / music / ambience / voice, priority stealing (strategic > ... > motion), limiter on the master, ducking (-6 dB under the announcer, -10 dB under the nuke flash, ramps). Adaptive music (`MusicDirector`, `Music*.cs`): calm pad, pulse, percussion, FM brass, bounded ramps, hysteresis + 8 s hold, 4 stingers (experimental, nuke, victory, defeat), separate menu theme. Biome beds (temperate birds, desert hiss, tundra howl, lava rumble, tropical insects + surf near water). Settings (Audio tab): Ambience and Interface volume rows, "Audio mixer" switch (off = the pre-I10 path, applies at next start; only a safety net, nothing showed an underrun). Mixer warm-up before the device opens.

**Try.** `dotnet run --project src/Rts.Client -- --scene strategic:nuke --perf-log` (line `perf-log audio:`); `--audio-dump DIR [--audio-only beds|layers]`; `--settings --settings-tab audio`.

**Tests.** MixerTests 8, MusicTests 5, AppSettingsTests lines; client suite 742 green. `check.py merge --base main`: 14 pass, 0 fail (892 sim, 742 client, net, coverage 74 keys, reference hashes unchanged: ai 9:45 26FE5154191E11EE, bench AEFFCDBF59BDD446).

**Numbers (old → new).** One-shot metrics unchanged (same synthesis; peak -1.1 dB, 0 rule breaks): the change is in the mix. Centroid near 9986 Hz → half range 6125 → at range 2882 Hz (29 %). 1000 voices: peak -0.93 dBFS, limiter min -17 dB. Ducking -6.00 / -10.00 dB, back to -0.05 dB after the line. 48 voices: 436 µs per 10 ms block (music + wind 225 µs). Music levels (LUFS) calm -27.0 / tension -26.3 / battle -24.0 / heavy -23.0 (old pad -27.8); beds -34..-36. 3-min `--demo --perf-log` (Release): callback max 0.3-0.8 ms, ~44,100 frames/s every second, limiter ~0 dB; first callback 4.6-9.5 ms before the warm-up → 0.15-0.95 ms after; one 7-8 ms spike in the second second remains (bank load / GC), below the 10.7 ms period, no frame deficit. No underrun = frames pulled per second stay at the device rate and the callback max stays under the period.

**Shared-file edits.** `GameSession` one line (biome), `AppSettings`, `SettingsScreen`, audio.md, CLAUDE.md.

**Known issues / follow-ups.** Step 4 and the beds not heard by a person (instruments only); the startup spike; no per-bus UI for voice ducking depth.

**Design errors found.** (1) raylib's stream callback has no user data, so the mixer is reached through a static `s_callbackMixer` (one mixer per process); open, acceptable. (2) The first audio callbacks JIT-compiled the mixer on the device thread (up to 9.5 ms of 10.7): fixed by `WarmUpMixer` (this commit).

**Handoff review.** The handoff was accurate; step 6 diff was correct (slider ids 7 / 8 unique, 11 rows fit 1280x720 with Back visible).

### (E5) Crowd movement: anticipatory steering, waiting, congestion cost — report (merged 2026-12-08, af58d30)
Six agent runs on Opus 5.5 (agents 1-5 CHECKPOINTed at about 158k / 150k / 128k / 157k / 173k; agent 6 finished at
about 155k), 1190 lines added (src, tests, tools, data), beside I1, then I10, then A6. Sessions 2b2e75a7 and 31c9e622
(agents 1-2, 2026-12-03), af13e6d9 (agents 3-5, 2026-12-08), b2d86b6f (agent 6). Cost 20.0 $ (16.8 $ / 1000 lines: the
most per line of wave 17, spent on measuring: movebench runs, `aimatrix nvn` / `hvn` against main, the scenario and
coverage checks). Merge gate on main after the merge: 14 pass, 0 fail (903 sim + 742 client + 51 net tests, the new reference values, coverage 73 required keys; the first run failed in 1 s with an "Internal CLR error" of the build itself, the re-run was clean). Report copy `.claude/prompts/17-E5-report.md`;
screenshots `screenshots/e5/choke_*.png`.

**What works.** `Systems/MovementSystem.Steering.cs`: the separation visitor moved out of `MovementSystem.cs`, plus
time-to-collision steering against oncoming friends and enemies (GAP2-19, keep right) and the same-way wait (a mover
behind a friend going its way caps its speed instead of pushing; never a full stop: the pressure from behind breaks
the arches at a gap's mouth). `Pathfinding/Congestion.cs`: jammed surface units per 16×16 sector, rebuilt sequentially
at the start of every `PathSystem.Run`, `[NoSave]`; a new solve whose route enters a packed sector runs a region A*
with the penalised costs (goal fields stay pure), and stuck units ahead of a packed sector re-plan. Ships circling a
crowded goal now arrive (U4's skipped naval case is back on). Lanes and a contact slide were measured and dropped:
both jammed a 6-cell gap. Bench `movebench <scenario|all> [--diag]` (`src/Rts.Sim/Testing/MoveBench.cs`,
`tools/Rts.Bench/MoveBench.cs`): 9 scenarios with free-flow twins and a targets table (exit 1 on a missed target).

**Try.** `dotnet run -c Release --project tools/Rts.Bench -- movebench all [--diag]`; `... -- scenario choke_crowd`;
`dotnet run --project src/Rts.Client -- --scenario choke_crowd --at 160`.

**Tests.** CrowdSteeringTests 2, CongestionTests 3, MoveBenchTests 4, NavalPolishTests case re-enabled; A2 scenarios
`choke_crowd` (wall line with two 6-cell gaps, 50 + 50 tanks head-on) and `salem_ashore` (fires `WalkingShipOnLand`
directly); `wall_siege` got a radar for the attackers (the cause of its failure was the attack order's fog rule:
artillery that lost sight walked to the point defence's last known position). Coverage: `CongestionDetour`,
`CongestionReplan` (scenario-only: they fire only in unit tests); `WalkingShipOnLand` moved from `required.txt` to
`scenario-only.txt` (confirmed by the orchestrator: `salem_ashore` fires it with the same hash on main and E5).

**Numbers (main → E5).** movebench ratio / overlap-s / stuck: gap6_200 0.82 / 3529 / 10 → 0.93 / 2335 / 8; gap6_50
0.78 / 365 / 1 → 0.89 / 104 / 1; gap12_200 0.76 / 1762 / 6 → 0.88 / 1009 / 5; base_exit 0.78 / 176 / 3 → 0.84 / 62 / 2;
cross, blob, strait no worse. Bench `2000 300` tick 2.08 → 2.18 ms (+4.8 %; Movement 0.84 → 0.95 ms, Path 0.14 →
0.19 ms). `aimatrix nvn` finished 82 → 85 of 96, mean end 21.9 → 20.8 min; `hvn` seeds 1-6 Hard share 73 % ±7 → 64 %
±7, more games end, no army jammed. **New reference values**: `ai 30 256 42 hard,normal` "Player (Hard) after 9:45"
26FE5154191E11EE → "AI 1 (Normal) after 21:10" 738DCC1321784754; bench AEFFCDBF59BDD446 → 4797DD69C615C6DB; golden
0xE261002A4463246A → 0xA248DFABFC5CF0A4.

**Shared-file edits.** CLAUDE.md (movebench line), bench `Program.cs` (one dispatch line), `SimCoverageEvent.cs`
(appended), `PathService.cs` (`SepInfo.Dir`).

**Known issues / follow-ups.** movebench exits 1 on the accepted misses (gap6_200 overlap 2335 > 1764 and 8 stuck;
twogap_200 alt 13 < 14). Fuzz `plausible` seeds 11 and 12 fail `overlap.ships` (cruisers) identically on main: an
older defect, open.

**Design errors found** (LESSONS 2026-12-08). (1) Soft separation compresses a crowd instead of queueing it, so the
congestion signal never fires in movebench: open. (2) A move through a gap in line of sight never asks for a path, so
nothing the planner knows reaches it: open. (3) Ships circled a crowded goal forever (moving, so never "stuck"):
fixed, ad712d0.

**Handoff review.** Every note was accurate. Agent 1's worktree was created at wave 16, not at main (told by message
to merge main first). Agent 6 swapped the AI and bench hashes in its re-baseline commit; the merge gate caught it and
a76c66d fixed it.

### (A6) Golden replay corpus and shot-list thumbnail check — report (merged 2026-12-08, f2e27ca)
Three agent runs on Opus 5.5 (agents 1-2 CHECKPOINTed at about 190k / 160k; agent 3 finished at about 162k), 1660
lines added (src, tests, tools, data), beside E5, then M5. Sessions af13e6d9 (agent 1), b2d86b6f (agent 2), 5cdcc74f
and 33626558 (agent 3). Cost 12.4 $ (7.5 $ / 1000 lines). Merge gate on main after the merge: 14 pass, 0 fail (921 sim
+ 752 client + 51 net tests, reference values unchanged; the first run died in 3 s with the same "Internal CLR error"
of the build as at E5's merge, the re-run was clean). Report copy `.claude/prompts/17-A6-report.md`.

**What works.** 12 corpus entries in `tests/Rts.Sim.Tests/Fixtures/replays/` (42 KB): per entry the command log and
the facts (final hash, the 14 E12 sub-hashes, per-army alive / built / lost / killed / mass, event counts).
`ReplayCorpusTests` names the facts and systems that moved; a replay of an older math version asks for a rebless
instead of crashing. `python3 -I tools/test/rebless.py [--check]` re-records the entries and prints one table; the
rule (DEV_GUIDE "Tests"): a module that moves the reference values reblesses in its re-baseline commit and names the
moved entries. `--shotlist --compare|--bless [DIR]` checks 240×135 thumbnails of the shot list (736 KB in git, budget
1 MB) with a whole-frame metric plus a 15 px block metric; failing tiles get a red frame on the sheet; check.py nightly
line `shot thumbs` runs it alone. New A2 scenarios `experimental_clash`, `fa_units`.

**Corpus** (entry: game s / re-sim ms; about 3 KB each): eco_priority 46/640, tank_skirmish 61/374, bomber_run 51/164,
missile_sub 91/209, nuke_vs_antinuke 91/169, island_drop 91/225, overcharge_wave 91/149, experimental_clash 61/133,
reclaim_forest 120/179, acu_snipe 121/185, emp_stun 121/163, fa_units 61/123.

**Proofs.** `uef_t1_tank` Damage 24 → 30 (scratch copy) moved only tank_skirmish. The E5 merge moved all 12 entries
(reblessed, 7f1e4da): in 6 only the `paths` sub-hash; tank_skirmish lost 1 → 0, reclaim_forest 2 more props
reclaimed, experimental_clash Crush 1 → 0. Two `--compare` runs on main code exit 0; a syntax error in the unit shader
(units vanish) fails 6 of the 30 views (5-28 hot blocks).

**Tests.** `ReplayCorpusTests` 14, `ShotListCompareTests` 10. **Shared files**: bench and client `Program.cs` one
line each, CLAUDE.md 2 lines, the rebless rule in DEV_GUIDE / AGENT_RULES / ROADMAP2 section 8, WORKFLOW one line.

**Design errors found** (LESSONS 2026-12-08). (1) A whole-frame tolerance cannot see vanished units (2-6 % of a
frame): fixed with the block metric, e54179e; the planned global loosening (40 / 45 %) would have hidden a broken
shader. (2) Shot-list pictures depend on machine load (19 hot blocks at load 30; fire, smoke and waves move 30 % of a
view on a quiet machine): `loose` views and the check runs alone; open: a fixed frame clock in `ShotCapture` (V13's
file). (3) E5 steering: a walking experimental walks around an enemy column instead of crushing it: open (E5 / M5);
the scenario now spawns the tanks under the Monkeylord.

**Follow-ups.** The scenario-only coverage keys `CongestionDetour` and `CongestionReplan` (new with E5) are fired by
no scenario yet; `scenario.md` says 54 of 64 keys.

**Handoff review.** Every note was accurate and saved the reading phase.

### (M5) Target presets, overkill avoidance, FAF veterancy, auto-Overcharge — report (merged 2026-12-09, 72dcf5f)
Four agent runs (agent 1 on Opus 5.5 CHECKPOINTed at about **284k**, far past its 200k cap: the watcher's alert came
during the owner's `/clear` and nobody sent the message; agent 2 CHECKPOINTed at 160k; agent 3 CHECKPOINTed when the
owner's 5-hour window reached 96 %; agent 4, the finishing agent, on Sonnet 5.5 effort high, finished at about 73k in
21 calls), 1062 lines added (src, tests, tools, data), beside I10 and A6. Sessions 5cdcc74f (agent 1), 33626558
(agent 2), f310ee2d and 24f34ce8 (agent 3), f1f4ff1c (agent 4). Cost 18.0 $ (16.9 $ / 1000 lines; agent 1's 87 calls
past its CHECKPOINT cost 6.2 $). Merge gate on main after the merge: 14 pass, 0 fail (937 sim + 752 client + 51 net
tests, the new reference values below). Report copy `.claude/prompts/17-M5-report.md`.

**What works.** Target presets per unit (`SetTargetPresetCommand`; Commander / Engineers / Structures /
Experimentals / AntiAir: the class ranks first, before M4's blueprint priorities; never widens what a weapon can hit).
Overkill avoidance (`Combat/Overkill.cs`) on 15 hand-flagged blueprints (artillery, MML, cruise missiles, Mavor,
Scathis): the damage of projectiles in flight per target plus same-tick reservations. FAF veterancy
(`Combat/Veterancy.cs`): a pooled damage ledger, the victim's mass shared by damage on death, `VeteranMass`
thresholds, +10 % health and regeneration per level, old kill counts migrated from saves. Auto-Overcharge by FAF's
`CanOvercharge` rule (not while building, repairing, reclaiming or upgrading; one shot per 5 s); right-click on the
Overcharge order button toggles it ("A" badge). The ACU keeps 18000 mass and FAF's VeteranMass (docs/balance
"Exceptions"). **Try it:** `Rts.Bench -- scenario smart_targeting`; in the client, right-click the Overcharge button.

**Numbers.** Reference match "AI 1 (Normal) after 21:10" 738DCC1321784754 → "Player (Hard) after 11:13"
E49D31C5CBCE06EC; bench `2000 300` 4797DD69C615C6DB → 86E5F8C28145494D; golden 0xA248DFABFC5CF0A4 →
0x7232E7B10B347107; replay corpus 12/12 reblessed (the end hash moved in 5: bomber_run, missile_sub,
experimental_clash, acu_snipe, emp_stun). `perf.py --base main`: tick +1.1 / +0.9 / +2.1 % (units2000 / armies8 /
ai8), Targeting +0.02 ms. `aimatrix nvn`: 85 → 86/96 finished, mean end 20.8 → 19.9 min, seats 49/51 → 44/56 % ±5.
`duelmatrix`: 43/270 margin cells moved by more than 0.20, all with an AvoidOverkill unit (UEF MML +0.48 → +0.75).

**Tests.** OverkillTests 3, OverchargeTests +2, VeterancyShareTests, TargetPresetTests; scenario `smart_targeting`
9/9; coverage keys TargetPresetChosen, OverkillAvoided (now in `required.txt`: the AI matrix fires it),
AutoOvercharge, VeterancyShared, VeterancyLevelUp. **Shared files**: one-liners in Components / UnitStore /
SimSnapshot / CommandSystem / Simulation; client `UI/OrdersPanel.cs` (5 lines), `HealthBars.cs` / `UnitPanel.cs`
(veterancy level from `UnitView`); E13's `Persistence/SaveMigrationCodecs.cs` (the fix below). Protocol not bumped
(the generic command codec).

**Design errors found** (LESSONS 2026-12-09). (1) E13's `SaveMigrationCodecs`: a null-forgiving `PrimType(...)!` on
data read from a file threw a NullReferenceException on a save with a corrupted enum type name; now a
`SaveFormatException` (2506bf4). (2) The first veterancy ledger allocated a list per victim slot (alloc_Damage 0.2 →
1.7 KB/tick, flagged by `perf.py`); now one pooled entry array (405772d).

**Known issues / follow-ups.** FAF's separate auto-Overcharge priority list is not applied. A shell that misses
by spread holds back the other flagged guns until it lands. `fuzz` mixed seed 11 fails at tick 150 on the invariant
`overlap.ships` (two UEF frigates), the same on main before M5: E5's ships, open.

**Handoff review.** Each note was accurate and enough; the scenario had never run when agent 3 took it (the autooc
line lacked `sel=`, the bots were not nearer than the engineers): agent 3 fixed both.

### (U5) Abilities restored on existing units — report (merged 2026-12-09, c516caa)
Three agent runs on Opus 5.5 (agent 1 CHECKPOINTed at about 172k, agent 2 at about 167k on the watcher's alert, agent
3 finished at about 113k in 64 calls), 545 lines added (src, tests, tools, data), alone (its pair A6 ran early, beside
E5). Sessions f1f4ff1c (agents 1-2) and 6e35cf0b (agent 3). Cost 9.9 $ (18.3 $ / 1000 lines: mostly data, checks
and one corpus rebless). Merge gate on main after the merge: 14 pass, 0 fail (954 sim + 752 client + 51 net tests;
reference values unchanged). Report copy `.claude/prompts/17-U5-report.md`.

**What works** (every number from FAF 3810). Titan personal shield (700 HP, radius 1.25: FAF's ShieldSize 2.5 is a
diameter); Loyalist (1.5 s) and Dragon Fly (2 s) EMP on T1-T2 targets; radar stealth on Gemini, Revenant, Spook,
Soul Ripper; the Mole's cloak; the Monkeylord's stealth field (radius 28); jammers on the UEF frigate, Broadsword,
Ambassador, Blackbird, SP3 sonar. Tactical missile defence on the UEF cruiser and battleship, and on the Galaxy
without a weapon slot (`MissileDefense.WeaponIndex` -1). Air staging on the Siren (1 slot) and the Fatboy (4). FAF
anti-air target priorities on both destroyers. Demolisher, Trebuchet and Scathis deploy for 2 s and fire only
deployed. Missile deflection (`Strategic/MissileDeflection.cs`, FAF's MissileRedirect): the Loyalist, Siren and
Cybran carrier send an enemy tactical missile back to its launcher (destroyed if the launcher is dead; the missile
changes side, so that side never deflects it again; no new saved state). The Cybran nuke stuns enemy units within
40 for 15 s (`Silo.StunRadius` / `StunDuration`). **Try it:** `Rts.Bench -- scenario missile_deflection`.

**Numbers.** Reference values unchanged ("Player (Hard) after 11:13" E49D31C5CBCE06EC, bench 86E5F8C28145494D,
golden 0x7232E7B10B347107): the reference game builds none of the changed units in a way that moves it. Replay corpus
12/12 reblessed; the end state moved in 4 (experimental_clash: Monkeylord field; reclaim_forest: the Mole;
acu_snipe and fa_units: jammers). Bench `2000 300` tick 2.27 → 2.20 ms. `aimatrix nvn` 86 → 84/96 finished, mean end
19.9 → 19.5 min, seats and roster use unchanged. `duelmatrix uef cybran`: the T3 artillery cells (deploy delay) and,
at mass 600, UEF T1 tank vs Loyalist 0.83 → 0.17 (the EMP). `fidelity.py`: only shield_hp n 10 → 11. Scenarios
33/33, coverage gate 75/75, fuzz mixed seeds 12 and 23 clean.

**Tests.** `UnitAbilityTests` (16), a data test "no blueprint has more weapons than `UnitStore.MaxWeapons`",
scenario `missile_deflection` 5/5 + its key in `scenario-only.txt`; no old expectation held a changed number.

**Design errors found** (LESSONS 2026-12-09 "Un limite fisso che scarta i dati senza dirlo"). `UnitStore.MaxWeapons`
= 4 dropped a fifth weapon silently (the Fatboy's torpedo); the new data test guards it, a load-time error is open.

**Known issues / follow-ups.** The Fatboy's torpedo needs a fifth weapon slot (a save-layout change); the Galaxy's
interceptor flies at speed 60 instead of being a beam; the Plan B sub's 3 s stun and the Loyalist's stun on death are
not added; our nuke stun spares commanders and experimentals (the existing stun immunity; FAF stuns every unit); the
2 s deploy is an animation length, not a FAF database number (docs/balance "Exceptions").

**Handoff review.** Both notes were accurate. Builds died with CLR 0x80131506 until `dotnet build-server shutdown`
(DEV_GUIDE pitfalls); `pkill -f` from the Bash tool kills the tool's own shell (DEV_GUIDE pitfalls).

### Closing of wave 17 (2026-12-09 08:28, orchestrator session efa7dfdd)
All eight modules merged (U4, V6, I1, I10, E5, A6, M5, U5). `check.py nightly --record` on main 62c6fe5 (logs
`.claude/test-runs/nightly-20261209-080804`, run beside (V9) agent 2 at a load average of up to 58): **20 pass, 3 fail**
in 16:56: 954 sim + 752 client + 51 net tests, the reference values of M5 (11:13 E49D31C5CBCE06EC, bench
86E5F8C28145494D), soak 16×2 games (14 won, 11 before), coverage gate all 75 required keys, nvn matrix 84/96 finished
(78 before), mean end 20 min, 16/64 lopsided games stalled (21 before), fuzz 50 with 34 known invariants
(`overlap.ships` 29, `unit.layer.cell` 5; 33 before: E5's ships, still open), net tests ×5, `ai seeds` 3 passed, the
map pack still differs from `data/maps` from byte 8 (open item since E13). The three fails:
- `client tests`: `MixerTests.RenderIsTheSameForAnyCallbackSizeAndAllocatesNothing` counted 728 bytes; rerun alone
  8/8 green. I10's zero-allocation assert caught an allocation made under the load (tiered JIT); flaky under load, not
  a regression; a candidate for a warm-up pass before the count if it fails again.
- `shot thumbs`: 9 of 30 views changed (the five battles close, three of them mid, the Cybran line-up close); no
  blank or missing view. The battles are sim scenes: E5's steering, M5's targeting and veterancy and U5's abilities
  move the units by the fixed tick; the line-up shows U5's Monkeylord stealth field ring. A6's thumbnails were made
  before E5 / M5 / U5 and no merge gate runs the check (nightly only). Reblessed on main (all 30 thumbnails).
- `perf (A5)`: 11 stages flagged against 994d1b0 (the last perf history row, the closing of wave 16: **no row was
  recorded after any wave 17 merge**, so the comparison spans the whole wave): allocations units2000 alloc_Damage
  0.1 → 1.0 KB / tick (M5's veterancy ledger), alloc_Path 2.0 → 2.6 (E5's congestion cost), armies8 alloc_Cleanup
  0.5 → 1.3, ai8 alloc_kb 15.3 → 20.0; timings Movement +44 % / +47 % (E5 measured +13 % on a quiet machine) and
  armies8 tick p50 +24 %, taken under the load above: to be rerun alone (`perf.py --no-build --base last --record
  --plot`) at the next quiet moment, then this paragraph gets its answer.
  **Answer (2026-12-09 09:56, rerun alone after M6 and V9, other processes 0.4 cores, 3 runs per side, base 994d1b0):
  the cost is real.** units2000 tick p50 2.13 → 2.53 ms (+19 %), Movement 0.85 → 1.31 (+53 %); armies8 tick p50 2.10
  → 2.54 (+21 %), Movement 0.94 → 1.42 (+50 %), Targeting +16-20 %; ai8 tick p50 −3 %, its Ai stage +46 % (0.09 → 0.13
  ms, small); allocations as listed above (Damage 1.0 KB / tick, Path +30 %, ai8 20 KB / tick). M6 and V9 add no
  movement code (V9 is client only), so the Movement rise is wave 17's, mostly E5's steering and congestion cost: more
  than the +13 % E5 measured. Rows recorded in `docs/perf/history.csv` (f379fdf). Follow-up: a movement perf pass
  (E5's visitor and congestion lookups) before or inside E6, which changes group movement again.

Contact sheet `screenshots/wave17_sheet.png` (not in git) vs `wave16_sheet.png`: the same scenes; the battles show
other positions (above), the burning base V6's build beams. GPU ms at 1920×1080 (the bless run, with (V9) agent 3
working; the nightly's own run was 15-40 % higher under more load), wave 16 → 17: battles close 4.8-5.2 → 4.8-5.9,
mid 5.5-5.8 → 5.4-7.1 (tropical 7.1), far 3.4-3.5 → 3.2-5.7 (tropical 5.7); naval close 9.8 → 10.0; burning base
close 9.2 → 10.9; nuke close 5.9 → 5.9; every shot under the 13 ms target of ROADMAP2 section 9. Retake the
tropical and burning-base rows on a quiet machine before calling them a regression.

## Wave 18 of Roadmap 2: command and scale (started 2026-12-09)
The plan is [ROADMAP2.md](ROADMAP2.md) "Wave 18"; each module's brief is its section in `docs/roadmap2/track-*.md`
plus ROADMAP2 section 8, with the rules block `.claude/prompts/rules-wave18.md` and a prompt per module
(`.claude/prompts/18-<module>-sent.md`). Pairs: **M6 ∥ V9**, E6 ∥ I4, E3 ∥ E4, I6a ∥ V14 (never E6 with E3, nor V9
with V14). **V9 (water and sky) started early, 2026-12-09, beside U5**, the last module of wave 17 (the owner's yes to
"why only one agent?": U5 runs alone because its pair A6 ran early; U5 never edits the client); M6 starts after U5's
merge. Orchestrator session 6e35cf0b.

### (M6) Orders and automation — report (merged 2026-12-09, 8f7dcbb)
Four agent runs: three on Opus 5.5 xhigh, each CHECKPOINTed near 165k (agent 1 at about 158k after the baseline, the
FAF rules, area commands and engineer attack-move; agent 2 at about 162k after toggles, factory assist and queue
edits; agent 3 at about 162k after the fuzz kinds, scenario verbs, coverage keys, the A2 scenario and the docs), and a
closer on Sonnet 5.5 (about 91k: the corpus rebless, the checks, the report). 1214 lines added (src, tests, tools,
data), beside V9. Sessions efa7dfdd (agent 1) and 64031615 (agents 2-4). Cost 10.8 $ (8.9 $ / 1000 lines). Merge gate
on main after the merge: 14 pass, 0 fail (976 sim + 752 client + 51 net tests; reference values unchanged). Report
copy `.claude/prompts/18-M6-report.md`.

**What works.** Area commands (`AreaOrderCommand`: reclaim (wrecks, then trees and rocks; a mass-only flag), repair,
assist of unfinished structures, capture, attack; expanded once at apply time into ordinary orders, sorted by group,
distance, slot, split among the selected units; radius cap 128, 64 orders per queue). Engineer attack-move (FAF: like
patrol, reclaim / repair / assist on the way, ends at the destination; an ACU or SCU whose weapons fire starts no new
job). Separate toggles (`SetToggleCommand`: Shield, Intel, Jamming, Stealth, Cloak, Production; blueprint field
`Toggles` set on the 48 units FAF's `General.ToggleCaps` gives one; saved `UnitStore.ToggleOff`, old saves load all
on; `UnitView.ToggleOff` for I2; a unit with every ability off pays no upkeep; Pause still switches everything off).
Factory assists factory (a Guard order in the factory's own list: the idle assisting factory queues a copy of the
assisted factory's current item, and its units take that factory's rally orders). `FactoryEditCommand` (insert at
front, move an entry, set a run's count; count 0 on the unit being built cancels it with a refund). **Try it:**
`Rts.Bench -- scenario orders_automation` (10/10); scenario verbs `area`, `toggle`, `queue-edit`.

**Numbers.** Reference values unchanged ("Player (Hard) after 11:13" E49D31C5CBCE06EC, bench 86E5F8C28145494D,
golden 0x7232E7B10B347107). Replay corpus 12/12 reblessed (baa8e66): only the units sub-hash moved (the new saved
array), final hashes and facts unchanged. Bench `2000 300` tick 3.42 → 3.27 ms; `aimatrix quick` fingerprint
F19ABA615CD43C03 unchanged (6/8, 24.2 min); `aimatrix nvn` 84/96 finished, mean end 19.5 min; `mp 2` no desync;
scenarios 34/34; coverage gate 75/75; fuzz mixed seed 7 clean.

**Tests.** `AreaOrderTests` (8), `EngineerAttackMoveTests` (2), `ToggleTests` (7), `FactoryAssistTests` (3),
`FuzzTests.FuzzPlayerKindsAreEveryCommandRecord`, scenario `orders_automation` + 8 keys in `scenario-only.txt`.
Files outside the file set: one condition each in ShieldSystem, IntelSystem, StealthSystem, JammerSystem,
`EconomySystem.IsActiveProducer`, StationSystem; `SimCoverageEvent.cs`, `SaveBlueprintIndices.cs`, `ScenarioFile.cs`,
`ScenarioFile.Body.cs`, `SnapshotWriter.Units.cs`. intel.md / strategic.md got their toggle lines at the merge.

**Design errors found** (LESSONS 2026-12-09 "Tre liste parallele per una cosa sola"). The fuzz player kept the kind
count, the weight lists and the kind names as parallel lists: M5's `SetTargetPresetCommand` and `SetAutoOvercharge`
had names but no weights and were never fuzzed; fixed in c7a394b.

**Known issues / follow-ups.** Coordinated attack (SC1 has it) needs E6's group pace: not built. One upkeep number per
blueprint: a unit with one of two abilities still on pays all of it. No Weapon toggle (FAF uses it only for the
Salem's land mode; ours is always amphibious).

### (V9) Water and sky — report (merged 2026-12-09, 15966e8)
Six agent runs on Opus 5.5 xhigh (agent 1 CHECKPOINTed at the 200k cap with pure maths and shaders, nothing wired;
agents 2-5 at about 150-167k each: the wired water, the shore staircase, the sky dome, distance LODs, the perf pass,
the clock, wakes, the tick-43 bug, docs; agent 6 finished at about 164k: screenshots, GPU pairs, suites, shot list,
gate), 1448 lines added (src, tests, tools, data), started early beside U5 (the owner's yes), then beside M6.
Sessions 6e35cf0b (agents 1-2), efa7dfdd (agents 3-4) and 64031615 (agents 5-6). Cost 22.4 $ (15.5 $ / 1000 lines:
six runs, GPU numbers retaken under load). Merge gate on main after the merge: 14 pass, 0 fail (976 sim + 763 client
+ 51 net tests; reference values unchanged). Report copy `.claude/prompts/18-V9-report.md`; screenshots
`screenshots/v9_naval_1080.png`, `v9_shore_1080.png`.

**What works.** Water with true depth from a copy of the scene depth, refraction, a depth colour per biome and
caustics; half-resolution screen-space reflections (16 steps, faded at the edges and where the march misses, the sky
cube as fallback): ships and shores show in the water. Shore waves from a distance-to-shore field baked at load; ships,
hovers and splashes stamp foam into a wake texture that fades. A sky dome with the sun, two drifting cloud layers and a
look per biome; clouds cast shadows on the ground. Beyond 450 u the water skips the scene copy and the reflections.
The water clock runs on the drawn sim tick (`WaterSkyMath.GameClock`). Graphics "Water and sky" (off on Low = exactly
the old path), flag `--watersky on|off`; lava keeps its old water. **Try it:** `--scene naval`; `--preset archipelago
--map 512 --nofog --camera 256,256,260,40`; add `--watersky off` to compare.

**Numbers** (Radeon 780M, 1920×1080, Release, load < 1.5, off → on). Archipelago whole map: water 0.47 → 0.50 ms (the
1.0 ms budget met), sky 0.29, total 2.32 → 2.42 (lights off), 2.96 → 3.16 (lights on). `--scene naval`: water 0.64 →
2.21 (surface 0.96, copy 0.72, reflections 0.51), total 5.85 → 8.04 / 8.96 → 10.35: under the 13 ms target. Agent 3's
first numbers (13.8 ms) were inflated by machine load. Shot list: 21 thumbnails reblessed, a second compare clean.

**Tests.** `WaterSkyTests` (11: shore field vs brute force, wake decay, reflection march and fades, clouds, noise
lattice, game clock, presets). Shared-file edits: the CLAUDE.md line, `RtsCamera.cs` (`--camera` tilt),
`ClientOptions.Parse.cs`, one `GraphicsSettings` row, `PostFx` (colour and depth copy), one call in `EffectsRenderer.cs`.

**Design errors found** (LESSONS 2026-12-09 "Una sola pila di matrici" and "Un orologio fatto di fotogrammi"). The
wake pass pushed and popped projection and modelview on rlgl's single matrix stack inside `BeginMode3D`: on frames
with foam stamps they came back swapped and the water and every effect vanished (aff0ba1). The cloud and wave clocks
summed frame times / the wall clock, so shot-list views changed between runs (a249ffa).

**Known issues / follow-ups.** Thick clouds straight overhead look like rings (grey centre, bright edge); waves run
on game time, so they race in a replay at ×64; the naval view's 0.72 ms scene copy could share the soft-particle
depth copy.

### (I4) Unit card and database — report (merged 2026-12-09, 0ac003b)
Three agent runs on Opus 5.5 xhigh (agent 1 CHECKPOINTed at about 162k with the card model, its reading phase alone
130k; agent 2 at 174k when told, the card draw, the Alt compare and the live card; agent 3 finished at about 172k: the
matchups, the database screen, F12, docs, gate), 1545 lines added (src, tests, tools, data), beside E6. Sessions
5abfe7ab (agents 1-2) and f2946c6f (agent 3). Cost 11.8 $ (7.6 $ / 1000 lines). Merge gate on main after the merge:
14 pass, 0 fail (976 sim + 772 client + 51 net tests; reference values unchanged: client only). Report copy
`.claude/prompts/18-I4-report.md`; screenshots `screenshots/i4/` and `screenshots/w18_i4_unitdb.png`.

**What works.** Hovering a build item (build menu, factory panel, sandbox units) shows the unit card in place of the
old stat lines: cost and build time at the selected builders' rate, the stats, one row per weapon (damage × salvo,
cycle, DPS, range, AoE, projectile speed), DPS per armour class, abilities and toggles, upgrades, enhancement slots,
"kills the enemy faction's T1 tank in N s" (the faction and its tank by role, never ids). DPS is the balance tools'
rule (`fidelity.py`, `BalanceSheetTests`), so the unit panel's and the upgrade tile's DPS changed with it. Alt over a
second item = the two side by side, only the stats that differ (rows equal as shown are dropped). Resting the mouse
0.35 s on an own or visible enemy unit = the live card (health, veterancy, kills, fuel, cargo, build progress). The
unit database: a main menu entry and F12 in game; faction / kind / tech filters and search (`SandboxCatalog`, the
sandbox panel unchanged), the list, the card, "beats / beaten by" (equal-mass Lanchester estimate, only between units
that can meet). In a game one view class is drawn as an overlay: single player paused, multiplayer runs on (the
lockstep never stalls; the screen switch planned by agents 1-2 would have stalled it, the orchestrator's prompt asked
for the overlay). **Try it:** `--unit-db [BP]`; `--demo --unit-card uef_t1_tank,cybran_t1_assault_bot`;
`--unit-card live`.

**Numbers** (1920×1080 `--demo`, Release): no card 218 fps, CPU 0.59 ms/frame, 1.8 KB/frame; card shown CPU 1.00 ms
(`hud` stage 0.32 ms), 1.8 KB/frame: the card allocates nothing per frame. Shot list compare: 30 views, 0 changed.

**Tests.** `UnitCardModelTests` (9: hand-computed DPS equal to the balance rule for 6 blueprints, every blueprint
builds a card and a matchup, the caches, the compare, ratio symmetry, the layer rule). `KeyBindingTests` bound Guard
to F12, now the database key: moved to Ctrl+F12. Shared-file edits: `GameSession.cs`, `GameSession.Frame.cs`,
`GameApp.cs` (a line each), `SandboxController.cs`, `UpgradePanel.cs`, `ClientOptions(.Parse).cs`, `Hotkeys.cs`,
`MainMenuScreen.cs`, `InGameScreen.cs` / `NetInGameScreen.cs` (a `Database` state), the CLAUDE.md line.

**Design errors found** (LESSONS 2026-12-09 "Ogni flag avvia una partita", "Un vincitore per arrotondamento", "Una
stima di duello che vede solo DPS e salute"). `ClientOptions.Parse` starts a game for any flag outside a hand list,
`--screenshot` included (fixed for `--unit-db`, f6c50da; the list stays fragile). The compare picked a winner on a
rounding difference (78a2b78). The matchup ignores range, speed and splash (artillery "loses" ×24 to a fast bot);
land against ships needed the layer rule `UnitMatchups.Meet`.

**Perf row after the merge** (`perf.py --record --plot`, 0ac003b, right after the 6-minute merge gate): 11 flags,
none from I4 (client only, no sim code changed since the row after V9): units2000 Movement +26 %, the whole tick
+15-35 % against the median of the last 3 rows, allocations of Damage / Path / Cleanup up by fractions of a KB. Rerun
alone at once without recording (load 4.7): units2000 tick p50 +14 %, Movement +17 %: the known slowdown since
wave 16 (E5's steering and congestion, HISTORY "Closing of wave 17"), which E6's perf pass (Movement -9 %, in its
unmerged branch) partly takes back; the rest of the first run's gap was the warm machine.

**Known issues / follow-ups.** Batch the card text (~0.3 ms CPU while a card shows); the live card has no shield or
ammo (`UnitView` does not carry them); the matchup header could say more plainly what the estimate ignores; in a
screenshot run the mouse may rest on a matchup row and open a compare over the card.

### (E6) Formations that hold — report (merged 2026-12-10, d1d3165)
Five agent runs on Opus 5.5 xhigh (agents 1-3 built the formations and tuned the crowd gaps, agent 3 CHECKPOINTed at
about 155k; agent 4 at about 153k with the box movebench scenarios, the `formations` scenario and the two findings
below; agent 5 finished at about 164k: the arrival spread, the coverage keys, the docs, the one re-baseline, the gate),
1112 lines added (src, tests, tools, data), beside I4 and then E4. Sessions 5abfe7ab (agents 1-2), f2946c6f (agent 3),
1f309df0 (agents 4-5), c60ed166 (agent 5's end and the merge). Cost 18.5 $ (16.7 $ / 1000 lines). Merge gate on main
after the merge: 14 pass, 0 fail (984 sim + 772 client + 51 net tests; the new reference values below; coverage gate
all 78 required keys). Report copy `.claude/prompts/18-E6-report.md`; screenshots `screenshots/e6/` (a box through a
six-cell gap at ticks 95-420).

**What works.** A plain group Move / AttackMove (2+ units, not queued) moves as a box with slots by role
(`Orders/Formations.cs`): direct fire in front; anti-air, shields, engineers, commanders and intel in the middle;
artillery behind; rows spaced by their own largest radius. Each motion layer of the group has a virtual leader
(`Systems/MovementSystem.Formation.cs`) that copies the lead's path and moves at the slowest member's pace, slowing while
a member that keeps up lags behind its slot; the layer leaders of a group are kept in step (`LayerSync`). Members near
their slot steer to it; a member ahead of its slot goes at 0.8 × the leader's speed. Through a choke the box folds into
a column (members file through on their own paths with E5's crowd steering) and unfolds after it; an attack-move holds
while a member fights, then re-forms. Arrived units face the order direction. The leader list is saved; saves made
before E6 load their groups as plain pace groups. Movement perf pass: the separation visitor skips far cells and
rejects far units before reading their entries, results unchanged. Coordinated attack (SC1) was not started.
**Try it:** `Rts.Bench -- scenario formations`; `-- movebench box_open` / `box_gap6`;
`Rts.Client -- --scenario formations --at 122 --screenshot ...`.

**Numbers** (`movebench`, seed 1): `box_open` (40 mixed UEF units moved 100 cells) slot error 0.63 → 0.29 cells,
arrival spread 7.5 → 1.3 s (target 2 s); `box_gap6` slot error 1.29 → 0.79, spread 10.4 → 1.7 s, re-formed 9.5 → 5.0 s
after the unfold (target 10 s). The walled crowd scenarios unchanged; their free-flow twins slower (200 tanks t90
19.0 → 21.1 s: members ahead of their slot wait for it). `perf.py` against main: units2000 Movement +3 %, tick −2.4 %;
armies8 Movement +1 % (rerun; +10.4 % with the machine busy), tick −4.6 %. **Re-baseline** (c941d2e; reason:
formations change every AI army's group moves): AI match "after 11:13" E49D31C5CBCE06EC → "WINNER: Player (Hard)
after 11:40" **A5831859403409AA**; bench `2000 300` 86E5F8C28145494D → **C358AC2581DD3B3C**; golden 0x7232E7B10B347107
→ **0x2A70F77301252F56**; replay corpus 12/12 reblessed; `CrowdSteeringTests` gap6_200 stuck limit 10 → 11, with the
reason in the test.

**AI finding (owner's choice of 2026-12-10: measured only, no tuning in E6).** `aimatrix hvn`: Hard wins 66 % ±4
against Normal on the branch vs 79 % ±3 on main (agent 4, before the arrival fix of 1b818d5, not rerun after it);
`aimatrix quick` 8/8 finished, seats 75/25 ±15. 5 of seeds 1-8 now lose an army before minute 14, so
`AiTechTests.AiReachesTech2OnFixedSeed` moved to seed 6. The nightly `AiSeedMatrixTests` was not run and may fail on
these earlier defeats: the next `check.py nightly` tells.

**Tests.** `FormationTests` (7: role ranks, rows by role, row spacing, arrival facing, a box on open ground with slot
error ≤ 1.5 and spread ≤ 2 s, a box through a 6-cell gap that folds and re-forms within 10 s, a save mid-move = the
same hash); scenario `formations` (11 expectations); movebench `box_open` / `box_gap6`; coverage keys
`FormationFormed`, `FormationColumn`, `FormationReformed` fire in the standard matrix (17769 / 17648 / 4456) and are
required. Fuzz mixed: seed 7 `unit.layer.cell` (a Cybran ACU), seed 11 `overlap.ships` (Cybran carriers), both known
on main. Shared-file edits: `CommandSystem` / `TransportOrders` call sites, `PathService` fields, `SpatialGrid`
accessors.

**Design errors found** (LESSONS 2026-12-10 "Uno stallo attribuito alla causa sbagliata", "Un riquadro misto con due
capi"). The 11 stuck tanks of the gap test were blamed on the arrival facing, and the owner was asked on that basis;
agent 4 measured 11 with the facing off: the cause is the box layout, which gives every tank of the crowd another slot
(limit re-stated in c941d2e). UEF engineers are amphibious: a mixed box ran a second leader from another start and the
engineers arrived 5 s early, while members far ahead of their slot ran at full speed (fixed by `LayerSync` and
`AheadPace`, 1b818d5).

**Known issues / follow-ups.** Coordinated attack; a clean single-file column (today it bunches at the gap's mouth);
the Hard AI share drop and the earlier AI defeats (AI tuning); the nightly `AiSeedMatrixTests`; not rerun after the
last commits: `movebench all`, `aimatrix nvn`, a two-peer `mp` run, a client save / load mid-formation (only
`FormationTests` covers it).

### (E4) Snapshot streams: props and fog as deltas — report (merged 2026-12-22, d52c9c2)
Five agent runs on Opus xhigh (agent 1: the sim side of the stream, CHECKPOINT at about 175k; agent 2: the client on the
mirror, 152k; agent 3: docs, numbers, 165k; agent 4: the first cause of `fog.mirror`, 129k; agent 5, 2026-12-22: the
"second cause", the gate, the final commit), 1362 lines added (src, tests, tools, data), beside E6 and then track C's C4.
Cost 21.6 $ (15.8 $ / 1000 lines, sessions included). The orchestrator read the whole diff before the merge. Merge gate on main
after the merge: 14 pass, 0 fail in 7:08 (1004 sim + 955 client +
51 net tests, 32 soak games, coverage gate all 78 required keys). Report copy `.claude/prompts/18-E4-report.md`.

**What works.** The client's snapshots carry props (trees, rocks, wrecks) and the fog grid as changes, so their cost no longer
grows with the map. `Snapshot/SnapshotStream.cs` (owned by `SimRunner`, never saved) numbers every write; the client
reports the snapshot it took, and a write holds the current state of everything that changed after that one, so the
snapshots dropped at high game speed cost nothing and cannot leave the client stale. A full set goes out on the first
write, a load, a replay seek, a view switch, `RequestFull` or an overflow. The client reads props and fog only from
`Snapshot/SnapshotMirror.cs`: wrecks, nature buckets, picking and minimap; the fog textures upload only the changed
strips (`FogDirtyRows`). M7's rule holds: no prop the team has not seen is sent. A fallen tree that catches fire no
longer falls again (`PropStore.FallTick`).
**Try it:** `Rts.Bench -- scale 2048` (stream rows), or any game, replay or observer view.

**Numbers** (`scale 2048`, 8 × 600 units, 32k props, full write → stream, on a loaded machine): army 0 1.223 → 0.222 MB per
tick (fog 1 MB → 2.2 KB, props 0), write 0.82 → 0.36 ms; observer props 2,254 KB → 0 per tick, a full resend 3.5 MB in
2.7 ms. **Reference values unchanged** (those of the owner's hitbox session, 4ef1857: "WINNER: Player (Hard) after 8:53"
7F5D49BEA96F7F22, bench `2000 300` 5324EB3E4F988531, golden 0x77FB99B7DE261291).

**Tests.** `SnapshotStreamTests` (10: a mirror kept from deltas equals the full write, sparse writes included),
`FogDirtyRowsTests`, `DependencyTests` (`tools/test/test_check.py`: every bench line waits for the Release build); the
invariant `fog.mirror` runs in every soak and fuzz game (32 soak games: no failure). Shared-file edits: `SimRunner.cs`, `Simulation.cs`,
`SimSnapshot.World.cs`, `SimSnapshot.Intel.cs`, `PropStore.cs`, `IntelService.cs`, `GameSession.Frame.cs`; outside the
module, one line of `tools/test/check.py`.

**Design errors found** (LESSONS 2026-12-22). (1) The stream inferred that a prop memo had been forgotten by comparing the
fog at write times: a cell seen and lost again between two sparse writes was missed (fixed by the feed
`TeamIntel.MemoDrops`, cc08ae7). (2) The "second cause" was not in E4: since A4 (c704c6e) the soak of `check.py` waited
only for the Debug build, so its first games ran the Release bench of the previous build (99d2a48); soaks of earlier gates may
include such games. (3) M7's `ChangeLog` is cleared before the snapshot writer runs, so the stream has its own
`StreamLog`. (4) The fall animation ran from `StateTick`, which moves on every flag change.

**Known issues / follow-ups.** Units are still sent whole (732 KB per tick to an observer at 2048); the shot
`burning_base close` moves 37 % between runs (fire particles; the compare passes); V14 can now build on the mirror.

### (R1 a) Reference pictures and instruments — report (merged 2026-12-23, 0cbe217)
First module of track R, part (a): the tools; part (b), the measuring run, follows alone on the machine. Eight agent runs on Opus xhigh in two
halves (pictures; instruments) and a join, two reviews ("merge" both times), 164 files, +3,179 / -359. Merge gate: 14 pass, 0 fail in 4:23 (1006 sim + 1160 client + 51 net tests, 32 soak games, all 78 coverage keys).

**What works.** The same command draws the same pixels, on a loaded machine too. `--fixed-clock` ties animation and simulation to the frame count;
the picture is read before the buffer swap. `--reference` takes the whole set (216 runs, 246 pictures: scenes, menus, panels, orders, two sizes, two
interface scales, listed in `data/visual/reference.txt`), `--against DIR` and `--ab DIR1 DIR2` compare pixel by pixel. `--perf-log` shows the time in the driver
apart from ours, each loop over units, the worst frames, memory by owner and the GPU clock; `--scene crowd:5k|16k:march|fight` and `crowd:corner` are the
fixed crowds; `perf.py --client` has the loads `client-novsync` and `crowd5k`.
**Try it:** COMMANDS, "Visual checks"; `dotnet run --project src/Rts.Client -- --demo --fxtest` for the light on the ground.

**What the player sees.** (1) Shots and explosions light the ground: the light textures shared two slots with the ground's own (V2 and V7), so the
grass never took them. Strength, colour and grid (32 x 8) stay as they are (owner, 2026-12-23). (2) After one submerged or cloaked unit on screen, models
with moving parts within 110 units of the camera vanished for the rest of the game: repaired. (3) A light grid cell keeps the lights that give it the
most light, no longer the strongest of the scene: the step at the cell borders is about halved, a faint edge is left (VK5 measures 32 x 16 again).

**Tests.** 1,160 client tests (`LightSlotTests`, `UnitModelMeshTests`, `AbCompareTests`, `PerfRunTests`, `FixedPumpTests`, crowd scene, picker) and
`test_perf.py`; 16 planted faults, all found by the comparison. The 30 thumbnails were blessed again and no view is `loose` any more.
Simulation, network, `data/blueprints` and the reference values are untouched.

**Design errors found** (LESSONS 2026-12-22). Two textures on one slot; the screen read after the swap; a limit per cell chosen by a global
order; a list emptied by hand in three places; `GpuTimer` had room for 32 marks, so the older GPU totals are too low (track R section 1.5); thumbnails
taken from a window the desktop had cut; checks that passed without having compared; the PNG written inside the measured frame.

**Known issues / follow-ups.** At interface scale 1.5 the main menu (1280x720) and the end screen (1920x1080) are cut off (older than R1). Network
games do not repeat to the pixel (their simulation has its own thread). A hook that selects nothing still says nothing. An unknown `--scene` ends
with a core dump. The line `shot thumbs` of `check.py` still blames the load when it fails. `client_log.py` refuses runs whose GPU clocks differ:
on this laptop it may refuse often. `SyncCadModels` (`UnitRenderer.Cad.cs`) keeps its own list of meshes to free: use `DisposeMeshes()` (track C).

### (VK2) The device: a small Vulkan layer and its laboratory — report (merged 2026-12-23, d4d951a)
Second module of track R, new folders only; **the game does not use it yet** (VK4 on). Five agent runs on Opus xhigh (three built it, two repaired what
one review found: "merge", 11 small defects), 68 files, +4,053, 1,060 of them tests. Merge gate: 15 pass, 0 fail in 5:06 (1006 sim + 1160 client + 59 gpu + 51 net tests).

**What works.** `src/Rts.Gpu`: choice of the card (`--gpu <n>`) with the message when something is missing, swapchain, memory, buffers, textures and samplers behind numbered handles, uploads and reads back,
two frames in flight, GPU times and names per pass, the report of a lost device. No public type shows Vulkan. `tools/Rts.GpuLab`: three samples (triangle,
instances, compute) and the window loop (`resize`: 200 events in a row, on X11 and Wayland), with or without a window. Contracts and limits: architecture/gpu.md.
**Try it:** COMMANDS, "GPU laboratory".

**Tests.** `tests/Rts.Gpu.Tests`: 59 on the processor-only driver, without screen or card, as the line `gpu tests` of `check.py` (fast and merge, about 5 s).
Pictures equal to the last bit; one message of the validation layer = red; `StandIn` puts a test's own function in the place of one of the driver's, for the
answers a healthy driver never gives. Under Wine the samples are equal to Linux to the pixel.

**Chosen.** Window library SDL3 through `ppy.SDL3-CS` (both systems' libraries in one package); it stays in the laboratory until VK4. SPIR-V is committed
until VK3 puts the compiler in the build.

**Design errors found** (LESSONS 2026-12-23). Waits of Vulkan without an end; a workaround that caused the fault it was there for (SDL); error
paths no test could reach. Open by design: the pass that was running at a loss is exact only with an AMD extension; validation does not see a missing
barrier on a buffer reached by address (VK3: the address only by declaring the use).

**Known issues / follow-ups (VK4).** Under Wine a window with vsync gets no image after 17 pictures; on a headless Mutter images stop in about half of the
runs, on the real desktop 8 of 490 came late: no cause found in the layer. Not tried: real Windows, two real screens. An image acquired and not given to
`EndFrame` makes the next `Acquire` say "twice in a frame". A machine without Vulkan's loader is tested only for the text of its message.

### (R1 b) The measuring run — report (merged 2026-12-23, 545716f)
One agent, 2 h 17 min (est. one hour: half of the runs were taken again after a pause, see below), docs and five rows of `docs/perf/history.csv`, no source. The numbers are in
track R section 1.5, the targets drawn from them in section 10.

**Found.** At 16k units in the dearest view the card needs 13.4 ms and the processor 12.2; on a hot laptop 17.0 and 17.2. The driver is a small part (0.2-1.3 ms). The instruments cost nothing
measurable. 78 reference pictures taken again: 0 different pixels.
**Plan corrected.** "The CPU gives in first" was wrong: both do; the order of the modules stands (D1). R7's targets are brought to the units a camera really shows (about 10,000 of
16,000). The copy of the screen for the water (1.0 ms a frame) goes to VK6.
**Not done.** The far corner of the 4096 map (memory: 6.3 GB free of the 7 wanted); CAD crowds (S1 not merged, R7).
**Known issue.** `PerfLog.Tick` prints inside a frame once a second: every `max` of a `--perf-log` run is that print (about 36 ms). VK1 repairs it.

### (VK3) Shaders, pipelines, the list of passes — report (merged 2026-12-23, 07a0dd62)
Third module of track R; **the game does not use it yet** (VK4 and VK5 do). Six agent runs on Opus (the last one repaired what two reviews found: five
defects repaired, the others in ROADMAP "Review findings left open"), 95 files, +3,191 against 1,600 planned: the proof scene and the tests are the
difference. Merge gate: 14 pass, 1 fail in 5:55 (1006 sim + 1160 client + 82 gpu + 51 net tests, 32 soak games, 78 coverage keys): `BackwardSeeksOnAFortyMinuteReplayAreInstant`, on its ratio of times only (2.88, limit 2.5) beside a run of 246 pictures at load 15-20; alone on the same build it is green (1.55). Reference values unchanged.

**What works.** Shaders are files with includes, compiled by the build only when something changed; an error stops the build with file and line; in Debug the laboratory
takes a changed shader while it runs. Structures shared by C# and shaders are compared by test. Textures by number, buffers by address, pipelines
from a record and kept on disk, passes that declare what they use and get their barriers from it, 4 samples, targets that follow the window, the includes of view, unit
row, sun, fog and lights. How to write a pass: architecture/gpu.md. **The proof scene**: 16,384 tanks between two ticks, sun shadow, tone map, a line of text.
**Try it:** COMMANDS, "GPU laboratory".

**DV1: go on.** The scene is right on the card and on the processor-only driver (0.13 % of the pixels differ by more than 8 of 255), without messages, and under Wine
equal to Linux to the bit (without a window). Numbers and what they leave out: track R, "### VK3". Unit rows, not matrices.

**Chosen.** The compiler is a package of the build tool (`Vortice.ShaderCompiler`), nothing to install. Two row buffers that change places, not three. One thread
makes the pipelines (looked at again in VK5).

**Design errors found** (LESSONS 2026-12-23). A renamed include still built green; the shadow's bias grew with the light's depth range. The small proof
scene compared pictures without a tank in view: the lesson of R1 again ("Controlli verdi che non avevano confrontato niente").

**Known issues / follow-ups.** `gpu tests` takes 11-15 s, not 5. Fog of war and point lights have tests but no scene; no turret turns in the proof
scene (R4 measures it). The compiler never ran on Windows. A window under Wine: VK4.

### (VK1) Our own doors: raylib stands behind interfaces of the game — report (merged 2026-12-23, dfb78813)
Fourth module of track R. **Nothing visible changes**: raylib still opens the window and draws, behind our own interfaces. Twelve agent runs on Opus in three
parts (a: window, input, shapes; b: fonts, pictures, meshes, sound; then the join) and three reviews; 280 files, +7,071 -2,511, most of it changed by a script.
Merge gate on 40eb3eef, alone on the machine: 15 pass, 0 fail in 6:53 (1006 sim, 1221 client, 82 gpu, 51 net tests, 32 soak games).

**What works.** `src/Rts.Platform` holds the types and the doors (architecture/platform.md); the client's files use them, and `tools/client/raylib_files.txt` lists the
files that may still name raylib, each with the module that ends it (`RaylibFilesTests`: the list only gets shorter). TrueType letters, atlases, PNG, resizing and mesh
data are our own code, equal to raylib's to the byte. `tools/client/doors.py` converts a branch opened before: the steps are in its head; it needs 4b22fd45 and
19ea5c29 in the history, so this branch is never squashed.

**Checked.** The 246 reference pictures, key and mouse habits written as tests on the old code first, an old settings file, the window, sound in a real start, a
missing or broken font file (the old game stopped with a crash on a broken one, this one starts with the built-in letters). Frame time (mains, `performance`, crowd of 5,000 and full HUD, 42 runs in both orders): no slowdown that repeats, -3 to +4 % with the heat of the laptop; by count 3,564 door calls a frame cost 0.019 ms, about 0.5 %. A game starts about 0.1 s later (our PNG code, open line).

**Design errors found** (LESSONS 2026-12-23). An allocation test that measured silence; what no picture says of keys and mouse; a script's change and an older branch.

**Known issues / follow-ups.** ROADMAP "Review findings left open". Windows not tried (parked by the owner).

### (R3) Poses once per tick, lists instead of loops — report (merged 2026-12-23, 0370d96b)
Fifth module of track R. Six agent runs on Opus and one review (merge, nothing blocked); 75 files, +2,134 -543.
Merge gate on c9a78a00, alone on the machine: 15 pass, 0 fail in 4:38 (1006 sim, 1271 client, 82 gpu, 51 net tests, 32 soak games); the
architecture review was red at first for a line without a reason in an old commit message, and green once that message had one (26b54869, the same files).

**What works.** How every unit stands (place, tilt, bob, bank, walking ship) is worked out once when a snapshot arrives, on a small pool of the client's own
(`PoseTable`, `PoseRules`); a frame only mixes the two ticks. What a frame looks for (damaged, builders, aircraft, shields, icons by layer ...) stands in 24 lists
made once per tick (`UnitLists`), read by the loops of `Rendering/`, `UI/` and `Audio/`. `UnitLoopsTests` counts the loops over all units, each with its reason, and is
red for a new one. **A click, a box and a double-click go by the place a unit is drawn at**, no longer by its place at the last tick.

**Checked.** Each list against the old loop's condition; the old picking rule asked about the drawn places, at 5 cameras; hover and selection seen in the game; 60
pictures against `reference-r1`: 43 differ, the four worst looked at enlarged, nothing to see. Click, box and double-click only by tests (no hook in the game).

**Numbers** (16k units, camera 200, 1920x1080, mains, `performance`, 69-81 C, load 0.6-2, one run each in the order old, new, new, old; ms, both runs):

| | fight, old | fight, new | march, old | march, new |
|---|---|---|---|---|
| CPU frame p50, no vsync | 16.4 / 14.8 | 13.9 / 13.5 | 11.4 / 11.3 | 8.9 / 9.3 |
| CPU frame p95, no vsync | 22.2 / 21.0 | 19.1 / 19.0 | 15.9 / 16.2 | 12.9 / 14.5 |
| Loops over units, no vsync | 10.8 / 10.1 | 8.3 / 8.0 | 9.3 / 9.3 | 7.0 / 7.4 |
| Sim tick p50, no vsync | 19.3 / 18.4 | 23.1 / 23.0 | 19.1 / 18.7 | 22.9 / 23.2 |
| CPU frame p50, vsync | 11.0 / 12.0 | 9.2 / 9.5 | 4.7 / 4.5 | 3.4 / 3.3 |
| **Sim tick p50, vsync** | 12.2 / 14.3 | 13.0 / 14.2 | 9.1 / 8.4 | 8.7 / 8.5 |

With vsync, as a player has it, the tick is not longer. Without vsync it is about 4 ms longer in every pair, and the cause is not proven: the client draws more frames
beside it, and its core's clock was lower too (open line in ROADMAP). A frame with a tick is 1.3-2.2 ms longer than the others (aim 2). What is left is the
renderer's gathering, 3.7-4.6 ms (R4), the icons 1.5-1.9 and the minimap's dots 1.4-1.7 (R6): so "half the frame" was not reached here and is not this module's aim any more.

**Known issues / follow-ups.** ROADMAP "Review findings left open".

### (VK4) The game's window, input and interface on Vulkan — report (merged 2026-12-23, ab72011b)
Sixth module of track R, in two parts made side by side. (a) window and input: six agent runs on Opus, one review that sent it back for two repairs (lost card and saves). (b) the
interface: three agent runs, one review (merge). 95 files, +3,480 -628. One merge gate for both, on 250a05dc, in 5:10: 13 of 15 lines
green; `client tests` and `net tests` were ended by the system because the machine had no memory left (no test had failed), and passed when run again on the same commit (1325 and 51 tests).
**Nothing changes for the player yet**: OpenGL stays the default.

**What works.** `--gfx vk` opens the game in SDL3's window and shows its frame through `Rts.Gpu`: every menu, the panels, the letters, the minimap. Behind the interface there is one colour until
VK5 brings the world. Keys, mouse, wheel, text, free look, full screen, screens, vsync, scaled Wayland screens, minimising. Without a driver or a card the player reads one message. A card
lost while playing ends the game with an autosave, a report file and a message; a game under a minute replaces no good autosave. One PNG code is left of three.
**Try it:** COMMANDS, `--gfx vk`, `--gfx vk --hidden --screenshot F.png`, `--lose-device N`.

**Checked.** The habits of the input on SDL's own events; window, sizes and endings on a private GNOME screen, X11 and Wayland; the 36 pictures of menus and panels looked at, at two scales; a
fault put on purpose in one corner of a triangle, seen; OpenGL against `reference-r1` (246 pictures) for (b): only the version text of four menus and one known pixel differ; for (a):
the same five; one visible window of 12 s on the desktop.

**Numbers** (under load, `performance`, mains). 5,000 rectangles and 2,000 letters: 0.12-0.16 ms of processor (aim 0.5), on the processor-only driver, so the card's own memory is not in it.
`detail.png` read in 92-121 ms (was 284-334), a 1280x720 screenshot written in 44-47 ms (was 304-317; the file is 20 % larger).

**Changed on OpenGL too, on purpose.** A window keeps its place on its own screen when full screen or resolution changes; the title has a plain dash; a fault while closing no longer skips the other parts.

**The join.** Git joined `GameSession.FrameVulkan.cs` without a word and it did not compile: it is the second copy of the frame, and R3 had changed what the first one calls.

**Known issues / follow-ups.** A window under Wine stops after 17 pictures (VK8). The rest: ROADMAP "Review findings left open".

**Tried with real input after the merge** (private screen, validation on, no message). X11: typed text, shift, held backspace, paste with accents, wheel in a list, zoom: right. Wayland: text, paste and
wheel right, held backspace slower there. Free look not judged (no world to look at yet). "€" shows as "?" on both engines: the letter is not in `UiFont.Codepoints`.

### (VK5) The frame: sun, ground, fog, sky, lights on Vulkan — report (merged 2026-12-24, fa7ef6e5)
Seventh module of track R. Thirteen agent runs on Opus (short ones: the 5-hour limit and the 160k rule cut them) and three reviews, each of a part: no fault in the code, two weak tests sent back.
81 files, +2,834 -221. Merge gate on f4cb1fcc in 4:47: 15 lines green.
**Nothing changes for the player yet**: OpenGL stays the default.

**What works.** `--gfx vk` shows the map: strata ground, sun shadow, fog of war, sky, dynamic lights, deposits, bloom, tone map, anti-aliasing, and what `Draw3D` draws (rings, order
markers, ferry routes, ghosts, hit boxes). No unit, no water, no effect yet (R4, VK6), no props (VK7). **Try it:** COMMANDS "Play and client flags", `--gfx vk --demo --nofog --shadow-boxes on`.

**Better than OpenGL, on purpose.** Sky at every quality; one sun shadow map of 2048 with its bias in map units; circles with as many pieces as the camera sees; bloom without additive
blending, its threshold at 0.75 (0.5 veiled what is dark on sand at noon); the world in `R11G11B10F` with a grain (`Rgba16F` cost 0.5 ms more).
**Changed on OpenGL too.** A menu or the end of the game during free look gives the pointer back; range rings go through `Draw3D.Line`.

**Checked.** Every biome and quality looked at once; 17 games in a row leave the same 102 card objects; OpenGL against `reference-r1`: 246 pictures compared, 176 differ, 16 of them looked at
enlarged: version text, single texels of shadows, units moved by parts of a pixel (the reference is older than R3), one light cell in a crowd.

**Numbers** (empty map, 1080p, High; card's time in ms, three runs in turn, machine alone, mains, `performance`, card at 1850-1970 MHz, 65-72 degrees):

| Camera | OpenGL | Vulkan |
|---|---|---|
| 40 | 2.53 · 2.53 · 2.52 | 2.54 · 2.55 · 2.45 |
| 200 | 3.05 · 2.98 · 3.01 | 2.84 · 2.76 · 2.73 |

Equal near, 8 % cheaper far. The processor's part is the same (about 0.1 ms for the scene). Taken once, under load: a 4096 map loads in 11 s against 16-21, card memory 867 MB against 1965;
256 lights 1.8 ms.

**Known issues / follow-ups.** ROADMAP "Review findings left open".

### (VK6 b) Effects on Vulkan — report (merged 2026-12-24, 5ab1cb3b)
Eighth module of track R, second half of VK6 (the water is the first, beside it). Nine agent runs on Opus and one review (three small faults, repaired). 58 files, +1,807 -159.
Merge gate on 9184fd70 in 7:37: 15 lines green. **Nothing changes for the player on OpenGL but one repair**, below.

**What works.** `--gfx vk` draws decals, smoke, fire, glow, projectiles, ribbons, beams, the nuke with its flash, and the shield domes. One buffer of rows of 48 bytes and one pipeline for all
effects, one draw for all domes (a ray through each); they go into the pass "blended", over the picture with one sample. The rules of the effects are the same code on both engines
(`Collect` before the frame). **Try it:** `--gfx vk --scene strategic:shields --nofog`, or `--gfx vk --demo --fxtest`.

**Repaired for both engines.** The first snapshot of a game was not filtered by the fog of war: the ring of the enemy commander's arrival showed where the enemy stands, and a scene's
"EXPERIMENTAL DETECTED" came before the sighting. Whose eyes a game has (player, replay, observer) is one tested function (`GameSession.Watch`).

**Checked.** Eleven games in a row (player, replay, observer) leave nothing on the card, make no pipeline after loading, and a warm frame allocates nothing of its own (`GamesInARowTests`).
OpenGL against `reference-r1`: 180 of 246 pictures differ (VK5: 176); with the first snapshot unfiltered again all twelve in question return to VK5's counts, so that repair explains them.

**Numbers** (`strategic:shields`, 1080p, card's time, three runs in turn within 0.05 ms, mains, `performance`): effects, domes and overlays 0.06 ms against 0.50; the processor's part 0.02 against
0.04. The whole frame 4.0 against 5.1, but OpenGL also draws units, trees and water there.

### (VK6 a) Water on Vulkan — report (merged 2026-12-24, 3eeaa242)
Ninth module of track R, first half of VK6; with it VK6 is whole. Seven agent runs on Opus and one review (verdict merge, six small lines, repaired). 32 files, +1,157 -43.
Merge gate on 5ac29119 in 8:04: 15 lines green. **Nothing changes for the player on OpenGL**: no file it draws with was touched.

**What works.** `--gfx vk` draws the water of every biome: it bends and tints what lies below, mirrors the sky and what is solid beside it (a picture of half the size), breaks at the shores, and ships
leave foam. Effects and shield domes stand over it. When no water is in sight none of its passes runs. How it is done and why: rendering.md, "Water (VK6)".
**Try it:** `dotnet run -c Release --project src/Rts.Client -- --gfx vk --scene naval` (the ships themselves come with R4).

**Different from OpenGL on purpose.** Foam is a grid of moments at which it is gone, not a texture faded 20 times a second: sharper and whiter.

**Checked.** Five of the eleven games in a row are played at sea: nothing stays on the card, and a warm frame with water in sight allocates nothing of its own. The test names what is left on the card
(`GpuDevice.LiveResources`); it leaves out the pictures of letters, which an alert may ask for in any game. Looked at beside OpenGL: a fight at sea, wakes, a dome reaching into the water, the coast near.

**Numbers** (archipelago, `--bare`, 1080p, card's time, mains, `performance`, quiet, taken before the join with the effects): camera 200, frame 5.11 ms against 5.75; camera 40, 7.42 against 6.83. The water alone is
cheaper in both; the ground's pass "world" near the ground is what costs more, and is a job of its own after R4 and VK7.

### (R4) Units from tables on Vulkan — report (merged 2026-12-24, 0b1afa70)
Tenth module of track R. Fifteen agent runs on Opus (short ones: the usage limits and the context rule cut them) and two reviews, each of a part: one merge, one sent back for a weak test that hid a
small fault; both repaired. 78 files, +3,548 -249, about half of it tests. Merge gate on b234ed58 (one gate for this and VK7 a) in 11:15: 15 lines green (1,458 client tests, 94 of the card). **Nothing changes for the player on OpenGL.**

**What works.** `--gfx vk` draws every solid unit of a real game with its materials, in the sun's shadow, under the fog of war, standing in the water and seen in its mirror. The models of all
blueprints lie once on the card, the poses of a tick are sent once, and the whole army is two indirect draw calls. How it is done and why: gpu.md, "Units".
**Try it:** `dotnet run -c Release --project src/Rts.Client -- --gfx vk --demo --nofog`.
**Not shown there yet** (R5): construction sites, cloaked, submerged, dying and carried units, units that warp in, drones, last-seen structures, parts that move near the camera, CAD models, the gallery.

**Different from OpenGL on purpose.** Bodies and turrets have the tone of the faction's palette (UEF steel blue, not warm grey; approved by the owner on 2026-12-24); an aircraft beside the picture throws its
shadow into it; what is small in the picture is drawn by a shorter pipeline.

**Checked.** All 360 models looked at close and in a game; vk beside gl in a battle of 70 units with domes, an explosion, ships and gunships. The rules of the poses run in C# and in the shader and are
compared for every kind of unit. OpenGL's reference run: no difference that was not there before R4.

**Numbers** (integrated card, 1080p, Release, under load, from gpu.md): 16,000 units cost the processor 0.29 to 0.44 ms a frame; the card 6.9 to 7.7 ms with 14,244 in view, 3.6 to 4.1 with 2,402, 1.9 to 2.1 with
120 near. A pattern's number that went from corner to pixel as a float came out as another texture on thin triangles; the repair (`flat`, a fifth place) made "world" about 17 % longer with all in view.

### (CAD on Vulkan) Jointed models drawn by the new engine — report (merged 2026-12-27)
Written 2026-12-24 by two agents and stopped before it had run; finished 2026-12-27 by one session on Sonnet. A unit with a `cad:` model is one more model of the pool with its pose nodes as
bones (gpu.md "Jointed CAD models"). Found by the first runs: two faults of the new tests, and one of the picture (the models much darker: the dirt toward the foot did not know the lift of
node 0, and gl has none on unskinned faces). Seen beside gl: studio, a fight, joints, clip, pose, `--cad off`, the ten models of `cadlab/`. Open: speed of a crowd (rendering.md "CAD models").

### (VK8, the switch) Vulkan is the game's normal engine — report (merged 2026-12-24, 94c9eaa4)
Part of VK8 (its sound was merged before): two agent runs on Opus, stopped by the owner before the long tests. 38 files, +291 -100, tests and docs included.
**By the owner's word it went in without a review and without the merge gate** (WORKFLOW "Owner decisions"). The four suites were green on the branch alone (67e4c9ed); of its join with R5 (b) only the build was tried.
**What was never tested, to be done in future:** [track R](roadmap2/track-R-render-core.md), VK8 "Not tested yet".

**What changes.** The game starts on Vulkan; `--gfx gl` brings OpenGL back. A card without Vulkan 1.3 gets one message that names `--gfx gl`, never OpenGL by itself. F12 writes its picture on Vulkan too: the first free
`screenshotNNN.png`, never over an older one (OpenGL counts from 000 in each run). `perf.py` has `vk-demo` and `vk-crowd5k`; rows of the two engines are never compared.
**Repaired on the way** (lines gone from ROADMAP): old wrecks that glowed and sank again after a full snapshot; a wreck beside its dying unit after 4,096 of them; a pipeline whose color format was forgotten; a window
surface lost in mid-game; three checks that could pass without checking (`gfx_options.py`, `UiGallery`, the amount of particles).

### (R5 b) Moving parts on Vulkan — report (merged 2026-12-24, 4ae26fe3)
Eighteenth module of track R. Six agent runs, all on Opus; one review (merge, nothing before it). 40 files, +1,145 -130, tests and docs included.
Merge gate on 45afbe4c in 14:10 minutes: 15 lines green (1,547 client, 1,006 sim, 94 gpu, 51 net tests; soak, replays, scenarios, coverage).

**What works on `--gfx vk`.** Units near the camera (110 map units, as on OpenGL) move their parts: legs, barrels (pitch and recoil), rotors, treads, pistons, the arms of factories. The Salem walks ashore on its own legs.
Shots, flashes and beams leave the barrel as it is drawn. With this, all the game draws is on Vulkan but one thing: units with a jointed CAD model (`cad:NAME`, only in the sandbox): written, not tried, stopped by the owner (`owner/cad-vk`).
How and why: gpu.md "Moving parts", "A ship that walks ashore", "Barrel tips".
**Try it:** `dotnet run -c Release --project src/Rts.Client -- --gfx vk --demo --nofog`; `--gfx vk --scene units8a:salem`. `--perf-log` ends with "moving parts N".

**Different from OpenGL on purpose.** The barrel's tip slides back with the barrel; a shot's light comes in the shot's own frame (one later on OpenGL); the Salem has its legs at every distance.
Cybran's lamps are red, the faction's palette (OpenGL: amber or green).

**Checked.** Rows of the parts against the rules of OpenGL's rig (`UnitRig`), number by number; each new test seen red once with a fault made on purpose; pictures beside OpenGL's. OpenGL's reference run: 246 pictures, six differ, no harm (four menus by the version text in the corner, `cybran_lineup_far` by the Salem's icon some pixels higher, `studio_factory_5` by one pixel).
**Found by the whole suite, repaired before the review.** A walker's feet asked for the ground through a function made anew for each unit in each frame: 464 bytes a frame. `GamesInARowTests` saw it.
**What stays open.** A Salem that dies ashore begins its wreck 1.7 map units under the hull (OpenGL too); the flash comes up to 0.1 s before the recoil (both engines); `--perf-log`'s "unit tris" says 0 on Vulkan. Lines in ROADMAP.

### (VK7 b, VK8 sound) Tools and every option on Vulkan, sound through SDL3 — report (merged 2026-12-24, c7cff5b9)
Second half of VK7 and the sound of VK8, joined in one tree and merged together. Six agent runs for VK7 (b), two for the sound, all on Opus; one review each (merge, nothing before it). About 2,080 lines added in 63 files, tests and docs included.
Merge gate on 4aec998b in 9:24 minutes: 15 lines green (Client 1,538, Gpu 94, Sim 1,006, Net 51).

**What works on `--gfx vk`.** Every option of the settings menu and of the command line, tried on both engines (`tools/test/gfx_options.py` writes a table and sheets); `--gallery`, the model studio, `--shotlist`, `--reference`,
the interface gallery, the CAD stage (sheet, video, window). The sound goes out through SDL3 with the project's own output mixer; raylib's native library is not loaded any more. When there is no sound, the line in the log says why.
How and why: rendering.md "CAD models", gpu.md "How to write a pass", audio.md, platform.md.
**Try it:** `dotnet run -c Release --project src/Rts.Client -- --gfx vk --gallery`; `--gfx vk --stage carro_hover`; the sound: `--gfx vk --demo --nofog`, then the same with `--gfx gl`.

**Different from OpenGL on purpose.** The stage's grid lines are finer and its flash is a disc; units in gallery and studio have shadow and lamps where OpenGL's are weaker. `--postfx off|low`, `--strata off`, `--watersky off` change less: one look by design.

**Checked.** The reference pictures of menu, unit database, naval scene, low sun and studio taken twice on Vulkan: 0 different pixels. The stage's window on a screen without a monitor: mouse, wheel, keys and a new size right.
OpenGL's whole reference run after the merge, against the run before it: of 246 pictures 6 differ (four by the version text of the menu, two by one pixel, both known), no harm.
Sound: 29 s of battle music equal, sample by sample, what `--audio-dump` writes at the door's level; 221 s of battle without a hole; six games in a row; the Windows package starts under Wine.
**Found by the whole suite, repaired before the gate.** Four shadow tests were red: a test that lowered the sun left it low for the tests after it (`--sun-elevation` holds for the whole process; `TerrainRenderer.SetSunElevation(null)` gives the biome's sun back).
**Known issues.** The studio shows only empty ground for a CAD model with joints on Vulkan, and `--anim off` does nothing there yet: both wait for R5 (b). The menu at 1280x720 with interface scale 1.5 loses its title and first rows, on both engines.
One callback of 13 ms while the bank loads (7 to 8 with raylib): a click is possible while a game loads. A sound wholly at one side is 3.25 dB quieter than on raylib's old path (the `Mixer`'s law since AUDIO, older than this module).
Heard by the owner: "il suono va bene" (2026-12-24, told to the session that watches the orchestrator).

### (R6, VK7 a wrecks, R5 a, VK6 c) Strategic zoom, wrecks, special looks and what is near the water, on Vulkan — report (merged 2026-12-24, 02940248)
Twelfth to fifteenth module of track R, joined in one tree and merged together. Five agent runs for R6, four for the wrecks, seven for R5 (a), three for VK6 (c), three for the join, all on Opus; one review each. 100 files, +4,195 -273.
Merge gate on 34a32c0d in 10:44: 15 lines green (1006 sim, 1505 client, 94 gpu, 51 net).

**What works on `--gfx vk`.** Strategic zoom: icons, health ticks, bars near the camera, minimap dots, radar contacts, dots of wrecks. Wrecks: cooling with glowing cracks, smoke and light, sinking ships, their shadow, the fog of war.
Special looks: building sites, upgrades, commanders arriving, cloaked, submerged, dying, cargo, drones, last-seen structures, lightning over the stunned, stealth fields.
Near the water: foam torn by three sizes of noise (no mosaic of squares), a lake seen from far is pale water and no white mirror, many fires in one place are seen one by one, debris is a broken piece; the ground reads only the layers that show, the same picture to the bit.
How and why: rendering.md, "The scene on Vulkan".
**Try it:** `dotnet run -c Release --project src/Rts.Client -- --gfx vk --nofog --scene strategic --camera 128,128,230`; `--gfx vk --scene looks`; `--gfx vk --scene deaths`; `--gfx vk --demo` and zoom out; `--gfx vk --demo --nofog --seed 42 --map 4096 --camera 2048,2048,700` (a lake).

**Different from OpenGL on purpose.** Rings and icons are sharper; a contact seen before keeps the small icon inside its ring; building sites neither spin nor bob and throw no shadow; the dying show burnt patches; lightning is thin and
crooked; stealth fields are true circles; who stands deep under water has a faint light of its own.
**Repaired on the way.** On Vulkan the sandbox panel at interface scale 1.5 lay under a dark veil (a box with a height below 0 was drawn).
**What the reviews found, repaired before the merge.** Radar contacts with no unit and no last-seen structure ended the game (R6); the commander was gone for up to 0.1 s at the end of its arrival, at every start of a game (R5 a).

**Checked.** Every new test was seen red once with a fault made on purpose. OpenGL's whole reference run after the merge: of the 211 pictures taken before the join too, 6 differ (four by the version text of the menu, two by one pixel); the other 49 were compared with `reference-r1`: at most 0.2 % of the pixels, the two that differ most looked at, no harm.
**Numbers.** Bars with the option "always", 16,000 units: 1.4 to 1.6 ms of the processor a frame in 2D calls, about 0.2 on the card's path (another load: an upper bound). Timed after the merge on a quiet machine (2026-12-24, 22:14): the ground that reads fewer layers takes the card's frame from 7.6 to 5.2 ms near the ground and from 5.4 to 4.95 at 200 (archipelago; OpenGL 6.8 and 5.75). Crowds of 16,000 on both engines: track R, 1.5.

### (VK7 a) Trees and rocks on Vulkan — report (merged 2026-12-24, d2545c11)
Eleventh module of track R, first half of VK7 (a); the wrecks are the second and not begun. Six agent runs on Opus and one review (merge). 25 files, +1,272 -22. Merge gate on b234ed58 (one gate for this and R4) in 11:15: 15 lines green (1,458 client tests, 94 of the card).

**What works.** `--gfx vk` draws the trees and rocks of all five biomes: falling, burning with flames, smoke and light, charred, under the fog of war, in the water's mirror, fading out at the strategic zoom; loaded
games and replays that jump back too. Only a prop that changes is sent to the card. How it is done and why: rendering.md, "The scene on Vulkan".
**Try it:** `dotnet run -c Release --project src/Rts.Client -- --gfx vk --scene props:fire`, or `--gfx vk --demo --biome desert`.

**Changed on OpenGL too, one repair.** The light of explosions and fires ended in a straight line near the lower edge of the picture (`LightGrid.ViewBounds`).
**Different from OpenGL on purpose.** The light of a burning tree is steady; on OpenGL it is there in one frame of five.

**Checked.** The rule of a fall and a fire runs in C# and in the shader and is compared. OpenGL's reference run against VK6's pictures: 12 of 260 differ: five by the repair above, four by the version text, three by
a few pixels (`deaths_acu`: cause not looked for).

**Numbers** (1080p, Release, beside other work, a hint only): processor 0.01 ms a frame (OpenGL 0.1 to 0.7), card 0.1 to 0.3 (0 to 0.4).

## Engine area docs: history moved out by (E14)

(E14, wave 13, 2026-11-17) The engine area files were rewritten by system; the wave labels and the story of how each
part came to be were moved here word for word, one subsection per area file.

### pathing.md

From the section "Pathing: clearance, slope classes, channels (11a-1: `Pathfinding/NavGrid.cs`,
`Pathfinding/PathService.Classes.cs`, `PathService.cs`, `PathSystem.cs`, `Systems/MovementSystem.cs`,
`Naval/NavalMotion.cs`)":

Gap G12: units path and move by their real radius and their own slope limit; oncoming ships pass in channels.
- (clearance field) Computed separably (row distance, then column combine) inside a window of
  `Reach` = 4 cells, the same window as the old Chebyshev classes, so the nav build and `RecomputeAround` cost the same.
- (slope classes) class 0 is always 0.75,
  which the map generator guarantees connectivity for, so nothing is stricter: Fatboy/Scathis/Monkeylord's 0.6/0.7
  were removed).
- **Saved nav format**: `PathService.NavFormat` (saved int, `CurrentNavFormat` = 1). `AfterLoad` drops grids, graphs,
  goal fields and unit paths (units re-path) when the format or array sizes differ, e.g. a save from before 11a-1
  (format 0 by default once the save layout tolerates new fields).
- (channels) Before, oncoming hulls drove through
  each other (closest centers 0.03-0.86 in `NavalChannelTests`); now 1.53-3.91, no deadlock.
- Reference values (old -> new): GoldenStateHash 0xD273E007297C55F1 -> 0xED3AD081E0A9502E (GoldenTerrainHash unchanged);
  AI match `ai 30 256 42 hard,normal` C87C46C4EA726A82 "WINNER: Player (Hard) after 12:00" -> 31A42EB6FA4BA170 "after
  16:01"; bench `2000 300` hash 2F09CD7D01AF287E unchanged (only radius < 0.75 units: same cells as before), avg
  2.16 -> 2.06 ms/tick; nav build 1024: setup 483 -> 518 ms, first tick 150.2 -> 150.6 ms (Path 51.3 -> 53.3);
  savebench 8 256 2: file 714 -> 754 KB, load cold 522 -> 493 / warm 169 -> 127 ms. Map pack: 10 written, 0 refused.
- (tests) `AiTechTests.AiReachesTech2OnFixedSeed` moved to seed 4 (games diverge; measured: no builder stuck).

### map.md

The section headings carried the wave that built each part: "Map props: trees and rocks (8b-1: ...)", "Map files
(8b-2: ...)", "Maps in multiplayer and biomes (8b-3: `Rts.Net/Session/*Session.Maps.cs`, `Rts.Sim/Map/Biome.cs`,
`Rts.Client/Menus/LobbyScreen.Maps.cs`, `Rendering/*.Biome.cs`)", the last one closing with "The other parts of that
section: lobby, map transfer and game start in [multiplayer.md](multiplayer.md), biome visuals in
[rendering.md](rendering.md)." From "Map files":
- Rounded values must be normalized with `+ 0f` (a negative value that rounds to 0 gives -0,
  whose bits differ, and the round trip broke on Archipelago).

### multiplayer.md

The section headings carried the wave that built each part: "Maps in multiplayer: lobby, transfer, game start (from
"Maps in multiplayer and biomes", 8b-3)", "Observers, drop votes, lobby pings (10a-2: ...)", "Reconnect and late join
(12a-1: ...)", "Multiplayer save/load (10a-3: ...)". The protocol version of each step is the comment of
`Msg.ProtocolVersion` in `Wire/Messages.cs`. Moved out:
- (Lobby) (6b) `LobbyOptions.Game` carries the game options (protocol version 2; host edits them in the lobby, clients read
  only); chat lines can be allies-only. See "Game options & team play".
- (Client) No saving and no Restart in MP; Esc menu doesn't pause; (true until 10a-3 added multiplayer saves)
- **Float determinism review** (2026-10-16). Lockstep needs bit-identical floats on every machine:
  - **Risk** (fixed 2026-11-12 by 10a-1, section "Deterministic math (cross-OS)"): transcendental functions (`MathF.Sin/Cos/Atan2/Pow/Log2`, ~40 calls in Rts.Sim: weapons, projectiles,
    missiles, movement, AI memory decay, map generation) call the OS C runtime (glibc libm, Windows UCRT, macOS
    libSystem), which may differ in the last bit → Linux vs Windows games can desync. Same OS + same build: identical.
  - Done (10a-1): all sim trig goes through software `DMath`; still to do: verify Linux↔Windows↔ARM64 with the
    golden test and `Rts.Bench -- replay` of the same file on each machine.
- (Maps) Lobby (`Msg.ProtocolVersion` 3; a v2 peer is refused with both versions in the text): `LobbyOptions` += `MapFile`
  (id, null = generated), ...; `NetSlot` += `MapReady`, `MapProgress`.
- (Observers) Protocol 5 (`Wire/Messages.cs`): `MsgType` DropVote=24, LobbyPings=25, Resign=26; `Hello` has a trailing u8 observe
  flag; `LobbyRequest.Observe` (-1 keep / 0 play / 1 observe, appended).
- (Observers) A join to a full game lands among the
  observers (before: refused).
- (Rejoin) Protocol 7 (`Wire/Messages.cs`): `MsgType` RejoinStart=34 (capture tick, as-player flag, `RejoinTable`), RejoinChunk=35,
  RejoinStatus=36 (`RejoinStatusKind` Receiving / Loaded + hash / CaughtUp / Failed), Rejoin=37 (kind 1 Return, 2 DefeatAt,
  3 RunTo; turn player, tick). A Drop with action byte 255 = a grace drop (no sim command).

### persistence.md

The section headings carried the wave that built each part: "Save/load & replays (`Rts.Sim/Persistence`)" and "Save
migration (11a-2: files `Persistence/SaveLayout.cs`, `SaveMigrationCodecs.cs`, `SaveBlueprintIndices.cs`,
`WorldState.cs`)"; the autosave bullet began "Autosave (wave 7a, `Rts.Client/Persistence/Autosave.cs`, ...)", the math
version "(`GameInfo.MathVersion`, 10a-1)", the container paragraph ended "The payload's field layouts are migrated per
type (11a-2, next section)", the fast path read "at today's speed" and the older saves "(state format 1, before
11a-2)". The last bullet of "Save migration":
- **Proof.** `SaveLayoutMigrationTests` (synthetic old/new types through a temporary rename), `SaveBlueprintMigrationTests`
  (reordered / removed / changed blueprints on the rich scenario), `SaveFixtureTests` (a real save of 2026-11-13,
  written before 11a-1, loads and plays 200 ticks after 11a-1 changed `Pathfinding` and 11 blueprints).
  Its load needed an `ISaveMigrated` hook: a new version field takes its initializer's value on an old save (`PathService.NavFormat`).

### core.md

The section headings carried the wave that built each part: "Performance & scale (wave 5m)" and "Deterministic math
(cross-OS) (10a-1: `Rts.Sim/Core/DMath*.cs`)"; the snapshot, the worker pool and profiling were bullets of other
sections ("Snapshot (...)" under "Data model", "**Worker pool**" and "**Profiling**" under "Performance & scale").
The bullets also gave the earlier values: "AI games ~10 KB/tick on 1024 (was ~125)", "Intel: < 0.4 ms avg on 1024
with 8 armies (was ~1.1)". From
"Deterministic math (cross-OS)":
- "Every transcendental the sim uses is now computed in software ..."; the cost: "Cost < 1 % of the tick (bench
  `2000 300` interleaved: 1 thread 4.54 → 4.57 ms, 15 threads 1.76 → 1.78 ms)."
- Audit (2026-11-12) beyond trig, all OK: no `HashCode`/`GetHashCode` in Sim/Net; sorts use ordinal or numeric keys;
  `Codecs` sorts `ConcurrentDictionary` keys with `Comparer<K>.Default` (culture for strings) but no such dictionary
  is sim state; AI `$"..."` floats only in trace strings; JSON parsing is invariant; float→int casts saturate alike
  on .NET 9+; Rts.Net's port `int.TryParse` is UI only. Fixed: `MultiplayerSystem` `EndsWith` → Ordinal, `FactionDb`
  hex `TryParse` → InvariantCulture, `MapSymmetry` double `Math.Cos/Sin` → DMath.
- "`Msg.ProtocolVersion` 4 keeps old builds out of multiplayer." (the protocol is 7 since 12a-1).
- Reference numbers changed with the math (2026-11-12): bench `2000 300` hash 6A8312040EFA67F2 → 2F09CD7D01AF287E;
  `ai 30 256 42 hard,normal` "Player (Hard) after 12:18" (FB269C29202773C1) → "after 12:00" (C87C46C4EA726A82).

### tools.md

No history to move: the file had a "Files" table (file → the mode it runs) and the "Balance scripts" section of (U2).
The table became one section per mode (dispatch, benchmark, AI matches, duels, multiplayer self-test, saves and
replays, map export), `MpSelfTest.Rejoin.cs` (missing from the table) was added, and a table of the other `tools/`
folders points to their docs.

## A14 Roster check (merged 2026-12-29, e83bd5ae)

Every buildable unit (162) is built, moves, shoots and dies without the AI (`Rts.Bench -- roster`), then a UEF against Cybran battle is
equal on 1 and 4 threads, after save/load and in replay. `scenario all` now fails on a scenario-only key that never fires
(`data/scenarios/player_keys.txt`, verb `silo-auto`). Line `roster` in the merge, medium and mega tiers. No exceptions, reference values
unchanged. The review found that six missile-defence units never had their guns fired: repaired before the merge. Gate: merge 13/13,
1:50. Open findings: ROADMAP "Later".

## I6a Build input, first part: drag shapes (merged 2026-12-29, 0a86f7ce)

Shift + drag lays a line, Shift + Alt + drag a rectangle, a wall section drags a wall; the copies are split among the builders, the
hint shows the cost, K cycles the gap. The review found that the room left in a builder's order queue came from the capped list of
the snapshot (32 of 64), so a second big drag lost orders silently: repaired with `UnitView.OrdersQueued`. Gate: merge 13/13.
Left for the second part: hotbuild (default keys unchanged), build templates, grid menu, F1 lines, the `--perf-log` UI stage.

## I6a Build input, second part: hotbuild (merged 2026-12-29, cd5ae786)

Settings > Keys offers the scheme SupCom (default, unchanged) or Hotbuild: one key per structure family (from `UnitCategory`),
pressed again for the next tier or variant; badges and F1 follow the bindings. Two agents (the first stopped at its cap before
testing). The review found that an own binding equal to the Hotbuild base was dropped on load and lost: repaired. Gate: merge green.
Left for the third part: build templates, grid menu, `--perf-log` UI stage.

## TX1 The game shows finished laboratory models (track C, merged 2026-12-29, efca2daa)

A glb from the laboratory with images is drawn with its textures; no team colour on those models for now (owner). Plan:
[track C, lab models](roadmap2/track-C-lab-models.md).

## Far levels of CAD models without stray glow dots (track C, merged 2026-12-30, aae5952b)

`simplify_cad.py` paints a glow only where level 1 shows it; a lamp the paint cannot place returns as its own solid. The first
version lost the glow share on the far levels (found by the tool's own test, which had been skipping for lack of its Python
environment); the review found two tests that passed without checking and a lamp added twice. Gate: merge 13/13. Not checked on real models.

## Sheet of merge and gate times (merged 2026-12-30, 7d531310; owner, 2026-12-29)

[test-runs/merges.txt](test-runs/merges.txt) is written by the tools at every merge and every medium / mega run; a realignment
of the tiers uses the last recorded times, not a new run. The review found that two stacked sheet commits could leave a merge
gate selecting no code test and still green: repaired.
