using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>GLSL 330 shader sources and lazy loaders (one partial file per area; shared chunks for <see cref="ShaderSource"/> includes here).</summary>
public static unsafe partial class Shaders
{
    // ------------------------------------------------------------------ shared GLSL

    public const string CommonFs = """
        uniform vec3 sunDir;
        uniform vec3 sunColor;
        uniform vec3 skyAmb;
        uniform vec3 groundAmb;
        uniform vec3 fogColor;
        uniform vec2 fogRange;
        uniform vec3 camPos;
        uniform float time;
        uniform float emissive; // (V1) PostFx.Emissive under the HDR pipeline, unset / off = 1
        float emis() { return max(emissive, 1.0); }

        vec3 applyFog(vec3 c, vec3 wpos) {
            float d = length(wpos - camPos);
            float f = clamp((d - fogRange.x) / max(1.0, fogRange.y - fogRange.x), 0.0, 1.0);
            return mix(c, fogColor, f * f * (3.0 - 2.0 * f) * 0.92);
        }
        float hash12(vec2 p) {
            vec3 p3 = fract(vec3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return fract((p3.x + p3.y) * p3.z);
        }
        float vnoise(vec2 p) {
            vec2 i = floor(p), f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash12(i), hash12(i + vec2(1.0, 0.0)), u.x),
                       mix(hash12(i + vec2(0.0, 1.0)), hash12(i + vec2(1.0, 1.0)), u.x), u.y);
        }
        float fbm(vec2 p) {
            float a = 0.5, s = 0.0;
            for (int i = 0; i < 4; i++) { s += a * vnoise(p); p = p * 2.03 + vec2(17.1, 9.7); a *= 0.5; }
            return s;
        }
        float bayer4(vec2 p) {
            ivec2 i = ivec2(mod(p, 4.0));
            int idx = i.x + i.y * 4;
            float m[16] = float[16](0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0);
            return (m[idx] + 0.5) / 16.0;
        }
        """;

    /// <summary>Shadow-map lookup (5-tap PCF). Requires uniforms shadowMap, shadowVP, shadowOn.</summary>
    public const string ShadowFs = """
        uniform sampler2D shadowMap;
        uniform mat4 shadowVP;
        uniform float shadowOn;
        uniform float shadowTexel;
        float shadowFactor(vec3 wpos, vec3 n) {
            if (shadowOn < 0.5) return 1.0;
            vec4 lp = shadowVP * vec4(wpos + n * 0.06, 1.0);
            vec3 p = lp.xyz / lp.w * 0.5 + 0.5;
            if (p.x <= 0.0 || p.x >= 1.0 || p.y <= 0.0 || p.y >= 1.0 || p.z >= 1.0) return 1.0;
            float bias = 0.0015;
            float s = 0.0;
            vec2 o = vec2(shadowTexel);
            s += step(p.z - bias, texture(shadowMap, p.xy).r);
            s += step(p.z - bias, texture(shadowMap, p.xy + vec2(o.x, 0.0)).r);
            s += step(p.z - bias, texture(shadowMap, p.xy - vec2(o.x, 0.0)).r);
            s += step(p.z - bias, texture(shadowMap, p.xy + vec2(0.0, o.y)).r);
            s += step(p.z - bias, texture(shadowMap, p.xy - vec2(0.0, o.y)).r);
            return s / 5.0;
        }
        """;

    /// <summary>
    /// Fog of war (see <see cref="FogRenderer"/>): explored/vision grid textures of the previous and current tick
    /// (0 unexplored, 0.5 explored, 1 in vision), blended by the interpolation alpha and softened with a 5-tap filter.
    /// Requires uniforms fogPrev, fogCur, fogOn, fogAlpha, fogScale, fogTexel (FogRenderer.Bind).
    /// </summary>
    public const string FogOfWarFs = """
        uniform sampler2D fogPrev;
        uniform sampler2D fogCur;
        uniform float fogOn;
        uniform float fogAlpha;
        uniform vec2 fogScale;
        uniform vec2 fogTexel;
        float fogSample(vec2 uv) { return mix(texture(fogPrev, uv).r, texture(fogCur, uv).r, fogAlpha); }
        float fogVisibility(vec2 xz) {
            if (fogOn < 0.5) return 1.0;
            vec2 uv = xz * fogScale;
            vec2 o = fogTexel * 0.75;
            return fogSample(uv) * 0.4
                 + (fogSample(uv + o) + fogSample(uv - o) + fogSample(uv + vec2(o.x, -o.y)) + fogSample(uv + vec2(-o.x, o.y))) * 0.15;
        }
        vec3 applyFogOfWar(vec3 c, vec2 xz) {
            float v = fogVisibility(xz);
            if (v > 0.995) return c;
            float explored = smoothstep(0.04, 0.5, v);
            float vis = smoothstep(0.52, 0.98, v);
            float lum = dot(c, vec3(0.299, 0.587, 0.114));
            vec3 dim = mix(vec3(lum), c, 0.4) * 0.5 + vec3(0.0, 0.006, 0.018);
            vec3 dark = vec3(lum) * 0.2 + vec3(0.014, 0.018, 0.03);
            return mix(mix(dark, dim, explored), c, vis);
        }
        """;
}
