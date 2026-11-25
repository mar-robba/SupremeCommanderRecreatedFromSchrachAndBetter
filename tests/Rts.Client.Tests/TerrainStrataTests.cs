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
}
