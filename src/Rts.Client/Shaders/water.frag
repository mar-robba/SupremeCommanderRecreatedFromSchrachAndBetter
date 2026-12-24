#version 460
#extension GL_GOOGLE_include_directive : require
// It covers what lies behind and shows it again from a copy: bent by the waves, and with less of its red than of its blue.
#include "view.glsl"
#include "sun.glsl"
#include "fog.glsl"
#include "sky.glsl"
#include "lights.glsl"
#include "ground.glsl"
#include "water.glsl"
#include "world.glsl"
layout(push_constant) uniform WaterParameters {
    View view; Sun sun; Fog fog; Sky sky; Lights lights; Water water; WaterTiles tiles; GroundCorners corners; WakeCells wakes;
    vec2 pixels; // of the frame
    vec4 copied; // the pixels that `behind` holds: the middle of the first and of the last
    uint solidDepth, repeating, behind, skyPicture, standing; // standing: what stands above the water, half the size (water-mirror.frag). repeating: the sampler sky.repeating would do, but with its anisotropy the processor-only driver gathers other texels
};
layout(location = 0) in vec3 fromCamera;
layout(location = 0) out vec4 result;

// Of the triangles that ground.vert draws close to the camera; far away they are coarser and may lie lower than this.
float GroundHeight(vec2 onMap) {
    ivec2 cell = clamp(ivec2(floor(onMap)), ivec2(0), ivec2(water.mapSize) - 1);
    vec2 f = onMap - cell;
    int at = cell.y * (int(water.mapSize.x) + 1) + cell.x, below = at + int(water.mapSize.x) + 1;
    float right = corners.rows[at + 1].height, down = corners.rows[below].height;
    if (f.x + f.y <= 1) {
        float first = corners.rows[at].height;
        return first + (right - first) * f.x + (down - first) * f.y;
    }
    float last = corners.rows[below + 1].height;
    return last + (down - last) * (1 - f.x) + (right - last) * (1 - f.y);
}

// How steep the noise is, for each of its cells: from the four corners, so one reading. It fades where a pixel holds half a cell or more: there it would only flicker.
vec2 Slope(vec2 p, float cellsPerPixel) {
    float kept = 1 - smoothstep(0.4, 1, cellsPerPixel);
    if (kept <= 0) return vec2(0);
    vec2 cell = floor(p), f = p - cell, u = f * f * (3 - 2 * f), du = 6 * f * (1 - f);
    vec4 c = textureGather(FromTable(sky.noise, repeating), (cell + 1) / 256, 0); // 0 1, 1 1, 1 0, 0 0
    return kept * du * vec2(mix(c.z - c.w, c.y - c.x, u.y), mix(c.x - c.w, c.y - c.z, u.x));
}

// One size of waves. Each lies turned on the map: with the cells of all of them along one axis the sun's glitter is a grid.
vec2 Waves(vec2 onMap, mat2 turn, float cellsPerUnit, vec2 moved, float unitsPerPixel) {
    return Slope(turn * onMap * cellsPerUnit + moved, unitsPerPixel * cellsPerUnit) * turn; // * turn: turned back
}

// Three crests that run to the shore, one behind the other, each broken up by noise.
float ShoreWaves(vec2 onMap, float fine) {
    float far = textureLod(FromTable(water.shore, water.smoothing), onMap * water.shorePerUnit + water.shoreFrom, 0).r * water.shoreRange;
    if (far >= 9) return 0;
    float late = Noises(sky, onMap * 0.045).g, sum = 0;
    for (int i = 0; i < 3; i++) {
        float way = fract(water.time * 0.075 + i / 3.0 + late * 0.6), x = (far - (1 - way) * 9) / (0.5 + 0.4 * way);
        sum += exp(-x * x) * smoothstep(0, 0.25, way) * (0.35 + 0.65 * way);
    }
    vec2 turned = mat2(0.8, -0.6, 0.6, 0.8) * onMap; // along the axes of the map the gaps would be squares
    float gaps = Noises(sky, turned * 0.42 + vec2(sky.time * 0.05, 0)).b * 0.65 + Noises(sky, turned * 1.13 - vec2(0, sky.time * 0.07)).a * 0.35;
    return sum * (1 - smoothstep(3, 9, far)) * smoothstep(0.3, 0.8, gaps * 0.75 + late * 0.45) * (0.7 + 0.45 * fine);
}

