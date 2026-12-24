#version 460
// A solid unit in the picture. The instance is a place in the list of visible units, the vertex one in the pool of all models.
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
void main() {
    uint entry = seen.entries[gl_InstanceIndex];
    UnitRow pose = RowOf(view, before, now, ofFrame, entry);
    UnitVertex corner = vertices.vertices[gl_VertexIndex];
    SkinVertex skin = skins.vertices[gl_VertexIndex];
    UnitCorner at = Stand(pose, models, entry, time, corner);
    uint model = ModelOf(pose);
    gl_Position = ToScreen(view, at.place);
    place = at.place;
    normal = at.normal;
    color = unpackUnorm4x8(corner.color);
    bool ofTurret = (corner.boneAndPivot & 0xffffu) == TurretBone;
    inModel = vec4(corner.x, corner.y, corner.z, corner.y + (ofTurret ? models.rows[model].pivots[corner.boneAndPivot >> 16].y : 0));
    normalInModel = UnpackedNormal(corner.normal);
    edges = vec4(unpackHalf2x16(skin.edges01), unpackHalf2x16(skin.edges23));
    onFace = vec3(unpackHalf2x16(skin.place), OpenOf(skin.skin));
    skinArmyTint = uvec3(skin.skin, ArmyOf(pose), pose.tint);
    vec2 made = (looks & WithSurfaces) != 0 ? materials.surfaces[models.rows[model].style * SurfaceKinds + SurfaceKind(corner.color)].xy : vec2(1, 0);
    surface = vec4(made, models.rows[model].detail, clamp(pose.damage * 2 - 1, 0, 1)); // DamageRules.Damage: from half on it shows
}
