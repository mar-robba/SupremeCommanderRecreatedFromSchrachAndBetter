// The unit row of docs/roadmap2/track-R-render-core.md section 5, and its pose between two ticks. The C# twin: UnitRow.cs.
#ifndef ROW_GLSL
#define ROW_GLSL
#include "view.glsl"
struct UnitRow {
    vec3 position;
    float scale;
    vec4 rotation;
    float turretYaw;
    float turretPitch;
    float damage;
    float built;
    uint modelAndArmy;
    uint flags;
    uint bones;
    uint tint;
};
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer UnitRows { UnitRow rows[]; };

const uint NoPreviousPose = 1, BurnsAway = 2, Drowned = 4; // BurnsAway: "built" is what is left of it; the upper half: UnitRow.Pressed

// The row at view.part of the way between two ticks, with its position FROM THE CAMERA.
UnitRow Between(View view, UnitRow before, UnitRow now) {
    UnitRow pose = now;
    pose.position = FromCamera(view, now.position);
    if ((now.flags & NoPreviousPose) != 0) return pose;
    float t = view.part;
    pose.position = mix(FromCamera(view, before.position), pose.position, t);
    pose.scale = mix(before.scale, now.scale, t);
    pose.rotation = normalize(mix(dot(before.rotation, now.rotation) < 0 ? -before.rotation : before.rotation, now.rotation, t));
    pose.turretYaw = mix(before.turretYaw, now.turretYaw, t);
    pose.turretPitch = mix(before.turretPitch, now.turretPitch, t);
    pose.damage = mix(before.damage, now.damage, t);
    pose.built = mix(before.built, now.built, t);
    return pose;
}

// Only the position of Between.
vec3 PlaceBetween(View view, UnitRow before, UnitRow now) {
    vec3 place = FromCamera(view, now.position);
    return (now.flags & NoPreviousPose) != 0 ? place : mix(FromCamera(view, before.position), place, view.part);
}

vec3 Turned(vec4 rotation, vec3 v) { return v + 2 * cross(rotation.xyz, cross(rotation.xyz, v) + rotation.w * v); }

// A point of the model, from the camera.
vec3 Placed(UnitRow pose, vec3 inModel) { return pose.position + Turned(pose.rotation, inModel * pose.scale); }
#endif
