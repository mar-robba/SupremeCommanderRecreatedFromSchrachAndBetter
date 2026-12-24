using System.Numerics;
using Rts.Sim.Map;

namespace Rts.Client.Rendering.Materials;

/// <summary>
/// (V2) Where each stratum lies and how two strata meet (pure, no raylib; the terrain's GPU side is
/// <c>TerrainRenderer.Strata.cs</c>). Seven masks are layered over the base stratum (palette layer 0) in
/// <see cref="Order"/>: grass2 by noise, dry by height, dirt by noise and concave ground, sand at the beach, wet at the
/// water line, rock by slope (rock1 on the steepest and convex ground). They are computed once per map at the height
/// vertices and stored in two map-wide RGBA8 textures (<see cref="Weights"/>, not in vertex attributes, so the terrain
/// geometry can change without touching the strata). Two strata meet by <see cref="HeightAlpha"/>: the higher texel
/// of the pair shows through first (sand between pebbles, grass over dirt), the GLSL twin is in Shaders.Strata.cs.
/// <see cref="Macro"/> = the map-wide breakup mask, <see cref="FarBake"/> = the whole-map colour of the far LOD.
/// </summary>
public static class TerrainStrataRules
{
    /// <summary>(V13) The cracked-ground look per biome (art direction): the desert's dried mud read as a tiled floor
    /// from the default camera (cells as large as a tank, strong per-cell contrast), so its cells are smaller and its
    /// cracks and per-cell brightness / tint softer; lava keeps the pre-V13 look (<see cref="CrackLook.Default"/>).</summary>
    public static CrackLook Crack(Biome b) => b == Biome.Desert ? new CrackLook(16, 0.06f, 0.16f, 0.26f, 0.04f, 0.2f) : CrackLook.Default;

    public const int MaskCount = 7;
    /// <summary>Array layer (palette order) of mask i: grass2, dry, dirt, sand, wet, rock2, rock1.</summary>
    public static readonly int[] Order = [1, 2, 3, 6, 7, 5, 4];
    /// <summary>Height strength and transition half-width of <see cref="HeightAlpha"/> (the shader uses the same;
    /// <c>GroundAt</c> in <c>ground.glsl</c> also takes from them which layers it does not read).</summary>
    public const float HeightStrength = 1.0f, BlendDepth = 0.22f;

