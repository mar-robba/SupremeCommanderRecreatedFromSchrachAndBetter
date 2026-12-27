#version 460
// The part of a unit that is still to be built, or to arrive: light in its shape, brighter where the work is.
#include "units-over.glsl"
void main() {
    float rim = Rim(), lines = Lines(inModel.y, 26, 5), works = exp(-max(inModel.w, 0) * 2.5);
    if (inModel.w < 0) discard;
    float strong = (0.07 + 0.42 * rim * rim + 0.1 * lines + 0.16 * works) * shown;
    result = vec4(mix(BuildLight, OwnColor(color, army), 0.25) * strong, strong * 0.45);
}
