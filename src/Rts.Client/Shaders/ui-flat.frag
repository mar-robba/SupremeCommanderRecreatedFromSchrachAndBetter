#version 460
#extension GL_GOOGLE_include_directive : require
#include "table.glsl"
#include "ui-flat.glsl"
layout(location = 0) in vec4 colour;
layout(location = 1) in vec2 place;
layout(location = 2) in vec2 uv;
layout(location = 3) flat in vec4 a;
layout(location = 4) flat in vec4 b;
layout(location = 5) flat in uvec2 what;
layout(location = 0) out vec4 result;

const float Pi = 3.14159265;

// How much of the pixel is inside, from the distance to the edge in pixels of the window (below zero = inside).
float Inside(float far) { return clamp(0.5 - far * scale, 0, 1); }

// Distance from the line through two corners, below zero on the side of a triangle whose corners turn counter-clockwise on the screen.
float Beyond(vec2 from, vec2 to) {
    vec2 e = normalize(to - from), p = place - from;
    return e.x * p.y - e.y * p.x;
}

void main() {
    result = colour;
    switch (what.x) {
        case Triangle: result.a *= Inside(max(max(Beyond(a.xy, a.zw), Beyond(a.zw, b.xy)), Beyond(b.xy, a.xy))); break;
        case Poly: {
            vec2 p = place - a.xy;
            float side = 2 * Pi / a.w, fromMiddle = mod(atan(p.y, p.x) - b.x, side) - 0.5 * side;
            result.a *= Inside(length(p) * cos(fromMiddle) - a.z * cos(0.5 * side));
            break;
        }
        case Ring: {
            vec2 p = place - a.xy;
            float far = length(p), cover = Inside(far - a.w);
            if (a.z > 0) cover *= Inside(a.z - far);
            if (b.y < 0.9999 * Pi) {
                vec2 fromMiddle = mat2(cos(b.x), -sin(b.x), sin(b.x), cos(b.x)) * p;
                cover *= Inside((atan(abs(fromMiddle.y), fromMiddle.x) - b.y) * far);
            }
            result.a *= cover;
            break;
        }
        case Line: {
            vec2 along = normalize(a.zw - a.xy), p = place - 0.5 * (a.xy + a.zw);
            result.a *= Inside(abs(dot(p, along)) - 0.5 * distance(a.xy, a.zw)) * Inside(abs(dot(p, vec2(-along.y, along.x))) - 0.5 * b.x);
            break;
        }
        case Picture: result *= texture(FromTable(what.y, smoothing), uv); break;
        case PictureNearest: result *= texture(FromTable(what.y, nearest), uv); break;
        case PictureClamped: result *= texture(FromTable(what.y, clamped), uv); break;
        case Letter: { // distances: 0.5 = the edge, about one pixel of the screen soft
            float d = texture(FromTable(what.y, smoothing), uv).a - 0.5;
            float w = max(length(vec2(dFdx(d), dFdy(d))) * 0.75, 1e-4);
            result.a *= smoothstep(-w, w, d);
            break;
        }
        case FogOfMinimap: { // unexplored almost black, explored dimmed
            float v = texture(FromTable(what.y, clamped), uv).r;
            result = vec4(0.015, 0.02, 0.035, mix(mix(0.86, 0.5, smoothstep(0.0, 0.5, v)), 0.0, smoothstep(0.5, 1.0, v)));
            break;
        }
    }
}
