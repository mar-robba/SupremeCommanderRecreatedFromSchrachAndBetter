#version 460
// Not a sample: for PassTests, half of the target at depth 0.5, cut from corner to corner, so that its edge goes through pixels.
void main() { gl_Position = vec4(vec2[3](vec2(-1, -1), vec2(1, -0.9), vec2(-1, 1))[gl_VertexIndex], 0.5, 1); }
