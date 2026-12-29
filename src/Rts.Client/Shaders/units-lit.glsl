// What a solid unit near the camera looks like: the whole of units.frag and of units-fading.frag.
#include "units-pass.glsl"
layout(location = 0) in vec3 place;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec4 color;
layout(location = 3) in vec4 inModel;
layout(location = 4) in vec3 normalInModel;
layout(location = 5) in vec4 edges;
layout(location = 6) in vec3 onFace;
layout(location = 7) flat in uvec3 skinArmyTint;
layout(location = 8) flat in vec4 surface;
layout(location = 0) out vec4 result;
#include "units-light.glsl"

// The grain by which units go out where the icons take over: it stands still on the screen.
bool Faded() { return shown < 1 && fract(52.9829189 * fract(dot(floor(gl_FragCoord.xy), vec2(0.06711056, 0.00583715)))) >= shown; }

// The pattern of a layer at a place counted in repeats, with its steps to the next pixels: how light, and the mask.
vec2 Pattern(SkinLayer layer, vec2 at, vec2 stepX, vec2 stepY, float part, inout vec2 rise) {
    vec4 read = textureGrad(FromTable(layer.pattern, materials.smoothing), at, stepX, stepY);
    vec2 slope = (read.gb * 255 - 128) / 127 * (materials.steepest * layer.bump * part);
    rise += vec2(dot(slope, stepX), dot(slope, stepY));
    return vec2(read.r * LightestSkin, read.a);
}

// Panels, rivets, worn edges and dirt. fine: 1 near, 0 where a pixel is as large as a bevel and only light and dark are left.
void Covered(inout Face c, uint skin, bool ofArmy, float fine) {
    SkinLayer layer = materials.layers[(skin & 0xffu) - 1];
    if (layer.pattern == 0) return;
    bool automatic = (skin & 0x8000u) != 0;
    float repeats = unpackHalf2x16(skin).y, scale = automatic ? surface.z : 1;
    vec2 flat_, flatX, flatY, read = vec2(0); // the place on the face, map units, and its steps
    if (automatic) {
        bool track = IsTrack(color);
        vec3 p = inModel.xyz, stepX = dFdx(p), stepY = dFdy(p), a = abs(normalInModel);
        float ran = track ? onFace.x : 0; // the links run, the hull does not: ahead on top, down in front, back below, up behind
        vec2 links = vec2(0, p.y > onFace.y ? -ran : ran), ends = vec2(0, normalInModel.z > 0 ? -ran : ran);
        int main_ = MainAxis(normalInModel);
        vec3 parts = vec3(0);
        parts[main_] = 1;
        if (fine > 0) {
            parts = a * a * a * a;
            parts = max(parts / dot(parts, vec3(1)) - 0.1, 0); // most faces look along one axis: one reading
            parts /= dot(parts, vec3(1));
        }
        for (int i = 0; i < 3; i++)
            if (parts[i] > 0) read += parts[i] * Pattern(layer, (Along(i, p, track) + (i == 2 ? ends : links)) * repeats, Along(i, stepX, track) * repeats, Along(i, stepY, track) * repeats, parts[i] * fine, c.rise);
        flat_ = Along(main_, p, track) + (main_ == 2 ? ends : links);
        flatX = Along(main_, stepX, track);
        flatY = Along(main_, stepY, track);
    } else {
        flat_ = onFace.xy;
        flatX = dFdx(onFace.xy);
        flatY = dFdy(onFace.xy);
        vec2 down = vec2(1, -1) * abs(repeats); // the rows of the atlas run from the top
        read = Pattern(layer, onFace.xy * down, flatX * down, flatY * down, fine, c.rise);
    }
    Patterned(c, read.x, read.y, PatternBits(skin, layer, ofArmy));
    if (fine <= 0) return;
    if (automatic && IsTrack(color) && onFace.y > 0) { // wide links: the small ones pass by faster than a frame can show
        float link = fract(flat_.y / (0.9 * onFace.y));
        c.color *= mix(1, mix(0.45, 1.3, smoothstep(0.08, 0.22, link) * (1 - smoothstep(0.7, 0.86, link))), fine);
    }

    // Towards the nearest edge the face bends down, and the paint is worn there; a dark line along the inside sets the plates apart.
    vec4 edgesX = dFdx(edges), edgesY = dFdy(edges);
    int near = edges.x <= min(edges.y, min(edges.z, edges.w)) ? 0 : edges.y <= min(edges.z, edges.w) ? 1 : edges.z <= edges.w ? 2 : 3;
    float edge = max(edges[near], 0), wide = 0.045 * scale;
    if (edge < 1.6 * wide) {
        float bend = max(1 - edge / wide, 0) * fine;
        c.rise += 1.1 * bend * vec2(edgesX[near], edgesY[near]);
        float worn = 0.6 * bend * (materials.wear == 0 ? 0.5 : smoothstep(0.3, 0.7, textureLod(FromTable(materials.wear, materials.smoothing), flat_ * 0.45, 0).a));
        c.color = mix(c.color, Steel(read.x) * 1.35, worn);
        c.bare = max(c.bare, worn);
        c.gloss += bend * 0.9;
        if (automatic) c.color *= 1 - 0.22 * fine * smoothstep(0.55 * wide, wide, edge) * (1 - smoothstep(wide, 1.6 * wide, edge));
    }
    // A row of rivets along each edge.
    if (layer.rivet > 0 && edges.w < 999 && edge < 0.13 * scale) {
        int beside = (near + 3) % 4;
        float pitch = 0.17 * scale, size = 0.026 * scale;
        vec2 q = vec2((fract(edges[beside] / pitch) - 0.5) * pitch, edge - 0.1 * scale) / size;
        float dome = max(1 - dot(q, q), 0) * fine;
        vec2 slope = q * (-4 * dome * 0.012 * scale / size);
        c.rise += vec2(dot(slope, vec2(edgesX[beside], edgesX[near])), dot(slope, vec2(edgesY[beside], edgesY[near])));
        c.color *= 1 + 0.35 * dome;
    }
    // Dirt runs down the walls. The steps before the branch: on a round body it can differ between neighbours.
    float downX = dFdx(inModel.w), downY = dFdy(inModel.w);
    if (abs(normalInModel.y) < 0.75 && materials.grime != 0) {
        vec2 down = vec2(1, -1) * 0.3;
        float dirt = textureGrad(FromTable(materials.grime, materials.smoothing), vec2(flat_.x, inModel.w) * down, vec2(flatX.x, downX) * down, vec2(flatY.x, downY) * down).a;
        c.color *= mix(1, clamp(2.1 - 2.2 * dirt, 0.55, 1.15), fine);
    }
}

