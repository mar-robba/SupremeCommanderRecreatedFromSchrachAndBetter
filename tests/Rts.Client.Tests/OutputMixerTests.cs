using Rts.Platform.Media;

namespace Rts.Client.Tests;

/// <summary>(VK8) What the loudspeakers get from <see cref="OutputMixer"/>, without a loudspeaker.</summary>
public class OutputMixerTests
{
    private const float Centre = OutputMixer.Centre;
    private readonly OutputMixer _mixer = new();

    /// <summary>In blocks of 100 frames, so that nothing hangs on the block's size.</summary>
    private float[] Hear(int frames)
    {
        var all = new float[2 * frames];
        for (int i = 0; i < all.Length; i += 200) _mixer.Render(all.AsSpan(i, Math.Min(200, all.Length - i)));
        return all;
    }

    private static short[] Tone(int samples, double turnsPerSample, double loud = 20000) =>
        Enumerable.Range(0, samples).Select(i => (short)Math.Round(loud * Math.Sin(2 * Math.PI * turnsPerSample * i))).ToArray();

    private static void Near(float expected, float heard, float within = 1e-5f) => Assert.InRange(heard, expected - within, expected + within);

    [Fact]
    public void AVoicePlaysItsSamplesOnceAndEnds()
    {
        var pcm = Tone(250, 0.01);
        var voice = _mixer.Load(pcm, 44100, 1)!;
        Assert.False(voice.IsPlaying);
        Assert.All(Hear(100), x => Assert.Equal(0, x)); // loaded is not playing
        voice.Play();
        Assert.True(voice.IsPlaying);
        var heard = Hear(200);
        Assert.True(voice.IsPlaying);
        heard = [.. heard, .. Hear(200)];
        Assert.False(voice.IsPlaying);
        for (int i = 0; i < 400; i++)
        for (int side = 0; side < 2; side++)
            Near(i < pcm.Length ? pcm[i] / 32768f * Centre : 0, heard[2 * i + side]);
        voice.Play(); // and once more
        Assert.Equal(heard, Hear(400));
    }

    /// <summary>The expected levels are raylib 6.0's, worked out by hand from its MixAudioFrames.</summary>
    [Theory]
    [InlineData(1f, 0f, 0.6875f, 0.6875f)]
    [InlineData(0.5f, 0f, 0.34375f, 0.34375f)]
    [InlineData(1f, -1f, 1f, 0f)]
    [InlineData(1f, 1f, 0f, 1f)]
    [InlineData(1f, 0.5f, 0.3671875f, 0.9140625f)]
    [InlineData(0.8f, -0.5f, 0.73125f, 0.29375f)]
    [InlineData(7f, -9f, 1f, 0f)] // beyond the ends = the ends
    public void VolumeAndPanFollowRaylibsLaw(float volume, float pan, float left, float right)
    {
        var mono = _mixer.Load(Enumerable.Repeat((short)16384, 100).ToArray(), 44100, 1)!;
        mono.SetVolume(volume);
        mono.SetPan(pan);
        mono.Play();
        var heard = Hear(100);
        Near(0.5f * left, heard[100]);
        Near(0.5f * right, heard[101]);

        var stereo = _mixer.Load(Enumerable.Range(0, 200).Select(i => (short)(i % 2 == 0 ? 16384 : -8192)).ToArray(), 44100, 2)!;
        stereo.SetVolume(volume);
        stereo.SetPan(pan);
        stereo.Play();
        heard = Hear(100);
        Near(0.5f * left, heard[100]);
        Near(-0.25f * right, heard[101]);
    }

    /// <summary>A tone of 2,000 a second. Between two samples a straight line would be wrong by up to 0.04 at the rate of 22,050.</summary>
    [Theory]
    [InlineData(22050, 1f)]
    [InlineData(22050, 0.8f)]
    [InlineData(44100, 2f)]
    [InlineData(48000, 1f)]
    [InlineData(44100, 0.5f)]
    public void RateAndPitchKeepTheTone(int rate, float pitch)
    {
        const int Samples = 2000;
        double turns = 2000.0 / rate;
        var voice = _mixer.Load(Tone(Samples, turns, 32767), rate, 1)!;
        voice.SetPitch(pitch);
        voice.SetPitch(0); // no such pitch: the one before stays
        voice.Play();
        double step = rate / 44100.0 * pitch;
        int frames = (int)Math.Ceiling(Samples / step);
        var heard = Hear(frames + 50);
        Assert.False(voice.IsPlaying);
        for (int i = 4; i < frames - 4; i++) Near((float)Math.Sin(2 * Math.PI * turns * step * i) * Centre, heard[2 * i], 0.012f);
        Assert.All(heard[(2 * frames)..], x => Assert.Equal(0, x));
    }

