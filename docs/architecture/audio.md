# Audio and voice

Synthesized sound effects, ambient sound and music, alerts, and the spoken announcer.

**Contracts of this area**
- Everything is synthesized at startup; the only asset files are the voice lines.
- No audio device means silence, never a failure.
- The voice speaks one line at a time, by priority (`VoiceQueue`, pure). The wording lives in
  `data/audio/voice/lines.json`; the sound files are generated offline and committed.

Files and top-level types of this area: [index/audio.txt](index/audio.txt) (generated).

## Sound engine (from "Client")

- `Audio/`: everything synthesized at startup (no asset files, except the voice lines: "Voice announcer (11b-1: files)"). `Synth` (DSP layers) + `SoundBank` (recipes, variants,
  gains/voice limits) → the `Mixer` (default, "Mixer, buses and adaptive music") or, with the mixer off, sounds of the
  device with pools of twin voices (`AudioEngine`); all of it through `ISoundOut` ([platform.md](platform.md), Media: SDL3 with `--gfx vk`, raylib with `--gfx gl`); `AmbientSynth` renders wind, generative music and reclaim/build hums into a
  real-time AudioStream (mixer off: pumped from the main thread, 2 × 4096 frames; mixer on: a mixer source); `GameAudio` maps snapshot `EffectEvent`s (incl.
  `WeaponIndex`) to positional one-shots (listener = camera focus, zoom ducking, pan, per-frame merging) and raises
  alerts (under attack, stall, unit ready). `UiSounds` = click/confirm/error requests. `--nosound`; no device = silent.
  `AudioSystem` (app-wide, created once by `GameApp`): device + sound bank (synthesized once) + ambient stream +
  `AudioSettings` volumes; each game's `GameAudio` drives it, menus call `MenuUpdate` (clicks + music). Volumes
  come from `AppSettings` (settings screen, saved) unless `--volume/--sfx-volume/--music-volume` are given.
- `GameAudio` partials by sound family: `GameAudio.Alerts.cs` (`Notify`: toast under the top bar + the kind's alert
  sound, called by `AlertMonitor` and the map pings, callers rate-limit; `AlertSound(kind)`), `GameAudio.Commander.cs`
  (Overcharge shot/impact layered on the regular sounds, the commander death blast as a positional `CommanderBlast`
  instead of the map-wide nuke sound, Personal Teleporter charge / departure / arrival), `GameAudio.Experimental.cs`
  (`PlayExperimentalAlert` klaxon requested by `ExperimentalAlert`, at most one per 4 s; `IsSuperHeavy` shells with
  `SuperHeavyDamage` ≥ 3000 fire with `SuperHeavyFire`; explosions ≥ `HugeBlastSize` get `ExplosionHuge`).
- `SoundBank` recipe partials (each has its `...Info` gains/limits and `Generate...` switch, called by the bank's
  build loop): `SoundBank.Alerts.cs` (map ping, notice chime, structure lost), `SoundBank.Commander.cs` (Overcharge
  shot and hit, commander death blast, teleporter hum / zaps), `SoundBank.Experimental.cs` (experimental klaxon,
  super-heavy cannon, huge blast), `SoundBank.Faction.cs` / `SoundBank.Acks.cs` (next section), `SoundBank.Strategic.cs` (shield hit / down / up, tactical and strategic launches,
  intercepts, the nuke synthesized time-compressed and played at `NukePitch`, the strategic-launch klaxon).

## Mixer, buses and adaptive music

