// What the looks over the picture have in common. They only add light or cover a little, so neither the order of the faces nor that of the units shows.
#include "units-pass.glsl"
#include "units-look.glsl"
layout(location = 0) in vec3 place;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec4 color;
layout(location = 3) in vec4 inModel;
layout(location = 4) flat in uint army;
layout(location = 0) out vec4 result;

// How flat the face is seen: 0 from the front, 1 along it.
float Rim() { return 1 - abs(dot(normalize(normal), normalize(place))); }
// Lines that climb the model; gone where they are finer than two pixels.
float Lines(float height, float often, float fast) {
    float wide = fwidth(height) * often / 6.2832;
    return smoothstep(0.55, 1, sin(height * often - time * fast) * 0.5 + 0.5) * (1 - smoothstep(0.25, 0.5, wide));
}
