using System.Numerics;
using Rts.Client.Rendering;
using Rts.Sim.Map;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(V1) The pure maths of the frame pipeline (<see cref="PostFxMath"/>): render scale, target and bloom mip
/// sizes, the grading LUT, the presets and the <c>--postfx</c> spec.</summary>
public class PostFxMathTests
{
    [Theory]
    [InlineData(1f, 1f)]
    [InlineData(0.67f, 0.65f)]
    [InlineData(0.68f, 0.7f)]
    [InlineData(0.2f, 0.5f)]
    [InlineData(3f, 1f)]
    [InlineData(float.NaN, 1f)]
    public void QuantizeScaleClampsAndRounds(float s, float expected) =>
        Assert.Equal(expected, PostFxMath.QuantizeScale(s), 4);

    [Fact]
    public void SceneSizeFollowsTheScale()
    {
        Assert.Equal((1920, 1080), PostFxMath.SceneSize(1920, 1080, 1f));
        Assert.Equal((1440, 810), PostFxMath.SceneSize(1920, 1080, 0.75f));
        Assert.Equal((960, 540), PostFxMath.SceneSize(1920, 1080, 0.1f));
        Assert.Equal((1, 1), PostFxMath.SceneSize(1, 1, 0.5f));
    }

    [Fact]
    public void BloomMipsHalveFromHalfResolution()
    {
        var mips = new (int W, int H)[PostFxMath.BloomMips];
        PostFxMath.BloomMipSizes(1920, 1080, mips);
        Assert.Equal([(960, 540), (480, 270), (240, 135), (120, 68), (60, 34)], mips);
        PostFxMath.BloomMipSizes(3, 1, mips);
        Assert.All(mips, m => Assert.True(m.W >= 1 && m.H >= 1));
    }

    [Fact]
    public void TemperateLutIsTheIdentityAndExposureOne()
    {
        var g = PostFxMath.GradeFor(Biome.Temperate);
        Assert.Equal(1f, g.Exposure);
        const int n = PostFxMath.LutSize;
        var lut = new byte[n * n * n * 3];
        PostFxMath.BuildLut(g, lut);
        int k = 0;
        for (int b = 0; b < n; b++)
        for (int gr = 0; gr < n; gr++)
        for (int r = 0; r < n; r++)
        {
            Assert.Equal(r * 17, lut[k++]);
            Assert.Equal(gr * 17, lut[k++]);
            Assert.Equal(b * 17, lut[k++]);
        }
    }

    [Fact]
    public void BiomeGradesFollowTheArtDirection()
    {
        // (V13) rendering.md "Art direction": every biome stays near neutral; the desert is the least saturated (it
        // read as orange), the snow of the tundra is exposed down (it washed units out), the dark lava is exposed up.
        static float Lum(Vector3 c) => Vector3.Dot(c, new Vector3(0.2126f, 0.7152f, 0.0722f));
        foreach (var b in Enum.GetValues<Biome>())
        {
            var g = PostFxMath.GradeFor(b);
            Assert.InRange(g.Exposure, 0.85f, 1.2f);
            Assert.InRange(g.Saturation, 0.75f, 1.1f);
            Assert.True(g.Saturation >= PostFxMath.GradeFor(Biome.Desert).Saturation, $"{b}");
        }
        Assert.True(PostFxMath.GradeFor(Biome.Tundra).Exposure < 0.9f);
        Assert.True(PostFxMath.GradeFor(Biome.Lava).Exposure > 1.1f);
        // A bright snow texel stays well under white after the tundra exposure and grade.
        var t = PostFxMath.GradeFor(Biome.Tundra);
        Assert.True(Lum(PostFxMath.ApplyGrade(new Vector3(0.9f, 0.92f, 0.95f) * t.Exposure, t)) < 0.82f);
    }

    [Fact]
    public void LutsAreDeterministicAndDifferPerBiome()
    {
        const int n = PostFxMath.LutSize;
        byte[] Build(Biome b) { var d = new byte[n * n * n * 3]; PostFxMath.BuildLut(PostFxMath.GradeFor(b), d); return d; }
        Assert.Equal(Build(Biome.Desert), Build(Biome.Desert));
        Assert.NotEqual(Build(Biome.Desert), Build(Biome.Tundra));
        Assert.NotEqual(Build(Biome.Temperate), Build(Biome.Lava));
    }

    [Fact]
    public void PresetsLowIsTodaysPath()
    {
        Assert.False(PostFxMath.Preset(0).Enabled);
        Assert.False(PostFxMath.Preset(1).Msaa);
        Assert.True(PostFxMath.Preset(1).Scale < 1f);
        Assert.True(PostFxMath.Preset(2).Msaa && PostFxMath.Preset(2).Scale == 1f && !PostFxMath.Preset(2).Fp16);
        Assert.True(PostFxMath.Preset(3).Fp16);
        Assert.Equal(PostFxMath.Preset(3), PostFxMath.Preset(99));
    }

    [Fact]
    public void SpecParsesPresetsAndKeysLeftToRight()
    {
        var sw = PostFxMath.ParseSpec("medium,scale=0.67,bloom=off", PostFxMath.Preset(2));
        Assert.True(sw.Enabled);
        Assert.False(sw.Bloom);
        Assert.False(sw.Msaa);
        Assert.Equal(0.65f, sw.Scale, 4);
        Assert.False(PostFxMath.ParseSpec("off", PostFxMath.Preset(2)).Enabled);
        Assert.True(PostFxMath.ParseSpec("HIGH,fp16=on", default).Fp16);
        Assert.Throws<ArgumentException>(() => PostFxMath.ParseSpec("glow=on", default));
        Assert.Throws<ArgumentException>(() => PostFxMath.ParseSpec("msaa=maybe", default));
    }
}
