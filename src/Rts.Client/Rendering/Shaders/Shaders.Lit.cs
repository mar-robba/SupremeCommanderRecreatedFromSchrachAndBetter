namespace Rts.Client.Rendering;

/// <summary>
/// (V3) The shared lighting chunk of the lit unit, wreck, status and submerged shaders (include <c>skylight</c>, after
/// <c>common</c>): the biome's sky light of <see cref="Materials.SkyLightGpu"/> (SH9 irradiance, prefiltered sky
/// cube), the PBR-lite sun lobe and the material kind of a vertex colour (<see cref="Materials.UnitMaterials.KindOf"/>).
/// The sun direction and colour come from <see cref="Atmosphere.Apply"/> (one place, per biome, every frame).
/// </summary>
public static partial class Shaders
{
    public const string SkyLightFs = """
        uniform vec3 skySh[9];       // irradiance / pi, SH9 (SkyLight.ToIrradiance)
        uniform samplerCube skyCube; // prefiltered sky radiance, mip = roughness * 5
        uniform float skyCubeOn;
        uniform float skyLightOn;    // unit materials on: the lit unit / wreck / status shaders use the sky light
        vec3 skyIrradiance(vec3 n) {
            vec3 c = skySh[0] * 0.282095
                + 0.488603 * (skySh[1] * n.y + skySh[2] * n.z + skySh[3] * n.x)
                + 1.092548 * (skySh[4] * (n.x * n.y) + skySh[5] * (n.y * n.z) + skySh[7] * (n.x * n.z))
                + skySh[6] * (0.315392 * (3.0 * n.z * n.z - 1.0)) + skySh[8] * (0.546274 * (n.x * n.x - n.y * n.y));
            return max(c, vec3(0.0));
        }
        vec3 skySpecular(vec3 r, float rough) {
            return skyCubeOn > 0.5 ? textureLod(skyCube, r, rough * 5.0).rgb : skyIrradiance(r);
        }
        // Ambient of the lit shaders: the sky light with unit materials on, the old two-colour hemisphere off.
        vec3 skyAmbient(vec3 n) {
            return skyLightOn > 0.5 ? skyIrradiance(n) : mix(groundAmb, skyAmb, n.y * 0.5 + 0.5);
        }
        // PBR-lite sun lobe (Karis 2013): GGX distribution, Schlick-Smith visibility, Schlick Fresnel; times N.L.
        vec3 ggxSun(vec3 n, vec3 V, vec3 L, vec3 F0, float rough) {
            vec3 H = normalize(L + V);
            float ndl = max(dot(n, L), 0.0), ndv = max(dot(n, V), 1e-3), ndh = max(dot(n, H), 0.0), vdh = max(dot(V, H), 0.0);
            float a = max(rough * rough, 0.002), a2 = a * a;
            float dd = ndh * ndh * (a2 - 1.0) + 1.0;
            float k = (rough + 1.0) * (rough + 1.0) * 0.125;
            float vis = 1.0 / ((ndl * (1.0 - k) + k) * (ndv * (1.0 - k) + k));
            vec3 F = F0 + (1.0 - F0) * pow(1.0 - vdh, 5.0);
            return (a2 / (3.14159265 * dd * dd)) * vis * 0.25 * ndl * F;
        }
        // Material kind of a vertex colour (UnitMaterials.KindOf): 0 metal, 1 dark metal, 2 team, 3 glow, 4 glass, 5 tread.
        int materialKind(vec4 c) {
            float a = c.a * 255.0;
            if (a < 64.0) return 2;
            if (a < 192.0) return 3;
            if (abs(a - 200.0) < 4.0) return 1;
            if (abs(a - 210.0) < 4.0) return 4;
            if (abs(a - 220.0) < 4.0) return 5;
            return dot(c.rgb, vec3(0.3, 0.59, 0.11)) * 255.0 < 62.0 ? 1 : 0;
        }
        """;
}
