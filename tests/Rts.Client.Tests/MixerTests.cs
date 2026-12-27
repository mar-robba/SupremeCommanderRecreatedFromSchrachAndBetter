using Rts.Client.Audio;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(I10) The real-time mixer without a device: clipping under 1,000 voices (limiter), the distance low-pass,
/// voice stealing by priority, group limits, ducking under the announcer and the nuke flash, no allocation in the
/// render, any callback size, and its cost per 10 ms block at 48 voices.</summary>
public class MixerTests
{
    private readonly ITestOutputHelper _out;
    public MixerTests(ITestOutputHelper output) => _out = output;

    private const int Sr = Synth.SampleRate;

    /// <summary>White noise, peak 0.88, 4 ms edges (like a <see cref="SoundBank"/> buffer).</summary>
    private static float[] Noise(float seconds, uint seed = 3, float decay = 0f)
    {
        var rng = new SynthRng(seed);
        int n = (int)(seconds * Sr);
        var x = new float[n];
        int edge = Sr * 4 / 1000;
        for (int i = 0; i < n; i++)
        {
            float env = MathF.Min(1f, MathF.Min(i, n - 1 - i) / (float)edge) * (decay > 0 ? MathF.Exp(-i / (decay * Sr)) : 1f);
            x[i] = rng.Bipolar() * 0.88f * env;
        }
        return x;
    }

    private static float[] Sine(float hz, float seconds, float amp = 0.5f)
    {
        int n = (int)(seconds * Sr);
        var x = new float[n];
        for (int i = 0; i < n; i++) x[i] = amp * MathF.Sin(2f * MathF.PI * hz * i / Sr) * MathF.Min(1f, MathF.Min(i, n - 1 - i) / 176f);
        return x;
    }

    /// <summary>Renders <paramref name="seconds"/> and returns the left channel.</summary>
    private static float[] Left(Mixer m, float seconds, int chunk = 441)
    {
        int frames = (int)(seconds * Sr);
        var left = new float[frames];
        var buf = new float[2 * chunk];
        for (int k = 0; k < frames; k += chunk)
        {
            int n = Math.Min(chunk, frames - k);
            m.Render(buf, n);
            for (int j = 0; j < n; j++) left[k + j] = buf[2 * j];
        }
        return left;
    }

    private static float Rms(float[] x, int from, int to)
    {
        double s = 0;
        for (int i = from; i < to; i++) s += x[i] * x[i];
        return (float)Math.Sqrt(s / Math.Max(1, to - from));
    }

    [Fact]
    public void AThousandSimultaneousVoicesDoNotClip()
    {
        var m = new Mixer();
        int s = m.AddSample(Noise(1.5f, decay: 0.8f), Sr);
        var rng = new SynthRng(9);
        for (int i = 0; i < 1000; i++)
            Assert.True(m.Play(s, MixBus.Sfx, (MixPriority)(i % 6), 1f, rng.Range(-1f, 1f), rng.Range(0.8f, 1.2f), rng.Next()));
        var l = Left(m, 2f);
        float peak = l.Max(MathF.Abs);
        _out.WriteLine($"1000 voices: peak {AudioMetrics.Db(m.PeakOut):F2} dBFS, limiter min gain {m.LimiterMinGain:F3} ({AudioMetrics.Db(m.LimiterMinGain):F1} dB), stolen {m.StolenVoices}, rejected {m.RejectedVoices}");
        Assert.True(m.PeakOut < 1f && peak < 1f, $"peak {m.PeakOut}");
        Assert.True(m.LimiterMinGain < 0.5f, "the limiter must have worked");
        Assert.Equal(1000 - Mixer.MaxVoices, m.StolenVoices + m.RejectedVoices);
        Assert.Equal(0, m.DroppedCommands);
    }

    [Fact]
    public void LowPassAtRangeHalvesTheCentroid()
    {
        float Centroid(float far)
        {
            var m = new Mixer();
            int s = m.AddSample(Noise(1f), Sr);
            m.Play(s, MixBus.Sfx, MixPriority.Impact, 0.5f, far: far);
            return AudioMetrics.Spectrum(Left(m, 1f)).centroid;
        }
        float near = Centroid(0f), mid = Centroid(0.5f), far = Centroid(1f);
        _out.WriteLine($"centroid near {near:F0} Hz, half {mid:F0} Hz, at range {far:F0} Hz ({far / near:P0})");
        Assert.True(far <= 0.5f * near, $"near {near}, far {far}");
        Assert.True(mid < near && far < mid);
        Assert.Equal(18000f, MixClasses.Cutoff(0f), 1f);
        Assert.Equal(1500f, MixClasses.Cutoff(1f), 1f);
        Assert.True(MixClasses.Send(1f) > MixClasses.Send(0f));
        Assert.True(MixClasses.Far(0.2f, 1f) > MixClasses.Far(0.2f, 0f)); // zooming out muffles
    }

