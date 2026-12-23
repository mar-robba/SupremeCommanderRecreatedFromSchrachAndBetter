// Sun, sky light and the sun's shadow: the formulas of Shaders.Lit.cs, Shaders.Units.cs and Shaders.Common.cs. The C# twin: FrameData.cs.
#ifndef SUN_GLSL
#define SUN_GLSL
#extension GL_EXT_buffer_reference : require
#include "table.glsl"
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Sun {
    mat4 toShadow;  // from the camera to the shadow map: x and y from -1 to 1, depth 1 near the sun and 0 far from it
    vec4 direction; // towards the sun, length 1
    vec4 color;
    vec4 sky[9];    // the light of the sky by direction: SH9, irradiance / pi
};

// 1 in the sun, 0 in the shade: five readings of the shadow map. map: its number and that of a sampler that compares, asked
// for in the pass that declares to read it; number 0 = no shadows.
float SunShadow(Sun sun, uvec2 map, vec3 fromCamera, vec3 n) {
    if (map.x == 0) return 1;
    vec4 at = sun.toShadow * vec4(fromCamera + n * 0.06, 1);
    vec3 p = vec3(at.xy / at.w * 0.5 + 0.5, at.z / at.w);
    if (p.x <= 0 || p.x >= 1 || p.y <= 0 || p.y >= 1 || p.z <= 0) return 1;
    p.z += 0.0015;
    vec2 o = 1 / vec2(textureSize(FromTable(map.x, map.y), 0));
    return (textureLod(FromTableCompared(map.x, map.y), p, 0)
        + textureLod(FromTableCompared(map.x, map.y), p + vec3(o.x, 0, 0), 0) + textureLod(FromTableCompared(map.x, map.y), p - vec3(o.x, 0, 0), 0)
        + textureLod(FromTableCompared(map.x, map.y), p + vec3(0, o.y, 0), 0) + textureLod(FromTableCompared(map.x, map.y), p - vec3(0, o.y, 0), 0)) / 5;
}

vec3 SkyLight(Sun sun, vec3 n) {
    vec3 c = sun.sky[0].rgb * 0.282095
        + 0.488603 * (sun.sky[1].rgb * n.y + sun.sky[2].rgb * n.z + sun.sky[3].rgb * n.x)
        + 1.092548 * (sun.sky[4].rgb * (n.x * n.y) + sun.sky[5].rgb * (n.y * n.z) + sun.sky[7].rgb * (n.x * n.z))
        + sun.sky[6].rgb * (0.315392 * (3 * n.z * n.z - 1)) + sun.sky[8].rgb * (0.546274 * (n.x * n.x - n.y * n.y));
    return max(c, vec3(0));
}

// What a dull surface gets, to multiply by its color.
vec3 SunAndSky(Sun sun, vec3 n, float shadow) {
    return SkyLight(sun, n) * 0.95 + sun.color.rgb * max(dot(n, sun.direction.xyz), 0) * mix(0.3, 0.95, shadow);
}

// The sun mirrored by a rough surface (GGX, Schlick-Smith, Schlick), times N.L; toEye has length 1, f0 is the color seen head-on.
vec3 SunGloss(Sun sun, vec3 n, vec3 toEye, vec3 f0, float rough) {
    vec3 l = sun.direction.xyz, h = normalize(l + toEye);
    float ndl = max(dot(n, l), 0), ndv = max(dot(n, toEye), 1e-3), ndh = max(dot(n, h), 0), vdh = max(dot(toEye, h), 0);
    float a = max(rough * rough, 0.002), a2 = a * a;
    float d = ndh * ndh * (a2 - 1) + 1;
    float k = (rough + 1) * (rough + 1) * 0.125;
    float seen = 1 / ((ndl * (1 - k) + k) * (ndv * (1 - k) + k));
    return (a2 / (3.14159265 * d * d)) * seen * 0.25 * ndl * (f0 + (1 - f0) * pow(1 - vdh, 5)) * sun.color.rgb;
}
#endif
