namespace Rts.Client.Audio;

/// <summary>Measured properties of one mono buffer (<see cref="AudioMetrics.Measure"/>). Levels in dB are dBFS
/// (1.0 = 0 dB); <see cref="Loudness"/> is LUFS-like (ITU-R BS.1770 K-weighting, no gating), <see cref="MaxMomentary"/>
/// the loudest 400 ms window (what one hears of a short one-shot); <see cref="TailDb"/> = RMS of the last 50 ms (or quarter)
/// relative to the peak; <see cref="Bands"/> = power fractions in <see cref="AudioMetrics.BandEdges"/> (sum 1).</summary>
public sealed record AudioStats(float Peak, float PeakDb, float Rms, float RmsDb, float Loudness, float MaxMomentary,
                                float Dc, float Duration, float TailDb, float Centroid, float[] Bands, bool Finite)
{
    /// <summary>Power fraction above 1 kHz (bands mid + high).</summary>
    public float Bright => Bands.Length >= 5 ? Bands[3] + Bands[4] : 0;
    /// <summary>Power fraction below 250 Hz (bands sub + low).</summary>
    public float Low => Bands.Length >= 2 ? Bands[0] + Bands[1] : 0;
}

/// <summary>
/// Objective audio measurements (pure C#, no raylib) used by the sound tests and <c>--audio-dump</c>: peak, RMS, an
/// approximate K-weighted loudness (two biquads + mean square, LUFS-like), DC offset, duration, tail level, spectral
/// centroid and band energies (FFT of <see cref="FftSize"/> samples = 1024 bins, Hann window, 50 % overlap).
/// </summary>
public static class AudioMetrics
{
    public const int FftSize = 2048;
    /// <summary>Band edges in Hz: sub &lt; 80, low 80-250, low-mid 250-1k, mid 1k-4k, high ≥ 4k.</summary>
    public static readonly float[] BandEdges = [80f, 250f, 1000f, 4000f];
    public static readonly string[] BandNames = ["sub", "low", "lowmid", "mid", "high"];

    public static float Db(float lin) => 20f * MathF.Log10(MathF.Max(lin, 1e-9f));

    public static AudioStats Measure(ReadOnlySpan<float> x, int sampleRate = Synth.SampleRate, float gain = 1f)
    {
        bool finite = true;
        double sum = 0, sq = 0;
        float peak = 0;
        for (int i = 0; i < x.Length; i++)
        {
            float v = x[i] * gain;
            if (!float.IsFinite(v)) { finite = false; continue; }
            sum += v; sq += (double)v * v;
            peak = MathF.Max(peak, MathF.Abs(v));
        }
        int n = Math.Max(1, x.Length);
        float rms = (float)Math.Sqrt(sq / n);
        int tailN = Math.Clamp(Math.Min(sampleRate / 20, n / 4), 1, n); // last 50 ms (a quarter of shorter sounds)
        double tsq = 0;
        for (int i = Math.Max(0, x.Length - tailN); i < x.Length; i++) { float v = x[i] * gain; if (float.IsFinite(v)) tsq += (double)v * v; }
        float tail = (float)Math.Sqrt(tsq / tailN);
        var (integrated, momentary) = Loudness(x, sampleRate, gain);
        var (centroid, bands) = Spectrum(x, sampleRate);
        return new AudioStats(peak, Db(peak), rms, Db(rms), integrated, momentary, (float)(sum / n), x.Length / (float)sampleRate,
                              peak > 1e-9f ? Db(tail) - Db(peak) : -200f, centroid, bands, finite);
    }

    // ------------------------------------------------------------------ loudness

    /// <summary>Biquad (direct form I, double precision).</summary>
    private struct Biquad
    {
        public double B0, B1, B2, A1, A2, X1, X2, Y1, Y2;

        public double Process(double x)
        {
            double y = B0 * x + B1 * X1 + B2 * X2 - A1 * Y1 - A2 * Y2;
            X2 = X1; X1 = x; Y2 = Y1; Y1 = y;
            return y;
        }
    }

    /// <summary>BS.1770 stage 1 (high shelf ≈ +4 dB above ~1.7 kHz) and stage 2 (high-pass ~38 Hz), designed for any rate.</summary>
    private static (Biquad shelf, Biquad hp) KFilters(int sr)
    {
        double g = 3.99984385397, q = 0.7071752369554193, fc = 1681.9744509555319;
        double a = Math.Pow(10, g / 40), w = 2 * Math.PI * fc / sr, al = Math.Sin(w) / (2 * q), c = Math.Cos(w), sa = Math.Sqrt(a);
        double a0 = (a + 1) - (a - 1) * c + 2 * sa * al;
        var s = new Biquad
        {
            B0 = a * ((a + 1) + (a - 1) * c + 2 * sa * al) / a0,
            B1 = -2 * a * ((a - 1) + (a + 1) * c) / a0,
            B2 = a * ((a + 1) + (a - 1) * c - 2 * sa * al) / a0,
            A1 = 2 * ((a - 1) - (a + 1) * c) / a0,
            A2 = ((a + 1) - (a - 1) * c - 2 * sa * al) / a0,
        };
        q = 0.5003270373253953; fc = 38.13547087613982;
        w = 2 * Math.PI * fc / sr; al = Math.Sin(w) / (2 * q); c = Math.Cos(w);
        a0 = 1 + al;
        var h = new Biquad { B0 = (1 + c) / 2 / a0, B1 = -(1 + c) / a0, B2 = (1 + c) / 2 / a0, A1 = -2 * c / a0, A2 = (1 - al) / a0 };
        return (s, h);
    }

