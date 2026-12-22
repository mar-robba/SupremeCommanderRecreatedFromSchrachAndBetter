# Roadmap 2 — track I: interface (HUD, input, menus) and audio
> Part of [Roadmap 2](../ROADMAP2.md), the map of the plan: goal, the order of the modules in waves 13-22, who owns
> the points where two tracks meet, the decisions and the owner's questions. This file is the audit of the track and
> the specification of its modules: briefs are written from it. Where the two disagree on order or ownership,
> ROADMAP2 holds. Lines marked **Plan:** were added when the plan was assembled (2026-11-16).

Audit of main on 2026-11-16 by agent rm2-ui-3a8d-i1. Screenshots: none looked at (context budget went to code
evidence); every "look" judgement below comes from the drawing code.

## 1. Where the project is (evidence)
- Size: `UI/` 30 files 5,613 lines, `Input/` 24 files 3,806, `Menus/` 39 files 5,684, `Audio/` 24 files 3,300.
- HUD (`UI/Hud.cs`, immediate mode): top bar = `ResourceBar` (stored/max, income, expense, net, flashing STALL,
  hover detail) + `UnitCapCounter` + a debug-style text "fps · tick · sim ms · units · x1 PAUSED" + Diplomacy (F4)
  + "?" help; bottom: minimap (left), `UnitPanel` (one unit: name, health, progress, order, stats, veterancy,
  adjacency; many: grouped by blueprint with counts and type buttons), `OrdersPanel` (Stop, Move, Attack, Patrol,
  Guard/Assist, Launch, Fire state, Capture, Pause, Dive, Unload, Transport, Ferry, Dock, Overcharge, Teleport,
  Destruct), build panel = `BuildMenu` (tabs Economy/Factory/Defense/Intel, 6 slots Z X C V B N, tier pills T) or
  `FactoryPanel` (same slots, queue of the primary factory, repeat R) or `UpgradePanel`; `EnhancementPanel` above it.
- Tooltips (`UnitIcons.BuildTooltip`): mass / energy / time, time with the selected build power, description, one
  line of stats (HP, summed DPS = damage × rate × projectiles, max range, speed, radar, footprint). Hotkeys shown
  through `Hotkey.Label`; F1 `HelpOverlay` generated from the table.
- Icons: build buttons and the selection use procedural glyphs (`UnitIcons`: role colour, short label, glyph);
  strategic icons = SDF atlas (`Rendering/IconAtlas`, `IconRenderer`: frame = domain, glyph = role, pips = tech,
  fade in 140→190 u, meshes gone at 260 u).
- In-world 2D (code): health bars only for damaged / selected / unfinished units, hidden past the icon distance
  (`GameApp.DrawHealthBars`, 3 px, colour by fraction); selection = a 1 px green `DrawCircle3D`; the order queue of
  selected units = straight 1 px `DrawLine3D` per order, coloured by type, no glyphs (`GameApp.DrawSelection3D`);
  `OrderMarkers` (waypoint drag, formation preview), `SelectionRangeOverlay` (I key; Shift adds structures),
  `PingMarkers`, `StrategicHud` (launch banner, nuke targets), `TeleportHud`, `CursorHint` (a badge next to the OS
  arrow: Attack, Assist, Repair, Reclaim +N mass, Load, ...; no cursor shapes, no `SetMouseCursor` anywhere).
- Input: `SelectionController` (click, box, double-click / Ctrl+click type on screen, control groups 0-9 with
  double-tap centring), `SelectionFilters` (Ctrl+Z, Ctrl+A, Ctrl+C, class filters), `IdleButtons` (".", ","),
  `CameraBookmarks` (per session), `FormationDrag`, `WaypointEditor`, `PingInput` (Alt+clicks, Y), `PlacementLine`
  (Shift+drag line of structures exists: track M row 24 "none" is wrong for lines), `AdjacencyPreview`. Keys:
  one table `Input/Hotkeys.cs` + rebinding layer + Settings "Keys" editor (input-ui.md "Keybindings").
- Screens: main menu, skirmish setup (8 slots, faction, team, colour, live `MapPreview`, `GameOptionsBlock`),
  loading (progress bar only), settings (Audio & Display, Graphics, Gameplay, Minimap, Keys), pause menu, save list,
  replay list + `ReplayScreen` (play/pause, 0.5-16×, timeline seek with checkpoints, per-army fog view), end screen
  (row per army + `ScoreGraph` line chart with metric tabs), multiplayer lobby / load lobby / observers / chat.
- Text: `Ui.Text` loads a system TTF (DejaVu / Liberation / Noto / Segoe / Arial) per pixel size with
  `LoadFontEx`, Latin-1 + 6 symbols; without one it falls back to raylib's 10 px bitmap font. No font ships.
  Scale `Ui.S = clamp(min(w/1280, h/720), 0.75, 2.5) × UserScale (0.8-1.5)`.
- Audio: 50 `SoundId`s synthesized at startup (`Synth` + `SoundBank*`), variants, voice limits; weapon sound picked
  by projectile visual / ballistic / damage (`GameAudio.FireSound`), no faction or unit-class identity, no engine or
  movement loops; ambience = wind only (no biome); music = one generative D-minor pad (Markov chords, FM bells,
  Freeverb-style reverb) brightened by `Tension` = combat events per second; mix = gain by ground distance from the
  camera focus, zoom ducking, pan, per-frame merging (no distance low-pass, no SFX reverb, no ducking under the
  voice); no selection / order acknowledgement sounds; UI click / confirm / error.
- Voice: 19 Italian `espeak` lines (`data/audio/voice/lines.json`), `VoiceQueue` priorities; `VoiceTests` already
  check rate, mono, 0.6-4 s, RMS and clipping of the files. No such checks exist for the synthesized SFX or music.

