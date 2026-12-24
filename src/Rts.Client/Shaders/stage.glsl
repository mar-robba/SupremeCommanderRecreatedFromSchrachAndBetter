// The CAD stage (--stage). The C# twins: StageVulkan.cs.
#extension GL_EXT_buffer_reference : require
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer StageScene {
    mat4 toScreen; // of a place in metres: y down, depth 1 near and 0 far away
    vec3 eye;
    float size;    // the model's longest side
    vec3 focus;    // the model's place on the ground
    float grid;    // its step, metres
    vec3 sun;
    float health;
    vec3 back;
    float unused;
};
struct StageCorner { vec3 place; uint colour; vec3 normal; uint node; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer StageCorners { StageCorner rows[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer StagePlaces { mat4 rows[]; }; // of the nodes, then of the flashes
layout(push_constant) uniform StageParameters { StageScene scene; StageCorners corners; StagePlaces places; uint part; uint firstFlash; };
const uint Model = 0, Ground = 1, Shadow = 2, Flash = 3;
