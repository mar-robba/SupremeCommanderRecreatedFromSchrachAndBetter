// The tables that units are drawn from (docs/roadmap2/track-R-render-core.md section 5), and where a corner of a model stands.
// The C# twins: UnitTables.cs. The unit row itself: row.glsl. Bob, waves and turret: the same rules as PoseRules.cs (UnitTableTests compares).
#ifndef UNITS_GLSL
#define UNITS_GLSL
#include "row.glsl"
struct BoneRow {
    vec4 rotation;
    vec3 position;
    float scale;
};
struct LevelRow {
    uint firstIndex;
    uint indexCount;
    uint firstVertex;
    float error;
};
struct ModelRow {
    vec3 middle;
    float radius;
    float minY;
    float maxY;
    float detail;
    uint style;
    uint kind;
    uint turret;
    float spin;
    uint levelCount;
    uint boneCount;
    float slack;
    float trackMiddle;
    uint clean;
    LevelRow levels[6];
    vec4 pivots[6];
};
struct UnitVertex {
    float x;
    float y;
    float z;
    uint normal;
    uint color;
    uint boneAndPivot;
};
const uint TexturedPlace = 0xffffffffu; // SkinVertex.place of a corner of a textured CAD model
struct SkinVertex {
    uint place;
    uint skin;
    uint edges01;
    uint edges23;
};
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer BoneRows { BoneRow rows[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer ModelRows { ModelRow rows[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer UnitVertices { UnitVertex vertices[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer SkinVertices { SkinVertex vertices[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer UnitEntries { uint entries[]; };

const uint FrameRowEntry = 0x80000000u, FirstMoving = 2, KindNaval = 3, KindAir = 4, TurretSpins = 2;

// The row an entry of the list of visible units names, with its position from the camera. A frame row was written for this frame alone.
UnitRow RowOf(View view, UnitRows before, UnitRows now, UnitRows ofFrame, uint entry) {
    if ((entry & FrameRowEntry) == 0) return Between(view, before.rows[entry], now.rows[entry]);
    UnitRow row = ofFrame.rows[entry & ~FrameRowEntry];
    row.position = FromCamera(view, row.position);
    return row;
}

uint ModelOf(UnitRow row) { return row.modelAndArmy & 0xffffu; }
// The height in the model up to which a unit under construction is there.
float CutOf(ModelRow model, float built) { return mix(model.minY - 0.01, model.maxY + 0.01, built); }
uint ArmyOf(UnitRow row) { return row.modelAndArmy >> 16; }

// A corner's bone: 0 the body, 1 the turret, from FirstMoving on a part that moves (UnitBones.cs). And the turret it hangs on: its pivot's number + 1, 0 = none.
uint BoneOf(UnitVertex corner) { return corner.boneAndPivot & 0xffffu; }
uint TurretOf(UnitVertex corner) { return corner.boneAndPivot >> 16; }
// How high it is above the foot of the model, at rest: what gathers dirt. A clean model (CAD) gathers none, it stands above the dirt.
float HeightOf(ModelRows models, uint model, UnitVertex corner) {
    if (models.rows[model].clean != 0) return 100;
    uint turret = TurretOf(corner);
    return corner.y + (turret != 0 ? models.rows[model].pivots[turret - 1].y : 0);
}

vec3 UnpackedNormal(uint packed) {
    vec2 e = unpackSnorm2x16(packed);
    vec3 n = vec3(e, 1 - abs(e.x) - abs(e.y));
    if (n.z < 0) n.xy = (1 - abs(n.yx)) * mix(vec2(-1), vec2(1), greaterThanEqual(n.xy, vec2(0)));
    return normalize(n);
}

// Right, up and ahead of a part: ahead as near to the direction asked as its up allows, or as given when that is straight up.
mat3 Axes(vec3 up, vec3 asked, vec3 otherwise) {
    vec3 ahead = asked - up * dot(asked, up);
    ahead = dot(ahead, ahead) > 1e-6 ? normalize(ahead) : otherwise;
    return mat3(cross(up, ahead), up, ahead);
}

// A point that hangs on a bone, in the space of what the bone hangs on: the model, or the turret from its pivot.
vec3 Moved(BoneRow bone, vec3 atRest) { return bone.position + Turned(bone.rotation, atRest * bone.scale); }

struct UnitCorner {
    vec3 place; // from the camera
    vec3 normal;
};

// A corner of a unit's model at this frame. "pose": from RowOf. "entry" only shifts what repeats, so that units do not move in step. A frame row
// stands as it was written: what moves by itself is in it already (FrameUnits.cs). "bones": of the frame; only a row that names some has any, the
// parts of all others stand as they were built.
UnitCorner Stand(UnitRow pose, ModelRows models, BoneRows bones, uint entry, float time, UnitVertex corner) {
    uint model = ModelOf(pose), kind = models.rows[model].kind;
    bool still = (entry & FrameRowEntry) != 0 || pose.built < 1; // nothing moves by itself before it is finished
    float phase = float(entry);
    vec3 up = Turned(pose.rotation, vec3(0, 1, 0)), ahead = Turned(pose.rotation, vec3(0, 0, 1));
    if (kind == KindAir && !still) pose.position.y += sin(time * 1.7 + phase * 0.37) * 0.08;
    if (kind == KindNaval && !still) {
        float t = time * 1.3 + phase * 0.61;
        pose.position.y += sin(t) * 0.05;
        up = normalize(vec3(0, 1, 0) + cross(vec3(0, 1, 0), ahead) * (sin(t * 0.8) * 0.03) + ahead * (sin(t * 1.1) * 0.02));
    }
    mat3 axes = Axes(up, ahead, ahead);
    vec3 pressed = vec3(1, 1 - float(pose.flags >> 16) / 65535, 1), inModel = vec3(corner.x, corner.y, corner.z), normal = UnpackedNormal(corner.normal);
    uint bone = BoneOf(corner), turret = TurretOf(corner);
    if (bone >= FirstMoving && pose.bones != 0) {
        BoneRow moved = bones.rows[(pose.bones & 0x3fffffu) + bone - FirstMoving];
        inModel = Moved(moved, inModel);
        normal = Turned(moved.rotation, normal);
    }
    if (turret != 0) {
        pose.position += axes * (models.rows[model].pivots[turret - 1].xyz * pressed * pose.scale);
        float yaw = models.rows[model].turret == TurretSpins && !still ? time * models.rows[model].spin + phase * 0.7 : pose.turretYaw;
        axes = Axes(up, vec3(cos(yaw), 0, sin(yaw)), axes[2]);
    }
    return UnitCorner(pose.position + axes * (inModel * pressed * pose.scale), axes * normal);
}
#endif
