// What a solid unit that is small in the picture looks like: the whole of units-small.frag and of units-small-fading.frag. It is units-lit.glsl where
// a pixel is as large as a bevel: of what lies on the faces only light and dark are left.
#include "units-pass.glsl"
layout(location = 0) in vec4 placeAndRough;
layout(location = 1) in vec4 normalAndMetal;
layout(location = 2) in vec4 colorAndOpen;
layout(location = 3) in vec3 onFace;
layout(location = 4) flat in uint pattern; // never as a float between the corners: on a splinter of a triangle that comes out as the number of another texture
layout(location = 0) out vec4 result;
vec3 place = placeAndRough.xyz;
#include "units-light.glsl"

void Shade() {
    vec3 n = normalize(normalAndMetal.xyz);
    Face c = Face(colorAndOpen.rgb, 1, 0, max(-normalAndMetal.w, 0), vec2(0));
    vec2 made = vec2(placeAndRough.w, max(normalAndMetal.w, 0));
    vec3 leaning = n, lamp = colorAndOpen.rgb;
    float open = colorAndOpen.w;
    if ((pattern & TexturedBit) != 0) {
        CadTexel t = CadRead(cadMaterials.rows[pattern & 0xffffu], onFace.xy, place, leaning);
        c.color *= (pattern & TeamBit) != 0 ? vec3(t.light * 1.08) : t.color;
        CadGlow(c, lamp, t.emissive);
        made = vec2(mix(t.rough, 1, placeAndRough.w), t.metal);
        open = t.open;
    } else if (pattern != 0) { // the same at all corners of a triangle, so the four pixels that are read together go one way
        vec4 read = texture(FromTable(pattern & 0xfffu, materials.smoothing), onFace.xy);
        Patterned(c, read.r * LightestSkin, read.a, pattern);
    }
    c.color *= Dusty(onFace.z);
    result = Lit(c, leaning, n, made, open, lamp);
}
