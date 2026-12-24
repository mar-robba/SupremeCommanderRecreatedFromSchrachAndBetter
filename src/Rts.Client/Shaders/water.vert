#version 460
#extension GL_GOOGLE_include_directive : require
// One level square of the map a row. Neighbours share their corners to the bit: no cracks.
#include "view.glsl"
#include "sun.glsl"
#include "fog.glsl"
#include "sky.glsl"
#include "ground.glsl"
#include "water.glsl"
layout(push_constant) uniform WaterParameters {
    View view; Sun sun; Fog fog; Sky sky; uvec2 lights; Water water; WaterTiles tiles; GroundCorners corners; WakeCells wakes; vec2 pixels; vec4 copied; uint solidDepth, repeating, behind, skyPicture, standing;
};
layout(location = 0) out vec3 fromCamera;
void main() {
    WaterTile tile = tiles.rows[gl_InstanceIndex];
    uint corner = gl_VertexIndex < 3 ? gl_VertexIndex : 6 - gl_VertexIndex; // 0 1 2, 3 2 1
    vec2 at = tile.corner + tile.size * vec2(corner & 1, corner >> 1);
    fromCamera = FromCamera(view, vec3(at.x, water.level, at.y));
    gl_Position = ToScreen(view, fromCamera);
}
