// What the shaders of the wrecks are given.
#include "wrecks.glsl"
layout(push_constant) uniform WreckParameters {
    View view; Sun sun; Fog fog; Sky sky; Lights lights; WreckRows rows;
    UnitEntries list; // a row, and in the upper 8 bits how much of it the death sequence of its unit still hides
    ModelRows models; UnitVertices vertices;
    int tick;
    float part;
    uint shadowMap, shadowSampler;
    float water;
    float shown;      // 1 = all of it, 0 = the camera is so high that only icons are left
};
WreckRow RowAt(uint instance) { return rows.rows[list.entries[instance] & 0xffffffu]; }
