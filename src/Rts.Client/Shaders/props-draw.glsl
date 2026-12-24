// What props.vert and props.frag share.
#include "props.glsl"
layout(push_constant) uniform PropParameters {
    View view; Sun sun; Fog fog; Sky sky; Lights lights; PropRows rows; PropList list; PropCorners corners;
    int tick;
    float part;
    uint shadowMap, shadowSampler;
    vec3 moss;        // what lies on the rocks: moss, sand, snow, ash
    float mossAmount;
    vec3 rockGlow;    // of the cracks in lava's rocks
    float fade;       // 1 = all of it, 0 = the camera is so high that only icons are left
};
