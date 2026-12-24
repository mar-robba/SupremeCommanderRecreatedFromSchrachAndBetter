#version 460
#extension GL_EXT_buffer_reference : require
// Cubes without a vertex buffer: corners from the vertex number, place and color from a row read by address.
struct CubeRow { vec4 placeAndSize; vec4 color; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Rows { CubeRow rows[]; };
layout(push_constant) uniform CubesParameters { mat4 camera; Rows table; uint pattern; uint smoothing; };
layout(location = 0) out vec3 color;
layout(location = 1) out vec2 uv;
layout(location = 2) flat out uvec2 numbers;
const vec2 corners[6] = vec2[6](vec2(0, 0), vec2(1, 0), vec2(1, 1), vec2(0, 0), vec2(1, 1), vec2(0, 1));
void main() {
    CubeRow row = table.rows[gl_InstanceIndex];
    int face = gl_VertexIndex / 6, axis = face / 2;
    uv = corners[gl_VertexIndex % 6];
    vec3 p;
    p[axis] = float(face % 2);
    p[(axis + 1) % 3] = uv.x;
    p[(axis + 2) % 3] = uv.y;
    numbers = uvec2(pattern, smoothing);
    color = row.color.rgb * (axis == 1 ? 1.0 : axis == 0 ? 0.7 : 0.45);
    gl_Position = camera * vec4(row.placeAndSize.xyz + (p - 0.5) * row.placeAndSize.w, 1);
}
