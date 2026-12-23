#version 460
#extension GL_GOOGLE_include_directive : require
#include "view.glsl"
#include "sun.glsl"
#include "fog.glsl"
#include "world.glsl"
layout(push_constant) uniform BoxParameters { View view; Sun sun; Fog fog; uvec2 boxes; uint shadowMap, shadowSampler, fromSun; };
layout(location = 0) in vec3 fromCamera;
layout(location = 1) in vec3 normal;
layout(location = 0) out vec4 result;
void main() {
    vec3 n = normalize(normal), light = 0.7 * SunAndSky(sun, n, SunShadow(sun, uvec2(shadowMap, shadowSampler), fromCamera, n));
    result = ToWorld(InHaze(fog, InFogOfWar(fog, light, OnMap(view, fromCamera).xz), fromCamera));
}
