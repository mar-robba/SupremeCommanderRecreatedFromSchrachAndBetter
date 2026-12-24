// What a solid unit looks like: the whole of units.frag and of units-fading.frag.
#include "units-pass.glsl"
#include "units-light.glsl"
#include "world.glsl"
layout(location = 0) in vec3 place;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec4 color;
layout(location = 3) in vec4 inModel;
layout(location = 4) in vec3 normalInModel;
layout(location = 5) in vec4 edges;
layout(location = 6) in vec2 onFace;
layout(location = 7) flat in uvec2 skinAndArmy;
layout(location = 8) flat in vec4 surface;
layout(location = 0) out vec4 result;

struct Face {
    vec3 color;
    float gloss; // of what the surface mirrors
    float bare;  // paint gone, steel shows
    float glow;
    vec2 rise;   // how much what lies on the face lifts it from this pixel to the next, right and down the screen, map units
};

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
        int main_ = MainAxis(normalInModel);
        vec3 parts = vec3(0);
        parts[main_] = 1;
        if (fine > 0) {
            parts = a * a * a * a;
            parts = max(parts / dot(parts, vec3(1)) - 0.1, 0); // most faces look along one axis: one reading
            parts /= dot(parts, vec3(1));
        }
        for (int i = 0; i < 3; i++)
            if (parts[i] > 0) read += parts[i] * Pattern(layer, Along(i, p, track) * repeats, Along(i, stepX, track) * repeats, Along(i, stepY, track) * repeats, parts[i] * fine, c.rise);
        flat_ = Along(main_, p, track);
        flatX = Along(main_, stepX, track);
        flatY = Along(main_, stepY, track);
    } else {
        flat_ = onFace;
        flatX = dFdx(onFace);
        flatY = dFdy(onFace);
        vec2 down = vec2(1, -1) * abs(repeats); // the rows of the atlas run from the top
        read = Pattern(layer, onFace * down, flatX * down, flatY * down, fine, c.rise);
    }
    float light = read.x, mask = read.y;
    vec3 steel = vec3(0.42, 0.41, 0.39) * (0.6 + 0.4 * light);
    if (repeats < 0) c.color *= mix(0.1, 1, smoothstep(0.35, 0.65, mask));
    else if (layer.mode == 1) {
        c.bare = mask * (ofArmy ? 1 : 0.5);
        c.color = mix(c.color, steel, c.bare);
    } else if (layer.mode == 2) c.glow *= automatic ? mix(0.6, 1, mask) : mask;
    c.color *= light;
    c.gloss *= mix(0.45, 1, min(light, 1));
    if (fine <= 0) return;

    // Towards the nearest edge the face bends down, and the paint is worn there; a dark line along the inside sets the plates apart.
    vec4 edgesX = dFdx(edges), edgesY = dFdy(edges);
    int near = edges.x <= min(edges.y, min(edges.z, edges.w)) ? 0 : edges.y <= min(edges.z, edges.w) ? 1 : edges.z <= edges.w ? 2 : 3;
    float edge = max(edges[near], 0), wide = 0.045 * scale;
    if (edge < 1.6 * wide) {
        float bend = max(1 - edge / wide, 0) * fine;
        c.rise += 1.1 * bend * vec2(edgesX[near], edgesY[near]);
        float worn = 0.6 * bend * (materials.wear == 0 ? 0.5 : smoothstep(0.3, 0.7, textureLod(FromTable(materials.wear, materials.smoothing), flat_ * 0.45, 0).a));
        c.color = mix(c.color, steel * 1.35, worn);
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
    uint skin = skinAndArmy.x;
    float tag = color.a * 255;
    Face c = Face(OwnColor(color, skinAndArmy.y), 1, 0, OfLamp(tag) ? 1 : 0, vec2(0));
    vec3 n = normalize(normal), onMap = OnMap(view, place);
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
    // What turns much within a pixel mirrors like something rougher: no sparks that come and go.
    vec3 turnX = dFdx(n), turnY = dFdy(n);
    float rough = mix(surface.x, 0.32, c.bare);
    rough = sqrt(sqrt(rough * rough * rough * rough + min(0.25 * (dot(turnX, turnX) + dot(turnY, turnY)), 0.18)));
    Light light = LightOf(Surface(c.color, c.gloss, rough, mix(surface.y, 0.85, c.bare), OpenOf(skin)), n, place, onMap);
    float lit = SunShadow(sun, uvec2(shadowMap, shadowSampler), place, normalize(normal)) * SunThroughClouds(sky, onMap.xz);
    vec3 whole = mix(light.still + light.ofSun * lit, LampColor(color), c.glow);
    result = ToWorld(InHaze(fog, InFogOfWar(fog, whole, onMap.xz), place));
}