// Four noises, each the sum of four sizes: 0 to 0.94.
vec4 Layered(vec2 p) {
    vec4 sum = vec4(0);
    for (int i = 0; i < 4; i++, p = p * 2.03 + CloudStep) sum += Noises(sky, p) * exp2(-1 - i);
    return sum;
}

// Molten rock under plates of crust that drift slowly.
vec3 Lava(vec2 p, float time, float murky, vec3 n) {
    float hot = Layered(p * 0.07 + time * vec2(0.011, 0.007) + Layered(p * 0.03 - time * 0.004).yz * 1.6).x;
    vec3 molten = mix(water.shallow, water.deep, smoothstep(0.25, 0.55, hot)) * (1.15 + 0.15 * sin(time * 0.8 + hot * 14));
    vec3 rock = vec3(0.07, 0.045, 0.035) * (0.6 + 0.5 * max(dot(n, sun.direction.xyz), 0)) + water.deep * 0.35 * (1 - smoothstep(0.6, 0.75, hot));
    return mix(molten, rock, smoothstep(0.47, 0.6, hot) * (0.55 + 0.45 * murky));
}

// How much farther than the surface the solid thing in this pixel is, as a part of the way to the surface; below 0: before it.
float Beyond(vec2 pixel) { return AheadOf(view, texelFetch(FromTable(solidDepth, water.smoothing), ivec2(pixel), 0).r) * gl_FragCoord.w - 1; }

// The pixel in which a place of the surface lies when a wave moves it on the map.
vec2 Moved(vec3 n, float units) {
    vec4 at = ToScreen(view, fromCamera + vec3(n.x, 0, n.z) * units);
    return clamp((at.xy / at.w * 0.5 + 0.5) * pixels, copied.xy, copied.zw);
}

// The pixel whose solid thing is seen here: moved less where the water is thin. What stands before the water is never seen in it.
vec2 Bent(vec3 n, float thick) {
    vec2 pixel = Moved(n, 0.75 * clamp(thick * 0.4, 0, 1));
    return Beyond(pixel) > 0 ? pixel : gl_FragCoord.xy;
}

