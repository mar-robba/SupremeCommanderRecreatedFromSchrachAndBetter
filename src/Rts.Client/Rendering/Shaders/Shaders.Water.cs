namespace Rts.Client.Rendering;

/// <summary>
/// (V9) Water shaders (<c>TerrainRenderer.Water.cs</c>, rendering.md "Water and sky"): the <c>watersky</c> chunk of the
/// terrain shaders (caustics on the sea bed, cloud shadows), the refraction / reflection water surface, the
/// half-resolution screen-space reflection pass and the wake texture passes (decay, stamps).
/// </summary>
public static partial class Shaders
{
    /// <summary>The <c>watersky</c> chunk (after <c>common</c>): cloud density of the sky dome and of the cloud shadows
    /// (<see cref="WaterSkyMath.CloudUv"/>: (xz - cloudOff) / scale), procedural caustics. <c>wsOn</c> 0 = no term
    /// (Low, switch off: the terrain draws as before V9).</summary>
    public const string WaterSkyFs = """
        uniform float wsOn;
        uniform vec2 cloudOff0, cloudOff1; // drift offsets of the two layers (world units)
        uniform float cloudCover;          // SkyLook.CloudCover
        uniform float cloudShadowK;        // SkyLook.ShadowStrength
        uniform vec2 cloudSunShift;        // ground -> cloud plane along the sun (WaterSkyMath.ShadowXz, negated)
        uniform float causticsOn;          // 1 = water (caustics), 0 = lava or no water
        uniform sampler2D noiseTex;        // WaterSkyMath.NoiseLattice: 256² RGBA8, repeat, bilinear
        // Four independent value noises at p in one fetch (smoothstep weights through the bilinear filter: the same
        // function as vnoise, WaterSkyMath.NoiseAt; repeats every 256 units).
        vec4 tnoise(vec2 p) {
            vec2 i = floor(p), f = fract(p);
            return textureLod(noiseTex, (i + f * f * (3.0 - 2.0 * f) + 0.5) * (1.0 / 256.0), 0.0);
        }
        float cloudLayer0(vec2 xz) {
            vec2 p = (xz - cloudOff0) / 180.0;
            float s = tnoise(p).r * 0.5;
            p = p * 2.03 + vec2(17.1, 9.7); s += tnoise(p).g * 0.25;
            p = p * 2.03 + vec2(17.1, 9.7); s += tnoise(p).b * 0.125;
            p = p * 2.03 + vec2(17.1, 9.7); s += tnoise(p).a * 0.0625;
            return s;
        }
        float cloudLayer1(vec2 xz) {
            vec2 p = (xz - cloudOff1) / 70.0;
            return tnoise(p).b * 0.62 + tnoise(p * 2.07 + vec2(5.2, 1.3)).a * 0.38;
        }
        float cloudCoverage(float c) {
            float t = mix(0.78, 0.30, cloudCover);
            return smoothstep(t - 0.04, t + 0.16, c);
        }
        // Sun factor on the ground under the clouds (1 = no cloud); cheap: layer 0 at 2 octaves + layer 1.
        float cloudShadow(vec3 wpos) {
            if (wsOn < 0.5 || cloudShadowK <= 0.0) return 1.0;
            vec2 xz = wpos.xz + cloudSunShift;
            vec2 p = (xz - cloudOff0) / 180.0;
            float c = (tnoise(p).r * 0.5 + tnoise(p * 2.03 + vec2(17.1, 9.7)).g * 0.25) * 1.253; // layer 0's range
            c = c * 0.72 + cloudLayer1(xz) * 0.28;
            return 1.0 - cloudShadowK * cloudCoverage(c);
        }
        // Caustic web on the sea bed: the ridge where two drifting noise fields cross, depth-faded.
        float caustics(vec3 wpos, float depth) {
            if (wsOn < 0.5 || causticsOn <= 0.0 || depth <= 0.0) return 0.0;
            vec2 p = wpos.xz * 0.55;
            float a = tnoise(p + vec2(time * 0.31, time * 0.19)).r;
            float b = tnoise(p * 1.37 - vec2(time * 0.23, -time * 0.29) + 3.7).g;
            float r = 1.0 - clamp(abs(a - b) * 4.2, 0.0, 1.0);
            float c = r * r * r * r;
            float a2 = tnoise(p * 2.3 + vec2(-time * 0.41, time * 0.27) + 9.1).b;
            float b2 = tnoise(p * 2.9 + vec2(time * 0.37, time * 0.33) + 1.9).a;
            float r2 = 1.0 - clamp(abs(a2 - b2) * 5.0, 0.0, 1.0);
            c += r2 * r2 * r2 * r2 * 0.5;
            return c * smoothstep(0.0, 0.35, depth) * exp(-depth * 0.22) * causticsOn;
        }
        """;

