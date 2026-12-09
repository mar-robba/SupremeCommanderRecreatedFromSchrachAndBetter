using System.Numerics;
using Rts.Sim.Map;

namespace Rts.Client.Rendering;

/// <summary>
/// (V9) The pure maths of the water and the sky (no raylib; <c>WaterSkyTests</c>): the distance-to-shore field baked
/// once per map (exact Euclidean distance transform), the wake decay, the wake texture size, the screen-space
/// reflection march (sample spacing, screen-edge fade) and the cloud texture coordinates shared by the sky dome and
/// the cloud shadows. The shaders of <see cref="Shaders"/> (<c>Shaders.Water.cs</c>, <c>Shaders.Sky.cs</c>) carry GLSL
/// twins of the same formulas.
/// </summary>
public static class WaterSkyMath
{
    // ------------------------------------------------------------------ shore distance field

    /// <summary>Distances to the shore are stored up to this many world units (texel 255 = this far or more).</summary>
    public const float ShoreRange = 32f;

    /// <summary>Vertex stride of the shore field for a map of <paramref name="mapW"/> × <paramref name="mapH"/> cells:
    /// one texel per height vertex up to 1024-cell maps, then every 2nd / 4th vertex (at most 1025 texels a side).</summary>
    public static int ShoreStride(int mapW, int mapH)
    {
        int s = 1;
        while (Math.Max(mapW, mapH) / s > 1024) s *= 2;
        return s;
    }

    /// <summary>
    /// Distance in world units from every sampled height vertex to the nearest dry vertex (height ≥
    /// <paramref name="waterLevel"/>), 0 on land, clamped to <paramref name="maxDist"/>. <paramref name="heights"/> = the
    /// (w+1)·(h+1) vertex heights of <see cref="Terrain.Heights"/>; the field samples every <paramref name="stride"/>-th
    /// vertex, so it is (w/stride + 1) × (h/stride + 1) texels with <paramref name="stride"/> world units between them.
    /// A map without dry vertices gets <paramref name="maxDist"/> everywhere. Exact Euclidean distance transform
    /// (Felzenszwalb and Huttenlocher 2012: two 1D passes of lower parabola envelopes).
    /// </summary>
    public static float[] ShoreDistance(float[] heights, int w, int h, float waterLevel, int stride = 1, float maxDist = ShoreRange)
    {
        int fw = w / stride + 1, fh = h / stride + 1;
        var f = new float[fw * fh];
        const float Inf = 1e20f;
        bool anyLand = false;
        for (int z = 0; z < fh; z++)
        for (int x = 0; x < fw; x++)
        {
            float y = heights[Math.Min(z * stride, h) * (w + 1) + Math.Min(x * stride, w)];
            bool land = y >= waterLevel;
            anyLand |= land;
            f[z * fw + x] = land ? 0f : Inf;
        }
        if (!anyLand) { Array.Fill(f, maxDist); return f; }
        int n = Math.Max(fw, fh);
        var line = new double[n];
        var outLine = new double[n];
        var v = new int[n];
        var zb = new double[n + 1];
        for (int x = 0; x < fw; x++) // columns
        {
            for (int z = 0; z < fh; z++) line[z] = f[z * fw + x];
            Edt1D(line, fh, outLine, v, zb);
            for (int z = 0; z < fh; z++) f[z * fw + x] = (float)Math.Min(outLine[z], Inf);
        }
        for (int z = 0; z < fh; z++) // rows
        {
            for (int x = 0; x < fw; x++) line[x] = f[z * fw + x];
            Edt1D(line, fw, outLine, v, zb);
            for (int x = 0; x < fw; x++) f[z * fw + x] = MathF.Min((float)Math.Sqrt(outLine[x]) * stride, maxDist);
        }
        return f;
    }

