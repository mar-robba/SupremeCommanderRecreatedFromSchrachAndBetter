#version 460
#extension GL_GOOGLE_include_directive : require
// Mass: a dark plate with a green frame and a green heart that beats. Hydrocarbon: a dark well with a yellow ring. Not lit and not dimmed by
// the fog of war: they are signs. With few pixels the plate has no frame, only its heart, and the ring is wider and has a dark rim: on sand
// yellow alone is not seen.
#include "view.glsl"
#include "fog.glsl"
#include "ground.glsl"
#include "world.glsl"
#include "deposits.glsl"
layout(location = 0) in vec3 fromCamera;
layout(location = 1) in vec2 inside;
layout(location = 2) flat in uint kind;
layout(location = 3) flat in float across;
layout(location = 4) flat in float beat;
layout(location = 0) out vec4 result;
// 0 below the edge, 1 above it, over the width of a pixel.
float Over(float edge, float at) { return clamp((at - edge) * across * 0.5 + 0.5, 0, 1); }
const vec3 Green = vec3(0.35, 0.86, 0.47);
void main() {
    float large = smoothstep(8, 20, across);
    vec3 c;
    if (kind == 0) {
        float at = max(abs(inside.x), abs(inside.y));
        c = mix(mix(Green, vec3(0.2, 0.44 + 0.46 * beat, 0.31), large), vec3(0.14, 0.17, 0.15), Over(0.63, at));
        c = mix(c, Green, Over(0.87, at) * large);
    } else {
        float at = length(inside);
        c = mix(vec3(0.27, 0.24, 0.12), vec3(0.12, 0.12, 0.125), Over(0.45, at));
        c = mix(c, vec3(0.9, 0.7, 0.2), Over(mix(0.4, 0.86, large), at));
        c = mix(c, vec3(0.1, 0.09, 0.07), Over(0.8, at) * (1 - large));
    }
    result = ToWorld(InHaze(fog, c, fromCamera));
}