void main() {
    vec3 onMap = OnMap(view, fromCamera);
    vec2 p = onMap.xz;
    float time = sky.time, deep = water.level - GroundHeight(p), pixel = fwidth(deep), cells = length(fwidth(p));
    if (deep < -0.02) discard; // before the ground close by, or over a coarse piece of it that lies too low

    float thick = max(Beyond(gl_FragCoord.xy), 0) / gl_FragCoord.w; // of the water, to the solid thing behind this pixel

    bool simple = water.plain + water.glow > 0;
    float wake = simple ? 0 : WakeAt(wakes, water.wakes, p);
    vec2 slope = Waves(p, mat2(0.8, 0.6, -0.6, 0.8), 0.45, time * vec2(0.21, 0.13), cells) * 0.27 + Waves(p, mat2(-0.28, 0.96, -0.96, -0.28), 1.1, time * vec2(-0.17, 0.23) + 31, cells) * 0.33
        + Waves(p, mat2(0.96, -0.28, 0.28, 0.96), 2.7, time * vec2(-0.4, 0.31) + 77, cells) * 0.27;
    slope *= 0.28 + min(wake, 1) * 0.35;
    vec3 n = normalize(vec3(-slope.x, 1, -slope.y)), toEye = -normalize(fromCamera), mirrored = reflect(-toEye, n);
    mirrored.y = abs(mirrored.y);
    vec3 calm = reflect(-toEye, normalize(vec3(-slope.x * 0.3, 1, -slope.y * 0.3))); // a wave throws a cloud far away: with all of the slope, torn spots
    calm.y = abs(calm.y);
    float fresnel = 0.02 + 0.98 * pow(1 - max(dot(n, toEye), 0), 5), inSun = SunThroughClouds(sky, p);

    vec2 seen = Bent(n, thick);
    float murky = 1 - exp(-max(deep, 0) * 0.32), // of the water below, not to what the eye meets: from low down each ridge of the bed would be an edge in it
         path = min(length(fromCamera) * max(Beyond(seen), 0), 200), through = exp(-path * 0.2);
    vec3 body = mix(water.shallow, water.deep, murky) * (0.62 + 0.4 * max(dot(n, sun.direction.xyz), 0) * inSun);
    vec3 above = simple ? mix(sky.horizon, sky.top, mirrored.y) : textureLod(FromTable(skyPicture, water.smoothing), SkyPlace(calm), 0).rgb; // the sun's own light comes below, wider than its disc
    float mirror = clamp(0.12 + fresnel * 0.75, 0, 0.9);
    if (!simple) {
        vec2 size = textureSize(FromTable(standing, water.smoothing), 0), corner = round(Moved(n, 1.5) / 2 + 0.25);
        vec4 stands = vec4(0); // the mean of 4 x 4 texels, from the corner between them: water-mirror.frag starts each of 16 elsewhere, and the upper edge of a hill would be a comb
        for (int i = 0; i < 4; i++) stands += textureLod(FromTable(standing, water.smoothing), (corner + vec2(i & 1, i >> 1) * 2 - 1) / size, 0) / 4;
        above = above * (1 - stands.a) + stands.rgb;
        mirror = min(mirror + stands.a * 0.22, 0.95); // more than real water: a shore or a hull in it is to be seen from above too
    }
    float glitter = pow(max(dot(mirrored, sun.direction.xyz), 0), 160) * 1.6 * inSun;
    if (water.glow > 0) {
        body = mix(body, Lava(p, time, murky, n), water.glow);
        through = mix(through, max(0.14 - murky, 0), water.glow);
        mirror *= 1 - 0.85 * water.glow;
        glitter *= 1 - 0.8 * water.glow;
    }
    vec3 own = body * (1 - through) * (1 - mirror) + above * mirror + sun.color.rgb * glitter;
    own += LightsOn(lights, onMap, n) * (0.22 + 0.5 * fresnel);

    // Foam: where something solid is just below or breaks through, at the shore, behind ships.
    vec4 noise = Noises(sky, p * 2.2 + time * vec2(0.35, -0.25));
    float foam = (1 - smoothstep(0, 0.55, min(thick, max(deep, 0) + 0.6))) * (0.45 + 0.7 * noise.r) + (simple ? 0 : ShoreWaves(p, noise.r) * 0.5) + smoothstep(0.04, 0.7, wake) * (0.55 + 0.6 * noise.b);
    foam = clamp(foam, 0, 1) * 0.85;
    own = mix(own, water.foam * (0.75 + 0.3 * inSun), foam);

    vec3 left = mix(vec3(1), water.shallow * 1.7, 0.4) * (through * (1 - mirror) * (1 - foam)); // of the picture behind
    float covers = max(1 - through * (1 - mirror) * (1 - foam), 1e-3);
    own = InHaze(fog, InFogOfWar(fog, own / covers, p), fromCamera) * covers;
    float edge = clamp(deep / max(pixel, 1e-4), 0, 1); // the line of the water ends within a pixel, not in steps
    own += left * textureLod(FromTable(behind, water.smoothing), seen / textureSize(FromTable(behind, water.smoothing), 0), 0).rgb;
    result = vec4(max(own + BlendedGrain(own), vec3(0)), 1) * edge;
}
