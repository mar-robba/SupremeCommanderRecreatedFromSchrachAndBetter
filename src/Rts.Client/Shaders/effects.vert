#version 460
#extension GL_GOOGLE_include_directive : require
// A row of the effects becomes a square that faces the camera or a streak along its way: 6 corners. What lies flat has cells that follow the ground: 6 for each.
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
layout(location = 5) flat out float size;
layout(location = 6) flat out float page;     // of a book, 0 to 1
layout(location = 7) flat out vec3 heatColor; // of a book: zero = a fire's
layout(location = 8) flat out vec2 sunSide;   // of a book: how much the sun comes from its right and from its top

float Surface_(vec2 onMap) { return max(HeightAt(ground, corners, onMap), ground.waterLevel); }

// The highest place round a corner of a net: nothing between two corners looks through.
float Above(vec2 onMap, float d) {
    if (d < 0.75) return Surface_(onMap); // cells smaller than those of the ground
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
    size = row.size;
    page = mode == Along ? row.rot : row.stretch;
    heatColor = mode == Along ? vec3(0) : row.dir;
    sunSide = vec2(0);
    fromCamera = FromCamera(view, row.pos);
    gl_Position = vec4(0);
    float half_ = row.size / 2;
    vec2 turn = vec2(cos(row.rot), sin(row.rot)) * half_, across = turn * corner.x + vec2(-turn.y, turn.x) * corner.y;
    if (mode == Along) {
        vec3 side = cross(row.dir, -fromCamera);
        float l = length(side);
        if (l < 1e-5) return;
        sunSide = vec2(dot(sun.direction.xyz, side / l), dot(sun.direction.xyz, row.dir));
        fromCamera += side * (corner.x * half_ / l) - row.dir * (row.stretch * (0.5 - 0.5 * corner.y));
    } else if (mode == Billboard) {
        vec3 right = vec3(view.toScreen[0][0], view.toScreen[1][0], view.toScreen[2][0]), down = vec3(view.toScreen[0][1], view.toScreen[1][1], view.toScreen[2][1]);
        fromCamera += normalize(right) * across.x - normalize(down) * across.y;
        vec2 sunOnScreen = vec2(dot(sun.direction.xyz, normalize(right)), -dot(sun.direction.xyz, normalize(down)));
        // A book is a ball, not a board: drawn as near as its front, or the ground would cut off its foot. On the screen it stays where it is.
        if ((row.kind & 0xff) == Book) fromCamera *= max(0.3, 1 - 0.7 * half_ / max(length(fromCamera), 1e-3));
        sunSide = vec2(dot(sunOnScreen, vec2(cos(row.rot), sin(row.rot))), dot(sunOnScreen, vec2(-sin(row.rot), cos(row.rot))));
    } else {
        int cells = int(row.stretch), cell = gl_VertexIndex / 6;
        vec2 middle = (vec2(cell % cells, cell / cells) + 0.5) / cells * 2 - 1;
        inside = middle + corner / cells;
        mat2 turned = mat2(turn, vec2(-turn.y, turn.x)); // rot is 0 in a net
        vec2 onMap = row.pos.xz + turned * middle;
        if (length(middle) > 1 + 1.42 / cells || any(lessThan(onMap, vec2(0))) || any(greaterThan(onMap, ground.mapSize))) return;
        onMap = row.pos.xz + turned * inside;
        float over = mode == Net ? row.dir.x : row.pos.y - Surface_(row.pos.xz);
        bool lies = mode == Net || abs(over) < 1.5; // else a ring in the air, or under water
        fromCamera = FromCamera(view, vec3(onMap.x, lies ? Above(onMap, half_ / cells) + over : row.pos.y, onMap.y));
    }
    gl_Position = ToScreen(view, fromCamera);
    if (mode == Flat || mode == Net) gl_Position.z *= 1.002; // as the deposits: far away the ground has larger triangles than the map
}
