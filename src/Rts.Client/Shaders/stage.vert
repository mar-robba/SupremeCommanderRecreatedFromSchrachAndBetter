#version 460
#extension GL_GOOGLE_include_directive : require
#include "stage.glsl"
layout(location = 0) out vec3 place;
layout(location = 1) out vec3 normal;
layout(location = 2) out vec4 colour;
layout(location = 3) out vec2 uv;
layout(location = 4) flat out uint material; // of a textured CAD model, 0 = none

void main() {
    normal = vec3(0, 1, 0);
    colour = vec4(1);
    uv = vec2(0);
    material = 0;
    if (part == Ground) {
        const vec2 Corner[6] = vec2[6](vec2(-1, -1), vec2(-1, 1), vec2(1, 1), vec2(-1, -1), vec2(1, 1), vec2(1, -1));
        place = scene.focus + vec3(Corner[gl_VertexIndex].x, 0, Corner[gl_VertexIndex].y) * scene.size * 12;
    } else if (part == Flash) { // a ball of one colour is a disc that faces the eye, as near as the ball's nearest point
        StageMarkData mark = marks.rows[gl_InstanceIndex];
        float radius = length(mark.place[0].xyz);
        vec3 toward = normalize(scene.eye - mark.place[3].xyz), right = normalize(cross(vec3(0, 1, 0), toward)), up = cross(toward, right);
        float turn = (gl_VertexIndex / 3 + gl_VertexIndex % 3) * 6.2831853 / 24;
        vec3 rim = gl_VertexIndex % 3 == 2 ? vec3(0) : right * cos(turn) + up * sin(turn);
        place = mark.place[3].xyz + (toward + rim) * radius;
        colour = mark.colour;
    } else if (part == Streak) { // a shot streak: a camera-facing ribbon along the matrix's Z half-axis with half-width |col 0|
        StageMarkData mark = marks.rows[firstStreak + gl_InstanceIndex];
        vec3 axis = mark.place[2].xyz, mid = mark.place[3].xyz;
        float r = length(mark.place[0].xyz);
        vec3 side = cross(axis, normalize(scene.eye - mid));
        side = length(side) > 1e-5 ? normalize(side) * r : normalize(mark.place[0].xyz) * r;
        const vec2 Q[6] = vec2[6](vec2(-1, -1), vec2(1, -1), vec2(1, 1), vec2(-1, -1), vec2(1, 1), vec2(-1, 1));
        vec2 q = Q[gl_VertexIndex];
        place = mid + axis * q.x + side * q.y;
        colour = mark.colour;
    } else if (part == Box || part == BoxShadow) { // the target's 1 m plain grey cube (140, 141, 143)
        const vec3 N[6] = vec3[6](vec3(1, 0, 0), vec3(-1, 0, 0), vec3(0, 1, 0), vec3(0, -1, 0), vec3(0, 0, 1), vec3(0, 0, -1));
        const vec3 U[6] = vec3[6](vec3(0, 1, 0), vec3(0, 0, 1), vec3(0, 0, 1), vec3(1, 0, 0), vec3(1, 0, 0), vec3(0, 1, 0));
        const vec3 W[6] = vec3[6](vec3(0, 0, 1), vec3(0, 1, 0), vec3(1, 0, 0), vec3(0, 0, 1), vec3(0, 1, 0), vec3(1, 0, 0));
        const vec2 Q[6] = vec2[6](vec2(-1, -1), vec2(1, -1), vec2(1, 1), vec2(-1, -1), vec2(1, 1), vec2(-1, 1));
        int f = gl_VertexIndex / 6, v = gl_VertexIndex % 6;
        vec3 local = (N[f] + U[f] * Q[v].x + W[f] * Q[v].y) * 0.5;
        place = (scene.box * vec4(local, 1)).xyz;
        normal = mat3(scene.box) * N[f];
        colour = vec4(140.0 / 255.0, 141.0 / 255.0, 143.0 / 255.0, 1.0);
        if (part == BoxShadow) place = vec3(place.x - scene.sun.x / scene.sun.y * place.y, 0, place.z - scene.sun.z / scene.sun.y * place.y);
    } else {
        StageCorner corner = corners.rows[gl_VertexIndex];
        mat4 node = places.rows[corner.node];
        place = (node * vec4(corner.place, 1)).xyz;
        normal = mat3(node) * corner.normal;
        colour = unpackUnorm4x8(corner.colour);
        uv = corner.uv;
        material = corner.material;
        if (part == Shadow) place = vec3(place.x - scene.sun.x / scene.sun.y * place.y, 0, place.z - scene.sun.z / scene.sun.y * place.y);
    }
    gl_Position = scene.toScreen * vec4(place, 1);
    if (part == Shadow || part == BoxShadow) gl_Position.z += 5e-5 * gl_Position.w; // the ground lies at the same height
}
