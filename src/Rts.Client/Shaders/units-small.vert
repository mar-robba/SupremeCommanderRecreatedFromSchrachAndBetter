#version 460
// A solid unit that is small in the picture (UnitSelection.SmallPixel). Its triangles are about as small as pixels: what a corner hands over is
// what costs most, so everything that does not need a pixel is settled here and packed into four places.
#include "units-pass.glsl"
#include "units-look.glsl"
layout(location = 0) out vec4 placeAndOpen; // from the camera
layout(location = 1) out vec4 normalAndAlong; // the fourth of this and of the next: the place on the pattern
layout(location = 2) out vec4 colorAndAlong;
layout(location = 3) flat out uvec4 made; // PatternBits (0 = no pattern); rough, metal and, of a lamp, how much of it still glows; the unit's up, x and z; its foot along that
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
    vec2 surface = (looks & WithSurfaces) != 0 ? materials.surfaces[models.rows[model].style * SurfaceKinds + SurfaceKind(corner.color)].xy : vec2(1, 0);
    bool lamp = OfLamp(color.a * 255);
    float height = inModel.y + ((corner.boneAndPivot & 0xffffu) == TurretBone ? models.rows[model].pivots[corner.boneAndPivot >> 16].y : 0);
    // Where the foot is, from the camera and along the unit's up: from the two a pixel finds how high it is, for the dust. As if the unit's scale were 1: it is, for all (PoseTable).
    uint up = packSnorm2x16(at.up.xz);
    float foot = dot(UpOf(up), at.place) - height;
    made = uvec4(0, packUnorm4x8(vec4(mix(surface.x, 1, burnt * 0.7), lamp ? 0 : surface.y, lamp ? 1 - burnt : 0, 0)), up, floatBitsToUint(foot));
    placeAndOpen = vec4(at.place, OpenOf(skin));
    vec2 along = vec2(0);
    if (Skinned(skin)) {
        SkinLayer layer = materials.layers[(skin & 0xffu) - 1];
        float repeats = unpackHalf2x16(skin).y;
        along = (skin & 0x8000u) != 0 ? Along(MainAxis(UnpackedNormal(corner.normal)), inModel, IsTrack(color)) * repeats
            : unpackHalf2x16(skins.vertices[gl_VertexIndex].place) * vec2(1, -1) * abs(repeats); // the rows of the atlas run from the top
        if (layer.pattern != 0) made.x = PatternBits(skin, layer, OfArmy(color.a * 255));
    }
    normalAndAlong = vec4(at.normal, along.x);
    colorAndAlong = vec4(mix(OwnColor(color, ArmyOf(pose)), Soot, burnt * 0.88), along.y);
}