## 2. Gaps against Supreme Commander / Forged Alliance
| # | Gap | Source | What exists now (evidence) | Module | Prio |
|---|---|---|---|---|---|
| 1 | Order queue drawn as thin straight lines, no order glyphs, no queued build ghosts for all selected engineers, nothing on Shift for other units | SC1 (FA shows queue icons, verify) | `DrawSelection3D` 1 px `DrawLine3D` (code) | I3 | 1 |
| 2 | No context cursors (move, attack, reclaim, repair, capture, load, invalid) | SC1 | OS arrow + `CursorHint` badge (code) | I3 | 1 |
| 3 | Selection marker is a 1 px circle; no brackets, no group-colour marking | SC1 | `DrawCircle3D` (code) | I3 | 2 |
| 4 | Health bars: no veterancy pips, no shield/ammo layering rules per zoom, fixed 3 px | SC1/FAF | `DrawHealthBars` (code) | I3 | 2 |
| 5 | No game clock; the top bar shows fps / tick / sim ms (developer text) | SC1 | `Hud.DrawTopBar` (code) | I1 | 1 |
| 6 | No always-on players / score panel (SC: score per player, top right) | SC1 | F4 `DiplomacyPanel` only (code) | I1 | 2 |
| 7 | Control groups not shown on screen (SC/FAF: numbered group bar) | FAF | none (code) | I1 | 2 |
| 8 | Unit detail view: one stats line; no per-weapon rows (damage, rate, range, DPS), no abilities, no "what it beats" | SC1 unit view | `UnitPanel`, `StatSummary` (code) | I4 | 1 |
| 9 | Build icons are glyphs + text labels, not pictures of the unit | SC1 | `UnitIcons` (code) | I5 | 2 |
| 10 | Construction bar: no queue strip for engineers (what this engineer will build next), no tech tabs per tier in SC's style (pills exist) | SC1 | `BuildMenu` (code) | I2 | 2 |
| 11 | No explicit Reclaim / Repair order buttons (only context right-click) | SC1 | `CommandMode` enum (code) | I2 | 2 |
| 12 | Toggles beyond pause (shield, intel, stealth, production, silo auto-build), economy priority button, target presets: no buttons (sim work in track M M2/M5/M6) | SC1/FAF | `OrdersPanel.Btn` (code) | I2 | 2 |
| 13 | Factory queue editing: only +1/+5/-1/-5 and repeat; no reorder, insert at front, drag | FAF | `FactoryPanel` (code) | I2 | 2 |
| 14 | No build grids, wall drag-fill, build templates; lines exist (Shift+drag) | FAF/BAR | `PlacementLine` (code) | I6 | 2 |
| 15 | No hotbuild key scheme (FAF: one key per structure family, repeat to cycle tiers) | FAF | `Hotkeys` table only (code) | I6 | 2 |
| 16 | No area command input (drag a circle for reclaim / repair / capture / assist / attack); sim part = track M M6 | FAF/BAR | none (code) | I6 | 2 |
| 17 | Smart box selection that prefers combat units over engineers / structures; select-by-type on screen exists | FAF | box picks all own units (docs) | I6 | 2 |
| 18 | Stall display: STALL flash only, no "who consumes" breakdown (sim data from M2) | FAF/BAR | `ResourceBar` (code) | I1 | 2 |
| 19 | No in-game unit database | SC1 (FA web, verify) / none | none (code) | I4 | 2 |
| 20 | Replay viewer: no event markers, no graphs under the timeline, no per-player economy panel, no cinematic camera hookup | FAF | `ReplayScreen` (code) | I7 | 2 |
| 21 | Observer view: no army value / economy / APM panels, no unit-count compare | FAF | fog off + view switch (docs) | I7 | 2 |
| 22 | End screen: one table + one graph; SC has tabs (general, units by class, economy, kills) | SC1 | `EndScreen`, `ScoreGraph` (code) | I7 | 2 |
| 23 | Lobby / setup: map picker is a cycling row, no thumbnail grid with size / players / description; restrictions, share, no-rush, AI personalities rows (sim: M8, A12) | SC1 | `LobbyScreen.Maps.cs`, `GameOptionsBlock` (docs) | I8 | 1 |
| 24 | Loading screen: progress only; SC shows map, players, factions and tips | SC1 | `LoadingScreen` (code) | I8 | 3 |
| 25 | No objectives / victory-condition panel in game | SC1 | none (code) | I1 | 3 |
| 26 | No faction HUD skin (SC changes frame art and colours per faction) | SC1 | no faction read in `UI/` (code) | I5 | 3 |
| 27 | Font: system TTF found at run time, bitmap fallback is tiny; no shipped font, no SDF text for big scales | — | `Ui.GetFont` (code) | I5 | 2 |
| 28 | No colour-blind-safe team palette option | modern | none (code) | I5 | 2 |
| 29 | Layout tuned for 16:9 1280-based scale; ultrawide puts the HUD at the far corners (verify) | modern | `Ui.S` (code) | I5 | 3 |
| 30 | Graphics presets Low/Medium/High/Ultra rows for track V's switches | modern | three settings tabs, no presets (docs) | I8 | 2 |
| 31 | No selection / order acknowledgement sounds | SC1 | no `SoundId` for it (code) | I9 | 1 |
| 32 | No faction / unit-class sound identity (UEF ballistic vs Cybran laser / electric), no engine loops | SC1 | `FireSound` by visual (code) | I9 | 2 |
| 33 | Music: one mood; SC switches calm / battle / victory / defeat cues | SC1 | `AmbientSynth` `Tension` (code) | I10 | 2 |
| 34 | Mix: no distance low-pass, no SFX reverb, no ducking under the announcer, no priority classes | SC1 (XACT) | `GameAudio.Spatial` (code) | I10 | 2 |
| 35 | Ambience per biome (lava rumble, surf, desert wind, jungle) | SC1 maps | wind only (code) | I10 | 3 |
| 36 | Voice: missing victory, defeat, own commander lost / health critical, nuke armed, transport full, player left, game paused / resumed, mass / energy storage full, structure / unit construction complete (SC lines, verify list) | SC1 | 19 lines (code) | I11 | 2 |
| 37 | No objective check of synthesized sound (loudness, clipping, spectrum, length) | — | only `VoiceTests` (code) | I9 | 1 |
| 38 | AI intent overlay host (track A A8 owns the data and the overlay file) | — | none (code) | I7 | 3 |
| 39 | Camera keys and tilt / follow / cinematic bindings for track V V11 | SC1 | `Hotkeys` (code) | I6 | 2 |
| Not planned | Ping wheel (Alt-click pings are faster, see section 3); HUD the player drags freely (see section 3) | | | — | |

