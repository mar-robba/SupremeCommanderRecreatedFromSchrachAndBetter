#version 460
#extension GL_GOOGLE_include_directive : require
#include "stage.glsl"
layout(location = 0) out vec3 place;
layout(location = 1) out vec3 normal;
layout(location = 2) out vec4 colour;

void main() {
    normal = vec3(0, 1, 0);
    colour = vec4(1);
    if (part == Ground) {
        const vec2 Corner[6] = vec2[6](vec2(-1, -1), vec2(-1, 1), vec2(1, 1), vec2(-1, -1), vec2(1, 1), vec2(1, -1));
        place = scene.focus + vec3(Corner[gl_VertexIndex].x, 0, Corner[gl_VertexIndex].y) * scene.size * 12;
    } else if (part == Flash) { // a ball of one colour is a disc that faces the eye, as near as the ball's nearest point
        mat4 ball = places.rows[firstFlash + gl_InstanceIndex];
        vec3 toward = normalize(scene.eye - ball[3].xyz), right = normalize(cross(vec3(0, 1, 0), toward)), up = cross(toward, right);
        float turn = (gl_VertexIndex / 3 + gl_VertexIndex % 3) * 6.2831853 / 24;
        vec3 rim = gl_VertexIndex % 3 == 2 ? vec3(0) : right * cos(turn) + up * sin(turn);
        place = ball[3].xyz + (toward + rim) * ball[0][0];
    } else {
        StageCorner corner = corners.rows[gl_VertexIndex];
        mat4 node = places.rows[corner.node];
        place = (node * vec4(corner.place, 1)).xyz;
        normal = mat3(node) * corner.normal;
        colour = unpackUnorm4x8(corner.colour);
        if (part == Shadow) place = vec3(place.x - scene.sun.x / scene.sun.y * place.y, 0, place.z - scene.sun.z / scene.sun.y * place.y);
    }
    gl_Position = scene.toScreen * vec4(place, 1);
    if (part == Shadow) gl_Position.z += 5e-5 * gl_Position.w; // the ground lies at the same height
}
