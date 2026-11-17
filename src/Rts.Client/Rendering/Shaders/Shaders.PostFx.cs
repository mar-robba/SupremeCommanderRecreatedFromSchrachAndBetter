namespace Rts.Client.Rendering;

/// <summary>(V1) Frame pipeline passes of <see cref="PostFx"/>: a full-screen triangle (no vertex buffer), the bloom
/// prefilter / dual-filter down / up passes and the composite (tone map, grading, FXAA, upscale + sharpen).</summary>
public static partial class Shaders
{
    private const string FullscreenVs = """
        #version 330
        out vec2 uv;
        void main() {
            vec2 p = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2));
            uv = p;
            gl_Position = vec4(p * 2.0 - 1.0, 0.0, 1.0);
        }
        """;

    /// <summary>Scene (display-encoded) → linear × exposure, soft threshold, 4-tap box down to half resolution.</summary>
    private const string BloomPrefilterFs = """
        #version 330
        in vec2 uv;
        uniform sampler2D src;
        uniform vec2 texel;
        uniform float exposure;
        uniform float threshold;
        out vec4 finalColor;
        vec3 lin(vec2 p) { return pow(max(texture(src, p).rgb, vec3(0.0)), vec3(2.2)) * exposure; }
        vec3 cut(vec3 c) {
            float br = max(c.r, max(c.g, c.b));
            float knee = threshold * 0.5;
            float soft = clamp(br - threshold + knee, 0.0, 2.0 * knee);
            soft = soft * soft / (4.0 * knee + 1e-4);
            return c * max(soft, br - threshold) / max(br, 1e-4);
        }
        void main() {
            vec3 c = cut(lin(uv + vec2(-texel.x, -texel.y))) + cut(lin(uv + vec2(texel.x, -texel.y)))
                   + cut(lin(uv + vec2(-texel.x, texel.y))) + cut(lin(uv + vec2(texel.x, texel.y)));
            finalColor = vec4(min(c * 0.25, vec3(64.0)), 1.0);
        }
        """;

    /// <summary>Dual-filter (Kawase) downsample: centre ×4 + 4 diagonal taps.</summary>
    private const string BloomDownFs = """
        #version 330
        in vec2 uv;
        uniform sampler2D src;
        uniform vec2 texel;
        out vec4 finalColor;
        void main() {
            vec2 o = texel;
            vec3 c = texture(src, uv).rgb * 4.0
                   + texture(src, uv - o).rgb + texture(src, uv + o).rgb
                   + texture(src, uv + vec2(o.x, -o.y)).rgb + texture(src, uv - vec2(o.x, -o.y)).rgb;
            finalColor = vec4(c * 0.125, 1.0);
        }
        """;

    /// <summary>Dual-filter upsample (8 taps), added onto the next larger mip (additive blend).</summary>
    private const string BloomUpFs = """
        #version 330
        in vec2 uv;
        uniform sampler2D src;
        uniform vec2 texel;
        out vec4 finalColor;
        void main() {
            vec2 h = texel * 0.5;
            vec3 c = texture(src, uv + vec2(-h.x * 2.0, 0.0)).rgb + texture(src, uv + vec2(h.x * 2.0, 0.0)).rgb
                   + texture(src, uv + vec2(0.0, h.y * 2.0)).rgb + texture(src, uv + vec2(0.0, -h.y * 2.0)).rgb
                   + (texture(src, uv + vec2(-h.x, h.y)).rgb + texture(src, uv + vec2(h.x, h.y)).rgb
                    + texture(src, uv + vec2(h.x, -h.y)).rgb + texture(src, uv + vec2(-h.x, -h.y)).rgb) * 2.0;
            finalColor = vec4(c / 12.0, 1.0);
        }
        """;

