#version 460
#extension GL_GOOGLE_include_directive : require
// A deposit: a small net that lies on the ground, square for mass, round for hydrocarbon. Far away it does not get smaller than some pixels.
#include "view.glsl"
#include "fog.glsl"
#include "ground.glsl"
#include "deposits.glsl"
layout(location = 0) out vec3 fromCamera;
layout(location = 1) out vec2 inside; // -1 to 1
layout(location = 2) flat out uint kind;
layout(location = 3) flat out float across; // pixels
layout(location = 4) flat out float beat;
const int Cells = 6;

float HeightAt(vec2 onMap) {
    ivec2 size = ivec2(ground.mapSize), at = clamp(ivec2(onMap), ivec2(0), size - 1);
    vec2 f = clamp(onMap - at, 0, 1);
    int first = at.y * (size.x + 1) + at.x, next = first + size.x + 1;
    return mix(mix(corners.rows[first].height, corners.rows[first + 1].height, f.x), mix(corners.rows[next].height, corners.rows[next + 1].height, f.x), f.y);
}

bool Explored(vec2 onMap) {
    if (fog.before == 0) return true;
    ivec2 cells = textureSize(FromTable(fog.now, fog.smoothing), 0);
    return texelFetch(FromTable(fog.now, fog.smoothing), clamp(ivec2(onMap * fog.gridsPerUnit * cells), ivec2(0), cells - 1), 0).r > 0;
}

void main() {
    Deposit deposit = deposits.rows[gl_InstanceIndex];
    kind = deposit.kind;
    beat = 0.5 + 0.5 * sin(ground.time * 2 + deposit.place.x);
    if (!Explored(deposit.place)) { gl_Position = vec4(0); return; } // nothing of it is left
    float pixel = pixelAtOne * length(FromCamera(view, vec3(deposit.place.x, HeightAt(deposit.place), deposit.place.y)));
    float reach = kind == 0 ? max(0.95, 2.5 * pixel) : max(2, 4 * pixel);
    across = 2 * reach / pixel;
    const vec2 Corner[6] = vec2[6](vec2(0, 0), vec2(0, 1), vec2(1, 1), vec2(0, 0), vec2(1, 1), vec2(1, 0));
    int cell = gl_VertexIndex / 6;
    inside = (vec2(cell % Cells, cell / Cells) + Corner[gl_VertexIndex % 6]) / Cells * 2 - 1;
    if (kind == 1) inside *= max(abs(inside.x), abs(inside.y)) / max(length(inside), 1e-6); // the square becomes a disc
    vec2 onMap = deposit.place + inside * reach;
    fromCamera = FromCamera(view, vec3(onMap.x, HeightAt(onMap) + 0.06, onMap.y));
    gl_Position = ToScreen(view, fromCamera);
    gl_Position.z *= 1.002; // a five-hundredth nearer than it is: far away the ground has larger triangles than the map
}
