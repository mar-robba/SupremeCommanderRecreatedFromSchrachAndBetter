namespace Rts.Client.Audio;

/// <summary>(I9) One unit that could play a motion loop this frame: <see cref="Key"/> = unit slot and generation,
/// <see cref="Buffer"/> = <see cref="MotionSounds.BufferIndex"/>, <see cref="Dist"/> = ground distance to the camera
/// focus (the ranking), <see cref="Gain"/> / <see cref="Pan"/> / <see cref="Pitch"/> its mix, <see cref="Rate"/> steps / s
/// (footsteps only).</summary>
public struct LoopCandidate
{
    public int Key, Buffer;
    public float Dist, Gain, Pan, Pitch, Rate;
}

/// <summary>
/// (I9) The motion loop voices (pure): every frame the <see cref="MaxVoices"/> candidates nearest the camera own a voice;
/// a voice fades in over <see cref="FadeIn"/> s and, once its unit is no longer among the nearest (or gone), out over
/// <see cref="FadeOut"/> s before another unit may take it, so a voice never jumps from one sound to another.
/// Ties of distance break by key (stable, no order dependence on the snapshot).
/// </summary>
public sealed class LoopSelector
{
    public const int MaxVoices = 8;
    public const float FadeIn = 0.3f, FadeOut = 0.5f;

    public struct Voice
    {
        public int Key, Buffer;
        public float Fade, Gain, Pan, Pitch, Rate;
        public bool Wanted;
        public readonly bool Busy => Key >= 0;
        /// <summary>Gain after the fade (smoothstep of <see cref="Fade"/>).</summary>
        public readonly float Level => Busy ? Gain * Fade * Fade * (3 - 2 * Fade) : 0f;
    }

    public readonly Voice[] Voices = new Voice[MaxVoices];
    private readonly List<LoopCandidate> _sorted = new();

    public LoopSelector()
    {
        for (int i = 0; i < MaxVoices; i++) Voices[i].Key = -1;
    }

    /// <summary>Voices that are busy (fading in, playing or fading out).</summary>
    public int BusyCount
    {
        get { int n = 0; foreach (var v in Voices) if (v.Busy) n++; return n; }
    }

    public void Update(List<LoopCandidate> candidates, float dt)
    {
        _sorted.Clear();
        _sorted.AddRange(candidates);
        _sorted.Sort(static (a, b) => a.Dist != b.Dist ? a.Dist.CompareTo(b.Dist) : a.Key.CompareTo(b.Key));
        for (int i = 0; i < MaxVoices; i++) Voices[i].Wanted = false;
        int n = Math.Min(MaxVoices, _sorted.Count);
        for (int c = 0; c < n; c++)
        {
            var cand = _sorted[c];
            int slot = -1;
            for (int i = 0; i < MaxVoices && slot < 0; i++)
                if (Voices[i].Key == cand.Key && Voices[i].Buffer == cand.Buffer) slot = i;
            for (int i = 0; i < MaxVoices && slot < 0; i++)
                if (!Voices[i].Busy) { slot = i; Voices[i].Fade = 0; }
            if (slot < 0) continue; // every voice busy (some fading out): this unit waits
            ref var v = ref Voices[slot];
            v.Key = cand.Key;
            v.Buffer = cand.Buffer;
            v.Gain = cand.Gain;
            v.Pan = cand.Pan;
            v.Pitch = cand.Pitch;
            v.Rate = cand.Rate;
            v.Wanted = true;
        }
        for (int i = 0; i < MaxVoices; i++)
        {
            ref var v = ref Voices[i];
            if (!v.Busy) continue;
            v.Fade = Math.Clamp(v.Fade + (v.Wanted ? dt / FadeIn : -dt / FadeOut), 0f, 1f);
            if (!v.Wanted && v.Fade <= 0f) { v.Key = -1; v.Gain = 0; }
        }
    }
}

/// <summary>
/// (I9) Plays the motion loop voices inside the ambience stream (<see cref="AmbientSynth.Loops"/>; main thread, the stream
/// pump): per voice a buffer read at a variable rate (linear interpolation; loops wrap, footsteps restart at the step
/// rate), gain / pan / pitch ramped across each block so nothing clicks; a voice switches buffer only once it is silent.
/// </summary>
public sealed class LoopMixer
{
    private readonly float[][] _buffers;
    private readonly float[] _mix = new float[2 * 4096];