    /// <summary>1D squared distance transform of the sampled function <paramref name="f"/> (0 = a site, huge = none):
    /// the lower envelope of the parabolas rooted at every sample.</summary>
    private static void Edt1D(double[] f, int n, double[] d, int[] v, double[] zb)
    {
        int k = 0;
        v[0] = 0; zb[0] = double.NegativeInfinity; zb[1] = double.PositiveInfinity;
        for (int q = 1; q < n; q++)
        {
            double s = ((f[q] + (double)q * q) - (f[v[k]] + (double)v[k] * v[k])) / (2.0 * q - 2.0 * v[k]);
            while (s <= zb[k])
            {
                k--;
                s = ((f[q] + (double)q * q) - (f[v[k]] + (double)v[k] * v[k])) / (2.0 * q - 2.0 * v[k]);
            }
            k++;
            v[k] = q; zb[k] = s; zb[k + 1] = double.PositiveInfinity;
        }
        k = 0;
        for (int q = 0; q < n; q++)
        {
            while (zb[k + 1] < q) k++;
            double dq = q - v[k];
            d[q] = dq * dq + f[v[k]];
        }
    }

    /// <summary>The shore field as R8 texels: distance / <see cref="ShoreRange"/> × 255.</summary>
    public static byte[] ShoreBytes(float[] dist)
    {
        var b = new byte[dist.Length];
        for (int i = 0; i < dist.Length; i++) b[i] = (byte)Math.Clamp((int)MathF.Round(dist[i] / ShoreRange * 255f), 0, 255);
        return b;
    }

    // ------------------------------------------------------------------ wakes

    /// <summary>Seconds of game time after which a wake has faded to <see cref="WakeFloor"/> of its strength.</summary>
    public const float WakeLife = 20f;
    /// <summary>Fraction left after <see cref="WakeLife"/> (2 %: no longer visible as foam).</summary>
    public const float WakeFloor = 0.02f;

    /// <summary>Factor a wake keeps over <paramref name="dt"/> seconds of game time (exponential: frame-rate
    /// independent, Decay(a) · Decay(b) = Decay(a + b); 1 while paused).</summary>
    public static float WakeDecay(float dt) => dt <= 0 ? 1f : MathF.Exp(MathF.Log(WakeFloor) * dt / WakeLife);

    /// <summary>The water / cloud clock (seconds) of a drawn frame: the game time between the previous snapshot
    /// (<paramref name="tick"/> − 1) and the current one at the render interpolation <paramref name="alpha"/>. It
    /// depends on the tick only, never on the frame rate, so a held tick draws the same clouds and waves in every
    /// run (the shot-list thumbnails).</summary>
    public static float GameClock(int tick, float alpha) =>
        MathF.Max(0f, tick - 1 + Math.Clamp(alpha, 0f, 1f)) * Rts.Sim.World.SimWorld.Dt;

    /// <summary>Wake texture size: 2 texels per world unit, at most 1024 on the long side (same texel size on both
    /// axes), at least 64.</summary>
    public static (int W, int H) WakeSize(int mapW, int mapH)
    {
        float k = MathF.Min(2f, 1024f / Math.Max(mapW, mapH));
        return (Math.Max(64, (int)MathF.Round(mapW * k)), Math.Max(64, (int)MathF.Round(mapH * k)));
    }

    // ------------------------------------------------------------------ screen-space reflection

    /// <summary>Samples of the reflection ray march (half resolution).</summary>
    public const int SsrSteps = 16;

    /// <summary>Fraction of the march length at sample <paramref name="i"/> (0-based) with per-pixel jitter in [0, 1):
    /// quadratic spacing, denser near the water where reflections of hulls and shores sit.</summary>
    public static float SsrSampleT(int i, float jitter)
    {
        float s = (i + jitter) / SsrSteps;
        return s * s;
    }

    /// <summary>March length in world units for a water point <paramref name="viewDistance"/> from the camera.</summary>
    public static float SsrMaxDistance(float viewDistance) => Math.Clamp(viewDistance * 0.6f, 24f, 240f);

