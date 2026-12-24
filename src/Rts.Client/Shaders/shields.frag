#version 460
#extension GL_GOOGLE_include_directive : require
// A dome: both walls that the ray of a pixel goes through, a rim, a lattice of six-sided cells, ripples where it was struck. Out: premultiplied.
#include "view.glsl"
#include "fog.glsl"
#include "ground.glsl"
#include "shields.glsl"
layout(location = 0) in vec3 ray;
layout(location = 1) flat in uint dome;
layout(location = 0) out vec4 result;

const float Cell = 2.4, Soft = 0.7, Turn = 6.2831853; // map units; Soft = how far before a solid thing the wall begins to fade

// 0 on the edges of the cells, 0.5 in their middle. One cell to each whole number of x.
float FromEdge(vec2 uv) {
    const vec2 Step = vec2(1, 1.7320508);
    vec2 a = mod(uv, Step) - Step / 2, b = mod(uv - Step / 2, Step) - Step / 2, q = abs(dot(a, a) < dot(b, b) ? a : b);
    return 0.5 - max(dot(q, vec2(0.5, 0.8660254)), q.x);
}

// One wall. ball: the place on the ball of radius 1; at: how far ahead; pixel: how wide a pixel is there, map units.
vec4 Wall(ShieldRow row, vec3 ball, float at, float solid, float pixel) {
    vec3 radii = Radii(row), n = normalize(ball / radii), fromCamera = ray * at, fromCenter = ball * radii;
    float facing = abs(dot(n, normalize(ray))), rim = pow(max(0, 1 - facing), 2.4); // rounded, facing may lie above 1
    // The lattice from above near the top, round the wall on the sides; a whole number of cells goes round.
    float round_ = atan(ball.z, ball.x) / Turn, girth = Turn * row.radius;
    float sides = FromEdge(vec2(round_ * max(1, round(girth / Cell)), fromCenter.y / Cell)), top = FromEdge(fromCenter.xz / Cell);
    float line = max(0.06, pixel / max(facing, 0.2) / Cell); // far away the lines are thinner than a pixel: wider and weaker, so they do not flicker
    float lattice = (1 - smoothstep(0, line, mix(sides, top, smoothstep(0.35, 0.75, abs(n.y))))) * 0.06 / line;
    float pulse = 0.75 + 0.25 * sin(time * 2 + (row.center.y + fromCenter.y) * 0.4 + round_ * Turn * round(row.radius * 0.15));
    float ripple = 0;
    for (int i = 0; i < 6; i++) {
        vec4 hit = row.struck[i];
        if (hit.w < 0) continue;
        float d = distance(fromCamera, FromCamera(view, hit.xyz)), front = (d - hit.w * 16) / 1.8;
        ripple += 1.3 * exp(-front * front) * max(0, 1 - hit.w / 1.1) + 2 * exp(-d * d / 9) * max(0, 1 - hit.w / 0.45);
    }
    vec2 onMap = row.center.xz + fromCenter.xz;
    float weak = 1 - clamp(row.health, 0, 1), flicker = weak * weak * (0.5 + 0.5 * sin(time * 23 + onMap.x));
    float a = 0.05 + 0.5 * rim + 0.16 * lattice * pulse * (0.35 + 0.65 * rim) + 0.75 * ripple + 0.35 * row.flash;
    a *= (1 - 0.5 * flicker) * row.shown * clamp((solid - at) / Soft, 0, 1);
    if (a > 0) a *= smoothstep(0.25, 0.8, Visibility(fog, onMap));
    vec3 c = row.tint * (0.75 + 0.9 * rim + 0.4 * lattice) + vec3(0.55, 0.8, 1) * (ripple + row.flash * 0.8);
    return vec4(c, clamp(a, 0, 0.9));
}

void main() {
    ShieldRow row = shields.rows[dome];
    // In the space where the dome is a ball of radius 1 round the origin: the point of the ray nearest to its middle, and how far that lies inside.
    vec3 radii = Radii(row), from = -FromCamera(view, row.center) / radii, along = ray / radii;
    float speed = length(along);
    vec3 way = along / speed;
    float middle = -dot(from, way);
    vec3 nearest = from + way * middle;
    float inside = 1 - dot(nearest, nearest), outline = clamp(inside / max(fwidth(inside), 1e-9), 0, 1);
    float pixel = length(fwidth(ray)) * 0.7;
    if (outline <= 0) discard;
    float half_ = sqrt(max(inside, 0)), in_ = (middle - half_) / speed, out_ = (middle + half_) / speed; // how far ahead the ray comes in and goes out
    float solid = AheadOf(view, texelFetch(FromTable(solidDepth, smoothing), ivec2(gl_FragCoord.xy), 0).r);
    float over = view.focus.y + view.offset.y - ground.waterLevel;
    if (ray.y < 0 && over > 0) solid = min(solid, -over / ray.y); // the water leaves no depth, and hides the wall below it
    vec4 back = out_ > 0 ? Wall(row, nearest + way * half_, out_, solid, pixel * out_) : vec4(0);
    vec4 front = in_ > view.toScreen[3][2] ? Wall(row, nearest - way * half_, in_, solid, pixel * in_) : vec4(0);
    back.a *= 0.45; // the wall behind is dimmer
    result = vec4(mix(back.rgb * back.a, front.rgb, front.a), front.a + back.a * (1 - front.a)) * outline;
}
