// What the surface of a unit makes of the light: by pixel for the units near the camera (units-lit.glsl), by corner for those that are
// small in the picture (units-small.vert). Include units-pass.glsl first.
struct Surface {
    vec3 color;
    float gloss; // of what it mirrors
    float rough;
    float metal;
    float open;  // to the light from all sides; the rest is shaded by the model itself
};
struct Light {
    vec3 still;
    vec3 ofSun; // times what shadow and clouds leave of the sun
};

// Mat, in MeshBuilder.cs: below 64 the army's color, to 192 a light, the others the model's own color.
bool OfArmy(float tag) { return tag < 64; }
bool OfLamp(float tag) { return tag >= 64 && tag < 192; }
vec3 OwnColor(vec4 color, uint army) { return OfArmy(color.a * 255) ? armies.colors[min(army, 31)].rgb * (color.r * 1.08) : color.rgb; }
vec3 LampColor(vec4 color) { return color.rgb * (1.6 * emissive); }

// SkinVertex.PackedSkin: number of the layer, occlusion, automatic, and on top how often it repeats on a map unit.
bool Skinned(uint skin) {
    uint needed = (skin & 0x8000u) != 0 ? WithPatterns | WithSurfaces : WithPatterns; // without --materials only the skins chosen by hand
    return (skin & 0xffu) != 0 && (looks & needed) == needed;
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

// What a smooth surface shows of the sky in a direction; the rougher, the more only its light.
vec3 SkyMirrored(vec3 dir, float rough) {
    vec3 dull = SkyLight(sun, dir);
    float clear = (1 - smoothstep(0.1, 0.6, rough)) * smoothstep(-0.05, 0.15, dir.y);
    return clear > 0 ? mix(dull, mix(sky.horizon, sky.top, pow(max(dir.y, 0), 0.55)), clear) : dull;
}

// place: from the camera. Without surface classes a face is dull and mirrors nothing.
Light LightOf(Surface s, vec3 n, vec3 place, vec3 onMap) {
    bool mirrors = (looks & WithSurfaces) != 0;
    if (!mirrors) s.metal = 0, s.open = 1;
    vec3 dull = s.color * (1 - 0.75 * s.metal), sunny = sun.color.rgb * (max(dot(n, sun.direction.xyz), 0) * (0.65 + 0.35 * s.open));
    Light light = Light(dull * (SkyLight(sun, n) * (0.95 * s.open) + sunny * 0.3 + LightsOn(lights, onMap, n)), dull * sunny * 0.65);
    if (mirrors) {
        vec3 toEye = -normalize(place), head = mix(vec3(0.04), s.color, s.metal);
        vec3 mirrored = head + (max(vec3(1 - s.rough), head) - head) * pow(1 - max(dot(n, toEye), 0), 5);
        light.still += SkyMirrored(reflect(-toEye, n), s.rough) * mirrored * (s.gloss * s.open);
        light.ofSun += SunGloss(sun, n, toEye, head, s.rough) * (s.gloss * s.open);
    }
    return light;
}
