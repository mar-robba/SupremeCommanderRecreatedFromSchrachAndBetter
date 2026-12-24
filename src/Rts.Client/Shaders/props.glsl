// Trees and rocks: the row, how it stands or lies at a time, and what the two shaders share. The C# twins: PropRow.cs, SceneProps.cs, PropPass.cs.
#ifndef PROPS_GLSL
#define PROPS_GLSL
#include "view.glsl"
#include "sun.glsl"
#include "fog.glsl"
#include "sky.glsl"
#include "lights.glsl"
struct PropRow {
    vec3 place;
    float heading;
    float scale;
    float tall;   // scale of the height
    float random; // 0 to 1
    uint mesh;    // 0-3 trees, 4-7 rocks
    int fallTick;
    int burnEnd;
    float fallHeading;
    uint unused;
};
struct PropCorner { vec3 place; uint color; vec3 normal; uint unused; }; // alpha of the color: 1 leaves, 0.5 bark, 0 stone
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer PropRows { PropRow rows[]; };
layout(buffer_reference, std430, buffer_reference_align = 4) readonly buffer PropList { uint rows[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer PropCorners { PropCorner rows[]; };

const float FallTicks = 13, EmberTicks = 150, BurnTicks = 150; // PropRow.cs, PropSystem

struct PropPose { float fallen, glow, charred; }; // each 0 to 1

// The rule of PropRow.At. Ticks are subtracted as whole numbers: after hours a float has no room for the part.
PropPose PoseOf(PropRow row, int tick, float part) {
    PropPose pose;
    pose.charred = clamp(1 - (float(row.burnEnd - tick) - part) / BurnTicks, 0, 1);
    float embers = clamp(1 - (float(tick - row.burnEnd) + part) / EmberTicks, 0, 1), down = smoothstep(0.7, 1, pose.charred);
    pose.glow = min(1, pose.charred * 6) * (1 - down) + 0.22 * down * embers;
    pose.fallen = clamp((float(tick - row.fallTick) + part) / FallTicks, 0, 1);
    return pose;
}

// Leaves go in patches from a third of the fire on; at its end none is left, whatever the noise (0 to 1).
bool LeafGone(float charred, float noise) { return charred > 0.35 && noise < (charred - 0.35) * 1.6; }

// A direction of the model on the map: turned by its heading, then tipped over.
vec3 Turned(PropRow row, PropPose pose, vec3 v) {
    float c = cos(row.heading), s = sin(row.heading);
    v = vec3(v.x * c + v.z * s, v.y, v.z * c - v.x * s);
    if (pose.fallen <= 0) return v;
    vec3 axis = vec3(sin(row.fallHeading), 0, -cos(row.fallHeading));
    float angle = (1.57079633 - 0.06) * pose.fallen * pose.fallen;
    return v * cos(angle) + cross(axis, v) * sin(angle) + axis * (dot(axis, v) * (1 - cos(angle)));
}

// A point of the model, from the camera. A second view (the sun's) starts from the same place.
vec3 Placed(View view, PropRow row, PropPose pose, vec3 inModel) {
    return FromCamera(view, row.place) + Turned(row, pose, inModel * vec3(row.scale, row.tall, row.scale)) - vec3(0, 0.1 * pose.fallen * row.scale, 0);
}

// Rocks are not as tall as they are wide: a normal is divided by the scale.
vec3 NormalOf(PropRow row, PropPose pose, vec3 inModel) { return normalize(Turned(row, pose, inModel * vec3(row.tall, row.scale, row.tall))); }
#endif