    /// <summary>Screen-edge fade of a reflection hit at <paramref name="uv"/> (0..1): 1 inside, 0 at and beyond the
    /// border, smooth over <paramref name="edge"/> of the screen.</summary>
    public static float SsrEdgeFade(Vector2 uv, float edge = 0.08f)
    {
        float d = MathF.Min(MathF.Min(uv.X, 1f - uv.X), MathF.Min(uv.Y, 1f - uv.Y));
        float t = Math.Clamp(d / edge, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>Camera distances over which the reflections fade out (strategic zoom: ship reflections are sub-pixel
    /// there; the surface keeps the sky-cube fallback and the pass is skipped).</summary>
    public const float SsrLodStart = 300f, SsrLodEnd = 450f;

    /// <summary>Weight of the screen-space reflections at camera distance <paramref name="cameraDistance"/>: 1 up to
    /// <see cref="SsrLodStart"/>, smooth to 0 at <see cref="SsrLodEnd"/> (0 = the pass is not run).</summary>
    public static float SsrLodFade(float cameraDistance)
    {
        float t = Math.Clamp((cameraDistance - SsrLodStart) / (SsrLodEnd - SsrLodStart), 0f, 1f);
        return 1f - t * t * (3f - 2f * t);
    }

    /// <summary>Camera distances over which the caustic web fades out (beyond, its cells are sub-pixel shimmer and the
    /// terrain shader skips it).</summary>
    public const float CausticsLodStart = 140f, CausticsLodEnd = 260f;

    /// <summary>Weight of the caustics at camera distance <paramref name="cameraDistance"/> (1 near, 0 far).</summary>
    public static float CausticsLodFade(float cameraDistance)
    {
        float t = Math.Clamp((cameraDistance - CausticsLodStart) / (CausticsLodEnd - CausticsLodStart), 0f, 1f);
        return 1f - t * t * (3f - 2f * t);
    }

    /// <summary>Confidence of a hit at march fraction <paramref name="t"/> (0..1): far hits fade out (the march
    /// was about to miss) so the sky fallback takes over smoothly.</summary>
    public static float SsrDistanceFade(float t) => 1f - Math.Clamp((t - 0.6f) / 0.4f, 0f, 1f);

    // ------------------------------------------------------------------ clouds

    /// <summary>World units per cloud-noise unit of layer 0 / 1 (the shadows on the ground use the same scale).</summary>
    public static readonly float[] CloudScale = [180f, 70f];
    /// <summary>Drift speed factor of layer 0 / 1 (× the biome's wind speed): the upper, finer layer is faster.</summary>
    public static readonly float[] CloudSpeed = [1f, 1.6f];
    /// <summary>Wind direction of the cloud drift (normalized, world XZ).</summary>
    public static readonly Vector2 Wind = Vector2.Normalize(new Vector2(0.8f, 0.35f));

    /// <summary>Noise coordinates of world point <paramref name="xz"/> on cloud layer <paramref name="layer"/> at
    /// game time <paramref name="time"/> (seconds) for wind speed <paramref name="speed"/> (world units / s).</summary>
    public static Vector2 CloudUv(Vector2 xz, float time, int layer, float speed) =>
        (xz - Wind * (speed * CloudSpeed[layer] * time)) / CloudScale[layer];

    /// <summary>Ground point under a cloud point at <paramref name="cloudXz"/>, seen along the sun
    /// (<paramref name="sunDir"/> towards the sun) from height <paramref name="cloudHeight"/> above that ground.</summary>
    public static Vector2 ShadowXz(Vector2 cloudXz, Vector3 sunDir, float cloudHeight)
    {
        float k = cloudHeight / MathF.Max(sunDir.Y, 0.2f);
        return cloudXz - new Vector2(sunDir.X, sunDir.Z) * k;
    }

    /// <summary>Sky dome: where view direction <paramref name="dir"/> (from the camera, normalized) meets the cloud
    /// plane <paramref name="cloudHeight"/> above the camera, relative to the camera (world XZ); the horizon is
    /// pushed back by the + 0.08 (no singularity at dir.y = 0). Null below the horizon.</summary>
    public static Vector2? DomeXz(Vector3 dir, float cloudHeight)
    {
        if (dir.Y <= 0) return null;
        return new Vector2(dir.X, dir.Z) * (cloudHeight / (dir.Y + 0.08f));
    }

    // ------------------------------------------------------------------ baked noise lattice

    /// <summary>Side of the noise lattice texture (texels = lattice cells; the noise repeats every this many
    /// noise units).</summary>
    public const int NoiseSize = 256;

    /// <summary>The noise lattice of the <c>watersky</c> chunk's <c>tnoise</c>: <paramref name="size"/>² RGBA8 texels,
    /// four independent random values per lattice point (an integer hash of x, y, channel and
    /// <paramref name="seed"/>: the same bytes on every machine). Sampled with repeat + bilinear at
    /// (floor(p) + smoothstep(fract(p)) + 0.5) / size, one fetch gives four value noises at p, the same function the
    /// ALU <c>vnoise</c> computes from four hashes (cheaper per pixel: <see cref="NoiseAt"/> is the CPU twin).</summary>
    public static byte[] NoiseLattice(int size = NoiseSize, uint seed = 0x9E3779B9u)
    {
        var b = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        for (int c = 0; c < 4; c++)
        {
            uint h = (uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ (uint)c * 0xCB1AB31Fu ^ seed;
            h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
            b[(y * size + x) * 4 + c] = (byte)(h >> 24);
        }
        return b;
    }

    /// <summary>CPU twin of the shader's <c>tnoise(p)[channel]</c> on <paramref name="lattice"/> (0..1): value noise
    /// with smoothstep weights between the four lattice points round <paramref name="p"/>, wrapping at
    /// <paramref name="size"/>.</summary>
    public static float NoiseAt(byte[] lattice, int size, Vector2 p, int channel)
    {
        float fx = MathF.Floor(p.X), fy = MathF.Floor(p.Y);
        float ux = p.X - fx, uy = p.Y - fy;
        ux = ux * ux * (3 - 2 * ux); uy = uy * uy * (3 - 2 * uy);
        int x0 = (int)fx % size, y0 = (int)fy % size;
        if (x0 < 0) x0 += size;
        if (y0 < 0) y0 += size;
        int x1 = (x0 + 1) % size, y1 = (y0 + 1) % size;
        float V(int x, int y) => lattice[(y * size + x) * 4 + channel] / 255f;
        float a = V(x0, y0) + (V(x1, y0) - V(x0, y0)) * ux;
        float b = V(x0, y1) + (V(x1, y1) - V(x0, y1)) * ux;
        return a + (b - a) * uy;
    }
}

/// <summary>(V9) Sky of one <see cref="Biome"/>: cloud cover (0 clear .. 1 overcast), cloud colour, wind speed (world
/// units / s of the lower layer), how much a cloud darkens the sun on the ground, and the sun disc (angular size as
/// cos of its radius, brightness). Read by the sky dome and the cloud-shadow term of the terrain shaders.</summary>
public sealed record SkyLook(float CloudCover, Vector3 CloudColor, float Wind, float ShadowStrength, float SunDiscCos,
    float SunDiscGain, Vector3 HorizonTint)
{
    private static Vector3 V(float r, float g, float b) => new(r, g, b);

    public static readonly SkyLook Temperate = new(0.45f, V(1.0f, 1.0f, 1.0f), 4f, 0.42f, 0.99965f, 5f, V(1f, 1f, 1f));
    /// <summary>Few thin high clouds, a big hot sun, dusty horizon.</summary>
    public static readonly SkyLook Desert = new(0.18f, V(1.0f, 0.96f, 0.9f), 6f, 0.3f, 0.99945f, 6f, V(1.05f, 0.97f, 0.86f));
    /// <summary>Grey, heavy cloud cover, a pale small sun.</summary>
    public static readonly SkyLook Tundra = new(0.62f, V(0.86f, 0.88f, 0.92f), 5f, 0.34f, 0.99975f, 3f, V(0.95f, 0.98f, 1.05f));
    /// <summary>Dark ash clouds lit red from below, a dim red sun.</summary>
    public static readonly SkyLook Lava = new(0.6f, V(0.30f, 0.21f, 0.19f), 3f, 0.38f, 0.99965f, 2f, V(1.2f, 0.75f, 0.55f));
    /// <summary>Puffy white cumulus, a bright high sun.</summary>
    public static readonly SkyLook Tropical = new(0.5f, V(1.0f, 1.0f, 1.0f), 5f, 0.45f, 0.9996f, 5.5f, V(0.98f, 1.02f, 1.04f));

    public static SkyLook For(Biome b) => b switch
    {
        Biome.Desert => Desert,
        Biome.Tundra => Tundra,
        Biome.Lava => Lava,
        Biome.Tropical => Tropical,
        _ => Temperate,
    };
}
