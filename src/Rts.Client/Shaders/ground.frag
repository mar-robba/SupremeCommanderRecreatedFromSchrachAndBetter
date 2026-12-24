#version 460
#extension GL_GOOGLE_include_directive : require
// Layers near the camera, the baked color of the map far away; sun, sky, haze: the formulas of Shaders.Strata.cs.
#include "view.glsl"
#include "sun.glsl"
#include "fog.glsl"
#include "sky.glsl"
#include "lights.glsl"
#include "ground.glsl"
#include "world.glsl"
layout(push_constant) uniform GroundParameters {
    View view; Sun sun; Fog fog; Sky sky; Lights lights; Ground ground; GroundCorners corners; GroundPieces pieces;
    uint shadowMap, shadowSampler;
};
layout(location = 0) in vec3 fromCamera;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec2 openAndLit;
layout(location = 0) out vec4 result;
void main() {
    vec3 onMap = OnMap(view, fromCamera), n = normalize(normal), stepX = dFdx(fromCamera), stepY = dFdy(fromCamera);
    float h = onMap.y - ground.waterLevel;
    vec3 c = texture(FromTable(ground.far, ground.smoothing), onMap.xz / ground.mapSize).rgb, bent = n;
    float close = 1 - smoothstep(ground.near * 0.6, ground.near, length(fromCamera)), rough = 1;
    vec2 macro = vec2(0.5);
    if (close > 0) {
        Surface s = GroundAt(ground, onMap, n, stepX, stepY);
        c = mix(c, s.color, close);
        bent = normalize(n + s.normal * close);
        rough = mix(1, s.rough, close);
        macro = s.macro;
    }
    c *= openAndLit.x;
    float shadow = min(SunShadow(sun, uvec2(shadowMap, shadowSampler), fromCamera, n), mix(1, openAndLit.y, ground.ownShadow)) * SunThroughClouds(sky, onMap.xz);
    vec3 light = c * (SkyLight(sun, bent) * 0.95 + sun.color.rgb * max(dot(bent, sun.direction.xyz), 0) * mix(0.45, 1, shadow));
    light += c * LightsOn(lights, onMap, bent);
    light += c * sun.color.rgb * (Caustics(sky, onMap.xz, -h) * 0.6 * shadow);
    float gloss = 1 - rough;
    light += sun.color.rgb * (gloss * gloss * 0.35 * shadow) * pow(max(dot(bent, normalize(sun.direction.xyz - normalize(fromCamera))), 0), mix(8, 60, gloss));
    if (ground.shoreGlow.rgb != vec3(0)) light += ground.shoreGlow.rgb * (1 - smoothstep(-0.3, 1, h + (macro.y - 0.5) * 0.8)) * (0.8 + 0.2 * sin(ground.time * 0.9 + macro.x * 9));
    light = InFogOfWar(fog, light, onMap.xz);
    result = ToWorld(InHaze(fog, light, fromCamera));
}