- `Mixer` (`Mixer.cs` voices + commands + render, `Mixer.Dsp.cs` reverb / ducking / limiter, `Mixer.Classes.cs`
  `MixBus`, `MixPriority`, `MixClasses`; pure C#, tested without raylib by `MixerTests`): rendered on the
  audio device's thread by the `SoundFill` that `AudioEngine` gives to `ISoundOut.OpenStream` (an exception there is a block of silence). Blocks
  of 256 frames (5.8 ms at 44.1 kHz; the device asks 441 frames per callback, 10 ms, with SDL3 on a device at 44,100, fewer on one at 48,000; ~470 with raylib); a callback of any size is
  served from the carried block. No allocation and no lock in the render: the main thread enqueues `Play` / `Stop(tag)` / `StopAll` / `NukeFlash` into a single-producer /
  single-consumer ring of 1,024 commands and writes plain targets (`BusVolume[]`, `Sources[]`); samples are mono float
  buffers registered once (`AddSample`, the whole bank at load).
- Voices: 48 main slots + 8 release slots. Each voice: gain, pan (balance: the centre whole on both sides; the
  door lets the whole stream through at 11/16, so a sound in the centre is as loud as on the old path, one at the side 3.25 dB quieter), pitch (linear interpolation), a low-pass of two one-pole stages whose cutoff falls with "farness"
  (`MixClasses.Cutoff`: 18 kHz near → 1.5 kHz at 1, geometric), a reverb send (`Send(far)` = 0.06 + 0.5 far, SFX only).
  Farness = `MixClasses.Far(dist / audible radius, zoom-out)` = 1 − (1 − d)(1 − 0.5 z), computed by `GameAudio.Spatial`
  for every positional one-shot. Priority classes `MixPriority` (motion < impact < weapon < commander < experimental <
  strategic < UI < voice, `MixClasses.PriorityOf(SoundId)`): a full mixer steals the oldest voice of the lowest class not
  above the new one's; a group (= `SoundId`) at its `SoundInfo.Voices` limit steals its own oldest; a stolen or stopped
  voice fades out in a release slot (3-20 ms), so stealing never clicks; nothing to steal = rejected (counted).
- Buses `MixBus` SFX / UI / music / ambience / voice (+ an internal lane for strategic SFX), each with a smoothed
  gain = user volume × ducking: SFX and music −6 dB while a voice-bus voice plays (the announcer), −10 dB for 2.5 s after
  `NukeFlash()` (called by `GameAudio.PlayNuke`; strategic sounds are spared); attack τ 60 ms, release τ 0.5 s; the
  deeper duck wins. One Freeverb (8 combs + 4 allpasses per side) fed by the sends returns into the SFX bus. Master: a
  limiter (−1 dBFS ceiling, 2 ms look-ahead, attack 0.5 ms, release 150 ms) and a tanh knee that never reaches 1;
  the door follows with its 11/16 (-3.25 dB) and the master volume (`ISoundOut.SetMasterVolume`): that much under `--audio-dump` is what the loudspeakers get.
- Sources (`IMixSource.Render(buses, frames)`): `AmbientSynth` (music → music bus, wind → ambience, construction hums +
  motion loops → SFX). `VoiceAnnouncer.Mixer`: a line plays as a voice-bus voice (pcm cached per line, tag 0x701CE).
  `AudioSystem` sets the UI and voice bus volumes per frame (SFX, music, ambience volumes are applied in their sources).
- Stats for `--perf-log` (`AudioSystem.PrintMixerStats`, once a second): longest callback against its period (longer =
  an underrun), frames the device pulled per second (~44,100 = no underrun), voices, stolen / rejected, limiter minimum
  gain, output peak.
- Biome beds (`Ambience.cs`, mixer path only, ambience bus): `GameSession` hands `cfg.EffectiveBiome` to `GameAudio.Biome`
  (= `AmbientSynth.Biome`); the wind is scaled per biome (tundra 1.3, desert 0.9, lava 0.5, tropical 0.6) and a bed added:
  temperate birds (calls of 2-6 FM chirps), desert sand hiss above 3.5 kHz riding the gusts, tundra howl (two Q 12 bands
  gliding 280-700 Hz with the gust), lava rumble under 70 Hz + bubbles + crackle, tropical cicadas + a cricket + surf (a
  wave every 6.5-11 s) × `WaterNear` (`GameAudio.WaterShare`: share of 5 × 5 points within 25 + 0.25 × camera distance of
  the focus whose ground is under the water level, 4 times a second). `BedGain` = ambience volume × (0.35 + 0.65 ×
  zoom-in); the menus fade it out. Measured (`--audio-dump`, mid zoom): every bed -34..-36 LUFS.
- Warm-up: `AudioSystem.WarmUpMixer` renders 8 blocks of a throwaway `Mixer` + `AmbientSynth` (a near and a far voice, a voice line) before
  the device opens, so the first callback costs <1 ms instead of 5-9 ms of JIT. Measured in a 3-minute `--demo --perf-log`: callback
  max 0.3-0.8 ms (Release, 470 frames = 10.7 ms), one startup spike of 7-8 ms in the second second (bank load, GC), ~44,100 frames/s.
  With SDL3 (VK8, 3.7 minutes of battle, machine loaded by other work): the first callback under 2 ms, the same spike at 12-13 ms (longer than the 10 ms
  block: a click is possible once, while the game loads), then at most 8.2 ms, 0.95 ms on average.
- Off (`AudioSettings.Mixer` false, or the stream fails to open): the pre-I10 path, sounds of the device + the pumped stream.
- Settings (Settings → Audio & Display): rows Master / Effects / Music / Ambience / Interface volume (`AppSettings.UiVolume` 1,
  `AmbienceVolume` 0.55 → `AudioSettings.Ui` / `Ambient`, via `ApplyVolume`) and the "Audio mixer" switch
  (`AppSettings.AudioMixer` → `AudioSettings.Mixer`, read when the device opens: applies at the next start; the safety net for a
  machine whose audio callback underruns). An older settings file loads these defaults.
- `AmbientSynth` (partial): `AmbientSynth.cs` targets + the two render paths, `Ambience.cs` wind and the reclaim / build
  hums, `Music.cs` the calm pad (Markov chain over D-minor chords; in the menus, `Menu` = true, the menu theme's own
  D-major chords, switched at the next chord), bells and the score's reverb, `Music.Layers.cs` the adaptive layers and
  the stingers (mixer path only; the old stream path keeps the pre-I10 pad + bells).
- Which units sound comes from `UnitLists` (rendering.md: `Working`, `MotionSounds`, `Hit`), not from a loop over the snapshot.
- Adaptive music: `GameAudio.Music.cs` reads each new snapshot (consecutive ones; a seek or a load resets to calm): own
  units whose health dropped (a rate per second), the mass of enemy units within 40 + 1.2 × camera distance of the
  focus, the own commander damaged → `MusicDirector` (pure): intensity = the strongest of damaged / 4 per s, 0.6 × mass /
  3,000, 0.8 while the commander was hit in the last 6 s; smoothed (rise τ 1 s, fall τ 6 s); `Level` calm / tension /
  battle / heavy enters at 0.15 / 0.4 / 0.75 at once and leaves one step at a time after 8 s below 0.08 / 0.25 / 0.55.
  Each level = gains of `MusicLayer` pad / pulse / percussion / brass (`MusicDirector.Gains`), copied into
  `AmbientSynth.LayerTarget`; the synth ramps each gain linearly (full scale in 3 s up, 6 s down: at most 0.0019 per
  256-frame block). Layers at 100 BPM: an eighth-note pulse on the chord root (filtered wavetable saw), kick / snare /
  hats synthesized per hit, a low FM "brass" swelling at each chord change. Layers mixed at 1.7 × against the pad (`LayerMix`);
  measured (`--audio-dump`) calm / tension / battle / heavy -27.0 / -26.3 / -24.0 / -23.0 LUFS. `Tension` (pad brightness, bells) = the
  intensity. Stingers `MusicStinger` (short sequences of FM bells, brass swells, a falling sub; requested from the main
  thread through one atomic int): experimental detected (`PlayExperimentalAlert`), nuke detonation (`PlayNuke`),
  victory (every enemy defeated) and defeat (`GameAudio.Music.EndStingers`, once per game).

## Sound identity, motion loops, unit responses and the audio tests

Every buffer is measured, so sound work is checked by instruments first (ROADMAP2 section 8 rule 7).
- Measuring (pure, no raylib): `Audio/AudioMetrics.cs` (`Measure` → `AudioStats`: peak, RMS, K-weighted LUFS-like loudness
  (two biquads, no gating) and its loudest 400 ms, DC, duration, tail = last 50 ms re peak, magnitude-weighted spectral
  centroid, power in 5 bands sub < 80 / low < 250 / low-mid < 1 k / mid < 4 k / high). `Audio/SoundChecks.cs`: `SoundClass`
  of every `SoundId` and its window (loudness as played = buffer × `SoundInfo.Gain`, duration); every buffer: peak ≤ -1 dBFS,
  finite, |DC| < 0.01, tail ≤ -40 dB. `SoundBank.Finish` (DC filter, tail trim, release, 4 ms edges, peak 0.88) makes the
  recipes pass. The music / ambience streams are rendered 60 s headless (no clipping, loudness windows in `AudioDump`).
- `--audio-dump DIR [--audio-only id,id|loops|music|beds|layers]` (`Audio/AudioDump.cs`, no window): the startup synthesis time on one
  thread, a table (class, seconds, peak, loudness, tail, centroid, bands, ok / FAIL) and `metrics.csv`, a WAV per sound ×
  variant and per loop, `music_60s.wav` / `ambience_60s.wav`, (I10) rendered through a `Mixer` (limiter included) the biome beds `bed_<biome>_20s.wav` (mid zoom, own window
  -40..-20 LUFS), the music levels `music_<calm|tension|battle|heavy>_30s.wav` and the stingers `stinger_<name>_8s.wav`, one spectrogram sheet `spectrograms.png` (log frequency);
  exit 1 when a buffer breaks a rule. In game `AudioSystem` prints "N sounds + M motion loops synthesized in X ms".
- Faction sound (`Audio/SoundRecipes.cs`, recipes `SoundBank.Faction.cs`): `SoundStyle` Classic (no key = the pre-faction
  sounds) / Industrial (UEF) / Electronic (Cybran) comes from the `"SoundStyle"` key of `data/factions/<id>.json` of the
  firing unit's blueprint faction (never a unit id). Fire sound by (style, weapon data): projectile visual, `Ballistic`,
  `StunDuration`, damage (`LightDamage` 8, `MidLaserDamage` 20, `HeavyDamage` 60): industrial = gauss cannon / heavy gauss /
  railgun / missile / flak / artillery / torpedo, electronic = pulse laser / electron bolter / heavy laser / EMP / proton
  cannon / proton artillery / nanodart / electron flak / torpedo; classic = `GameAudio.FireSound`. Impacts and explosions
  by size and target (`TargetOf`: > 0.4 above the surface = unit → `ImpactMetal`, water → `ImpactWater` / `SplashLarge`
  from size 1.5, else ground). Tests: the UEF and Cybran sound of a class differ (centroid or band energies).
- Motion loops (`Audio/MotionSounds.cs`, `Audio/LoopMixer.cs`, driver `GameAudio.Motion.cs`): `LoopKind` by blueprint
  (structures none; Air = aircraft engine, Hover = hum, Water / surfaced Sub = wake, Land / Amphibious experimental =
  footsteps). 10 buffers (industrial and electronic sets; classic uses industrial) synthesized with the bank on the worker
  thread: 2 s seamless loops (tones in whole cycles, noise crossfaded, mean DC removal; rule: seam no steeper than the
  steepest step inside, loudness -34..-12) and a 0.5 s step thump. Per frame every audible unit becomes a `LoopCandidate`
  (velocity from the previous snapshot): aircraft pitch doppler-like vs the camera focus (c = 90 u/s, 0.8..1.25) and up
  with speed, size lowers it; walkers step at `StepRate` (two per stride, stride 1.6 × footprint, ≤ 1.8 / s); wakes and
  hums swell with speed; per-unit detune. `LoopSelector` (pure): the 8 nearest the camera focus own a voice (ties by key),
  fade in 0.3 s / out 0.5 s, a new unit waits for a free voice. `LoopMixer` renders the voices into the `AmbientSynth`
  stream (`AmbientSynth.Loops`, main thread): linear-interpolated reads, gain / pan / pitch ramped per block, a voice
  changes buffer only when silent; silenced in the menus and when a game ends. Cost: `--perf-log` stages `audio:motion`
  (selection) and `audio:stream` (stream render incl. the mixer). Footsteps are speed-based for every land experimental
  (tracked ones too: the walk phase is renderer-internal).
- Unit responses (`Audio/UnitAcks.cs`, recipes `SoundBank.Acks.cs`, driver `GameAudio.Acks.cs`): a chirp per style ×
  `AckClass` (Land, Air, Naval, Engineer, Commander, Experimental; a mixed selection uses the highest) when the selection
  grows or changes (`GameSession` hands over `Selection`), pitch `OrderPitch` when an order is confirmed with units
  selected; `AckLimiter` (0.3 s between chirps, the same key not within 1.2 s). Setting "Unit responses"
  (`AppSettings.UnitResponses` → `AudioSettings.UnitResponses`, default on, row in `Menus/SettingsScreen.Voice.cs`).
  `UiSounds.Chat` / `Joined` / `Left` (`UiChat`, `UiPlayerJoined`, `UiPlayerLeft`) from the lobby and the net game.
- Tests (`tests/Rts.Client.Tests`): `AudioMetricsTests` (sine, noise, silence, DC), `SoundBankTests` (every `SoundId` ×
  variant passes its class rules, laser > cannon > explosion brightness, louder by size, the 60 s streams, WAV / PNG
  headers), `SoundRecipeTests`, `AudioAckTests`, `AudioMotionTests` (loop rules, kinds of the real blueprints, doppler,
  step rate, the 8-voice selection and fades, the mixer without clicks).

## Voice announcer (11b-1: files)

Spoken lines for the events SupCom announces (gap G24). Owner decisions (2026-11-13): voice made with `espeak`, spoken
language Italian, every on-screen text stays English. Client only: no sim change, no new game events.
- Data: `data/audio/voice/lines.json` = the line table (id, `text.<lang>`, priority, cooldown s, maxWait s, default 4) and
  `data/audio/voice/<lang>/<id>.wav` (16-bit mono PCM, 22050 Hz = `VoiceLineTable.SampleRate`; the door converts to the
  device rate). Generated offline by `tools/voice/generate.py` (DEV_GUIDE "Voice announcer"); the game needs no speech
  tool and `package.sh` ships `data/` whole. Only Italian ships; the layout is per language.
- `Audio/VoiceLines.cs` (table + `VoiceIds`, the ids the code raises; a test checks they equal the table),
  `VoiceWav.cs` (pure WAV reader: returns null, never throws), `VoiceQueue.cs` (pure, time passed in): one line at a time
  + `Gap` 0.3 s; the highest waiting priority goes next (ties: older), a line being spoken is never cut; waiting longer
  than its maxWait = dropped; per-line cooldown from the moment it is accepted; at most 4 waiting (a new line pushes out
  a less important one).
- `VoiceAnnouncer.cs` (owned by `AudioSystem.Voice`, updated in `AudioSystem.Update` with `FrameClock.Time`): table read at
  once, files decoded on a worker thread, each uploaded (`ISoundOut.Load`) the first time it is spoken. Missing /
  broken / not yet decoded file = duration 0 = silence (the beep stays). Volume = `AudioSettings.Voice` per sound under the
  engine master volume (Mute, `--nosound` also silence it); `VoiceOn` off clears the queue. Without a device it is inert
  (no table). `GameAudio.Dispose` calls `Voice.Reset()` (nothing from the old game is said later).
- Sources (`Audio/GameAudio.Voice.cs`): `Notify` (AlertMonitor alerts → `VoiceFor`: commander / units / base (toast text
  `AlertMonitor.StructuresUnderAttackText`) / ally under attack, structure lost, upgrade done, unit cap), the mass / energy
  stall warnings, `PlayExperimentalAlert` (enemy experimental), and `VoiceFrame` per new snapshot: new `Launches` of
  `Kind` Strategic (tactical ones are voiced from their effect below; `GameAudio.Strategic.cs` sounds the klaxon only for
  a new strategic one) (enemy = "nuclear launch detected", own / allied = "strategic missile launched"; the first snapshot only sets the
  baseline), visible effects (enemy `MissileLaunch` of Size < 2 = tactical; `UnitDeath` of a Commander-category unit =
  enemy / allied commander destroyed; own `BuildComplete`: same handle with another blueprint in the previous snapshot +
  Commander = enhancement complete, Experimental and not swapped = experimental complete) and `ArmyView.Defeated`
  turning true between consecutive snapshots (enemy / ally defeated, skipped for 15 s after that army's commander death
  was seen: enemy commander deaths under fog are not in the snapshot, so a defeat is the fallback).
- Settings: `AppSettings.VoiceOn` / `VoiceVolume` → `ApplyVoice` (also when `--volume` overrides the other volumes);
  Settings → Audio rows "Voice" + "Voice volume" (`Menus/SettingsScreen.Voice.cs`). `--voice-test` (`Audio/VoiceTest.cs`,
  no window): plays every line with id, text and length printed; `--voice-only id,id`, `--voice-lang`, `--nosound` = print.
- Tests: `tests/Rts.Client.Tests/VoiceTests.cs` (table = `VoiceIds`, every file valid: rate, mono, 0.6–4 s, RMS, no
  clipping, total size; queue rules; missing files / table silent; alert mapping).
