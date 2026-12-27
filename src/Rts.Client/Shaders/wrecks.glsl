// Wrecks: the row, how it lies, cools and sinks at a time, and what the shaders are given. The C# twins: WreckRows.cs, SceneWrecks.cs.
#ifndef WRECKS_GLSL
#define WRECKS_GLSL
#include "units.glsl"
#include "sun.glsl"
#include "fog.glsl"
#include "sky.glsl"
#include "lights.glsl"
struct WreckRow {
    vec3 place;
    float heading;
    uint random12; // four numbers from 0 to 1
    uint random34;
    float left;    // the part of its mass that nobody has reclaimed
    int born;
    uint model;    // and how it lies, on top
    float height;
    float radius;  // of its place on the map
    uint unused;
};
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer WreckRows { WreckRow rows[]; };

const uint StructureWreck = 1 << 16, AirWreck = 1 << 17, SubWreck = 1 << 18, RubbleWreck = 1 << 19, DeepWreck = 1 << 20;
const float EmberSeconds = 22; // PropRenderer

struct WreckPose {
    float ember, sunk, visible; // each 0 to 1
};

// The rule of WreckRow.At. Ticks are subtracted as whole numbers.
WreckPose PoseOf(WreckRow row, int tick, float part) {
    float age = max(0, (float(tick - row.born) + part) / 10);
    WreckPose pose = WreckPose(pow(max(0, 1 - age / EmberSeconds), 1.5), 0, 1);
    if ((row.model & DeepWreck) == 0) return pose;
    pose.sunk = clamp(age / clamp(5 + row.height * 1.2, 6, 14), 0, 1);
    pose.ember *= 1 - clamp(pose.sunk / 0.3, 0, 1);
    pose.visible = 1 - clamp((pose.sunk - 0.6) / 0.4, 0, 1);
    return pose;
}

vec3 AboutX(float angle, vec3 v) { float c = cos(angle), s = sin(angle); return vec3(v.x, v.y * c - v.z * s, v.y * s + v.z * c); }
vec3 AboutY(float angle, vec3 v) { float c = cos(angle), s = sin(angle); return vec3(v.x * c + v.z * s, v.y, v.z * c - v.x * s); }
vec3 AboutZ(float angle, vec3 v) { float c = cos(angle), s = sin(angle); return vec3(v.x * c - v.y * s, v.x * s + v.y * c, v.z); }

// Where a corner of the unit's model lies: the hull squashed, leaning and a little in the ground, deeper the more is reclaimed; the turret twisted, or
// blown off beside it; over deep water it goes down from where it floated, one end first.
UnitCorner Lie(View view, WreckRow row, ModelRows models, WreckPose pose, float water, UnitVertex corner) {
    bool structure = (row.model & StructureWreck) != 0, air = (row.model & AirWreck) != 0;
    vec4 random = vec4(unpackUnorm2x16(row.random12), unpackUnorm2x16(row.random34));
    vec3 v = vec3(corner.x, corner.y, corner.z), n = UnpackedNormal(corner.normal);
    if (TurretOf(corner) != 0) { // its moving parts lie as they were built
        uint model = row.model & 0xffffu;
        vec3 pivot = models.rows[model].pivots[TurretOf(corner) - 1].xyz;
        float yaw = (random.z * 2 - 1) * 3.14159265, side = random.x < 0.5 ? -1 : 1;
        v = AboutY(yaw, v);
        n = AboutY(yaw, n);
        if (!structure && random.w < 0.3) {
            v = AboutZ(-0.5 * side, v) + vec3(pivot.x, pivot.y * 0.25, pivot.z) + vec3(side, 0, random.y - 0.5) * (models.rows[model].radius * 0.55);
            n = AboutZ(-0.5 * side, n);
        } else {
            v = AboutX((random.y - 0.5) * 0.25, v) + pivot;
            n = AboutX((random.y - 0.5) * 0.25, n);
        }
    }
    float lean = structure ? 0.05 : air ? 0.45 : 0.3, pitch = (random.x - 0.5) * lean, roll = (random.y - 0.5) * lean * (air ? 1.6 : 1);
    float squash = structure ? 0.78 : air ? 0.85 : 0.92, heading = row.heading + (structure ? 0 : (random.z - 0.5) * 0.4);
    float scale = (row.model & RubbleWreck) != 0 ? max(0.6, row.radius) : 1;
    vec3 place = row.place;
    place.y -= ((structure ? 0.06 : air ? 0.22 : 0.12) + (1 - row.left) * 0.45) * row.height;
    if ((row.model & DeepWreck) != 0) {
        float start = (row.model & SubWreck) != 0 ? water - 1.5 : water - row.height * 0.12, gone = pose.sunk * pose.sunk * (3 - 2 * pose.sunk);
        place.y = mix(start, max(row.place.y - row.height * 0.2, start - row.height - 2.5), gone);
        pitch += (random.z < 0.5 ? -1 : 1) * (structure ? 0.1 : 0.5) * gone;
    }
    v = AboutY(1.57079633 - heading, AboutZ(roll, AboutX(pitch, v * vec3(scale, squash * scale, scale))));
    n = AboutY(1.57079633 - heading, AboutZ(roll, AboutX(pitch, n / vec3(1, squash, 1))));
    return UnitCorner(FromCamera(view, place) + v, normalize(n));
}
#endif
