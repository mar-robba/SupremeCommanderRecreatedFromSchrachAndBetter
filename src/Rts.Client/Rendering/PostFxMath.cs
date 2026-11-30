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

    /// <summary>Exposure (linear multiplier before the tone map, which is the identity below its knee: 1 = the colours
    /// as the world shaders were tuned) and the grade of each biome. Temperate is exactly neutral (identity LUT).</summary>
    public static Grade GradeFor(Biome b) => b switch
    {
        // (V13) art direction presets, judged on the shot-list sheet (rendering.md "Art direction"): desert less
        // orange (saturation down, neutral gain), tundra darker with more mid contrast (the snow washed units out),
        // lava brighter (army colours read on the
        // basalt), tropical less acid green.
        Biome.Desert => new(0.94f, 0.80f, new(0.004f, 0.003f, 0.002f), Vector3.One, new(1.00f, 1.00f, 0.98f)),
        Biome.Tundra => new(0.87f, 1.00f, new(0f, 0.002f, 0.004f), new(0.96f, 0.96f, 0.96f), new(1.00f, 1.00f, 1.01f)),
        Biome.Lava => new(1.14f, 1.05f, new(0.010f, 0.002f, 0f), new(1f, 1.01f, 1.02f), new(1.03f, 0.99f, 0.95f)),
        Biome.Tropical => new(1.00f, 0.95f, Vector3.Zero, Vector3.One, new(1.00f, 0.99f, 1.00f)),
        _ => new(1.00f, 1.00f, Vector3.Zero, Vector3.One, Vector3.One),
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

    /// <summary>The switches of the frame pipeline (<see cref="PostFx"/> statics). <paramref name="Enabled"/> false =
    /// today's path (no scene target, window MSAA 4x); <paramref name="Fxaa"/> only acts without MSAA at scale 1;
    /// <paramref name="Fp16"/> = RGBA16F scene colour instead of R11G11B10F (twice the bandwidth).</summary>
    public readonly record struct Switches(bool Enabled, bool Msaa, bool Fxaa, bool Bloom, bool Grading, float Scale, float Sharpen, bool Fp16 = false);

    public static readonly string[] PresetNames = ["Low", "Medium", "High", "Ultra"];

    /// <summary>Low = today's path and cost (no post-fx, window MSAA); Medium = HDR + bloom + grading, no MSAA (FXAA),
    /// render scale 0.75 with the upscale + sharpen; High = MSAA 4x at scale 1; Ultra = High with an RGBA16F scene
    /// target and a stronger sharpen (when scaled).</summary>
    public static Switches Preset(int level) => Math.Clamp(level, 0, 3) switch
    {
        0 => new(false, false, false, false, false, 1f, 0f),
        1 => new(true, false, true, true, true, 0.75f, 0.35f),
        2 => new(true, true, true, true, true, 1f, 0.35f),
        _ => new(true, true, true, true, true, 1f, 0.5f, Fp16: true),
    };

    /// <summary>Parses a <c>--postfx</c> spec onto <paramref name="sw"/>: <c>on|off</c>, a preset name
    /// (<c>low|medium|high|ultra</c>) and/or <c>key=value</c> items (<c>msaa|fxaa|bloom|grading|fp16=on|off</c>,
    /// <c>scale=0.5..1</c>, <c>sharpen=0..1</c>), comma-separated, left to right. Throws on an unknown item.</summary>
    public static Switches ParseSpec(string spec, Switches sw)
    {
        static bool OnOff(string v, string item) => v switch
        {
            "on" or "true" or "1" => true,
            "off" or "false" or "0" => false,
            _ => throw new ArgumentException($"--postfx: {item}: on or off"),
        };
        foreach (var raw in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var item = raw.ToLowerInvariant();
            int eq = item.IndexOf('=');
            if (eq < 0)
            {
                int p = Array.FindIndex(PresetNames, n => n.Equals(item, StringComparison.OrdinalIgnoreCase));
                if (p >= 0) sw = Preset(p);
                else sw = sw with { Enabled = OnOff(item, item) };
                continue;
            }
            string k = item[..eq], v = item[(eq + 1)..];
            float F() => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
            sw = k switch
            {
                "msaa" => sw with { Msaa = OnOff(v, item) },
                "fxaa" => sw with { Fxaa = OnOff(v, item) },
                "bloom" => sw with { Bloom = OnOff(v, item) },
                "grading" => sw with { Grading = OnOff(v, item) },
                "fp16" => sw with { Fp16 = OnOff(v, item) },
                "scale" => sw with { Scale = QuantizeScale(F()) },
                "sharpen" => sw with { Sharpen = Math.Clamp(F(), 0f, 1f) },
                _ => throw new ArgumentException($"--postfx: unknown item {item}"),
            };
        }
        return sw;
    }
}
