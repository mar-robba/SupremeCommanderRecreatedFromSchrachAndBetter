using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Raylib_cs;
using Rts.Client.Audio;
using Rts.Platform.Media;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(VK1) What the game asks of <see cref="ISoundOut"/>, on loudspeakers that only write down what they are told.</summary>
public class MediaSoundTests
{
    private sealed class Notebook : ISoundOut
    {
        public readonly List<string> Said = new();
        public bool HasDevice = true, TakesFill = true, Playing;
        public int Waiting;
        public SoundFill? Fill;
        private int _sounds;

        public bool IsOpen { get; set; }
        public void Open() { Said.Add("open"); IsOpen = HasDevice; }
        public void Close() { Said.Add("close"); IsOpen = false; }
        public void SetMasterVolume(float volume) => Said.Add($"master {volume}");
        public ISound? Load(ReadOnlySpan<short> samples, int sampleRate, int channels)
        {
            if (samples.Length == 0) return null;
            var s = new Sound(this, $"sound{_sounds++}");
            Said.Add($"{s.Name} loaded {samples.Length} {sampleRate} {channels}");
            return s;
        }
        public ISoundStream? OpenStream(int sampleRate, SoundFill fill)
        {
            Said.Add($"fill stream {sampleRate}" + (TakesFill ? "" : " refused"));
            Fill = TakesFill ? fill : null;
            return TakesFill ? new Stream(this) : null;
        }
        public ISoundStream? OpenStream(int sampleRate, int blockFrames) { Said.Add($"block stream {sampleRate} {blockFrames}"); return new Stream(this); }

        private sealed class Sound(Notebook book, string name) : ISound
        {
            public string Name => name;
            public bool IsPlaying { get; private set; }
            public void Play() { book.Said.Add(name + " play"); IsPlaying = true; }
            public void Stop() { book.Said.Add(name + " stop"); IsPlaying = false; }
            public void SetVolume(float volume) => book.Said.Add(FormattableString.Invariant($"{name} volume {volume}"));
            public void SetPan(float pan) => book.Said.Add($"{name} pan {pan}");
            public void SetPitch(float pitch) => book.Said.Add($"{name} pitch {pitch}");
            public ISound? Twin() { var t = new Sound(book, name + "twin"); book.Said.Add(t.Name + " made"); return t; }
            public void Dispose() => book.Said.Add(name + " gone");
        }

        private sealed class Stream(Notebook book) : ISoundStream
        {
            public bool IsPlaying => book.Playing;
            public void Play() { book.Said.Add("stream play"); book.Playing = true; }
            public bool WantsBlock => book.Waiting > 0;
            public void Write(ReadOnlySpan<float> samples) { book.Said.Add($"stream write {samples.Length}"); book.Waiting--; }
            public void Dispose() => book.Said.Add("stream gone");
        }

        public List<string> Take() { var l = Said.ToList(); Said.Clear(); return l; }
    }

    /// <summary>A bank with one sound of one variant.</summary>
    private static float[][][] BankOf(SoundId id, float[] pcm)
    {
        var bank = Enumerable.Range(0, SoundBank.Count).Select(_ => Array.Empty<float[]>()).ToArray();
        bank[(int)id] = [pcm];
        return bank;
    }

    [Fact]
    public void WithoutADeviceNothingIsAskedAndNothingFails()
    {
        var book = new Notebook { HasDevice = false };
        using (var engine = new AudioEngine(book))
        {
            Assert.False(engine.Init());
            Assert.Equal("no audio device", engine.Status);
            engine.OpenStream(mixer: true);
            engine.LoadBank(BankOf(SoundId.UiClick, new float[100]));
            engine.SetMasterVolume(1);
            engine.PumpStream(new AmbientSynth());
            Assert.False(engine.Play(SoundId.UiClick, 1));
        }
        Assert.Equal(["open"], book.Said);
    }

    [Fact]
    public void OnlyWhoOpenedTheDeviceClosesIt()
    {
        var book = new Notebook { IsOpen = true };
        using (var engine = new AudioEngine(book)) Assert.True(engine.Init());
        Assert.Empty(book.Said);
    }

