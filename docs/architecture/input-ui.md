# Input, HUD and UI

Selection and orders from mouse and keyboard, the hotkey table and its rebinding, the HUD panels, the minimap,
notifications and pings.

**Contracts of this area**
- `Input/Hotkeys.cs` is the one key table. Input code never reads a raw key for a game action; `HotkeyTableTests`
  fails on clashes and on keys polled outside the table.
- Input changes the game only by sending `Command`s.
- Pure helpers (`SelectionMath`, `SharedHotkeys`, `MinimapView`) call neither the doors (platform.md) nor raylib and are unit-tested.
- Every map ↔ screen conversion on the minimap goes through `MinimapView`.

Files and top-level types of this area: [index/input-ui.txt](index/input-ui.txt) (generated).

## Selection, hotkeys, gameplay toggles (from "Client")

- `Input/SelectionController`: selection, control groups, right-click orders, attack-move and patrol modes;
  (R1) The unit under the cursor: `SelectionController.PickUnit` over `Input/UnitPicker.cs` (all units projected once per snapshot,
  camera and window size, shared by every caller: ask it as often as needed, never project units one by one with `Draw3D.WorldToScreen`).
  (R3) A click, a box, the on-screen keys and "nearest unit" go by the place a unit is DRAWN at (`PoseTable.PlaceAt`), not by the tick's: the
  picker's list holds for the whole tick, with how far each unit can get in it, and only the few within reach of the mouse are placed for the
  frame. Box, double-click and keys: `ScreenSelection` (same file), on the click only; a unit behind the camera is on no part of the screen.
  `Input/ContextOrders` (engineers: wreck → reclaim, damaged/unfinished → repair, factory → assist) + `UI/CursorHint`.
  Builders for these context orders (`ContextOrders.IsBuilder`) = mobile units or engineering stations with build power;
  capturers (`IsCapturer`, the context Capture and the E toggle in `UnitToggles`) = mobile builders only: a station
  never captures. Every unit, the orbital Novax satellite too, is picked, box-selected and ringed at its 3D
  place (`SelectionController.PickUnit` / `BoxSelect`, `UI/SelectionBrackets`), so no special case for height.
  `UI/UnitIcons` (strategic icon colour + label): stations take the engineer colour; an Orbital unit is labelled "SAT".
- `UI/Hud`: resources, selection summary, help. `UI/ResourceBar.cs` (drawn by `Hud`): the top mass / energy bar
  (stored/max, income, expense, net, flashing STALL below 100 % efficiency, hover tooltip; `RightEdge` = where the
  unit cap counter goes).
- **Hotkeys**: `Input/Hotkeys.cs` is THE key table (key(s), modifiers, scope, help group/text, `Share` tags for keys
  shared on purpose: D, E, U, M; `Pressed()`, `Label`, `Clashes()`, `Mouse` help lines). Input code reads keys from it
  (never a raw `Key` for a game action). Rule: a new key goes in the table; `HotkeyTableTests` fails on clashes
  and on keys polled in `src/Rts.Client` that are not in it. F1 / the top-bar "?" open `UI/HelpOverlay` (generated
  from the table; `--help-overlay` for screenshots). Tooltips show keys through `Hotkey.Label`.
- Selection/UX: fire state Q / Shift+Q (`Input/FireStateToggle.cs`, "Fire" order button, unit panel order line);
  the idle engineer / factory avatars ("." / ","; Shift = all; `Input/SelectionMath`; I1, `UI/Avatars`);
  double-click / Ctrl+click = that type on screen (Shift / Ctrl+Shift add); double-tapping a control group centers the
  camera; minimap left click gives the current order mode's order there (`SelectionController.IssueAtWorldPoint`);
  `OrdersPanel` adds columns (max 3 rows); the unit panel uses a compact header when ≥ 2 extra rows follow; a mixed
  selection shows idle/fire-state counts and type buttons (smaller when many; Ctrl+click = that type on screen).

- Gameplay toggles (unit panel buttons + hotkeys): pause H (`SetPausedCommand`), dive/surface D (subs), capture E
  (then click an enemy; engineers also capture with a context right-click on enemies, `CursorHint` shows it).
  D and E are shared with the transport orders (`Input/SharedHotkeys.cs`, pure): E = transport-to when transports are
  selected, else capture; D = subs dive/surface AND aircraft dock (a mixed selection does both); the Capture button
  shows no key while E means transport-to. Right-click priority (`ContextOrders.Evaluate`): enemy → capture (only
  engineers/commanders selected, at least one mobile) or attack; own finished unit → Load / Pick up / Dock (transport rules, local army
  only) before the builder actions; ground → reclaim a wreck, else Unload (loaded transports), else move. The unit
  panel shows veterancy and adjacency bonuses and capture bars; `Input/AdjacencyPreview` draws lines to neighbours
  that would give/receive a bonus while placing a structure; Structure drags
  (`Input/BuildPlacement` = input and ghosts, `Input/PlacementShapes` = pure layout): Shift+drag a line, Shift+Alt+drag a
  rectangle (`BuildGap` = 0 / 1 free cells), a drag with a wall section (with or without Shift) every cell to the cursor,
  4-connected. During a placement Shift+Alt+left is this drag, never a ping. A drag never lays more than the builders' free order places (true queue length, `UnitView.OrdersQueued`; with none it sends nothing); a line goes to all builders with room, a
  rectangle or a wall is split among them, nearest first. Extractors are never dragged.