## 3. Where we can do better than Supreme Commander
Judgement of the candidates (keep / change / reject) and own additions. Each lands in a module.
- **Grid build menu with positional keys (BAR `gui_gridmenu`): keep, as an option.** SupCom's bar needs a mouse trip
  or memorised Z-N slots that shift when the tier changes. A 3×4 grid per category (keys Q W E R / A S D F / Z X C V,
  category keys 1-4 while the menu is open) keeps every structure on the same key in every game. The SupCom bar stays
  the default (setting "Build menu: bar / grid"). I6a.
- **Live unit tooltips from blueprints: keep, changed.** SupCom's unit view shows hand-written numbers and no DPS. Ours:
  per-weapon rows (damage, rate, salvo, range, min range, AA / ground / torpedo), DPS against each armour class (U1
  `ArmorType`), mass per DPS and per health, "kills a T1 tank of the enemy faction in N s" from the same blueprint
  math, abilities from U1's derived list. Computed once per blueprint (cached), never stale. I4.
- **Order queue with estimated completion times: change.** Only for builds (engineer queue strip and factory queue:
  ETA from build power × current efficiency, shown "≈ 0:45"); move ETAs need path lengths the client does not have:
  reject for moves. I2.
- **Control groups that units join automatically: change.** Not "by type" (surprising), but FAF-style per factory:
  "new units of this factory join group N" (client-side, kept with the bookmarks per game). I6b.
- **Idle-builder / idle-factory alerts with one-key cycling: keep.** Buttons exist; add cycling (each press = next
  idle one, camera follows), counts as badges, a soft chime + toast when the last factory goes idle (rate-limited). I1.
- **Replay timeline with event markers and graphs: keep.** SupCom replays have none. A headless pre-pass of the replay
  on a worker thread (the sim is deterministic, `ReplaySeeker` already re-simulates) collects score samples and events
  (commander deaths, nukes, experimentals complete, armies defeated) for markers and graphs under the timeline. I7.
- **Observer panels: keep.** FAF has them as mods; SupCom only shows score. Army value (mass of living units), income,
  units by class, kills / losses, commands per minute; needs a small snapshot view of `ArmyStats` for every army when
  the viewer may see all (observer, replay, sandbox). I7.
- **Ping wheel: reject.** Alt+left / Alt+Shift+left / Alt+right already give three ping kinds in one gesture; a
  wheel adds a hold-and-aim step on a LAN game of a few friends. Instead pings get a short typed label (optional).
- **HUD the player scales and rearranges: change.** Scale exists. Free dragging of panels multiplies the layouts no
  screenshot can cover; offer 3 fixed layouts (SupCom bottom, compact FAF, minimap right) + per-panel hide, all
  proven by a pure layout test at 1280×720, 1920×1080, 2560×1080 and 3440×1440. I5.
- **In-game unit database from the data: keep.** SupCom has none in game (players use web databases); ours is a
  screen (main menu and F-key in game) over `BlueprintDb` + the I4 card + filters reused from `SandboxCatalog`. I4.
- **Adaptive music: keep.** SupCom switches between whole tracks with hard cuts. Ours: one generative score with
  layers (pad, pulse, percussion, low brass-like FM) whose mix follows an intensity value (combat near own units,
  enemy army value in view, commander danger), with hysteresis, plus stingers (experimental detected, nuke, victory,
  defeat). The generator already exists (`AmbientSynth`). I10.
- **Mixing bus with distance low-pass and reverb: keep, changed.** raylib `Sound`s cannot be filtered per play, so the
  one-shots move into our own mixer on the existing `AudioStream` path: per-voice gain, pan, one-pole low-pass by
  distance and zoom, a reverb send, ducking under the announcer, priority classes with voice stealing. I10.
- **Per-faction sound identity: keep.** UEF = ballistic, mechanical, diesel; Cybran = electric crackle, laser hiss,
  servo whine; recipes take (faction, weapon class, unit size); U1 adds optional `Sounds` hook names. I9.
- **Own: objective audio checks.** Nobody listens, so every synthesized buffer is measured in tests: peak ≤ -1 dBFS,
  no NaN / DC, loudness (RMS, K-weighting approximation) inside a per-class window, duration bounds, tail decays,
  spectral centroid per class (laser bright, explosion dark), music stream 60 s without clipping; `--audio-dump DIR`
  writes WAVs + a spectrogram PNG per sound that an agent can Read. I9.
- **Own: "why can't I build it" in the build menu.** Greyed items say why (lobby restriction M8, unit cap, missing
  tech, no deposit in view). I2.
- **Own: UI layout regression.** Pure layout functions return panel rectangles; a test asserts no overlap and
  on-screen at four resolutions and three UI scales; `--ui-gallery` renders a contact sheet of panel states. I5.

## 4. Modules
Common rules: every new key goes into `Input/Hotkeys.cs` (`HotkeyTableTests`); pure layout / math helpers without
raylib, unit-tested in `Rts.Client.Tests`; client modules never touch `SimWorld`; screenshots at 1280×720 and
1920×1080 with `--select` / `--exec` hooks. Shared client files: `GameSession.cs`, `UI/Hud.cs`, `Input/Hotkeys.cs`,
`Menus/AppSettings.cs` (additive edits only).

### I1 Top bar, status and avatars (M, prio 1)
- Goal: the top of the screen reads like SupCom's: game clock, economy with the stall cause, players and score,
  control groups, commander and idle avatars; developer numbers leave the HUD.
- Must-haves:
  - Game clock (mm:ss from `snap.Tick`, h:mm:ss past an hour) and speed / PAUSED badge; fps / tick / sim ms move to
    the F8 perf overlay (fixes the overlay-over-diplomacy and overlay-over-help leftovers).
  - Players / score strip (top right, collapsible): colour, name, score, defeated mark, team; observers see all.
  - Control-group bar: one chip per non-empty group (number, count, glyph of the main type), click = select,
    double = centre; hidden when empty.
  - Avatars (left, under the bar): commander (health ring, click = select, double = centre, red flash when under
    attack), idle engineers and idle factories with counts and cycling (moves `IdleButtons` here).
  - Stall breakdown: hover or click the mass / energy bar = a panel from M2's `ArmyView.EconBreakdown` (demand per
    category, top 5 consumers, click one = select it); without M2 data the panel shows today's totals.
  - Objectives line in the pause menu and on F4: victory rule, unit cap, options summary (`GameOptions.Describe`).