    private struct V
    {
        public int Buf, Next;
        public double Pos;
        public float G, Pan, Pitch, TG, TPan, TPitch, Rate, Step;
    }

    private readonly V[] _v = new V[LoopSelector.MaxVoices];

    public LoopMixer(float[][] buffers)
    {
        _buffers = buffers;
        for (int i = 0; i < _v.Length; i++) { _v[i].Buf = _v[i].Next = -1; _v[i].Pitch = _v[i].TPitch = 1f; }
    }

    /// <summary>Targets of one voice (buffer -1 = silent).</summary>
    public void Set(int voice, int buffer, float gain, float pan, float pitch, float rate)
    {
        ref var v = ref _v[voice];
        v.Next = buffer;
        v.TG = buffer < 0 ? 0f : gain;
        v.TPan = pan;
        v.TPitch = Math.Clamp(pitch, 0.5f, 2f);
        v.Rate = rate;
    }

    /// <summary>Fades every voice out.</summary>
    public void Silence()
    {
        for (int i = 0; i < _v.Length; i++) Set(i, -1, 0, 0, 1, 0);
    }

    /// <summary>Renders <paramref name="frames"/> stereo frames of all voices; the result is valid until the next call.</summary>
    public float[] Render(int frames)
    {
        var mix = _mix.Length >= 2 * frames ? _mix : new float[2 * frames];
        Array.Clear(mix, 0, 2 * frames);
        float blockSec = frames / (float)Synth.SampleRate;
        float k = 1f - MathF.Exp(-blockSec / 0.08f);
        for (int i = 0; i < _v.Length; i++)
        {
            ref var v = ref _v[i];
            float tg = v.Next != v.Buf ? 0f : v.TG;
            if (v.Buf < 0 || (v.G < 1e-4f && tg < 1e-4f))
            {
                v.G = 0;
                if (v.Next != v.Buf) { v.Buf = v.Next; v.Pos = v.Buf >= 0 ? (i * 0.37 % 1.0) * _buffers[v.Buf].Length : 0; v.Step = 0.9f; v.Pan = v.TPan; v.Pitch = v.TPitch; }
                if (v.Buf < 0 || v.TG < 1e-4f) continue;
                tg = v.TG;
            }
            float g1 = v.G + (tg - v.G) * k, p1 = v.Pan + (v.TPan - v.Pan) * k, f1 = v.Pitch + (v.TPitch - v.Pitch) * k;
            MixVoice(ref v, mix, frames, g1, p1, f1);
            v.G = g1; v.Pan = p1; v.Pitch = f1;
        }
        return mix;
    }

    private void MixVoice(ref V v, float[] mix, int frames, float g1, float p1, float f1)
    {
        var buf = _buffers[v.Buf];
        int len = buf.Length;
        if (len < 2) return;
        bool oneShot = MotionSounds.IsOneShot(v.Buf);
        PanGains(v.Pan, out float l0, out float r0);
        PanGains(p1, out float l1, out float r1);
        float inv = 1f / frames, stepInc = v.Rate / Synth.SampleRate;
        double pos = v.Pos;
        for (int s = 0; s < frames; s++)
        {
            float u = s * inv;
            float g = v.G + (g1 - v.G) * u, rate = v.Pitch + (f1 - v.Pitch) * u;
            float x = 0;
            if (oneShot)
            {
                v.Step += stepInc;
                if (v.Step >= 1f) { v.Step -= 1f; pos = 0; }
                if (pos < len - 1) { int j = (int)pos; float fr = (float)(pos - j); x = buf[j] + (buf[j + 1] - buf[j]) * fr; pos += rate; }
            }
            else
            {
                int j = (int)pos;
                float fr = (float)(pos - j);
                int j1 = j + 1 < len ? j + 1 : 0;
                x = buf[j] + (buf[j1] - buf[j]) * fr;
                pos += rate;
                if (pos >= len) pos -= len;
            }
            x *= g;
            mix[2 * s] += x * (l0 + (l1 - l0) * u);
            mix[2 * s + 1] += x * (r0 + (r1 - r0) * u);
        }
        v.Pos = pos;
    }

    private static void PanGains(float pan, out float gl, out float gr)
    {
        float a = (Math.Clamp(pan, -1f, 1f) + 1f) * MathF.PI * 0.25f;
        gl = MathF.Cos(a);
        gr = MathF.Sin(a);
    }
}
