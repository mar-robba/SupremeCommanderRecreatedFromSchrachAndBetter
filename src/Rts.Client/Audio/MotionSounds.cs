using System.Numerics;
using Rts.Sim.Data;

namespace Rts.Client.Audio;

/// <summary>(I9) Motion loop of a unit: aircraft engine (doppler-like pitch), experimental footsteps (a thump retriggered
/// per stride), hover hum, ship wake. <see cref="None"/> = silent.</summary>
public enum LoopKind { None, Aircraft, Footsteps, Hover, Wake }

/// <summary>
/// (I9) Motion sounds, the pure parts: the loop kind of a blueprint, the doppler-like pitch, the step rate, the loop
/// buffers (synthesized on the audio worker thread at startup: seamless loops, one set per <see cref="SoundStyle"/>,
/// the classic style uses the industrial set) and their rules. Selection: <see cref="LoopSelector"/>; playback:
/// <see cref="LoopMixer"/> inside the ambience stream; driven by <c>GameAudio.Motion.cs</c>.
/// </summary>
public static class MotionSounds
{
    public const int Kinds = 5; // LoopKind values incl. None
    /// <summary>Scaled "speed of sound" of the doppler-like pitch (world units / s) and its clamp.</summary>
    public const float SoundSpeed = 90f, MinPitch = 0.8f, MaxPitch = 1.25f;
    /// <summary>Seconds of one loop buffer and of the crossfade that makes it seamless.</summary>
    public const float LoopSeconds = 2f, CrossfadeSeconds = 0.25f;
    /// <summary>Step rate clamp (steps / s): a step buffer is shorter than the shortest step interval.</summary>
    public const float MaxStepRate = 1.8f;
    /// <summary>Loudness window (integrated LUFS-like of the buffer × its <see cref="Gain"/>) every loop buffer must pass.</summary>
    public static readonly (float min, float max) Window = (-34f, -12f);

    public static LoopKind KindOf(UnitBlueprint bp)
    {
        if (bp.IsStructure) return LoopKind.None;
        return bp.Movement.Layer switch
        {
            MotionLayer.Air => LoopKind.Aircraft,
            MotionLayer.Hover => LoopKind.Hover,
            MotionLayer.Water or MotionLayer.Sub => LoopKind.Wake,
            MotionLayer.Land or MotionLayer.Amphibious when bp.Has(UnitCategory.Experimental) => LoopKind.Footsteps,
            _ => LoopKind.None,
        };
    }

    /// <summary>Mix gain of a loop kind (before distance, fades and the SFX volume).</summary>
    public static float Gain(LoopKind k) => k switch
    {
        LoopKind.Aircraft => 0.32f,
        LoopKind.Footsteps => 0.55f,
        LoopKind.Hover => 0.24f,
        LoopKind.Wake => 0.3f,
        _ => 0f,
    };

    /// <summary>Range factor of a kind for the distance attenuation (as <see cref="SoundInfo.Range"/>).</summary>
    public static float Range(LoopKind k) => k switch
    {
        LoopKind.Aircraft => 0.9f,
        LoopKind.Footsteps => 1.2f,
        _ => 0.6f,
    };

    /// <summary>Doppler-like pitch of a source at <paramref name="rel"/> (source - listener, ground plane) moving with
    /// <paramref name="vel"/> (units / s): c / (c - v_approach), clamped to [<see cref="MinPitch"/>, <see cref="MaxPitch"/>].</summary>
    public static float Doppler(Vector2 rel, Vector2 vel)
    {
        float d = rel.Length();
        if (d < 1e-3f) return 1f;
        float approach = -Vector2.Dot(vel, rel / d);
        approach = Math.Clamp(approach, -SoundSpeed * 0.9f, SoundSpeed * 0.9f);
        return Math.Clamp(SoundSpeed / (SoundSpeed - approach), MinPitch, MaxPitch);
    }

    /// <summary>Footsteps per second of a walker: two steps per stride, the stride 1.6 × the footprint (at least 3 units).</summary>
    public static float StepRate(float speed, float footprint)
    {
        if (speed < 0.2f) return 0f;
        float stride = MathF.Max(3f, 1.6f * footprint);
        return MathF.Min(MaxStepRate, 2f * speed / stride);
    }

