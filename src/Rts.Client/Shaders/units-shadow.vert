#version 460
// A solid unit as the sun sees it: depth alone.
#include "units-pass.glsl"
void main() {
    uint entry = seen.entries[gl_InstanceIndex];
    UnitCorner at = Stand(RowOf(view, before, now, ofFrame, entry), models, bones, entry, time, vertices.vertices[gl_VertexIndex]);
    gl_Position = sun.toShadow * vec4(at.place, 1);
}
