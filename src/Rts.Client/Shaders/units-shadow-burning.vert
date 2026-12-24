#version 460
// Who burns away, as the sun sees it: units-shadow.vert with what its holes need.
#include "units-pass.glsl"
layout(location = 0) out vec3 inModel;
layout(location = 1) flat out float gone;
void main() {
    uint entry = seen.entries[gl_InstanceIndex];
    UnitRow row = RowOf(view, before, now, ofFrame, entry);
    UnitVertex corner = vertices.vertices[gl_VertexIndex];
    inModel = vec3(corner.x, corner.y, corner.z);
    gone = 1 - row.built;
    gl_Position = sun.toShadow * vec4(Stand(row, models, bones, entry, time, corner).place, 1);
}