    /// <summary>Index of the buffer of (style, kind) in <see cref="Generate"/>'s result.</summary>
    public static int BufferIndex(SoundStyle style, LoopKind kind) => (style == SoundStyle.Electronic ? Kinds : 0) + (int)kind;

    /// <summary>True for the buffers played once per step (the rest loop).</summary>
    public static bool IsOneShot(int buffer) => buffer % Kinds == (int)LoopKind.Footsteps;

    /// <summary>All loop buffers: [industrial kinds..., electronic kinds...] (None = an empty buffer).</summary>
    public static float[][] Generate()
    {
        var all = new float[2 * Kinds][];
        for (int s = 0; s < 2; s++)
            for (int k = 0; k < Kinds; k++)
                all[s * Kinds + k] = Generate(s == 1, (LoopKind)k);
        return all;
    }

    public static string Name(int buffer) => $"loop_{(buffer >= Kinds ? "electronic" : "industrial")}_{(LoopKind)(buffer % Kinds)}";

    public static float[] Generate(bool electronic, LoopKind kind)
    {
        var rng = new SynthRng((uint)(31 + (int)kind * 7 + (electronic ? 100 : 0)));
        switch (kind)
        {
            case LoopKind.Footsteps: return Step(electronic, ref rng);
            case LoopKind.None: return new float[1];
        }
        int n = (int)(LoopSeconds * Synth.SampleRate), x = (int)(CrossfadeSeconds * Synth.SampleRate);
        var tone = new float[n + x];
        var noise = new float[n + x];
        Svf a = default, b = default;
        float dt = 1f / Synth.SampleRate;
        // Tonal parts use whole cycles per loop (frequencies rounded to 1 / LoopSeconds) so they are periodic.
        static float P(float f) => MathF.Round(f * LoopSeconds) / LoopSeconds;
        switch (kind, electronic)
        {
            case (LoopKind.Aircraft, false): // UEF jet: turbine whine with a slow wobble + broadband roar
                a.Set(650, 0.7f); b.Set(260, 0.6f);
                for (int i = 0; i < n + x; i++)
                {
                    float t = i * dt;
                    float w = P(1250) * t + 6f / (2 * MathF.PI * P(3)) * MathF.Sin(2 * MathF.PI * P(3) * t);
                    tone[i] = 0.12f * MathF.Sin(2 * MathF.PI * w) + 0.05f * MathF.Sin(4 * MathF.PI * w);
                    float r = rng.Bipolar();
                    noise[i] = 0.55f * a.Bp(r) + 0.5f * b.Lp(r);
                }
                break;
            case (LoopKind.Aircraft, true): // Cybran: pulsing electric drone (14 Hz tremolo) + high hiss
                a.Set(2600, 2f);
                for (int i = 0; i < n + x; i++)
                {
                    float t = i * dt, ph = P(95) * t, s = 0;
                    for (int h = 1; h <= 8; h++) s += MathF.Sin(2 * MathF.PI * h * ph) / h;
                    tone[i] = 0.16f * s * (0.55f + 0.45f * MathF.Sin(2 * MathF.PI * P(14) * t)) + 0.03f * MathF.Sin(2 * MathF.PI * P(2800) * t);
                    noise[i] = 0.35f * a.Bp(rng.Bipolar());
                }
                break;
            case (LoopKind.Hover, false): // fan hum: 70 / 140 Hz + rumble chopped at 22 Hz
                a.Set(380, 0.6f);
                for (int i = 0; i < n + x; i++)
                {
                    float t = i * dt;
                    tone[i] = 0.3f * MathF.Sin(2 * MathF.PI * P(70) * t) + 0.12f * MathF.Sin(2 * MathF.PI * P(140) * t);
                    noise[i] = 0.6f * a.Lp(rng.Bipolar()) * (0.7f + 0.3f * MathF.Sin(2 * MathF.PI * P(22) * t));
                }
                break;
            case (LoopKind.Hover, true): // anti-grav buzz: 55 Hz + a square-ish 110 Hz + shimmer
                a.Set(3200, 3f);
                for (int i = 0; i < n + x; i++)
                {
                    float t = i * dt;
                    float sq = MathF.Tanh(3f * MathF.Sin(2 * MathF.PI * P(110) * t));
                    tone[i] = 0.3f * MathF.Sin(2 * MathF.PI * P(55) * t) + 0.08f * sq;
                    noise[i] = 0.18f * a.Bp(rng.Bipolar()) * (0.6f + 0.4f * MathF.Sin(2 * MathF.PI * P(3) * t));
                }
                break;
            default: // wake (both styles): washing low noise + spray hiss, swelling at 0.5 and 1.5 Hz
                a.Set(800, 0.5f); b.Set(2100, 0.6f);
                for (int i = 0; i < n + x; i++)
                {
                    float t = i * dt, r = rng.Bipolar();
                    float swell = 0.65f + 0.2f * MathF.Sin(2 * MathF.PI * 0.5f * t) + 0.15f * MathF.Sin(2 * MathF.PI * 1.5f * t + 1f);
                    noise[i] = (0.7f * a.Lp(r) + 0.25f * b.Bp(r)) * swell;
                }
                break;
        }
        var outp = new float[n];
        for (int i = 0; i < n; i++)
        {
            float nz = noise[i];
            if (i < x) // equal-power crossfade of the (uncorrelated) noise tail into its head
            {
                float u = i / (float)x;
                nz = noise[i] * MathF.Sin(u * MathF.PI * 0.5f) + noise[n + i] * MathF.Cos(u * MathF.PI * 0.5f);
            }
            outp[i] = tone[i] + nz;
        }
        float mean = 0; // the mean, not a DC filter: a filter's start-up would break the seam
        foreach (float f in outp) mean += f;
        mean /= n;
        for (int i = 0; i < n; i++) outp[i] -= mean;
        Synth.Normalize(outp, 0.88f);
        return outp;
    }

