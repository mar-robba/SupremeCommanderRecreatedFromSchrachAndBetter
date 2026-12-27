#version 460
#extension GL_EXT_buffer_reference : require
layout(buffer_reference, std430) readonly buffer Cells { uint cells[]; };
layout(push_constant) uniform CellsParameters { Cells grid; uint side; uint frame; };
layout(location = 0) out vec4 result;
void main() {
    uvec2 at = min(uvec2(gl_FragCoord.xy), uvec2(side - 1));
    result = unpackUnorm4x8(grid.cells[at.y * side + at.x]);
}
