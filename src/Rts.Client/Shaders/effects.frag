#version 460
#extension GL_GOOGLE_include_directive : require
// The shapes of the effects. Out: premultiplied; what adds its light has a small alpha or none.
#include "view.glsl"
#include "sun.glsl"
#include "lights.glsl"
#include "ground.glsl"
#include "effects.glsl"
layout(location = 0) in vec2 inside;
layout(location = 1) in vec3 fromCamera;
layout(location = 2) flat in uint kind;
layout(location = 3) flat in float seed;
layout(location = 4) flat in vec4 color;
layout(location = 5) flat in float size;
layout(location = 6) flat in float page;
layout(location = 7) flat in vec3 heatColor;
layout(location = 8) flat in vec2 sunSide;
layout(location = 0) out vec4 result;

float Hash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float Noise(vec2 p) {
    vec2 i = floor(p), f = fract(p), u = f * f * (3 - 2 * f);
    return mix(mix(Hash(i), Hash(i + vec2(1, 0)), u.x), mix(Hash(i + vec2(0, 1)), Hash(i + vec2(1, 1)), u.x), u.y);
}

// From 1 at "full" to 0 at "none" (smoothstep with its edges turned round is not defined).
float Fades(float none, float full, float x) { return 1 - smoothstep(full, none, x); }

// Smoke as a ball that faces the camera: the side to the sun is brighter, fires near it glow in it.
vec3 LitSmoke(vec3 c, vec2 p, float puff) {
    vec2 q = p + (vec2(puff, Noise(p * 4.1 + seed * 3)) - 0.5) * 0.7;
    vec3 right = normalize(vec3(view.toScreen[0][0], view.toScreen[1][0], view.toScreen[2][0])), up = -normalize(vec3(view.toScreen[0][1], view.toScreen[1][1], view.toScreen[2][1]));
    vec3 n = normalize(right * q.x + up * q.y - normalize(fromCamera) * sqrt(max(0.2, 1 - dot(q, q))));
    c *= mix(0.58, 1.18, clamp(dot(n, sun.direction.xyz) * 0.6 + 0.4, 0, 1));
    return c + LightsIn(lights, OnMap(view, fromCamera)) * (0.12 + 0.5 * dot(c, vec3(0.333))) * (0.6 + 0.4 * puff);
}

// A page of a book: x = light from above, y = heat, z = half + half of light from the right less that from the left, w = how much it covers.
vec4 PageAt(float number, vec2 p, float book) {
    vec2 cell = vec2(mod(number, PagesAcross), floor(number / PagesAcross)), within = clamp(vec2(p.x, -p.y) * 0.5 + 0.5, 0.5 / PageSide, 1 - 0.5 / PageSide);
    vec2 size = vec2(textureSize(FromTable(books, smoothing), 0));
    return texture(FromTable(books, smoothing), ((cell + within) * PageSide + vec2(0, book * PagesAcross * PageSide)) / size);
}

// The owner's laboratory draws its previews with the same sums (src/effetti/anteprima/forme.py).
vec3 FromBook(vec2 p, vec3 smoke, float heat, out float covers) {
    covers = 0;
    if (books == 0) return smoke;
    bool mirrored = (kind >> 20 & 1) != 0;
    if (mirrored) p.x = -p.x;
    float at = clamp(page, 0, 1) * (PagesAcross * PagesAcross - 1), first = min(floor(at), PagesAcross * PagesAcross - 2);
    float book = float(kind >> 17 & 7);
    vec4 seen = mix(PageAt(first, p, book), PageAt(first + 1, p, book), at - first);
    covers = seen.w;
    float light = 0.38 + 0.62 * seen.x * (0.6 + 0.4 * sunSide.y) + (seen.z * 2 - 1) * 0.45 * (mirrored ? -sunSide.x : sunSide.x);
    vec3 c = smoke * clamp(light, 0.12, 1.5);
    if (litSmoke != 0) c += LightsIn(lights, OnMap(view, fromCamera)) * (0.12 + 0.5 * dot(smoke, vec3(0.333))) * (0.5 + 0.5 * seen.x);
    float h = clamp(seen.y * heat, 0, 1.6);
    // The hue of a fire is written here: where it is too bright the picture keeps the hue (scene-composite.frag), so a strong red would stay red.
    vec3 glows = dot(heatColor, heatColor) == 0 ? vec3(1, min(0.16 + 0.62 * h, 0.92), min(0.03 + 0.4 * pow(h, 2.5), 0.8)) * 1.15 * pow(h, 1.15) : mix(heatColor, vec3(1), min(h * h * h, 1)) * h * 1.8;
    return c + glows * hot;
}

