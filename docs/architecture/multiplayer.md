# Multiplayer (lockstep)

`src/Rts.Net`: the lobby, the lockstep turns, LAN discovery, map and save transfer, observers, drop votes, reconnect
and late join, and the client's multiplayer screens (`Rts.Client/Menus`).

**Contracts of this area**
- Deterministic lockstep: every peer runs the full sim, only commands travel, the host relays every turn.
- `Rts.Net` has no raylib dependency.
- Every peer steps identical command lists: turns are merged in player order and each player's commands are filtered
  to its own army.
- A protocol change bumps `Msg.ProtocolVersion` and appends fields; joining needs the same protocol and sim build.
- Speed, pause, delay and observers never affect determinism. An observer is not an army: the sim never waits for it.
- A peer joining a running game gets the host's captured state and every turn after the capture; the host compares its
  Loaded hash with the capture's state hash (a mismatch is refused, never a desynced player). A returning turn player is
  live again only from a tick every peer agrees on (the Rejoin message), where `PlayerReturnedCommand` gives the army back.
- Turn encoders and decoders keep a type table per stream: a peer that enters a stream in the middle gets stateless
  turns (`TurnCodec.Encode`), and a stream that restarts resets its decoder on every peer (`LockstepHooks.Return`).
- A save or a capture tick is chosen by the host past every turn it holds, so no peer can step past it before the
  order arrives; one capture or save at a time.
- Floats must be bit-identical on every machine: [core.md](core.md) "Deterministic math (cross-OS)".

Files and top-level types of this area: [index/multiplayer.txt](index/multiplayer.txt) (generated).

## Transport and protocol (`src/Rts.Net`: `Wire/`, `Transport/`)

- **Topology**: deterministic lockstep on top of the replay machinery. Every peer runs the full sim; only commands
  travel. Star topology: the host relays every turn (no peer-to-peer).
- **Wire**: TCP, length-framed binary messages (`Wire/Framing.cs`, `Wire/Messages.cs`). `MsgType`: Hello, Welcome,
  Reject, Lobby, LobbyRequest, Chat, Start, Loaded, Go, Turn, Hash, Desync, Drop, Speed, Delay, Ping/Pong, Leave,
  Abort, Pings, MapRequest / MapChunk / MapStatus (21-23), DropVote=24, LobbyPings=25, Resign=26, the save messages
  SaveRequest=27 .. SaveStatus=33 (SaveOrder, SaveDone, SaveResult, SaveFileRequest, SaveChunk), RejoinStart=34, RejoinChunk=35, RejoinStatus=36, Rejoin=37. `Msg.ProtocolVersion` = 9 (its
  comment lists what each version added; 9 = the M8 lobby rules appended to `LobbyOptions`, [game-options.md](game-options.md)); a peer of another version is refused with both versions in the text.
  `Hello` has a trailing u8 observe flag; `LobbyRequest.Observe` (-1 keep / 0 play / 1 observe, appended).