- Commander toggles and their buttons: `Input/UnitToggles.Overcharge.cs` (O, `OverchargeSelection` of the selected
  commanders: count, armed, ready = army stores ≥ MinEnergy; sends `SetOverchargeCommand`, armed =
  `UnitFlags.Overcharge`; `OverchargeOf(bp)`); `UI/OverchargeButton.cs` and `UI/TeleportButton.cs` (glyph + tooltip of
  the Overcharge and teleport buttons, drawn by `OrdersPanel`; the teleport one reads `TeleportInput.TeleportSelection`;
  (M5) a right-click on the Overcharge button toggles auto-Overcharge, `OverchargeButton.ToggleAuto` →
  `SetAutoOverchargeCommand`, shown as an "A" badge (`AutoOn`, from `UnitFlags.AutoOvercharge`) and a tooltip line).
  `UI/CargoPanel.cs` (called by `UnitPanel`): cargo bar with icons of the carried units and the aircraft fuel bar for
  one unit (`DrawSingle`), summed cargo / lowest fuel for several (`DrawMulti`); also `TransportGlyphs`, the transport
  order button glyphs of `OrdersPanel`.

## Order input and notifications (from "Orders & selection UX", wave 7b)

- **Client input:** `SelectionFilters` (Ctrl+Z / Ctrl+Shift+Z same types, Ctrl+A combat, Ctrl+Shift+L/A/N/E, Ctrl+C
  commander), `CameraBookmarks` (Alt / Ctrl+Alt+1-5, per session), `CameraFollow` (V11, Ctrl+F: the camera follows the
  centroid of the units selected at the press in the latest snapshot; again, any pan or the last death ends it;
  `RtsCamera.Following` / `FollowPoint`, the wheel then zooms about the centre), free look (owner session 2026-12-01: hold
  `Hotkeys.FreeLook`, W, and move the mouse, client.md "RtsCamera"; `RtsCamera.KeysEnabled` = false while typing),
  `FormationDrag` (right-drag), `WaypointEditor`
  (left-drag a marker, Del), `PingInput` (Alt+left / Alt+Shift+left / Alt+right on map and minimap, Y; Backspace =
  `AlertLog.NextJump`). All keys are entries of `Hotkeys`. `Input/OrderEditMath.cs`: the raylib-free helpers of
  `FormationDrag` and `WaypointEditor` (drag threshold, hover radius, facing from a drag, waypoint marker groups),
  unit-tested by `OrderEditMathTests`. `Input/OrdersUiDemo.cs` (created by `GameSession` from `ClientOptions`): the
  `--ui-formation` / `--ui-waypoints` / `--ui-pings` screenshot hooks (spawn tanks, freeze the preview, raise pings).
- **Notifications:** `AlertMonitor.Poll` (GameSession, every frame, with or without an audio device) compares the
  previous and current snapshot + new effects: own / allied health drops (the list `UnitList.Hit`, passed in by the caller), own complete structure `UnitDeath`, own
  structure `BuildComplete` (an upgrade keeps the unit handle, so "same handle, other blueprint in prev" = upgrade done),
  unit cap reached, new pings. Every alert with a position goes to `SelectionController.Alerts` (`AlertLog`: merges a
  kind within 30 u / 8 s, minimap flash 4 s, Backspace cycle); toasts + sounds go through `GameAudio.Notify` with
  per-kind cooldowns (own attack: only off screen, 25 s; commander 20 s; ally 30 s). `PingMarkers` draws pings on the
  map (screen space) and pings + flashes on the minimap. Screenshot hooks: `--ui-formation`, `--ui-waypoints`, `--ui-pings`.

## Minimap options (from "Terrain self-shadows, unit LOD, minimap options", 9b-2)

- Minimap: `MinimapView` (pure) = size steps 75-175 %, zoom steps 1-8× (wheel over the minimap), `Virtual` = the
  whole map's screen rectangle (zoom centred on the camera focus, clamped to cover the panel); every map↔screen
  conversion (dots, fog, pings, clicks) goes through it, drawn under a scissor; view frozen while dragging.
  `Minimap.Options.cs`: hover buttons (− + size, Z− Z+ zoom, R resources, U units, T trees) and the tree layer.
  Settings tab "Minimap" (size, zoom, resources, units, trees) saved in `AppSettings`; `--minimap
  size=1.5,zoom=3,resources=off,units=on,trees=on,buttons=on` overrides for one run.

