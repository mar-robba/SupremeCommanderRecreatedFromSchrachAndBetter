// The point lights of the light grid: the formulas of Shaders.Lights.cs, the grid of LightGrid.Bin. The C# twin: FrameData.cs.
#ifndef LIGHTS_GLSL
#define LIGHTS_GLSL
#extension GL_EXT_buffer_reference : require
const int MaxLights = 256, LightCellsPerSide = 32, LightsPerCell = 8; // the numbers of LightGrid, compared by IncludeTests
struct LightRow { vec4 placeAndRadius; vec4 color; }; // on the map; the color times the intensity
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Lights {
    vec2 corner;       // of the grid, x and z on the map
    vec2 cellsPerUnit; // 0 = no lights
    LightRow rows[MaxLights];
    float cells[LightCellsPerSide * LightCellsPerSide * LightsPerCell]; // as Bin writes them: numbers of rows, -1 = no more
};

vec3 LightsOver(Lights lights, vec3 onMap, vec3 n, float useNormal) {
    if (lights.cellsPerUnit.x == 0) return vec3(0);
    vec2 at = (onMap.xz - lights.corner) * lights.cellsPerUnit;
    if (at.x < 0 || at.y < 0 || at.x >= LightCellsPerSide || at.y >= LightCellsPerSide) return vec3(0);
    int first = (int(at.y) * LightCellsPerSide + int(at.x)) * LightsPerCell;
    vec3 sum = vec3(0);
    for (int i = first; i < first + LightsPerCell; i++) {
        float index = lights.cells[i];
        if (index < 0) return sum;
        LightRow light = lights.rows[int(index)];
        vec3 d = light.placeAndRadius.xyz - onMap;
        float q = dot(d, d) / (light.placeAndRadius.w * light.placeAndRadius.w);
        if (q >= 1) continue;
        float facing = mix(1, clamp(dot(n, d) * inversesqrt(max(dot(d, d), 1e-4)) * 0.7 + 0.3, 0, 1), useNormal);
        sum += light.color.rgb * ((1 - q) * (1 - q) * facing);
    }
    return sum;
}

// To multiply by the color of the surface.
vec3 LightsOn(Lights lights, vec3 onMap, vec3 n) { return LightsOver(lights, onMap, n, 1); }

// For what has no surface, as smoke.
vec3 LightsIn(Lights lights, vec3 onMap) { return LightsOver(lights, onMap, vec3(0, 1, 0), 0); }
#endif
