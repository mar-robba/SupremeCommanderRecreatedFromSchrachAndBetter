namespace Rts.Client.Audio;

/// <summary>
/// Real-time generator for the continuous layers (pure C#, rendered in blocks into a raylib AudioStream):
/// <list type="bullet">
/// <item>wind: two decorrelated noise channels through gust-modulated band-pass filters;</item>
/// <item>generative music: a slow pad (Markov chain over D-minor chords, wavetable voices with long
///   attack/release crossfades, drifting low-pass), sparse FM bells and a small Freeverb-style reverb;</item>
/// <item>loops: reclaim "vacuum" hum and engineer build "nano-lathe" hum, with gain + pan from the game.</item>
/// </list>
/// Parameters are plain fields set by the main thread before each <see cref="Render"/>; they are smoothed per
/// sample so changes never click.
/// </summary>
public sealed partial class AmbientSynth : IMixSource
{
    public const int SampleRate = Synth.SampleRate;
    private const float Dt = 1f / SampleRate;

    // Targets (set by GameAudio).
    public float WindGain, MusicGain, ReclaimGain, ReclaimPan, BuildGain, BuildPan;
    /// <summary>0..1 battle intensity: brightens the pad and adds bells.</summary>
    public float Tension;
    /// <summary>(I9) Motion loop voices (aircraft, footsteps, hover, wakes) mixed into this stream; null until the loop
    /// buffers are synthesized.</summary>
    public LoopMixer? Loops;

    // Smoothed values.
    private float _wind, _music, _recl, _reclPan, _build, _buildPan, _tension;

    private SynthRng _rng;
    private double _time;

    public AmbientSynth(uint seed = 1)
    {
        _rng = new SynthRng(seed);
        BuildWavetable();
        InitReverb();
        _chordTimer = 0;
    }

    /// <summary>Renders interleaved stereo float samples (frames * 2).</summary>
    public void Render(Span<float> stereo, int frames)
    {
        float sm = 1f - MathF.Exp(-Dt / 0.06f); // ~60 ms parameter smoothing
        var loops = Loops?.Render(frames); // (I9) LoopMixer
        for (int k = 0; k < frames; k++)
        {
            _wind += sm * (WindGain - _wind);
            _music += sm * (MusicGain - _music);
            _recl += sm * (ReclaimGain - _recl);
            _reclPan += sm * (ReclaimPan - _reclPan);
            _build += sm * (BuildGain - _build);
            _buildPan += sm * (BuildPan - _buildPan);
            _tension += sm * 0.02f * (Tension - _tension);

            float l = 0, r = 0;
            if (_wind > 1e-4f) Wind(ref l, ref r, _wind);
            if (_music > 1e-4f) Music(ref l, ref r, _music);
            if (_recl > 1e-4f) ReclaimHum(ref l, ref r, _recl, _reclPan);
            if (_build > 1e-4f) BuildHum(ref l, ref r, _build, _buildPan);
            if (loops != null) { l += loops[2 * k]; r += loops[2 * k + 1]; }

            if (!float.IsFinite(l) || !float.IsFinite(r)) { l = r = 0; ResetFilters(); }
            stereo[2 * k] = SoftClip(l);
            stereo[2 * k + 1] = SoftClip(r);
            _time += Dt;
        }
    }

    /// <summary>(I10) Mixer path (<see cref="IMixSource"/>, audio thread): the same layers without the soft clip, each into
    /// its bus: music → Music, wind → Ambience, construction hums and motion loops → Sfx (the master limiter follows).</summary>
    public void Render(float[][] buses, int frames)
    {
        float sm = 1f - MathF.Exp(-Dt / 0.06f);
        var loops = Loops?.Render(frames);
        float[] mus = buses[(int)MixBus.Music], amb = buses[(int)MixBus.Ambience], sfx = buses[(int)MixBus.Sfx];
        StartStingerIfAsked();
        if (Menu) { LayerTarget[0] = 1f; LayerTarget[1] = LayerTarget[2] = LayerTarget[3] = 0f; }
        for (int k = 0; k < frames; k++)
        {
            RampLayers();
            _wind += sm * (WindGain - _wind);
            _music += sm * (MusicGain - _music);
            _recl += sm * (ReclaimGain - _recl);
            _reclPan += sm * (ReclaimPan - _reclPan);
            _build += sm * (BuildGain - _build);
            _buildPan += sm * (BuildPan - _buildPan);
            _tension += sm * 0.02f * (Tension - _tension);
            _bed += sm * (BedGain - _bed);
            _water += sm * 0.05f * (WaterNear - _water);

            float wl = 0, wr = 0, ml = 0, mr = 0, sl = 0, sr = 0;
            float wind = _wind * WindScale;
            if (wind > 1e-4f) Wind(ref wl, ref wr, wind);
            Bed(ref wl, ref wr, wind, _bed); // (I10) biome bed, Ambience.cs
            if (_music > 1e-4f)
            {
                Music(ref ml, ref mr, _music);
                Layers(ref ml, ref mr, _music); // (I10) Music.Layers.cs
                RenderStinger(ref ml, ref mr, _music);
            }
            if (_recl > 1e-4f) ReclaimHum(ref sl, ref sr, _recl, _reclPan);
            if (_build > 1e-4f) BuildHum(ref sl, ref sr, _build, _buildPan);
            if (loops != null) { sl += loops[2 * k]; sr += loops[2 * k + 1]; }
            if (!float.IsFinite(wl + wr + ml + mr + sl + sr)) { wl = wr = ml = mr = sl = sr = 0; ResetFilters(); }
            amb[2 * k] += wl; amb[2 * k + 1] += wr;
            mus[2 * k] += ml; mus[2 * k + 1] += mr;
            sfx[2 * k] += sl; sfx[2 * k + 1] += sr;
            _time += Dt;
        }
    }

    private static float SoftClip(float x) => x > 0.8f || x < -0.8f ? MathF.Tanh(x) : x;

    private void ResetFilters()
    {
        _windL = _windR = _windLowL = _windLowR = default;
        _hissL = _hissR = _howlA = _howlB = _rumL = _rumR = _crackF = _cicL = _cicR = _surfL = _surfR = default; // (I10)
        _hissCtr = _howlCtr = _rumCtr = _cicCtr = _surfCtr = 0;
        _padL = _padR = default;
        InitReverb();
    }

    private static void Pan(float pan, out float gl, out float gr)
    {
        float a = (Math.Clamp(pan, -1f, 1f) + 1f) * MathF.PI * 0.25f;
        gl = MathF.Cos(a);
        gr = MathF.Sin(a);
    }
}
