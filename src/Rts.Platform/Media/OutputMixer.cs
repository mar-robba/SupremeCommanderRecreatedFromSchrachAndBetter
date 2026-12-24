namespace Rts.Platform.Media;

/// <summary>
/// (VK8) Everything the loudspeakers get, made in plain C#: the voices, the streams and the master volume of an <see cref="ISoundOut"/>,
/// 44,100 a second, left and right in turn. <see cref="Render"/> runs on the device's thread, everything else on the caller's; no lock
/// between them: a change is one field, and the callback takes it at its next block. The callback allocates nothing and never throws.
/// <para>Loudness is raylib's: a sound or stream in the centre comes out at 11/16 (-3.25 dB), one at the side whole on that side.</para>
/// </summary>
public sealed class OutputMixer
{
    public const int Rate = 44100;
    /// <summary>What the centre lets through on each side: <see cref="Side"/> of one half.</summary>
    public const float Centre = 0.6875f;

    /// <summary>raylib's balance: 0 (nothing on this side) to 1 (all of it), a parabola close to a sine.</summary>
    private static float Side(float share) => 0.5f * share * (3f - share * share);

    /// <summary>What adds itself to a block. <see cref="Dispose"/> takes it away: it is last heard in the block being made.</summary>
    private abstract class Part(OutputMixer mixer) : IDisposable
    {
        protected readonly OutputMixer Mixer = mixer;
        public abstract void AddTo(Span<float> stereo);
        public virtual void Dispose() => Mixer._parts = Mixer._parts.Where(p => p != this).ToArray();
    }

    private volatile Part[] _parts = []; // never changed in place: the callback may be walking through it
    private volatile Filled? _filled;
    private readonly object _filling = new(); // held by the callback while it asks for a block; nobody else keeps it
    private float _master = 1f, _masterNow = -1f; // -1: no block yet

    private T Add<T>(T part) where T : Part
    {
        _parts = [.. _parts, part];
        return part;
    }

    public void SetMasterVolume(float volume) => Volatile.Write(ref _master, Math.Clamp(volume, 0f, 1f));

    /// <summary>See <see cref="ISoundOut.Load"/>. Null: no samples, or neither mono nor stereo.</summary>
    public ISound? Load(ReadOnlySpan<short> samples, int sampleRate, int channels) =>
        samples.Length < channels || sampleRate <= 0 || channels is not (1 or 2) ? null : Add(new Voice(this, samples.ToArray(), sampleRate, channels));

    /// <summary>See <see cref="ISoundOut.OpenStream(int, SoundFill)"/>. Null: one is open, or another rate than <see cref="Rate"/>.</summary>
    public ISoundStream? OpenStream(int sampleRate, SoundFill fill) => _filled != null || sampleRate != Rate ? null : _filled = new Filled(this, fill);

    /// <summary>See <see cref="ISoundOut.OpenStream(int, int)"/>. Null: another rate than <see cref="Rate"/>.</summary>
    public ISoundStream? OpenStream(int sampleRate, int blockFrames) => blockFrames <= 0 || sampleRate != Rate ? null : Add(new Fed(this, blockFrames));

    /// <summary>The next block. Beyond -1 and 1 it is cut there, it never wraps.</summary>
    public void Render(Span<float> stereo)
    {
        lock (_filling)
        {
            if (_filled is { IsPlaying: true } filled) filled.Render(stereo);
            else stereo.Clear();
        }
        foreach (var part in _parts) part.AddTo(stereo);

        float master = Volatile.Read(ref _master), now = _masterNow < 0 ? master : _masterNow;
        float step = 2f * (master - now) / Math.Max(2, stereo.Length); // over the whole block: mute does not click
        for (int i = 0; i + 1 < stereo.Length; i += 2)
        {
            now += step;
            stereo[i] = Math.Clamp(stereo[i] * now, -1f, 1f);
            stereo[i + 1] = Math.Clamp(stereo[i + 1] * now, -1f, 1f);
        }
        _masterNow = master;
    }

    /// <summary>Compiles the callback's code before a device asks for the first block: the compiler takes longer than a block lasts.</summary>
    public static void WarmUp()
    {
        var mixer = new OutputMixer();
        var block = new float[2 * 64];
        using var filled = mixer.OpenStream(Rate, samples => samples.Clear())!;
        using var fed = mixer.OpenStream(Rate, 16)!;
        using var mono = mixer.Load(new short[64], Rate / 2, 1)!;
        using var stereo = mixer.Load(new short[64], Rate, 2)!;
        filled.Play();
        fed.Play();
        for (int i = 0; i < 40; i++) // over the count at which .NET compiles a method again, better
        {
            fed.Write(block.AsSpan(0, 32));
            mono.Play();
            stereo.Play();
            mixer.Render(block);
        }
    }

    // ------------------------------------------------------------------ a voice

    private sealed class Voice(OutputMixer mixer, short[] samples, int rate, int channels) : Part(mixer), ISound
    {
        private readonly int _frames = samples.Length / channels;
        private float _volume = 1f, _pan, _pitch = 1f;
        private int _plays;   // the caller's: how many times it was started
        private int _wanted;  // which of them should be heard, 0 = none; the callback puts 0 at the end of the samples
        private int _heard;   // the callback's: which of them it is playing, and where
        private double _at;

