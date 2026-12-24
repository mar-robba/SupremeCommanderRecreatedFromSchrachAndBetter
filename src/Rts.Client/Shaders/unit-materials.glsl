// What the surfaces of units are made of. The C# twin: UnitMaterialsData.cs, which says what each number is; made by UnitSkins.
#ifndef UNIT_MATERIALS_GLSL
#define UNIT_MATERIALS_GLSL
#extension GL_EXT_buffer_reference : require
#include "table.glsl"
const int MaxSkinLayers = 32, SurfaceKinds = 6, SurfaceClasses = 2 * SurfaceKinds;
// The texture of a layer: red how light it is, a full 1 = LightestSkin, its hollows darker; green and blue how steep it is along and down,
// 128 = flat; alpha its mask (mode says of what), in the layer of dirt the dirt.
const float LightestSkin = 1.4;
struct SkinLayer { uint pattern; float mode; float bump; float rivet; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer MaterialBlock {
    uint smoothing;
    uint wear;
    uint grime;
    float steepest;
    SkinLayer layers[MaxSkinLayers];
    vec4 surfaces[SurfaceClasses];
};
// What a face is made of, from the color of its corners (UnitMaterials.KindOf): 0 metal, 1 dark metal, 2 the army's color, 3 a light, 4 glass, 5 track.
uint SurfaceKind(uint color) {
    uint tag = color >> 24;
    if (tag < 64) return 2;
    if (tag < 192) return 3;
    if (tag == 200) return 1;
    if (tag == 210) return 4;
    if (tag == 220) return 5;
    return dot(unpackUnorm4x8(color).rgb * 255, vec3(0.3, 0.59, 0.11)) < 62 ? 1 : 0;
}
#endif
