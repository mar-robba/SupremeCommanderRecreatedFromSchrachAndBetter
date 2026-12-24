#version 460
#extension GL_GOOGLE_include_directive : require
// What stands above the water as it shows in it, half the size of the picture: its color times how much it counts, and that in alpha. From the still
// surface the light is followed back over the screen until it goes behind something. What the screen does not hold is not found: there the sky stays.
#include "view.glsl"
#include "table.glsl"
layout(push_constant) uniform MirrorParameters { View view; vec2 pixels; float level, highest; uint picture, solidDepth, smoothing; };
layout(location = 0) out vec4 result;
const int Steps = 16, Halvings = 6;

vec2 Pixel(vec4 at) { return clamp((at.xy / at.w * 0.5 + 0.5) * pixels, vec2(0.5), pixels - 0.5); }
// 16 different parts of a step, each once in every 4 x 4 pixels: water.frag takes their mean.
float Start() {
    ivec2 at = ivec2(gl_FragCoord.xy);
    int x = at.x ^ at.y;
    return ((x & 1) * 8 + (at.y & 1) * 4 + (x & 2) + (at.y >> 1 & 1) + 0.5) / 16;
}

// How far behind the solid thing in its pixel a place lies, in map units; below 0: before it.
float Behind(vec4 at) { return at.w - AheadOf(view, texelFetch(FromTable(solidDepth, smoothing), ivec2(Pixel(at)), 0).r); }

void main() {
    result = vec4(0);
    vec3 ray = Ray(view, (floor(gl_FragCoord.xy) * 2 + 0.5) / pixels * 2 - 1);
    float eye = view.focus.y + view.offset.y - level; // above the water
    if (ray.y >= 0 || eye <= 0) return;
    vec3 onWater = ray * (eye / -ray.y);
    vec4 first = ToScreen(view, onWater), way = view.toScreen * vec4(onWater.x, -onWater.y, onWater.z, 0); // as long as from the camera to the water
    if (Behind(first) > 0) return; // something stands before the water

    float end = highest / eye; // of the way: where nothing is any more, or the edge of the picture
    vec4 inside = first.w + vec4(first.xy, -first.xy), more = way.w + vec4(way.xy, -way.xy);
    for (int i = 0; i < 4; i++) if (more[i] < 0) end = min(end, -inside[i] / more[i]);
    end *= 0.99;

    float last = first.w + end * way.w, before = 0, start = Start();
    bool hidden = false;
    for (int i = 0; i < Steps; i++) {
        float k = (i + start) / Steps; // even on the screen, but shorter close to the water: what stands at the shore begins there
        k *= k;
        float now = end * k * first.w / mix(last, first.w, k), behind = Behind(first + way * now);
        bool entered = behind > 0 && !hidden;
        hidden = behind > 0;
        if (entered && behind < 1.5 + 1.5 * (now - before) * length(onWater)) { // deeper: it only passes behind something that stands before it
            for (int j = 0; j < Halvings; j++) {
                float half_ = (before + now) / 2;
                if (Behind(first + way * half_) > 0) now = half_; else before = half_;
            }
            vec2 pixel = Pixel(first + way * now), side = min(pixel, pixels - pixel) / pixels;
            result = vec4(textureLod(FromTable(picture, smoothing), pixel / textureSize(FromTable(picture, smoothing), 0), 0).rgb, 1) * smoothstep(0, 0.08, min(side.x, side.y));
            return;
        }
        before = now;
    }
}
