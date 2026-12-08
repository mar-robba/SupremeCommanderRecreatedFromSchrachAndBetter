namespace Rts.Client.Audio;

/// <summary>
/// App-wide audio: the device (<see cref="AudioEngine"/>), the synthesized sound bank (generated once on a worker
/// thread at startup) and the real-time ambient/music stream (<see cref="AmbientSynth"/>). Created once by
/// <see cref="GameApp"/> and shared by every game: each <see cref="GameSession"/>'s <see cref="GameAudio"/> drives it
/// in game; menus call <see cref="MenuUpdate"/> (UI clicks + music). Volumes live in <see cref="Settings"/>
/// (saved by the settings screen). Silent no-op with --nosound, in screenshot runs (unless --sound) or without
/// an audio device. Main thread only.
/// </summary>
public sealed class AudioSystem : IDisposable
{
    public readonly AudioSettings Settings;
    public readonly AudioEngine Engine = new();
    public readonly AmbientSynth Ambient = new(7);
    private Task<float[][][]>? _bank;
    private double _synthMs;
    private float[][]? _loops; // (I9) MotionSounds buffers, synthesized with the bank

    /// <summary>Music fade-in after startup (0..1).</summary>
    public float MusicFade { get; private set; }

    /// <summary>True when the audio device is open (sounds may still be loading for a moment).</summary>
    public bool Active => Engine.Ready;

    /// <summary>(11b-1) The spoken announcer (inert without a device).</summary>
    public VoiceAnnouncer Voice { get; private set; }

