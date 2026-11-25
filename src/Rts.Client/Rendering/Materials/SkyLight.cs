using System.Numerics;

namespace Rts.Client.Rendering.Materials;

/// <summary>(V3) The lighting inputs of a biome's sky (<see cref="Atmosphere"/>: sun direction and colour, sky and
/// ground ambient).</summary>
public readonly record struct SkyParams(Vector3 SunDir, Vector3 SunColor, Vector3 SkyAmbient, Vector3 GroundAmbient);

/// <summary>
/// (V3) Sky light of the unit materials, pure (no GL; <see cref="SkyLightGpu"/> uploads it): an analytic sky radiance
/// per biome (zenith → horizon → ground gradient from the biome's ambients, plus the sun's aureole), its diffuse
/// irradiance as nine spherical-harmonic coefficients (Ramamoorthi &amp; Hanrahan 2001; pre-convolved with the cosine
/// lobe and divided by π, so a constant sky of radiance L gives exactly L) and a prefiltered cube of
/// <see cref="CubeSize"/>² × 6 faces with <see cref="CubeLevels"/> mips, level k = roughness k / (levels - 1): the
/// gradient blends into the irradiance and the aureole's power lobe widens by the GGX lobe's equivalent power.
/// </summary>
public static class SkyLight
{
    public const int CubeSize = 32, CubeLevels = 6;

    /// <summary>Sky radiance in direction <paramref name="d"/> (unit vector, y up). The direct sun is not in it (the
    /// shaders add it), only its aureole.</summary>
    public static Vector3 Radiance(in SkyParams p, Vector3 d)
    {
        Vector3 zenith = p.SkyAmbient * 1.12f, horizon = Vector3.Lerp(p.SkyAmbient, p.GroundAmbient, 0.3f) * 1.08f;
        Vector3 ground = p.GroundAmbient * 0.92f;
        var c = d.Y >= 0 ? Vector3.Lerp(horizon, zenith, MathF.Sqrt(d.Y)) : Vector3.Lerp(horizon, ground, MathF.Sqrt(-d.Y));
        return c + Aureole(p, d, AureolePower);
    }

    private const float AureolePower = 6f, AureoleGain = 0.22f;

    private static Vector3 Aureole(in SkyParams p, Vector3 d, float power)
    {
        float c = Vector3.Dot(d, Vector3.Normalize(p.SunDir));
        // A normalised power lobe keeps its energy as it widens: amplitude (power + 1) / (AureolePower + 1).
        return c <= 0 ? Vector3.Zero : p.SunColor * (AureoleGain * (power + 1f) / (AureolePower + 1f) * MathF.Pow(c, power));
    }

    /// <summary>The nine real SH basis values of direction <paramref name="d"/>.</summary>
    public static void Basis(Vector3 d, Span<float> y)
    {
        y[0] = 0.282095f;
        y[1] = 0.488603f * d.Y; y[2] = 0.488603f * d.Z; y[3] = 0.488603f * d.X;
        y[4] = 1.092548f * d.X * d.Y; y[5] = 1.092548f * d.Y * d.Z; y[6] = 0.315392f * (3f * d.Z * d.Z - 1f);
        y[7] = 1.092548f * d.X * d.Z; y[8] = 0.546274f * (d.X * d.X - d.Y * d.Y);
    }

    /// <summary>Projects a radiance function onto SH9 (a <paramref name="res"/> × res/2 latitude-longitude grid).</summary>
    public static Vector3[] Project(Func<Vector3, Vector3> radiance, int res = 64)
    {
        var l = new Vector3[9];
        Span<float> y = stackalloc float[9];
        int rows = res / 2;
        float dPhi = 2f * MathF.PI / res, dTheta = MathF.PI / rows;
        for (int j = 0; j < rows; j++)
        {
            float th = (j + 0.5f) * dTheta, st = MathF.Sin(th), w = st * dTheta * dPhi;
            for (int i = 0; i < res; i++)
            {
                float ph = (i + 0.5f) * dPhi;
                var d = new Vector3(st * MathF.Cos(ph), MathF.Cos(th), st * MathF.Sin(ph));
                var c = radiance(d) * w;
                Basis(d, y);
                for (int k = 0; k < 9; k++) l[k] += c * y[k];
            }
        }
        return l;
    }

