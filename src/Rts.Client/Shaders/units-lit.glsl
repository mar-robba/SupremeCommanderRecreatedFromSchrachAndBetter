// What a solid unit looks like: the whole of units.frag and of units-fading.frag.
#include "units-pass.glsl"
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
    vec4 read = textureGrad(FromTable(layer.texture_, materials.smoothing), at, stepX, stepY);
    vec2 slope = (read.gb * 255 - 128) / 127 * (materials.steepest * layer.bump * part);
    rise += vec2(dot(slope, stepX), dot(slope, stepY));
    return vec2(read.r * LightestSkin, read.a);
}

// A place of the model on the plane that looks along an axis. On the side of a track its links lie along the track.
vec2 Along(int axis, vec3 p, bool track) { return axis == 1 ? p.xz : axis == 2 ? vec2(p.x, -p.y) : track ? vec2(-p.y, p.z) : vec2(p.z, -p.y); }

// Panels, rivets, worn edges and dirt. fine: 1 near, 0 where a pixel is as large as a bevel and only light and dark are left.
void Covered(inout Face c, uint skin, bool ofArmy, float fine) {
    SkinLayer layer = materials.layers[(skin & 0xffu) - 1];
    if (layer.texture_ == 0) return;
    bool automatic = (skin & 0x8000u) != 0;
    float repeats = unpackHalf2x16(skin).y, scale = automatic ? surface.z : 1;
    vec2 flat_, flatX, flatY, read = vec2(0); // the place on the face, map units, and its steps
    if (automatic) {
        bool track = abs(color.a * 255 - 220) < 4;
        vec3 p = inModel.xyz, stepX = dFdx(p), stepY = dFdy(p), a = abs(normalInModel);
        int main_ = a.y >= max(a.x, a.z) ? 1 : a.x >= a.z ? 0 : 2;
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
    // Dirt runs down the walls.
    if (abs(normalInModel.y) < 0.75 && materials.grime != 0) {
        vec2 down = vec2(1, -1) * 0.3;
        float dirt = textureGrad(FromTable(materials.grime, materials.smoothing), vec2(flat_.x, inModel.w) * down, vec2(flatX.x, dFdx(inModel.w)) * down, vec2(flatY.x, dFdy(inModel.w)) * down).a;
        c.color *= mix(1, clamp(2.1 - 2.2 * dirt, 0.55, 1.15), fine);
    }
}

// The face as it leans with what lies on it: Mikkelsen, bump mapping without a table of tangents.
vec3 Leaning(vec3 n, vec2 rise) {
    vec3 stepX = dFdx(place), stepY = dFdy(place), x = cross(stepY, n), y = cross(n, stepX);
    float size = dot(stepX, x);
    return normalize(abs(size) * n - sign(size) * (rise.x * x + rise.y * y) + n * 1e-12);
}

// What a smooth surface shows of the sky in a direction; the rougher, the more only its light.
vec3 SkyMirrored(vec3 dir, float rough) {
    vec3 dull = SkyLight(sun, dir);
    float clear = (1 - smoothstep(0.1, 0.6, rough)) * smoothstep(-0.05, 0.15, dir.y);
    return clear > 0 ? mix(dull, mix(sky.horizon, sky.top, pow(max(dir.y, 0), 0.55)), clear) : dull;
}

void Shade() {
    // Mat, in MeshBuilder.cs: below 64 the army's color, to 192 a light, the others the model's own color.
    uint skin = skinAndArmy.x;
    float tag = color.a * 255;
    bool ofArmy = tag < 64;
    Face c = Face(ofArmy ? armies.colors[min(skinAndArmy.y, 31)].rgb * (color.r * 1.08) : color.rgb, 1, 0, !ofArmy && tag < 192 ? 1 : 0, vec2(0));
    vec3 n = normalize(normal), onMap = OnMap(view, place);
    // The same for the four pixels that are shaded together: what follows takes steps between them.
    float fine = 1 - smoothstep(0.05, 0.1, max(length(dFdxCoarse(place)), length(dFdyCoarse(place))));
    uint needed = (skin & 0x8000u) != 0 ? WithPatterns | WithSurfaces : WithPatterns; // without --materials only the skins chosen by hand
    if ((skin & 0xffu) != 0 && (looks & needed) == needed) {
        Covered(c, skin, ofArmy, fine);
        if (fine > 0) n = Leaning(n, c.rise);
    }
    if (looks != 0) c.color *= mix(0.55, 1, smoothstep(0.05, 1.2, inModel.w)); // dust from the ground
    float damage = surface.w;
    if (damage > 0) { // burnt patches that grow
        vec3 p = inModel.xyz;
        vec4 spots = Noises(sky, p.xz * 1.4 + vec2(p.y * 0.8, 3.1)), small = Noises(sky, p.zy * 3.3 + vec2(7, 1));
        float burnt = smoothstep(1.02 - damage * 0.62, 1.12 - damage * 0.62, spots.r * 0.6 + small.g * 0.4 + small.b * 0.12);
        c.color = mix(c.color, vec3(0.055, 0.05, 0.045), burnt * 0.88);
        c.glow *= 1 - burnt;
        c.gloss *= 1 - 0.7 * burnt;
    }

    float lit = SunShadow(sun, uvec2(shadowMap, shadowSampler), place, normalize(normal)) * SunThroughClouds(sky, onMap.xz);
    vec3 light;
    if ((looks & WithSurfaces) != 0) {
        vec3 toEye = -normalize(place), turnX = dFdx(n), turnY = dFdy(n);
        float open = 1 - min(float(skin >> 8 & 0x7fu) * (1.3 / 127), 0.85), metal = mix(surface.y, 0.85, c.bare), rough = mix(surface.x, 0.32, c.bare);
        // What turns much within a pixel mirrors like something rougher: no sparks that come and go.
        rough = sqrt(sqrt(rough * rough * rough * rough + min(0.25 * (dot(turnX, turnX) + dot(turnY, turnY)), 0.18)));
        vec3 dull = c.color * (1 - 0.75 * metal), head = mix(vec3(0.04), c.color, metal);
        vec3 mirrored = head + (max(vec3(1 - rough), head) - head) * pow(1 - max(dot(n, toEye), 0), 5);
        light = dull * (SkyLight(sun, n) * (0.95 * open) + sun.color.rgb * (max(dot(n, sun.direction.xyz), 0) * mix(0.3, 0.95, lit) * (0.65 + 0.35 * open)) + LightsOn(lights, onMap, n))
            + (SunGloss(sun, n, toEye, head, rough) * lit + SkyMirrored(reflect(-toEye, n), rough) * mirrored) * (c.gloss * open);
    } else light = c.color * (SunAndSky(sun, n, lit) + LightsOn(lights, onMap, n));
    light = mix(light, color.rgb * (1.6 * emissive), c.glow);
    result = ToWorld(InHaze(fog, InFogOfWar(fog, light, onMap.xz), place));
}
