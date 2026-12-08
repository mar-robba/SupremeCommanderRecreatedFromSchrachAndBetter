namespace Rts.Client.Audio;

/// <summary>(I10) The mixer's shared DSP: one Freeverb-style reverb fed by the distance sends, the ducking of SFX and
/// music (announcer speaking, nuke flash) and the master look-ahead limiter. Audio thread only, no allocation.</summary>
public sealed partial class Mixer
{
    // ------------------------------------------------------------------ reverb (Freeverb: 8 damped combs + 4 allpasses per side)

    private static readonly int[] CombTuning = [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617];
    private static readonly int[] AllpassTuning = [556, 441, 341, 225];
    private const int Spread = 23;
    private const float RoomFeedback = 0.82f, Damp = 0.3f, ReverbIn = 0.03f, ReverbWet = 1.1f;
    private float[][] _cl = [], _cr = [], _al = [], _ar = [];
    private int[] _cli = [], _cri = [], _ali = [], _ari = [];
    private float[] _csl = [], _csr = [];

    private void InitReverb()
    {
        float scale = SampleRate / 44100f;
        _cl = CombTuning.Select(n => new float[Math.Max(1, (int)(n * scale))]).ToArray();
        _cr = CombTuning.Select(n => new float[Math.Max(1, (int)((n + Spread) * scale))]).ToArray();
        _al = AllpassTuning.Select(n => new float[Math.Max(1, (int)(n * scale))]).ToArray();
        _ar = AllpassTuning.Select(n => new float[Math.Max(1, (int)((n + Spread) * scale))]).ToArray();
        _cli = new int[8]; _cri = new int[8]; _ali = new int[4]; _ari = new int[4];
        _csl = new float[8]; _csr = new float[8];
    }

    /// <summary>Adds the reverb of the mono <paramref name="send"/> to the stereo <paramref name="dest"/>.</summary>
    private void AddReverb(float[] send, float[] dest, int frames)
    {
        for (int s = 0; s < frames; s++)
        {
            float x = send[s] * ReverbIn;
            dest[2 * s] += Side(x, _cl, _cli, _csl, _al, _ali) * ReverbWet;
            dest[2 * s + 1] += Side(x, _cr, _cri, _csr, _ar, _ari) * ReverbWet;
        }

        static float Side(float x, float[][] combs, int[] ci, float[] store, float[][] aps, int[] ai)
        {
            float o = 0;
            for (int c = 0; c < combs.Length; c++)
            {
                var buf = combs[c];
                int i = ci[c];
                float y = buf[i];
                store[c] = y * (1 - Damp) + store[c] * Damp;
                buf[i] = x + store[c] * RoomFeedback;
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

    // ------------------------------------------------------------------ ducking

    /// <summary>Gain of SFX and music while the announcer speaks (-6 dB) and under the nuke flash (-10 dB, strategic
    /// sounds exempt); the deeper duck wins. Attack / release time constants in seconds.</summary>
    public const float VoiceDuckDb = -6f, NukeDuckDb = -10f, DuckAttack = 0.06f, DuckRelease = 0.5f;
    /// <summary>How long the nuke duck holds after <see cref="NukeFlash"/> before it releases.</summary>
    public const float NukeHold = 2.5f;

    private float _voiceDuck = 1f, _nukeDuck = 1f, _nukeLeft;
    /// <summary>Current duck gains (1 = none), for tests and the perf log.</summary>
    public float VoiceDuckGain => _voiceDuck;
    public float NukeDuckGain => _nukeDuck;

    private void InitDucks() { _voiceDuck = _nukeDuck = 1f; _nukeLeft = 0; }

    /// <summary>The nuke flash began (main thread): SFX (but strategic sounds) and music duck by <see cref="NukeDuckDb"/>.</summary>
    public void NukeFlash() => Enqueue(new Command { Kind = CmdKind.Nuke });

    private void UpdateDucks(int frames)
    {
        float sec = frames / (float)SampleRate;
        bool speaking = false;
        for (int i = 0; i < MaxVoices && !speaking; i++)
            speaking = _voices[i].Active && _voices[i].Bus == MixBus.Voice && _voices[i].FadeStep >= 0;
        _nukeLeft = MathF.Max(0f, _nukeLeft - sec);
        _voiceDuck = Ramp(_voiceDuck, speaking ? DbToGain(VoiceDuckDb) : 1f, sec);
        _nukeDuck = Ramp(_nukeDuck, _nukeLeft > 0 ? DbToGain(NukeDuckDb) : 1f, sec);

        static float Ramp(float g, float target, float sec)
        {
            float tau = target < g ? DuckAttack : DuckRelease;
            return g + (target - g) * (1f - MathF.Exp(-sec / tau));
        }
    }

    public static float DbToGain(float db) => MathF.Pow(10f, db / 20f);

    /// <summary>Ducking of a bus (index ≥ <see cref="Buses"/> = the strategic SFX lane: voice duck only).</summary>
    private float DuckGain(int bus) => bus switch
    {
        (int)MixBus.Sfx or (int)MixBus.Music => MathF.Min(_voiceDuck, _nukeDuck),
        StrategicLane => _voiceDuck,
        _ => 1f,
    };

    // ------------------------------------------------------------------ master limiter

    /// <summary>Limiter ceiling (-1 dBFS), look-ahead, attack and release.</summary>
    public const float Ceiling = 0.891f, LookAhead = 0.002f, LimitAttack = 0.0005f, LimitRelease = 0.15f;
    private float[] _dl = [], _dr = [];
    private int _di, _holdLeft;
    private float _env = 1f, _hold = 1f, _attackK, _releaseK;

    private void InitLimiter()
    {
        int n = Math.Max(1, (int)(LookAhead * SampleRate));
        _dl = new float[n];
        _dr = new float[n];
        _attackK = 1f - MathF.Exp(-1f / (LimitAttack * SampleRate));
        _releaseK = 1f - MathF.Exp(-1f / (LimitRelease * SampleRate));
    }

    /// <summary>One stereo sample through the limiter: the gain needed by the loudest sample of the look-ahead window is
    /// reached before that sample leaves the delay line; a soft knee above the ceiling catches what is left.</summary>
    private void Limit(ref float l, ref float r)
    {
        float peak = MathF.Max(MathF.Abs(l), MathF.Abs(r));
        float need = peak > Ceiling ? Ceiling / peak : 1f;
        if (need <= _hold) { _hold = need; _holdLeft = _dl.Length; }
        else if (--_holdLeft <= 0) { _hold = need; _holdLeft = _dl.Length; }
        _env += (_hold - _env) * (_hold < _env ? _attackK : _releaseK);
        if (_env < LimiterMinGain) LimiterMinGain = _env;

        float ol = _dl[_di] * _env, or = _dr[_di] * _env;
        _dl[_di] = l;
        _dr[_di] = r;
        if (++_di == _dl.Length) _di = 0;
        l = SoftCeiling(ol);
        r = SoftCeiling(or);
        float p = MathF.Max(MathF.Abs(l), MathF.Abs(r));
        if (p > PeakOut) PeakOut = p;
    }

    /// <summary>Identity up to <see cref="Ceiling"/>, then a tanh knee that never reaches 1.</summary>
    public static float SoftCeiling(float x)
    {
        float a = MathF.Abs(x);
        if (a <= Ceiling) return x;
        float k = 1f - Ceiling;
        float y = Ceiling + k * MathF.Tanh((a - Ceiling) / k) * 0.99f;
        return x < 0 ? -y : y;
    }
}
