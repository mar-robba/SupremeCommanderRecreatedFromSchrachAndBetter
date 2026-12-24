#version 460
#extension GL_GOOGLE_include_directive : require
#include "table.glsl"
#include "marks.glsl"
layout(location = 0) in vec4 color;
layout(location = 1) in vec2 texel;
layout(location = 2) flat in uint kind;
layout(location = 0) out vec4 result;

void main() {
    result = color;
    if (kind != FromSheet) return;
    vec4 t = texelFetch(FromTable(sheet, nearest), ivec2(texel), 0); // red = the army's color, green = white, blue = the dark edge (IconAtlas)
    result.rgb = (t.r * color.rgb + t.g + t.b * vec3(0.04, 0.05, 0.07)) / max(t.r + t.g + t.b, 0.001);
    result.a = t.a * color.a;
}
