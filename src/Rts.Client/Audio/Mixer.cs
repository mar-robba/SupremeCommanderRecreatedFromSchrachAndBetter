namespace Rts.Client.Audio;

/// <summary>(I10) A continuous source rendered every block (music, ambience, motion loops, construction hums).
/// Called on the audio thread: no allocation, no locks.</summary>
public interface IMixSource
{
    /// <summary>Adds <paramref name="frames"/> interleaved stereo frames into the buses it feeds
    /// (<paramref name="buses"/>[(int)<see cref="MixBus"/>], cleared before the first source).</summary>
    void Render(float[][] buses, int frames);
}

/// <summary>
/// (I10) The real-time mixer (pure C#, no raylib): one-shot voices (mono buffers registered once) with gain, pan,
/// pitch, a low-pass by distance and zoom (two one-pole stages) and a send to one reverb; continuous sources per bus; buses
/// SFX / UI / music / ambience / voice with volume and ducking ramps; a look-ahead limiter on the master.
/// <para>Threads: the main thread calls <see cref="AddSample"/>, <see cref="Play"/>, <see cref="Stop"/> and writes the
/// plain targets (bus volumes, ducks); <see cref="Render"/> runs on the audio device thread (raylib stream callback) or in
/// tests. Commands cross through a single-producer / single-consumer ring (no locks); the render never allocates.
/// Rendering goes in blocks of <see cref="BlockFrames"/>; ramps and stats are per block.</para>
/// <para>Voices: <see cref="MaxVoices"/> slots; a full mixer steals the oldest voice of the lowest <see cref="MixPriority"/>
/// not above the new sound's (a group at its limit steals its own oldest first); a stolen or stopped voice fades out over
/// a few ms in one of <see cref="ReleaseSlots"/> extra slots, so stealing never clicks.</para>
/// </summary>
public sealed partial class Mixer
{
    public const int MaxVoices = 48, ReleaseSlots = 8, BlockFrames = 256, CommandCapacity = 1024, MaxSamples = 2048, MaxGroups = 256;
    public const float NearCutoff = 18000f, FarCutoff = 1500f;
    public const int Buses = 5;
    /// <summary>Internal lane after the buses: SFX of <see cref="MixPriority.Strategic"/> and above (the nuke duck spares it).</summary>
    private const int StrategicLane = 5, Lanes = 6;

    public readonly int SampleRate;

    // ------------------------------------------------------------------ samples (main thread registers, audio reads)

    private readonly float[]?[] _samples = new float[MaxSamples][];
    private readonly float[] _sampleRatio = new float[MaxSamples];
    private int _sampleCount;

    /// <summary>Registers a mono buffer recorded at <paramref name="sampleRate"/>; returns its index (-1 when full). Main thread.</summary>
    public int AddSample(float[] pcm, int sampleRate)
    {
        int i = _sampleCount;
        if (i >= MaxSamples || pcm.Length < 2) return -1;
        _samples[i] = pcm;
        _sampleRatio[i] = sampleRate / (float)SampleRate;
        Volatile.Write(ref _sampleCount, i + 1);
        return i;
    }

    public int SampleCount => Volatile.Read(ref _sampleCount);

    // ------------------------------------------------------------------ voices

    private struct Voice
    {
        public bool Active;
        public int Sample, Group, Tag;
        public uint Serial;
        public MixBus Bus;
        public int Lane;
        public MixPriority Prio;
        public double Pos;
        public float Step, Gain, Gl, Gr, LpA, Z, Z2, Send, Fade, FadeStep;
    }

    private readonly Voice[] _voices = new Voice[MaxVoices + ReleaseSlots];
    private readonly int[] _groupCount = new int[MaxGroups];
    private uint _serial;

    // ------------------------------------------------------------------ commands (SPSC ring)

    private enum CmdKind : byte { Play, Stop, StopAll, Nuke }

    private struct Command
    {
        public CmdKind Kind;
        public MixBus Bus;
        public MixPriority Prio;
        public int Sample, Group, Limit, Tag;
        public float Gain, Pan, Pitch, Far;
    }

    private readonly Command[] _ring = new Command[CommandCapacity];
    private int _head, _tail; // _head: written by the producer (main), _tail: by the consumer (audio)

    private bool Enqueue(in Command c)
    {
        int head = _head, next = (head + 1) % CommandCapacity;
        if (next == Volatile.Read(ref _tail)) { DroppedCommands++; return false; }
        _ring[head] = c;
        Volatile.Write(ref _head, next);
        return true;
    }