    /// <summary>The path without the mixer: twins up to the sound's number of voices, everything set before it plays, a pumped stream.</summary>
    [Fact]
    public void WithoutTheMixerEverySoundHasItsVoices()
    {
        var book = new Notebook();
        var engine = new AudioEngine(book);
        engine.Init();
        engine.OpenStream(mixer: false);
        Assert.Equal(["open", "block stream 44100 4096", "stream play"], book.Take());

        int voices = SoundBank.Info(SoundId.UiClick).Voices;
        Assert.True(voices > 1);
        engine.LoadBank(BankOf(SoundId.UiClick, new float[100]));
        Assert.Equal(["sound0 loaded 100 44100 1", .. Enumerable.Repeat("sound0twin made", voices - 1)], book.Take());

        for (int i = 0; i < voices; i++) Assert.True(engine.Play(SoundId.UiClick, 2, pan: -3, pitch: 9));
        Assert.Equal(voices, engine.Playing(SoundId.UiClick));
        var said = book.Take();
        Assert.Equal(4 * voices, said.Count);
        Assert.Equal(["volume 1", "pan -1", "pitch 4", "play"], said.Take(4).Select(s => s[(s.IndexOf(' ') + 1)..]));
        Assert.False(engine.Play(SoundId.UiClick, 1, minStealAge: 1000)); // all busy, none old enough
        Assert.True(engine.Play(SoundId.UiClick, 1, minStealAge: -1000)); // the oldest stops
        Assert.EndsWith(" stop", book.Take()[0]);

        book.Waiting = 5;
        engine.PumpStream(new AmbientSynth());
        Assert.Equal(["stream write 8192", "stream write 8192"], book.Take());
        (book.Waiting, book.Playing) = (0, false); // it ran dry
        engine.PumpStream(new AmbientSynth());
        Assert.Equal(["stream play"], book.Take());

        engine.Dispose();
        Assert.Equal(["stream gone", .. Enumerable.Repeat("sound0twin gone", voices - 1), "sound0 gone", "close"], book.Take());
    }

    /// <summary>Five equal passes, and every block must read 0 bytes in one of them: the counter is not exact beside other tests (while
    /// another thread allocates large arrays, a window with nothing in it can read some KB). What the fill itself allocates is there in each pass.</summary>
    [Fact]
    public void TheMixerFillsTheStreamWithoutAllocating()
    {
        var clean = new bool[40];
        for (int pass = 0; pass < 5; pass++) FillThroughTheMixer(clean);
        Assert.Equal([], Enumerable.Range(0, clean.Length).Where(block => !clean[block]));
    }

    private static void FillThroughTheMixer(bool[] clean)
    {
        var book = new Notebook();
        var engine = new AudioEngine(book);
        engine.Init();
        engine.OpenStream(mixer: true);
        Assert.Equal(["open", "fill stream 44100", "stream play"], book.Take());
        var pcm = Enumerable.Range(0, 60000).Select(i => 0.5f * MathF.Sin(i * 0.05f)).ToArray();
        engine.LoadBank(BankOf(SoundId.UiClick, pcm));
        Assert.True(engine.Play(SoundId.UiClick, 0.8f, pan: 0.3f, pitch: 1.2f));
        Assert.Empty(book.Take()); // nothing but the stream

        var alone = new Mixer(Synth.SampleRate);
        alone.Play(alone.AddSample(pcm, Synth.SampleRate), MixClasses.BusOf(SoundId.UiClick), MixClasses.PriorityOf(SoundId.UiClick), 0.8f, 0.3f, 1.2f);
        var ours = new float[2 * 470];
        var expected = new float[2 * 470];
        float loudest = 0;
        for (int block = 0; block < clean.Length; block++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            book.Fill!(ours);
            clean[block] |= GC.GetAllocatedBytesForCurrentThread() == before;
            alone.Render(expected, 470);
            Assert.Equal(expected, ours);
            loudest = Math.Max(loudest, ours.Max());
        }
        Assert.True(loudest > 0.05f);
        engine.Dispose();
        Assert.Equal(["stream gone", "close"], book.Take());
    }

    [Fact]
    public void WhenTheMixerIsRefusedTheOldPathPlays()
    {
        var book = new Notebook { TakesFill = false };
        using var engine = new AudioEngine(book);
        engine.Init();
        engine.OpenStream(mixer: true);
        Assert.Null(engine.Mixer);
        Assert.Equal(["open", "fill stream 44100 refused", "block stream 44100 4096", "stream play"], book.Take());
    }

