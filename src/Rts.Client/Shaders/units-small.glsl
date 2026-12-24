// What a solid unit that is small in the picture looks like: the whole of units-small.frag and of units-small-fading.frag. It is units-lit.glsl where
// a pixel is as large as a bevel: of what lies on the faces only light and dark are left.
#include "units-pass.glsl"
layout(location = 0) in vec4 placeAndRough;
layout(location = 1) in vec4 normalAndMetal;
layout(location = 2) in vec4 colorAndOpen;
layout(location = 3) in vec4 onFace;
layout(location = 0) out vec4 result;
vec3 place = placeAndRough.xyz;
#include "units-light.glsl"

void Shade() {
    vec3 n = normalize(normalAndMetal.xyz);
    Face c = Face(colorAndOpen.rgb, 1, 0, max(-normalAndMetal.w, 0), vec2(0));
    uint bits = uint(onFace.z + 0.5); // the same at all corners of a triangle, so the four pixels that are read together go one way
    if (bits != 0) {
        vec4 read = texture(FromTable(bits & 0xfffu, materials.smoothing), onFace.xy);
        Patterned(c, read.r * LightestSkin, read.a, bits);
    }
    c.color *= Dusty(onFace.w);
    result = Lit(c, n, n, vec2(placeAndRough.w, max(normalAndMetal.w, 0)), colorAndOpen.w, colorAndOpen.rgb);
}
