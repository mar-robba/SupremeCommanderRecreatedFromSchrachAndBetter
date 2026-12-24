#version 460
// A unit that is drawn over the finished picture, exactly where the solid one would stand: a hologram, or somebody who is cloaked.
#include "units-pass.glsl"
#include "units-look.glsl"
layout(location = 0) out vec3 place; // from the camera
layout(location = 1) out vec3 normal;
layout(location = 2) out vec4 color; // the material tag on top
layout(location = 3) out vec4 inModel; // on top how far it is above what is there already; for who stands deep under water (above 0 only there) how strong its light is
layout(location = 4) flat out uint army;
void main() {
    uint entry = seen.entries[gl_InstanceIndex];
    UnitRow pose = RowOf(view, before, now, ofFrame, entry);
    UnitVertex corner = vertices.vertices[gl_VertexIndex];
    UnitCorner at = Stand(pose, models, entry, time, corner);
    uint model = ModelOf(pose);
    gl_Position = ToScreen(view, at.place);
    place = at.place;
    normal = at.normal;
    color = unpackUnorm4x8(corner.color);
    float height = corner.y + ((corner.boneAndPivot & 0xffffu) == TurretBone ? models.rows[model].pivots[corner.boneAndPivot >> 16].y : 0);
    inModel = vec4(corner.x, height, corner.z, (pose.flags & Drowned) != 0 ? pose.damage : height - CutOf(models.rows[model], pose.built));
    army = ArmyOf(pose);
}
