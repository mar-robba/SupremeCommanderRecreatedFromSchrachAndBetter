#version 460
// Three corners made from their number: a pass with no resources.
layout(location = 0) out vec3 color;
void main() {
    vec2 at = vec2[3](vec2(0.0, -0.8), vec2(0.8, 0.8), vec2(-0.8, 0.8))[gl_VertexIndex];
    color = vec3[3](vec3(1, 0, 0), vec3(0, 1, 0), vec3(0, 0, 1))[gl_VertexIndex];
    gl_Position = vec4(at, 0, 1);
}
