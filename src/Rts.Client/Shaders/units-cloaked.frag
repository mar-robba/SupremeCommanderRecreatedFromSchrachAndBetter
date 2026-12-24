#version 460
// One's own unit that the enemy does not see: hardly there, its outline in the light of its army, ripples and a band that climbs it.
#include "units-over.glsl"
void main() {
    vec2 at = inModel.xz;
    float rim = pow(Rim(), 2.2), tag = color.a * 255;
    float ripples = Noises(sky, at * 2.6 + vec2(inModel.y * 1.7, 0) + vec2(0.9, -0.6) * time).r * Noises(sky, at.yx * 4.1 - vec2(0.5, 0.8) * time + inModel.y).g;
    float band = Lines(inModel.y + inModel.x * 0.07, 9, 3.2), lamp = OfLamp(tag) ? 1 : 0;
    vec3 own = OwnColor(color, army), light = own * (SkyLight(sun, normalize(normal)) * 0.35 + 0.1)
        + mix(vec3(0.62, 0.84, 1), armies.colors[min(army, 31)].rgb, 0.3) * (rim * 1.1 + ripples * 0.6 + band * 0.3) + color.rgb * lamp * 0.8;
    float covers = min(0.08 + 0.5 * rim + 0.25 * ripples + 0.1 * band + 0.25 * lamp, 0.85) * shown;
    result = vec4(light * covers, covers * 0.8);
}