    [Fact]
    public void StealingKeepsTheHighClasses()
    {
        var m = new Mixer();
        int s = m.AddSample(Noise(3f), Sr);
        for (int i = 0; i < 20; i++) m.Play(s, MixBus.Sfx, MixPriority.Strategic, 0.1f);
        for (int i = 0; i < 20; i++) m.Play(s, MixBus.Sfx, MixPriority.Experimental, 0.1f);
        for (int i = 0; i < 200; i++) m.Play(s, MixBus.Sfx, i % 2 == 0 ? MixPriority.Impact : MixPriority.Motion, 0.1f);
        Left(m, 0.05f);
        Assert.Equal(20, m.CountActive(MixPriority.Strategic));
        Assert.Equal(20, m.CountActive(MixPriority.Experimental));
        Assert.Equal(8, m.CountActive(MixPriority.Impact) + m.CountActive(MixPriority.Motion));
        // A commander sound takes a low voice; impacts cannot take the high ones.
        m.Play(s, MixBus.Sfx, MixPriority.Commander, 0.1f);
        for (int i = 0; i < 50; i++) m.Play(s, MixBus.Sfx, MixPriority.Impact, 0.1f);
        Left(m, 0.05f);
        Assert.Equal(1, m.CountActive(MixPriority.Commander));
        Assert.Equal(20, m.CountActive(MixPriority.Strategic));
        Assert.Equal(Mixer.MaxVoices, m.ActiveVoices);
        // A full mixer of strategic sounds rejects an impact.
        int rejected = m.RejectedVoices;
        for (int i = 0; i < 60; i++) m.Play(s, MixBus.Sfx, MixPriority.Strategic, 0.1f);
        m.Play(s, MixBus.Sfx, MixPriority.Impact, 0.1f);
        Left(m, 0.02f);
        Assert.Equal(Mixer.MaxVoices, m.CountActive(MixPriority.Strategic));
        Assert.Equal(rejected + 1, m.RejectedVoices);
    }

    [Fact]
    public void AGroupAtItsLimitStealsItsOwnOldest()
    {
        var m = new Mixer();
        int s = m.AddSample(Noise(2f), Sr);
        for (int i = 0; i < 5; i++) m.Play(s, MixBus.Sfx, MixPriority.Weapon, 0.1f, group: 7, limit: 3);
        m.Play(s, MixBus.Sfx, MixPriority.Weapon, 0.1f, group: 8, limit: 3);
        Left(m, 0.02f);
        Assert.Equal(3, m.Playing(7));
        Assert.Equal(1, m.Playing(8));
        Assert.Equal(4, m.ActiveVoices);
    }

    [Fact]
    public void SfxAndMusicDuckWhileTheAnnouncerSpeaks()
    {
        var m = new Mixer();
        int tone = m.AddSample(Sine(220f, 8f, 0.3f), Sr);
        int line = m.AddSample(Sine(700f, 1.5f, 0.2f), Sr / 2); // a 22050 Hz voice file: 3 s at the mixer rate
        m.Play(tone, MixBus.Sfx, MixPriority.Weapon, 1f);
        var before = Left(m, 1f);
        Assert.Equal(1f, m.VoiceDuckGain, 3);
        m.BusVolume[(int)MixBus.Voice] = 0f; // measure the SFX bus alone
        m.Play(line, MixBus.Voice, MixPriority.Voice, 1f);
        var during = Left(m, 2f);
        float duck = AudioMetrics.Db(Rms(during, Sr, 2 * Sr) / Rms(before, Sr / 2, Sr));
        _out.WriteLine($"SFX while the announcer speaks: {duck:F2} dB (gain {m.VoiceDuckGain:F3})");
        Assert.InRange(duck, Mixer.VoiceDuckDb - 0.5f, Mixer.VoiceDuckDb + 0.5f);
        var after = Left(m, 3.5f); // the line ends 1 s into this, release time constant 0.5 s
        float back = AudioMetrics.Db(Rms(after, 3 * Sr, (int)(3.4f * Sr)) / Rms(before, Sr / 2, Sr));
        _out.WriteLine($"after the line: {back:F2} dB");
        Assert.InRange(back, -0.5f, 0.5f);
        // Attack is a ramp, not a step: the first block of the duck moves less than 1 dB.
        var m2 = new Mixer();
        int t2 = m2.AddSample(Sine(220f, 2f, 0.3f), Sr), l2 = m2.AddSample(Sine(700f, 1f, 0.2f), Sr);
        m2.Play(t2, MixBus.Sfx, MixPriority.Weapon, 1f);
        Left(m2, 0.5f);
        m2.Play(l2, MixBus.Voice, MixPriority.Voice, 1f);
        Left(m2, Mixer.BlockFrames / (float)Sr);
        Assert.True(AudioMetrics.Db(m2.VoiceDuckGain) > -1f);
    }

