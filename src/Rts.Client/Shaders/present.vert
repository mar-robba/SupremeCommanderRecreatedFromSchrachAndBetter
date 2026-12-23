#version 460
// One triangle over the whole target.
layout(location = 0) out vec2 place;
void main() {
    place = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2);
    gl_Position = vec4(place * 2 - 1, 0, 1);
}
