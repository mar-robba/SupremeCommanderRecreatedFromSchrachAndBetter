# Game options, victory, teams, score

The lobby options of a game (victory rule, unit cap, resources, fog, speed, cheats, prebuilt base; the lobby rules:
share condition, unit restrictions, AI cheat multipliers, no-rush timer), team play
(giving units and resources, overflow sharing, allied chat) and the score history.

**Contracts of this area**
- `new GameOptions()` is the behavior before options existed (bench, tests, CLI games, the reference match); the
  menus start from `SetupDefaults()`.
- Options are immutable during a game, saved with the world, and copied into the save header and the snapshot.
- Every new option's default reproduces the game before it (`new GameOptions()` = the reference values); a rule that
  is off costs one compare per tick or per build check.
- Restrictions are asked through `Rules.Restrictions.Allowed` / `Check` by every build path; never by unit id.
- Victory is decided in `CleanupSystem` by `Options.Victory`; `CleanupSystem.Defeat` is also the multiplayer drop path.
- The speed lock is client / runner only, never the sim.
- Enums are append-only.

Files and top-level types of this area: [index/game-options.txt](index/game-options.txt) (generated).

## Game options & team play (wave 6b: `Rts.Sim/GameOptions.cs`, `PrebuiltBase.cs`, `Economy/DiplomacySystem.cs` + `EconomyShare.cs`, `Rts.Client/UI/DiplomacyPanel.cs`)
- **`GameOptions`** (SupCom lobby options): `Victory` (Assassination / Supremacy / Annihilation / Sandbox), `UnitCap`
  (default 1000, setup choices 250/500/750/1000, CLI 1..16384), `Resources` (Normal / Low / High), `Fog` (Normal /
  Explored / None), `Speed` (Adjustable / Normal = locked 1x / Fast = locked 2x), `Cheats`, `Prebuilt`. Enums are
  append-only. **`new GameOptions()` = today's behavior** (cheats on: bench, tests, CLI games, the reference match);
  the setup screen and the lobby start from `SetupDefaults()` (cheats off). `Parse/ToSpec` = the CLI spec, `Describe`
  = one-line summary (LAN beacon, menus), `SameAs`, `Clone`, `LockedSpeed`.
- **Flow**: `SkirmishSettings.Options` → `GameSetup.CreateSkirmish` applies them → `SimWorld.Options` (saved with the
  world, immutable during the game) + `GameInfo.Options` (save/replay header copy; null in pre-6b files = defaults) +
  `SimSnapshot.Options` (same object, read only). Explicit `SkirmishSettings.StartMass/StartEnergy >= 0` still win.
- **Victory** in `CleanupSystem` by `w.Options.Victory`: assassination = commander death defeats the army (its units
  self-destruct, or with `Share = FullShare` go to an ally, "Lobby rules" below); supremacy = no finished structure, engineer or commander (SCUs count); annihilation = no finished
  unit; both scan every slot (carried and just-spawned units count, unfinished never). Sandbox = nobody is defeated,
  no winner. `CleanupSystem.Defeat(w, army)` (Defeated + kill all, carried too) is also the multiplayer drop path.
- **Unit cap**: `Army.UnitCap` (structures included); factories/engineers don't start units at the cap; sandbox lifts
  it. Snapshot `ArmyView.UnitCap`; HUD `UnitCapCounter` right of the resource bar (amber at 90%, red + one toast at
  the cap). **Start resources**: Low = half the commander storage; High = full storage + a per-army bank
  (`Army.StartBankMass/Energy` = 2x storage) that `EconomyShare` releases into free storage every tick.
- **Fog**: None → `Intel.Enabled = false` (client `FogRenderer` off); Explored → every team's fog cells start as
  `FogExplored` (enemy units still hidden outside vision). **Speed lock**: client/runner only (never the sim): single
  player sets the locked speed at start and +/- only toast; in multiplayer `NetGame.LockedSpeed` is the initial speed
  on every peer and `HostSession.ApplySpeed` refuses changes (pause still works).
- **Cheats**: `SimWorld.CheatsEnabled = Options.Cheats` gates debug spawns. In a game with cheats on, F9/F10 send
  `EnableCheatToolsCommand` (sandbox panel/console in a normal game); with cheats off a toast says no. The old effect
  test keys on F9/F10 only work with `--fxtest`. **Prebuilt base** (`PrebuiltBase.cs`, faction roles only): 4 mex on
  the nearest deposits (≤ 40), 4 power generators behind, a land factory toward the map center (ring search, clear
  of commanders).
