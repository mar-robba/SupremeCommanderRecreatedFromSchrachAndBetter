using System.Numerics;
using Rts.Client.Rendering;
using Rts.Sim.Map;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(V9) The pure maths of the water and sky (no raylib): shore distance bake, wake decay, reflection march,
/// LOD fades, cloud drift and shadows, the per-biome sky and the preset rows.</summary>
public class WaterSkyTests
{
    /// <summary>A small map: an island in the corner, a ridge, and a few dry vertices in open water.</summary>
    private static (float[] Heights, int W, int H) Map()
    {
        const int w = 40, h = 30;
        var hs = new float[(w + 1) * (h + 1)];
        for (int z = 0; z <= h; z++)
        for (int x = 0; x <= w; x++)
        {
            bool land = (x < 8 && z < 6) || (x == 25 && z > 10 && z < 20) || (x == 33 && z == 4);
            hs[z * (w + 1) + x] = land ? 3f : -2f;
        }
        return (hs, w, h);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ShoreDistanceMatchesBruteForce(int stride)
    {
        var (hs, w, h) = Map();
        var d = WaterSkyMath.ShoreDistance(hs, w, h, 0f, stride);
        int fw = w / stride + 1, fh = h / stride + 1;
        Assert.Equal(fw * fh, d.Length);
        for (int z = 0; z < fh; z++)
        for (int x = 0; x < fw; x++)
        {
            double best = double.MaxValue;
            for (int zz = 0; zz < fh; zz++)
            for (int xx = 0; xx < fw; xx++)
            {
                float y = hs[Math.Min(zz * stride, h) * (w + 1) + Math.Min(xx * stride, w)];
                if (y < 0f) continue;
                best = Math.Min(best, Math.Sqrt((x - xx) * (x - xx) + (z - zz) * (z - zz)) * stride);
            }
            float expect = (float)Math.Min(best, WaterSkyMath.ShoreRange);
            Assert.InRange(d[z * fw + x], expect - 1e-3f, expect + 1e-3f);
        }
    }

    [Fact]
    public void ShoreFieldWithoutLandIsFarEverywhere()
    {
        var hs = new float[11 * 11];
        Array.Fill(hs, -5f);
        Assert.All(WaterSkyMath.ShoreDistance(hs, 10, 10, 0f), v => Assert.Equal(WaterSkyMath.ShoreRange, v));
        Assert.All(WaterSkyMath.ShoreBytes([0f, WaterSkyMath.ShoreRange, 99f]).Skip(1), b => Assert.Equal(255, b));
        Assert.Equal(0, WaterSkyMath.ShoreBytes([0f])[0]);
    }

    [Fact]
    public void ShoreStrideKeepsTheFieldAtMost1025Texels()
    {
        foreach (int size in (int[])[256, 512, 1024, 2048, 4096])
        {
            int s = WaterSkyMath.ShoreStride(size, size);
            Assert.True(size / s + 1 <= 1025, $"{size}: stride {s}");
            Assert.True(s == 1 || size / (s / 2) + 1 > 1025, $"{size}: stride {s} not the smallest");
        }
    }

    [Fact]
    public void GameClockFollowsTheTickNotTheFrames()
    {
        // A held tick gives the same clock however many frames drew it; alpha moves it from the previous tick on.
        Assert.Equal(WaterSkyMath.GameClock(500, 1f), WaterSkyMath.GameClock(500, 1f));
        Assert.Equal(50f, WaterSkyMath.GameClock(500, 1f), 3);
        Assert.Equal(49.9f, WaterSkyMath.GameClock(500, 0f), 3);
        Assert.Equal(WaterSkyMath.GameClock(501, 0f), WaterSkyMath.GameClock(500, 1f), 4);
        Assert.True(WaterSkyMath.GameClock(500, 0.6f) > WaterSkyMath.GameClock(500, 0.3f));
        Assert.Equal(WaterSkyMath.GameClock(500, 1f), WaterSkyMath.GameClock(500, 7f)); // alpha clamped
        Assert.Equal(0f, WaterSkyMath.GameClock(0, 0f));                                // no negative time
    }

    [Fact]
    public void WakeDecayComposesAndReachesTheFloorAfterItsLife()
    {
        float a = WaterSkyMath.WakeDecay(0.05f), b = WaterSkyMath.WakeDecay(0.1f);
        Assert.Equal(b, a * a, 4);
        Assert.Equal(1f, WaterSkyMath.WakeDecay(0f));
        float k = 1f;
        for (int i = 0; i < (int)(WaterSkyMath.WakeLife / 0.05f); i++) k *= a;
        Assert.InRange(k, WaterSkyMath.WakeFloor * 0.98f, WaterSkyMath.WakeFloor * 1.02f);
        var (ww, wh) = WaterSkyMath.WakeSize(256, 128);
        Assert.Equal((512, 256), (ww, wh));
        Assert.True(WaterSkyMath.WakeSize(4096, 4096).W <= 1024);
    }

    [Fact]
    public void SsrMarchIsMonotoneAndFadesAtTheEdges()
    {
        float prev = -1f;
        for (int i = 0; i < WaterSkyMath.SsrSteps; i++)
        {
            float t = WaterSkyMath.SsrSampleT(i, 0.5f);
            Assert.True(t > prev && t <= 1f);
            prev = t;
        }
        Assert.InRange(WaterSkyMath.SsrEdgeFade(new Vector2(0.5f, 0.5f)), 0.999f, 1f);
        Assert.InRange(WaterSkyMath.SsrEdgeFade(new Vector2(0f, 0.5f)), 0f, 1e-3f);
        Assert.True(WaterSkyMath.SsrEdgeFade(new Vector2(0.04f, 0.5f)) is > 0f and < 1f);
        Assert.InRange(WaterSkyMath.SsrDistanceFade(0.3f), 0.999f, 1f);
        Assert.InRange(WaterSkyMath.SsrDistanceFade(1f), 0f, 1e-3f);
        Assert.InRange(WaterSkyMath.SsrMaxDistance(10f), 24f, 24f);
        Assert.InRange(WaterSkyMath.SsrMaxDistance(1e4f), 240f, 240f);
    }

    [Fact]
    public void LodFadesAreOneNearZeroFarAndMonotone()
    {
        Assert.Equal(1f, WaterSkyMath.SsrLodFade(80f));
        Assert.Equal(0f, WaterSkyMath.SsrLodFade(WaterSkyMath.SsrLodEnd));
        Assert.Equal(1f, WaterSkyMath.CausticsLodFade(60f));
        Assert.Equal(0f, WaterSkyMath.CausticsLodFade(700f));
        for (float d = 0; d < 800; d += 10)
        {
            Assert.True(WaterSkyMath.SsrLodFade(d + 10) <= WaterSkyMath.SsrLodFade(d));
            Assert.True(WaterSkyMath.CausticsLodFade(d + 10) <= WaterSkyMath.CausticsLodFade(d));
        }
    }

    [Fact]
    public void CloudsDriftDownwindAndShadowsFallAwayFromTheSun()
    {
        var p = new Vector2(100f, 50f);
        var uv0 = WaterSkyMath.CloudUv(p, 0f, 0, 4f);
        var uv1 = WaterSkyMath.CloudUv(p, 10f, 0, 4f);
        // The pattern moves downwind: the same noise coordinates sit further along the wind later.
        Assert.Equal(uv0, WaterSkyMath.CloudUv(p + WaterSkyMath.Wind * 40f, 10f, 0, 4f), new Vec2Near(1e-4f));
        Assert.NotEqual(uv0, uv1);
        Assert.True(WaterSkyMath.CloudSpeed[1] > WaterSkyMath.CloudSpeed[0]);
        var sun = Vector3.Normalize(new Vector3(0.5f, 0.7f, 0.2f));
        var g = WaterSkyMath.ShadowXz(Vector2.Zero, sun, 300f);
        Assert.True(Vector2.Dot(g, new Vector2(sun.X, sun.Z)) < 0f);
        Assert.Null(WaterSkyMath.DomeXz(new Vector3(1f, -0.1f, 0f), 300f));
        var near = WaterSkyMath.DomeXz(Vector3.Normalize(new Vector3(1f, 1f, 0f)), 300f)!.Value;
        var far = WaterSkyMath.DomeXz(Vector3.Normalize(new Vector3(1f, 0.05f, 0f)), 300f)!.Value;
        Assert.True(far.Length() > near.Length());
        Assert.True(float.IsFinite(WaterSkyMath.DomeXz(new Vector3(1f, 1e-6f, 0f), 300f)!.Value.X));
    }

    [Fact]
    public void EveryBiomeHasASkyAndLowKeepsTheOldWater()
    {
        foreach (var b in Enum.GetValues<Biome>())
        {
            var s = SkyLook.For(b);
            Assert.InRange(s.CloudCover, 0f, 1f);
            Assert.InRange(s.ShadowStrength, 0f, 1f);
            Assert.InRange(s.SunDiscCos, 0.999f, 1f);
            Assert.True(s.SunDiscGain > 0f && s.Wind > 0f);
        }
        Assert.Same(SkyLook.Lava, SkyLook.For(Biome.Lava));
        Assert.Same(SkyLook.Temperate, SkyLook.For(Biome.Temperate));
        Assert.False(WaterSky.PresetOn(0));
        Assert.True(WaterSky.PresetOn(3));
        Assert.False(WaterSky.PresetOn(3, "off"));
    }

    [Fact]
    public void NoiseLatticeIsFixedUniformAndTheLookupIsSmoothAndTiles()
    {
        int n = WaterSkyMath.NoiseSize;
        var lat = WaterSkyMath.NoiseLattice();
        Assert.Equal(n * n * 4, lat.Length);
        Assert.Equal(lat, WaterSkyMath.NoiseLattice()); // the same bytes every run (no Random)
        Assert.NotEqual(lat, WaterSkyMath.NoiseLattice(n, 1u));
        // Roughly uniform in each channel, channels independent of each other.
        for (int c = 0; c < 4; c++)
        {
            double mean = 0;
            for (int i = c; i < lat.Length; i += 4) mean += lat[i];
            mean /= n * n;
            Assert.InRange(mean, 120, 135);
        }
        int same = 0;
        for (int i = 0; i < lat.Length; i += 4) if (lat[i] == lat[i + 1]) same++;
        Assert.True(same < n * n / 64, $"{same} texels with R == G");
        // The lookup hits the lattice values at integer points, stays in 0..1, is continuous and repeats every n.
        for (int k = 0; k < 200; k++)
        {
            var p = new Vector2(k * 3.37f - 300f, k * 1.91f + 7f);
            for (int c = 0; c < 4; c++)
            {
                float v = WaterSkyMath.NoiseAt(lat, n, p, c);
                Assert.InRange(v, 0f, 1f);
                Assert.Equal(v, WaterSkyMath.NoiseAt(lat, n, p + new Vector2(n, -n), c), 3);
                Assert.True(MathF.Abs(v - WaterSkyMath.NoiseAt(lat, n, p + new Vector2(0.002f, 0.002f), c)) < 0.02f);
            }
        }
        Assert.Equal(lat[(5 * n + 9) * 4 + 2] / 255f, WaterSkyMath.NoiseAt(lat, n, new Vector2(9, 5), 2), 5);
    }

    private sealed class Vec2Near(float eps) : IEqualityComparer<Vector2>
    {
        public bool Equals(Vector2 a, Vector2 b) => Vector2.Distance(a, b) <= eps;
        public int GetHashCode(Vector2 v) => 0;
    }
}
