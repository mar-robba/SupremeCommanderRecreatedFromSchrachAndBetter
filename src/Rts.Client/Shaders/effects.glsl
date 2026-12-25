// What the two shaders of the effects share. After view.glsl, sun.glsl, lights.glsl and ground.glsl. The C# twins: EffectRows.cs, EffectsDraw.cs.
struct EffectRow { vec3 pos; float size; vec3 dir; float stretch; uint kind; float seed; float rot; uint col; }; // kind: shape | mode << 8 | adds light << 16 | book << 17 | mirrored << 20
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer EffectRows { EffectRow rows[]; };
layout(push_constant) uniform EffectParameters {
    View view; Sun sun; Lights lights; Ground ground; GroundCorners corners; EffectRows effects;
    uint solidDepth; // 0 = no soft edges
    uint smoothing;
    float time;
    float hot;       // the brightness of a glowing core
    uint litSmoke;   // 1 = sun and lights fall on smoke
    uint books;      // the pages of the owner's laboratory (FxLibrary), 0 = none
};
const uint Glow = 0, Smoke = 1, Ring = 2, Streak = 3, Disk = 4, Scorch = 5, Fire = 6, Chunk = 7, Ribbon = 8, Spark = 9, Field = 10, Book = 11; // PShape
const uint Billboard = 0, Flat = 1, Along = 2, Net = 3;                                                     // PMode, EffectRow.Net; the odd ones lie on the ground
const float PagesAcross = 8, PageSide = 128; // FxLibrary
