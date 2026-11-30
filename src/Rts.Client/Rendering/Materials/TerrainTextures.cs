using System.Numerics;
using Rts.Sim.Map;
using static Rts.Client.Rendering.Materials.TerrainNoise;

namespace Rts.Client.Rendering.Materials;

/// <summary>(V2) Surface pattern of one terrain stratum (what the generator draws; the colour comes from the biome).</summary>
public enum StrataKind { Grass, Snow, Ash, Sand, Gravel, Dirt, Cracked, Mud, RockLayered, RockRough }

/// <summary>(V2) The 8 generated strata of a biome: <see cref="Layers"/> layers of <see cref="Size"/>² texels, layer-major,
/// RGBA8. <see cref="AlbedoHeight"/> = albedo rgb (display-encoded, like the palette) + height; <see cref="NormalRough"/>
/// = tangent normal x, y (×0.5+0.5) + roughness + 255. <see cref="Mean"/> = each layer's mean albedo (0..1, the far
/// colour bake).</summary>
public sealed record StrataSet(int Size, int Layers, byte[] AlbedoHeight, byte[] NormalRough, Vector3[] Mean);

/// <summary>
/// (V2) Generated terrain strata textures (pure, no raylib; uploaded by <see cref="TerrainStrataGpu"/>). The 8 strata of
/// a biome are its palette's 8 ground colours in <see cref="BiomePalette"/> order (0 Grass1, 1 Grass2, 2 Dry, 3 Dirt,
/// 4 Rock1, 5 Rock2, 6 Sand, 7 Wet), each drawn with the pattern <see cref="Kinds"/> gives it (grass, snow, ash, sand
/// ripples, gravel, dirt, dried cracks, mud, layered rock, rough rock) from periodic noise, ridged noise and Worley
/// cells, with a deterministic seed per biome and layer. One tile = <see cref="TileWorld"/> world units, so 512 texels
/// give the texel-density rule of 64 texels per world unit.
/// </summary>
public static class TerrainTextures
{
    public const int Layers = 8;
    public const int DefaultSize = 512;
    /// <summary>World units covered by one texture tile (512 texels / 64 texels per unit).</summary>
    public const float TileWorld = 8f;

    /// <summary>Pattern of each stratum per biome (index = palette order).</summary>
    public static StrataKind[] Kinds(Biome b) => b switch
    {
        Biome.Desert => [StrataKind.Sand, StrataKind.Sand, StrataKind.Cracked, StrataKind.Gravel, StrataKind.RockLayered, StrataKind.RockRough, StrataKind.Sand, StrataKind.Mud],
        Biome.Tundra => [StrataKind.Snow, StrataKind.Snow, StrataKind.Snow, StrataKind.Gravel, StrataKind.RockLayered, StrataKind.RockRough, StrataKind.Gravel, StrataKind.Mud],
        Biome.Lava => [StrataKind.Ash, StrataKind.Ash, StrataKind.Ash, StrataKind.Cracked, StrataKind.RockLayered, StrataKind.RockRough, StrataKind.Ash, StrataKind.Cracked],
        Biome.Tropical => [StrataKind.Grass, StrataKind.Grass, StrataKind.Grass, StrataKind.Dirt, StrataKind.RockLayered, StrataKind.RockRough, StrataKind.Sand, StrataKind.Mud],
        _ => [StrataKind.Grass, StrataKind.Grass, StrataKind.Grass, StrataKind.Dirt, StrataKind.RockLayered, StrataKind.RockRough, StrataKind.Sand, StrataKind.Mud],
    };

    public static Vector3[] Colours(BiomePalette p) => [p.Grass1, p.Grass2, p.Dry, p.Dirt, p.Rock1, p.Rock2, p.Sand, p.Wet];

    public static uint Seed(Biome b, int layer) => (uint)b * 7919u + (uint)layer * 1013u + 17u;

    /// <summary>Relief depth of a pattern (world units over the full height range): normal map strength.</summary>
    public static float BumpDepth(StrataKind k) => k switch
    {
        StrataKind.RockLayered or StrataKind.RockRough => 0.10f,
        StrataKind.Gravel => 0.06f,
        StrataKind.Dirt or StrataKind.Cracked => 0.045f,
        StrataKind.Sand => 0.035f,
        _ => 0.025f,
    };

