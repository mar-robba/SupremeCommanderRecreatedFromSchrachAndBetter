#version 460
// Not a sample: a shadow map for IncludeTests, its left half at depth 0.5, nothing on the right.
void main() { gl_Position = vec4(vec2[6](vec2(-1, -1), vec2(0, -1), vec2(0, 1), vec2(-1, -1), vec2(0, 1), vec2(-1, 1))[gl_VertexIndex], 0.5, 1); }
