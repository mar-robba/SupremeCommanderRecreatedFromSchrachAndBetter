#version 460
// A square in a quarter of the target: the instance says which, the vertices of a square are four, the colour tells which square was drawn where.
layout(location = 0) flat out vec4 color;
void main() {
    uint corner = gl_VertexIndex & 3u, cell = gl_InstanceIndex;
    vec2 at = vec2(corner & 1u, corner >> 1) + vec2(cell & 1u, cell >> 1);
    gl_Position = vec4(at - 1, 0, 1);
    color = vec4(float(gl_VertexIndex >> 2), float(gl_InstanceIndex), 0, 255) / 255.0;
}
