using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>
/// (V6) The "Builder and beam effects" switch: build beams with a scanning hit point, Cybran nanite streams, reclaim
/// matter blobs, capture pulses and layered weapon beams (<c>EffectsRenderer.Build.cs</c> / <c>.Beam.cs</c>).
/// Off (Low): the effects draw exactly as before V6 (only <c>ProjectileVisual "beam"</c> shots get a beam).
/// </summary>
public static class BuildFx
{
    /// <summary>The graphics preset's value (<see cref="Menus.GraphicsSettings"/>) and the settings toggle; the CLI wins.</summary>
    public static bool Preset = true;
    public static bool? Cli;
    public static bool On => Cli ?? Preset;

    /// <summary>Preset rule: on from Medium (like the V7 lights; <c>--postfx off</c> = off).</summary>
    public static bool PresetOn(int quality, string? postFxSpec = null) =>
        Materials.TerrainStrataRules.PresetLevel(quality, postFxSpec) >= 1;
}

/// <summary>(V6) Pure maths of the builder and beam effects (tested without raylib): emitter choice, the scan point's
/// path over a hologram, the nanite budget, curl-noise motes, reclaim blob arcs, capture pulses and beam ribbons.</summary>
public static class BuildFxMath
{
    /// <summary>Nanite motes per frame for all builders together (Cybran streams + reclaim blobs).</summary>
    public const int ParticleBudget = 3000;
    public const int MaxPerBuilder = 48;
    /// <summary>Weapon beams kept at once; the oldest makes room.</summary>
    public const int MaxBeams = 64;
    /// <summary>Builders that add a light at their hit point per frame (V7 budget).</summary>
    public const int MaxBuilderLights = 48;
    /// <summary>Default life of an instant beam shot (s), as before V6.</summary>
    public const float ShotSeconds = 0.35f;

    /// <summary>Motes per builder so that <paramref name="builders"/> × the result stays within <paramref name="budget"/>.</summary>
    public static int MotesPerBuilder(int builders, int budget = ParticleBudget, int max = MaxPerBuilder) =>
        builders <= 0 ? max : Math.Min(max, budget / builders);

    /// <summary>Picks the <paramref name="n"/> candidates closest to <paramref name="target"/> into
    /// <paramref name="pick"/> (indices, closest first); returns how many were picked.</summary>
    public static int PickEmitters(ReadOnlySpan<Vector3> cand, Vector3 target, Span<int> pick, int n)
    {
        n = Math.Min(Math.Min(n, cand.Length), pick.Length);
        for (int k = 0; k < n; k++)
        {
            int best = -1;
            float bd = float.MaxValue;
            for (int i = 0; i < cand.Length; i++)
            {
                bool used = false;
                for (int j = 0; j < k; j++) used |= pick[j] == i;
                float d = Vector3.DistanceSquared(cand[i], target);
                if (!used && d < bd) { bd = d; best = i; }
            }
            pick[k] = best;
        }
        return n;
    }

    /// <summary>The build beam's hit point in the target's local frame (X across, Y up, Z along): a Lissajous sweep
    /// over the footprint (half extents <paramref name="halfX"/> / <paramref name="halfZ"/>) at the build front
    /// <paramref name="y"/>, with a small vertical shimmer; <paramref name="seed"/> de-phases builders.</summary>
    public static Vector3 ScanPoint(float halfX, float halfZ, float y, float t, float seed)
    {
        float x = halfX * MathF.Sin(t * 2.3f + seed * 6.1f);
        float z = halfZ * MathF.Sin(t * 1.7f + seed * 3.7f + 1.3f);
        return new Vector3(x, y + 0.04f * MathF.Sin(t * 9f + seed), z);
    }

    /// <summary>Height of the build front in model space: the hologram cut of <c>UnitRenderer</c>.</summary>
    public static float BuildFront(float minY, float maxY, float frac) =>
        minY + Math.Clamp(frac, 0f, 1f) * (maxY - minY);

