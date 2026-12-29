// The corner of a unit near the camera: the whole of units.vert and of units-partial.vert.
#include "units-pass.glsl"
#include "units-look.glsl"
layout(location = 0) out vec3 place; // from the camera
layout(location = 1) out vec3 normal;
layout(location = 2) out vec4 color; // the material tag on top
layout(location = 3) out vec4 inModel; // of a turret from its pivot; on top how high it is above the foot of the model
layout(location = 4) out vec3 normalInModel;
layout(location = 5) out vec4 edges; // how far four edges of the face are, map units; 1000 = no edge
layout(location = 6) out vec3 onFace; // the place of a skin chosen by hand; on top OpenOf, which goes from corner to corner
layout(location = 7) flat out uvec3 skinArmyTint;
layout(location = 8) flat out vec4 surface; // rough, metal, the scale of bevels and rivets, damage
#ifdef PARTIAL
layout(location = 9) flat out vec2 part; // up to which height of the model it is there; how much of it is burnt away, below 0 without embers
#endif
void main() {
    uint entry = seen.entries[gl_InstanceIndex];
    UnitRow pose = RowOf(view, before, now, ofFrame, entry);
    UnitVertex corner = vertices.vertices[gl_VertexIndex];
    SkinVertex skin = skins.vertices[gl_VertexIndex];
    UnitCorner at = Stand(pose, models, bones, entry, time, corner);
    uint model = ModelOf(pose);
    gl_Position = ToScreen(view, at.place);
    place = at.place;
    normal = at.normal;
    color = unpackUnorm4x8(corner.color);
    inModel = vec4(corner.x, corner.y, corner.z, HeightOf(models, model, corner));
    normalInModel = UnpackedNormal(corner.normal);
    edges = vec4(unpackHalf2x16(skin.edges01), unpackHalf2x16(skin.edges23));
    onFace = vec3(unpackHalf2x16(skin.place), OpenOf(skin.skin));
    if (IsTrack(color) && (skin.skin & 0x8000u) != 0) // an automatic skin has no place of its own: how far the links ran, and the height that parts the two runs
        onFace.xy = BoneOf(corner) >= FirstMoving && pose.bones != 0 ? vec2(bones.rows[(pose.bones & 0x3fffffu) + BoneOf(corner) - FirstMoving].rotation.w, models.rows[model].trackMiddle) : vec2(0);
    bool textured = skin.place == TexturedPlace;
    // (TX1) Without a layer the upper half says nothing: emptied, so that only a textured corner reads as one (CadMaterialOf).
    skinArmyTint = uvec3(textured || (skin.skin & 0xffu) != 0 ? skin.skin : skin.skin & 0xffffu, ArmyOf(pose), pose.tint);
    if (textured) { // no edges, and its place on the images in full floats
        edges = vec4(1000);
        onFace.xy = uintBitsToFloat(uvec2(skin.edges01, skin.edges23));
    }
    vec2 made = (looks & WithSurfaces) != 0 ? materials.surfaces[models.rows[model].style * SurfaceKinds + SurfaceKind(corner.color)].xy : vec2(1, 0);
    surface = vec4(made, models.rows[model].detail, clamp(pose.damage * 2 - 1, 0, 1)); // DamageRules.Damage: from half on it shows
#ifdef PARTIAL
    bool burns = (pose.flags & BurnsAway) != 0;
    part = vec2(burns ? 1e9 : CutOf(models.rows[model], pose.built), burns ? (1 - pose.built) * ((pose.flags & Drowned) != 0 ? -1 : 1) : 0);
    if (!burns) surface.w = 0; // what is being built has little health and is not burnt
#endif
}
