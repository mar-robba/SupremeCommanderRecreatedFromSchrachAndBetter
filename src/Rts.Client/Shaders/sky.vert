#version 460
#extension GL_GOOGLE_include_directive : require
// One triangle over the whole target at depth 0, where nothing is: with a depth test only what no ground covers is left of it.
#include "view.glsl"
#include "sky.glsl"
layout(push_constant) uniform SkyParameters { View view; Sun sun; Sky sky; };
layout(location = 0) out vec3 ray;
void main() {
    vec2 place = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2) * 2 - 1;
    ray = Ray(view, place);
    gl_Position = vec4(place, 0, 1);
}