- Owns: `UI/Hud.cs` (top bar), `UI/ResourceBar.cs`, `UI/IdleButtons.cs`, new `UI/TopBar*.cs`, `UI/Avatars.cs`,
  `UI/ControlGroupBar.cs`, `UI/StallPanel.cs`; shared: `Input/SelectionController.cs` (group read API).
- Depends on: nothing; the stall panel's data on track M M2 (draws totals until then).
- Research: INDEX "HUD: resources bar ..." (widgets `gui_top_bar`, BAR_INDEX `gui_advplayerslist` grep).
- Checks: pure tests (clock format, group chips, avatar ordering, stall panel rows from a fake view); screenshots
  `--demo` at 1280×720 / 1920×1080 with groups set by `--exec`; HUD frame cost ≤ +0.1 ms (`--perf-log`).
- Risks: `Hud.cs` merge conflicts with I2 (run after or in sequence); no sim change, no hash change.

### I2 Orders grid and construction bars (M, prio 1)
- Goal: every SupCom order and every new sim toggle has a button with its state and key; build queues show what
  comes next and when; greyed items say why.
- Must-haves:
  - Order buttons: Reclaim and Repair modes (click target or drag area once M6 lands), Assist separate from Guard.
  - Toggle buttons with tri-state (all on / mixed / off): shield, intel, stealth / cloak, production, weapon (M6
    `SetToggleCommand`), silo auto-build (M1), economy priority High / Normal / Low (M2), target preset cycle
    (M5: Default, Commander, Engineers, Structures, Experimentals, AntiAir), auto-Overcharge (M5).
  - Engineer queue strip in the build panel: the queued builds of the primary engineer with icons, ETA from build
    power × efficiency, click = cancel (sends the existing queue-edit commands, orders area).
  - Factory queue editing: drag to reorder, Ctrl+click = insert at front, wheel over an entry = count (M6
    `FactoryEditCommand`); ETA per entry.
  - Greyed build items with the reason: lobby restriction (M8), unit cap, tech, no deposit in view.
  - The orders panel grows to SupCom's 2 × 8 grid; button glyphs procedural like `OverchargeButton`.
- Owns: `UI/OrdersPanel.cs`, `UI/BuildMenu.cs`, `UI/FactoryPanel.cs`, `Input/UnitToggles*.cs`, new
  `UI/OrderGlyphs.cs`, `UI/QueueStrip.cs`; shared: `Input/Hotkeys.cs`, `UI/Hud.cs` (panel rects).
