using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Platform.Media;
using SDL;
using static SDL.SDL3;

namespace Rts.Platform;

/// <summary>
/// (VK8) <see cref="ISoundOut"/> on SDL3: one stream to the default device, filled by an <see cref="OutputMixer"/>. SDL converts it to what the
/// device wants and moves it to another device when the default one changes or is unplugged. The environment variable <c>SDL_AUDIO_DRIVER</c>
/// (pulseaudio, dummy, disk, ...) is stronger than SDL's choice, <c>SDL_AUDIO_DEVICE_SAMPLE_FRAMES</c> than <see cref="BlockFrames"/>.
/// </summary>
public sealed unsafe class SdlSoundOut : ISoundOut
{
    /// <summary>10 ms of a device at 44,100, as raylib asks for (the device's own frames: 9.2 ms at 48,000); SDL's own choice is 1,024.</summary>
    public const int BlockFrames = 441;

    private readonly float[] _block = GC.AllocateArray<float>(2 * 4096, pinned: true);
    private OutputMixer? _mixer;
    private SDL_AudioStream* _stream;
    private GCHandle _self; // what SDL gives back to the callback

    public bool IsOpen => _stream != null;
    public string? Error { get; private set; }

    public void Open()
    {
        if (IsOpen) return;
        Error = null;
        SDL_SetHint(SDL_HINT_AUDIO_DEVICE_SAMPLE_FRAMES, BlockFrames.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (!SdlLibrary.Start(SDL_InitFlags.SDL_INIT_AUDIO))
        {
            Error = SDL_GetError();
            return;
        }
        OutputMixer.WarmUp();
        _mixer = new OutputMixer();
        _self = GCHandle.Alloc(this);
        var ours = new SDL_AudioSpec { format = SDL_AUDIO_F32, channels = 2, freq = OutputMixer.Rate };
        _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &ours, &Fill, GCHandle.ToIntPtr(_self));
        if (_stream != null && SDL_ResumeAudioStreamDevice(_stream)) return;
        Error = SDL_GetError(); // before the end of SDL, which forgets it
        End();
    }

    public void Close()
    {
        if (IsOpen) End();
    }

    private void End()
    {
        if (_stream != null) SDL_DestroyAudioStream(_stream); // closes the device too; the callback has returned
        _stream = null;
        _mixer = null;
        _self.Free();
        SdlLibrary.End(SDL_InitFlags.SDL_INIT_AUDIO);
    }

    public void SetMasterVolume(float volume) => _mixer?.SetMasterVolume(volume);
    public ISound? Load(ReadOnlySpan<short> samples, int sampleRate, int channels) => _mixer?.Load(samples, sampleRate, channels);
    public ISoundStream? OpenStream(int sampleRate, SoundFill fill) => _mixer?.OpenStream(sampleRate, fill);
    public ISoundStream? OpenStream(int sampleRate, int blockFrames) => _mixer?.OpenStream(sampleRate, blockFrames);

    /// <summary>On the device's thread: <paramref name="more"/> bytes are missing for its next block. Nothing may throw across the border.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Fill(nint self, SDL_AudioStream* stream, int more, int all)
    {
        try
        {
            var me = (SdlSoundOut)GCHandle.FromIntPtr(self).Target!;
            if (me._mixer is not { } mixer) return;
            const int Frame = 2 * sizeof(float);
            for (int frames = (more + Frame - 1) / Frame; frames > 0;)
            {
                int n = Math.Min(frames, me._block.Length / 2);
                var block = me._block.AsSpan(0, 2 * n);
                mixer.Render(block);
                fixed (float* p = block) SDL_PutAudioStreamData(stream, (nint)p, n * Frame);
                frames -= n;
            }
        }
        catch { /* SDL plays silence for what is missing */ }
    }
}
