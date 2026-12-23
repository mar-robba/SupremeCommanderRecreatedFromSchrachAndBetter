#version 460
#extension GL_GOOGLE_include_directive : require
// One piece of 64 x 64 cells: the corner's number says where it is in the piece, its height comes from the map.
#include "view.glsl"
#include "sun.glsl"
#include "fog.glsl"
#include "sky.glsl"
#include "ground.glsl"
layout(push_constant) uniform GroundParameters {
    View view; Sun sun; Fog fog; Sky sky; uvec2 lights; Ground ground; GroundCorners corners; GroundPieces pieces;
    uint shadowMap, shadowSampler;
};
layout(location = 0) out vec3 fromCamera;
layout(location = 1) out vec3 normal;
layout(location = 2) out vec2 openAndLit;
void main() {
    GroundPiece piece = pieces.rows[gl_InstanceIndex];
    int number = gl_VertexIndex % 4225; // 65 x 65; those above hang below the edge and hide the cracks between two levels
    ivec2 at = min(ivec2(piece.x, piece.z) + ivec2(number % 65, number / 65), ivec2(ground.mapSize));
    GroundCorner c = corners.rows[at.y * (int(ground.mapSize.x) + 1) + at.x];
    bool hangs = gl_VertexIndex >= 4225 && all(greaterThan(at, ivec2(0))) && all(lessThan(at, ivec2(ground.mapSize))); // nothing hangs at the end of the map
    fromCamera = FromCamera(view, vec3(at.x, c.height - (hangs ? piece.drop : 0), at.y));
    vec2 n = unpackSnorm2x16(c.normal);
    normal = vec3(n.x, sqrt(max(1 - dot(n, n), 0)), n.y);
    openAndLit = vec2(c.open, unpackUnorm4x8(c.lit)[piece.level]);
    gl_Position = ToScreen(view, fromCamera);
}
