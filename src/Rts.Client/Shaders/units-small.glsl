// What a solid unit that is small in the picture looks like: the whole of units-small.frag and of units-small-fading.frag. It is units-lit.glsl where
// a pixel is as large as a bevel: of what lies on the faces only light and dark are left.
#include "units-pass.glsl"
layout(location = 0) in vec4 placeAndOpen;
layout(location = 1) in vec4 normalAndAlong;
layout(location = 2) in vec4 colorAndAlong;
layout(location = 3) flat in uvec4 made; // the number of a pattern never goes as a float between the corners: on a splinter of a triangle that comes out as another texture's
layout(location = 0) out vec4 result;
vec3 place = placeAndOpen.xyz;
#include "units-light.glsl"

void Shade() {
    vec3 n = normalize(normalAndAlong.xyz);
    vec4 surface = unpackUnorm4x8(made.y);
    Face c = Face(colorAndAlong.rgb, 1, 0, surface.z, vec2(0));
    if (made.x != 0) { // the same at all corners of a triangle, so the four pixels that are read together go one way
        vec4 read = texture(FromTable(made.x & 0xfffu, materials.smoothing), vec2(normalAndAlong.w, colorAndAlong.w));
        Patterned(c, read.r * LightestSkin, read.a, made.x);
    }
    c.color *= Dusty(dot(UpOf(made.z), place) - uintBitsToFloat(made.w));
    result = Lit(c, n, n, surface.xy, placeAndOpen.w, colorAndAlong.rgb);
}
