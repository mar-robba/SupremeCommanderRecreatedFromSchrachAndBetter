#version 460
#extension GL_GOOGLE_include_directive : require
// Burnt metal: no color of an army, no lamp that shines, soot and rust in patches, thin cracks that glow while it is fresh, and gray the more of it is
// reclaimed.
#include "wrecks-draw.glsl"
#include "world.glsl"
layout(location = 0) in vec3 fromCamera;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec4 color;
layout(location = 3) in vec3 onModel;
layout(location = 4) flat in vec4 state;
layout(location = 5) flat in float clouds;
layout(location = 0) out vec4 result;
vec4 Mixed(vec2 at) { return Noises(sky, at) * 0.5 + Noises(sky, at * 2.03 + CloudStep) * 0.3 + Noises(sky, at * 4.1 - CloudStep) * 0.2; }
void main() {
    float random = state.x, ember = state.y;
    vec2 at = onModel.xz * 1.7 + vec2(41, 17) * random + onModel.y * 1.3;
    vec4 noise = Mixed(at), small = Mixed(at * 2.3 + 7);
    if (state.w < 0.999 && fract(52.9829189 * fract(dot(floor(gl_FragCoord.xy), vec2(0.06711056, 0.00583715)))) >= state.w) discard;
    vec3 n = normalize(normal), base = color.rgb;
    float tag = color.a * 255; // Mat, in MeshBuilder.cs
    if (tag < 64) base = vec3(0.30, 0.29, 0.28) * (color.r * 1.3);
    else if (tag < 192) base = vec3(0.07);
    base = mix(vec3(dot(base, vec3(0.3, 0.59, 0.11))), base, 0.3) * 0.62;
    float burnt = smoothstep(0.45, 0.66, noise.r);
    base = mix(base, vec3(0.05, 0.045, 0.04), burnt * 0.9);
    base = mix(base, vec3(0.225, 0.1275, 0.0675), smoothstep(0.58, 0.78, small.g) * 0.55);
    base = mix(vec3(0.16), base, 0.45 + 0.55 * state.z);

    float facing = max(dot(n, sun.direction.xyz), 0), lit = SunShadow(sun, uvec2(shadowMap, shadowSampler), fromCamera, n) * clouds;
    vec3 onMap = OnMap(view, fromCamera);
    vec3 c = base * (SkyLight(sun, n) * 0.95 + sun.color.rgb * (facing * mix(0.3, 0.95, lit)) + LightsOn(lights, onMap, n));
    c += sun.color.rgb * (pow(max(dot(n, normalize(sun.direction.xyz - normalize(fromCamera))), 0), 24) * 0.1 * facing * lit * (1 - burnt));
    if (ember > 0.001) {
        float cracks = smoothstep(0.88, 0.97, 1 - abs(small.b * 2 - 1)) * smoothstep(0.4, 0.6, noise.r);
        c += vec3(1, 0.36, 0.07) * (cracks * ember * (0.7 + 0.3 * sin(sky.time * 8 + onModel.x * 3.1 + onModel.z * 2.3)) * 2.2);
    }
    result = ToWorld(InHaze(fog, InFogOfWar(fog, c, onMap.xz), fromCamera));
}
