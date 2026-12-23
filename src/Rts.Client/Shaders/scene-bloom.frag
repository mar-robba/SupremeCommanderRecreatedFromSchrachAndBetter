#version 460
#extension GL_GOOGLE_include_directive : require
// The glow round what is brighter than the screen can show, in linear light. From the world to half its size with only what is bright, then down
// level by level, then up again: each level is itself and the soft enlargement of the smaller one.
#include "table.glsl"
layout(push_constant) uniform BloomParameters {
    vec2 part;      // of the source that was drawn in this frame: below 1 with a render scale
    uint source, smoothing;
    uint same;      // on the way up: the level of this size from the way down
    uint way;       // 0 out of the world, 1 down, 2 up
    float exposure, threshold;
};
layout(location = 0) in vec2 place;
layout(location = 0) out vec4 result;

vec3 At(vec2 p, vec2 texel) { return textureLod(FromTable(source, smoothing), clamp(p, texel * 0.5, part - texel * 0.5), 0).rgb; }

// What is above the threshold, from three quarters of it on softly. From half of it on, sand at noon laid a veil over everything dark on it.
vec3 Bright(vec3 seen) {
    vec3 c = pow(max(seen, vec3(0)), vec3(2.2)) * exposure;
    float most = max(c.r, max(c.g, c.b)), knee = threshold * 0.25, soft = clamp(most - threshold + knee, 0, 2 * knee);
    return c * (max(soft * soft / (4 * knee), most - threshold) / max(most, 1e-4));
}

void main() {
    vec2 texel = 1 / vec2(textureSize(FromTable(source, smoothing), 0)), p = place * part, o = texel;
    vec3 c;
    if (way == 0) {
        c = (Bright(At(p - o, texel)) + Bright(At(p + o, texel)) + Bright(At(p + vec2(o.x, -o.y), texel)) + Bright(At(p + vec2(-o.x, o.y), texel))) / 4;
        c = min(c, vec3(64));
    } else if (way == 1) {
        c = (At(p, texel) * 4 + At(p - o, texel) + At(p + o, texel) + At(p + vec2(o.x, -o.y), texel) + At(p + vec2(-o.x, o.y), texel)) / 8;
    } else {
        vec2 h = o * 0.5;
        c = At(p - vec2(o.x, 0), texel) + At(p + vec2(o.x, 0), texel) + At(p - vec2(0, o.y), texel) + At(p + vec2(0, o.y), texel);
        c += 2 * (At(p - h, texel) + At(p + h, texel) + At(p + vec2(h.x, -h.y), texel) + At(p + vec2(-h.x, h.y), texel));
        c = c / 12 + texelFetch(FromTable(same, smoothing), ivec2(gl_FragCoord.xy), 0).rgb;
    }
    result = vec4(c, 1);
}
