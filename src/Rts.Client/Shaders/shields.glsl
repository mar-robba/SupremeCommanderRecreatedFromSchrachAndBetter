// What the two shaders of the shields share. After view.glsl, fog.glsl and ground.glsl. The C# twins: ShieldsDraw.cs.
struct ShieldRow { vec3 center; float radius; vec3 tint; float heightScale; float shown; float flash; float health; float unused; vec4 struck[6]; }; // struck: where, and seconds since; below 0 = nothing
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer ShieldRows { ShieldRow rows[]; };
layout(push_constant) uniform ShieldParameters {
    View view; Fog fog; Ground ground; ShieldRows shields;
    uint solidDepth;
    uint smoothing;
    float time;
};
vec3 Radii(ShieldRow row) { return row.radius * vec3(1, row.heightScale, 1); }