    [Fact]
    public void PlayStartsAgainStopIsSilentAndATwinPlaysBeside()
    {
        var pcm = Tone(1000, 0.013, 9000);
        var voice = _mixer.Load(pcm, 44100, 1)!;
        float Of(int i) => pcm[i] / 32768f * Centre;
        voice.Play();
        Hear(300);
        voice.Play();
        Near(Of(50), Hear(100)[100]);
        var twin = voice.Twin()!;
        Assert.False(twin.IsPlaying);
        twin.SetVolume(0.5f);
        twin.Play();
        var both = Hear(100);
        for (int i = 0; i < 100; i++) Near(Of(100 + i) + 0.5f * Of(i), both[2 * i]);
        voice.Stop();
        Assert.Equal((false, true), (voice.IsPlaying, twin.IsPlaying));
        Near(0.5f * Of(150), Hear(100)[100]);
        twin.Dispose();
        Assert.All(Hear(100), x => Assert.Equal(0, x));
        voice.Play();
        voice.Stop();
        voice.Play();
        Near(Of(50), Hear(100)[100]);
        voice.Dispose();
        Assert.False(voice.IsPlaying);
        Assert.All(Hear(100), x => Assert.Equal(0, x));
    }

    [Fact]
    public void WhatCannotBePlayedIsRefused()
    {
        Assert.Null(_mixer.Load([], 44100, 1));
        Assert.Null(_mixer.Load([1, 2, 3], 44100, 3));
        Assert.Null(_mixer.Load([1, 2], 0, 1));
        Assert.Null(_mixer.OpenStream(22050, _ => { }));
        Assert.Null(_mixer.OpenStream(48000, 512));
    }

    [Fact]
    public void TheMasterVolumeIsOverEverythingAndTheLimitDoesNotWrap()
    {
        _mixer.SetMasterVolume(0.5f);
        var filled = _mixer.OpenStream(44100, block => block.Fill(1f))!;
        filled.Play();
        Assert.All(Hear(100), x => Near(0.5f * Centre, x)); // from the first sample on
        _mixer.SetMasterVolume(0);
        var falling = Hear(100);
        for (int i = 2; i < 200; i++) Assert.InRange(falling[i - 2] - falling[i], 0.001f, 0.01f); // no step to hear
        Assert.All(Hear(100), x => Assert.Equal(0, x));

        _mixer.SetMasterVolume(3f); // = 1
        Hear(100);
        foreach (var (sign, expected) in new[] { (short.MaxValue, 1f), (short.MinValue, -1f) })
        {
            var voices = Enumerable.Range(0, 5).Select(_ => _mixer.Load(Enumerable.Repeat(sign, 100).ToArray(), 44100, 1)!).ToList();
            voices.ForEach(v => v.Play());
            Assert.All(Hear(90), x => Assert.Equal(expected, x));
            voices.ForEach(v => v.Dispose());
        }
    }

    [Fact]
    public void AStreamThatAsks()
    {
        int asked = 0, at = 0;
        bool broken = false;
        var stream = _mixer.OpenStream(44100, block =>
        {
            asked++;
            for (int i = 0; i < block.Length; i++) block[i] = 0.0001f * at++;
            if (broken) throw new InvalidOperationException();
        })!;
        Assert.Null(_mixer.OpenStream(44100, _ => { })); // one at a time
        Hear(100);
        Assert.Equal((0, false, false), (asked, stream.IsPlaying, stream.WantsBlock));
        stream.Play();
        Assert.True(stream.IsPlaying);
        var heard = Hear(300);
        Assert.Equal(3, asked); // each block once, whole
        for (int i = 0; i < heard.Length; i++) Near(0.0001f * i * Centre, heard[i]);

        broken = true;
        var voice = _mixer.Load(Enumerable.Repeat((short)16384, 100).ToArray(), 44100, 1)!;
        voice.Play();
        Assert.All(Hear(90), x => Near(0.5f * Centre, x)); // its block is silence, the rest plays on
        stream.Dispose();
        asked = 0;
        Hear(100);
        Assert.Equal((0, false), (asked, stream.IsPlaying));
        Assert.NotNull(_mixer.OpenStream(44100, _ => { }));
    }

