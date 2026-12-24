// The whole of units-small.frag and of units-small-fading.frag.
#include "units-pass.glsl"
#include "units-light.glsl"
#include "world.glsl"
layout(location = 0) in vec3 place;
layout(location = 1) in vec3 still;
layout(location = 2) in vec3 ofSun;
layout(location = 3) in vec4 onFace;
layout(location = 0) out vec4 result;

void Shade() {
    vec3 light = (still + ofSun * SunShadow(sun, uvec2(shadowMap, shadowSampler), place, vec3(0))) * Dusty(onFace.w);
    if (onFace.z != 0) { // the same number at all corners of a triangle, so the four pixels that are read together go one way
        vec4 read = texture(FromTable(uint(abs(onFace.z) + 0.5), materials.smoothing), onFace.xy);
        light *= read.r * LightestSkin * (onFace.z < 0 ? mix(0.1, 1, smoothstep(0.35, 0.65, read.a)) : 1);
    }
    result = ToWorld(InHaze(fog, InFogOfWar(fog, light, OnMap(view, place).xz), place));
}
