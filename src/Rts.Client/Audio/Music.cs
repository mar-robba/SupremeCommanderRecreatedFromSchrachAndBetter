namespace Rts.Client.Audio;

/// <summary>(I10) The generative score of <see cref="AmbientSynth"/>: the calm pad (Markov chain over D-minor chords,
/// wavetable voices with long crossfades, drifting low-pass), sparse FM bells and the score's own small reverb.</summary>
public sealed partial class AmbientSynth
{
    // ------------------------------------------------------------------ music

    private const int TableSize = 2048;
    private readonly float[] _table = new float[TableSize + 1];

    private void BuildWavetable()
    {
        // Soft saw: harmonics 1..7 with 1/h^1.5 roll-off.
        float max = 0;
        for (int i = 0; i <= TableSize; i++)
        {
            float x = i / (float)TableSize * 2f * MathF.PI, s = 0;
            for (int h = 1; h <= 7; h++) s += MathF.Sin(x * h) / MathF.Pow(h, 1.5f);
            _table[i] = s;
            max = MathF.Max(max, MathF.Abs(s));
        }
        for (int i = 0; i <= TableSize; i++) _table[i] /= max;
    }

    private float Table(float phase)
    {
        float p = phase * TableSize;
        int i = (int)p;
        float f = p - i;
        i &= TableSize - 1;
        return _table[i] + (_table[i + 1] - _table[i]) * f;
    }

    private struct PadVoice
    {
        public bool Active;
        public float Freq, Level, Target, Rate, Pan;
        public float P0, P1, P2;
        public bool Sine; // low drone notes are pure sines
    }

    private struct BellVoice
    {
        public bool Active;
        public float Freq, Age, Decay, Amp, Pan;
    }

    // Chords as MIDI notes (D minor with a borrowed bII): Dm9, Bbmaj7, Gm7, Fmaj7/A, Cadd9, Am7, Ebmaj7.
    private static readonly int[][] Chords =
    [
        [38, 50, 57, 60, 64, 65],
        [34, 46, 53, 57, 62],
        [31, 43, 50, 53, 58, 62],
        [33, 45, 53, 60, 64],
        [36, 48, 55, 62, 64],
        [33, 45, 52, 55, 60],
        [39, 51, 55, 58, 62],
    ];

    // (I10) The menu theme: D major / Lydian colours, brighter and calmer: Dmaj9, Gmaj7/D, Bm9, Aadd9, Em7.
    private static readonly int[][] MenuChords =
    [
        [38, 50, 57, 61, 64, 66],
        [38, 50, 55, 59, 62, 66],
        [35, 47, 54, 57, 61, 62],
        [33, 45, 52, 57, 59, 61],
        [40, 52, 55, 59, 62],
    ];
    private static readonly int[][] MenuNext = [[1, 2, 3], [0, 3, 4], [1, 4, 0], [0, 1], [3, 0]];

    /// <summary>(I10) True in the menus: the score plays the menu theme (its own chords, no adaptive layers).</summary>
    public bool Menu;
    private bool _chordMenu;

    private int[] CurrentChord() => (_chordMenu ? MenuChords : Chords)[_chord];

    // Markov transitions (next chord candidates).
    private static readonly int[][] Next =
    [
        [1, 2, 3, 6],
        [4, 0, 2],
        [0, 3, 5],
        [4, 1, 0],
        [0, 5, 3],
        [1, 2, 6],
        [4, 0],
    ];

    private readonly PadVoice[] _pad = new PadVoice[20];
    private readonly BellVoice[] _bells = new BellVoice[6];
    private int _activeVoices;
    private int _chord = -1;
    private float _chordTimer, _bellTimer = 3f;
    private Svf _padL, _padR;
    private int _musicCtr;

    private void NextChord()
    {
        var next = Menu ? MenuNext : Next;
        int c = _chord < 0 || Menu != _chordMenu ? 0 : next[_chord][(int)(_rng.Next() * next[_chord].Length) % next[_chord].Length];
        _chord = c;
        _chordMenu = Menu;
        _chordTimer = _rng.Range(10f, 16f);
        BrassChord(CurrentChord()[0]); // (I10) Music.Layers.cs
        for (int i = 0; i < _pad.Length; i++)
            if (_pad[i].Active) { _pad[i].Target = 0; _pad[i].Rate = Dt / 5f; }
        foreach (int note in CurrentChord())
        {
            int slot = -1;
            for (int i = 0; i < _pad.Length && slot < 0; i++) if (!_pad[i].Active) slot = i;
            if (slot < 0) break;
            _pad[slot] = new PadVoice
            {
                Active = true, Freq = Synth.Midi(note), Level = 0, Target = 1, Rate = Dt / 4f,
                Pan = _rng.Range(-0.6f, 0.6f), P0 = _rng.Next(), P1 = _rng.Next(), P2 = _rng.Next(), Sine = note < 40,
            };
        }
    }

