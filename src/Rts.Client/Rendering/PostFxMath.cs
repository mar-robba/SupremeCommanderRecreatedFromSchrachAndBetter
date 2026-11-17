using System.Numerics;
using Rts.Sim.Map;

namespace Rts.Client.Rendering;

/// <summary>(V1) Pure maths of the frame pipeline (no GL, tested headless): scene-target size for a render scale,
/// bloom mip sizes, per-biome exposure and colour grade, the 16³ grading LUT.</summary>
public static class PostFxMath
{
    public const float MinScale = 0.5f, MaxScale = 1f, ScaleStep = 0.05f;
    public const int BloomMips = 5, LutSize = 16;

    /// <summary>Clamps to 0.5..1 and rounds to steps of 0.05 (so a slider never makes odd target sizes every frame).</summary>
    public static float QuantizeScale(float s)
    {
        if (!float.IsFinite(s)) return MaxScale;
        s = Math.Clamp(s, MinScale, MaxScale);
        return Math.Clamp(MathF.Round(s / ScaleStep) * ScaleStep, MinScale, MaxScale);
    }

    /// <summary>Scene-target size for a window size and a render scale (at least 1×1).</summary>
    public static (int W, int H) SceneSize(int w, int h, float scale)
    {
        float s = QuantizeScale(scale);
        return (Math.Max(1, (int)MathF.Round(w * s)), Math.Max(1, (int)MathF.Round(h * s)));
    }

    /// <summary>Bloom chain sizes: mip 0 = half the scene target (rounded up), each next mip half of the previous.</summary>
    public static void BloomMipSizes(int w, int h, Span<(int W, int H)> mips)
    {
        for (int i = 0; i < mips.Length; i++)
        {
            w = Math.Max(1, (w + 1) / 2);
            h = Math.Max(1, (h + 1) / 2);
            mips[i] = (w, h);
        }
    }

    /// <summary>A colour grade (applied after the tone map, display-encoded): saturation, then lift / gamma / gain.</summary>
    public readonly record struct Grade(float Exposure, float Saturation, Vector3 Lift, Vector3 Gamma, Vector3 Gain);

    /// <summary>Exposure (linear multiplier before the tone map; ≈ 1.5 maps mid grey 0.18 back to itself through the
    /// ACES fit) and the grade of each biome. Temperate is (almost) neutral.</summary>
    public static Grade GradeFor(Biome b) => b switch
    {
        Biome.Desert => new(1.50f, 1.00f, new(0.010f, 0.004f, 0f), Vector3.One, new(1.04f, 1.00f, 0.93f)),
        Biome.Tundra => new(1.60f, 0.90f, new(0f, 0.004f, 0.012f), Vector3.One, new(0.96f, 1.00f, 1.05f)),
        Biome.Lava => new(1.45f, 1.10f, new(0.014f, 0.002f, 0f), new(1f, 1.02f, 1.04f), new(1.05f, 0.98f, 0.92f)),
        Biome.Tropical => new(1.50f, 1.12f, Vector3.Zero, Vector3.One, new(1.00f, 1.02f, 0.98f)),
        _ => new(1.55f, 1.06f, Vector3.Zero, Vector3.One, Vector3.One),
    };

    /// <summary>Applies a grade to one display-encoded colour in 0..1.</summary>
    public static Vector3 ApplyGrade(Vector3 c, in Grade g)
    {
        float l = Vector3.Dot(c, new Vector3(0.2126f, 0.7152f, 0.0722f));
        c = new Vector3(l) + (c - new Vector3(l)) * g.Saturation;
        c = Vector3.Clamp(c, Vector3.Zero, Vector3.One);
        var lifted = c * g.Gain + g.Lift * (Vector3.One - c);
        return new Vector3(
            MathF.Pow(Math.Clamp(lifted.X, 0f, 1f), 1f / g.Gamma.X),
            MathF.Pow(Math.Clamp(lifted.Y, 0f, 1f), 1f / g.Gamma.Y),
            MathF.Pow(Math.Clamp(lifted.Z, 0f, 1f), 1f / g.Gamma.Z));
    }

    /// <summary>Fills a 16³ RGB8 LUT (red fastest, then green, then blue: GL_TEXTURE_3D layout). Deterministic.</summary>
    public static void BuildLut(in Grade g, Span<byte> rgb)
    {
        const int n = LutSize;
        if (rgb.Length < n * n * n * 3) throw new ArgumentException("LUT buffer too small");
        int k = 0;
        for (int b = 0; b < n; b++)
        for (int gr = 0; gr < n; gr++)
        for (int r = 0; r < n; r++)
        {
            var o = ApplyGrade(new Vector3(r, gr, b) / (n - 1), g);
            rgb[k++] = ToByte(o.X);
            rgb[k++] = ToByte(o.Y);
            rgb[k++] = ToByte(o.Z);
        }
    }

    private static byte ToByte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
}