    /// <summary>One texel of a pattern at (u, v) in [0, 1) of the tile: height 0..1, brightness factor, warm/cool
    /// tint −1..1, roughness 0..1. Periodic in u and v.</summary>
    public static (float H, float Bright, float Tint, float Rough) Sample(StrataKind k, float u, float v, uint s, CrackLook? crackLook = null)
    {
        switch (k)
        {
            case StrataKind.Grass:
            {
                float clump = Fbm(u, v, 8, 4, s);
                float blade = Value(u, v, 128, s + 1) * 0.6f + Value(u, v, 256, s + 2) * 0.4f;
                float h = clump * 0.45f + blade * 0.55f;
                return (h, 0.74f + 0.5f * h, Fbm(u, v, 4, 3, s + 3) * 2f - 1f, 0.92f);
            }
            case StrataKind.Snow:
            {
                float h = Fbm(u, v, 4, 5, s) * 0.8f + Value(u, v, 64, s + 1) * 0.2f;
                float sparkle = H01((int)(u * 512), (int)(v * 512), s + 2) > 0.985f ? 1f : 0f;
                return (h, 0.92f + 0.12f * h + 0.08f * sparkle, Fbm(u, v, 2, 2, s + 3) * 2f - 1f, 0.55f - 0.35f * sparkle);
            }
            case StrataKind.Ash:
            {
                float h = Fbm(u, v, 16, 4, s) * 0.6f + Value(u, v, 128, s + 1) * 0.4f;
                return (h, 0.78f + 0.42f * h, Fbm(u, v, 4, 2, s + 2) * 2f - 1f, 0.96f);
            }
            case StrataKind.Sand:
            {
                float warp = Fbm(u, v, 2, 3, s);
                float r = MathF.Sin(MathF.Tau * (v * 12f + u * 2f + warp * 1.6f)) * 0.5f + 0.5f;
                float h = r * 0.55f + Fbm(u, v, 32, 3, s + 1) * 0.45f;
                return (h, 0.88f + 0.2f * h, warp * 2f - 1f, 0.82f);
            }
            case StrataKind.Gravel:
            {
                var w = Worley(u, v, 24, s);
                float stone = 1f - SmoothStep(0.25f, 0.62f, w.F1);
                float h = stone * (0.6f + 0.4f * w.Id) * 0.8f + Fbm(u, v, 32, 2, s + 1) * 0.2f;
                return (h, 0.66f + stone * (0.3f + 0.35f * w.Id), w.Id * 2f - 1f, 0.86f);
            }
            case StrataKind.Dirt:
            {
                var w = Worley(u, v, 40, s);
                float pebble = (1f - SmoothStep(0.1f, 0.35f, w.F1)) * (w.Id > 0.6f ? 1f : 0f);
                float h = Fbm(u, v, 8, 5, s + 1) * 0.75f + pebble * 0.25f;
                return (h, 0.78f + 0.36f * h + 0.12f * pebble, Fbm(u, v, 4, 2, s + 2) * 2f - 1f, 0.9f);
            }
            case StrataKind.Cracked:
            {
                var c = crackLook ?? CrackLook.Default; // (V13) per-biome look, TerrainStrataRules.Crack
                var w = Worley(u, v, c.Cells, s);
                float cr = 1f - SmoothStep(0.0f, c.Width, w.F2 - w.F1);
                float h = 0.72f - cr * c.Depth + Fbm(u, v, 16, 3, s + 1) * 0.22f;
                return (Math.Clamp(h, 0f, 1f), 0.95f - c.Contrast * cr + c.CellBright * (w.Id - 0.5f) + 0.05f,
                    (w.Id * 2f - 1f) * c.CellTint, 0.9f);
            }
            case StrataKind.Mud:
            {
                float h = Fbm(u, v, 4, 4, s) * 0.7f + Value(u, v, 64, s + 1) * 0.3f;
                float puddle = 1f - SmoothStep(0.32f, 0.4f, h);
                return (h, 0.78f + 0.3f * h - 0.12f * puddle, Fbm(u, v, 2, 2, s + 2) * 2f - 1f, 0.85f - 0.6f * puddle);
            }
            case StrataKind.RockLayered:
            {
                // Sediment bands along v (the vertical axis on a cliff's side projection), wavy and broken by cracks.
                float y = v * 6f + (Fbm(u, v, 4, 3, s) - 0.5f) * 0.9f;
                int band = (int)MathF.Floor(y);
                float f = y - band;
                float bandTone = H01(((band % 6) + 6) % 6, 0, s + 1); // 6 bands per tile, periodic in v
                float profile = SmoothStep(0f, 0.18f, f) * (1f - 0.35f * SmoothStep(0.55f, 1f, f));
                float rid = Ridged(u, v, 8, 4, s + 2);
                float h = profile * 0.55f + rid * 0.45f;
                return (h, 0.62f + 0.3f * bandTone + 0.32f * rid, bandTone * 2f - 1f, 0.72f);
            }
            default: // RockRough
            {
                float rid = Ridged(u, v, 4, 5, s);
                var w = Worley(u, v, 10, s + 1);
                float crack = 1f - SmoothStep(0f, 0.07f, w.F2 - w.F1);
                float h = Math.Clamp(rid * 0.8f + w.Id * 0.2f - crack * 0.35f, 0f, 1f);
                return (h, 0.64f + 0.5f * h - 0.18f * crack, w.Id * 2f - 1f, 0.78f);
            }
        }
    }

