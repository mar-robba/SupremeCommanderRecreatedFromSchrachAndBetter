// What the surfaces of units are made of. The C# twin: UnitMaterialsData.cs, which says what each number is; made by UnitSkins.
#ifndef UNIT_MATERIALS_GLSL
#define UNIT_MATERIALS_GLSL
#extension GL_EXT_buffer_reference : require
#include "table.glsl"
const int MaxSkinLayers = 32, SurfaceClasses = 12;
struct SkinLayer { uint texture_; float mode; float bump; float rivet; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Materials {
    uint smoothing;
    uint wear;
    uint grime;
    uint unused;
    SkinLayer layers[MaxSkinLayers];
    vec4 surfaces[SurfaceClasses];
};
#endif