    private void Music(ref float l, ref float r, float gain)
    {
        _chordTimer -= Dt;
        if (Menu != _chordMenu) _chordTimer = MathF.Min(_chordTimer, 1f); // (I10) theme switch at the next second
        if (_chordTimer <= 0) NextChord();

        // Sparse bells from the current chord, two octaves up.
        _bellTimer -= Dt;
        if (_bellTimer <= 0 && _chord >= 0)
        {
            _bellTimer = _rng.Range(1.8f, 6f) * (1f - 0.5f * _tension);
            if (_rng.Next() < 0.7f)
            {
                var notes = CurrentChord();
                int n = notes[1 + (int)(_rng.Next() * (notes.Length - 1)) % (notes.Length - 1)];
                while (n < 72) n += 12;
                if (_rng.Next() < 0.3f) n += 12;
                for (int i = 0; i < _bells.Length; i++)
                    if (!_bells[i].Active)
                    {
                        _bells[i] = new BellVoice { Active = true, Freq = Synth.Midi(n), Age = 0, Decay = _rng.Range(1.6f, 3f), Amp = _rng.Range(0.05f, 0.09f), Pan = _rng.Range(-0.8f, 0.8f) };
                        break;
                    }
            }
        }

        if ((_musicCtr++ & 63) == 0)
        {
            float lfo = 0.5f + 0.5f * MathF.Sin((float)(_time * 2 * Math.PI / 37.0));
            float fc = 650f + 1000f * lfo + 1800f * _tension;
            _padL.Set(fc, 0.8f);
            _padR.Set(fc * 1.07f, 0.8f);
        }

        float pl = 0, pr = 0, drone = 0;
        int active = 0;
        for (int i = 0; i < _pad.Length; i++)
        {
            ref var v = ref _pad[i];
            if (!v.Active) continue;
            active++;
            if (v.Level < v.Target) v.Level = MathF.Min(v.Target, v.Level + v.Rate);
            else if (v.Level > v.Target) v.Level = MathF.Max(v.Target, v.Level - v.Rate);
            if (v.Level <= 0 && v.Target <= 0) { v.Active = false; continue; }
            float f = v.Freq * Dt;
            v.P0 += f * 0.9965f; v.P1 += f; v.P2 += f * 1.0035f;
            if (v.P0 >= 1) v.P0 -= 1;
            if (v.P1 >= 1) v.P1 -= 1;
            if (v.P2 >= 1) v.P2 -= 1;
            float e = v.Level * v.Level;
            if (v.Sine)
            {
                drone += MathF.Sin(v.P1 * 2f * MathF.PI) * e * 0.5f;
                continue;
            }
            float a = Table(v.P0), b = Table(v.P1), c = Table(v.P2);
            Pan(v.Pan, out float gl, out float gr);
            pl += (a * 0.8f + b * 0.6f + c * 0.3f) * e * gl;
            pr += (a * 0.3f + b * 0.6f + c * 0.8f) * e * gr;
        }
        _activeVoices = active;
        float padGain = _layer[(int)MusicLayer.Pad]; // (I10) 1 on the old path
        pl = (_padL.Lp(pl) * 0.07f + drone * 0.12f) * padGain;
        pr = (_padR.Lp(pr) * 0.07f + drone * 0.12f) * padGain;

        float bl = 0, br = 0;
        for (int i = 0; i < _bells.Length; i++)
        {
            ref var b = ref _bells[i];
            if (!b.Active) continue;
            b.Age += Dt;
            if (b.Age > b.Decay * 5f) { b.Active = false; continue; }
            float t = b.Age;
            float env = MathF.Min(1f, t / 0.003f) * MathF.Exp(-t / b.Decay);
            float m = MathF.Sin(2f * MathF.PI * b.Freq * 3.5f * t) * 1.8f * MathF.Exp(-t / (b.Decay * 0.3f));
            float s = MathF.Sin(2f * MathF.PI * b.Freq * t + m) * env * b.Amp;
            Pan(b.Pan, out float gl, out float gr);
            bl += s * gl;
            br += s * gr;
        }

        float dryL = pl + bl, dryR = pr + br;
        Reverb(dryL * 0.5f + bl * 0.6f, dryR * 0.5f + br * 0.6f, out float wl, out float wr);
        l += (dryL + wl * 0.6f) * gain;
        r += (dryR + wr * 0.6f) * gain;
    }

    // Freeverb-lite: 4 damped combs + 2 allpasses per channel.
    private static readonly int[] CombLens = [1116, 1188, 1277, 1356];
    private static readonly int[] ApLens = [556, 441];
    private const int StereoSpread = 23;
    private float[][] _combL = [], _combR = [], _apL = [], _apR = [];
    private int[] _combIdxL = [], _combIdxR = [], _apIdxL = [], _apIdxR = [];
    private float[] _combStoreL = [], _combStoreR = [];

    private void InitReverb()
    {
        _combL = CombLens.Select(n => new float[n]).ToArray();
        _combR = CombLens.Select(n => new float[n + StereoSpread]).ToArray();
        _apL = ApLens.Select(n => new float[n]).ToArray();
        _apR = ApLens.Select(n => new float[n + StereoSpread]).ToArray();
        _combIdxL = new int[4]; _combIdxR = new int[4];
        _apIdxL = new int[2]; _apIdxR = new int[2];
        _combStoreL = new float[4]; _combStoreR = new float[4];
    }

    private void Reverb(float inL, float inR, out float outL, out float outR)
    {
        const float feedback = 0.86f, damp = 0.35f;
        float input = (inL + inR) * 0.5f * 0.3f;
        outL = Channel(input, _combL, _combIdxL, _combStoreL, _apL, _apIdxL);
        outR = Channel(input, _combR, _combIdxR, _combStoreR, _apR, _apIdxR);

        static float Channel(float x, float[][] combs, int[] ci, float[] store, float[][] aps, int[] ai)
        {
            float o = 0;
            for (int c = 0; c < combs.Length; c++)
            {
                var buf = combs[c];
                int i = ci[c];
                float y = buf[i];
                store[c] = y * (1 - damp) + store[c] * damp;
                buf[i] = x + store[c] * feedback;
                ci[c] = i + 1 == buf.Length ? 0 : i + 1;
                o += y;
            }
            for (int a = 0; a < aps.Length; a++)
            {
                var buf = aps[a];
                int i = ai[a];
                float bo = buf[i];
                buf[i] = o + bo * 0.5f;
                o = bo - o;
                ai[a] = i + 1 == buf.Length ? 0 : i + 1;
            }
            return o;
        }
    }
}
