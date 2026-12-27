// What the shaders of the proof scene share: a corner of the mesh and the parameters of a draw. The C# twins: ProofSample.cs.
#include "row.glsl"
#include "sun.glsl"
#include "fog.glsl"
struct ProofVertex { float x; float y; float z; uint normal; uint color; uint bone; };
struct ProofMatrix { vec4 x; vec4 y; vec4 z; vec4 tint; }; // from the model to the camera
layout(buffer_reference, std430, buffer_reference_align = 4) readonly buffer ProofVertices { ProofVertex vertices[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer ProofMatrices { ProofMatrix matrices[]; };
layout(push_constant) uniform ProofParameters {
    View view; Sun sun; Fog fog;
    UnitRows before; UnitRows now;
    ProofMatrices matrices; // instead of the two tables above, only for the measure of DV1
    ProofVertices corners;
    uint shadowMap; uint shadowSampler;
};