    /// <summary>Linear eye depth of a depth-buffer value (<c>depthParams</c> = near, far of the projection).</summary>
    private const string LinDepthFs = """
        uniform vec2 depthParams;
        float linDepth(float d) {
            float n = depthParams.x, f = depthParams.y;
            return 2.0 * n * f / (f + n - (d * 2.0 - 1.0) * (f - n));
        }
        """;

    private static readonly string WaterV9Fs = ShaderSource.Assemble("""
        #include common
        #include fogofwar
        #include lights
        #include skylight
        #include watersky
        in vec3 vWorld;
        in vec3 vNormal;
        in vec4 vColor;
        uniform sampler2D texture0;   // heightmap (one texel per vertex)
        uniform sampler2D sceneColor; // the scene drawn so far (PostFx.CopyColorDepth)
        uniform sampler2D sceneDepth;
        uniform sampler2D ssrTex;     // half-resolution reflections: rgb, a = confidence
        uniform float ssrK;           // WaterSkyMath.SsrLodFade (0 = the pass did not run)
        uniform sampler2D shoreTex;   // distance to the shore / ShoreRange (WaterSkyMath.ShoreDistance)
        uniform sampler2D wakeTex;    // foam left by ships, hovers, splashes (decays over ~20 s)
        uniform vec2 screenTexel;     // 1 / scene size
        uniform mat4 invViewProj;
        uniform vec2 mapSize;
        uniform float waterLevel;
        uniform vec2 shoreUvScale;    // world xz -> shore field uv
        uniform float shoreRange;
        uniform vec3 shallowCol, deepCol, foamCol;
        uniform float wakeTime;       // game time (shore wave phase)
        uniform float copyOn;         // 1 = the scene copies exist (near), 0 = far camera: heightmap depth, blended
        layout(location = 0, index = 0) out vec4 finalColor;
        // far camera: the scene behind × blendK (blend GL_ONE, GL_SRC1_COLOR); no comment may end this string
        layout(location = 0, index = 1) out vec4 blendK;
        """ + LinDepthFs + """
        // Value noise with its gradient (the old water's vnoise, derived analytically: one call per octave).
        vec3 vnoised(vec2 p) {
            vec2 i = floor(p), f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f), du = 6.0 * f * (1.0 - f);
            float a = hash12(i), b = hash12(i + vec2(1.0, 0.0)), c = hash12(i + vec2(0.0, 1.0)), d = hash12(i + vec2(1.0, 1.0));
            float k1 = b - a, k2 = c - a, k3 = a - b - c + d;
            return vec3(a + k1 * u.x + k2 * u.y + k3 * u.x * u.y, du * vec2(k1 + k3 * u.y, k2 + k3 * u.x));
        }
        // Gradient of the old water's wave height (same three octaves, same drift).
        vec2 waveGrad(vec2 p) {
            return vnoised(p * 0.45 + vec2(time * 0.21, time * 0.13)).yz * (0.6 * 0.45)
                 + vnoised(p * 1.1 - vec2(time * 0.17, -time * 0.23)).yz * (0.3 * 1.1)
                 + vnoised(p * 2.7 + vec2(-time * 0.4, time * 0.31)).yz * (0.1 * 2.7);
        }
        void main() {
            vec2 p = vWorld.xz;
            float ground = texture(texture0, (p + 0.5) / (mapSize + 1.0)).r;
            float hdepth = waterLevel - ground;
            if (hdepth < -0.02) discard;
            vec2 suv = gl_FragCoord.xy * screenTexel;
            vec3 V = normalize(camPos - vWorld);
            float linW = linDepth(gl_FragCoord.z);
            float thick, vdepth, path;
            if (copyOn > 0.5) {
                float zs = texture(sceneDepth, suv).r;
                thick = max(linDepth(zs) - linW, 0.0);             // along the view: water in front of the scene
                vec4 sp = invViewProj * vec4(suv * 2.0 - 1.0, zs * 2.0 - 1.0, 1.0);
                vec3 spos = sp.xyz / sp.w;
                vdepth = max(waterLevel - spos.y, 0.0);            // true depth of what lies under (sea bed, hull)
                path = min(distance(vWorld, spos), 200.0);         // light path through the water
            } else {
                vdepth = max(hdepth, 0.0);                         // far camera: the sea bed of the heightmap
                path = min(vdepth / max(V.y, 0.08), 200.0);
                thick = path;
            }
            float wk = texture(wakeTex, p / mapSize).r;
            vec2 g = waveGrad(p);
            float rough = 0.28 + min(wk, 1.0) * 0.35;
            vec3 n = normalize(vec3(-g.x * rough, 1.0, -g.y * rough));
            float ndv = max(dot(n, V), 0.0);
            float fres = 0.02 + 0.98 * pow(1.0 - ndv, 5.0);
            float sunVis = cloudShadow(vWorld);
            // Refraction: the scene behind, displaced by the waves; a displaced sample in front of the surface (a hull
            // above the water) falls back to the straight one.
            vec3 refr = vec3(0.0);
            if (copyOn > 0.5) {
                vec2 off = n.xz * (0.9 / max(linW, 1.0)) * clamp(thick * 0.4, 0.0, 1.0);
                if (linDepth(texture(sceneDepth, suv + off).r) < linW) off = vec2(0.0);
                refr = texture(sceneColor, suv + off).rgb;
            }
            // Water body: shallow -> deep by the true depth, lit by sun and sky.
            float dk = 1.0 - exp(-vdepth * 0.32);
            vec3 body = mix(shallowCol, deepCol, dk) * (0.62 + 0.4 * max(dot(n, sunDir), 0.0) * sunVis);
            float T = exp(-path * 0.2);                            // Beer-Lambert over the path
            vec3 tint = mix(vec3(1.0), shallowCol * 1.7, 0.4);
            // Reflection: screen-space hits, else the prefiltered sky.
            vec3 R = reflect(-V, n);
            R.y = abs(R.y);
            vec4 ssr = ssrK > 0.0 ? texture(ssrTex, suv + n.xz * 0.015) * ssrK : vec4(0.0);
            vec3 skyR = skySpecular(R, 0.06) * 1.05;
            vec3 refl = mix(skyR, ssr.rgb, ssr.a);
            float reflW = clamp(0.12 + fres * 0.75 + ssr.a * 0.22, 0.0, 0.9);
            float spec = pow(max(dot(R, sunDir), 0.0), 160.0) * 1.6 * sunVis;
            // Foam: contact with hulls and shores (thin water in front of the scene), shore waves, wakes.
            vec4 nf = tnoise(p * 2.2 + vec2(time * 0.35, -time * 0.25));
            float fn = nf.r;
            float contact = (1.0 - smoothstep(0.0, 0.55, min(thick, hdepth + 0.6))) * (0.45 + 0.7 * fn);
            float sd = texture(shoreTex, (p * shoreUvScale) + 0.5 / textureSize(shoreTex, 0)).r * shoreRange;
            float sw = 0.0;
            float rnd = tnoise(p * 0.045).g;
            for (int i = 0; i < 3; i++) {
                float ph = fract(wakeTime * 0.075 + float(i) / 3.0 + rnd * 0.6);
                float front = (1.0 - ph) * 9.0;                       // the front runs in towards the shore
                float x = (sd - front) / (0.5 + 0.4 * ph);
                sw += exp(-x * x) * smoothstep(0.0, 0.25, ph) * (0.35 + 0.65 * ph);
            }
            // Break-up of the bands: rotated two-octave noise (one axis-aligned octave through a steep gate reads as
            // square blobs), the fine noise only shades them.
            vec2 pr = mat2(0.8, -0.6, 0.6, 0.8) * p;
            float brk = tnoise(pr * 0.42 + vec2(time * 0.05, 0.0)).b * 0.65 + tnoise(pr * 1.13 - vec2(0.0, time * 0.07)).a * 0.35;
            sw *= (1.0 - smoothstep(3.0, 9.0, sd)) * smoothstep(0.3, 0.8, brk * 0.75 + rnd * 0.45) * (0.7 + 0.45 * fn);
            float wake = smoothstep(0.04, 0.7, wk) * (0.55 + 0.6 * nf.b);
            float foam = clamp(contact + sw * 0.5 + wake, 0.0, 1.0);
            // Compose like a blend over the (already fogged) scene: refr * wR + own, fog / fog of war on own only.
            float a = 1.0 - T;
            vec3 own = body * a * (1.0 - reflW) + refl * reflW + sunColor * spec;
            own += dynLights(vWorld, n) * (0.22 + 0.5 * fres);
            float wR = T * (1.0 - reflW);
            own = mix(own, foamCol * (0.75 + 0.3 * sunVis), foam * 0.85);
            wR *= 1.0 - foam * 0.85;
            vec3 ownN = own / max(1.0 - wR, 1e-3);
            ownN = applyFogOfWar(ownN, vWorld.xz);
            ownN = applyFog(ownN, vWorld);
            if (copyOn > 0.5) {
                finalColor = vec4(mix(ownN, refr * tint, wR), 1.0);
                blendK = vec4(0.0);
            } else {                                               // the same mix, done by the blend unit
                finalColor = vec4(ownN * (1.0 - wR), 1.0);
                blendK = vec4(tint * wR, 0.0);
            }
        }
        """);

