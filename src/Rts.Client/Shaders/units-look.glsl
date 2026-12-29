// What the surface of a unit is made of: for the corners as for the pixels. Include units-pass.glsl first.
// Mat, in MeshBuilder.cs: below 64 the army's color, to 192 a light, the others the model's own color.
bool OfArmy(float tag) { return tag < 64; }
bool OfLamp(float tag) { return tag >= 64 && tag < 192; }
vec3 OwnColor(vec4 color, uint army) { return OfArmy(color.a * 255) ? armies.colors[min(army, 31)].rgb * (color.r * 1.08) : color.rgb; }

// The light of what is built or arrives.
const vec3 BuildLight = vec3(0.42, 0.95, 1.3);

// UnitRow.Tint over a color: its own color on top of what the unit is made of. What is tinted glows less by the same part.
vec3 Tinted(vec3 color, uint tint) {
    vec4 over = unpackUnorm4x8(tint);
    return mix(color, over.rgb, over.a);
}
float Untinted(uint tint) { return 1 - float(tint >> 24) / 255; }

// SkinVertex.PackedSkin: number of the layer, occlusion, automatic, and on top how often it repeats on a map unit.
bool Skinned(uint skin) {
    uint needed = (skin & 0x8000u) != 0 ? WithPatterns | WithSurfaces : WithPatterns; // without --materials only the skins chosen by hand
    return (skin & 0xffu) != 0 && (looks & needed) == needed;
}
// What a pixel must know of a skin: the number of the pattern in the table of textures (GpuDevice.MaxTextures: under 4096), and what it does.
const uint TexturedBit = 1u << 31, TeamBit = 1u << 30; // of a textured CAD model: the rest is the material's number
const uint AutomaticBit = 1u << 14, OfArmyBit = 1u << 15, HolesBit = 1u << 16;
uint PatternBits(uint skin, SkinLayer layer, bool ofArmy) {
    return layer.pattern | uint(layer.mode) << 12 | ((skin & 0x8000u) != 0 ? AutomaticBit : 0) | (ofArmy ? OfArmyBit : 0) | (unpackHalf2x16(skin).y < 0 ? HolesBit : 0);
}
float OpenOf(uint skin) { return 1 - min(float(skin >> 8 & 0x7fu) * (1.3 / 127), 0.85); }

// A place of the model on the plane that looks along an axis. On the side of a track its links lie along the track.
vec2 Along(int axis, vec3 p, bool track) { return axis == 1 ? p.xz : axis == 2 ? vec2(p.x, -p.y) : track ? vec2(-p.y, p.z) : vec2(p.z, -p.y); }
int MainAxis(vec3 n) { vec3 a = abs(n); return a.y >= max(a.x, a.z) ? 1 : a.x >= a.z ? 0 : 2; }
bool IsTrack(vec4 color) { return abs(color.a * 255 - 220) < 4; }

// Dust from the ground, by the height above the foot of the model.
float Dusty(float height) { return looks != 0 ? mix(0.55, 1, smoothstep(0.05, 1.2, height)) : 1; }

// Burnt patches that grow with the damage: how much of a place is burnt.
const vec3 Soot = vec3(0.055, 0.05, 0.045);
float Burnt(vec3 p, float damage) {
    vec4 spots = Noises(sky, p.xz * 1.4 + vec2(p.y * 0.8, 3.1)), small = Noises(sky, p.zy * 3.3 + vec2(7, 1));
    return smoothstep(1.02 - damage * 0.62, 1.12 - damage * 0.62, spots.r * 0.6 + small.g * 0.4 + small.b * 0.12);
}