    /// <summary>Generates the 8 strata of a biome (parallel over rows; the result depends only on the biome and size).</summary>
    public static StrataSet Generate(Biome biome, BiomePalette pal, int size = DefaultSize)
    {
        var kinds = Kinds(biome);
        var cols = Colours(pal);
        int n = size * size;
        var ah = new byte[Layers * n * 4];
        var nr = new byte[Layers * n * 4];
        var heights = new float[Layers * n];
        var mean = new Vector3[Layers];
        Parallel.For(0, Layers * size, row =>
        {
            int l = row / size, y = row % size;
            var k = kinds[l];
            uint seed = Seed(biome, l);
            var c = cols[l];
            var tint = new Vector3(0.07f, 0.03f, -0.06f);
            for (int x = 0; x < size; x++)
            {
                var t = Sample(k, (x + 0.5f) / size, (y + 0.5f) / size, seed, TerrainStrataRules.Crack(biome));
                var rgb = Vector3.Clamp(c * t.Bright * (Vector3.One + tint * t.Tint), Vector3.Zero, Vector3.One);
                int i = l * n + y * size + x;
                heights[i] = Math.Clamp(t.H, 0f, 1f);
                ah[i * 4] = ToByte(rgb.X); ah[i * 4 + 1] = ToByte(rgb.Y); ah[i * 4 + 2] = ToByte(rgb.Z);
                ah[i * 4 + 3] = ToByte(heights[i]);
                nr[i * 4 + 2] = ToByte(t.Rough); nr[i * 4 + 3] = 255;
            }
        });
        Parallel.For(0, Layers * size, row =>
        {
            int l = row / size, y = row % size;
            float k = BumpDepth(kinds[l]) * size / TileWorld * 0.5f; // central difference over 2 texels
            int b = l * n, ym = (y + size - 1) % size, yp = (y + 1) % size;
            for (int x = 0; x < size; x++)
            {
                int xm = (x + size - 1) % size, xp = (x + 1) % size;
                var nv = Vector3.Normalize(new Vector3((heights[b + y * size + xm] - heights[b + y * size + xp]) * k,
                    (heights[b + ym * size + x] - heights[b + yp * size + x]) * k, 1f));
                int i = (b + y * size + x) * 4;
                nr[i] = ToByte(nv.X * 0.5f + 0.5f); nr[i + 1] = ToByte(nv.Y * 0.5f + 0.5f);
            }
        });
        for (int l = 0; l < Layers; l++)
        {
            double r = 0, g = 0, bl = 0;
            for (int i = l * n; i < (l + 1) * n; i++) { r += ah[i * 4]; g += ah[i * 4 + 1]; bl += ah[i * 4 + 2]; }
            mean[l] = new Vector3((float)(r / n / 255), (float)(g / n / 255), (float)(bl / n / 255));
        }
        return new StrataSet(size, Layers, ah, nr, mean);
    }

    public static byte ToByte(float v) => (byte)Math.Clamp((int)(v * 255f + 0.5f), 0, 255);
}
