#version 460
#extension GL_GOOGLE_include_directive : require
// A box from the numbers of its corners (ShadowBoxes.cs), once as the sun sees it and once as the camera does.
#include "view.glsl"
#include "sun.glsl"
#include "fog.glsl"
struct Box { vec3 middle; float turned; vec3 half_; float unused; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Boxes { Box rows[]; };
layout(push_constant) uniform BoxParameters { View view; Sun sun; Fog fog; Boxes boxes; uint shadowMap, shadowSampler, fromSun; };
layout(location = 0) out vec3 fromCamera;
layout(location = 1) out vec3 normal;
void main() {
    Box box = boxes.rows[gl_InstanceIndex];
    int side = gl_VertexIndex / 6, axis = side / 2, corner = gl_VertexIndex % 6;
    vec3 at, n = vec3(0);
    n[axis] = at[axis] = side % 2 == 0 ? 1 : -1;
    at[(axis + 1) % 3] = corner == 1 || corner == 2 || corner == 4 ? 1 : -1;
    at[(axis + 2) % 3] = corner == 2 || corner == 4 || corner == 5 ? 1 : -1;
    float c = cos(box.turned), s = sin(box.turned);
    mat3 turn = mat3(c, 0, s, 0, 1, 0, -s, 0, c);
    fromCamera = FromCamera(view, box.middle) + turn * (at * box.half_);
    normal = turn * n;
    gl_Position = fromSun != 0 ? sun.toShadow * vec4(fromCamera, 1) : ToScreen(view, fromCamera);
}
