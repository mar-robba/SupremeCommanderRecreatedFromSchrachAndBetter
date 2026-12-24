#version 460
// A solid unit that is small in the picture (UnitSelection.SmallPixel). Its triangles are about as small as pixels: what a corner hands over is
// what costs most, so everything that does not need a pixel is settled here and packed into five places.
#include "units-pass.glsl"
#include "units-look.glsl"
layout(location = 0) out vec4 placeAndRough; // from the camera
layout(location = 1) out vec4 normalAndMetal; // metal below 0: a lamp, and how much of it still glows
layout(location = 2) out vec4 colorAndOpen;
layout(location = 3) out vec3 onFace; // the place on the pattern, and the height above the foot of the model
layout(location = 4) flat out uint pattern; // PatternBits, 0 = none
void main() {
    uint entry = seen.entries[gl_InstanceIndex];
    UnitRow pose = RowOf(view, before, now, ofFrame, entry);
    UnitVertex corner = vertices.vertices[gl_VertexIndex];
    UnitCorner at = Stand(pose, models, entry, time, corner);
    uint model = ModelOf(pose), farther = models.rows[model].levels[1].firstVertex;
    uint skin = models.rows[model].levelCount > 1 && gl_VertexIndex >= farther ? 0 : skins.vertices[gl_VertexIndex].skin; // the far levels have none: not even read
    vec3 inModel = vec3(corner.x, corner.y, corner.z);
    vec4 color = unpackUnorm4x8(corner.color);
    gl_Position = ToScreen(view, at.place);
    float burnt = pose.damage > 0.5 ? Burnt(inModel, min(pose.damage * 2 - 1, 1)) : 0;
    vec2 made = (looks & WithSurfaces) != 0 ? materials.surfaces[models.rows[model].style * SurfaceKinds + SurfaceKind(corner.color)].xy : vec2(1, 0);
    placeAndRough = vec4(at.place, mix(made.x, 1, burnt * 0.7));
    normalAndMetal = vec4(at.normal, OfLamp(color.a * 255) ? (burnt - 1) * Untinted(pose.tint) : made.y);
    colorAndOpen = vec4(Tinted(mix(OwnColor(color, ArmyOf(pose)), Soot, burnt * 0.88), pose.tint), OpenOf(skin));
    pattern = 0;
    onFace = vec3(0, 0, inModel.y + ((corner.boneAndPivot & 0xffffu) == TurretBone ? models.rows[model].pivots[corner.boneAndPivot >> 16].y : 0));
    if (Skinned(skin)) {
        SkinLayer layer = materials.layers[(skin & 0xffu) - 1];
        float repeats = unpackHalf2x16(skin).y;
        onFace.xy = (skin & 0x8000u) != 0 ? Along(MainAxis(UnpackedNormal(corner.normal)), inModel, IsTrack(color)) * repeats
            : unpackHalf2x16(skins.vertices[gl_VertexIndex].place) * vec2(1, -1) * abs(repeats); // the rows of the atlas run from the top
        if (layer.pattern != 0) pattern = PatternBits(skin, layer, OfArmy(color.a * 255));
    }
}
