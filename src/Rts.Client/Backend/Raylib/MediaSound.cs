using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Raylib_cs;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>
/// (VK1) <see cref="ISoundOut"/> on raylib, for <c>--gfx gl</c> alone (VK8: Vulkan's is <see cref="SdlSoundOut"/>). The calls go through
/// <see cref="Native"/>, not through Raylib_cs: while VK4 to VK7 were built it played beside Vulkan too.
/// </summary>
public sealed unsafe class RaylibSoundOut : ISoundOut
{
    private const int Stereo = 2;
    private static SoundFill? s_fill; // raylib's stream callback has no user data

    public bool IsOpen => Native.IsAudioDeviceReady() != 0;
    public void Open()
    {
        Native.SetTraceLogLevel((int)TraceLogLevel.Warning);
        Native.InitAudioDevice();
    }
    public void Close() => Native.CloseAudioDevice();
    public void SetMasterVolume(float volume) => Native.SetMasterVolume(volume);

    public ISound? Load(ReadOnlySpan<short> samples, int sampleRate, int channels)
    {
        fixed (short* p = samples)
        {
            var wave = new Wave { FrameCount = (uint)(samples.Length / channels), SampleRate = (uint)sampleRate, SampleSize = 16, Channels = (uint)channels, Data = p };
            var sound = Native.LoadSoundFromWave(wave);
            return Native.IsSoundValid(sound) != 0 ? new Voice(sound, false) : null;
        }
    }

    public ISoundStream? OpenStream(int sampleRate, SoundFill fill)
    {
        if (s_fill != null) return null;
        var stream = Native.LoadAudioStream((uint)sampleRate, 32, Stereo);
        if (Native.IsAudioStreamValid(stream) == 0) return null;
        s_fill = fill;
        Native.SetAudioStreamCallback(stream, &Fill);
        return new Stream(stream, true);
    }

    public ISoundStream? OpenStream(int sampleRate, int blockFrames)
    {
        Native.SetAudioStreamBufferSizeDefault(blockFrames);
        var stream = Native.LoadAudioStream((uint)sampleRate, 32, Stereo);
        Native.SetAudioStreamBufferSizeDefault(0);
        return Native.IsAudioStreamValid(stream) != 0 ? new Stream(stream, false) : null;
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
        public bool IsPlaying => Native.IsSoundPlaying(sound) != 0;
        public void Play() => Native.PlaySound(sound);
        public void Stop() => Native.StopSound(sound);
        public void SetVolume(float volume) => Native.SetSoundVolume(sound, volume);
        public void SetPan(float pan) => Native.SetSoundPan(sound, pan);
        public void SetPitch(float pitch) => Native.SetSoundPitch(sound, pitch);

        public ISound? Twin()
        {
            var alias = Native.LoadSoundAlias(sound);
            return Native.IsSoundValid(alias) != 0 ? new Voice(alias, true) : null;
        }

        public void Dispose()
        {
            Native.StopSound(sound);
            if (twin) Native.UnloadSoundAlias(sound);
            else Native.UnloadSound(sound);
        }
    }

    private sealed class Stream(AudioStream stream, bool filled) : ISoundStream
    {
        public bool IsPlaying => Native.IsAudioStreamPlaying(stream) != 0;
        public void Play() => Native.PlayAudioStream(stream);
        public bool WantsBlock => !filled && Native.IsAudioStreamProcessed(stream) != 0;

        public void Write(ReadOnlySpan<float> samples)
        {
            fixed (float* p = samples) Native.UpdateAudioStream(stream, p, samples.Length / Stereo);
        }

        public void Dispose()
        {
            Native.StopAudioStream(stream);
            if (filled) s_fill = null;
            Native.UnloadAudioStream(stream);
        }
    }

    private static class Native
    {
        private const string Library = "raylib";
        [DllImport(Library)] public static extern void SetTraceLogLevel(int level);
        [DllImport(Library)] public static extern void InitAudioDevice();
        [DllImport(Library)] public static extern void CloseAudioDevice();
        [DllImport(Library)] public static extern byte IsAudioDeviceReady();
        [DllImport(Library)] public static extern void SetMasterVolume(float volume);
        [DllImport(Library)] public static extern Sound LoadSoundFromWave(Wave wave);
        [DllImport(Library)] public static extern Sound LoadSoundAlias(Sound source);
        [DllImport(Library)] public static extern byte IsSoundValid(Sound sound);
        [DllImport(Library)] public static extern void UnloadSound(Sound sound);
        [DllImport(Library)] public static extern void UnloadSoundAlias(Sound alias);
        [DllImport(Library)] public static extern void PlaySound(Sound sound);
        [DllImport(Library)] public static extern void StopSound(Sound sound);
        [DllImport(Library)] public static extern byte IsSoundPlaying(Sound sound);
        [DllImport(Library)] public static extern void SetSoundVolume(Sound sound, float volume);
        [DllImport(Library)] public static extern void SetSoundPitch(Sound sound, float pitch);
        [DllImport(Library)] public static extern void SetSoundPan(Sound sound, float pan);
        [DllImport(Library)] public static extern AudioStream LoadAudioStream(uint sampleRate, uint sampleSize, uint channels);
        [DllImport(Library)] public static extern byte IsAudioStreamValid(AudioStream stream);
        [DllImport(Library)] public static extern void UnloadAudioStream(AudioStream stream);
        [DllImport(Library)] public static extern void UpdateAudioStream(AudioStream stream, void* data, int frames);
        [DllImport(Library)] public static extern byte IsAudioStreamProcessed(AudioStream stream);
        [DllImport(Library)] public static extern void PlayAudioStream(AudioStream stream);
        [DllImport(Library)] public static extern byte IsAudioStreamPlaying(AudioStream stream);
        [DllImport(Library)] public static extern void StopAudioStream(AudioStream stream);
        [DllImport(Library)] public static extern void SetAudioStreamBufferSizeDefault(int size);
        [DllImport(Library)] public static extern void SetAudioStreamCallback(AudioStream stream, delegate* unmanaged[Cdecl]<void*, uint, void> callback);
    }
}