- Depends on: track M M1, M2, M5, M6, M8 for the commands (each button lands when its command exists; the module
  can start with Reclaim / Repair / queue strip / factory reorder of today's commands).
- Research: INDEX "Selection, orders input, command card" (`gui_ordermenu`), "HUD" (`gui_buildmenu`).
- Checks: pure tests of tri-state aggregation and ETA math; command round trip in a sim test per button (the command
  the button sends gives the expected order); screenshots of an engineer, a factory and a mixed selection.
- Risks: `Hotkeys` clashes with the new toggles (table test catches them); `Hud.cs` with I1.

### I3 In-world feedback: order lines, cursors, brackets, bars (M, prio 1)
- Goal: what units will do is drawn on the ground as in SupCom; the cursor says what a click does.
- Must-haves:
  - Order queue overlay: terrain-following lines (reuse `OrderMarkers` ground line), 2-3 px screen-space width, a
    glyph per order (move chevron, attack cross, patrol loop, reclaim, repair, capture, load / unload, teleport),
    queued build ghosts (translucent footprints) for every selected engineer; Shift held = also the queues of the
    own units in view (dimmer), capped at N lines per frame.
  - Factory rally lines and the rally point marker for selected factories.
  - Context cursors: `HideCursor` + our own procedural cursor sprites (move, attack, attack-move, patrol, guard /
    assist, reclaim, repair, capture, load, unload, teleport, launch, invalid = red slashed ring), chosen from
    `ContextOrders` / `CommandMode`; the `CursorHint` badge stays for the numbers (Reclaim +N mass).
  - Selection brackets: four corner brackets sized by the unit's screen radius, army-colour tint, group number
    tag; the 3D circle remains for structures.
  - Health bars: width by unit size, height scales with `Ui.S`, veterancy pips, shield bar above, build bar blue;
    rule per zoom (all damaged in close zoom, selected only at mid zoom, none on icons, where the icon gets a
    health tick); SupCom-style option "always show health bars".
- Owns: new `Rendering/OrderOverlay.cs`, `UI/Cursors.cs`, `UI/HealthBars.cs`, `UI/SelectionBrackets.cs`
  (moved out of `GameApp.DrawHealthBars` / `DrawSelection3D`); shared: `GameSession.cs` (draw calls), `GameApp.cs`.
- Depends on: nothing (glyph set shared with I2's `OrderGlyphs`: whichever runs first creates it).
- Research: INDEX "Selection, orders input" (`gui_show_orders`, `gui_selectionbox`), "HUD" (`gui_attackrange_gl4`).
- Checks: pure tests (cursor choice per context, bar visibility rule per zoom, line cap); screenshots: 40 queued
  orders with Shift (`--exec` spawn + `--ui-waypoints`), engineers with 6 queued builds, each cursor via a
  `--ui-cursor KIND` hook; overlay ≤ 0.3 ms at 500 selected units.
- Risks: `HideCursor` in screenshot runs (draw the sprite into the screenshot on purpose); no sim change.

### I4 Unit view card and the unit database (M, prio 1)
- Goal: hovering a build item or a unit shows SupCom's unit view, richer; a database screen lists every unit of
  both factions from the data.
- Must-haves:
  - `UnitCard` (pure model + draw): name, faction, tier, role tagline, cost (mass, energy, time) and time with the
    selected builders, health, regen, armour class, speed / turn / fuel, intel radii, per-weapon rows (target layer,
    damage × salvo, rate, DPS, range, min range, AoE, projectile speed), DPS against each armour class (U1),
    mass per DPS, abilities (U1 `Abilities`), upgrades to / from, enhancement slots for commanders.
  - Compare: Alt held over a second item = side-by-side deltas (generalise `UpgradeUi`'s table).
  - Live unit hover: the same card for the hovered own / visible enemy unit plus its veterancy, current health,
    enhancements, cargo, fuel (only what the snapshot carries).
  - Database screen (`Menus/UnitDatabaseScreen.cs`): main menu + key in game (pauses single player only);
    faction / kind / tier filters and search reused from `SandboxCatalog`; the card on the right; "beats / beaten
    by" list from a cheap duel estimate (DPS × health against the enemy faction's same-tier units).
- Owns: new `UI/UnitCard*.cs`, `Menus/UnitDatabaseScreen.cs`; `UI/UnitIcons.cs` (stats move to the card model);
  shared: `UI/UnitPanel.cs`, `Sandbox/SandboxCatalog.cs` (made reusable, sandbox area).
- Depends on: track U U1 (armour classes, abilities); works with today's fields first, adds rows as U1 lands.
- Research: INDEX "Unit stats, roles, balance" (FAF unit database in EXTERNAL); "HUD" (`gui_tooltip`, `gui_unit_stats`).
- Checks: pure tests of the card model for 5 blueprints (numbers equal hand-computed values); every blueprint builds
  a card without exception (test over the whole db); screenshots of the database screen and a hover card.
- Risks: none on the sim; card allocation (cache per blueprint index).

### I5 Look of the interface: font, panel style, faction skin, palettes, layouts (M, prio 2)
- Goal: sharp, consistent text at every scale; panels that look designed; a UEF and a Cybran skin; colour-blind-safe
  team colours; layouts proven at four resolutions.
- Must-haves:
  - Font: one font everywhere (owner question 1: ship a free font file, else the system TTF as today); SDF font atlas
    (`GenImageFontAtlas` SDF mode + a small GLSL 330 shader) for sizes ≥ 20 px and titles; the bitmap fallback gone.
  - Panel style pass: one set of procedural frames (bevel, inner glow, header strip, corner notches) in `Ui`, used by
    every panel and menu; consistent spacing tokens.
  - Faction skin: frame colours and corner ornaments per local faction (UEF steel blue / white, Cybran red / black,
    angular), procedural; from `data/factions/*.json` colours (no faction id in code).
  - Team colours: a colour-blind-safe palette option (Okabe-Ito based, 8 colours separable in deuteranopia /
    protanopia simulation) + pattern marks on minimap dots for teams; a test checks pairwise distance in simulated
    CVD space.
  - Layouts: `UiLayout` (pure) gives every panel rectangle for (width, height, scale, layout); 3 layouts; HUD clamped
    to a 16:9 centre band on ultrawide (option); test at 1280×720, 1920×1080, 2560×1080, 3440×1440 × scales 0.8 /
    1 / 1.5: no overlap, all on screen; `--ui-gallery` contact sheet; sandbox panel height stays fixed.
- Owns: `UI/Ui.cs`, new `UI/UiLayout.cs`, `UI/UiSkin.cs`, `Rendering/Shaders.cs` (one SDF text shader, rendering
  area, small); shared: every panel's rect code (one line each), `Menus/MenuUi.cs`.
- Depends on: nothing; best early (later modules draw with its frames). I12 for pictures.
- Research: INDEX "HUD" row (BAR `gui_*` look), none for SDF (raylib example `text_font_sdf`).
- Checks: layout test above; CVD test; screenshots of HUD, setup and settings at 1280×720 and 2560×1080 with UEF and
  Cybran; text frame cost unchanged ±0.1 ms.
- Risks: touches many files lightly: run alone or first in the wave; no sim change.

### I6 Input power (L, cut into I6a and I6b)

#### I6a Build input: hotbuild, grid menu, grids, walls, templates (M, prio 2)
- Goal: a FAF player builds a base without the mouse on the menu; lines, grids, walls and saved templates.
- Must-haves:
  - Hotbuild preset: one key per structure family (e.g. F = factory, E = extractor, P = power, T = defense ...),
    repeat to cycle tiers / variants available to the selection; a selectable key scheme in the Keys tab
    ("SupCom" default, "Hotbuild"), stored in `AppSettings.KeyBindings` as a scheme name + overrides.
  - Grid build menu option (section 3): 3 × 4 positional keys per category.
  - Build grid: Shift+Alt drag = rectangle of copies (rows × columns, gap 0 or 1 cell for adjacency); wall drag fills
    every cell between two points with wall segments; ghosts red where invalid; one queued Build order per copy,
    split among the selected engineers by nearest first (pure, deterministic order).
  - Templates: Ctrl+T over selected own structures = save as a template (relative cells, rotation) in the user
    folder JSON (`templates.json`, faction roles not ids, so a UEF template builds Cybran too); a template row in
    the build menu; R rotates; placement validity per piece.
- Owns: `Input/BuildPlacement.cs`, `Input/PlacementLine.cs` (→ `PlacementShapes.cs`), new `Input/Hotbuild.cs`,
  `Input/BuildTemplates.cs`, `UI/BuildMenu.Grid.cs`; shared: `Input/Hotkeys*.cs`, `Menus/KeyBindingsScreen.cs`.
- Depends on: nothing (sim needs no change: queued Build orders, track M row 24).
- Research: INDEX "HUD" (`gui_gridmenu`, `cmd_bar_hotkeys`), "Selection, orders input" (`keyboard_layouts.lua`).
- Checks: pure tests (grid / wall cells, split among engineers, template rotate and role mapping, scheme load);
  sim test that a 3 × 4 grid order builds 12 structures; screenshots with `--ui-place`-style hooks.
- Risks: hotkey clashes (table test); the AI is unaffected.

#### I6b Selection and order input (M, prio 2)
- Goal: FAF's selection comforts and the area commands; the keys other tracks need.
- Must-haves:
  - Area commands (M6 `AreaOrderCommand`): hold the order key / button and drag a circle = area reclaim, repair,
    capture, assist, attack; ring preview with the count of targets.
  - Smart box select: a box with combat units picks only them (engineers and structures need Alt or a box with no
    combat units); Ctrl+box = remove from selection; setting to turn it off.
  - Auto-group per factory ("new units join group N", factory panel chip); idle cycling keys (with I1).
  - Camera keys for track V V11 (tilt, follow, cinematic toggle) in the table; bookmarks saved per map / seed and a
    small list (Alt+B); "add" variants of the class filters (Ctrl+Alt+L/A/N/E).
  - Keys editor leftovers: second key per entry, Shift+K warning, search field, ReplayScreen honours modifiers.
- Owns: `Input/SelectionController.cs`, `Input/SelectionFilters.cs`, `Input/CameraBookmarks.cs`, new
  `Input/AreaOrders.cs`, `Input/AutoGroups.cs`; shared: `Input/Hotkeys*.cs`, `Menus/KeyBindingsScreen.cs`.
- Depends on: track M M6 (area commands); track V V11 (camera actions to bind).
- Research: INDEX "Selection, orders input" (`unit_smart_select`, `SelectedUnitsHandler.cpp`).
- Checks: pure tests (smart-select picks, area target count, bookmark save format, two-key binding rules); sim
  round trip of an area reclaim; `HotkeyTableTests` green.
- Risks: `SelectionController.cs` is large (475 lines): split into partial files first; I6a and I6b both touch
  `Hotkeys`: run in sequence or agree the new ids up front.

### I7 Replays, observers and the end screen (M, prio 2)
- Goal: a replay or an observed game can be followed like a broadcast: event markers, graphs, army panels; the end
  screen tells the story of the game.
- Must-haves:
  - Replay pre-pass: on opening a replay a worker thread runs it headless (same code as `Rts.Bench -- replay`) and
    collects score samples and events (commander deaths, nukes launched / landed, experimentals complete, armies
    defeated, big battles = kill bursts); cached next to the replay (`.idx`, versioned, rebuilt when missing).
  - Timeline: markers by kind with hover text, click = seek 10 s before; graphs strip under it (army value, income,
    score per army); speed buttons; keys for next / previous event.
  - Observer and replay panels: army value, mass / energy income, units by class, kills / losses, commands per
    minute; needs a snapshot view of `ArmyStats` for every army when the viewer may see all (one small field in
    `SimSnapshot`, filled every 10 ticks; not in `StateHash`).
  - Cinematic camera toggle (track V V11) and the AI intent overlay panel (track A A8 owns data and drawing; I7
    gives it a toggle and a place in observer / replay views).
  - End screen tabs: General (today), Units (built / lost / killed by class), Economy (income and spending graphs),
    Timeline (the replay markers); "Watch replay" button.
- Owns: `Menus/ReplayScreen.cs`, `Menus/EndScreen.cs`, `Menus/ScoreGraph.cs`, new `Persistence/ReplayIndex.cs`
  (client persistence area), `UI/ObserverPanel.cs`; shared: `SimSnapshot.cs` + `SnapshotWriter` (one view, core),
  `Menus/NetInGameScreen.Observers.cs`.
- Depends on: nothing for the timeline; A8 and V11 for their hooks.
- Research: INDEX "Replays, saves" (`AoE-1500-archers` p3), "Spectator camera" (`camera_player_tv`).
- Checks: index of a fixture replay equals a golden list (test); index build of a 20-minute replay ≤ 15 s Release;
  snapshot stats view absent for a playing viewer (fog test); screenshots of the replay screen and end-screen tabs.
- Risks: snapshot field must not leak to players (intel filter); replay index versioning.

### I8 Menus: map browser, lobby rows, loading screen, graphics presets (M, prio 1)
- Goal: setup and lobby offer every option the new sim rules add, with a map browser; the loading screen and the
  settings feel finished.
- Must-haves:
  - Map browser (setup and lobby): grid of thumbnails of `data/maps` + generated presets (baked by `MapPreview`
    code on a worker thread, cached in the user folder by file hash), size / players / water / biome / description,
    filters; the host's choice shows read-only to clients (**Plan:** the load-lobby leftover is E11's).
  - Option rows for track M M8 (share, restrictions as a checklist dialog, no-rush minutes) and track A A12 (AI
    personality, AIx multipliers) in `GameOptionsBlock`, setup and lobby; tooltips explaining each.
  - Loading screen: map thumbnail, players with faction and team, a tip from `data/ui/tips.json`, progress stages.
  - Settings: Graphics presets Low / Medium / High / Ultra (+ Custom) over track V's switches; "always show health
    bars", smart select, build menu kind, layout (I1-I6 settings rows land here); migration report dialog (**Plan:** E13 owns it, wave 14; here only its style) when a save
    loads with blueprint changes (persistence leftover); F12 screenshots to the user screenshots folder.
  - Main menu: Unit database (I4), Replays with the index (I7) entries.
- Owns: `Menus/SkirmishSetupScreen.cs`, `Menus/GameOptionsBlock.cs`, `Menus/LoadingScreen.cs`,
  `Menus/SettingsScreen*.cs`, `Menus/MainMenuScreen.cs`, new `Menus/MapBrowser*.cs`; shared: `Menus/LobbyScreen*.cs`
  (multiplayer area), `Menus/AppSettings.cs`, `Menus/GraphicsSettings.cs`.
- Depends on: track M M8, track A A12 (rows), track V switches (presets); the map browser needs nothing.
- Research: INDEX "Game options, victory, teams" (`modoptions.lua`), "Spectator camera, settings screen" (`gui_options`).
- Checks: pure tests (preset → switch values, thumbnail cache key, option rows ↔ `GameOptions` spec round trip);
  `Rts.Bench -- mp` with the new options; screenshots `--setup`, lobby, `--settings-tab graphics`, loading screen.
- Risks: lobby wire codec belongs to M8 / A12 (this module only draws); `LobbyScreen.cs` is 490 lines.
- **Plan:** the module that adds an option adds its plain row (M8 in wave 16, A12 in wave 22); I8 lays the rows out,
  adds the tooltips and the restrictions dialog.

### I9 Sound identity, acknowledgements and the audio test harness (M, prio 1)
- Goal: UEF and Cybran sound different, every weapon class and unit size has its own voice, units answer clicks;
  every buffer is measured by tests, so sound work is verifiable without ears.
- Must-haves (harness first):
  - `Audio/AudioMetrics.cs` (pure): peak, RMS, an approximate K-weighted loudness (two biquads + mean square, LUFS-like),
    DC offset, duration, tail level (last 50 ms), spectral centroid and band energies (FFT, 1024 bins). Tests over
    every `SoundId` × variant: peak ≤ -1 dBFS, no NaN, |DC| < 0.01, loudness inside its class window (weapons,
    impacts, explosions by size, UI, alerts), duration bounds, tail ≤ -40 dB, centroid ordering per class (laser >
    cannon > explosion); the music and ambience streams rendered 60 s headless: no clipping, loudness window.
  - `--audio-dump DIR [--audio-only id,id]`: WAV per sound + a spectrogram PNG (log frequency) an agent can Read.
  - Recipes by (faction, weapon class, size): UEF ballistic / gauss / missile / flak / artillery, Cybran laser /
    electron bolter / EMP / proton / torpedo; impacts by size and target (ground, unit, shield, water); faction from
    the firing unit's blueprint (`data/factions` sound style key, not a unit id); U1 `Sounds` hooks override.
  - Engine and motion loops: aircraft fly-by (doppler-like pitch from the snapshot velocity), experimental
    footsteps and hover hum, ship wakes; at most 8 loop voices nearest the camera.
  - Selection / order acknowledgements: short procedural chirps per faction × class (land, air, naval, engineer,
    commander, experimental), rate-limited, setting "Unit responses" on / off.
- Owns: `Audio/Synth.cs`, `Audio/SoundBank*.cs`, `Audio/GameAudio*.cs`, new `Audio/AudioMetrics.cs`,
  `Audio/AudioDump.cs`, `Audio/MotionSounds.cs`; tests `tests/Rts.Client.Tests/AudioMetricsTests.cs`, `SoundBankTests.cs`.
- Depends on: nothing (U1 `Sounds` hooks optional).
- Research: none (no BAR sound code is reusable: INDEX "Voice and text notifications" says sounds are not reusable).
- Checks: the tests above; startup synthesis time ≤ +30 % of today's (print it); `--audio-dump` sheet read by the
  agent and by the owner once (owner listening pass, section 6 Q4).
- Risks: startup time (synthesize on the worker thread as now); voice-pool limits; no sim change.
- **Plan:** I9 also adds the chat / player joined / player left sounds (track E's leftover, ROADMAP 550).

### I10 Mixer bus and adaptive music (M, prio 2)
- Goal: distant battles sound distant and muffled, big rooms of sound do not clip, the announcer is always heard, and
  the music follows the battle like SupCom's calm / battle switch, without hard cuts.
- Must-haves:
  - Own mixer (`Audio/Mixer.cs`): one-shot voices rendered into the existing real-time stream path (the
    `AmbientSynth` `AudioStream`), each with gain, pan, one-pole low-pass by distance and zoom (cutoff 18 kHz near →
    1.5 kHz at range), a send to one Freeverb-style reverb (send rises with distance), buses SFX / UI / music /
    ambience / voice, a limiter on the master; priority classes (strategic > experimental > commander > weapons >
    impacts > motion) with voice stealing at a fixed voice count (e.g. 48).
  - Ducking: SFX and music −6 dB while the announcer speaks, −10 dB under the nuke flash; attack / release ramps.
  - Adaptive music: an intensity value (own units damaged per second, enemy army value in view, commander under
    attack) with hysteresis drives layers of the generative score: calm pad, pulse, percussion, low FM "brass";
    stingers for experimental detected, nuke detonation, victory, defeat; menu theme separate.
  - Biome ambience beds: temperate birds / wind, desert dry wind, tundra howl, lava rumble, tropical insects and surf
    near water (biome from the map; no sim effect).
- Owns: `Audio/AudioEngine.cs`, `Audio/AmbientSynth.cs` (split into `Music*.cs`, `Ambience.cs`), new
  `Audio/Mixer*.cs`; shared: `Audio/AudioSystem.cs`, `Menus/SettingsScreen.cs` (bus volume rows).
- Depends on: I9 (harness to verify the mix; recipes may land in either order).
- Research: none in INDEX (Freeverb and one-pole filters are textbook; DSP already in `Synth.cs`).
- Checks: headless mixer tests (1,000 simultaneous voices → no clipping, limiter gain reported; low-pass at range
  lowers the centroid by ≥ 50 %; ducking depth while a voice line plays; intensity → layer gains with hysteresis on a
  scripted event series); mixer CPU ≤ 1 ms per 10 ms block at 48 voices (measured in a test).
- Risks: audio thread underruns (block size, no allocation in the callback); raylib stream latency; Windows device.

### I11 Announcer completion and a better voice without new tools (S, prio 2)
- Goal: the announcer says everything SupCom's says, and sounds like a military radio rather than a bare espeak voice.
- Must-haves:
  - New lines (verify SupCom's list): victory, defeat, own commander destroyed, commander health critical (< 25 %),
    nuke armed / anti-nuke armed (silo stockpile 0 → 1), transport full, player left / rejoined / defeated,
    game paused / resumed (multiplayer), mass / energy storage full (rate-limited), ally requests help (alert ping),
    strategic missile intercepted; text in `lines.json`, files regenerated with `tools/voice/generate.py`.
  - "Radio" post-processing done in C# at decode time (`VoiceAnnouncer`, no tool needed): band-pass 300-3,400 Hz,
    soft compression, a touch of saturation, a 60 ms squelch click before and after, optional faint noise bed; espeak
    variant / speed / pitch tuned in `generate.py` (flags only). Setting "Voice style: radio / clean".
  - Use `LaunchView.Kind` (tactical / strategic; **Plan:** added by M1, wave 14) so the voice stops guessing from the
    effect size.
- Owns: `data/audio/voice/`, `tools/voice/generate.py`, `Audio/VoiceAnnouncer.cs`, `Audio/GameAudio.Voice.cs`,
  new `Audio/VoiceRadio.cs`; shared: `Audio/VoiceLines.cs` (`VoiceIds`).
- Depends on: nothing; I10 for ducking (works without it).
- Research: INDEX "Voice and text notifications" (`snd_notifications` event list as a checklist).
- Checks: `VoiceTests` extended (every new id has a file; radio filter output: peak ≤ -1 dBFS, centroid inside the
  band); `--voice-test` prints all lines.
- Risks: espeak present only on the dev machine (files are committed, as today); no sim change.

### I12 Unit portraits baked from the models (S, prio 2)
- Goal: build buttons, the selection panel, the database and the sandbox catalog show a picture of each unit.
- Must-haves: at startup (after the models are built) render every blueprint's mesh into an atlas (offscreen
  `RenderTexture`, 3/4 view, key light, neutral team colour with an army tint mask), 64 px and 128 px cells; built in
  frames spread over the loading screen (≤ 1.5 s total for ~180 blueprints); fallback = today's glyph; the strategic
  glyph overlaid in a corner.
- Owns: new `Rendering/PortraitBaker.cs`, `UI/UnitIcons.cs` (draw path); shared: `Menus/LoadingScreen.cs`.
- Depends on: I5 (frame style). It bakes the models it finds: when a model changes, its picture is made again by itself.
- Research: none.
- Checks: every blueprint gets a non-empty cell (alpha coverage > 5 %, test with a hidden window or in the client
  test that already opens GL, else a screenshot check); timing printed; screenshots of build menu and database.
- Risks: GPU memory (atlas 2048² × 2), GL state leaks into the frame (reset after the bake).

### Order inside the track
**Plan:** waves (ROADMAP2 section 6): I5 wave 13; I9 wave 15; I3 wave 16; I1, I10 wave 17; I4, I6a wave 18; I2, I8
wave 19; I6b, I12 wave 20; I7, I11 wave 21.
1. **I5** first (font, frames, `UiLayout`: everything after draws with them) and **I9** in parallel (audio harness;
   different folder).
2. **I1** and **I3** in parallel (top bar vs in-world overlays; shared `GameSession.cs` draw calls only); **I11** any
   time (small, audio files).
3. **I4** (after track U U1, or with today's fields) and **I6a** in parallel; **I10** after I9.
4. **I2** once track M M2 / M5 / M6 commands exist (or in two passes); **I6b** after M6 and V11.
5. **I8** after M8 / A12 / track V presets; **I7** any time after I5 (A8 / V11 hooks when ready); **I12** any time after I5.
Never in parallel: I1 with I2 (`Hud.cs`), I6a with I6b (`Hotkeys`, `KeyBindingsScreen`).

## 5. Leftovers of the first plan in this track
| Leftover (source line) | Still open? (evidence) | Module or "drop: why" |
|---|---|---|
| ROADMAP 460-462 (7b): bookmarks per session, no list; no "add" class filters; Ctrl+A/Z/C, Alt+1-5, pings tested only by hooks | open (docs: input-ui.md "Order input") | I6b |
| ROADMAP 566-567 (10b-1): second key per entry, Shift+K warning, Keys search, ReplayScreen ignores modifiers | open (docs: input-ui.md "Keybindings") | I6b |
| ROADMAP 573-575 (10b-2): bookmarks saved per map + list, add variants, sandbox "select own only" | open (docs) | I6b (sandbox option: drop, enemies are selectable by design, sandbox.md) |
| ROADMAP 656: drag-to-place lines | done: `Input/PlacementLine.cs` (code) | drop: done (grids / walls / templates in I6a) |
| ROADMAP 656: custom font | open: system TTF lookup in `Ui.GetFont` (code) | I5 |
| ROADMAP 656: kills in snapshot | open (docs) | I7 (stats view) |
| ROADMAP 692: a human listening pass on the sounds | open | I9 (objective checks) + owner Q4 |
| ROADMAP 705: select enemy units for the actions | done for sandbox any-army control (sandbox.md) | drop: done |
| ROADMAP 782: F12 screenshots go to the cwd | open (HISTORY 729) | I8 |
| ROADMAP 896-898: voice lines victory / defeat, own commander lost, allied pings; nicer voice | open (19 lines, code) | I11 (second language: drop, localization cut) |
| ROADMAP 558: load lobby map panel / options look editable for the host | open (HISTORY 1410) | **Plan:** E11 (track E) |
| HISTORY 1621: no UI shows the save migration report | open (docs) | **Plan:** E13 (track E); I8 styles it |
| HISTORY 689: frame-timing text over the diplomacy header | open (top bar draws stats, code) | I1 |
| HISTORY 1269: perf overlay over the help overlay in `--demo` | open (docs) | I1 |
| HISTORY 1516: launches carry no kind (voice guesses from effect size) | open (docs) | I11 (asks track M for the field) |
| HISTORY 1825: chat lines during the catch-up not shown | open (docs) | track E (net) |
| HISTORY 1877: sandbox panel height changes when a selection appears | open (docs) | I5 (layout) |

## 6. Questions for the owner
1. **Ship a free font file?** Today the game uses whatever DejaVu / Liberation / Segoe font the machine has, and a
   tiny bitmap font when none is found. A font file (DejaVu Sans or Noto Sans, free licences) in `data/fonts/` is not
   art made for the game, but it is a non-procedural asset. Recommendation: yes, one font family, so the game looks
   the same on every machine.
2. **Default keys:** keep today's SupCom-like keys as the default and offer the FAF "hotbuild" scheme and the grid
   build menu as one-click options? Recommendation: yes.
3. **Unit responses:** SupCom units answer with short sounds, not speech. Add procedural chirps per faction and class
   (on by default, a setting to turn them off)? Recommendation: yes.
4. **One listening pass by the owner** after I9 and I10 (about 10 minutes with `--audio-dump` and a sandbox battle):
   the tests prove levels and spectra, not taste. Recommendation: yes, once per audio module.

**Plan:** questions 2 and 3 are decided under the owner's rule (ROADMAP2 section 13, item 10); question 1 is owner
question 7 and question 4 is part of owner question 2 of ROADMAP2 section 14
(answered on 2026-11-16: the defaults stand).