    /// <summary>Composite into the window: upscale (edge-aware, + RCAS-style sharpen when scaled) or FXAA (no MSAA),
    /// decode → linear × exposure + bloom, highlight tone map, grading LUT, encode, dither.</summary>
    private const string CompositeFs = """
        #version 330
        in vec2 uv;
        uniform sampler2D src;
        uniform sampler2D bloomTex;
        uniform sampler3D lut;
        uniform vec2 texel;
        uniform float exposure;
        uniform float bloomStrength;
        uniform float useLut;
        uniform float useFxaa;
        uniform float scaled;
        uniform float sharpen;
        uniform float time;
        out vec4 finalColor;
        vec3 dec(vec3 c) { return pow(max(c, vec3(0.0)), vec3(2.2)); }
        float luma(vec3 c) { return dot(min(c, vec3(1.0)), vec3(0.299, 0.587, 0.114)); }
        // Highlight tone map (linear light): identity up to the knee, so colours tuned in LDR stay as tuned, then a
        // rational shoulder on the max channel (hue kept) toward white; values far above 1 (emissive) turn white-hot.
        vec3 tonemap(vec3 c) {
            const float k = 0.9;
            float m = max(c.r, max(c.g, c.b));
            if (m <= k) return c;
            float t = (m - k) / (1.0 - k);
            float f = k + (1.0 - k) * t / (1.0 + t);
            float hot = clamp((m - 1.0) * 0.125, 0.0, 1.0);
            return mix(c * (f / m), vec3(f), hot * hot);
        }
        vec3 fetch(vec2 p) { return texture(src, p).rgb; }
        // Edge-aware upscale (FSR1-like in spirit): bilinear, pulled toward the nearest texel across strong edges,
        // then a contrast-adaptive (RCAS-style) sharpen limited by the local min / max so it never rings.
        vec3 upscale(vec2 p) {
            vec2 tp = p / texel - 0.5;
            vec2 f = fract(tp);
            vec2 base = (floor(tp) + 0.5) * texel;
            vec3 a = fetch(base), b = fetch(base + vec2(texel.x, 0.0));
            vec3 c = fetch(base + vec2(0.0, texel.y)), d = fetch(base + texel);
            float la = luma(a), lb = luma(b), lc = luma(c), ld = luma(d);
            float edge = clamp((max(max(la, lb), max(lc, ld)) - min(min(la, lb), min(lc, ld))) * 4.0, 0.0, 1.0);
            vec2 g = mix(f, smoothstep(0.0, 1.0, f), edge);
            vec3 col = mix(mix(a, b, g.x), mix(c, d, g.x), g.y);
            vec3 n = fetch(p + vec2(0.0, texel.y)), s = fetch(p - vec2(0.0, texel.y));
            vec3 e = fetch(p + vec2(texel.x, 0.0)), w = fetch(p - vec2(texel.x, 0.0));
            vec3 mn = min(min(n, s), min(e, w)), mx = max(max(n, s), max(e, w));
            vec3 amp = clamp(min(mn, 2.0 - mx) / max(mx, vec3(1e-3)), 0.0, 1.0);
            float k = -sharpen * 0.2 * sqrt(luma(amp));
            vec3 sh = (col + (n + s + e + w) * k) / (1.0 + 4.0 * k);
            return clamp(sh, mn, mx + vec3(0.001)) * step(0.5, scaled) + col * (1.0 - step(0.5, scaled));
        }
        // FXAA-lite: luma edge detection on the 4 neighbours, blend half a texel across the edge.
        vec3 fxaa(vec2 p) {
            vec3 c = fetch(p);
            float lC = luma(c);
            float lN = luma(fetch(p + vec2(0.0, texel.y))), lS = luma(fetch(p - vec2(0.0, texel.y)));
            float lE = luma(fetch(p + vec2(texel.x, 0.0))), lW = luma(fetch(p - vec2(texel.x, 0.0)));
            float mx = max(lC, max(max(lN, lS), max(lE, lW))), mn = min(lC, min(min(lN, lS), min(lE, lW)));
            float range = mx - mn;
            if (range < max(0.0312, mx * 0.125)) return c;
            bool horiz = abs(lN + lS - 2.0 * lC) >= abs(lE + lW - 2.0 * lC);
            float g1 = horiz ? lN : lE, g2 = horiz ? lS : lW;
            vec2 step1 = horiz ? vec2(0.0, texel.y) : vec2(texel.x, 0.0);
            if (abs(g2 - lC) > abs(g1 - lC)) step1 = -step1;
            float blend = smoothstep(0.0, 1.0, clamp(abs((lN + lS + lE + lW) * 0.25 - lC) / range, 0.0, 1.0));
            return mix(c, fetch(p + step1 * 0.5), blend * blend * 0.75 + 0.25 * step(0.25, range));
        }
        void main() {
            vec3 enc = useFxaa > 0.5 ? fxaa(uv) : (scaled > 0.5 ? upscale(uv) : fetch(uv));
            vec3 c = dec(enc) * exposure + texture(bloomTex, uv).rgb * bloomStrength;
            c = pow(tonemap(c), vec3(1.0 / 2.2));
            if (useLut > 0.5) c = texture(lut, c * (15.0 / 16.0) + 0.5 / 16.0).rgb;
            vec3 p3 = fract(vec3(gl_FragCoord.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            c += (fract((p3.x + p3.y) * p3.z) - 0.5) / 255.0;
            finalColor = vec4(c, 1.0);
        }
        """;

    private static ShaderProgram? _bloomPrefilter, _bloomDown, _bloomUp, _composite;

    public static ShaderProgram BloomPrefilter => _bloomPrefilter ??= new ShaderProgram(FullscreenVs, BloomPrefilterFs);
    public static ShaderProgram BloomDown => _bloomDown ??= new ShaderProgram(FullscreenVs, BloomDownFs);
    public static ShaderProgram BloomUp => _bloomUp ??= new ShaderProgram(FullscreenVs, BloomUpFs);
    public static ShaderProgram Composite => _composite ??= new ShaderProgram(FullscreenVs, CompositeFs);
}
