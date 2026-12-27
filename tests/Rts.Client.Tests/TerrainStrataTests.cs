using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Materials;
using Rts.Sim.Map;

namespace Rts.Client.Tests;

/// <summary>(V2) Terrain strata: the pure texture generators (tileable, deterministic, value ranges).</summary>
public class TerrainStrataTests
{
    [Fact]
    public void NoiseIsPeriodicOverTheTile()
    {
        for (float v = 0; v < 1; v += 0.137f)
        {
            Assert.Equal(TerrainNoise.Fbm(0, v, 4, 4, 9), TerrainNoise.Fbm(1, v, 4, 4, 9), 4);
            Assert.Equal(TerrainNoise.Ridged(v, 0, 8, 3, 9), TerrainNoise.Ridged(v, 1, 8, 3, 9), 4);
            Assert.Equal(TerrainNoise.Worley(0, v, 7, 3).F1, TerrainNoise.Worley(1, v, 7, 3).F1, 4);
        }
    }

    [Fact]
    public void EveryPatternTilesWithoutASeam()
    {
        foreach (var k in Enum.GetValues<StrataKind>())
        {
            // The jump across the tile edge (u = 1 → 0) is no bigger than between ordinary neighbours.
            float edge = 0, inner = 0;
            const float e = 1f / 512;
            for (int i = 0; i < 64; i++)
            {
                float v = (i + 0.5f) / 64;
                edge = MathF.Max(edge, MathF.Abs(TerrainTextures.Sample(k, 1 - e * 0.5f, v, 5).H - TerrainTextures.Sample(k, e * 0.5f, v, 5).H));
                edge = MathF.Max(edge, MathF.Abs(TerrainTextures.Sample(k, v, 1 - e * 0.5f, 5).H - TerrainTextures.Sample(k, v, e * 0.5f, 5).H));
                inner = MathF.Max(inner, MathF.Abs(TerrainTextures.Sample(k, 0.5f - e * 0.5f, v, 5).H - TerrainTextures.Sample(k, 0.5f + e * 0.5f, v, 5).H));
                inner = MathF.Max(inner, MathF.Abs(TerrainTextures.Sample(k, v, 0.5f - e * 0.5f, 5).H - TerrainTextures.Sample(k, v, 0.5f + e * 0.5f, 5).H));
            }
            Assert.True(edge <= inner * 1.5f + 0.02f, $"{k}: seam {edge} vs neighbours {inner}");
        }
    }

    [Fact]
    public void GenerationIsDeterministicPerBiomeAndInRange()
    {
        var a = TerrainTextures.Generate(Biome.Tundra, BiomePalettes.Tundra, 64);
        var b = TerrainTextures.Generate(Biome.Tundra, BiomePalettes.Tundra, 64);
        var c = TerrainTextures.Generate(Biome.Desert, BiomePalettes.Desert, 64);
        Assert.Equal(a.AlbedoHeight, b.AlbedoHeight);
        Assert.Equal(a.NormalRough, b.NormalRough);
        Assert.NotEqual(a.AlbedoHeight, c.AlbedoHeight);
        Assert.Equal(TerrainTextures.Layers * 64 * 64 * 4, a.AlbedoHeight.Length);
        int n = 64 * 64;
        for (int l = 0; l < TerrainTextures.Layers; l++)
        {
            int lo = 255, hi = 0;
            for (int i = l * n; i < (l + 1) * n; i++)
            {
                lo = Math.Min(lo, a.AlbedoHeight[i * 4 + 3]); hi = Math.Max(hi, a.AlbedoHeight[i * 4 + 3]);
                float nx = a.NormalRough[i * 4] / 255f * 2 - 1, ny = a.NormalRough[i * 4 + 1] / 255f * 2 - 1;
                Assert.True(nx * nx + ny * ny <= 1.02f, "tangent normal xy longer than 1");
            }
            Assert.True(hi - lo > 40, $"layer {l}: height range {lo}..{hi} too flat for a height blend");
            // The mean colour stays near the biome palette colour (the far bake and the old look agree).
            var want = TerrainTextures.Colours(BiomePalettes.Tundra)[l];
            Assert.True(Vector3.Distance(a.Mean[l], want) < 0.2f, $"layer {l}: mean {a.Mean[l]} vs palette {want}");
        }
    }

    [Fact]
    public void HeightAlphaIsZeroAtNoMaskFullAtFullMaskAndTheHigherTexelWins()
    {
        for (float hb = 0; hb <= 1f; hb += 0.25f)
        for (float ht = 0; ht <= 1f; ht += 0.25f)
        {
            Assert.Equal(0f, TerrainStrataRules.HeightAlpha(0f, hb, ht), 3);
            Assert.Equal(1f, TerrainStrataRules.HeightAlpha(1f, hb, ht), 3);
            // GroundAt in ground.glsl does not read a layer at 0.19 or less, nor what lies under one at 0.81 or more
            Assert.Equal(0f, TerrainStrataRules.HeightAlpha(0.19f, hb, ht));
            Assert.Equal(1f, TerrainStrataRules.HeightAlpha(0.81f, hb, ht));
            float prev = -1f;
            for (float m = 0; m <= 1f; m += 0.05f)
            {
                float a = TerrainStrataRules.HeightAlpha(m, hb, ht);
                Assert.InRange(a, 0f, 1f);
                Assert.True(a >= prev - 1e-6f, $"monotone in m (hb {hb}, ht {ht}, m {m})");
                prev = a;
            }
        }
        Assert.True(TerrainStrataRules.HeightAlpha(0.5f, 0.2f, 0.8f) > 0.9f);
        Assert.True(TerrainStrataRules.HeightAlpha(0.5f, 0.8f, 0.2f) < 0.1f);
    }

