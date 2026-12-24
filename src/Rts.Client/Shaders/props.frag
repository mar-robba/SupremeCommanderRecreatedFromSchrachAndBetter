#version 460
#extension GL_GOOGLE_include_directive : require
// Leaves let some light through, stone shines a little and carries what lies on it, what burned is black and has lost its leaves.
#include "props-draw.glsl"
#include "world.glsl"
layout(location = 0) in vec3 fromCamera;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec4 color;
layout(location = 3) in vec3 onModel;
layout(location = 4) flat in vec4 state;
layout(location = 0) out vec4 result;
const float Pattern[16] = float[16](0.5, 8.5, 2.5, 10.5, 12.5, 4.5, 14.5, 6.5, 3.5, 11.5, 1.5, 9.5, 15.5, 7.5, 13.5, 5.5);
void main() {
    if (fade < 0.999 && Pattern[(int(gl_FragCoord.y) & 3) * 4 + (int(gl_FragCoord.x) & 3)] >= fade * 16) discard;
    bool leaf = color.a > 0.75, stone = color.a < 0.25;
    float random = state.x, glow = state.y, charred = state.z;
    vec2 at = onModel.xz * 2.1 + onModel.y * 1.7 + random * 37;
    vec4 noise = Noises(sky, at) * 0.5 + Noises(sky, at * 2.03 + CloudStep) * 0.3 + Noises(sky, at * 4.1 - CloudStep) * 0.2; // four that do not follow each other
    if (leaf && charred > 0.35 && noise.r < (charred - 0.35) * 1.2) discard;
    vec3 n = normalize(normal), base = color.rgb;
    if (leaf) base *= 0.82 + 0.36 * random + (noise.r - 0.5) * 0.35;
    if (stone) base = mix(base * (0.85 + 0.3 * noise.r), moss, smoothstep(0.55, 0.9, n.y) * smoothstep(0.45, 0.7, noise.g) * mossAmount);
    base = mix(base, vec3(0.045, 0.04, 0.035), charred * (leaf ? 0.92 : 0.8));

    float facing = dot(n, sun.direction.xyz), lit = SunShadow(sun, uvec2(shadowMap, shadowSampler), fromCamera, n) * state.w;
    if (leaf) facing = facing * 0.6 + 0.4;
    float open = leaf ? 0.7 + 0.3 * clamp(onModel.y / 2.4, 0, 1) : 1; // less sky under the crown
    vec3 c = base * (SkyLight(sun, n) * (0.95 * open) + sun.color.rgb * (max(facing, 0) * mix(0.3, 0.95, lit)) + LightsOn(lights, OnMap(view, fromCamera), n));
    if (stone) {
        c += sun.color.rgb * (pow(max(dot(n, normalize(sun.direction.xyz - normalize(fromCamera))), 0), 18) * 0.06 * lit);
        c += rockGlow * (smoothstep(0.86, 0.97, 1 - abs(noise.b * 2 - 1)) * 1.4);
    }
    if (glow > 0.001) {
        float flicker = 0.65 + 0.35 * sin(sky.time * 9 + random * 40 + (onModel.x + onModel.z) * 3 + noise.r * 6);
        c += vec3(1, 0.38, 0.08) * ((leaf ? smoothstep(0.35, 0.75, noise.r) : smoothstep(0.6, 0.9, noise.r)) * glow * flicker * 1.8);
    }
    result = ToWorld(InHaze(fog, InFogOfWar(fog, c, OnMap(view, fromCamera).xz), fromCamera));
}
