namespace Rts.Client.Audio;

/// <summary>
/// (I10) The adaptive layers of the score over the pad (<see cref="MusicLayer"/>): an eighth-note pulse on the chord root
/// (filtered wavetable saw), percussion (kick, snare, hats; synthesized per hit), low FM "brass" swelling at each chord
/// change; and the stingers (<see cref="MusicStinger"/>: short note sequences of FM bells, brass and a falling sub). Tempo
/// <see cref="Bpm"/>. Layer gains ramp linearly toward <see cref="LayerTarget"/> (set by the main thread from
/// <see cref="MusicDirector"/>) at most 1 / <see cref="LayerFadeIn"/> per second up and 1 / <see cref="LayerFadeOut"/>
/// down, so a level change is never a hard cut. Mixer path only (<see cref="Render(float[][], int)"/>): the old stream
/// path keeps the pre-I10 pad and bells.
/// </summary>
public sealed partial class AmbientSynth
{
    public const float Bpm = 100f, LayerFadeIn = 3f, LayerFadeOut = 6f;
    /// <summary>Level of the pulse / percussion / brass layers against the pad (battle ≈ +2.5 LU over calm).</summary>
    private const float LayerMix = 1.7f;
    private const float StepSec = 30f / Bpm; // an eighth note

    /// <summary>Layer gain targets 0..1 (index = <see cref="MusicLayer"/>), written by the main thread.</summary>
    public readonly float[] LayerTarget = [1f, 0f, 0f, 0f];
    private readonly float[] _layer = [1f, 0f, 0f, 0f];
    /// <summary>Current (ramped) gain of a layer, for tests and the dump.</summary>
    public float LayerGain(MusicLayer l) => _layer[(int)l];

    private float _beatT = StepSec;
    private int _step = -1;
    private float _pulseAge = 9f, _pulseFreq = 110f, _pulsePh, _pulseAmp;
    private Svf _pulseLp;
    private float _kickAge = 9f, _kickPh, _snareAge = 9f, _snarePh, _hatAge = 9f, _hatAmp;
    private Svf _snareBp, _hatHp;
    private float _brassAge = 9f, _brPh1, _brPh2, _brPh3, _brassFreq = 73.4f;
    private int _layerCtr;

    private static readonly int[] PulsePattern = [0, 0, 7, 0, 12, 0, 7, 10];
    private static readonly bool[] Kick = [true, false, false, true, true, false, false, false];
    private static readonly bool[] Snare = [false, false, true, false, false, false, true, false];

    private void RampLayers()
    {
        float up = Dt / LayerFadeIn, down = Dt / LayerFadeOut;
        for (int i = 0; i < _layer.Length; i++)
        {
            float t = Math.Clamp(LayerTarget[i], 0f, 1f), g = _layer[i];
            _layer[i] = t > g ? MathF.Min(t, g + up) : MathF.Max(t, g - down);
        }
    }

