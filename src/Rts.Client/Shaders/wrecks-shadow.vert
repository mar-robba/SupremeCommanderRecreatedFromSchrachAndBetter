#version 460
#extension GL_GOOGLE_include_directive : require
// A wreck as the sun sees it: depth alone.
#include "wrecks-draw.glsl"
void main() {
    WreckRow row = RowAt(gl_InstanceIndex);
    gl_Position = sun.toShadow * vec4(Lie(view, row, models, PoseOf(row, tick, part), water, vertices.vertices[gl_VertexIndex]).place, 1);
}
