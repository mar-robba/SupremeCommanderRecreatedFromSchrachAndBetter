#version 460
#extension GL_GOOGLE_include_directive : require
#include "proof.glsl"
layout(location = 0) in vec3 place;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec3 color;
layout(location = 0) out vec4 result;
void main() {
    vec3 n = normalize(normal);
    float shadow = SunShadow(sun, uvec2(shadowMap, shadowSampler), place, n);
    vec3 c = color * SunAndSky(sun, n, shadow) + SunGloss(sun, n, normalize(-place), vec3(0.04), 0.6) * shadow;
    result = vec4(InHaze(fog, c, place), 1);
}
