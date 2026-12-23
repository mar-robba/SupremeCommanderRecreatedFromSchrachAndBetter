#version 460
#extension GL_GOOGLE_include_directive : require
// A row of the effects becomes a square that faces the camera, one that lies flat, or a streak along its way: 6 corners. A net on the ground: 6 for each cell.
#include "view.glsl"
#include "sun.glsl"
#include "lights.glsl"
#include "ground.glsl"
#include "effects.glsl"
layout(location = 0) out vec2 inside; // -1 to 1; of a streak y runs to its head
layout(location = 1) out vec3 fromCamera;
layout(location = 2) flat out uint kind;
layout(location = 3) flat out float seed;
layout(location = 4) flat out vec4 color;

float Surface_(vec2 onMap) { return max(HeightAt(ground, corners, onMap), ground.waterLevel); }

// The highest place round a corner of a net: nothing between two corners looks through.
float Above(vec2 onMap, float d) {
    float side = max(max(Surface_(onMap + vec2(-d, -d)), Surface_(onMap + vec2(d, -d))), max(Surface_(onMap + vec2(-d, d)), Surface_(onMap + vec2(d, d))));
    return max(Surface_(onMap), side);
}

void main() {
    EffectRow row = effects.rows[gl_InstanceIndex];
    const vec2 Corner[6] = vec2[6](vec2(-1, -1), vec2(-1, 1), vec2(1, 1), vec2(-1, -1), vec2(1, 1), vec2(1, -1));
    vec2 corner = Corner[gl_VertexIndex % 6];
    uint mode = row.kind >> 8 & 0xff;
    kind = row.kind;
    seed = row.seed;
    color = unpackUnorm4x8(row.col);
    inside = corner;
    fromCamera = FromCamera(view, row.pos);
    gl_Position = vec4(0);
    float half_ = row.size / 2;
    vec2 turn = vec2(cos(row.rot), sin(row.rot)) * half_, across = turn * corner.x + vec2(-turn.y, turn.x) * corner.y;
    if (mode == Along) {
        vec3 side = cross(row.dir, -fromCamera);
        float l = length(side);
        if (l < 1e-5) return;
        fromCamera += side * (corner.x * half_ / l) - row.dir * (row.stretch * (0.5 - 0.5 * corner.y));
    } else if (mode == Billboard) {
        vec3 right = vec3(view.toScreen[0][0], view.toScreen[1][0], view.toScreen[2][0]), down = vec3(view.toScreen[0][1], view.toScreen[1][1], view.toScreen[2][1]);
        fromCamera += normalize(right) * across.x - normalize(down) * across.y;
    } else if (mode == Flat) {
        vec3 place = row.pos + vec3(across.x, 0, across.y);
        float surface = Surface_(row.pos.xz);
        if (abs(row.pos.y - surface) < 1.5) place.y += Surface_(place.xz) - surface; // it lies on the ground, so its corners do
        fromCamera = FromCamera(view, place);
    } else {
        int cells = int(row.stretch), cell = gl_VertexIndex / 6;
        vec2 middle = (vec2(cell % cells, cell / cells) + 0.5) / cells * 2 - 1;
        inside = middle + corner / cells;
        vec2 onMap = row.pos.xz + middle * half_;
        if (length(middle) > 1 + 1.42 / cells || any(lessThan(onMap, vec2(0))) || any(greaterThan(onMap, ground.mapSize))) return;
        onMap = row.pos.xz + inside * half_;
        fromCamera = FromCamera(view, vec3(onMap.x, Above(onMap, half_ / cells) + row.dir.x, onMap.y));
    }
    gl_Position = ToScreen(view, fromCamera);
    if (mode == Flat || mode == Net) gl_Position.z *= 1.002; // as the deposits: far away the ground has larger triangles than the map
}
