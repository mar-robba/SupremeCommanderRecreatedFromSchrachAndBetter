using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Raylib_cs;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK1) The loudspeakers of the game.</summary>
public static class SoundOut
{
    /// <summary>The library behind the door.</summary>
    public static ISoundOut Backend = new RaylibSoundOut();
}

/// <summary>(VK1) <see cref="ISoundOut"/> on raylib.</summary>
public sealed unsafe class RaylibSoundOut : ISoundOut
{
    private const int Stereo = 2;
    private static SoundFill? s_fill; // raylib's stream callback has no user data

    public bool IsOpen => Raylib.IsAudioDeviceReady();
    public void Open() => Raylib.InitAudioDevice();
    public void Close() => Raylib.CloseAudioDevice();
    public void SetMasterVolume(float volume) => Raylib.SetMasterVolume(volume);

    public ISound? Load(ReadOnlySpan<short> samples, int sampleRate, int channels)
    {
        fixed (short* p = samples)
        {
            var wave = new Wave { FrameCount = (uint)(samples.Length / channels), SampleRate = (uint)sampleRate, SampleSize = 16, Channels = (uint)channels, Data = p };
            var sound = Raylib.LoadSoundFromWave(wave);
            return Raylib.IsSoundValid(sound) ? new Voice(sound, false) : null;
        }
    }

    public ISoundStream? OpenStream(int sampleRate, SoundFill fill)
    {
        if (s_fill != null) return null;
        var stream = Raylib.LoadAudioStream((uint)sampleRate, 32, Stereo);
        if (!Raylib.IsAudioStreamValid(stream)) return null;
        s_fill = fill;
        Raylib.SetAudioStreamCallback(stream, &Fill);
        return new Stream(stream, true);
    }

    public ISoundStream? OpenStream(int sampleRate, int blockFrames)
    {
        Raylib.SetAudioStreamBufferSizeDefault(blockFrames);
        var stream = Raylib.LoadAudioStream((uint)sampleRate, 32, Stereo);
        Raylib.SetAudioStreamBufferSizeDefault(0);
        return Raylib.IsAudioStreamValid(stream) ? new Stream(stream, false) : null;
    }

    /// <summary>On the device's thread. Nothing may throw across the native boundary, so a failure is silence.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Fill(void* data, uint frames)
    {
        var samples = new Span<float>(data, (int)frames * Stereo);
        var fill = s_fill;
        if (fill == null) { samples.Clear(); return; }
        try { fill(samples); }
        catch { samples.Clear(); }
    }

    private sealed class Voice(Sound sound, bool twin) : ISound
    {
        public bool IsPlaying => Raylib.IsSoundPlaying(sound);
        public void Play() => Raylib.PlaySound(sound);
        public void Stop() => Raylib.StopSound(sound);
        public void SetVolume(float volume) => Raylib.SetSoundVolume(sound, volume);
        public void SetPan(float pan) => Raylib.SetSoundPan(sound, pan);
        public void SetPitch(float pitch) => Raylib.SetSoundPitch(sound, pitch);

        public ISound? Twin()
        {
            var alias = Raylib.LoadSoundAlias(sound);
            return Raylib.IsSoundValid(alias) ? new Voice(alias, true) : null;
        }

        public void Dispose()
        {
            Raylib.StopSound(sound);
            if (twin) Raylib.UnloadSoundAlias(sound);
            else Raylib.UnloadSound(sound);
        }
    }

    private sealed class Stream(AudioStream stream, bool filled) : ISoundStream
    {
        public bool IsPlaying => Raylib.IsAudioStreamPlaying(stream);
        public void Play() => Raylib.PlayAudioStream(stream);
        public bool WantsBlock => !filled && Raylib.IsAudioStreamProcessed(stream);

        public void Write(ReadOnlySpan<float> samples)
        {
            fixed (float* p = samples) Raylib.UpdateAudioStream(stream, p, samples.Length / Stereo);
        }

        public void Dispose()
        {
            Raylib.StopAudioStream(stream);
            if (filled) s_fill = null;
            Raylib.UnloadAudioStream(stream);
        }
    }
}
