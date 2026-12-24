// What the shaders of UnitPass are given, and the corner that the card asks for. The C# twin: UnitPass.UnitsParameters.
#include "units.glsl"
#include "sun.glsl"
#include "fog.glsl"
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Armies { vec4 colors[]; };
layout(push_constant) uniform UnitsParameters {
    View view;
    Sun sun;
    Fog fog;
    UnitRows before;
    UnitRows now;
    UnitRows ofFrame; // none until there are units without a slot
    UnitEntries seen;
    ModelRows models;
    UnitVertices vertices;
    Armies armies;
    uint shadowMap; // its number, 0 = no shadows, and that of its sampler
    uint shadowSampler;
    float time;
    float shown; // below 1 the units fade out, pixel by pixel (units-fading.frag)
};
