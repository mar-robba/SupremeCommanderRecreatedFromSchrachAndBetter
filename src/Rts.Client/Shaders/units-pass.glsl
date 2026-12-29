// What the shaders of UnitPass are given, and the corner that the card asks for. The C# twin: UnitPass.UnitsParameters.
#extension GL_EXT_buffer_reference_uvec2 : require
#include "units.glsl"
#include "sun.glsl"
#include "fog.glsl"
#include "sky.glsl"
#include "lights.glsl"
#include "unit-materials.glsl"
#include "cad-material.glsl"
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Armies { vec4 colors[]; };
const uint WithPatterns = 1, WithSurfaces = 2; // looks
layout(push_constant) uniform UnitsParameters {
    uvec2 frame; // View, Sun, Fog and Sky, one behind the other: one address instead of four leaves room here
    UnitRows before;
    UnitRows now;
    UnitRows ofFrame; // none until there are units without a slot
    BoneRows bones; // of those rows; none until a part moves
    UnitEntries seen;
    ModelRows models;
    UnitVertices vertices;
    SkinVertices skins; // from here on only in the picture, not for the sun's shadow
    Armies armies;
    MaterialBlock materials;
    Lights lights;
    CadMaterials cadMaterials; // of the textured CAD models; none until one is here
    uint shadowMap; // its number, 0 = no shadows, and that of its sampler
    uint shadowSampler;
    float time; // for the shadow too
    float shown; // below 1 the units fade out, pixel by pixel (units-fading.frag)
    float emissive; // how much brighter than its color a light is
    uint looks;
};
// Where the others begin: the sizes of the C# structs (UnitPassTests compares).
const uint SunAt = 96, FogAt = 336, SkyAt = 384;
uvec2 InFrame(uint at) {
    uint carry, low = uaddCarry(frame.x, at, carry);
    return uvec2(low, frame.y + carry);
}
View view = View(frame);
Sun sun = Sun(InFrame(SunAt));
Fog fog = Fog(InFrame(FogAt));
Sky sky = Sky(InFrame(SkyAt));
