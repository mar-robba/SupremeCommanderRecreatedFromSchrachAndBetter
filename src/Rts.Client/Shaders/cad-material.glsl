// (TX1) A material of a CAD model, read per pixel: the table; cad-read.glsl reads it. The C# twin: CadMaterialRow.
#ifndef CAD_MATERIAL_GLSL
#define CAD_MATERIAL_GLSL
struct CadMaterialRow {
    vec4 base;
    vec4 emissive; // w: the strength of the normal map
    uint baseMap;
    uint normalMap;
    uint ormMap;
    uint glowMap;
    float rough;
    float metal;
    uint smoothing;
    uint unused;
};
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer CadMaterials { CadMaterialRow rows[]; };
const uint NoMap = 0xffffffffu;

// The material of a corner's skin word: its number above an empty lower half. 0 = none.
uint CadMaterialOf(uint skin) { return (skin & 0xffffu) == 0 ? skin >> 16 : 0u; }
#endif
