#version 460
#extension GL_GOOGLE_include_directive : require
#include "stage.glsl"
layout(location = 0) in vec3 place;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec4 colour;
layout(location = 0) out vec4 seen;

float Lines(vec2 at, float width) {
    vec2 wide = fwidth(at) * width, away = abs(fract(at - 0.5) - 0.5), line = 1 - smoothstep(wide * 0.5, wide * 1.5, away);
    return max(line.x, line.y) * clamp(1 - max(wide.x, wide.y) * 2, 0, 1);
}

void main() {
    if (part == Flash || part == Streak) {
        seen = colour;
        return;
    }
    if (part != Model && part != Box) {
        vec3 ground = mix(vec3(0.60, 0.61, 0.60), vec3(0.47, 0.48, 0.49), 0.55 * Lines(place.xz / scene.grid, 0.6));
        ground = mix(ground, vec3(0.36, 0.38, 0.41), 0.65 * Lines(place.xz / (scene.grid * 5), 0.85));
        if (part == Shadow || part == BoxShadow) ground *= 0.58;
        seen = vec4(mix(ground, scene.back, smoothstep(2.0, 9.0, length(place.xz - scene.focus.xz) / scene.size)), 1);
        return;
    }
    float material = colour.a * 255; // Mat: team under 64, glow around 128, metal
    vec3 paint = colour.rgb;
    if (material < 64) paint *= vec3(0.30, 0.52, 0.86);
    vec3 n = normalize(normal), v = normalize(scene.eye - place);
    if (dot(n, v) < 0) n = -n;
    vec3 light = vec3(1, 0.97, 0.91) * max(dot(n, scene.sun), 0) * 0.95 + mix(vec3(0.34, 0.33, 0.32), vec3(0.55, 0.59, 0.66), n.y * 0.5 + 0.5);
    float gloss = pow(max(dot(n, normalize(scene.sun + v)), 0), 40) * 0.18;
    vec3 lit = material > 64 && material < 164 ? paint : sqrt(paint * paint * light * 1.25 + gloss);
    float health = part == Box ? scene.boxHealth : scene.health;
    vec3 outCol = lit * mix(vec3(0.62, 0.42, 0.36), vec3(1), health);
    if (part == Box) outCol = mix(outCol, scene.boxTint.rgb, scene.boxTint.a);
    seen = vec4(outCol, 1);
}
