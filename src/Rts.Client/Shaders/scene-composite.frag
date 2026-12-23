#version 460
#extension GL_GOOGLE_include_directive : require
// The world into the picture of the frame: the formulas of Shaders.PostFx.cs, with the grading calculated in place of a table (PostFxMath.ApplyGrade).
#include "table.glsl"
layout(push_constant) uniform CompositeParameters {
    vec4 lift, gamma, gain; // gamma: 1 / that of the grade
    vec2 texel;             // 1 / the size of the picture
    vec2 part;              // of the picture that the scene fills: below 1 with a render scale
    uint picture, bloom, smoothing;
    uint mode;              // 0 as it is, 1 soft edges (no samples), 2 enlarged
    float exposure, bloomStrength, sharpen, saturation;
};
layout(location = 0) in vec2 place;
layout(location = 0) out vec4 result;

float Luma(vec3 c) { return dot(min(c, vec3(1)), vec3(0.299, 0.587, 0.114)); }

// Never beyond the part that was drawn in this frame.
vec3 At(vec2 p) { return textureLod(FromTable(picture, smoothing), clamp(p, texel * 0.5, part - texel * 0.5), 0).rgb; }

// Edge-aware: bilinear, pulled towards the nearest texel across strong edges, then sharpened within the neighbours' range.
vec3 Enlarged(vec2 p) {
    vec2 t = p / texel - 0.5, f = fract(t), base = (floor(t) + 0.5) * texel;
    vec3 a = At(base), b = At(base + vec2(texel.x, 0)), c = At(base + vec2(0, texel.y)), d = At(base + texel);
    float la = Luma(a), lb = Luma(b), lc = Luma(c), ld = Luma(d);
    float edge = clamp((max(max(la, lb), max(lc, ld)) - min(min(la, lb), min(lc, ld))) * 4, 0, 1);
    vec2 g = mix(f, smoothstep(0, 1, f), edge);
    vec3 middle = mix(mix(a, b, g.x), mix(c, d, g.x), g.y);
    vec3 n = At(p + vec2(0, texel.y)), s = At(p - vec2(0, texel.y)), e = At(p + vec2(texel.x, 0)), w = At(p - vec2(texel.x, 0));
    vec3 low = min(min(n, s), min(e, w)), high = max(max(n, s), max(e, w));
    vec3 room = clamp(min(low, 2 - high) / max(high, vec3(1e-3)), 0, 1);
    float k = -sharpen * 0.2 * sqrt(Luma(room));
    return clamp((middle + (n + s + e + w) * k) / (1 + 4 * k), low, high + 0.001);
}

// Half a texel across the edge that the four neighbours show.
vec3 SoftEdges(vec2 p) {
    vec3 c = At(p);
    float here = Luma(c), n = Luma(At(p + vec2(0, texel.y))), s = Luma(At(p - vec2(0, texel.y))), e = Luma(At(p + vec2(texel.x, 0))), w = Luma(At(p - vec2(texel.x, 0)));
    float high = max(here, max(max(n, s), max(e, w))), low = min(here, min(min(n, s), min(e, w))), range = high - low;
    if (range < max(0.0312, high * 0.125)) return c;
    bool flat_ = abs(n + s - 2 * here) >= abs(e + w - 2 * here);
    float one = flat_ ? n : e, other = flat_ ? s : w;
    vec2 across = flat_ ? vec2(0, texel.y) : vec2(texel.x, 0);
    if (abs(other - here) > abs(one - here)) across = -across;
    float blend = smoothstep(0, 1, clamp(abs((n + s + e + w) * 0.25 - here) / range, 0, 1));
    return mix(c, At(p + across * 0.5), blend * blend * 0.75 + 0.25 * step(0.25, range));
}

// Nothing changes up to the knee, so colors stay as they were chosen; then a shoulder on the strongest channel, the hue kept; far above 1 turns white.
vec3 ToneMap(vec3 c) {
    const float knee = 0.9;
    float m = max(c.r, max(c.g, c.b));
    if (m <= knee) return c;
    float t = (m - knee) / (1 - knee), f = knee + (1 - knee) * t / (1 + t), hot = clamp((m - 1) * 0.125, 0, 1);
    return mix(c * (f / m), vec3(f), hot * hot);
}

vec3 Graded(vec3 c) {
    c = clamp(mix(vec3(dot(c, vec3(0.2126, 0.7152, 0.0722))), c, saturation), 0, 1);
    return pow(clamp(c * gain.rgb + lift.rgb * (1 - c), 0, 1), gamma.rgb);
}

void main() {
    vec2 p = place * part;
    vec3 seen = mode == 2 ? Enlarged(p) : mode == 1 ? SoftEdges(p) : texelFetch(FromTable(picture, smoothing), ivec2(gl_FragCoord.xy), 0).rgb;
    vec3 light = pow(max(seen, vec3(0)), vec3(2.2)) * exposure;
    if (bloom != 0) light += textureLod(FromTable(bloom, smoothing), min(p, part - texel), 0).rgb * bloomStrength; // half as large: its last texel ends there
    vec3 c = Graded(pow(ToneMap(light), vec3(1 / 2.2)));
    vec3 h = fract(gl_FragCoord.xyx * 0.1031);
    h += dot(h, h.yzx + 33.33);
    result = vec4(c + (fract((h.x + h.y) * h.z) - 0.5) / 255, 1);
}