    [Fact]
    public void MasksFollowHeightSlopeAndWater()
    {
        Span<float> m = stackalloc float[TerrainStrataRules.MaskCount];
        // Flat meadow well above the water: no sand, wet ground or rock.
        TerrainStrataRules.Masks(5f, 0f, 0f, 0.5f, 0.5f, 0.5f, m);
        Assert.Equal(0f, m[3]); Assert.Equal(0f, m[4]); Assert.Equal(0f, m[5]); Assert.Equal(0f, m[6]);
        // Under the water line: wet ground and sand.
        TerrainStrataRules.Masks(-1f, 0f, 0f, 0.5f, 0.5f, 0.5f, m);
        Assert.Equal(1f, m[4]); Assert.Equal(1f, m[3]);
        // A cliff: rock, rock1 on the steepest part.
        TerrainStrataRules.Masks(5f, 0.7f, 0f, 0.5f, 0.5f, 0f, m);
        Assert.Equal(1f, m[5]); Assert.True(m[6] > 0.8f);
        // A high plateau dries out; every mask stays in 0..1.
        TerrainStrataRules.Masks(30f, 0f, 0f, 0.5f, 0.5f, 0.5f, m);
        Assert.Equal(0.75f, m[1], 3);
        for (float h = -3; h < 40; h += 3.7f)
        for (float sl = 0; sl < 1; sl += 0.11f)
        {
            TerrainStrataRules.Masks(h, sl, (sl - 0.5f) * 2f, sl, 1f - sl, 0.3f, m);
            foreach (var v in m) Assert.InRange(v, 0f, 1f);
        }
    }

    [Fact]
    public void WeightTexturesAreDeterministicAndCarryTheSlope()
    {
        const int vw = 33, vh = 33;
        var hs = new float[vw * vh];
        for (int z = 0; z < vh; z++)
        for (int x = 0; x < vw; x++) hs[z * vw + x] = x < 16 ? 4f : 4f + (x - 16) * 1.5f; // flat, then a steep ramp
        var (a1, b1) = TerrainStrataRules.Weights(hs, vw, vh, 0f, 5);
        var (a2, b2) = TerrainStrataRules.Weights(hs, vw, vh, 0f, 5);
        Assert.Equal(a1, a2); Assert.Equal(b1, b2);
        int flat = (16 * vw + 5) * 4, ramp = (16 * vw + 25) * 4;
        Assert.Equal(0, b1[flat + 3]);
        Assert.True(b1[ramp + 3] > 100, $"slope byte {b1[ramp + 3]}");
        Assert.Equal(255, b1[ramp + 1]); // rock2 covers the ramp
        Assert.Equal(0, b1[flat + 1]);
    }

    [Fact]
    public void FarBakeLayersTheStrataAndIsDeterministic()
    {
        var set = TerrainTextures.Generate(Biome.Temperate, BiomePalettes.Temperate, 64);
        var small = TerrainStrataRules.Downsample(set, 16);
        Assert.Equal(16 * 16 * 4, small[0].Length);
        const int vw = 17, vh = 17;
        var hs = new float[vw * vh];
        for (int i = 0; i < hs.Length; i++) hs[i] = 5f;
        var (a, b) = TerrainStrataRules.Weights(hs, vw, vh, 0f, 3);
        var macro = TerrainStrataRules.Macro(33, 16, 16, 3);
        var f1 = TerrainStrataRules.FarBake(a, b, vw, vh, macro, 33, small, 16, 2, out int fw, out int fh);
        var f2 = TerrainStrataRules.FarBake(a, b, vw, vh, macro, 33, small, 16, 2, out _, out _);
        Assert.Equal(32, fw); Assert.Equal(32, fh);
        Assert.Equal(f1, f2);
        // Flat meadow: the far colour stays near the grass strata (palette grass1 / grass2), not rock or sand.
        Vector3 sum = default;
        for (int i = 0; i < fw * fh; i++) sum += new Vector3(f1[i * 4], f1[i * 4 + 1], f1[i * 4 + 2]) / 255f;
        var mean = sum / (fw * fh);
        Assert.True(mean.Y > mean.X && mean.Y > mean.Z, $"far meadow colour {mean} is green");
    }

    /// <summary>(V13) The desert's cracked mud: smaller cells and softer contrast than lava (which keeps the pre-V13
    /// look); the pattern stays periodic.</summary>
    [Fact]
    public void DesertCracksAreSmallerAndSofterThanLava()
    {
        var d = TerrainStrataRules.Crack(Rts.Sim.Map.Biome.Desert);
        var l = TerrainStrataRules.Crack(Rts.Sim.Map.Biome.Lava);
        Assert.Equal(CrackLook.Default, l);
        Assert.True(d.Cells >= 12 && d.Contrast <= 0.25f && d.CellBright < l.CellBright && d.CellTint < l.CellTint);
        float lo = 9, hi = -9;
        for (int i = 0; i < 64; i++)
        {
            var t = TerrainTextures.Sample(StrataKind.Cracked, i / 64f, 0.37f, 5, d);
            lo = MathF.Min(lo, t.Bright); hi = MathF.Max(hi, t.Bright);
        }
        Assert.True(hi - lo < 0.32f, $"desert crack brightness range {hi - lo}");
        Assert.Equal(TerrainTextures.Sample(StrataKind.Cracked, 0f, 0.37f, 5, d).H, TerrainTextures.Sample(StrataKind.Cracked, 1f, 0.37f, 5, d).H, 3);
    }
}
