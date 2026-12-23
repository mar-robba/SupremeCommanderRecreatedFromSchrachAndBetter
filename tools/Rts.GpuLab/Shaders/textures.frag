#version 460
#extension GL_GOOGLE_include_directive : require
#include "table.glsl"
layout(location = 0) flat in uvec2 numbers;
layout(location = 1) in vec2 uv;
layout(location = 0) out vec4 result;
void main() { result = texture(FromTable(numbers.x, numbers.y), uv); }
