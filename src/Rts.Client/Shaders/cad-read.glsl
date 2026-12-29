// (TX1) What a pixel reads of the material of a CAD model, for fragment shaders: units-light.glsl, stage.frag.
#ifndef CAD_READ_GLSL
#define CAD_READ_GLSL
#include "cad-material.glsl"
#include "table.glsl"
struct CadTexel {
    vec3 color;
    float light; // of the image alone, without the factor: what a piece of the army takes
    vec3 emissive;
    float rough;
    float metal;
    float open;  // 1 = not shaded
};

// n comes back leaning as the normal map says. The frame is made of the steps of the place and of the image from this pixel to
// the next (no tangents in the corners): call it in a branch only when the whole triangle goes the same way. The image's rows
// run from the top, its green points up (glTF, OpenGL direction).
CadTexel CadRead(CadMaterialRow m, vec2 uv, vec3 place, inout vec3 n) {
    CadTexel t = CadTexel(m.base.rgb, 1, m.emissive.rgb, m.rough, m.metal, 1);
    if (m.baseMap != NoMap) {
        vec3 texel = texture(FromTable(m.baseMap, m.smoothing), uv).rgb;
        t.color *= texel;
        t.light = dot(texel, vec3(0.2126, 0.7152, 0.0722));
    }
    if (m.ormMap != NoMap) {
        vec3 orm = texture(FromTable(m.ormMap, m.smoothing), uv).rgb;
        t.open = orm.r;
        t.rough *= orm.g;
        t.metal *= orm.b;
    }
    if (m.glowMap != NoMap) t.emissive *= texture(FromTable(m.glowMap, m.smoothing), uv).rgb;
    if (m.normalMap != NoMap) {
        vec3 map = texture(FromTable(m.normalMap, m.smoothing), uv).xyz * 2 - 1;
        map.xy *= m.emissive.w;
        vec3 stepX = dFdx(place), stepY = dFdy(place);
        vec2 uvX = dFdx(uv), uvY = dFdy(uv);
        vec3 beside = cross(stepY, n), above = cross(n, stepX);
        float side = sign(dot(stepX, beside)); // the screen's handedness
        vec3 along = (beside * uvX.x + above * uvY.x) * side, down = (beside * uvX.y + above * uvY.y) * side;
        float most = max(dot(along, along), dot(down, down));
        if (most > 0) n = normalize((along * map.x - down * map.y) * inversesqrt(most) + n * max(map.z, 0.001));
    }
    return t;
}
#endif
