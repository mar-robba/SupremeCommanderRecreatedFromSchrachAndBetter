namespace Rts.Platform.Media;

/// <summary>Asks the game for the next samples of a stream: left and right in turn, -1 to 1, all of <paramref name="samples"/>.
/// Called on the thread of the audio device: it must not allocate nor wait. If it throws, that block is silence.</summary>
public delegate void SoundFill(Span<float> samples);

/// <summary>
/// (VK1) The door to the loudspeakers: SDL3 with <c>--gfx vk</c> (VK8), raylib with <c>--gfx gl</c> until OpenGL goes. A machine without an audio device is no error: <see cref="IsOpen"/> stays
/// false and the caller does not play. One thread uses it (the main one); only a <see cref="SoundFill"/> runs on the device's.
/// </summary>
public interface ISoundOut
{
    bool IsOpen { get; }
    /// <summary>Opens the default device; look at <see cref="IsOpen"/> for the result.</summary>
    void Open();
    /// <summary>Why the last <see cref="Open"/> found no device, in the library's words; null = it did, or the library does not say.</summary>
    string? Error => null;
    /// <summary>After every sound and stream has been disposed of.</summary>
    void Close();
    /// <summary>0 to 1, over everything that plays.</summary>
    void SetMasterVolume(float volume);

    /// <summary>Copies the samples (left and right in turn with two channels), converted to the device's rate; null = refused.</summary>
    ISound? Load(ReadOnlySpan<short> samples, int sampleRate, int channels);

    /// <summary>A stereo stream that calls <paramref name="fill"/> whenever the device needs samples, with the device's own block size; one at
    /// a time. It keeps <paramref name="fill"/> alive until it is disposed of. Null = refused.</summary>
    ISoundStream? OpenStream(int sampleRate, SoundFill fill);

    /// <summary>A stereo stream that the caller feeds with <see cref="ISoundStream.Write"/>, two blocks of
    /// <paramref name="blockFrames"/> long. Null = refused.</summary>
    ISoundStream? OpenStream(int sampleRate, int blockFrames);
}

/// <summary>One voice: samples that play once at each <see cref="Play"/>. To hear them twice at the same time ask for a <see cref="Twin"/>.</summary>
public interface ISound : IDisposable
{
    bool IsPlaying { get; }
    /// <summary>From the start, also when it is already playing.</summary>
    void Play();
    void Stop();
    /// <summary>0 to 1.</summary>
    void SetVolume(float volume);
    /// <summary>-1 left, 0 centre, 1 right.</summary>
    void SetPan(float pan);
    /// <summary>1 = as recorded, 2 = an octave higher and half as long.</summary>
    void SetPitch(float pitch);
    /// <summary>Another voice on the same samples, disposed of before this one; null = refused.</summary>
    ISound? Twin();
}

/// <summary>Samples made while they play. Disposing of it stops it.</summary>
public interface ISoundStream : IDisposable
{
    bool IsPlaying { get; }
    void Play();
    /// <summary>One of its two blocks has been played and waits for <see cref="Write"/>. Never true with a <see cref="SoundFill"/>.</summary>
    bool WantsBlock { get; }
    /// <summary>One block, left and right in turn.</summary>
    void Write(ReadOnlySpan<float> samples);
}
