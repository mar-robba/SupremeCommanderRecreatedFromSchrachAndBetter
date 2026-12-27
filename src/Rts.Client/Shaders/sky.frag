#version 460
#extension GL_GOOGLE_include_directive : require
#include "view.glsl"
#include "sky.glsl"
#include "world.glsl"
layout(push_constant) uniform SkyParameters { View view; Sun sun; Sky sky; };
layout(location = 0) in vec3 ray;
layout(location = 0) out vec4 result;
void main() { result = ToWorld(SkyColor(sky, sun, view.focus.xz + view.offset.xz, normalize(ray))); }