        public bool IsPlaying => Volatile.Read(ref _wanted) != 0;
        public void Play()
        {
            _plays = _plays == int.MaxValue ? 1 : _plays + 1;
            Volatile.Write(ref _wanted, _plays);
        }
        public void Stop() => Volatile.Write(ref _wanted, 0);
        public void SetVolume(float volume) => Volatile.Write(ref _volume, Math.Clamp(volume, 0f, 1f));
        public void SetPan(float pan) => Volatile.Write(ref _pan, Math.Clamp(pan, -1f, 1f));
        public void SetPitch(float pitch) { if (pitch > 0) Volatile.Write(ref _pitch, pitch); }
        public ISound Twin() => Mixer.Add(new Voice(Mixer, samples, rate, channels));
        public override void Dispose()
        {
            Stop();
            base.Dispose();
        }

        public override void AddTo(Span<float> stereo)
        {
            int wanted = Volatile.Read(ref _wanted);
            if (wanted != _heard) (_heard, _at) = (wanted, 0);
            if (wanted == 0) return;
            float right = (1f + Volatile.Read(ref _pan)) / 2f, volume = Volatile.Read(ref _volume) / 32768f;
            float levelL = volume * Side(1f - right), levelR = volume * Side(right);
            double at = _at, step = (double)rate / Rate * Volatile.Read(ref _pitch);
            for (int i = 0; i + 1 < stereo.Length && at < _frames; i += 2, at += step)
            {
                int k = (int)at;
                float t = (float)(at - k), l = Between(k, t, 0), r = channels == 1 ? l : Between(k, t, 1);
                stereo[i] += l * levelL;
                stereo[i + 1] += r * levelR;
            }
            _at = at;
            if (at >= _frames) Interlocked.CompareExchange(ref _wanted, 0, wanted); // unless it was started again meanwhile
        }

        /// <summary>The curve through the four samples around (Catmull-Rom): at a sample, that sample exactly; it dulls and hisses less than a straight line.</summary>
        private float Between(int k, float t, int channel)
        {
            float a = At(k - 1, channel), b = At(k, channel), c = At(k + 1, channel), d = At(k + 2, channel);
            return b + 0.5f * t * (c - a + t * (2f * a - 5f * b + 4f * c - d + t * (3f * (b - c) + d - a)));
        }

        private float At(int frame, int channel) => (uint)frame < (uint)_frames ? samples[frame * channels + channel] : 0f;
    }

    // ------------------------------------------------------------------ the streams

    /// <summary>The caller's function makes each block, on the device's thread.</summary>
    private sealed class Filled(OutputMixer mixer, SoundFill fill) : ISoundStream
    {
        private volatile bool _playing;
        public bool IsPlaying => _playing;
        public void Play() => _playing = true;
        public bool WantsBlock => false;
        public void Write(ReadOnlySpan<float> samples) { }

        public void Render(Span<float> stereo)
        {
            try { fill(stereo); }
            catch { stereo.Clear(); }
            for (int i = 0; i < stereo.Length; i++) stereo[i] *= Centre;
        }

        /// <summary>When it returns, the function has been called for the last time.</summary>
        public void Dispose()
        {
            _playing = false;
            if (mixer._filled == this) mixer._filled = null;
            lock (mixer._filling) { }
        }
    }

    /// <summary>Two blocks: the caller writes one while the other plays. Nothing written = silence, and it goes on with the next.</summary>
    private sealed class Fed(OutputMixer mixer, int blockFrames) : Part(mixer), ISoundStream
    {
        private readonly float[][] _blocks = [new float[2 * blockFrames], new float[2 * blockFrames]];
        private volatile bool _playing;
        private int _written, _played, _at; // blocks written, blocks played (each written by one thread), place in the one that plays

        public bool IsPlaying => _playing;
        public void Play() => _playing = true;
        public bool WantsBlock => Volatile.Read(ref _written) - Volatile.Read(ref _played) < 2;

        public void Write(ReadOnlySpan<float> samples)
        {
            if (!WantsBlock) return;
            var block = _blocks[_written & 1].AsSpan();
            samples = samples[..Math.Min(samples.Length, block.Length)];
            samples.CopyTo(block);
            block[samples.Length..].Clear();
            Volatile.Write(ref _written, _written + 1);
        }

        public override void AddTo(Span<float> stereo)
        {
            if (!_playing) return;
            for (int i = 0; i < stereo.Length && Volatile.Read(ref _written) != _played;)
            {
                var block = _blocks[_played & 1];
                int n = Math.Min(block.Length - _at, stereo.Length - i);
                for (int k = 0; k < n; k++) stereo[i + k] += block[_at + k] * Centre;
                i += n;
                if ((_at += n) < block.Length) continue;
                _at = 0;
                Volatile.Write(ref _played, _played + 1);
            }
        }

        public override void Dispose()
        {
            _playing = false;
            base.Dispose();
        }
    }
}
