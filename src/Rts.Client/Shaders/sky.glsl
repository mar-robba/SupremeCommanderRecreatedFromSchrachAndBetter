// The sky, what lies round the map, the shade of the clouds and the light that waves throw on the sea bed. The C# twin: FrameData.cs.
#ifndef SKY_GLSL
#define SKY_GLSL
#extension GL_EXT_buffer_reference : require
#include "table.glsl"
#include "sun.glsl"
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Sky {
    vec3 horizon; float discFrom;       // cos of the angle where the sun's disc begins
    vec3 top; float discGain;           // above 1: bloom takes it
    vec3 abyss; float cloudsFrom;       // the noise from which on there is cloud
    vec3 cloudThin; float cloudHeight;  // of the plane of the clouds above the camera, or above the ground they shade
    vec3 cloudThick; float shade;       // of the sun that a cloud takes from the ground; 0 = no shade
    vec2 drift0, drift1;                // how far the wind has carried the two layers
    vec2 toCloud;                       // from a place on the ground to the cloud between it and the sun
    uint noise, repeating;
    float caustics;                     // strength on the sea bed; 0 = none
    float time;
    vec2 unused;
};

// Four noises at once: each between the values of the four corners of its cell. It repeats after 256 cells.
vec4 Noises(Sky sky, vec2 p) {
    vec2 cell = floor(p), f = p - cell;
    return textureLod(FromTable(sky.noise, sky.repeating), (cell + f * f * (3 - 2 * f) + 0.5) / 256, 0);
}

const vec2 CloudStep = vec2(17.1, 9.7); // from an octave to the next, with a scale of 2.03

float ThinClouds(Sky sky, vec2 at) {
    vec2 p = (at - sky.drift1) / 70;
    return Noises(sky, p).b * 0.62 + Noises(sky, p * 2.07 + vec2(5.2, 1.3)).a * 0.38;
}

float Cover(Sky sky, float noise) { return smoothstep(sky.cloudsFrom - 0.04, sky.cloudsFrom + 0.16, noise); }

// What lies in a direction of length 1 seen from a place on the map, where no ground is.
vec3 SkyColor(Sky sky, Sun sun, vec2 from, vec3 dir) {
    float y = dir.y;
    if (y <= 0) return mix(sky.horizon, sky.abyss, pow(min(-y * 1.6, 1), 0.6));
    float toSun = max(dot(dir, sun.direction.xyz), 0);
    vec3 c = mix(sky.horizon, sky.top, pow(y, 0.55));
    c += sun.color.rgb * (pow(toSun, 6) * 0.14 + pow(toSun, 48) * 0.3 + smoothstep(sky.discFrom - 0.00015, sky.discFrom + 0.00004, toSun) * sky.discGain);
    vec2 at = from + dir.xz * (sky.cloudHeight / (y + 0.08)), p = (at - sky.drift0) / 180;
    float thick = 0;
    for (int octave = 0; octave < 4; octave++, p = p * 2.03 + CloudStep) thick += Noises(sky, p)[octave] * exp2(-1 - octave);
    float cloud = Cover(sky, thick * 0.72 + ThinClouds(sky, at) * 0.28) * smoothstep(0, 0.22, y);
    vec3 lit = mix(sky.cloudThin, sky.cloudThick, smoothstep(0.55, 1, cloud) * 0.3) * (0.82 + 0.35 * pow(toSun, 3));
    return mix(c, mix(sky.horizon, lit, smoothstep(0, 0.3, y) * 0.5 + 0.5), cloud * 0.92);
}

// A direction above the horizon as a place in the sky's picture (sky-picture.frag), from 0,0 to 1,1, and back: the horizon is the edge, straight up the
// middle, and no direction gets many more texels than another.
vec2 SkyPlace(vec3 dir) {
    vec2 p = dir.xz / (abs(dir.x) + abs(dir.y) + abs(dir.z));
    return vec2(p.x + p.y, p.y - p.x) * 0.5 + 0.5;
}
vec3 SkyDirection(vec2 place) {
    vec2 q = place * 2 - 1, p = vec2(q.x - q.y, q.x + q.y) * 0.5;
    return normalize(vec3(p.x, 1 - abs(p.x) - abs(p.y), p.y));
}

// What the clouds leave of the sun on the ground, 1 = all: the same clouds, with two octaves of the four.
float SunThroughClouds(Sky sky, vec2 onMap) {
    if (sky.shade <= 0) return 1;
    vec2 at = onMap + sky.toCloud, p = (at - sky.drift0) / 180;
    float thick = (Noises(sky, p).r * 0.5 + Noises(sky, p * 2.03 + CloudStep).g * 0.25) * 1.253;
    return 1 - sky.shade * Cover(sky, thick * 0.72 + ThinClouds(sky, at) * 0.28);
}

// The bright net on the bed of shallow water: where two moving noises are equal.
float Caustics(Sky sky, vec2 onMap, float depth) {
    if (sky.caustics <= 0 || depth <= 0) return 0;
    vec2 p = onMap * 0.55;
    float t = sky.time;
    float wide = 1 - min(abs(Noises(sky, p + t * vec2(0.31, 0.19)).r - Noises(sky, p * 1.37 + t * vec2(-0.23, 0.29) + 3.7).g) * 4.2, 1);
    float fine = 1 - min(abs(Noises(sky, p * 2.3 + t * vec2(-0.41, 0.27) + 9.1).b - Noises(sky, p * 2.9 + t * vec2(0.37, 0.33) + 1.9).a) * 5, 1);
    return (pow(wide, 4) + pow(fine, 4) * 0.5) * smoothstep(0, 0.35, depth) * exp(-depth * 0.22) * sky.caustics;
}
#endif
