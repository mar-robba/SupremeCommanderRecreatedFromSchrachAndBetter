#version 460
#extension GL_GOOGLE_include_directive : require
#include "table.glsl"
layout(location = 0) in vec2 uv;
layout(location = 1) flat in uvec2 numbers;
layout(location = 0) out vec4 result;
void main() { result = vec4(1, 1, 1, texture(FromTable(numbers.x, numbers.y), uv).r); }