    /// <summary>Fullscreen triangle of the off-screen passes (uv 0..1 over the target).</summary>
    private const string WaterPassVs = """
        #version 330
        in vec3 vertexPosition;
        out vec2 vUv;
        void main() {
            vUv = vertexPosition.xy * 0.5 + 0.5;
            gl_Position = vec4(vertexPosition.xy, 0.0, 1.0);
        }
        """;

    /// <summary>Screen-space reflections of the water plane at half resolution: the view ray meets the plane, its
    /// mirror ray marches <see cref="WaterSkyMath.SsrSteps"/> quadratic steps (<see cref="WaterSkyMath.SsrSampleT"/>)
    /// against the scene depth, 4 bisections refine a hit; a = confidence (screen-edge fade
    /// <see cref="WaterSkyMath.SsrEdgeFade"/> × distance fade). Misses and dry pixels write 0.</summary>
    private static readonly string SsrFs = ShaderSource.Assemble("""
        in vec2 vUv;
        uniform sampler2D sceneColor;
        uniform sampler2D sceneDepth;
        uniform mat4 invViewProj;
        uniform mat4 viewProj;
        uniform vec3 camPos;
        uniform float waterLevel;
        out vec4 finalColor;
        """ + LinDepthFs + """
        float edgeFade(vec2 uv) {
            float d = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
            float t = clamp(d / 0.08, 0.0, 1.0);
            return t * t * (3.0 - 2.0 * t);
        }
        vec3 project(vec3 p, out float w) {
            vec4 c = viewProj * vec4(p, 1.0);
            w = c.w;
            return vec3(c.xy / c.w * 0.5 + 0.5, c.w);
        }
        void main() {
            finalColor = vec4(0.0);
            vec2 ndc = vUv * 2.0 - 1.0;
            vec4 pf = invViewProj * vec4(ndc, 1.0, 1.0);
            vec3 dir = normalize(pf.xyz / pf.w - camPos);
            if (dir.y > -1e-4 || camPos.y <= waterLevel) return;
            float t = (waterLevel - camPos.y) / dir.y;
            float zs = textureLod(sceneDepth, vUv, 0.0).r;
            vec4 ps = invViewProj * vec4(ndc, zs * 2.0 - 1.0, 1.0);
            if (distance(ps.xyz / ps.w, camPos) < t - 0.15) return; // something above the water covers this pixel
            vec3 wp = camPos + dir * t;
            vec3 r = vec3(dir.x, -dir.y, dir.z);
            float len = clamp(t * 0.6, 24.0, 240.0);
            float jit = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
            float prevS = 0.0;
            for (int i = 0; i < 16; i++) {
                float s = (float(i) + jit) / 16.0;
                s *= s;
                float w;
                vec3 q = project(wp + r * (len * s), w);
                if (w <= 0.0 || q.x < 0.0 || q.x > 1.0 || q.y < 0.0 || q.y > 1.0) return;
                float diff = w - linDepth(textureLod(sceneDepth, q.xy, 0.0).r);
                if (diff > 0.0) {
                    if (diff > len * (s - prevS) * 1.5 + 1.5) return; // passed behind a thick object: a miss
                    float lo = prevS, hi = s;
                    for (int k = 0; k < 4; k++) {
                        float m = (lo + hi) * 0.5;
                        vec3 qm = project(wp + r * (len * m), w);
                        if (w - linDepth(textureLod(sceneDepth, qm.xy, 0.0).r) > 0.0) hi = m; else lo = m;
                    }
                    vec3 qh = project(wp + r * (len * hi), w);
                    float conf = edgeFade(qh.xy) * (1.0 - clamp((hi - 0.6) / 0.4, 0.0, 1.0));
                    finalColor = vec4(textureLod(sceneColor, qh.xy, 0.0).rgb, conf);
                    return;
                }
                prevS = s;
            }
        }
        """);