- **Team play** (`Orders/DiplomacyCommands.cs` → `DiplomacySystem`, sequential case lines in `CommandSystem`):
  `GiveUnitsCommand` (to a living ally; refuses commanders, carriers holding one, units under construction and
  carried units; skips units over the receiver's cap; a factory's unfinished unit and a carrier's cargo go along,
  `UnitTransfer.Transfer`), `GiveResourcesCommand` (clamped
  to the stock and the ally's free storage), `EnableCheatToolsCommand` (once, only with cheats on; keeps the victory rule and the unit caps). `ArmyStats.Mass/EnergyGiven/Received` count
  gifts. **Overflow sharing** (`EconomyShare`): `EconomySystem` reports the raw pre-clamp surplus
  (`NoteOverflow`), then `Distribute` (after the army loop) splits it equally among living allies with room; order
  per tick: overflow first, then the High-resources bank. Armies without allies get identical arithmetic, so the
  reference hash did not change.
- **Lobby & net**: `LobbyOptions.Game` (codec appended after `OnDrop`: victory U8, cap VarU clamped, resources/fog/
  speed U8, flags cheats|prebuilt; (M8, protocol 9) appended after the biome: share U8, restrictions VarU, AI resource
  / build multipliers f32 clamped 0.1..10, no-rush minutes VarU 0..60, radius f32 10..2048), `Msg.ProtocolVersion` 9; `NetGameSetup` passes them to the skirmish; LAN beacon
  shows `Describe()`. **Allies-only chat**: `ChatLine.AlliesOnly` (a trailing byte of the Chat message); the host
  relays it only to the sender and the players on the sender's lobby team (team 0 = no allies, only the sender);
  in game Shift+Enter opens "To allies:", lines show as "[Allies] name: text".
- **Client UI**: `Menus/GameOptionsBlock.cs` (12 cells: the seven above + (M8) Share, Restrict (None or one flag;
  a CLI set shows "Custom"), AI income, AI build (choices `GameOptions.AiMults`), No rush (`NoRushChoices`); setup
  screen 4 columns, lobby 3 columns, rows shrink to fit the panel, tooltips); F4 / top-bar
  "Diplomacy" panel (players, team, ally/enemy/defeated, units n/cap for you and allies, score, give units / 25% of
  stored mass or energy to living allies; hidden in replays and for defeated players).
- **Score history (G6)**: `ArmyStats.History` = a `ScoreSample` (tick, mass/energy income, units, kills, mass
  collected, score) per army every 300 ticks, recorded in `CleanupSystem` (saved, not in `StateHash`).
  `ArmyStats.Score` = mass collected / 10 + energy collected / 100 + 10 per kill + 2 per unit or structure built
  (snapshot `ArmyView.Score`). End screen: `Menus/ScoreGraph.cs` line chart per army (army colors, metric tabs,
  live last point).

## Lobby rules (M8: `Rts.Sim/Rules/Restrictions.cs`, `Rules/FullShare.cs`, `Rules/NoRush.cs`)
FAF / SupCom custom-game rules, all off in `new GameOptions()`. Spec keys (`--options`, bench `ai ... options`, scenario
headers): `share=full|untildeath`, `restrict=noair+not3+...|none`, `aires=X`, `aibuild=X` (0.1..10), `norush=MIN`
(0..60), `norushradius=R`. Saved with the options (new fields read their initializer on old saves).
- **Share condition** `GameOptions.Share`: `ShareUntilDeath` (default of `new GameOptions()`: units die with the
  commander) or `FullShare` (default of `SetupDefaults()`, FAF's lobby default from memory, not verified): on an
  assassination defeat `FullShare.Give` hands every unit (`UnitTransfer.Transfer`, over the unit cap) and the stored
  mass / energy (clamped to free storage, counted as given / received) to `FullShare.Heir` = the living ally with the
  highest `ArmyStats.Score()` (ties: lowest index; FAF uses score or rating). No living ally = the units die. Other
  commander-category units die. Supremacy / annihilation / drops are unchanged.
- **Restrictions** `GameOptions.Restrictions` (flags `UnitRestrictions`, append-only: NoNukes = silos of kind
  Strategic, NoTacticalMissiles = silos of kind Tactical, NoAir / NoNaval / NoT3 / NoExperimentals / NoArtillery /
  NoShields / NoTransports = that category, NoSupportCommanders = faction role `Scu`; commanders never; a factory whose
  mobile build list is all banned goes too, e.g. the quantum gateway). `Restrictions.Build(db, flags)` = the mask
  (pure); cached on the options object (`[NoSave]`). Checked by `CommandSystem` (build orders, debug / sandbox
  spawns), `FactorySystem.Enqueue` / `StartNext`, `UpgradeSystem.CanStart`; the AI roster reads a banned role as -1
  (`AiRoster(db, faction, mask)`). The client asks `SimSnapshot.IsRestricted(db, bp)` (build menus grey it: track I,
  not drawn yet). Coverage `RestrictedBuildRefused`.
- **AI cheat multipliers** `AiResourceMult` / `AiBuildMult` (FAF AIx CheatMult / BuildMult, global for every AI
  army as in FAF): `GameSetup` copies them to `Army.IncomeMult` / `BuildMult` of AI armies; `EconomySystem` multiplies
  the merged production sums, `ConstructionSystem.RequestWork` the build step (so the drain per second grows too);
  both skip the multiply at 1 (bit-identical). A12 adds personalities on top, no second multiplier.
- **No-rush** `NoRushMinutes` / `NoRushRadius` (default 100, unverified): `NoRush.Run` (after TargetingSystem) holds
  mobile, uncarried units inside the circle around `Army.StartPos` (set in `GameSetup`) by moving them back to the edge
  (FAF does the same), and drops weapon / ground targets inside a non-allied army's circle (our rule from the spec;
  not verified in FAF). Snapshot `NoRushTicksLeft` (computed). Coverage `NoRushHeld`, `NoRushTargetDropped`.
- Scenarios `full_share`, `restrictions`, `no_rush`; tests `LobbyRulesTests`, `GameOptionsNetTests` (codec).
