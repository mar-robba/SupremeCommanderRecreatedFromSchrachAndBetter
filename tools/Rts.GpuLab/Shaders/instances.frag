#version 460
#extension GL_GOOGLE_include_directive : require
#include "table.glsl"
layout(location = 0) in vec3 color;
layout(location = 1) in vec2 uv;
layout(location = 2) flat in uvec2 numbers;
layout(location = 0) out vec4 result;
void main() { result = vec4(color * texture(FromTable(numbers.x, numbers.y), uv).rgb, 1); }