// The face as it leans with what lies on it: Mikkelsen, bump mapping without a table of tangents.
vec3 Leaning(vec3 n, vec2 rise) {
    vec3 stepX = dFdx(place), stepY = dFdy(place), x = cross(stepY, n), y = cross(n, stepX);
    float size = dot(stepX, x);
    return normalize(abs(size) * n - sign(size) * (rise.x * x + rise.y * y) + n * 1e-12);
}

void Shade() {
    uint skin = skinArmyTint.x;
    float tag = color.a * 255;
    Face c = Face(OwnColor(color, skinArmyTint.y), 1, 0, OfLamp(tag) ? 1 : 0, vec2(0));
    vec3 n = normalize(normal), lamp = color.rgb;
    vec2 made = surface.xy;
    float open = onFace.z;
    uint textured = CadMaterialOf(skin);
    if (textured != 0) { // the same at all corners of a triangle
        CadTexel t = CadRead(cadMaterials.rows[textured], onFace.xy, place, n);
        c.color = OfArmy(tag) ? armies.colors[min(skinArmyTint.y, 31)].rgb * (t.light * 1.08) : t.color;
        CadGlow(c, lamp, t.emissive);
        made = vec2(t.rough, t.metal);
        open = t.open;
    }
    // The same for the four pixels that are shaded together: what follows takes steps between them. UnitSelection.SmallPixel counts on the 0.1.
    float fine = 1 - smoothstep(0.05, 0.1, max(length(dFdxCoarse(place)), length(dFdyCoarse(place))));
    if (Skinned(skin)) {
        Covered(c, skin, OfArmy(tag), fine);
        if (fine > 0) n = Leaning(n, c.rise);
    }
    c.color *= Dusty(inModel.w);
    if (surface.w > 0) {
        float burnt = Burnt(inModel.xyz, surface.w);
        c.color = mix(c.color, Soot, burnt * 0.88);
        c.glow *= 1 - burnt;
        c.gloss *= 1 - 0.7 * burnt;
    }
    if (skinArmyTint.z != 0) {
        c.color = Tinted(c.color, skinArmyTint.z);
        c.glow *= Untinted(skinArmyTint.z);
    }
    result = Lit(c, n, normalize(normal), made, open, lamp);
}
