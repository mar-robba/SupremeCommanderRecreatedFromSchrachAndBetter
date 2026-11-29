using Rts.Client.Audio;

namespace Rts.Client.Tests;

/// <summary>(I9) The audio measurements on signals whose answer is known: a full-scale sine, white noise, silence, DC.</summary>
public class AudioMetricsTests
{
    private static float[] Sine(float hz, float seconds, float amp = 1f)
    {
        var b = new float[(int)(seconds * Synth.SampleRate)];
        for (int i = 0; i < b.Length; i++) b[i] = amp * MathF.Sin(2 * MathF.PI * hz * i / Synth.SampleRate);
        return b;
    }

    [Fact]
    public void FullScaleSineReadsMinusThreeLufsAtItsFrequency()
    {
        var s = AudioMetrics.Measure(Sine(997f, 1f));
        Assert.True(s.Finite);
        Assert.InRange(s.PeakDb, -0.01f, 0.01f);
        Assert.InRange(s.RmsDb, -3.1f, -2.9f);
        // BS.1770: a 0 dBFS 1 kHz sine = -3.01 LUFS (the K filter is about +0.7 dB there).
        Assert.InRange(s.Loudness, -3.5f, -2.5f);
        Assert.InRange(s.MaxMomentary, -3.5f, -2.5f);
        // Magnitude-weighted centroid: Hann leakage and the zero-padded last frame lift it a few per cent (1080 Hz).
        Assert.InRange(s.Centroid, 960f, 1150f);
        // 997 Hz sits on the 1 kHz band edge: the Hann main lobe splits between lowmid and mid.
        Assert.True(s.Bands[2] + s.Bands[3] > 0.98f, $"lowmid + mid hold {s.Bands[2] + s.Bands[3]:F3} of a 997 Hz sine");
        Assert.InRange(s.Bands.Sum(), 0.999f, 1.001f);
        Assert.InRange(MathF.Abs(s.Dc), 0f, 1e-3f);
        Assert.InRange(s.Duration, 0.999f, 1.001f);
        Assert.True(s.TailDb > -4f, $"a sine cut while loud has a loud tail ({s.TailDb:F1} dB)");
    }

    [Fact]
    public void LoudnessFollowsGainAndHalfAmplitudeIsSixDbLower()
    {
        var full = AudioMetrics.Measure(Sine(500f, 0.8f));
        var half = AudioMetrics.Measure(Sine(500f, 0.8f, 0.5f));
        Assert.InRange(full.Loudness - half.Loudness, 5.9f, 6.1f);
        Assert.True(full.Bands[2] > 0.95f, $"lowmid band (250 Hz - 1 kHz) holds {full.Bands[2]:F3} of a 500 Hz sine");
        var gained = AudioMetrics.Measure(Sine(500f, 0.8f), gain: 0.5f);
        Assert.InRange(gained.Loudness - half.Loudness, -0.01f, 0.01f);
    }

    [Fact]
    public void WhiteNoiseIsBrightAndLowSineIsDark()
    {
        var rng = new Random(5);
        var noise = new float[Synth.SampleRate];
        for (int i = 0; i < noise.Length; i++) noise[i] = (float)(rng.NextDouble() * 2 - 1) * 0.5f;
        var n = AudioMetrics.Measure(noise);
        Assert.True(n.Centroid > 5000f, $"noise centroid {n.Centroid:F0} Hz");
        Assert.Equal(n.Bands.Max(), n.Bands[4]);
        Assert.True(n.Bright > 0.9f);
        var low = AudioMetrics.Measure(Sine(60f, 1f));
        Assert.True(low.Centroid < 120f, $"60 Hz sine centroid {low.Centroid:F0} Hz");
        Assert.True(low.Low > 0.95f);
    }

    [Fact]
    public void SilenceAndDcAreMeasuredWithoutNaN()
    {
        var s = AudioMetrics.Measure(new float[4410]);
        Assert.True(s.Finite);
        Assert.Equal(-200f, s.Loudness);
        Assert.Equal(-200f, s.TailDb);
        Assert.Equal(0f, s.Centroid);
        Assert.All(s.Bands, b => Assert.True(float.IsFinite(b)));
        var dc = new float[4410];
        Array.Fill(dc, 0.5f);
        Assert.InRange(AudioMetrics.Measure(dc).Dc, 0.4999f, 0.5001f);
        var nan = Sine(440f, 0.1f);
        nan[10] = float.NaN;
        Assert.False(AudioMetrics.Measure(nan).Finite);
    }

    [Fact]
    public void FadedSineHasAQuietTail()
    {
        var b = Sine(440f, 0.5f);
        Synth.Release(b, 0.15f);
        var s = AudioMetrics.Measure(b);
        Assert.True(s.TailDb < SoundChecks.MaxTailDb, $"tail {s.TailDb:F1} dB after a release");
    }
}