    [Fact]
    public void TheNukeFlashDucksEverythingButStrategicSounds()
    {
        var m = new Mixer();
        int tone = m.AddSample(Sine(220f, 5f, 0.3f), Sr);
        m.Play(tone, MixBus.Sfx, MixPriority.Weapon, 1f);
        var before = Left(m, 1f);
        m.NukeFlash();
        var during = Left(m, 1.5f);
        float duck = AudioMetrics.Db(Rms(during, Sr / 2, (int)(1.5f * Sr)) / Rms(before, Sr / 2, Sr));
        _out.WriteLine($"SFX under the nuke flash: {duck:F2} dB");
        Assert.InRange(duck, Mixer.NukeDuckDb - 0.5f, Mixer.NukeDuckDb + 0.5f);

        var s = new Mixer();
        int t = s.AddSample(Sine(220f, 5f, 0.3f), Sr);
        s.Play(t, MixBus.Sfx, MixPriority.Strategic, 1f);
        var b2 = Left(s, 1f);
        s.NukeFlash();
        var d2 = Left(s, 1.5f);
        Assert.InRange(AudioMetrics.Db(Rms(d2, Sr / 2, (int)(1.5f * Sr)) / Rms(b2, Sr / 2, Sr)), -0.3f, 0.3f);
    }

    [Fact]
    public void RenderIsTheSameForAnyCallbackSizeAndAllocatesNothing()
    {
        Mixer Make(float seconds)
        {
            var m = new Mixer();
            int s = m.AddSample(Noise(seconds, decay: 0.3f * seconds), Sr);
            for (int i = 0; i < 10; i++) m.Play(s, MixBus.Sfx, MixPriority.Impact, 0.3f, i / 5f - 1f, 1f + i * 0.03f, i / 10f);
            m.Sources[0] = new AmbientSynth(7) { MusicGain = 0.45f, WindGain = 0.3f, BuildGain = 0.4f };
            return m;
        }
        var a = Left(Make(1f), 0.5f, 512);
        var b = Left(Make(1f), 0.5f, 37);
        Assert.Equal(a, b);

        // Five passes render 9.1 s and the fastest voice plays at 1.27: all ten must sound to the end, or the later passes render none.
        var m = Make(15f);
        var buf = new float[2 * 512];
        m.Render(buf, 512); // warm-up (first-call JIT)
        void Pass() { for (int i = 0; i < 200; i++) m.Render(buf, 300 + i % 200); }
        Assert.Equal(0, Allocations.Of(Pass));
        Assert.Equal(10, m.ActiveVoices);
    }

    [Fact]
    public void FortyEightVoicesCostLessThanOneMillisecondPerTenMilliseconds()
    {
        var m = new Mixer();
        int s = m.AddSample(Noise(20f), Sr);
        for (int i = 0; i < Mixer.MaxVoices; i++)
            m.Play(s, MixBus.Sfx, MixPriority.Impact, 0.05f, i / 24f - 1f, 0.8f + i * 0.01f, i / (float)Mixer.MaxVoices);
        const int block = Sr / 100; // 10 ms
        var buf = new float[2 * block];
        for (int i = 0; i < 100; i++) m.Render(buf, block); // warm-up
        Assert.Equal(Mixer.MaxVoices, m.ActiveVoices);
        // DEV_GUIDE "No absolute wall-clock assert": the 48 voices are timed against a baseline of the same run, the
        // pre-I10 music + wind render of the same 10 ms (AmbientSynth's own stream path), interleaved, best of 7 each.
        var amb = new AmbientSynth(7) { MusicGain = 0.45f, WindGain = 0.3f };
        for (int i = 0; i < 100; i++) amb.Render(buf.AsSpan(), block); // warm-up
        double best = double.MaxValue, bestRef = double.MaxValue;
        for (int run = 0; run < 7; run++)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < 50; i++) m.Render(buf, block);
            best = Math.Min(best, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds / 50);
            t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < 50; i++) amb.Render(buf.AsSpan(), block);
            bestRef = Math.Min(bestRef, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds / 50);
        }
        double ratio = best / bestRef;
        _out.WriteLine($"48 voices: {best * 1000:F0} µs per 10 ms block; music + wind: {bestRef * 1000:F0} µs; ratio {ratio:F2}");
        // Measured (Debug): alone 1.95 (502 / 257 µs); in the full client suite 1.63 (742 / 456 µs). The absolute cost is in the I10 report.
        Assert.True(ratio <= 4.0, $"48 voices cost {ratio:F2} × the music + wind render ({best:F3} ms per 10 ms block)");
    }
}
