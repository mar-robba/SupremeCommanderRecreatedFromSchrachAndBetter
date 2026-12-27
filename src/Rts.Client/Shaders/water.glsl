// The surface of the water, or lava, of a map. The C# twin: Rendering/Scene/WaterMap.cs.
#ifndef WATER_GLSL
#define WATER_GLSL
#extension GL_EXT_buffer_reference : require
#include "wake.glsl"
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Water {
    vec3 shallow; float level;
    vec3 deep; float glow;        // 1 = lava: glowing under a drifting crust, nearly opaque
    vec3 foam; float plain;       // 1 = the cheap water: no clouds in it, no waves that run to the shore, no wakes
    vec2 mapSize;
    vec2 shorePerUnit;            // map to the texture `shore`
    vec2 shoreFrom;
    float shoreRange;             // map units at the value 1
    uint shore, smoothing;
    float time;                   // of the game: the waves at the shore stand still with it
    WakeGrid wakes;
};
struct WaterTile { vec2 corner; vec2 size; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer WaterTiles { WaterTile rows[]; };
#endif