## Keybindings (10b-1, client only: `Input/Hotkeys.cs`, `Input/Hotkeys.Bindings.cs`, `Menus/KeyBindingsScreen.cs`)
- **Override layer**: `Hotkey.DefaultKeys/DefaultMods` = the table (never changed); `Keys/Mods/Label` = the effective
  binding (`SetBinding`, `Label` cached, no per-frame allocation). `Hotkey.Id` = the field name in `Hotkeys` (assigned
  by reflection after `Groups`; `Hotkeys.ById`). The table is kept clash-free: `TryBind` refuses a clash (same key +
  mods, overlapping scopes, no common `Share` tag = the old `Clashes` logic), `TrySwap` gives the clashing entries the
  old binding (refused when one is fixed, has another key count, or a third entry would clash), `Reset` (= TryBind to
  the default, refused/swappable the same way), `ResetAll`. `Hotkeys.Revision` counts changes.
- **Key schemes** (`KeyScheme`, Keys tab): SupCom (the table as written) and Hotbuild. A scheme changes only the *base*
  binding (`Hotkey.BaseKeys/BaseMods`; `IsDefault` and Reset mean the base): in Hotbuild the entries marked `HotbuildAlt`
  take Alt and the family keys (scope `HotkeyScope.Hotbuild`, one per structure family) become active, live with the build
  menu (`Overlaps` treats the scope as BuildMenu); a family letter with Alt down does not fire. The player's own
  bindings are kept apart from the base and survive every switch and load; where one takes a key that the scheme gives
  to another entry, the player's wins and that entry has no key. `Input/Hotbuild.cs` (pure): families come from
  `UnitCategory` only, never unit ids; the same key again takes the next structure of the family that the selection
  can build, highest tier first, experimentals last.
