#version 460
#extension GL_GOOGLE_include_directive : require
// The picture of what is solid, as it is, for the water to look through: a pass cannot read what it draws into.
#include "table.glsl"
layout(push_constant) uniform BehindParameters { uint picture; uint smoothing; };
layout(location = 0) out vec4 result;
void main() { result = vec4(texelFetch(FromTable(picture, smoothing), ivec2(gl_FragCoord.xy), 0).rgb, 1); }
