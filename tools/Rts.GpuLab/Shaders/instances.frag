#version 460
layout(set = 0, binding = 0) uniform sampler2D pattern;
layout(location = 0) in vec3 color;
layout(location = 1) in vec2 uv;
layout(location = 0) out vec4 result;
void main() { result = vec4(color * texture(pattern, uv).rgb, 1); }
