#version 460
// One cell of a board per instance, each with the number of its own texture: neighbours in one draw read different ones.
layout(push_constant) uniform BoardParameters { uint red; uint green; uint smoothing; uint side; };
layout(location = 0) flat out uvec2 numbers;
layout(location = 1) out vec2 uv;
void main() {
    uvec2 cell = uvec2(gl_InstanceIndex % side, gl_InstanceIndex / side);
    uv = vec2[6](vec2(0, 0), vec2(1, 0), vec2(1, 1), vec2(0, 0), vec2(1, 1), vec2(0, 1))[gl_VertexIndex];
    numbers = uvec2((cell.x + cell.y) % 2 == 0 ? red : green, smoothing);
    gl_Position = vec4((vec2(cell) + uv) / side * 2 - 1, 0, 1);
}
