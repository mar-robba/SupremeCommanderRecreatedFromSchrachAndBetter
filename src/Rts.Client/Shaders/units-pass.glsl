// What the shaders of UnitPass are given, and the corner that the card asks for. The C# twin: UnitPass.UnitsParameters.
#include "units.glsl"
#include "sun.glsl"
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Armies { vec4 colors[]; };
layout(push_constant) uniform UnitsParameters {
    View view;
    Sun sun;
    UnitRows before;
    UnitRows now;
    UnitRows ofFrame; // none until there are units without a slot
    UnitEntries seen;
    ModelRows models;
    UnitVertices vertices;
    Armies armies;
    uvec2 shadow; // number of the shadow map and of its sampler
    float time;
    uint unused;
};
