#version 460
#extension GL_GOOGLE_include_directive : require
#include "table.glsl"
#include "marks.glsl"
layout(location = 0) in vec4 color;
layout(location = 1) in vec2 texel;
layout(location = 2) flat in uint kind;
layout(location = 3) flat in vec4 box;
layout(location = 0) out vec4 result;

void main() {
    result = color;
    if (kind == Plain) return;
    if (kind == Bar || kind == PipRow) { // texel: from the corner inside the edge
        bool inside = all(greaterThanEqual(texel, vec2(0))) && (kind == Bar ? all(lessThan(texel, box.xy)) : texel.x < box.z && texel.y < box.x && mod(texel.x, box.y) < box.x);
        if (!inside) result = vec4(0, 0, 0, 200.0 / 255);
        else if (kind == Bar && texel.x >= box.z) result = vec4(vec3(33.0 / 255), 0.95);
        return;
    }
    if (kind == Ring) { // a line with a dot in the middle on a dark halo. texel: from the middle, in 64ths of the side; box.x: how many of them a pixel is
        float far = length(texel), line = max(clamp(1 - abs(far - 21) / max(3.2, box.x), 0, 1), clamp((7 - far) / box.x + 0.5, 0, 1));
        result.a = line + clamp((30 - far) / 6, 0, 1) * 0.45 * (1 - line);
        result = vec4(color.rgb * line / max(result.a, 0.001), result.a * color.a);
        return;
    }
    if (kind >= Shapes) { // texel: from the middle. box: radius, width of the dark edge, how strong it is
        vec2 p = abs(texel);
        float far = kind == Shapes + Circle ? length(p) - box.x : kind == Shapes + Square ? max(p.x, p.y) - box.x
            : kind == Shapes + Diamond ? (p.x + p.y - box.x) * 0.7071 : max(texel.y, 0.866 * p.x - 0.5 * texel.y) - 0.5 * box.x;
        float inside = clamp(0.5 - far, 0, 1), edge = clamp(0.5 - far + box.y, 0, 1) - inside;
        result.a = inside * color.a + edge * box.z;
        result.rgb = color.rgb * (inside * color.a / max(result.a, 0.001));
        return;
    }
    vec4 t = texelFetch(FromTable(sheet, nearest), ivec2(texel), 0); // red = the army's color, green = white, blue = the dark edge (IconAtlas)
    // On the radar the sign inside is dark, and the marks of the tech level under it have the army's color. box: corner and side of the cell.
    vec3 dark = vec3(0.04, 0.05, 0.07), white = kind == FromSheet ? vec3(1) : texel.y - box.y > box.z * 0.8125 ? color.rgb : dark;
    result.rgb = (t.r * color.rgb + t.g * white + t.b * dark) / max(t.r + t.g + t.b, 0.001);
    result.a = t.a * color.a;
}