    /// <summary>Starts a one-shot (main thread). <paramref name="pitch"/> 1 = the recorded speed; <paramref name="far"/> 0..1
    /// sets the low-pass cutoff and reverb send (<see cref="MixClasses"/>); <paramref name="group"/> + <paramref name="limit"/>
    /// = at most that many voices of the group (0 = no limit); <paramref name="tag"/> ≠ 0 lets <see cref="Stop"/> end it.
    /// False when the command ring is full.</summary>
    public bool Play(int sample, MixBus bus, MixPriority prio, float gain, float pan = 0, float pitch = 1, float far = 0,
        int group = -1, int limit = 0, int tag = 0)
    {
        if ((uint)sample >= (uint)SampleCount || !(gain > 0.0005f)) return false;
        return Enqueue(new Command
        {
            Kind = CmdKind.Play, Sample = sample, Bus = bus, Prio = prio, Gain = MathF.Min(gain, 4f), Pan = Math.Clamp(pan, -1f, 1f),
            Pitch = Math.Clamp(pitch, 0.25f, 4f), Far = Math.Clamp(far, 0f, 1f), Group = group, Limit = limit, Tag = tag,
        });
    }

    /// <summary>Fades out every voice started with <paramref name="tag"/> (main thread).</summary>
    public void Stop(int tag) => Enqueue(new Command { Kind = CmdKind.Stop, Tag = tag });

    /// <summary>Fades out every one-shot voice (main thread), e.g. when a game is left.</summary>
    public void StopAll() => Enqueue(new Command { Kind = CmdKind.StopAll });

    // ------------------------------------------------------------------ buses (main writes targets, audio smooths)

    /// <summary>User volume per bus (index = <see cref="MixBus"/>), 0..1.</summary>
    public readonly float[] BusVolume = [1f, 1f, 1f, 1f, 1f];
    /// <summary>Continuous sources (null = none): music, ambience, motion loops and construction hums. Main thread sets.</summary>
    public readonly IMixSource?[] Sources = new IMixSource?[4];
    private readonly float[] _busGain = [1f, 1f, 1f, 1f, 1f, 1f];
    private readonly float[][] _bus = new float[Lanes][];
    private readonly float[] _send = new float[BlockFrames];
    private readonly float[] _out = new float[2 * BlockFrames];
    private int _outPos = BlockFrames;

    // ------------------------------------------------------------------ stats (audio writes, main reads)

    /// <summary>Lowest limiter gain since <see cref="ResetStats"/> (1 = never limited).</summary>
    public float LimiterMinGain { get; private set; } = 1f;
    /// <summary>Highest output sample magnitude since <see cref="ResetStats"/>.</summary>
    public float PeakOut { get; private set; }
    /// <summary>Voices busy after the last block (release slots excluded).</summary>
    public int ActiveVoices { get; private set; }
    public int StolenVoices { get; private set; }
    public int RejectedVoices { get; private set; }
    public int DroppedCommands { get; private set; }
    public long Blocks { get; private set; }
    /// <summary>Frames handed to the device since the start (the device pulls ~<see cref="SampleRate"/> per second
    /// when nothing underruns).</summary>
    public long FramesRendered { get; private set; }
    /// <summary>Longest <see cref="Render"/> call since <see cref="ResetStats"/>, in Stopwatch ticks, and its frames.</summary>
    public long MaxRenderTicks { get; private set; }
    public int MaxRenderFrames { get; private set; }

    public void ResetStats()
    {
        LimiterMinGain = 1f;
        PeakOut = 0;
        MaxRenderTicks = 0;
        MaxRenderFrames = 0;
    }

    public Mixer(int sampleRate = Synth.SampleRate)
    {
        SampleRate = sampleRate;
        for (int b = 0; b < Lanes; b++) _bus[b] = new float[2 * BlockFrames];
        InitReverb();
        InitLimiter();
        InitDucks();
    }

    // ------------------------------------------------------------------ render (audio thread)

