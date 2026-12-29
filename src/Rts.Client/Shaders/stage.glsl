// The CAD stage (--stage). The C# twins: StageVulkan.cs.
#extension GL_EXT_buffer_reference : require
#include "cad-material.glsl"
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer StageScene {
    mat4 toScreen; // of a place in metres: y down, depth 1 near and 0 far away
    vec3 eye;
    float size;    // the model's longest side
    vec3 focus;    // the model's place on the ground
    float grid;    // its step, metres
    vec3 sun;
    float health;
    vec3 back;
    float boxHealth;
    mat4 box;
    vec4 boxTint;
};
struct StageCorner { vec3 place; uint colour; vec3 normal; uint node; vec2 uv; uint material; uint unused; };
struct StageMarkData { mat4 place; vec4 colour; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer StageCorners { StageCorner rows[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer StagePlaces { mat4 rows[]; }; // of the nodes
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer StageMarks { StageMarkData rows[]; }; // balls, then streaks
layout(push_constant) uniform StageParameters { StageScene scene; StageCorners corners; StagePlaces places; StageMarks marks; uint part; uint firstStreak; CadMaterials cadMaterials; };
const uint Model = 0, Ground = 1, Shadow = 2, Flash = 3, Box = 4, BoxShadow = 5, Streak = 6;