    private static float[] Step(bool electronic, ref SynthRng r)
    {
        var b = Synth.Alloc(0.5f);
        Synth.Thump(b, 0, 72, 30, 0.06f, 0.004f, 0.16f, 1.2f);
        Synth.Rumble(b, ref r, 0, 0.003f, 0.12f, 0.5f, 500);
        if (electronic)
        {
            Synth.Ping(b, 0.01f, 430, 0.05f, 0.18f); // metal claw
            Synth.Sweep(b, 0.02f, 0.18f, 900, 1500, 0.08f, t => Synth.AD(t, 0.01f, 0.07f), 0.06f, wave: 1); // servo
        }
        else Synth.Noise(b, ref r, 0, 0.002f, 0.05f, 0.25f, 1200, 200, 0.06f); // gravel crunch
        return SoundBank.Finish(b);
    }

    // ------------------------------------------------------------------ rules

    /// <summary>Largest jump of the loop seam (last sample → first) relative to the largest step inside the buffer.</summary>
    public static float SeamRatio(ReadOnlySpan<float> b)
    {
        if (b.Length < 2) return 0f;
        float max = 1e-9f;
        for (int i = 1; i < b.Length; i++) max = MathF.Max(max, MathF.Abs(b[i] - b[i - 1]));
        return MathF.Abs(b[0] - b[^1]) / max;
    }

    /// <summary>The rules of one loop buffer ("" = passes): finite, peak ≤ -1 dBFS, |DC| &lt; 0.01, loudness × gain in
    /// <see cref="Window"/>; loops: a seam no steeper than the steepest step inside; footsteps: the one-shot rules.</summary>
    public static string Failures(int buffer, float[] pcm)
    {
        var kind = (LoopKind)(buffer % Kinds);
        if (kind == LoopKind.None) return "";
        var s = AudioMetrics.Measure(pcm);
        if (IsOneShot(buffer)) return SoundChecks.Failures(s, SoundClass.Fx, Gain(kind));
        var f = new List<string>();
        if (!s.Finite) f.Add("nan");
        if (s.PeakDb > SoundChecks.MaxPeakDb) f.Add($"peak {s.PeakDb:F1}");
        if (MathF.Abs(s.Dc) >= SoundChecks.MaxDc) f.Add($"dc {s.Dc:F3}");
        float lufs = s.Loudness + AudioMetrics.Db(Gain(kind));
        if (lufs < Window.min || lufs > Window.max) f.Add($"lufs {lufs:F1}");
        float seam = SeamRatio(pcm);
        if (seam > 1f) f.Add($"seam {seam:F2}");
        return string.Join(' ', f);
    }
}
