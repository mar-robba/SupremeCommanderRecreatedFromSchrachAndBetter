#version 460
// A solid unit in the picture. The instance is a place in the list of visible units, the vertex one in the pool of all models.
#include "units-pass.glsl"
layout(location = 0) out vec3 place; // from the camera
layout(location = 1) out vec3 normal;
layout(location = 2) out vec4 color; // the material tag on top
layout(location = 3) flat out uint army;
void main() {
    uint entry = seen.entries[gl_InstanceIndex];
    UnitRow pose = RowOf(view, before, now, ofFrame, entry);
    UnitVertex corner = vertices.vertices[gl_VertexIndex];
    UnitCorner at = Stand(pose, models, entry, time, corner);
    gl_Position = ToScreen(view, at.place);
    place = at.place;
    normal = at.normal;
    color = unpackUnorm4x8(corner.color);
    army = ArmyOf(pose);
}