- **Ports**: 47624 TCP (game), 47625 UDP (LAN discovery: `LanAnnouncer` broadcasts once a second, `LanBrowser` lists
  the games; protocol + sim build compared). Joining needs the same `GameInfo.CurrentSimBuild` (the Rts.Sim
  assembly's MVID) and protocol version.
- **Sockets** (`Transport/`): `NetListener.cs` (TCP accept loop on its own thread, port 0 = any free port for tests),
  `NetConnection.cs` (one TCP connection: a receive thread delivering frames and a send thread draining a queue, so
  the sim thread never blocks on a socket; answers Ping/Pong → `RttMs`; `onClosed` once), `LanDiscovery.cs`
  (`LanDiscovery` datagram format "RTSLAN1" + protocol, host id, port, names, players, sim build, map; `LanAnnouncer`,
  `LanBrowser`, `LanGame` rows). The LAN list shows the map name and lets a running game of the same build be joined
  ("in progress · rejoin / observe"; the host decides which).

## Lobby (`Lobby/LobbyState.cs`, `Session/NetEvents.cs`)

- **State**: 8 slots (Open / Human / AI / Closed) with faction, team, color, AI difficulty, ready; `LobbyOptions` (map
  size, preset, water, seed, `OnDrop`, the map file fields of "Maps in multiplayer"). `LobbyOptions.Game` carries the
  game options (host edits them in the lobby, clients read only). The host owns the state and applies requests
  (`HostSession.SetSlotKind/SetSlot/MoveHost/SetOptions/Kick`, clients send `LobbyRequest`); every change is broadcast
  and published as an immutable copy (`NetSession.Lobby`, any thread).
- **Events**: UI threads read events with `TryGetEvent`: the `NetEvent` records of `Session/NetEvents.cs`
  (`LobbyChangedEvent`, `ChatEvent`, `GameStartingEvent`, `GameGoEvent`, ...), queued by network threads and drained
  by the lobby / in-game screens.
- **Chat**: chat lines can be allies-only (Shift+Enter). See [game-options.md](game-options.md)
  "Game options & team play".
- **Observers in the lobby**: `LobbyState.Observers` (NetSlot Kind=Observer, max 16) is written after the slots;
  `People` = humans in slots + observers, `EntryOf(pid)`. Observers need the map (MapReady) but no Ready. A join to a
  full game lands among the observers. Host: `SetObserver(pid, on, slot)` moves anybody, `KickObserver(pid)`; clients
  ask with `NetSession.Observe(on, slot)`.
- **Pings**: the host sends `LobbyPings` (player id → ms) every second; `NetSession.PingOf(pid)` (host = 0, shown blank).
- **Sounds** reuse the UI cues (`Audio/UiSounds`): chat from others = click; joined / ready / game start = confirm;
  left / dropped = error. Lobby join/leave/ready come from diffs of `People` per frame.

## Game start

- `HostSession.StartGame` (checks `LobbyState.Problem()` and `FactionKnown`) broadcasts `GameStart` (lobby copy +
  initial delay). Army slots in slot order = armies 0..n-1; `GameStart.TurnPlayers` never contains an observer.
  `NetGameSetup.ToSkirmish` maps slots to `SkirmishSettings` (AI flags, difficulty, teams, colors, names, factions;
  "random" resolved from the seed). Each peer builds the sim on a worker, reports `Loaded(StateHash)`; the host sends
  Go when every hash equals its own, else Abort (everybody back to the lobby).

## Turns and lockstep (`Lockstep/LockstepHooks.cs`)

- **Turns** (`LockstepHooks`, the runner's `ITickHooks`, wrapping the replay recorder): every player sends exactly one
  turn per tick, contiguous. Local commands of the frame stepping to T+1 go into the turn for T+1+delay (ticks
  1..delay are pre-sent empty at Go). `Hold()` = no Go yet, or some player's turn for tick+1 is missing
  (`WaitingFor`). `BeforeStep` merges the turns in player order, keeps only commands of that player's army, renumbers
  `Sequence`/`ExecuteTick` → identical command lists on every peer (and in every replay). The local copy is decoded
  from the bytes sent, so all peers step identical objects.
- **Turn codec**: `TurnEncoder`/`TurnDecoder`: the persistence graph writer with a per-sender type table (type
  names/layouts go over the wire once per game); `TurnCodec.Encode` writes a stateless turn (for joiners).
- **Delay**: sender-side, host-adaptive: `DelayFor(maxRttMs, speed)` = 1 + (max RTT + 20 ms) / tick ms (1..30 ticks),
  recomputed every 250 ms from the pings and broadcast (Delay). A larger delay leaves a gap filled with empty turns;
  a smaller one makes the sender wait until the ticks catch up (commands stay pending).
- **Speed/pause**: requests to the host (`NetGame.RequestSpeed`), broadcast (Speed) and applied to every runner
  (`NetGame.AttachRunner`); they don't affect determinism.
- **Desync detection**: every 10 ticks each client sends `StateHash` to the host; the host compares with its own →
  Desync broadcast (game continues; the client shows a banner and writes the replay so far: `GameRecording.WriteReplayNow`).
  With the `Loaded` hashes at start this is the safety net for float differences between machines.
- **Desync naming (E12)** (`Lockstep/LockstepHooks.Desync.cs`, `Session/HostSession.Desync.cs`, `Session/NetGame.Desync.cs`,
  `Rts.Sim/Core/StateHashParts.cs`, `Rts.Sim/Core/StateDiff.cs`, `tools/Rts.Bench/DesyncDiff.cs`): on the first mismatch the
  host picks a **dump tick** (`LockstepHooks.ScheduleDumpAfterTurns`: the first multiple of 10 past every turn it holds, so
  no peer has stepped to it) and sends it in the Desync message (varu tick, str detail, varu dump tick, str systems). At
  that tick every peer (observers too) computes the **per-system sub-hashes** (`StateHashParts.Compute`: 14 parts, units,
  projectiles, economy, intel, paths, ai, props, the six system `Hash(w)` helpers, other; a walk of the saved fields only,
  integer mixing, dictionaries/sets order-independent) and writes its whole state as a save
  (`desync_<time>_t<tick>_<name>.rtssave` in `NetSession.DesyncDir`, default the replays folder; `DesyncDumpEvent`).
  The parts are computed only then (about 43 ms on the 2000/side bench world, against 0.08 ms for `StateHash`), and ride
  that tick's Hash message (varu n, n × u64; n = 0 on every other tick). The host compares them with its own and sends
  Desync again with the differing systems per peer ("P1: props"; `NetGame.DesyncSystems`, `DesyncSystemsEvent`, system
  chat); the banner names the systems and the dump file. `Rts.Bench -- desync a b` loads two dumps and prints the
  differing sub-hashes and the first differing field paths (`StateDiff.Compare`: saved fields, no `[NoSave]`, bounded,
  e.g. `sim.World.Props.Mass[812]: 3.5 vs 4.5`). Protocol 8.
- **Replays**: the MP game's `GameRecording` (`NetGameConfig.Recording`) is a normal skirmish replay of the merged
  command log (remote humans are non-AI armies whose commands come from the log): `Rts.Bench -- replay` verifies it.

## Drops, resign and drop votes (`Rts.Net/Session/*Observers.cs`, `HostSession.Observers.cs`)

- **Disconnects**: a connection silent for `TimeoutSeconds` (10 s) or closed → the host picks lastTick = the last turn it
  relayed for that player, broadcasts Drop after those turns; every peer applies empty turns afterwards and a
  `PlayerLeftCommand(army, OnDrop)` at lastTick+1 (`Rts.Sim/Orders/MultiplayerCommands.cs`, `MultiplayerSystem`):
  AI takeover (`Army.IsAI`) or defeat. Host lost → a client continues offline (drops every other player after its
  last received turn; `NetGame.Offline`). A dropped player may come back: "Reconnect and late join" below.
- **Grace time** (Defeat mode only): a lost connection (not a Leave, resign or vote) drops the turn player from lockstep at
  once without a sim command (the army stands): a Drop with action byte 255 = a grace drop. The host's clock gives
  `HostSession.GraceSeconds` (120 s) for a rejoin, then broadcasts Rejoin(DefeatAt, turn, tick past every held turn)
  and every peer defeats the army at that tick.
- **Resign** (`NetGame.Resign`, `LockstepHooks.RequestResign`): a defeated player stops sending; its last tick = the last
  produced turn (applied in Hold or BeforeStep, so a held game resigns too), the host relays a Drop (Defeat) to the
  others, so nobody waits for it again; it keeps watching as an observer.
- **Drop votes** (`HostSession.Observers.cs`): a player may vote against the turn player everybody waits for
  (`NetGame.CanVoteDrop`: not itself, not the host (no host migration), neither dropped). Votes count only after
  `VoteMinStallSeconds` (3 s) without a turn from the target, any turn from it clears them; a strict majority of the
  remaining non-dropped players other than the target (`NetGame.VotesNeeded`) closes its connection and drops it with
  the lobby's `OnDrop` action. The host broadcasts the tally (`DropVoteTally`); the client banner counts down
  `DropVoteDelaySeconds` (5 s) before showing "Drop X". The host's silence timeout (`TimeoutSeconds`) still applies.

## Observers (`Menus/LobbyScreen.Observers.cs`, `Menus/NetInGameScreen.Observers.cs`)

- In game an observer has `NetGame.LocalTurn = -1`: it receives every turn (early turns are buffered until its hooks
  exist, it may load after Go), sends none, and the sim never waits for it. Its Loaded hash is checked like a player's,
  but a mismatch only warns that observer. Leaving drops nobody.
- Client: read-only session (`Ctx.ReadOnly`), fog off, players panel rows switch the view (`Ctx.LocalArmy` + fog on,
  like replays); no pause/speed requests; `NetLoadingScreen` hands off on an early Go once the session exists; the
  session uses army 0 as its camera start. A player defeated locally also becomes an observer (the sim keeps running).

## Reconnect and late join (`Rts.Net/**/*Rejoin.cs`, `Menus/NetLoadingScreen.Rejoin.cs`, `Menus/NetInGameScreen.Rejoin.cs`, `tools/Rts.Bench/MpSelfTest.Rejoin.cs`)

- **Messages**: RejoinStart (capture tick, as-player flag, `RejoinTable`), RejoinChunk, RejoinStatus
  (`RejoinStatusKind` Receiving / Loaded + hash / CaughtUp / Failed), Rejoin (kind 1 Return, 2 DefeatAt, 3 RunTo;
  turn player, tick).
- **Who joins** (`HostSession.HelloInGame`): in game the host answers a Hello (same protocol + sim build, else Reject): a name
  equal (case-insensitive) to a turn player who is dropped and not connected = that player (same player id); a name of a
  connected player = Reject "still in the game"; any other name or `--observe` = a new observer (lobby observers list,
  max 16). The joiner is parked (id -2) until it is in: only Leave, Chat, Hash and RejoinStatus are handled meanwhile.
- **Capture** (`HostSession.PumpJoiners`, `NetGame.ScheduleCapture` / `CaptureForRejoin`): one joiner at a time and never
  while a multiplayer save is pending (`OrderSave` is refused while somebody joins). The host picks T like a save tick
  (`LockstepHooks.ScheduleCapture`: 1 + the highest turn held), captures on its own sim thread only (other peers write
  nothing; a paused game runs to T via RunTo) with `GameRecording.CaptureForNet`, encodes on a worker and sends the bytes as
  RejoinChunks (`MapUpload`, like a save file) with progress. The `RejoinTable` holds the lockstep state at T (per turn
  player: received tick, dropped/live-from, pending events).
- **Turns after T**: the host keeps relaying; a joiner past its capture gets every turn of every turn player re-encoded
  stateless (`TurnCodec.Encode`, via the `LockstepHooks.TurnDecoded` tap on the host, ticks > T), because the relay's
  `TurnEncoder`/`TurnDecoder` keep per-stream type tables. Early turns wait in `NetGame`'s arrival-ordered backlog.
- **Load and catch-up** (`NetGame.LoadRejoin`, `OnStepped`): the joiner decodes the state like a multiplayer save (its replay
  goes on from the host's captured one), reports Loaded + `StateHash()`; the host compares with the capture's hash
  (mismatch → Reject) and sends Go. The joiner steps unthrottled (runner speed 1000) as an observer (sends nothing, nobody
  waits for it) until it is within Delay + 3 ticks of the turns it holds, then reports CaughtUp. A late observer is in.
- **Return** (`HostSession.TryReturn`): F = the host's highest held turn + 2 × Delay + 6. Rejoin(Return, turn, F) is
  broadcast; every peer (`LockstepHooks.Return`) waits for that player's turns again from F, resets its turn decoder and
  injects `PlayerReturnedCommand(army)` at F (`MultiplayerSystem`: AI off, " (AI)" removed; nothing for a defeated army,
  then the joiner stays an observer). The command is recorded in replays and saves like `PlayerLeftCommand`.
- Chat lines (host, system): "X is reconnecting", "X is joining as an observer", "X is back and commands the army again",
  "X lost the connection: 120 s to reconnect", "X did not come back in time: army defeated".
- **Client**: `NetLoadingScreen.Rejoin.cs` (stages: waiting for the capture, "Downloading n %", checking, "Catching up: tick
  a / b"; goes in game when `NetGame.CatchingUp` ends); `NetInGameScreen.Rejoin.cs`: a client that lost the host shows
  "Connection lost" with Reconnect (joins the same address with the same name), Play offline, Leave (`--net-lost-demo`).
  `--join ip --name N --autostart` into a running game needs no click.
- **Limits**: the LAN beacon does not list the dropped names; one capture at a time (a second joiner waits); the host itself
  cannot rejoin (host lost = the game ends for the others' lockstep, they continue offline).

## Save and load (`Rts.Net/Session/*Saves.cs`, `Rts.Net/Lobby/LoadLobby.cs`, `Rts.Sim/Persistence/MultiplayerSaveInfo.cs`, `Menus/*Saves.cs`, `Menus/LobbyScreen.Load.cs`, `Menus/NetLoadListScreen.cs`)

- **Order**: any peer asks (`NetGame.RequestSave(name)`: Esc → Save Game, F5 = `mp_quicksave`), the host decides
  (`HostSession.OrderSave`). Refused while desynced, while another save is pending, or when the host is not a live turn
  player and fewer than 2 live turn players remain (a lone client is gated by nobody). The save tick is
  T = 1 + the highest turn the host holds from anybody (its own included), computed and broadcast under the session
  gate, so no peer can step past T before the order arrives. A paused game steps up to T (`NetGame.HoldForPause`).
- **Same save**: at T every peer (players and observers) captures the world on its sim thread (`NetGame.CaptureSave`
  = `GameRecording.CaptureForNet`: replay so far + this peer's camera), writes `<SaveDir>/<name>.rtssave` on a worker
  and reports Hash64 of the state bytes (`SaveDone`); the host compares them and broadcasts `SaveResult` ("Game
  saved", or a system chat line naming who differs / failed, timeout 30 s). Identity = save id + state hash; headers
  differ per peer (camera, `SavedBy`). The lockstep side is `Lockstep/LockstepHooks.Saves.cs`
  (`ScheduleSaveAfterTurns`, the `SaveDue` callback on the sim thread right after the step to T, negative tick = T was
  already passed; also the commands injected at the start of a loaded game, e.g. AI takeovers).
- **Header**: `GameInfo.Multiplayer` (`MultiplayerSaveInfo`: SaveId, StateHash, Tick, the encoded lobby, SavedBy +
  SavedBySlot, Auto, Humans). Single-player saves keep it null; the save list tags these files MULTIPLAYER.
- **Load lobby**: Multiplayer → Load Saved Game (`NetSession.ListMultiplayerSaves`) or `--host [port] --load-mp FILE`
  → `HostSession.OpenLoadLobby(path)` (refuses another `CurrentSimBuild`, a missing map file). `LobbyState.ForLoad`:
  factions, teams, colours and options come from the save (only On drop can change); saved humans become Open slots with
  `SavedName`, taken by a joiner of that name (case-insensitive; the host prefers `SavedBySlot`), "Take", or handed to
  the AI by the host ("AI plays": an AI takeover command at StartTick+1). `Problem()` blocks the start while a saved slot
  is free or a person's copy isn't ready.
- **Transfer**: each client looks for its copy by save id + recomputed state hash (`ClientSession.Saves.cs`); else (or a
  changed copy) the host sends the file in chunks like a map file (`SaveTransfer`, progress `SaveProgress` in the slot),
  verified before it is stored.
- **Resume**: `NetSession.LoadSavedGame` checks id + hash + tick and decodes; every peer reports its loaded state hash,
  Go as usual, lockstep resumes at T. The camera is restored only from a file this peer wrote (`WroteSave`); the replay
  of the loaded game continues the saved replay.
- **Autosave**: the host's Autosave setting (`HostSession.Autosave`, `--autosave-every TICKS` forces it) orders
  `mp_autosave_1..3` every 3000 ticks, the same order path (every peer writes it).

## Maps in multiplayer: lobby, transfer, game start (`Rts.Net/Session/*Session.Maps.cs`, `LobbyScreen.Maps.cs`)

- **Lobby**: `LobbyOptions` has `MapFile` (id, null = generated), `MapHash`, `MapName`, `MapPlayers`, `MapBytes`,
  `MapBiome` (the file's), `Biome` (0 = map default, 1 + biome) → `HasMapFile`, `EffectiveBiome`; `NetSlot` has
  `MapReady`, `MapProgress`. The host resolves the file outside the lock (`HostSession.SetOptions` → `ResolveMap`: by
  hash in data/maps then `MapDir`, else by id) and fills the header fields; a new map resets every client's map state.
  `LobbyState.Problem()` adds "too many armies for the map" and "X is downloading the map (N %)"; the host refuses
  Ready from a slot without the map.
- **Transfer**: on each lobby the client (`ClientSession.CheckMap`) looks for the file with `MapLibrary.Find(id, hash,
  MapDir)` (data/maps, then the download folder; same id first, then any file with that hash). Missing → `MapRequest`
  (id, hash); the host uploads `MapChunk`s of 32 KB (`MapChunkBytes`), at most 256 KB (`MapWindowBytes`) beyond what the
  client acknowledged; the client acks every chunk with `MapStatus` (state 0 receiving / 1 have it / 2 failed, bytes),
  which also drives the host's slot progress. Uploads are pumped by the host's monitor thread; env
  `RTS_MAP_UPLOAD_KBPS` throttles them (screenshots/tests). Files over 64 MB (`MaxMapBytes`) are refused. The complete
  file is verified on a worker (`MapFile.Decode` + header hash = the lobby's hash) and stored as `<id>.rtsmap` (via a
  `.part` file and a move; `<id>_<HASH>.rtsmap` when another file already has that name) in `MapDir` =
  `MapLibrary.DownloadDir` (dev: `./downloaded_maps`, release / `RTS_USER_DIR`: next to `saves/`). Status for the UI:
  `NetSession.MapTransfer` (immutable `MapTransferStatus`: Present / Downloading / Verifying / Failed, received, total,
  path), `MapPath`. A broken download starts again from zero.
- **Game start**: `NetGameSetup.LoadMap(start, mapDir)` / `ToSkirmish(start, map)` / `CreateSimulation(db, start, mapDir)`
  (`HeadlessPeer` and `NetLoadingScreen` use the session's `MapDir`); `NetGameConfig` sets `MapFile` + `Biome`; the
  net replay records the map id and hash like a skirmish (`Recording(..., map)`).
- **Lobby UI** (`LobbyScreen.Maps.cs`): host "Map" row cycles Random map | `MapFileCache` maps, "Biome" row; a file hides
  the generator rows (generated maps: 7 rows, fit at 720p); the preview loads the file once it is here; the info line
  and the bottom bar show "Downloading map N % (x/y KB)"; Ready stays off until the map is present (`--autostart`
  clients wait for it). Previews (`MapPreview`, setup and lobby) bake in the biome's minimap colours.

## Client screens (`Rts.Client/Menus`)

- `Menus/MultiplayerScreen` → `LobbyScreen` → `NetLoadingScreen` → `NetInGameScreen`: the screen that holds the
  session passes it on (`_handedOff`), any other exit calls `Leave()`. `GameSession` gets the lockstep hooks through
  `wrapHooks`, `NetKeys` (Space/+/− become requests; no debug spawns, no F7 fog reveal; Enter = chat, `Hotkeys.Chat`)
  and `KeyboardCaptured` (chat line open → game hotkeys blocked). No Restart in MP (saving goes through "Save and
  load"); Esc menu doesn't pause; local defeat → observer (the sim must keep running so the others don't wait); game
  over → end screen (runner stopped: the others may then wait if they continue).

## Float determinism across machines

- Basic IEEE ops (+ − × ÷, sqrt, float↔int casts) are deterministic: RyuJIT uses scalar SSE2 on x64 and NEON on
  ARM64, no x87 and no implicit FMA contraction; .NET 9+ float→int casts saturate the same on x64 and ARM64. No
  `MathF.FusedMultiplyAdd`, no explicit SIMD, no `GetHashCode` in Rts.Sim (checked).
- `System.Numerics.Vector2/3` dot / length / distance / normalize are written out in `DMath.Vector.cs` (E12; a fixed
  operation order, no intrinsic dot product that could round differently on ARM64); a grep test forbids the intrinsic
  forms in `src/Rts.Sim` ([core.md](core.md) "Deterministic math (cross-OS)"). Element-wise `+ − ×` and `Clamp` stay.
- Transcendental functions of the OS C runtime (glibc libm, Windows UCRT, macOS libSystem) may differ in the last bit,
  so all sim trig goes through software `DMath` ([core.md](core.md) "Deterministic math (cross-OS)").
- The cross-OS check runs from a packaged build (`src/Rts.Client/CrossOsVerify.cs`, before any window or raylib
  call): `Rts.Client --verify-golden` (the golden game of
  `CrossOsDeterminismTests`, code in `Rts.Sim/Testing/CrossOsCheck.cs`) and `--verify-replay FILE` (re-simulates a
  replay against its recorded hashes); no window, prints `VERIFY: in sync`, exit 0 / 1 differs / 2 cannot run.
  Proven (2026-11-25): Linux x64 (tests, bench reference hashes) and the win-x64 package under Wine 10.0 on the same
  machine (golden in sync; a Linux AI replay and a Linux 8-player `mp ... replay=FILE` replay verify in sync). Wine is
  a proxy: same CPU and JIT, Wine's C runtime; since `DMath` avoids libm it proves the packaging and the Windows
  runtime path, not Microsoft's UCRT. Still waiting: a real Windows machine (DEV_GUIDE "Multiplayer checks" has the
  owner's command block), ARM64 and macOS.
- Safety net: `Loaded` hashes at start, `StateHash` every 10 ticks, desync banner + replay dump, (E12) sub-hashes and
  state dumps at the dump tick (`Rts.Bench -- desync a b` names the first differing field).

## Tests and self-tests

- `tests/Rts.Net.Tests` (framing, codecs, lobby round trip, factions, loopback TCP matches of 2–4 peers with
  random commands → identical hashes + MP replay re-simulates, drops, desync, speed, LAN discovery);
  `Rts.Bench -- mp [peers] [ticks] [mapSize] [aiSlots] [threads] [drop]` (headless self-test, exit 1 on desync;
  named args anywhere). (E12) It ends with soak stats per peer from `HeadlessPeer` (input delay range, waits for a
  turn, the longest, stalls ≥ 100 ms, KB/s up / down per second of game time) and an `mp soak:` summary line;
  `replay=FILE` writes the host's replay (every player's commands) for `--verify-replay` on another machine.
- Maps: `MapTransferTests` (codec, pack map on both sides, missing map downloaded + used in sync, corrupted upload
  refused, old protocol refused, big map timing), `BiomeMapTests`; `Rts.Bench -- mp ... map=ID biome=X` runs the
  self-test on a file map (peers wait for the transfer).
- Observers: `tests/Rts.Net.Tests/ObserverTests.cs` (codec, lobby moves, full game, pings, late observer in sync,
  resign, votes); `Rts.Bench -- mp ... obs=N`.
- Rejoin: `tests/Rts.Net.Tests/RejoinTests.cs` (late observer; rejoin in AI-takeover mode + a save after it (load
  lobby slots) + host's and joiner's replays re-simulated; Defeat grace inside / after; join while a save is pending;
  refusals). Bench: `Rts.Bench -- mp 3 900 256 1 0 rejoin=300` (exit 1 on a desync, no return, or a replay out of
  sync), `late=N`.
- Saves: `tests/Rts.Net.Tests/SaveLoadTests.cs`; `Rts.Bench -- mp ... save=TICK` (DEV_GUIDE "Multiplayer checks").