    private static float Lufs(double meanSquare) => meanSquare > 1e-20 ? (float)(-0.691 + 10 * Math.Log10(meanSquare)) : -200f;

    /// <summary>(Ungated mean over the whole buffer, loudest 400 ms window with 100 ms hops) in LUFS-like units.
    /// A full-scale 997 Hz sine reads ≈ -3 LUFS. Buffers shorter than 400 ms: the window is the whole buffer.</summary>
    public static (float integrated, float maxMomentary) Loudness(ReadOnlySpan<float> x, int sampleRate = Synth.SampleRate, float gain = 1f)
    {
        if (x.Length == 0) return (-200f, -200f);
        var (s, h) = KFilters(sampleRate);
        var k2 = new double[x.Length];
        double total = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double v = float.IsFinite(x[i]) ? x[i] * gain : 0;
            double y = h.Process(s.Process(v));
            k2[i] = y * y;
            total += k2[i];
        }
        int win = Math.Min(x.Length, (int)(0.4f * sampleRate)), hop = Math.Max(1, sampleRate / 10);
        double acc = 0, best = 0;
        for (int i = 0; i < win; i++) acc += k2[i];
        best = acc;
        for (int start = hop; start + win <= x.Length; start += hop)
        {
            acc = 0;
            for (int i = start; i < start + win; i++) acc += k2[i];
            best = Math.Max(best, acc);
        }
        return (Lufs(total / x.Length), Lufs(best / win));
    }

    // ------------------------------------------------------------------ spectrum

    /// <summary>In-place radix-2 complex FFT (length a power of two).</summary>
    public static void Fft(Span<float> re, Span<float> im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len;
            float wr = (float)Math.Cos(ang), wi = (float)Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                float cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = a + len / 2;
                    float tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti;
                    re[a] += tr; im[a] += ti;
                    float nr = cr * wr - ci * wi;
                    ci = cr * wi + ci * wr; cr = nr;
                }
            }
        }
    }

    /// <summary>Power spectrum (<see cref="FftSize"/>/2 bins) of one Hann-windowed frame starting at <paramref name="start"/>
    /// (zero-padded past the end), added into <paramref name="power"/>.</summary>
    public static void AddFramePower(ReadOnlySpan<float> x, int start, Span<float> power, Span<float> re, Span<float> im)
    {
        int n = re.Length;
        for (int i = 0; i < n; i++)
        {
            int k = start + i;
            float v = k >= 0 && k < x.Length && float.IsFinite(x[k]) ? x[k] : 0;
            re[i] = v * (0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / (n - 1)));
            im[i] = 0;
        }
        Fft(re, im);
        for (int i = 0; i < n / 2; i++) power[i] += re[i] * re[i] + im[i] * im[i];
    }

    /// <summary>Spectral centroid (Hz, magnitude-weighted over the frame-averaged spectrum, 20 Hz - 20 kHz) and the
    /// power fractions in the five bands. Silence = (0, all zero).</summary>
    public static (float centroid, float[] bands) Spectrum(ReadOnlySpan<float> x, int sampleRate = Synth.SampleRate)
    {
        const int n = FftSize;
        var power = new float[n / 2];
        var re = new float[n];
        var im = new float[n];
        for (int start = 0; start < Math.Max(1, x.Length); start += n / 2) AddFramePower(x, start, power, re, im);
        float binHz = sampleRate / (float)n;
        double mw = 0, m = 0, total = 0;
        var bands = new double[BandEdges.Length + 1];
        for (int i = 1; i < n / 2; i++)
        {
            float f = i * binHz;
            if (f < 20f || f > 20000f) continue;
            double p = power[i], mag = Math.Sqrt(p);
            mw += mag * f; m += mag; total += p;
            int b = 0;
            while (b < BandEdges.Length && f >= BandEdges[b]) b++;
            bands[b] += p;
        }
        var frac = new float[bands.Length];
        if (total > 1e-20) for (int b = 0; b < bands.Length; b++) frac[b] = (float)(bands[b] / total);
        return (m > 1e-12 ? (float)(mw / m) : 0f, frac);
    }
}