    [Fact]
    public void AVoiceLineIsLoadedOnceAndFollowsTheVolume()
    {
        var book = new Notebook();
        var settings = new AudioSettings { Voice = 0.5f };
        var voice = new VoiceAnnouncer(settings, device: true, loadNow: true, output: book);
        var line = voice.Table!.Lines.First(l => voice.Say(l.Id, 0));
        voice.Update(0);
        var said = book.Take();
        Assert.Matches("^sound0 loaded [0-9]{4,} 22050 1$", said[0]);
        Assert.Equal(["sound0 volume 0.5", "sound0 play"], said.Skip(1));
        settings.Voice = 0.25f;
        voice.Update(0.1);
        Assert.Equal(["sound0 volume 0.25"], book.Take());
        voice.Reset();
        Assert.Equal(["sound0 stop"], book.Take());
        Assert.True(voice.Say(line.Id, 10000));
        voice.Update(10000);
        Assert.Equal(["sound0 volume 0.25", "sound0 play"], book.Take()); // not loaded again
        voice.Dispose();
        Assert.Equal(["sound0 stop", "sound0 gone"], book.Take());
    }
}

/// <summary>
/// (VK1) <see cref="RaylibSoundOut"/> gives the device the same samples as raylib's own calls. The samples are read from raylib's mix, before the
/// master volume, which is 0 here: nothing is heard. Without an audio device there is nothing to compare. Goes when raylib goes (VK8).
/// </summary>
public unsafe class MediaSoundDeviceTests(ITestOutputHelper log)
{
    private const int Kept = 2 * 10000;
    private static readonly float[] s_heard = new float[Kept];
    private static volatile int s_count; // samples kept since the first one that is not 0
    private static volatile bool s_listening;
    private static volatile int s_fillThread;
    private static int s_fillAt;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Listen(void* data, uint frames)
    {
        if (!s_listening) return;
        var mix = new ReadOnlySpan<float>(data, (int)frames * 2);
        if (s_count == 0)
        {
            int first = mix.IndexOfAnyExcept(0f);
            if (first < 0) return;
            mix = mix[first..];
        }
        int n = Math.Min(mix.Length, Kept - s_count);
        mix[..n].CopyTo(s_heard.AsSpan(s_count));
        s_count += n;
    }

    private static float[] Hear(Action play, Action stop)
    {
        s_count = 0;
        s_listening = true;
        play();
        Assert.True(SpinWait.SpinUntil(() => s_count >= Kept, 5000), $"only {s_count} samples came");
        s_listening = false;
        stop();
        Thread.Sleep(60); // the device's thread leaves the block it is in
        return s_heard.ToArray();
    }

    private static float Tone(int i) => 0.4f * MathF.Sin(i * 0.031f) + 0.2f * MathF.Sin(i * 0.17f);