- **Rules**: one key or alternatives (`alt: true`: = / keypad +, Enter / keypad Enter, T / Tab, F10 / `, dialog keys)
  rebind to ONE key + mods; a row of slots (arrows, PgUp/PgDn, 0-9, 1-5, Z X C V B N, Ctrl+Shift+L A N E) rebinds as a
  whole row (same number of distinct keys, one modifier set; the capture asks key 1 of N…); entries on Esc (`Menu`,
  `DialogCancel`) are fixed (Esc cancels the capture). Modifier semantics unchanged: Ctrl must match, Shift/Alt free
  unless bound. Held keys (`Down(i)`) follow the same rule, so the camera arrows / PgUp / PgDn now stop while Ctrl is
  held (before 10b-1 they ignored modifiers); exact Ctrl keeps a WASD pan from firing on Ctrl+A (select all combat units).
- **Shared keys** (D, E, U, M) resolve by selection only while both entries still have the same binding
  (`Hotkeys.SameBinding`): split, each key does its own action (UnitToggles capture, TransportInput unload vs upgrade,
  GameAudio mute vs move, OrdersPanel capture label).
- **Saved** in `AppSettings.KeyBindings` (string, the player's bindings only, plus the scheme when not SupCom): `"v3;scheme=Hotbuild;Stop=Ctrl+F11"`
  (the names of `Key`, platform.md; digits also "1"). `AppSettings.Load()` → `Hotkeys.LoadBindings` (reset + apply). `ApplyBindings`
  skips unknown ids, bad keys/mods, invalid counts and fixed entries, then undoes the later-applied entry of any clash
  pair (a saved swap loads because all are applied before the check). An entry newer than the string (`Hotkey.Since`),
  or one that depends on the scheme, gives up its key to the player's binding instead. `--bind "Id=Spec,..."` applies on top for one
  run (screenshot runs never read settings.json); the Keys tab writes `ExportBindings()` on close only when it changed.
- **Screen**: Settings tab "Keys" (`--settings-tab keys`, also from the pause menu's Settings): the table by help
  group, scrollable; click = capture (`UserInput.NextKey`, mods held at the first key), right click / "Reset" = default,
  "Reset all"; a clash opens a prompt (Swap / Cancel); `Capturing` keeps Esc from closing the settings. `--keys-capture ID`.
- **Input source**: `Hotkeys.Input` (`IKeyState`, the door `UserInput` by default) so tests drive `Pressed/PressedIndex/Down` without a window.
- **Key checks moved into the table** (they rebind now): camera pan/rotate/reset (`RtsCamera`: `Pan.Down(i)`,
  `Rotate.Down(i)`), mute/music (`GameAudio`), self-destruct dialog (`Hud`: DialogConfirm/Cancel, SelfDestruct),
  build/factory slot rows, tiers, category, repeat (`BuildMenu`, `FactoryPanel`), Rotate90, Fog, Perf, debug F9/F10,
  sandbox panel/console, upgrade U, quicksave/quickload (a raw key check → `X.Pressed()`).
- **Fixed on purpose** (not in the editor): Esc everywhere (menus, placement cancel, help close, order-mode cancel);
  modifier reads (Shift = queue/add, Ctrl/Alt clicks); text fields (`SandboxTextField`, `NetTextField`, `MenuUi`
  number fields, chat line), the sandbox console's Up/Down/Tab history keys, menu keys (`MenuUi.Key`, Enter/Backspace
  in lists), `ReplayScreen` (follows the rebound keys, modifiers ignored), `PingInput` mouse+Alt combos.

## Enhancement chain, leftovers, screenshot options (from "Selection overlays", 10b-2)

- **Enhancement swap / chain** (G11): the sim installs an enhancement only into an empty slot or onto its exact
  prerequisite, and `RemoveEnhancementCommand` clears a slot's whole chain at once in the command phase. So a click on
  a not-installed enhancement (amber "swap" button when the slot is taken or a prerequisite is missing) sends, per
  unit, Remove (if the slot holds something outside the target's chain) + the chain's first step in the same tick;
  `EnhancementChain` keeps the later steps client side and sends each when the previous one is installed. A step
  cancelled (Stop, Cancel), refused, or not started within 20 ticks drops the rest. No sim change; not saved.
- Leftovers: minimap zoom keys `Hotkeys.MinimapZoomIn/Out` (Ctrl+= / Ctrl+-, one wheel step, saved); the "Structure
  lost" toast skips units the player self-destructed (`AlertLog.NoteSelfDestruct`, matched by handle in the previous
  snapshot); `UnitPanel` groups the selection without LINQ (was ~180 KB/frame with 500 selected).
- CLI for screenshots: `--select "<what>@N"` waits until N units match (sandbox `--exec` spawns arrive later),
  `--select everything` = units + structures. These run in `UI/UiStartup.cs` (built from `ClientOptions`, `Update`
  once per frame before input): `--select`, `--ui-demo` (a small base via `DebugSpawnCommand`), `--ui-place`, `--mouse`.

## In-world feedback: order lines, cursors, selection brackets, health bars (I3, client only)

What units will do is drawn on the ground and the cursor says what a click does (SupCom 1). All of it reads the
snapshot only; the pure parts are tested without raylib in `InWorldFeedbackTests`.
- **Order queues** (`Rendering/OrderOverlay.cs`, 2D pass right after the scene composite, profiler lap "orders"): for
  every selected unit its queue from `SimSnapshot.Orders` (`UnitView.OrderStart` / `OrderCount`) as terrain-following
  polylines (`OrderOverlay.Subdivisions` / `StepFor` = points per leg by camera distance, projected in C# with one
  view-projection matrix per frame, `OrderOverlay.ScreenProjector`), 2-3 px wide (`Ui.S`), one glyph per order from
  `UI/OrderGlyphs.cs` (move chevron, attack cross, attack-move, patrol loop + the closing leg back to the first patrol
  point, guard / assist, reclaim, repair, capture, load / unload, ferry, teleport, launch; colours and shapes there, the
  set the command panel reuses), translucent footprints for queued builds of every selected engineer, and for selected
  factories the rally line + flag (a factory's own Move orders). Shift held = also the queues of the local army's units
  in view, dimmer. Cap per frame: the pure `OrderOverlay.Budget` (`MaxLegs` 1200, `MaxSegments` 5000, `MaxGlyphs` 600).
  `Rendering/OrderMarkers.cs` keeps the waypoint-editor markers and the formation preview.
- **Cursors** (`UI/Cursors.cs`): `Cursors.Choose(CursorInput)` (pure) maps the command mode
  (`SelectionController.CommandMode`) and the hovered context order (`ContextOrders` → `SelectionController.HoverAction`)
  to a `CursorKind` (move, attack, attack-move, patrol, guard, assist, reclaim, repair, capture, load, unload, teleport,
  launch, ferry, invalid = red slashed ring off the map); `Cursors.Frame` hides the OS cursor and draws the procedural
  sprite (an `OrderGlyphs` glyph by a pointer) as the last 2D draw. The OS cursor comes back over HUD panels and menus,
  while placing a structure, with nothing selected and during free look (`RtsCamera`); `Cursors.Reset` at session end.
  `UI/CursorHint.cs` keeps its badge for numbers (Reclaim +N mass).
- **Selection brackets** (`UI/SelectionBrackets.cs`, 2D lap "brackets"): four corner brackets round each selected
  mobile unit, sized from its screen radius (`SelectionBrackets.Size`, pure), army colour (`GameContext.ArmyColors`, so
  `TeamPalette`) lightened, a dark under-stroke up to `ShadowUpTo` selected units, the control group digit
  (`SelectionController.Group`, first group in keyboard order 1..9, 0: `BuildTags`) at the top-right corner (at most
  `MaxTags` per frame). Brackets fade out with the icon crossfade (icons mark selection themselves). Structures keep a
  green ground circle (`SelectionBrackets.Draw3D`, 3D pass).
- (R3) The overlays, bars, avatars, minimap dots and the placement ghost take their units from `UnitLists` and the selection as a `SlotSet`
  (rendering.md), filled once per frame by `GameSession`; dead handles fall out of it there.
- **Health bars** (`UI/HealthBars.cs`, 2D lap "overlays2d", after the icons): a bar above the bracket box, width by unit
  size within a band that follows the screen size (`HealthBars.Width`), height by `Ui.S`; green / amber / red
  (`Ui.Good` / `Warn` / `Bad`); a blue build bar (`Ui.BuildBlue`) while under construction; the shield bar above it
  from `SimSnapshot.Shields` (grey = recharging); veterancy pips (`Veterancy.Level`) at the right end; the fuel sliver
  of selected aircraft below. Zoom rule (`ZoomOf`, `Show`, pure): close (camera ≤ `CloseDistance` 95) = damaged,
  building and selected units; mid = selected only; icon zoom = no bars, a health tick under the icon of damaged units
  (`IconRenderer.SizeOf`). Settings → Gameplay "Always show health bars" (`AppSettings.AlwaysHealthBars`, read per
  frame) = every unit at close and mid zoom. On Vulkan the card draws the same bars (`UnitMarks`, rendering.md), by the pure rules of `HealthBars`.
- `UI/RectBatch.cs`: the brackets' and bars' rectangles go into one managed `QuadBatch` drawn with raylib's default
  shader (one `DrawMesh` per pass instead of a `Draw2D.Rectangle` each).
- Screenshot hooks (`Input/OrdersUiDemo.cs`, `ClientOptions.UiOrders` / `UiCursor`): `--ui-orders x,z` = 10 tanks with
  4 queued orders, 3 engineers with 6 queued builds and a factory with a rally point, the other queues as if Shift were
  held (`OrderOverlay.ForceShift`); `--ui-cursor KIND|all` = that cursor at the screen centre, or a labelled sheet of
  every cursor. Screenshot runs hide no cursor otherwise.
- Cost (Release, 1920×1080, 500 selected tanks): `props+sel3d` 1.10 → 0.07 ms (no 90-segment circle per unit),
  bars 0.22 → 0.09 ms (`overlays2d`), brackets 0.29 ms, order lines 0.01 ms (no queue).

## Top bar, avatars and control groups (I1, client only: `UI/TopBar.cs`, `UI/TopBarPlayers.cs`, `UI/ControlGroupBar.cs`, `UI/Avatars.cs`, `UI/StallPanel.cs`, `UI/TopBarGallery.cs`)
The top of the screen reads like SupCom's; developer numbers are not on the HUD. Every panel has its own file and a
slot in `UiLayout.Compute` (`Avatars`, `Groups`, `Players`), a `HudHide` flag (`Commander`, `Groups`, `Players`; `Idle`
= the idle avatars) and a Settings "Shown panels" toggle; pure logic is tested without raylib (`TopBarTests`,
`UiLayoutTests`).
- `UI/TopBar`: the bar drawn by `Hud` (resources via `ResourceBar`, unit counter, buttons) plus the game clock
  (`TopBar.Clock(tick)`: m:ss / mm:ss, h:mm:ss from an hour, from `SimSnapshot.Tick`), the speed (`SpeedLabel`, "x2") and
  a PAUSED badge. `TopBar.ObjectiveLine(GameOptions)` = victory rule, cap and options summary
  (`GameOptions.Describe()`), `GameContext.Objective`, drawn under the pause panel (`Menus/InGameScreen`) and at the
  bottom of `DiplomacyPanel` (F4). fps / tick / sim ms live in the F8 `Rendering/PerfOverlay` (hidden by default, under
  the bar, not drawn while the help overlay or the diplomacy panel is open; `PerfOverlay.ShownHeight` moves the players
  strip below it).
- `UI/TopBarPlayers` (top right, below the bar): `BuildRows(armies, local, seeAll)` = my team first, team number, living
  before defeated, score descending, index; colour = `GameContext.ArmyColors` (team palette, `cvd` included), name,
  units, score, defeated = struck through, `T<n>` only for shared teams. Enemy unit counts are shown as "—" unless
  observer / replay (`ArmyView` is unfiltered in the snapshot: the strip hides them itself); header click collapses
  (sandbox: collapsed by default). The strip asks `Reserve` pixels of height; `UiLayout` shortens it so the sandbox
  column keeps `SandboxMinH` and hides it when not even the header and one row fit.
- `UI/ControlGroupBar`: one chip per non-empty group (`SelectionController.Group(digit)`): digit, count, glyph of the main
  type (`MainType` = most numerous blueprint, ties to the lowest id); click = select, double-click = centre,
  hidden when no group is set. `SelectionController.SetGroup` / `RecallGroup` serve `--ui-groups 1=army,2=engineer`
  (`UiStartup.Matches`, screenshots).
- `UI/Avatars`: left column under the bar: the commander (health ring `HealthColor`, red flash `FlashAlpha` when hit,
  click = select, Shift = add, double = `CenterOn`), idle engineers and idle factories with counts, click cycles
  (Shift = all). `Avatars.Build` orders / filters the slots by `HudHide`.
- `UI/StallPanel`: hover (or click to pin) the mass / energy group of `ResourceBar` = a panel from
  `ArmyView.EconBreakdown` (M2: filtered by the snapshot writer to the local army and allies): totals, demand per
  `EconCategory` (`Rows`, largest first, share), top five consumers, click one = select it. `--ui-stall mass|energy`
  pins it at start.
- `UI/TopBarGallery.Tile` adds the chips and avatar column to the `--ui-gallery` tiles.
- Known limits: `Hud.HudInput` takes `TopBarPlayers.Reserve` and `PerfOverlay.ShownHeight` from client statics (one frame
  of lag at most) because `SandboxPanel` calls it on its own; at UI scale 1.5 on 1280×720 the players strip does not fit
  and is hidden.

## AI intent overlay (A8, client only: `UI/AiIntentOverlay.cs`, `UI/AiIntentOverlay.Layout.cs`)

- F11 (`Hotkeys.AiIntent`, scope Game) or `--ai-intent` toggles `AiIntentOverlay` (held by `GameSession`, drawn after
  the pings, under the HUD; not in shot-list frames). On, it sets `SimRunner.IntentArmy = AllArmies` (off = `Off`: no
  view is built) and draws `SimSnapshot.AiIntents`: one card per AI army (title in the army colour of
  `GameContext.ArmyColors`, i.e. `TeamPalette`; `Ui.Panel` frames, `Ui.Bar`s): plan (eco phase, main army state and
  size, groups), objective with own / required strength and a ratio bar (`Ui.Good` at >= 1, else `Ui.Warn`), mass /
  energy stored, latest factory and engineer choice with the runner-up, the last decisions with game time and manager;
  on the map each objective ringed in the army colour with the ratio and a line from the army's centre. The sim decides
  who gets the views (core.md, ai.md "Intent log": observers, replays, reveal-all, sandbox, cheats on); a playing army
  under fog gets none and the overlay shows one hint line.
- `AiIntentLayout.Compute` (pure, `AiIntentOverlayTests`): cards down the right edge under the top bar and the F8 line
  to 70 % of the height, width min(430 px × S, 42 % of the screen); as many decision rows as the busiest army has
  and fit (5 down to 0), then a second column, then cards left out. `AiIntentLines` builds the card texts.

## Unit card and unit database (I4, client only: `UI/UnitCardModel.cs`, `UI/UnitCard.cs`, `UI/UnitCard.Layout.cs`, `UI/UnitCard.Matchup.cs`, `Menus/UnitDatabaseScreen.cs`)

- `UnitCardModel` (pure, no raylib, `UnitCardModelTests`): one card per blueprint, built once and cached per `BlueprintDb`
  (`For(db, index)`): name, faction, tier, role tagline, cost and build time, health, regen, armour class, speed / turn /
  fuel, intel radii, one `WeaponRow` per weapon (target layer, damage × projectiles × salvo, cycle, DPS, range, min
  range, AoE, projectile speed), DPS per armour class (`ArmorTable`), mass per DPS and per health, abilities
  (`UnitAbilities`, toggles), upgrades to / from, enhancement slots, "kills a T1 tank of the enemy faction in N s" (the
  enemy faction and its T1 tank by role, never ids). DPS is the balance tools' rule (fidelity.py, `BalanceSheetTests`:
  damage × projectiles × salvo shots or beam pulses × DoT pulses over 1 / RateOfFire + RackReload); `UnitIcons.Dps` /
  `MaxRange` delegate to it. `Compare(db, a, b)` = the differing rows with the better side (cached per pair);
  `UpgradeUi.StatChanges` (the upgrade tile) takes its non-cost rows.
- `UnitCard` draws it with I5's frames (`Ui.Panel`, skins): `Request(...)` from the hovered build item (`BuildMenu`,
  `FactoryPanel`, sandbox units panel; with the time at the selected builders' rate) and `DrawPending()` after
  `Ui.DrawTooltip` (`Hud`, `SandboxController`); Alt held over a second item = side-by-side compare against the last
  item hovered without Alt; `HoverWorld` (from `GameSession.Frame`) = the live card of an own or visible enemy unit
  after 0.35 s of mouse rest (`LiveUnitInfo` from `UnitView`: health, veterancy, kills, fuel, cargo, build progress;
  pick every 6 frames, off in screenshot runs). `UnitCard.Layout.cs`: `CardLayout` = text / fills relative to the top
  left, built once per (blueprint, context, width, UI scale) and replayed with no allocation per frame; `BuildCard`,
  `BuildCompare`. `--unit-card BP[,BP2]|live` pins a card, a compare or the live card of the unit nearest the centre.
- `UnitMatchups` (`UnitCard.Matchup.cs`, pure, cached per blueprint): "beats / beaten by" = equal-mass Lanchester ratio
  (DPS against the other × health / mass², this side over the other) against the enemy faction's armed mobile units of
  the same tech that it `Meet`s (a shared surface: land; water; hover and amphibious both; or one of them flies);
  >= 1.25 beats, <= 0.8 beaten by, top 5 each; unarmed units get none.
- `Menus/UnitDatabaseScreen.cs`: `UnitDatabaseView` = filters (faction, `SandboxCatalog` kinds and tiers, search with
  `SandboxTextField`), the list (Up / Down), the card column (scrolls), the matchups (click = open, hover or Alt over a
  list row = the compare). `UnitDatabaseScreen` = the view over the menu backdrop (main menu entry, `--unit-db [BP]`);
  in a game F12 (`Hotkeys.UnitDatabase`) draws the same view as an overlay (`InGameScreen` / `NetInGameScreen` state
  `Database`, the game not interactive under it): single player paused while open, multiplayer runs on (the lockstep
  never stalls). `--unit-db` with game flags opens the overlay ~15 frames before the capture.

## Interface look: font, HUD layout, frames, faction skins (I5, client only: `UI/Ui.cs`, `UI/Ui.Frame.cs`, `UI/UiFont.cs`, `UI/UiLayout.cs`, `UI/UiSkin.cs`, `UI/TeamPalette.cs`, `UI/UiGallery.cs`)
- `UI/Ui` is the immediate-mode toolkit every HUD panel and menu draws with: scale (`Ui.S` = `UiLayout.AutoScale`
  (min(w/1280, h/720) clamped 0.75..2.5) × `Ui.UserScale` (settings "UI scale" 0.8..1.5); `Ui.P(px)` / `Ui.F(px)` =
  scaled pixels / font size), colours, text, panels, buttons, bars, tooltips.
- Font: one family ships with the game, `data/fonts/DejaVuSans.ttf` + `DejaVuSans-Bold.ttf` (+ `LICENSE-DejaVu.txt`);
  `UI/UiFont` (pure, `UiFontTests`) lists the files to try (the shipped ones, then system TrueType fonts as a fallback;
  raylib's built-in font only if none loads) and the size rule: text `>= UiFont.SdfMinPx` (20 px) is drawn from one
  signed-distance-field atlas per weight (`SdfBaseSize` 40, raylib `LoadFontData(FontType.Sdf)` + `GenImageFontAtlas`),
  smaller text from a bitmap atlas rasterised at its exact size (cache of `MaxBitmapFonts`). All text goes through one
  shader, `Shaders.UiTextFs` (rendering.md), a superset of raylib's default fragment shader: a texture whose size is the
  SDF canvas (`UiFont.SdfCanvas`, the height made odd, no other texture matches) is read as a distance field.
- `UI/UiLayout` (pure, `UiLayoutTests`): every HUD panel rectangle comes from `UiLayout.Compute(HudLayoutInput)` →
  `HudRects` (`Band`, `Top`, `Minimap`, `Avatars`, `Groups`, `Players`, `Info`, `Orders`, build slot, enhancement slot, `Sandbox`).
  `HudLayout` = `SupComBottom` (the pre-I5 arrangement: minimap bottom-left, info, orders, build menu along the bottom),
  `CompactFaf` (minimap top-left, the bottom row starts with the info panel), `MinimapRight` (minimap bottom-right);
  `HudHide` flags hide the minimap / unit info / idle avatars / commander / control groups / players strip (hidden minimap: the avatar column takes its corner; with it shown the minimap stays below the avatar column, `UiLayout.TopLeftBlockH`).
  `HudCentreBand` keeps the HUD inside a centred 16:9 band on ultrawide screens (the top bar follows the band).
  Rules: the minimap shrinks (not below 0.75 of its size) to fit the height and to leave info + orders + a build slot of
  `P(200)` on the row; the sandbox panel is a right column from `P(58)` down to the enhancement slot, reserved whether or
  not a unit is selected (its height never jumps), and above the minimap in `MinimapRight`. `Hud.Layout` and
  `SandboxPanel.Layout` call it with `Hud.HudInput`; `EnhancementPanel.Layout` / `Avatars` / `ControlGroupBar` / `TopBarPlayers` take their slot.
  The test sweeps 1280×720, 1920×1080, 2560×1080, 3440×1440 × scales 0.8 / 1 / 1.5 × the 3 layouts (× minimap sizes,
  hide masks, band, order columns): every rectangle on screen, no overlap, build ≥ `P(120)`, sandbox ≥ `P(140)` and
  independent of the selection, the default equal to the pre-I5 rectangles. Narrow slots: the build menu shortens its
  tab labels ("Eco 5"), the top bar drops its stats before they reach the unit counter.
- Frames: `Ui.Panel(r)` = `Ui.Frame(r, UiSkin.Current)` (`UI/Ui.Frame.cs`), the one procedural frame of every HUD
  panel and menu panel: a chamfered convex body (`Ui.FrameNotches`: chamfer = skin `Notch` × `Ui.S`, at most a quarter of
  the shorter side), an inner glow under the top edge, a 1 px bevel (light top / left, dark bottom / right), chamfer
  edges and a header strip in the ornament colour, corner ornaments per `FrameStyle` (`Bracket`: L brackets on the square
  corners, short caps along the edges at the chamfers; `Angular`: slanted teeth top-right, a filled wedge bottom-left).
  `Ui.PanelTitle` draws `Ui.HeaderStrip` behind the title (a band in the skin's `Primary` fading right, a `Bracket` tick
  or `Angular` wedge on its left end, a faint underline). `Ui.TopBar(r, skin, leftPlateEnd, rightPlateStart)` = the HUD
  top bar (drawn by `UI/TopBar`): body gradient, `Primary`-tinted plates behind the resources + unit counter and behind the
  diplomacy / help buttons, the `Edge` colour under them, plate ends slanted (`Angular`, slanted teeth after the left
  plate) or square with a bracket (`Bracket`). Spacing tokens `Ui.GapS/GapM/GapL` (4 / 8 /
  14 base px); `Ui.TabActive` = the selected tab / tier pill tint.
- Skins: `UI/UiSkin` (record; pure `Parse` / `FromFactionJson` / `TryHex`, `UiSkinTests`) reads the optional `Skin`
  object of `data/factions/<id>.json` (`Panel`, `PanelLight`, `Border`, `Edge`, `Accent`, `Glow`, `Button`, `Primary`
  as "#RRGGBB[AA]", `Style` bracket|angular, `Notch` base px 0..16; missing = `UiSkin.Default` = the pre-I5 look).
  `UiSkin.Use(factionId)` (file read once per id) sets `UiSkin.Current`; `Ui.PanelBg/PanelBgLight/PanelBorder/
  PanelEdge/Accent`, `Ui.Button`'s base and border, `MenuUi.PrimaryTint`, `MenuUi.MenuEntry` and the top bar read it.
  Who calls `Use`: `GameSession` (the local army's `Army.Faction`; observers = default), `SkirmishSetupScreen.Frame`
  (the human slot's faction), `AppHost` (`--faction`, until a setup screen picks one). UEF = steel blue / white
  brackets, Cybran = red on black, angular.
- Team colours: `UI/TeamPalette` (pure, `TeamPaletteTests`): `ArmyColor(palette, army, lobby)` = the lobby colour
  (`Lobby`) or army i's colour of an Okabe-Ito palette of 8 (`ColourBlind`, black → light grey); `MarkOf(army, team)` =
  the minimap dot shape (`DotMark`: allies share one). `GameContext.LobbyArmyColors` holds the lobby colours;
  `GameContext.SyncTeamPalette(palette)` rebuilds `ArmyColors` in place (at session start and every frame when the
  setting changed, so the option also works in game). With `ColourBlind` the minimap draws mobile units as their team's
  shape (`Minimap.DrawMark`: all black outlines, then the fills; structures stay footprint squares). The test asserts a minimum pairwise CIE Lab ΔE76 of 12 for normal
  vision and under simulated deuteranopia / protanopia (Machado 2009, severity 1, linear sRGB): measured 26.4 / 14.6 /
  20.7. Client only, never sent to the sim.
- Settings (Gameplay tab): "HUD layout", "HUD centre band", "Shown panels" (`AppSettings.HudLayout`, `HudCentreBand`,
  `HudHide`); Minimap tab: "Team colours" Lobby / Colour-blind (`AppSettings.TeamPalette`); CLI
  `--hud layout=supcom|compact|right,band=on|off,hide=minimap+info+idle+commander+groups+players|none,scale=X,palette=lobby|cvd`
  The gallery `--ui-gallery FILE.png` (`UI/UiGallery.Render`, called by `GameApp.Run` right after the window opens,
  then exit): one tile per layout (columns) × faction skin (rows, every faction of the `BlueprintDb`), each a mock
  screen at the window size and UI scale with the real frame set in the `UiLayout.Compute` rectangles, drawn as a frame of the
  window, read back (so on either engine) and pasted at half size on the sheet.
  (`UiLayout.ApplySpec`, applied over the saved settings for that run by `GraphicsSettings.HudCli`).
