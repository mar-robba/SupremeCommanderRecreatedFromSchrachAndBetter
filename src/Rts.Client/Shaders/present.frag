#version 460
#extension GL_GOOGLE_include_directive : require
// The finished picture into the window's image. Its colors are display-encoded: an sRGB image encodes once more, so that is undone first.
#include "table.glsl"
layout(push_constant) uniform PresentParameters { uint picture; uint smoothing; uint encoded; };
layout(location = 0) in vec2 place;
layout(location = 0) out vec4 result;
void main() {
    vec3 c = texture(FromTable(picture, smoothing), place).rgb;
    if (encoded != 0) c = mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), greaterThan(c, vec3(0.04045)));
    result = vec4(c, 1);
}
