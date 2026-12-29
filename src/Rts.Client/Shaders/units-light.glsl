// What a pixel of a unit looks like once its face is known: the same for the units near the camera (units-lit.glsl) and for those that are
// small in the picture (units-small.glsl), so that no unit changes its color where it goes from one to the other.
#include "units-look.glsl"
#include "world.glsl"
#include "cad-read.glsl"
struct Face {
    vec3 color;
    float gloss; // of what the surface mirrors
    float bare;  // paint gone, steel shows
    float glow;
    vec2 rise;   // how much what lies on the face lifts it from this pixel to the next, right and down the screen, map units
};

// Own light of a textured material: the lamp of Lit.
void CadGlow(inout Face c, inout vec3 lamp, vec3 emissive) {
    float most = max(emissive.r, max(emissive.g, emissive.b));
    if (most <= 0) return;
    c.glow = max(c.glow, min(most, 1));
    lamp = emissive / min(most, 1);
}

vec3 Steel(float light) { return vec3(0.42, 0.41, 0.39) * (0.6 + 0.4 * light); }

// What the pattern of a layer does to a face. mode, automatic, ofArmy and holes: as PatternBits packs them.
void Patterned(inout Face c, float light, float mask, uint bits) {
    uint mode = bits >> 12 & 3u;
    bool automatic = (bits & AutomaticBit) != 0;
    if ((bits & HolesBit) != 0) c.color *= mix(0.1, 1, smoothstep(0.35, 0.65, mask));
    else if (mode == 1) {
        c.bare = mask * ((bits & OfArmyBit) != 0 ? 1 : 0.5);
        c.color = mix(c.color, Steel(light), c.bare);
    } else if (mode == 2) c.glow *= automatic ? mix(0.6, 1, mask) : mask;
    c.color *= light;
    c.gloss *= mix(0.45, 1, min(light, 1));
}

// What a smooth surface shows of the sky in a direction; the rougher, the more only its light.
vec3 SkyMirrored(vec3 dir, float rough) {
    vec3 dull = SkyLight(sun, dir);
    float clear = (1 - smoothstep(0.1, 0.6, rough)) * smoothstep(-0.05, 0.15, dir.y);
    return clear > 0 ? mix(dull, mix(sky.horizon, sky.top, pow(max(dir.y, 0), 0.55)), clear) : dull;
}

// The last step of every unit. n: as the face leans; flat_: as the model has it; made: rough and metal; open: to the light from all sides, the
// rest is shaded by the model itself; lamp: the color of a light. It takes steps between pixels: never in a branch.
vec4 Lit(Face c, vec3 n, vec3 flat_, vec2 made, float open, vec3 lamp) {
    vec3 onMap = OnMap(view, place), turnX = dFdx(n), turnY = dFdy(n), light;
    float lit = SunShadow(sun, uvec2(shadowMap, shadowSampler), place, flat_) * SunThroughClouds(sky, onMap.xz);
    if ((looks & WithSurfaces) != 0) {
        vec3 toEye = -normalize(place);
        float metal = mix(made.y, 0.85, c.bare), rough = mix(made.x, 0.32, c.bare);
        // What turns much within a pixel mirrors like something rougher: no sparks that come and go.
        rough = sqrt(sqrt(rough * rough * rough * rough + min(0.25 * (dot(turnX, turnX) + dot(turnY, turnY)), 0.18)));
        vec3 dull = c.color * (1 - 0.75 * metal), head = mix(vec3(0.04), c.color, metal);
        vec3 mirrored = head + (max(vec3(1 - rough), head) - head) * pow(1 - clamp(dot(n, toEye), 0, 1), 5);
        light = dull * (SkyLight(sun, n) * (0.95 * open) + sun.color.rgb * (max(dot(n, sun.direction.xyz), 0) * mix(0.3, 0.95, lit) * (0.65 + 0.35 * open)) + LightsOn(lights, onMap, n))
            + (SunGloss(sun, n, toEye, head, rough) * lit + SkyMirrored(reflect(-toEye, n), rough) * mirrored) * (c.gloss * open);
    } else light = c.color * (SunAndSky(sun, n, lit) + LightsOn(lights, onMap, n));
    light = mix(light, lamp * (1.6 * emissive), c.glow);
    return ToWorld(InHaze(fog, InFogOfWar(fog, light, onMap.xz), place));
}