    [Fact]
    public void AStreamThatIsFed()
    {
        var stream = _mixer.OpenStream(44100, 150)!;
        float[] Block(float from) => Enumerable.Range(0, 300).Select(i => from + 0.001f * i).ToArray();
        Assert.True(stream.WantsBlock);
        stream.Write(Block(0));
        Assert.True(stream.WantsBlock);
        stream.Write(Block(0.3f));
        Assert.False(stream.WantsBlock);
        stream.Write(Block(-1)); // nobody asked
        Assert.All(Hear(100), x => Assert.Equal(0, x));
        stream.Play();
        var heard = Hear(100);
        Assert.False(stream.WantsBlock);
        heard = [.. heard, .. Hear(100)]; // over the seam of the blocks
        Assert.True(stream.WantsBlock);
        for (int i = 0; i < 400; i++) Near(0.001f * i * Centre, heard[i]);
        Assert.All(Hear(200)[200..], x => Assert.Equal(0, x)); // ran dry
        Assert.True(stream.IsPlaying);
        stream.Write([0.5f, 0.25f]); // the rest of the block is silence
        heard = Hear(150);
        Near(0.5f * Centre, heard[0]);
        Near(0.25f * Centre, heard[1]);
        Assert.All(heard[2..], x => Assert.Equal(0, x));
        stream.Write(Block(0.1f));
        stream.Dispose();
        Assert.All(Hear(100), x => Assert.Equal(0, x));
    }

    /// <summary>Five equal passes, one of them must read 0 (why: <see cref="MediaSoundTests.TheMixerFillsTheStreamWithoutAllocating"/>).</summary>
    [Fact]
    public void ABlockAllocatesNothing()
    {
        var filled = _mixer.OpenStream(44100, block => block.Fill(0.1f))!;
        var fed = _mixer.OpenStream(44100, 64)!;
        var voices = new[] { _mixer.Load(Tone(3000, 0.01), 22050, 1)!, _mixer.Load(Tone(3000, 0.01), 44100, 2)! };
        filled.Play();
        fed.Play();
        var block = new float[2 * 441];
        long least = long.MaxValue;
        for (int pass = 0; pass < 5; pass++)
        {
            foreach (var v in voices) v.Play();
            fed.Write(block.AsSpan(0, 128));
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++) _mixer.Render(block); // the voices end in here
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.False(voices[0].IsPlaying);
        }
        Assert.Equal(0, least);
    }

    /// <summary>The device's thread takes blocks while the game's starts, stops, adds and removes: nothing throws, and nothing is heard or
    /// asked after it was disposed of.</summary>
    [Fact]
    public void TwoThreads()
    {
        bool end = false;
        int late = 0;
        Exception? fault = null;
        var device = new Thread(() =>
        {
            var block = new float[2 * 64];
            try { while (!Volatile.Read(ref end)) _mixer.Render(block); }
            catch (Exception e) { fault = e; }
        });
        device.Start();
        for (int round = 0; round < 400; round++)
        {
            bool gone = false;
            var stream = _mixer.OpenStream(44100, block =>
            {
                Thread.SpinWait(200);
                if (Volatile.Read(ref gone)) Interlocked.Increment(ref late);
            })!;
            stream.Play();
            var voice = _mixer.Load(Tone(500, 0.01), 44100, 1)!;
            var twin = voice.Twin()!;
            for (int i = 0; i < 20; i++)
            {
                (i % 2 == 0 ? voice : twin).Play();
                voice.SetPan(0.1f * (i % 10));
                Thread.SpinWait(50);
            }
            voice.Play();
            Assert.True(SpinWait.SpinUntil(() => !voice.IsPlaying, 5000)); // it comes to its end
            stream.Dispose();
            Volatile.Write(ref gone, true);
            twin.Dispose();
            voice.Dispose();
        }
        Volatile.Write(ref end, true);
        device.Join();
        Assert.Null(fault);
        Assert.Equal(0, late);
        Assert.All(Hear(100), x => Assert.Equal(0, x));
    }
}