    /// <summary>SH9 radiance → irradiance / π coefficients (cosine lobe: A0 = π, A1 = 2π/3, A2 = π/4).</summary>
    public static Vector3[] ToIrradiance(Vector3[] l)
    {
        var e = new Vector3[9];
        for (int k = 0; k < 9; k++) e[k] = l[k] * (k == 0 ? 1f : k < 4 ? 2f / 3f : 0.25f);
        return e;
    }

    /// <summary>Irradiance / π of normal <paramref name="n"/> from <see cref="ToIrradiance"/> coefficients (the
    /// shaders' <c>skyIrradiance</c> computes the same sum).</summary>
    public static Vector3 Eval(Vector3[] e, Vector3 n)
    {
        Span<float> y = stackalloc float[9];
        Basis(n, y);
        var c = Vector3.Zero;
        for (int k = 0; k < 9; k++) c += e[k] * y[k];
        return Vector3.Max(c, Vector3.Zero);
    }

    /// <summary>The biome's irradiance coefficients.</summary>
    public static Vector3[] Irradiance(SkyParams p) => ToIrradiance(Project(d => Radiance(p, d)));

    /// <summary>Prefiltered radiance around reflection direction <paramref name="r"/> for GGX roughness
    /// <paramref name="rough"/> (0 mirror .. 1 diffuse).</summary>
    public static Vector3 Prefiltered(in SkyParams p, Vector3[] irr, Vector3 r, float rough)
    {
        var sharp = Radiance(p, r) - Aureole(p, r, AureolePower);
        float a = MathF.Max(rough * rough, 0.02f);
        float lobe = MathF.Max(2f / (a * a) - 2f, 0.5f) * 0.25f; // GGX → Blinn-Phong power, half-vector → reflection
        float power = AureolePower * lobe / (AureolePower + lobe);
        float blend = MathF.Min(1f, rough * rough * 1.6f);
        return Vector3.Lerp(sharp, Eval(irr, r), blend) + Aureole(p, r, power) * (1f - blend);
    }

    /// <summary>Direction of texel (<paramref name="i"/>, <paramref name="j"/>) of cube face <paramref name="face"/>
    /// (GL order +X -X +Y -Y +Z -Z; row j = t).</summary>
    public static Vector3 CubeDir(int face, int i, int j, int size)
    {
        float s = 2f * (i + 0.5f) / size - 1f, t = 2f * (j + 0.5f) / size - 1f;
        var d = face switch
        {
            0 => new Vector3(1, -t, -s),
            1 => new Vector3(-1, -t, s),
            2 => new Vector3(s, 1, t),
            3 => new Vector3(s, -1, -t),
            4 => new Vector3(s, -t, 1),
            _ => new Vector3(-s, -t, -1),
        };
        return Vector3.Normalize(d);
    }

    /// <summary>RGBA floats of every level and face: level-major, then face, then rows (GL upload order).</summary>
    public static float[] BuildCube(in SkyParams p, Vector3[] irr)
    {
        int total = 0;
        for (int lv = 0; lv < CubeLevels; lv++) { int s = CubeSize >> lv; total += 6 * s * s * 4; }
        var data = new float[total];
        int o = 0;
        for (int lv = 0; lv < CubeLevels; lv++)
        {
            int size = CubeSize >> lv;
            float rough = lv / (float)(CubeLevels - 1);
            for (int f = 0; f < 6; f++)
                for (int j = 0; j < size; j++)
                    for (int i = 0; i < size; i++)
                    {
                        var c = Prefiltered(p, irr, CubeDir(f, i, j, size), rough);
                        data[o++] = c.X; data[o++] = c.Y; data[o++] = c.Z; data[o++] = 1f;
                    }
        }
        return data;
    }
}