void main() {
    vec2 p = inside;
    float r = length(p), a = 0;
    uint shape = kind & 0xff;
    vec3 c = color.rgb;
    if (shape == Glow) {
        a = max(0, 1 - r);
        a *= a;
        c = mix(c, vec3(hot), Fades(0.55, 0, r) * 0.6);
    } else if (shape == Smoke) {
        float puff = Noise(p * 2.3 + seed * 17) * 0.6 + Noise(p * 5 - seed * 7) * 0.4;
        a = Fades(1, 0.3, r + (puff - 0.5) * 0.55);
        c *= 0.8 + 0.4 * puff;
        if (litSmoke != 0) c = LitSmoke(c, p, puff);
    } else if (shape == Ring) {
        a = Fades(0.14, 0, abs(r - 0.82)) + 0.15 * Fades(0.82, 0.3, r);
    } else if (shape == Streak) {
        float x = abs(p.x), head = smoothstep(-0.2, 1, p.y);
        a = (1 - smoothstep(0, 1, x)) * Fades(1, 0.55, abs(p.y)) * (0.35 + 0.65 * head);
        c = mix(c, vec3(hot), Fades(0.35, 0, x) * 0.6 * head);
    } else if (shape == Disk) {
        a = Fades(1, 0.8, r);
    } else if (shape == Scorch) {
        float burnt = Noise(p * 3 + seed * 11) * 0.7 + Noise(p * 7 + seed * 5) * 0.3;
        a = Fades(1, 0.25, r + (burnt - 0.5) * 0.7);
        c *= 0.7 + 0.5 * burnt;
    } else if (shape == Fire) {
        float flame = Noise(p * 3 + seed * 13 + time * 1.5) - 0.5;
        a = Fades(1, 0.35, r + flame * 0.5);
        c = mix(c, vec3(1, 0.95, 0.8) * hot, Fades(0.6, 0, r + flame * 0.3) * 0.8);
    } else if (shape == Ribbon) {
        a = 1 - smoothstep(0.2, 1, abs(p.x));
        if (litSmoke != 0) c *= mix(0.8, 1.1, clamp(sun.direction.y, 0, 1));
    } else if (shape == Book) {
        c = FromBook(p, c, seed, a);
    } else if (shape == Spark) { // a piece of lightning: a white core in a blue glow
        float along = p.y * 3 + seed, crooked = (Noise(vec2(along, seed)) + 0.5 * Noise(vec2(along * 2.7, seed + 9)) - 0.75) * 1.3 * (1 - p.y * p.y); // both ends stay where the next piece begins
        float x = min(abs(p.x - crooked), 1), core = Fades(0.16, 0.03, x);
        a = (0.45 * pow(1 - x, 3) + 0.55 * core) * Fades(1, 0.6, abs(p.x)) * Fades(1, 0.9, abs(p.y));
        c = mix(c, vec3(0.85, 0.93, 1) * hot, core);
    } else if (shape == Field) { // of a stealth field, in map units: a fill that rises to the line, the line 0.35 inside the edge of the net, a slow shimmer along it
        float reach = size / 2 - 0.35, past = r * size / 2 - reach, line = clamp(past / 1.1 + 1, 0, 1);
        if (past < -0.28 * reach || past > 0.35) discard;
        float shimmer = 0.7 + 0.3 * sin(atan(p.y, p.x) * 10 - time * 1.3);
        a = (0.17 * smoothstep(-0.28 * reach, -1.1, past) + 0.83 * line * line * shimmer) * Fades(0.35, 0, past);
    } else { // debris: a broken piece, no two alike, of two faces; whole until the last third of its life, for a pale square is no piece
        float inwards = 1;
        for (int i = 0; i < 5; i++) {
            float turn = (i + 0.5 * Hash(vec2(i, seed * 97))) * 1.2566;
            inwards = min(inwards, 0.4 + 0.45 * Hash(vec2(seed * 53, i)) - dot(p, vec2(cos(turn), sin(turn))));
        }
        a = clamp(inwards / max(fwidth(inwards), 1e-4) + 0.5, 0, 1) * min(3, 1 / max(color.a, 0.01));
        c *= p.x * (seed - 0.5) + p.y * 0.4 > 0.1 * seed ? 1.5 : 0.75;
    }
    if (solidDepth != 0 && (kind >> 8 & 1) == 0 && (shape == Smoke || shape == Fire || shape == Glow || shape == Book)) { // no hard line where it meets the ground or a hull
        float behind = AheadOf(view, texelFetch(FromTable(solidDepth, smoothing), ivec2(gl_FragCoord.xy), 0).r);
        a *= clamp((behind - AheadOf(view, gl_FragCoord.z)) / min(size * 0.35, shape == Smoke || shape == Book ? 1.5 : 0.8), 0, 1);
    }
    a = clamp(a * color.a, 0, 1);
    // Fire and glow add their light, and hide a part of what is behind them: of a hundred fires in one place the front ones are seen, not a white hole.
    float hides = (kind >> 16 & 1) == 0 ? 1 : shape == Fire || shape == Glow ? 0.4 : 0;
    result = vec4(c * a, a * hides);
}
