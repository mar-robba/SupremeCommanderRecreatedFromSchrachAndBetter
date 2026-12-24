#version 460
// A solid unit that is small in the picture (UnitSelection.SmallPixel): its triangles are about as small as pixels, so the light is made at the
// corners, with the formulas of units-lit.glsl where a pixel is as large as a bevel, and as little as possible is handed over.
#include "units-pass.glsl"
#include "units-light.glsl"
layout(location = 0) out vec3 place;  // from the camera, moved out along the normal as SunShadow does
layout(location = 1) out vec3 still;  // Light, in the fog of war
layout(location = 2) out vec3 ofSun;
layout(location = 3) out vec4 onFace; // the place on the pattern, its number (0 = none, below 0 only holes), and the height above the foot of the model
void main() {
    uint entry = seen.entries[gl_InstanceIndex];
    UnitRow pose = RowOf(view, before, now, ofFrame, entry);
    UnitVertex corner = vertices.vertices[gl_VertexIndex];
    UnitCorner at = Stand(pose, models, entry, time, corner);
    uint model = ModelOf(pose), skin = skins.vertices[gl_VertexIndex].skin;
    vec3 inModel = vec3(corner.x, corner.y, corner.z), onMap = OnMap(view, at.place);
    vec4 color = unpackUnorm4x8(corner.color);
    gl_Position = ToScreen(view, at.place);
    place = at.place + at.normal * (0.02 + 1.5 * sun.direction.w);
    onFace = vec4(0, 0, 0, inModel.y + ((corner.boneAndPivot & 0xffffu) == TurretBone ? models.rows[model].pivots[corner.boneAndPivot >> 16].y : 0));

    float burnt = pose.damage > 0.5 ? Burnt(inModel, min(pose.damage * 2 - 1, 1)) : 0, glow = OfLamp(color.a * 255) ? 1 - burnt : 0;
    vec2 made = (looks & WithSurfaces) != 0 ? materials.surfaces[models.rows[model].style * SurfaceKinds + SurfaceKind(corner.color)].xy : vec2(1, 0);
    Light light = LightOf(Surface(mix(OwnColor(color, ArmyOf(pose)), Soot, burnt * 0.88), 1 - 0.7 * burnt, made.x, made.y, OpenOf(skin)), at.normal, at.place, onMap);
    ofSun = light.ofSun * ((1 - glow) * SunThroughClouds(sky, onMap.xz));
    still = mix(light.still, LampColor(color), glow);
    if (glow > 0) onFace.w = 1000; // no dust on a lamp

    if (Skinned(skin)) {
        SkinLayer layer = materials.layers[(skin & 0xffu) - 1];
        float repeats = unpackHalf2x16(skin).y;
        bool automatic = (skin & 0x8000u) != 0;
        onFace.xy = automatic ? Along(MainAxis(UnpackedNormal(corner.normal)), inModel, IsTrack(color)) * repeats : unpackHalf2x16(skins.vertices[gl_VertexIndex].place) * vec2(1, -1) * abs(repeats);
        onFace.z = repeats < 0 ? -float(layer.pattern) : float(layer.pattern);
    }
}
