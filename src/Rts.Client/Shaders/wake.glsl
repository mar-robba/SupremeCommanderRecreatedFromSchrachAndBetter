// The foam that ships and splashes leave on the water. The C# twin: Rendering/Scene/WaterMap.cs.
#ifndef WAKE_GLSL
#define WAKE_GLSL
#extension GL_EXT_buffer_reference : require
struct WakeGrid {
    float cellsPerUnit; // of the map
    int across, down;
    float time;         // game seconds since the map was loaded
    float life;         // seconds until foam of strength 1 has sunk to exp(logFloor), which counts as none
    float logFloor;
};
// A cell holds the moment at which its foam is gone, in steps of a second; 0 = never any. So nothing has to fade it, and of two stamps the
// one that lasts longer wins, in whatever order they come.
const float WakeSteps = 4096;
layout(buffer_reference, std430, buffer_reference_align = 16) buffer WakeCells { uint at[]; };

// Strength 0 to 1, smooth between the cells.
float WakeAt(WakeCells wakes, WakeGrid grid, vec2 onMap) {
    vec2 at = onMap * grid.cellsPerUnit - 0.5, corner = floor(at), f = at - corner;
    vec4 left;
    for (int i = 0; i < 4; i++) {
        ivec2 cell = clamp(ivec2(corner) + ivec2(i & 1, i >> 1), ivec2(0), ivec2(grid.across, grid.down) - 1);
        left[i] = float(wakes.at[cell.y * grid.across + cell.x]) / WakeSteps - grid.time;
    }
    if (all(lessThanEqual(left, vec4(0)))) return 0;
    vec4 foam = exp(grid.logFloor * (1 - left / grid.life)) * step(vec4(1e-6), left);
    return mix(mix(foam.x, foam.y, f.x), mix(foam.z, foam.w, f.x), f.y);
}
#endif