    /// <summary>Pulse, percussion and brass of one sample, added to <paramref name="l"/> / <paramref name="r"/>.</summary>
    private void Layers(ref float l, ref float r, float gain)
    {
        float gPulse = _layer[(int)MusicLayer.Pulse], gPerc = _layer[(int)MusicLayer.Percussion], gBrass = _layer[(int)MusicLayer.Brass];
        if (gPulse + gPerc + gBrass < 1e-4f) { _beatT = StepSec; _step = -1; return; }
        int root = _chord >= 0 ? CurrentChord()[0] : 38;
        _beatT += Dt;
        if (_beatT >= StepSec)
        {
            _beatT -= StepSec;
            _step = (_step + 1) & 7;
            int n = root + PulsePattern[_step];
            while (n < 45) n += 12;
            _pulseFreq = Synth.Midi(n);
            _pulseAge = 0;
            _pulseAmp = _step == 0 ? 1f : 0.75f;
            if (Kick[_step]) { _kickAge = 0; _kickPh = 0; }
            if (Snare[_step]) _snareAge = 0;
            _hatAge = 0;
            _hatAmp = (_step & 1) == 0 ? 1f : 0.6f;
        }
        if ((_layerCtr++ & 31) == 0)
        {
            _pulseLp.Set(500f + 1400f * gPulse + 900f * _tension, 1.4f);
            _snareBp.Set(1800f, 0.9f);
            _hatHp.Set(7000f, 0.7f);
        }

        float c = 0, sl = 0, sr = 0;
        if (gPulse > 1e-4f)
        {
            _pulseAge += Dt;
            _pulsePh += _pulseFreq * Dt;
            if (_pulsePh >= 1) _pulsePh -= 1;
            float env = MathF.Min(1f, _pulseAge / 0.004f) * MathF.Exp(-_pulseAge / 0.13f) * _pulseAmp;
            c += _pulseLp.Lp(Table(_pulsePh)) * env * 0.16f * gPulse;
        }
        if (gPerc > 1e-4f)
        {
            float p = 0;
            if (_kickAge < 0.6f)
            {
                _kickAge += Dt;
                _kickPh += (48f + 95f * MathF.Exp(-_kickAge / 0.035f)) * Dt;
                if (_kickPh >= 1) _kickPh -= 1;
                p += MathF.Sin(_kickPh * 2f * MathF.PI) * MathF.Exp(-_kickAge / 0.22f) * 0.34f;
            }
            if (_snareAge < 0.5f)
            {
                _snareAge += Dt;
                _snarePh += 190f * Dt;
                if (_snarePh >= 1) _snarePh -= 1;
                p += (_snareBp.Bp(_rng.Bipolar()) * 0.5f * MathF.Exp(-_snareAge / 0.11f)
                      + MathF.Sin(_snarePh * 2f * MathF.PI) * MathF.Exp(-_snareAge / 0.06f) * 0.4f) * 0.26f;
            }
            float hat = 0;
            if (_hatAge < 0.2f)
            {
                _hatAge += Dt;
                hat = _hatHp.Hp(_rng.Bipolar()) * MathF.Exp(-_hatAge / 0.025f) * 0.05f * _hatAmp;
            }
            c += p * gPerc;
            sl += hat * 0.6f * gPerc;
            sr += hat * gPerc;
        }
        if (gBrass > 1e-4f)
        {
            _brassAge += Dt;
            float env = MathF.Min(1f, _brassAge / 1.5f) * (0.6f + 0.4f * MathF.Exp(-_brassAge / 4f));
            float f = _brassFreq;
            _brPh1 += f * Dt; if (_brPh1 >= 1) _brPh1 -= 1;
            _brPh2 += f * 1.005f * Dt; if (_brPh2 >= 1) _brPh2 -= 1;
            _brPh3 += f * 1.5f * Dt; if (_brPh3 >= 1) _brPh3 -= 1;
            float idx = 1.2f + 1.8f * env;
            float a = MathF.Sin(2f * MathF.PI * _brPh1 + idx * MathF.Sin(2f * MathF.PI * _brPh1));
            float b = MathF.Sin(2f * MathF.PI * _brPh2 + idx * MathF.Sin(2f * MathF.PI * _brPh2));
            float q = MathF.Sin(2f * MathF.PI * _brPh3 + 0.8f * idx * MathF.Sin(2f * MathF.PI * _brPh3));
            sl += (a * 0.6f + q * 0.3f) * env * 0.13f * gBrass;
            sr += (b * 0.6f + q * 0.3f) * env * 0.13f * gBrass;
        }
        l += (c + sl) * gain * LayerMix;
        r += (c + sr) * gain * LayerMix;
    }

    /// <summary>A chord change restarts the brass swell on the new root (called by <see cref="NextChord"/>).</summary>
    private void BrassChord(int root)
    {
        while (root < 38) root += 12;
        _brassFreq = Synth.Midi(root);
        _brassAge = 0;
    }

    // ------------------------------------------------------------------ stingers

    private struct StingerNote { public float T, Dur, Amp; public int Midi; public byte Kind; } // kind 0 bell, 1 brass, 2 falling sub

    private static StingerNote N(float t, int midi, float dur, float amp, byte kind) => new() { T = t, Midi = midi, Dur = dur, Amp = amp, Kind = kind };

