namespace Rts.Client.Rendering.Materials;

/// <summary>
/// (V2) Periodic noise for the generated terrain strata textures (pure, no raylib, deterministic for a seed): value
/// noise, fBm, ridged fBm and Worley cells on a lattice that wraps at <c>period</c> cells, so a texture sampled over
/// u, v in [0, 1) with integer frequencies tiles without seams.
/// </summary>
public static class TerrainNoise
{
    public static uint Hash(int x, int y, uint seed)
    {
        uint h = (uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ (seed + 0x9E3779B9u) * 0xCB1AB31Fu;
        h ^= h >> 13; h *= 0x5BD1E995u; h ^= h >> 15; h *= 0x27D4EB2Du; h ^= h >> 16;
        return h;
    }

    /// <summary>Uniform value in [0, 1) for a lattice point.</summary>
    public static float H01(int x, int y, uint seed) => (Hash(x, y, seed) & 0xFFFFFF) / 16777216f;

    private static int Wrap(int i, int p) { int r = i % p; return r < 0 ? r + p : r; }
    private static float Smooth(float t) => t * t * (3f - 2f * t);

    /// <summary>Value noise in [0, 1] at (u, v) in tile units, <paramref name="freq"/> lattice cells per tile.</summary>
    public static float Value(float u, float v, int freq, uint seed)
    {
        float x = u * freq, y = v * freq;
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = Smooth(x - x0), fy = Smooth(y - y0);
        int xa = Wrap(x0, freq), xb = Wrap(x0 + 1, freq), ya = Wrap(y0, freq), yb = Wrap(y0 + 1, freq);
        float a = H01(xa, ya, seed), b = H01(xb, ya, seed), c = H01(xa, yb, seed), d = H01(xb, yb, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    /// <summary>fBm of <paramref name="octaves"/> value-noise octaves (frequency × 2, amplitude × 0.5), in [0, 1].</summary>
    public static float Fbm(float u, float v, int freq, int octaves, uint seed)
    {
        float s = 0, a = 0.5f, norm = 0;
        for (int i = 0; i < octaves; i++)
        {
            s += a * Value(u, v, freq, seed + (uint)i * 131u);
            norm += a; a *= 0.5f; freq *= 2;
        }
        return s / norm;
    }

    /// <summary>Ridged fBm in [0, 1]: sharp crests where the noise crosses its middle (rock).</summary>
    public static float Ridged(float u, float v, int freq, int octaves, uint seed)
    {
        float s = 0, a = 0.5f, norm = 0;
        for (int i = 0; i < octaves; i++)
        {
            float n = 1f - MathF.Abs(Value(u, v, freq, seed + (uint)i * 977u) * 2f - 1f);
            s += a * n * n;
            norm += a; a *= 0.5f; freq *= 2;
        }
        return s / norm;
    }

    /// <summary>Worley noise: distances (in cell units) to the nearest and second nearest feature point, plus a
    /// random value of the nearest cell (one point per cell, <paramref name="cells"/> cells per tile, periodic).</summary>
    public static (float F1, float F2, float Id) Worley(float u, float v, int cells, uint seed)
    {
        float x = u * cells, y = v * cells;
        int cx = (int)MathF.Floor(x), cy = (int)MathF.Floor(y);
        float f1 = 9f, f2 = 9f, id = 0;
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int gx = cx + dx, gy = cy + dy, wx = Wrap(gx, cells), wy = Wrap(gy, cells);
            float px = gx + H01(wx, wy, seed), py = gy + H01(wx, wy, seed + 7u);
            float d = MathF.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
            if (d < f1) { f2 = f1; f1 = d; id = H01(wx, wy, seed + 13u); }
            else if (d < f2) f2 = d;
        }
        return (f1, f2, id);
    }

    public static float SmoothStep(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
