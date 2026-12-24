#version 460
#extension GL_GOOGLE_include_directive : require
#include "props-draw.glsl"
layout(location = 0) out vec3 fromCamera;
layout(location = 1) out vec3 normal;
layout(location = 2) out vec4 color;
layout(location = 3) out vec3 onModel;       // in map units: what is painted on a tree falls with it
layout(location = 4) flat out vec4 state;    // random, glow, charred, the sun that the clouds leave
void main() {
    PropRow row = rows.rows[list.rows[gl_InstanceIndex]];
    PropCorner corner = corners.rows[gl_VertexIndex];
    PropPose pose = PoseOf(row, tick, part);
    color = unpackUnorm4x8(corner.color);
    fromCamera = Placed(view, row, pose, corner.place);
    if (color.a > 0.75) { // leaves in the wind
        float beat = sky.time * 1.4 + row.place.x * 0.31 + row.place.z * 0.23 + row.random * 6;
        fromCamera.xz += vec2(sin(beat), cos(beat * 0.8)) * (0.035 * corner.place.y * (1 - pose.fallen));
    }
    normal = NormalOf(row, pose, corner.normal);
    onModel = corner.place * row.scale;
    state = vec4(row.random, pose.glow, pose.charred, SunThroughClouds(sky, row.place.xz));
    gl_Position = ToScreen(view, fromCamera);
}
