#version 460
#extension GL_GOOGLE_include_directive : require
// The upper half of the sky by direction (SkyPlace of sky.glsl), for what mirrors it: a mirror asks for one texel instead of seven.
#include "sky.glsl"
layout(push_constant) uniform SkyPictureParameters { Sun sun; Sky sky; vec2 from; float texel; };
layout(location = 0) out vec4 result;
void main() {
    vec3 sum = vec3(0); // of four places in the texel: low in the sky the clouds are finer than it, and one place would twinkle as they drift
    for (int i = 0; i < 4; i++) {
        vec2 at = gl_FragCoord.xy + vec2(i & 1, i >> 1) * 0.5 - 0.25;
        sum += min(SkyColor(sky, sun, from, SkyDirection(at * texel)), vec3(1)); // without the sun's disc: it is smaller than a texel
    }
    result = vec4(sum / 4, 1);
}
