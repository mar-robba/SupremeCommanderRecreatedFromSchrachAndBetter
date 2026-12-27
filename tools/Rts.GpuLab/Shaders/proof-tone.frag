#version 460
#extension GL_GOOGLE_include_directive : require
// The tone map of today's game (Shaders.PostFx.cs, CompositeFs), without bloom, grading and dither.
#include "table.glsl"
layout(push_constant) uniform ToneParameters { uint picture; uint smoothing; float exposure; };
layout(location = 0) out vec4 result;
vec3 Tonemap(vec3 c) {
    const float k = 0.9;
    float m = max(c.r, max(c.g, c.b));
    if (m <= k) return c;
    float t = (m - k) / (1 - k), f = k + (1 - k) * t / (1 + t), hot = clamp((m - 1) * 0.125, 0, 1);
    return mix(c * (f / m), vec3(f), hot * hot);
}
void main() {
    vec3 c = texelFetch(FromTable(picture, smoothing), ivec2(gl_FragCoord.xy), 0).rgb;
    c = pow(Tonemap(pow(max(c, vec3(0)), vec3(2.2)) * exposure), vec3(1 / 2.2));
    result = vec4(mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), greaterThan(c, vec3(0.04045))), 1); // an sRGB target encodes once more
}