    private static readonly StingerNote[][] Stingers =
    [
        [],
        [N(0, 26, 2.5f, 0.5f, 2), N(0, 38, 2.6f, 0.45f, 1), N(0, 39, 2.6f, 0.3f, 1), N(0.4f, 45, 2.2f, 0.3f, 1), N(0.4f, 86, 2f, 0.12f, 0)],
        [N(0, 26, 4f, 0.7f, 2), N(0, 33, 3.5f, 0.4f, 1), N(1f, 39, 3f, 0.3f, 1), N(1.5f, 81, 3f, 0.15f, 0), N(1.6f, 87, 3f, 0.1f, 0)],
        [N(0, 38, 3.5f, 0.35f, 1), N(0, 62, 2.5f, 0.22f, 0), N(0.25f, 66, 2.5f, 0.22f, 0), N(0.5f, 69, 2.5f, 0.22f, 0),
            N(0.75f, 45, 3f, 0.3f, 1), N(0.75f, 74, 3f, 0.25f, 0), N(0.75f, 50, 3f, 0.25f, 1)],
        [N(0, 50, 1.2f, 0.35f, 1), N(0, 69, 3f, 0.15f, 0), N(0.9f, 48, 1.2f, 0.35f, 1), N(1.8f, 46, 1.2f, 0.35f, 1),
            N(2.7f, 45, 2.5f, 0.35f, 1), N(2.7f, 26, 3f, 0.4f, 2)],
    ];

    private struct StingerVoice { public bool Active; public byte Kind; public float Age, Dur, Amp, Freq, Ph, MPh; }
    private readonly StingerVoice[] _stVoices = new StingerVoice[8];
    private int _stingerReq, _stinger, _stIdx;
    private float _stT;

    /// <summary>Requests a stinger (main thread; the audio thread starts it at its next block, a newer request wins).</summary>
    public void Stinger(MusicStinger s) => Volatile.Write(ref _stingerReq, (int)s);

    /// <summary>Stinger voices still sounding (tests, the dump).</summary>
    public int StingerVoices { get { int n = 0; foreach (var v in _stVoices) if (v.Active) n++; return n; } }

    private void StartStingerIfAsked()
    {
        int req = Interlocked.Exchange(ref _stingerReq, 0);
        if (req <= 0 || req >= Stingers.Length) return;
        _stinger = req;
        _stIdx = 0;
        _stT = 0;
    }

    private void RenderStinger(ref float l, ref float r, float gain)
    {
        if (_stinger > 0)
        {
            var seq = Stingers[_stinger];
            while (_stIdx < seq.Length && seq[_stIdx].T <= _stT)
            {
                ref readonly var n = ref seq[_stIdx++];
                int slot = 0;
                for (int i = 0; i < _stVoices.Length; i++) if (!_stVoices[i].Active) { slot = i; break; }
                _stVoices[slot] = new StingerVoice { Active = true, Kind = n.Kind, Dur = n.Dur, Amp = n.Amp, Freq = Synth.Midi(n.Midi) };
            }
            if (_stIdx >= seq.Length) _stinger = 0;
            _stT += Dt;
        }
        float sl = 0, sr = 0;
        for (int i = 0; i < _stVoices.Length; i++)
        {
            ref var v = ref _stVoices[i];
            if (!v.Active) continue;
            v.Age += Dt;
            if (v.Age >= v.Dur) { v.Active = false; continue; }
            float t = v.Age, s;
            switch (v.Kind)
            {
                case 0: // FM bell
                    v.Ph += v.Freq * Dt; if (v.Ph >= 1) v.Ph -= 1;
                    v.MPh += v.Freq * 3.5f * Dt; if (v.MPh >= 1) v.MPh -= 1;
                    s = MathF.Sin(2f * MathF.PI * v.Ph + MathF.Sin(2f * MathF.PI * v.MPh) * 1.8f * MathF.Exp(-t / (v.Dur * 0.15f)))
                        * MathF.Min(1f, t / 0.003f) * MathF.Exp(-t / (v.Dur * 0.4f));
                    sl += s * v.Amp * 0.7f; sr += s * v.Amp;
                    break;
                case 1: // brass swell
                    v.Ph += v.Freq * Dt; if (v.Ph >= 1) v.Ph -= 1;
                    float env = MathF.Min(1f, t / 0.3f) * MathF.Min(1f, (v.Dur - t) / (0.3f * v.Dur));
                    s = MathF.Sin(2f * MathF.PI * v.Ph + (1.2f + 2f * env) * MathF.Sin(2f * MathF.PI * v.Ph)) * env * 0.5f;
                    sl += s * v.Amp; sr += s * v.Amp;
                    break;
                default: // falling sub
                    v.Ph += v.Freq * (1f - 0.5f * t / v.Dur) * Dt; if (v.Ph >= 1) v.Ph -= 1;
                    s = MathF.Sin(2f * MathF.PI * v.Ph) * MathF.Min(1f, t / 0.05f) * MathF.Exp(-t / (v.Dur * 0.4f));
                    sl += s * v.Amp; sr += s * v.Amp;
                    break;
            }
        }
        l += sl * gain;
        r += sr * gain;
    }
}
