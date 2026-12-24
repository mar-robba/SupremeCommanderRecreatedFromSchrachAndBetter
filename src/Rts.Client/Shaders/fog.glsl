// Haze of the distance and fog of war: the formulas of Shaders.Common.cs. The C# twin: FrameData.cs.
#ifndef FOG_GLSL
#define FOG_GLSL
#extension GL_EXT_buffer_reference : require
#include "table.glsl"
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Fog {
    vec3 hazeColor;
    float hazeFrom;    // map units from the camera
    float hazeTo;
    float part;        // between the grids of two ticks, 0 to 1
    vec2 gridsPerUnit; // 1 / the size of the map that a grid covers
    uint before;       // the grid of a tick: 0 unexplored, 0.5 explored, 1 in sight; number 0 = no fog of war
    uint now;
    uint smoothing;
    uint unused;
};

vec3 InHaze(Fog fog, vec3 color, vec3 fromCamera) {
    float f = clamp((length(fromCamera) - fog.hazeFrom) / max(1, fog.hazeTo - fog.hazeFrom), 0, 1);
    return mix(color, fog.hazeColor, f * f * (3 - 2 * f) * 0.92);
}

float FogOfWarAt(Fog fog, vec2 uv) {
    return mix(textureLod(FromTable(fog.before, fog.smoothing), uv, 0).r, textureLod(FromTable(fog.now, fog.smoothing), uv, 0).r, fog.part);
}

// 0 unexplored to 1 in sight, softened over the neighbouring cells. onMap: x and z.
float Visibility(Fog fog, vec2 onMap) {
    if (fog.before == 0) return 1;
    vec2 uv = onMap * fog.gridsPerUnit, o = 0.75 / vec2(textureSize(FromTable(fog.now, fog.smoothing), 0));
    return FogOfWarAt(fog, uv) * 0.4
        + (FogOfWarAt(fog, uv + o) + FogOfWarAt(fog, uv - o) + FogOfWarAt(fog, uv + vec2(o.x, -o.y)) + FogOfWarAt(fog, uv + vec2(-o.x, o.y))) * 0.15;
}

vec3 InFogOfWar(Fog fog, vec3 color, vec2 onMap) {
    float v = Visibility(fog, onMap);
    if (v > 0.995) return color;
    float explored = smoothstep(0.04, 0.5, v), seen = smoothstep(0.52, 0.98, v);
    float gray = dot(color, vec3(0.299, 0.587, 0.114));
    vec3 dim = mix(vec3(gray), color, 0.4) * 0.5 + vec3(0, 0.006, 0.018);
    vec3 dark = vec3(gray) * 0.2 + vec3(0.014, 0.018, 0.03);
    return mix(mix(dark, dim, explored), color, seen);
}
#endif