    public AudioSystem(AudioSettings settings, bool automated = false)
    {
        Settings = settings;
        Voice = new VoiceAnnouncer(settings, device: false, voiceDir: ""); // no table, no files: silent until the device opens
        if (!settings.Enabled || (automated && !settings.ForceOn)) return;
        if (!Engine.Init()) return;
        Voice = new VoiceAnnouncer(settings, device: true);
        _bank = Task.Run(() =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var all = SoundBank.GenerateAll();
            _loops = MotionSounds.Generate();
            _synthMs = sw.Elapsed.TotalMilliseconds;
            return all;
        });
        if (settings.Mixer) WarmUpMixer();
        Engine.OpenStream(mixer: settings.Mixer);
        if (Engine.Mixer != null) // (I10) the continuous layers and the voice lines go through the mixer too
        {
            Engine.Mixer.Sources[0] = Ambient;
            Voice.Mixer = Engine.Mixer;
        }
    }

    /// <summary>(I10) JIT-compiles the mixer and the score on a throwaway copy before the device starts pulling blocks: the
    /// first callbacks cost 5-9 ms (the period is 10.7 ms) when they compile their own code.</summary>
    private static void WarmUpMixer()
    {
        try
        {
            var m = new Mixer(Synth.SampleRate);
            m.Sources[0] = new AmbientSynth();
            int smp = m.AddSample(new float[4800], Synth.SampleRate);
            var buf = new float[2 * 470];
            for (int i = 0; i < 8; i++)
            {
                if (i == 1) // one voice of each kind: near and far (low-pass + reverb send), the ducking, a stop
                {
                    m.Play(smp, MixBus.Sfx, MixPriority.Weapon, 0.5f, -0.4f, 1f, 0f, tag: 1);
                    m.Play(smp, MixBus.Sfx, MixPriority.Impact, 0.5f, 0.4f, 1.1f, 0.8f);
                    m.Play(smp, MixBus.Voice, MixPriority.Voice, 0.5f);
                }
                if (i == 5) m.Stop(1);
                m.Render(buf, 470);
            }
        }
        catch (Exception e) { Console.Error.WriteLine("Mixer warm-up skipped: " + e.Message); }
    }

    /// <summary>Once per frame (game or menu): uploads the sound bank when ready, applies the master volume.</summary>
    public void Update(float dt)
    {
        if (!Engine.Ready) return;
        if (_bank is { IsCompleted: true } task)
        {
            if (task.IsCompletedSuccessfully)
            {
                Engine.LoadBank(task.Result);
                if (_loops != null) Ambient.Loops = new LoopMixer(_loops);
                Console.WriteLine($"Audio: {task.Result.Sum(v => v.Length)} sounds + {_loops?.Length ?? 0} motion loops synthesized in {_synthMs:F0} ms");
            }
            else Console.Error.WriteLine("Sound synthesis failed: " + task.Exception?.GetBaseException().Message);
            _bank = null;
        }
        Engine.SetMasterVolume(Settings.Muted ? 0f : Settings.Master);
        if (Engine.Mixer is { } mix) // (I10) bus volumes: UI and voice live here; SFX, music, ambience stay in their sources
        {
            mix.BusVolume[(int)MixBus.Ui] = Settings.Ui;
            mix.BusVolume[(int)MixBus.Voice] = Settings.Voice;
        }
        Voice.Update(Raylib_cs.Raylib.GetTime());
        MusicFade = MathF.Min(1f, MusicFade + dt / 2.5f);
        if (Rendering.PerfLog.Enabled && Engine.Mixer is { } m && (_perfT += dt) >= 1f) PrintMixerStats(m);
    }

    private float _perfT;
    private long _perfFrames;

    /// <summary>(I10) --perf-log, once a second: the mixer's longest callback against its period (a callback longer than
    /// its period would underrun), the frames the device pulled per second, voices, stealing, limiter and peak.</summary>
    private void PrintMixerStats(Mixer m)
    {
        double f = System.Diagnostics.Stopwatch.Frequency;
        long frames = m.FramesRendered;
        double maxMs = m.MaxRenderTicks * 1000.0 / f, periodMs = m.MaxRenderFrames * 1000.0 / m.SampleRate;
        Console.WriteLine($"perf-log audio: mixer max {maxMs:F3} ms per callback of {m.MaxRenderFrames} frames ({periodMs:F1} ms), "
            + $"{(frames - _perfFrames) / _perfT:F0} frames/s, voices {m.ActiveVoices} (stolen {m.StolenVoices}, rejected {m.RejectedVoices}), "
            + $"limiter min {20 * MathF.Log10(MathF.Max(1e-6f, m.LimiterMinGain)):F1} dB, peak {20 * MathF.Log10(MathF.Max(1e-6f, m.PeakOut)):F1} dBFS");
        _perfFrames = frames;
        _perfT = 0;
        m.ResetStats();
    }

    /// <summary>Plays a non-positional (interface) sound now.</summary>
    public void PlayUi(SoundId id) => Engine.Play(id, SoundBank.Info(id).Gain * (Engine.Mixer != null ? 1f : Settings.Ui));

    /// <summary>Menu frame: UI clicks and music only (no wind, no construction hums).</summary>
    public void MenuUpdate(float dt)
    {
        var ui = UiSounds.Drain();
        Update(dt);
        if (!Engine.Ready) return;
        if (ui.click > 0) PlayUi(SoundId.UiClick);
        if (ui.confirm > 0) PlayUi(SoundId.UiConfirm);
        if (ui.error > 0) PlayUi(SoundId.UiError);
        foreach (var x in UiSounds.DrainExtra()) PlayUi(x); // (I9) chat / joined / left
        float k = MathF.Min(1f, dt * 2f);
        Ambient.WindGain += (0f - Ambient.WindGain) * k;
        Ambient.BedGain += (0f - Ambient.BedGain) * k; // (I10) biome bed
        Ambient.ReclaimGain = 0;
        Ambient.BuildGain = 0;
        Ambient.Loops?.Silence(); // (I9) no engine loops in the menus
        Ambient.Tension += (0f - Ambient.Tension) * k;
        Ambient.Menu = true; // (I10) the menu theme
        Ambient.MusicGain = Settings.MusicOn ? Settings.Music * MusicFade : 0f;
        Engine.PumpStream(Ambient);
    }

    public void Dispose()
    {
        try { _bank?.Wait(2000); } catch { /* synthesis errors are irrelevant at shutdown */ }
        Voice.Dispose(); // before the device closes
        Engine.Dispose();
    }
}
