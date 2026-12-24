using System.Runtime.InteropServices;
using Rts.Platform;
using Rts.Platform.Media;
using SDL;
using static SDL.SDL3;

namespace Rts.Client.Tests;

/// <summary>(VK8) <see cref="SdlSoundOut"/> on SDL's drivers that make no sound: "dummy" throws the samples away, "disk" writes them to a file.</summary>
[Collection("HotkeyTable")] // SDL is one for the whole process
public class SdlSoundOutTests
{
    /// <summary>Before every opening: the end of SDL forgets the hints, and the next one would be on the loudspeakers.</summary>
    private static SdlSoundOut OpenOn(string driver, SdlSoundOut? again = null)
    {
        SDL_SetHintWithPriority(SDL_HINT_AUDIO_DRIVER, driver, SDL_HintPriority.SDL_HINT_OVERRIDE);
        var output = again ?? new SdlSoundOut();
        output.Open();
        return output;
    }

    private static void Until(Func<bool> done) => Assert.True(SpinWait.SpinUntil(done, 5000));

    [Fact]
    public void ItOpensPlaysClosesAndOpensAgain()
    {
        SdlSoundOut? output = null;
        for (int time = 0; time < 3; time++)
        {
            output = OpenOn("dummy", output);
            Assert.True(output.IsOpen);
            Assert.Equal("dummy", SDL_GetCurrentAudioDriver());
            output.SetMasterVolume(0.5f);
            int calls = 0, thread = 0, frames = 0;
            var allocated = new long[64];
            var stream = output.OpenStream(44100, block =>
            {
                allocated[calls % 64] = GC.GetAllocatedBytesForCurrentThread();
                (thread, frames) = (Environment.CurrentManagedThreadId, block.Length / 2);
                Volatile.Write(ref calls, calls + 1);
            })!;
            stream.Play();
            var voice = output.Load(new short[2000], 22050, 1)!;
            voice.Play();
            Until(() => Volatile.Read(ref calls) >= 40);
            Assert.False(voice.IsPlaying); // 2,000 samples at 22,050 = 9 blocks
            Assert.NotEqual(Environment.CurrentManagedThreadId, thread);
            Assert.Equal(SdlSoundOut.BlockFrames, frames);
            Assert.True(Enumerable.Range(10, 29).Count(i => allocated[i] == allocated[i - 1]) > 14, "the callback allocates");

            voice.Play();
            output.Close(); // while both play
            int last = calls;
            Assert.False(output.IsOpen);
            Assert.Null(output.Load([1, 2], 44100, 1));
            Assert.Null(output.OpenStream(44100, _ => { }));
            Thread.Sleep(30);
            Assert.Equal(last, calls);
            stream.Dispose(); // too late, and no harm
            voice.Dispose();
            output.Close();
        }
    }

    [Fact]
    public void WithoutADeviceItStaysClosedAndSilent()
    {
        var output = OpenOn("nosuchdriver");
        Assert.False(output.IsOpen);
        Assert.Contains("nosuchdriver", output.Error); // SDL's reason, in the one line the player's log has
        using (var engine = new Rts.Client.Audio.AudioEngine(OpenOn("nosuchdriver", output)))
        {
            Assert.False(engine.Init());
            Assert.Equal($"no audio device ({output.Error})", engine.Status);
        }
        output.SetMasterVolume(1);
        Assert.Null(output.Load([1, 2], 44100, 1));
        Assert.Null(output.OpenStream(44100, _ => { }));
        Assert.Null(output.OpenStream(44100, 512));
        output.Close();
        OpenOn("dummy", output); // a device that comes later
        Assert.True(output.IsOpen);
        Assert.Null(output.Error);
        output.Close();
        Assert.Equal(0u, (uint)SDL_WasInit(0));
    }

    [Fact]
    public void TheWindowsEndLeavesTheSoundAloneAndTheOtherWayRound()
    {
        var output = OpenOn("dummy");
        SDL_SetHintWithPriority(SDL_HINT_VIDEO_DRIVER, "dummy", SDL_HintPriority.SDL_HINT_OVERRIDE);
        Assert.True(SdlLibrary.Start(SDL_InitFlags.SDL_INIT_VIDEO));
        int calls = 0;
        output.OpenStream(44100, _ => Interlocked.Increment(ref calls))!.Play();
        SdlLibrary.End(SDL_InitFlags.SDL_INIT_VIDEO);
        int before = calls;
        Until(() => calls > before + 5);

        SDL_SetHintWithPriority(SDL_HINT_VIDEO_DRIVER, "dummy", SDL_HintPriority.SDL_HINT_OVERRIDE);
        Assert.True(SdlLibrary.Start(SDL_InitFlags.SDL_INIT_VIDEO));
        output.Close();
        Assert.NotEqual(0u, (uint)(SDL_WasInit(0) & SDL_InitFlags.SDL_INIT_VIDEO));
        SdlLibrary.End(SDL_InitFlags.SDL_INIT_VIDEO);
        Assert.Equal(0u, (uint)SDL_WasInit(0));
    }

    /// <summary>What the device gets is what the game made, sample after sample, without a hole.</summary>
    [Fact]
    public void TheDeviceGetsEverySampleOnce()
    {
        string file = Path.GetTempFileName();
        try
        {
            SDL_SetHint(SDL_HINT_AUDIO_DISK_OUTPUT_FILE, file);
            var output = OpenOn("disk");
            Assert.True(output.IsOpen);
            int at = 0;
            var stream = output.OpenStream(44100, block => { foreach (ref float x in block) x = 0.00001f * (1 + at++ % 90000); })!;
            stream.Play();
            Until(() => Volatile.Read(ref at) > 40000);
            output.Close();
            var got = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(file)).ToArray().SkipWhile(x => x == 0).ToArray();
            Assert.InRange(got.Length, 40000 - 4 * SdlSoundOut.BlockFrames, at);
            for (int i = 0; i < got.Length; i++)
                Assert.InRange(got[i], 0.00001f * (1 + i % 90000) * OutputMixer.Centre - 1e-6f, 0.00001f * (1 + i % 90000) * OutputMixer.Centre + 1e-6f);
        }
        finally { File.Delete(file); }
    }
}