    /// <summary>A nanite mote at fraction <paramref name="f"/> (0 = emitter, 1 = target) of a stream a → b: the line
    /// plus a curl-noise offset (the curl of ψ = sin(u)·cos(v), divergence free, so the motes swirl without
    /// bunching) in the plane across the stream, scaled by sin(πf) so both ends stay pinned; |offset| ≤ amp.</summary>
    public static Vector3 NanoMote(Vector3 a, Vector3 b, float f, float t, float seed, float amp)
    {
        var d = b - a;
        var p = a + d * f;
        float len = d.Length();
        if (len < 1e-4f) return p;
        var dir = d / len;
        var side = Vector3.Cross(dir, Vector3.UnitY);
        if (side.LengthSquared() < 1e-6f) side = Vector3.UnitX;
        side = Vector3.Normalize(side);
        var up = Vector3.Cross(side, dir);
        float u = f * 7f + seed * 5.3f + t * 1.9f, v = seed * 2.9f - t * 1.3f + f * 3f;
        // curl of ψ(u, v) = sin u · cos v: (∂ψ/∂v, -∂ψ/∂u) = (-sin u sin v, -cos u cos v), each in [-1, 1]
        float cx = -MathF.Sin(u) * MathF.Sin(v), cy = -MathF.Cos(u) * MathF.Cos(v);
        float s = amp * MathF.Sin(MathF.PI * Math.Clamp(f, 0f, 1f)) * 0.7071f;
        return p + side * (cx * s) + up * (cy * s);
    }

    /// <summary>A reclaimed-matter blob at fraction <paramref name="f"/> of its flight from the target
    /// <paramref name="from"/> to the engineer <paramref name="to"/>: an arc <paramref name="arc"/> high in the middle.</summary>
    public static Vector3 ReclaimBlob(Vector3 from, Vector3 to, float f, float arc)
    {
        f = Math.Clamp(f, 0f, 1f);
        float e = f * f * (3f - 2f * f); // slow start (torn off), then pulled in
        return Vector3.Lerp(from, to, e) + new Vector3(0, 4f * arc * f * (1f - f), 0);
    }

    /// <summary>Capture pulse at time <paramref name="t"/>: (ring radius 0..1 of the target's size, alpha); pulses
    /// come faster as the capture <paramref name="progress"/> grows.</summary>
    public static (float radius, float alpha) CapturePulse(float t, float progress)
    {
        float rate = 0.8f + 1.6f * Math.Clamp(progress, 0f, 1f);
        float ph = t * rate - MathF.Floor(t * rate);
        return (0.25f + 0.85f * ph, (1f - ph) * (1f - ph));
    }

    /// <summary>Life (s) of a weapon beam: an instant shot <see cref="ShotSeconds"/>, a pulse of a continuous Beam
    /// weapon (<paramref name="pulse"/> = its tick interval) a bit longer than the interval so pulses overlap.</summary>
    public static float BeamLife(float pulse) => pulse <= 0 ? ShotSeconds : MathF.Max(pulse * 1.6f + 0.06f, 0.12f);

    /// <summary>Beam strength 0..1 at <paramref name="age"/>: full, then a fade over the last 60 % of a shot or
    /// the last 30 % of a pulse (a refreshed continuous beam never fades).</summary>
    public static float BeamFade(float age, float life, bool pulse)
    {
        if (age >= life) return 0f;
        float hold = pulse ? 0.7f : 0.4f;
        float x = age / life;
        return x <= hold ? 1f : 1f - (x - hold) / (1f - hold);
    }

    /// <summary>Core and glow widths of a weapon beam from its damage per shot (log scale, 0.12..0.6 core).</summary>
    public static (float core, float glow) BeamWidths(float damage)
    {
        float core = Math.Clamp(0.12f + 0.09f * MathF.Log10(1f + MathF.Max(0f, damage)), 0.12f, 0.6f);
        return (core, core * 4.2f);
    }

    /// <summary>Segments of a beam ribbon: about one per 6 world units, 1..24, so a long beam's wobble bends smoothly.</summary>
    public static int RibbonSegments(float length) => Math.Clamp((int)MathF.Ceiling(length / 6f), 1, 24);

    /// <summary>Point k of n of a beam ribbon a → b with a sideways wobble (amplitude <paramref name="wobble"/>,
    /// zero at both ends) along <paramref name="side"/>.</summary>
    public static Vector3 RibbonPoint(Vector3 a, Vector3 b, int k, int n, Vector3 side, float wobble, float t)
    {
        float f = n <= 0 ? 0 : (float)k / n;
        float w = wobble * MathF.Sin(MathF.PI * f) * MathF.Sin(f * 11f + t * 17f);
        return Vector3.Lerp(a, b, f) + side * w;
    }
}
