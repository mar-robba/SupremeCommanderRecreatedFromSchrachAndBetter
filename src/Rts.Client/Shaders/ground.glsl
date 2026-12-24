// The ground of a map. The C# twin: SceneMap.cs.
#ifndef GROUND_GLSL
#define GROUND_GLSL
#extension GL_EXT_buffer_reference : require
#include "table.glsl"
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Ground {
    vec2 mapSize;
    float waterLevel;
    float near;        // where the layers end, map units from the camera; beyond only the baked color of the map
    vec4 shoreGlow;
    uint layers[16];   // of each of the 8 layers: color + height, normal + roughness
    uint weights1, weights2, macro, far;
    uint smoothing, repeating;
    float cliffs;      // 1 = rock is also projected from the sides
    float ownShadow;   // 1 = the ground shades itself
    float time;
};

struct GroundCorner { float height; uint normal; uint lit; float open; }; // normal x and z; lit by the sun at strides 1, 2, 4, 8
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer GroundCorners { GroundCorner rows[]; };

float HeightAt(Ground g, GroundCorners corners, vec2 onMap) {
    ivec2 size = ivec2(g.mapSize), at = clamp(ivec2(onMap), ivec2(0), size - 1);
    vec2 f = clamp(onMap - at, 0, 1);
    int first = at.y * (size.x + 1) + at.x, next = first + size.x + 1;
    return mix(mix(corners.rows[first].height, corners.rows[first + 1].height, f.x), mix(corners.rows[next].height, corners.rows[next + 1].height, f.x), f.y);
}

struct GroundPiece { int x; int z; int level; float drop; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer GroundPieces { GroundPiece rows[]; };

struct Surface { vec3 color; vec3 normal; float rough; vec2 macro; }; // macro: two wide noises

const int LayerOrder[7] = int[7](1, 2, 3, 6, 7, 5, 4); // of the weights: rock last (TerrainStrataRules)

vec4 LayerColor(Ground g, int layer, vec2 uv, vec4 step_) { return textureGrad(FromTable(g.layers[layer * 2], g.repeating), uv, step_.xy, step_.zw); }
vec4 LayerRelief(Ground g, int layer, vec2 uv, vec4 step_) { return textureGrad(FromTable(g.layers[layer * 2 + 1], g.repeating), uv, step_.xy, step_.zw); }

// Everything about the ground that depends only on the place, so that it can be kept once calculated (R11). n: of the bare ground; stepX,
// stepY: how the place changes to the next pixel.
Surface GroundAt(Ground g, vec3 onMap, vec3 n, vec3 stepX, vec3 stepY) {
    vec2 at = (onMap.xz + 0.5) / (g.mapSize + 1);
    vec4 w1 = textureLod(FromTable(g.weights1, g.smoothing), at, 0), w2 = textureLod(FromTable(g.weights2, g.smoothing), at, 0);
    vec4 macro = textureLod(FromTable(g.macro, g.smoothing), onMap.xz / g.mapSize, 0);
    float weights[7] = float[7](w1.r, w1.g, w1.b, w1.a, w2.r, w2.g, w2.b);
    vec3 uv = onMap * 0.125;
    vec4 top = vec4(stepX.xz, stepY.xz) * 0.125, sideX = vec4(stepX.zy, stepY.zy) * 0.125, sideZ = vec4(stepX.xy, stepY.xy) * 0.125;
    float cliff = g.cliffs * smoothstep(0.33, 0.5, w2.a);
    vec2 side = pow(abs(n.xz), vec2(4));
    side /= max(side.x + side.y, 1e-4);
    // Heights go from 0 to 1, so with a blend of 0.22 (TerrainStrataRules.BlendDepth, HeightStrength 1) a layer of weight 0.195 or less is not seen at all and one of
    // 0.805 or more hides all below it: neither those nor these are read. -1: the layer that is everywhere.
    int lowest = -1;
    for (int i = 0; i < 7; i++) if (weights[i] >= 0.81) lowest = i;
    vec4 color = vec4(0), relief = vec4(0);
    vec3 lean = vec3(0);
    for (int i = -1; i < 7; i++) {
        float weight = i < lowest ? 0 : i == lowest ? 1 : weights[max(i, 0)];
        if (weight < 0.19) continue;
        int layer = i < 0 ? 0 : LayerOrder[i];
        vec4 c = LayerColor(g, layer, uv.xz, top), r = LayerRelief(g, layer, uv.xz, top);
        vec3 l = vec3(r.x * 2 - 1, 0, r.y * 2 - 1);
        if (i >= 5 && cliff > 0.01) {
            vec4 rx = LayerRelief(g, layer, uv.zy, sideX), rz = LayerRelief(g, layer, uv.xy, sideZ);
            c = mix(c, LayerColor(g, layer, uv.zy, sideX) * side.x + LayerColor(g, layer, uv.xy, sideZ) * side.y, cliff);
            r.z = mix(r.z, rx.z * side.x + rz.z * side.y, cliff);
            l = mix(l, vec3(0, rx.y * 2 - 1, rx.x * 2 - 1) * side.x + vec3(rz.x * 2 - 1, rz.y * 2 - 1, 0) * side.y, cliff);
        }
        float over = smoothstep(-0.22, 0.22, (2 * weight - 1) * 2 + c.a - color.a); // TerrainStrataRules.HeightAlpha; 1 for the lowest
        color = mix(color, c, over);
        relief.z = mix(relief.z, r.z, over);
        lean = mix(lean, l, over);
    }
    color.rgb *= (0.86 + 0.22 * macro.r + 0.10 * (macro.b - 0.5)) * (1 + vec3(0.05, 0.02, -0.05) * ((macro.g - 0.5) * 2));
    return Surface(color.rgb, lean, relief.z, macro.rb);
}
#endif
