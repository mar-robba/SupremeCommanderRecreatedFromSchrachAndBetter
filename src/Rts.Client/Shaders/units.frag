#version 460
// Plain light on the model's own colors; the materials come with their textures.
#include "units-pass.glsl"
#include "world.glsl"
layout(location = 0) in vec3 place;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec4 color;
layout(location = 3) flat in uint army;
layout(location = 0) out vec4 result;
vec4 Seen(vec3 light) { return ToWorld(InHaze(fog, InFogOfWar(fog, light, OnMap(view, place).xz), place)); }

void main() {
    // Mat, in MeshBuilder.cs: 0 the army's color, 128 a light, the others the model's own color.
    vec3 own = color.rgb;
    if (abs(color.a - 128 / 255.0) < 0.05) { result = Seen(own); return; }
    if (color.a < 0.25) own = armies.colors[min(army, 31)].rgb * own.r;
    vec3 n = normalize(normal);
    result = Seen(own * SunAndSky(sun, n, SunShadow(sun, uvec2(shadowMap, shadowSampler), place, n)));
}
