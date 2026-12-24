#version 460
#extension GL_GOOGLE_include_directive : require
#include "wrecks-draw.glsl"
layout(location = 0) out vec3 fromCamera;
layout(location = 1) out vec3 normal;
layout(location = 2) out vec4 color;
layout(location = 3) out vec3 onModel;    // what is burnt stays where it is when the wreck sinks
layout(location = 4) flat out vec4 state; // random, ember, the mass that is left, how much of it is seen
layout(location = 5) flat out float clouds;
void main() {
    WreckRow row = RowAt(gl_InstanceIndex);
    WreckPose pose = PoseOf(row, tick, part);
    UnitVertex corner = vertices.vertices[gl_VertexIndex];
    UnitCorner at = Lie(view, row, models, pose, water, corner);
    fromCamera = at.place;
    normal = at.normal;
    color = unpackUnorm4x8(corner.color);
    onModel = vec3(corner.x, corner.y, corner.z);
    state = vec4(unpackUnorm2x16(row.random34).y, pose.ember, row.left, pose.visible * (1 - float(list.entries[gl_InstanceIndex] >> 24) / 255) * shown);
    clouds = SunThroughClouds(sky, row.place.xz);
    gl_Position = ToScreen(view, at.place);
}
