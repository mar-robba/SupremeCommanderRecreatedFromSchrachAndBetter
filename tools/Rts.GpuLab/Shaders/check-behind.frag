#version 460
#extension GL_GOOGLE_include_directive : require
// Not a sample: for PassTests, a pass that is hidden by a depth and reads it. Red: half the depth behind the pixel; green where there is none. Alpha 0: light is added.
#include "table.glsl"
layout(push_constant) uniform CheckBehindParameters { uint solidDepth; uint smoothing; };
layout(location = 0) out vec4 result;
void main() {
    float solid = texelFetch(FromTable(solidDepth, smoothing), ivec2(gl_FragCoord.xy), 0).r;
    result = vec4(solid / 2, solid == 0 ? 32 / 255.0 : 0, 0, 0);
}