    /// <summary>Strata level of a graphics preset (<c>PostFxMath.PresetNames</c>): Low 0 = off (the pre-V2 terrain shader
    /// and cost), Medium 1 = no triplanar cliffs and a shorter near range, High / Ultra 2 = full. A <c>--postfx</c> spec
    /// naming a preset (or <c>off</c> = Low) wins over the saved one.</summary>
    public static int PresetLevel(int quality, string? postFxSpec = null)
    {
        foreach (var raw in (postFxSpec ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw.Equals("off", StringComparison.OrdinalIgnoreCase)) quality = 0;
            int i = Array.FindIndex(PostFxMath.PresetNames, n => n.Equals(raw, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) quality = i;
        }
        return quality <= 0 ? 0 : quality == 1 ? 1 : 2;
    }

    private static float Ss(float e0, float e1, float x) => TerrainNoise.SmoothStep(e0, e1, x);

    /// <summary>The 7 masks (0..1, <see cref="Order"/>) of a ground point: height above the water <paramref name="h"/>,
    /// slope 1 − n.y, curvature (mean of the neighbours − own height: &gt; 0 = concave), noises n1 (large), n2
    /// (medium), n3 (small) in 0..1. The thresholds are the pre-V2 terrain shader's, so the map reads the same.</summary>
    public static void Masks(float h, float slope, float curv, float n1, float n2, float n3, Span<float> m)
    {
        m[0] = Ss(0.32f, 0.68f, n1);
        m[1] = Ss(9f, 20f, h + (n2 - 0.5f) * 10f) * 0.75f;
        m[2] = MathF.Min(1f, Ss(0.6f, 0.72f, n2) * 0.55f + Ss(0.12f, 0.5f, curv) * 0.6f * (1f - Ss(0.14f, 0.27f, slope)));
        m[3] = 1f - Ss(0.35f, 1.1f, h + (n2 - 0.5f) * 0.9f);
        m[4] = 1f - Ss(-0.3f, 0.3f, h);
        float rock = Ss(0.14f, 0.27f, slope + (n2 - 0.5f) * 0.12f);
        m[5] = rock;
        m[6] = rock * MathF.Max(Ss(0.3f, 0.7f, n3), MathF.Max(Ss(0.38f, 0.6f, slope), Ss(0.15f, 0.5f, -curv)) * 0.85f);
    }

    /// <summary>Coverage of a top stratum (height <paramref name="hTop"/>) over the base (height <paramref name="hBase"/>)
    /// at mask <paramref name="m"/>: 0 at m = 0, 1 at m = 1, monotone in m; around m = 0.5 the higher of the two wins.</summary>
    public static float HeightAlpha(float m, float hBase, float hTop)
    {
        float x = (2f * m - 1f) * (1f + HeightStrength) + (hTop - hBase) * HeightStrength;
        return Ss(-BlendDepth, BlendDepth, x);
    }

    /// <summary>The two weight textures of a (vw × vh) height grid, RGBA8 row-major: A = masks 0..3, B = masks 4..6 and
    /// the slope (1 − n.y, used by the triplanar cliffs). <paramref name="seed"/> varies the noise per biome.</summary>
    public static (byte[] A, byte[] B) Weights(float[] heights, int vw, int vh, float waterLevel, uint seed)
    {
        var a = new byte[vw * vh * 4];
        var b = new byte[vw * vh * 4];
        Parallel.For(0, vh, z =>
        {
            Span<float> m = stackalloc float[MaskCount];
            for (int x = 0; x < vw; x++)
            {
                MasksAt(heights, vw, vh, waterLevel, seed, x, z, m, out float slope);
                int i = (z * vw + x) * 4;
                for (int k = 0; k < 4; k++) a[i + k] = TerrainTextures.ToByte(m[k]);
                for (int k = 0; k < 3; k++) b[i + k] = TerrainTextures.ToByte(m[4 + k]);
                b[i + 3] = TerrainTextures.ToByte(slope);
            }
        });
        return (a, b);
    }

    private static float H(float[] h, int vw, int vh, int x, int z) => h[Math.Clamp(z, 0, vh - 1) * vw + Math.Clamp(x, 0, vw - 1)];

    /// <summary>The masks of height vertex (x, z) and its slope.</summary>
    public static void MasksAt(float[] hs, int vw, int vh, float waterLevel, uint seed, int x, int z, Span<float> m, out float slope)
    {
        float h0 = H(hs, vw, vh, x, z);
        float dx = (H(hs, vw, vh, x + 1, z) - H(hs, vw, vh, x - 1, z)) * 0.5f;
        float dz = (H(hs, vw, vh, x, z + 1) - H(hs, vw, vh, x, z - 1)) * 0.5f;
        slope = 1f - 1f / MathF.Sqrt(dx * dx + 1f + dz * dz);
        float curv = (H(hs, vw, vh, x + 2, z) + H(hs, vw, vh, x - 2, z) + H(hs, vw, vh, x, z + 2) + H(hs, vw, vh, x, z - 2)) * 0.25f - h0;
        float n1 = TerrainNoise.Fbm(x / 256f, z / 256f, 8, 4, seed);
        float n2 = TerrainNoise.Fbm(x / 64f, z / 64f, 12, 3, seed + 7u);
        float n3 = TerrainNoise.Fbm(x / 32f, z / 32f, 13, 2, seed + 13u);
        Masks(h0 - waterLevel, slope, curv, n1, n2, n3, m);
    }

    /// <summary>The map-wide breakup mask (<paramref name="size"/>² RGBA8 over a <paramref name="mapW"/> ×
    /// <paramref name="mapH"/> map): R = large brightness patches (~25 units), G = warm / cool tint (~10 units),
    /// B = small brightness grain (~2 units), A = 255.</summary>
    public static byte[] Macro(int size, float mapW, float mapH, uint seed)
    {
        var d = new byte[size * size * 4];
        Parallel.For(0, size, z =>
        {
            for (int x = 0; x < size; x++)
            {
                float wx = x * mapW / (size - 1), wz = z * mapH / (size - 1);
                int i = (z * size + x) * 4;
                d[i] = TerrainTextures.ToByte(TerrainNoise.Fbm(wx / 256f, wz / 256f, 10, 4, seed + 31u));
                d[i + 1] = TerrainTextures.ToByte(TerrainNoise.Fbm(wx / 128f, wz / 128f, 13, 3, seed + 37u));
                d[i + 2] = TerrainTextures.ToByte(TerrainNoise.Fbm(wx / 16f, wz / 16f, 8, 2, seed + 41u));
                d[i + 3] = 255;
            }
        });
        return d;
    }

    /// <summary>Brightness factor of the macro mask (R large patches, B grain): the same in the shader and the far bake.</summary>
    public static float MacroBright(float r, float b) => 0.86f + 0.22f * r + 0.10f * (b - 0.5f);

    /// <summary>Warm / cool tint of the macro mask's G channel: multiplies the colour (shader and far bake).</summary>
    public static Vector3 MacroTint(float g) => Vector3.One + new Vector3(0.05f, 0.02f, -0.05f) * ((g - 0.5f) * 2f);

    /// <summary>
    /// The far LOD colour of the whole map: <paramref name="texPerUnit"/> texels per world unit, RGBA8 (rgb = albedo,
    /// the vertex AO and lighting are applied by the shader as for the near strata). Each texel layers the strata of
    /// <paramref name="small"/> (per layer an n² RGBA tile = the strata textures box-filtered, rgb + height) with the
    /// same masks (bilinear between vertices) and <see cref="HeightAlpha"/> as the near shader, times the macro mask.
    /// </summary>
    public static byte[] FarBake(byte[] wA, byte[] wB, int vw, int vh, byte[] macro, int macroSize, float[][] small, int n,
        int texPerUnit, out int fw, out int fh)
    {
        int w = (vw - 1) * texPerUnit, hgt = (vh - 1) * texPerUnit;
        fw = w; fh = hgt;
        var outp = new byte[w * hgt * 4];
        float tile = TerrainTextures.TileWorld;
        Parallel.For(0, hgt, ty =>
        {
            Span<float> m = stackalloc float[MaskCount];
            for (int tx = 0; tx < w; tx++)
            {
                float wx = (tx + 0.5f) / texPerUnit, wz = (ty + 0.5f) / texPerUnit;
                Bilinear(wA, wB, vw, vh, wx, wz, m);
                int sx = (int)(Frac(wx / tile) * n) % n, sz = (int)(Frac(wz / tile) * n) % n;
                int si = (sz * n + sx) * 4;
                var l0 = small[0];
                var col = new Vector3(l0[si], l0[si + 1], l0[si + 2]);
                float hb = l0[si + 3];
                for (int k = 0; k < MaskCount; k++)
                {
                    if (m[k] < 0.01f) continue;
                    var l = small[Order[k]];
                    float al = HeightAlpha(m[k], hb, l[si + 3]);
                    col = Vector3.Lerp(col, new Vector3(l[si], l[si + 1], l[si + 2]), al);
                    hb += (l[si + 3] - hb) * al;
                }
                int mx = Math.Clamp((int)(wx / (vw - 1) * (macroSize - 1) + 0.5f), 0, macroSize - 1);
                int mz = Math.Clamp((int)(wz / (vh - 1) * (macroSize - 1) + 0.5f), 0, macroSize - 1);
                int mi = (mz * macroSize + mx) * 4;
                col *= MacroBright(macro[mi] / 255f, macro[mi + 2] / 255f) * MacroTint(macro[mi + 1] / 255f);
                int o = (ty * w + tx) * 4;
                outp[o] = TerrainTextures.ToByte(col.X); outp[o + 1] = TerrainTextures.ToByte(col.Y);
                outp[o + 2] = TerrainTextures.ToByte(col.Z); outp[o + 3] = 255;
            }
        });
        return outp;
    }

    private static float Frac(float v) => v - MathF.Floor(v);

    private static void Bilinear(byte[] a, byte[] b, int vw, int vh, float x, float z, Span<float> m)
    {
        x = Math.Clamp(x, 0f, vw - 1.001f); z = Math.Clamp(z, 0f, vh - 1.001f);
        int x0 = (int)x, z0 = (int)z;
        float fx = x - x0, fz = z - z0;
        int i00 = (z0 * vw + x0) * 4, i10 = i00 + 4, i01 = i00 + vw * 4, i11 = i01 + 4;
        for (int k = 0; k < MaskCount; k++)
        {
            var t = k < 4 ? a : b;
            int c = k < 4 ? k : k - 4;
            float v0 = t[i00 + c] + (t[i10 + c] - t[i00 + c]) * fx, v1 = t[i01 + c] + (t[i11 + c] - t[i01 + c]) * fx;
            m[k] = (v0 + (v1 - v0) * fz) / 255f;
        }
    }

    /// <summary>The strata box-filtered to <paramref name="n"/>² per layer (rgb + height as 0..1 floats): the texels the
    /// far bake layers (n = 512 / 2^mip, the mip the far texture's density matches).</summary>
    public static float[][] Downsample(StrataSet set, int n)
    {
        int s = set.Size, f = s / n, plane = s * s;
        var res = new float[set.Layers][];
        for (int l = 0; l < set.Layers; l++)
        {
            var o = new float[n * n * 4];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                Vector4 acc = default;
                for (int yy = 0; yy < f; yy++)
                for (int xx = 0; xx < f; xx++)
                {
                    int i = (l * plane + (y * f + yy) * s + x * f + xx) * 4;
                    acc += new Vector4(set.AlbedoHeight[i], set.AlbedoHeight[i + 1], set.AlbedoHeight[i + 2], set.AlbedoHeight[i + 3]);
                }
                acc /= f * f * 255f;
                int j = (y * n + x) * 4;
                o[j] = acc.X; o[j + 1] = acc.Y; o[j + 2] = acc.Z; o[j + 3] = acc.W;
            }
            res[l] = o;
        }
        return res;
    }
}

/// <summary>(V13) Cracked stratum parameters: Worley cells per 8-unit tile, crack width (cell units), brightness drop
/// and height depth in the cracks, per-cell brightness spread and per-cell warm/cool tint spread (−1..1 scale).</summary>
public readonly record struct CrackLook(int Cells, float Width, float Contrast, float Depth, float CellBright, float CellTint)
{
    /// <summary>The pre-V13 look (7 cells, contrast 0.42, per-cell brightness 0.1 and full tint): lava.</summary>
    public static readonly CrackLook Default = new(7, 0.09f, 0.42f, 0.6f, 0.1f, 1f);
}
