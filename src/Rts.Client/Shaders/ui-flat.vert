#version 460
#extension GL_GOOGLE_include_directive : require
#include "ui-flat.glsl"
layout(location = 0) out vec4 colour;
layout(location = 1) out vec2 place;
layout(location = 2) out vec2 uv;
layout(location = 3) flat out vec4 a;
layout(location = 4) flat out vec4 b;
layout(location = 5) flat out uvec2 what;

const vec2 Corners[6] = vec2[](vec2(0, 0), vec2(0, 1), vec2(1, 1), vec2(0, 0), vec2(1, 1), vec2(1, 0));

void main() {
    FlatShape s = stream.shapes[gl_InstanceIndex];
    vec2 corner = Corners[gl_VertexIndex];
    float margin = 1 / scale; // room for the soft edge
    if (s.kind == Fan) place = gl_VertexIndex == 0 ? s.a.xy : gl_VertexIndex == 1 ? s.a.zw : s.b.xy;
    else if (s.kind == Triangle) place = mix(min(min(s.a.xy, s.a.zw), s.b.xy) - margin, max(max(s.a.xy, s.a.zw), s.b.xy) + margin, corner);
    else if (s.kind == Poly) place = s.a.xy + (2 * corner - 1) * (s.a.z + margin);
    else if (s.kind == Ring) place = s.a.xy + (2 * corner - 1) * (s.a.w + margin);
    else if (s.kind == Line) {
        vec2 along = normalize(s.a.zw - s.a.xy);
        place = mix(s.a.xy - along * margin, s.a.zw + along * margin, corner.x) + vec2(-along.y, along.x) * (2 * corner.y - 1) * (s.b.x * 0.5 + margin);
    }
    else place = mix(s.a.xy, s.a.zw, corner);
    colour = mix(unpackUnorm4x8(s.first), unpackUnorm4x8(s.second), s.kind == BoxAcross ? corner.x : corner.y);
    uv = mix(s.b.xy, s.b.zw, corner);
    a = s.a;
    b = s.b;
    what = uvec2(s.kind, s.picture);
    gl_Position = vec4(place / size * 2 - 1, 0, 1);
}