    private static void NextTone(Span<float> samples)
    {
        for (int i = 0; i < samples.Length; i += 2, s_fillAt++) (samples[i], samples[i + 1]) = (Tone(s_fillAt + 1), -Tone(2 * s_fillAt + 1));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void RawFill(void* data, uint frames) => NextTone(new Span<float>(data, (int)frames * 2));

    [Fact]
    public void TheDeviceGetsRaylibsSamples()
    {
        GameWindow.WarningsOnly();
        var output = new RaylibSoundOut();
        output.Open();
        if (!output.IsOpen)
        {
            log.WriteLine("NOTHING WAS CHECKED: this machine has no audio device");
            return;
        }
        output.SetMasterVolume(0);
        Raylib.AttachAudioMixedProcessor(&Listen);
        try
        {
            var pcm = Enumerable.Range(1, 60000).Select(i => (short)(32767 * Tone(i))).ToArray();
            foreach (var (rate, channels) in new[] { (44100, 1), (22050, 1), (44100, 2) })
            foreach (var (volume, pan, pitch) in new[] { (1f, 0f, 1f), (0.7f, -0.4f, 0.8f) })
            {
                // new sounds for each setting: raylib's resampler begins a second play with what it held when the first was stopped, a matter of chance
                Sound theirs;
                fixed (short* p = pcm) theirs = Raylib.LoadSoundFromWave(new Wave { FrameCount = (uint)(pcm.Length / channels), SampleRate = (uint)rate, SampleSize = 16, Channels = (uint)channels, Data = p });
                var ours = output.Load(pcm, rate, channels)!;
                var twin = ours.Twin()!;
                Raylib.SetSoundVolume(theirs, volume);
                Raylib.SetSoundPan(theirs, pan);
                Raylib.SetSoundPitch(theirs, pitch);
                var expected = Hear(() => Raylib.PlaySound(theirs), () => Raylib.StopSound(theirs));
                Assert.True(expected.Max() > 0.05f);
                var mixer = new OutputMixer(); // (VK8) what --gfx vk plays instead: as loud on each side, another resampling
                var there = mixer.Load(pcm, rate, channels)!;
                there.SetVolume(volume);
                there.SetPan(pan);
                there.SetPitch(pitch);
                there.Play();
                var mixed = new float[Kept];
                mixer.Render(mixed);
                for (int side = 0; side < 2; side++)
                {
                    float level = Level(mixed, side) / Level(expected, side);
                    log.WriteLine($"{rate} Hz, {channels} ch, volume {volume}, pan {pan}, pitch {pitch}, side {side}: OutputMixer / raylib = {level:F4}");
                    Assert.InRange(level, 0.99f, 1.01f);
                }
                foreach (var voice in new[] { ours, twin })
                {
                    voice.SetVolume(volume);
                    voice.SetPan(pan);
                    voice.SetPitch(pitch);
                    Assert.False(voice.IsPlaying);
                    var heard = Hear(() => { voice.Play(); Assert.True(voice.IsPlaying); }, voice.Stop);
                    Assert.False(voice.IsPlaying);
                    Assert.Equal((rate, channels, volume, 0), (rate, channels, volume, Differences(expected, heard)));
                }
                twin.Dispose();
                ours.Dispose();
                Raylib.UnloadSound(theirs);
            }
            Assert.Null(output.Load([], 44100, 1));

            // a stream that asks
            var stream = Raylib.LoadAudioStream(44100, 32, 2);
            Raylib.SetAudioStreamCallback(stream, &RawFill);
            s_fillAt = 0;
            var asked = Hear(() => Raylib.PlayAudioStream(stream), () => Raylib.StopAudioStream(stream));
            Raylib.UnloadAudioStream(stream);
            s_fillAt = 0;
            var filled = output.OpenStream(44100, samples => { s_fillThread = Environment.CurrentManagedThreadId; NextTone(samples); })!;
            Assert.Null(output.OpenStream(44100, _ => { })); // one at a time
            Assert.False(filled.WantsBlock);
            Assert.Equal(0, Differences(asked, Hear(filled.Play, filled.Dispose)));
            Assert.NotEqual(Environment.CurrentManagedThreadId, s_fillThread);

            // a failure is silence, and the next stream plays again
            int calls = 0;
            var broken = output.OpenStream(44100, samples => { samples.Fill(1); calls++; throw new InvalidOperationException(); })!;
            (s_count, s_listening) = (0, true);
            broken.Play();
            Assert.True(SpinWait.SpinUntil(() => calls > 5, 5000));
            broken.Dispose();
            Assert.Equal(0, s_count);

            // a stream that is fed, by this thread: when it falls behind (a loaded machine) the device plays silence, which says nothing
            // about the stream. Such a run is thrown away and done again; a run fed in time must match sample for sample.
            var block = new float[2 * 4096];
            for (int attempt = 1; ; attempt++)
            {
                s_fillAt = 0;
                var fed = output.OpenStream(44100, 4096)!;
                long longest = 0;
                var written = Hear(() =>
                {
                    long last = Stopwatch.GetTimestamp();
                    fed.Play();
                    while (s_count < Kept)
                    {
                        if (fed.WantsBlock) { NextTone(block); fed.Write(block); }
                        Thread.Sleep(2);
                        long now = Stopwatch.GetTimestamp();
                        longest = Math.Max(longest, now - last);
                        last = now;
                    }
                }, fed.Dispose);
                // a block lasts 93 ms: a feeder never away for more than 40 ms was in time
                bool late = longest > Stopwatch.Frequency / 25;
                int differences = Differences(asked, written);
                if (late && differences > 0 && attempt < 20) { Thread.Sleep(250); continue; }
                Assert.True(differences == 0, $"{differences} samples differ, attempt {attempt}, fed {(late ? "late" : "in time")}");
                break;
            }
        }
        finally
        {
            Raylib.DetachAudioMixedProcessor(&Listen);
            output.Close();
        }
        Assert.False(output.IsOpen);
    }

    private static float Level(float[] stereo, int side) => MathF.Sqrt(stereo.Where((_, i) => i % 2 == side).Average(x => x * x));

    private static int Differences(float[] a, float[] b)
    {
        int n = 0;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) n++;
        return n;
    }
}