    /// <summary>Wake texture, decay pass: the previous foam × <see cref="WaterSkyMath.WakeDecay"/>, a little spread to
    /// the neighbours (<c>blurK</c> from the game time step).</summary>
    private static readonly string WakeDecayFs = ShaderSource.Assemble("""
        in vec2 vUv;
        uniform sampler2D prevTex;
        uniform vec2 texel;
        uniform float decay;
        uniform float blurK;
        out vec4 finalColor;
        void main() {
            float c = texture(prevTex, vUv).r;
            float nb = (texture(prevTex, vUv + vec2(texel.x, 0.0)).r + texture(prevTex, vUv - vec2(texel.x, 0.0)).r
                      + texture(prevTex, vUv + vec2(0.0, texel.y)).r + texture(prevTex, vUv - vec2(0.0, texel.y)).r) * 0.25;
            finalColor = vec4(mix(c, nb, blurK) * decay, 0.0, 0.0, 1.0);
        }
        """);

    private const string WakeStampVs = """
        #version 330
        in vec3 vertexPosition;
        in vec2 vertexTexCoord;
        in vec4 vertexColor;
        uniform mat4 mvp;
        out vec2 vUv;
        out float vStrength;
        void main() {
            vUv = vertexTexCoord * 2.0 - 1.0;
            vStrength = vertexColor.r;
            gl_Position = mvp * vec4(vertexPosition, 1.0);
        }
        """;

    /// <summary>Wake texture, stamp pass: a soft disc per stamp, blended with MAX (no run-away sums).</summary>
    private static readonly string WakeStampFs = ShaderSource.Assemble("""
        in vec2 vUv;
        in float vStrength;
        out vec4 finalColor;
        void main() {
            float r = length(vUv);
            float k = 1.0 - smoothstep(0.35, 1.0, r);
            finalColor = vec4(vStrength * k, 0.0, 0.0, 1.0);
        }
        """);

    private static ShaderProgram? _waterV9, _ssr, _wakeDecay, _wakeStamp;

    public static ShaderProgram WaterV9 => _waterV9 ??= new ShaderProgram(WorldVs, WaterV9Fs);
    public static ShaderProgram WaterSsr => _ssr ??= new ShaderProgram(WaterPassVs, SsrFs);
    public static ShaderProgram WakeDecay => _wakeDecay ??= new ShaderProgram(WaterPassVs, WakeDecayFs);
    public static ShaderProgram WakeStamp => _wakeStamp ??= new ShaderProgram(WakeStampVs, WakeStampFs);
}