    /// <summary>Writes <paramref name="frames"/> interleaved stereo frames (any count; blocks are carried over).</summary>
    public void Render(Span<float> stereo, int frames)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        int done = 0;
        while (done < frames)
        {
            if (_outPos >= BlockFrames) { RenderBlock(); _outPos = 0; }
            int n = Math.Min(frames - done, BlockFrames - _outPos);
            _out.AsSpan(2 * _outPos, 2 * n).CopyTo(stereo.Slice(2 * done, 2 * n));
            _outPos += n;
            done += n;
        }
        FramesRendered += frames;
        long dt = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        if (dt > MaxRenderTicks) { MaxRenderTicks = dt; MaxRenderFrames = frames; }
    }

    private void RenderBlock()
    {
        Drain();
        const int n = BlockFrames;
        for (int b = 0; b < Lanes; b++) Array.Clear(_bus[b]);
        for (int k = 0; k < Sources.Length; k++) Sources[k]?.Render(_bus, n);
        Array.Clear(_send);
        int active = 0;
        for (int i = 0; i < _voices.Length; i++)
        {
            if (!_voices[i].Active) continue;
            RenderVoice(ref _voices[i]);
            if (_voices[i].Active && i < MaxVoices) active++;
        }
        ActiveVoices = active;

        // Reverb return joins the SFX bus (sends come from one-shots, which are SFX, UI or voice: only SFX sends).
        AddReverb(_send, _bus[(int)MixBus.Sfx], n);

        UpdateDucks(n);
        Span<float> g0 = stackalloc float[Lanes], g1 = stackalloc float[Lanes];
        for (int b = 0; b < Lanes; b++)
        {
            g0[b] = _busGain[b];
            g1[b] = Math.Clamp(BusVolume[b == StrategicLane ? (int)MixBus.Sfx : b], 0f, 1f) * DuckGain(b);
            _busGain[b] = g1[b];
        }
        float inv = 1f / n;
        for (int s = 0; s < n; s++)
        {
            float u = (s + 1) * inv, l = 0, r = 0;
            for (int b = 0; b < Lanes; b++)
            {
                float g = g0[b] + (g1[b] - g0[b]) * u;
                l += _bus[b][2 * s] * g;
                r += _bus[b][2 * s + 1] * g;
            }
            if (!float.IsFinite(l) || !float.IsFinite(r)) { l = r = 0; }
            Limit(ref l, ref r);
            _out[2 * s] = l;
            _out[2 * s + 1] = r;
        }
        Blocks++;
    }

    private void RenderVoice(ref Voice v)
    {
        var src = _samples[v.Sample];
        if (src == null) { Finish(ref v); return; }
        var bus = _bus[v.Lane];
        bool send = v.Bus == MixBus.Sfx && v.Send > 0;
        int len = src.Length;
        double pos = v.Pos;
        float step = v.Step, a = v.LpA, z = v.Z, z2 = v.Z2, gl = v.Gain * v.Gl, gr = v.Gain * v.Gr, fade = v.Fade, fs = v.FadeStep, sg = v.Gain * v.Send;
        for (int s = 0; s < BlockFrames; s++)
        {
            if (pos >= len - 1) { Finish(ref v); return; }
            int j = (int)pos;
            float fr = (float)(pos - j);
            float x = src[j] + (src[j + 1] - src[j]) * fr;
            pos += step;
            z += a * (x - z);
            z2 += a * (z - z2); // two one-pole stages: 12 dB / octave, no resonance
            if (fs != 0)
            {
                fade += fs;
                if (fade <= 0) { Finish(ref v); return; }
                if (fade > 1) { fade = 1; fs = 0; }
            }
            float y = z2 * fade;
            bus[2 * s] += y * gl;
            bus[2 * s + 1] += y * gr;
            if (send) _send[s] += y * sg;
        }
        v.Pos = pos;
        v.Z = z;
        v.Z2 = z2;
        v.Fade = fade;
        v.FadeStep = fs;
    }

    private void Finish(ref Voice v)
    {
        if (!v.Active) return;
        v.Active = false;
        if ((uint)v.Group < MaxGroups && _groupCount[v.Group] > 0) _groupCount[v.Group]--;
    }

    /// <summary>Main-slot voices of a priority class playing and not fading out (tests, the perf log).</summary>
    public int CountActive(MixPriority prio)
    {
        int n = 0;
        for (int i = 0; i < MaxVoices; i++) if (_voices[i].Active && _voices[i].Prio == prio && _voices[i].FadeStep >= 0) n++;
        return n;
    }

    /// <summary>Voices of a group playing (main thread may read: a count, approximate between blocks).</summary>
    public int Playing(int group) => (uint)group < MaxGroups ? _groupCount[group] : 0;

    // ------------------------------------------------------------------ commands (audio thread)

    private void Drain()
    {
        int head = Volatile.Read(ref _head);
        while (_tail != head)
        {
            ref var c = ref _ring[_tail];
            switch (c.Kind)
            {
                case CmdKind.Play: Start(in c); break;
                case CmdKind.Stop:
                    for (int i = 0; i < _voices.Length; i++)
                        if (_voices[i].Active && _voices[i].Tag == c.Tag) Release(ref _voices[i], 0.01f);
                    break;
                case CmdKind.Nuke: _nukeLeft = NukeHold; break;
                case CmdKind.StopAll:
                    for (int i = 0; i < _voices.Length; i++)
                        if (_voices[i].Active) Release(ref _voices[i], 0.02f);
                    break;
            }
            Volatile.Write(ref _tail, (_tail + 1) % CommandCapacity);
        }
    }

    private void Release(ref Voice v, float seconds)
    {
        float step = -1f / MathF.Max(1f, seconds * SampleRate);
        if (v.FadeStep == 0 || v.FadeStep > step) v.FadeStep = step;
    }

    private void Start(in Command c)
    {
        int slot = -1;
        bool limited = c.Limit > 0 && (uint)c.Group < MaxGroups && _groupCount[c.Group] >= c.Limit;
        if (limited) slot = Victim(c.Prio, c.Group);
        else
        {
            for (int i = 0; i < MaxVoices && slot < 0; i++) if (!_voices[i].Active) slot = i;
            if (slot < 0) slot = Victim(c.Prio, -1);
        }
        if (slot < 0) { RejectedVoices++; return; }
        if (_voices[slot].Active)
        {
            // Move the victim to a release slot and fade it there (3 ms), so the steal does not click.
            int rel = -1;
            float lowest = float.MaxValue;
            for (int i = MaxVoices; i < _voices.Length; i++)
            {
                if (!_voices[i].Active) { rel = i; break; }
                if (_voices[i].Fade < lowest) { lowest = _voices[i].Fade; rel = i; }
            }
            if (_voices[rel].Active) Finish(ref _voices[rel]);
            _voices[rel] = _voices[slot];
            Release(ref _voices[rel], 0.003f);
            _voices[slot].Active = false; // the group count moves with the released copy
            StolenVoices++;
        }
        // Balance: the centre whole on both sides. That is not raylib's pan law, but the stream that carries all this comes out at
        // OutputMixer.Centre: a sound in the centre is as loud as on the old path, one at the side 3.25 dB quieter.
        float gl = c.Pan <= 0 ? 1f : 1f - c.Pan, gr = c.Pan >= 0 ? 1f : 1f + c.Pan;
        float far = c.Far, fc = MixClasses.Cutoff(far);
        float lpa = far < 0.02f ? 1f : 1f - MathF.Exp(-2f * MathF.PI * MathF.Min(fc, 0.45f * SampleRate) / SampleRate);
        var src = _samples[c.Sample]!;
        _voices[slot] = new Voice
        {
            Active = true, Sample = c.Sample, Group = c.Group, Tag = c.Tag, Serial = ++_serial, Bus = c.Bus, Prio = c.Prio,
            Lane = c.Bus == MixBus.Sfx && c.Prio >= MixPriority.Strategic ? StrategicLane : (int)c.Bus,
            Pos = 0, Step = c.Pitch * _sampleRatio[c.Sample], Gain = c.Gain, Gl = gl, Gr = gr, LpA = lpa,
            Z = lpa >= 1f ? 0f : src[0], Z2 = lpa >= 1f ? 0f : src[0], Send = c.Bus == MixBus.Sfx ? MixClasses.Send(far) : 0f, Fade = 1f, FadeStep = 0,
        };
        if ((uint)c.Group < MaxGroups) _groupCount[c.Group]++;
    }

    /// <summary>The main slot a new sound of <paramref name="prio"/> may take: the oldest voice of <paramref name="group"/>
    /// (≥ 0: the group is at its limit), else the oldest of the lowest class not above <paramref name="prio"/>; -1 = none.</summary>
    private int Victim(MixPriority prio, int group)
    {
        int best = -1;
        for (int i = 0; i < MaxVoices; i++)
        {
            ref var v = ref _voices[i];
            if (!v.Active) continue;
            if (group >= 0)
            {
                if (v.Group != group) continue;
                if (best < 0 || v.Serial < _voices[best].Serial) best = i;
                continue;
            }
            if (v.Prio > prio) continue;
            if (best < 0 || v.Prio < _voices[best].Prio || (v.Prio == _voices[best].Prio && v.Serial < _voices[best].Serial)) best = i;
        }
        return best;
    }
}
