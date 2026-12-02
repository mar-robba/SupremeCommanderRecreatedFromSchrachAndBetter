using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>Unit shaders (instanced lit, construction hologram, shadow depth).</summary>
public static unsafe partial class Shaders
{
    // ------------------------------------------------------------------ units (instanced)

    private const string UnitVs = """
        #version 330
        in vec3 vertexPosition;
        in vec3 vertexNormal;
        in vec4 vertexColor;
        in vec2 vertexTexCoord;   // (owner session) detail UV of skinned faces, world units (MeshBuilder.Skin.cs)
        in vec2 vertexTexCoord2;  // (layer + 1, 1 / tile); 0 = no detail
        in vec4 vertexTangent;    // distances to up to four edges of the face
        layout(location = 10) in mat4 instTransform;
        layout(location = 14) in vec4 instData;
        layout(location = 15) in vec4 instData2; // (V5) tread parts: (scroll, 1, run split height, 0); else (0, 0, 0, 1)
        uniform mat4 viewProj;
        out vec3 vWorld;
        out vec3 vNormal;
        out vec4 vColor;
        out vec4 vInst;
        out float vLocalY;
        out vec2 vUv;
        out vec2 vSkin;
        out vec4 vEdge;
        out vec3 vObj;   // (V3) model-space position and normal: automatic skins project triplanar in model space
        out vec3 vObjN;
        out vec3 vTread;
        void main() {
            vec4 wp = instTransform * vec4(vertexPosition, 1.0);
            vWorld = wp.xyz;
            vNormal = mat3(instTransform) * vertexNormal;
            vColor = vertexColor;
            vInst = instData;
            vLocalY = vertexPosition.y;
            vUv = vertexTexCoord;
            vSkin = vertexTexCoord2;
            vEdge = vertexTangent;
            vObj = vertexPosition;
            vObjN = vertexNormal;
            vTread = instData2.xyz;
            gl_Position = viewProj * wp;
        }
        """;

    private static readonly string UnitLitFs = ShaderSource.Assemble("""
        #include common
        #include shadow
        #include fogofwar
        #include terrainshadow
        #include skylight
        #include lights
        in vec3 vWorld;
        in vec3 vNormal;
        in vec4 vColor;
        in vec4 vInst;
        in float vLocalY;
        in vec2 vUv;
        in vec2 vSkin;
        in vec4 vEdge;
        in vec3 vObj;
        in vec3 vObjN;
        in vec3 vTread;
        vec3 gObj; // vObj, its z scrolled on a tread part (V5): the upper run moves forward, the lower run back
        bool gTreadFace; // (V5) a track face (tag 220): its side projection turns so the links run along the track (z)
        uniform float fade;
        // (owner session 2026-11-17) unit detail atlas (DetailTextures.cs): RGBA = albedo detail, height, cavity, mask.
        uniform sampler2DArray detailTex;
        uniform float detailOn;
        uniform float layerMode[32]; // alpha of each layer: 0 none, 1 wear, 2 emissive, 3 decal (cut out)
        uniform float layerBump[32]; // bump depth of each layer (world units for the full height range)
        uniform float layerRivet[32]; // 1 = rivet rows along the face edges
        uniform float wearLayer;     // a paint_wear layer for the edge-wear noise (-1 = none)
        uniform float grimeLayer;    // a grime_streaks layer for the streaks on walls (-1 = none)
        // (V3) unit materials (UnitRenderer.Materials.cs): automatic skins (texcoord2.x < 0), surface classes.
        uniform float materialsOn;
        uniform float matStyle;      // MaterialStyle of the model (per draw)
        uniform float autoScale;     // bevel width / rivet pitch scale of the model's automatic skins
        uniform float matRough[12];  // per surface class (style * 6 + kind): GGX roughness
        uniform float matMetal[12];  //   and metalness
        out vec4 finalColor;
        float gBare = 0.0;           // (V3) share of worn paint / bare steel (applyDetail): more metal, smoother

        // (V3) Automatic skin: object-space triplanar projection of a layer (weights |n|^4, axes under 2 % skipped;
        // explicit gradients, so a skipped axis costs no fetch and the derivatives stay defined). wuv = the dominant
        // axis' planar coordinates in world units (x along the face, y down), for the wear and grime lookups.
        vec4 triplanar(float layer, float invTile, out vec2 wuv) {
            vec3 an = abs(normalize(vObjN));
            vec3 w = an * an; w *= w; w /= dot(w, vec3(1.0));
            vec2 px = gTreadFace ? vec2(-gObj.y, gObj.z) : vec2(gObj.z, -gObj.y), py = gObj.xz, pz = vec2(gObj.x, -gObj.y);
            vec2 gxX = dFdx(px) * invTile, gyX = dFdy(px) * invTile;
            vec2 gxY = dFdx(py) * invTile, gyY = dFdy(py) * invTile;
            vec2 gxZ = dFdx(pz) * invTile, gyZ = dFdy(pz) * invTile;
            vec4 acc = vec4(0.0);
            float ws = 0.0;
            if (w.x > 0.02) { acc += w.x * textureGrad(detailTex, vec3(px * invTile, layer), gxX, gyX); ws += w.x; }
            if (w.y > 0.02) { acc += w.y * textureGrad(detailTex, vec3(py * invTile, layer), gxY, gyY); ws += w.y; }
            if (w.z > 0.02) { acc += w.z * textureGrad(detailTex, vec3(pz * invTile, layer), gxZ, gyZ); ws += w.z; }
            wuv = an.y >= max(an.x, an.z) ? py : an.x >= an.z ? px : pz;
            return acc / max(ws, 1e-4);
        }

        // Detail of a skinned face: albedo detail and cavity, bump from the height channel and fake bevels from the
        // distance to the face's edges (both through the surface gradient: Mikkelsen 2010, screen derivatives),
        // rivet rows along the plate edges, chipped paint and worn edges, grime streaks on walls and dirt toward the
        // ground. Changes n, albedo, glow and the specular weight.
        // d = the layer's sample, wuv = planar world coordinates of the face (wear and grime lookups), s = scale of
        // the bevel width and rivet rows (1 for hand skins), autoSkin = 1 for automatic skins.
        void applyDetail(inout vec3 n, inout vec3 albedo, inout float glow, inout float specK, float team,
                         vec4 d, float layer, bool paint, vec2 wuv, float s, float autoSkin) {
            int li = int(layer + 0.5);
            float mode = paint ? 0.0 : layerMode[li];
            if (paint) albedo *= mix(0.1, 1.0, smoothstep(0.35, 0.65, d.a));
            if (mode > 2.5 && d.a < 0.5) discard;
            vec3 nf = n;
            vec3 dp1 = dFdx(vWorld), dp2 = dFdy(vWorld);
            vec3 r1 = cross(dp2, nf), r2 = cross(nf, dp1);
            float det = dot(dp1, r1);
            float sgn = det < 0.0 ? -1.0 : 1.0;
            float adet = max(abs(det), 1e-12);
            // Height in world units: the layer's bump depth for the full range.
            float hgt = d.g * layerBump[li];
            // Rivet rows: a dome every 0.17 units, 0.1 inside the nearest edge of a quad face (the neighbouring
            // edge's distance is the coordinate along it).
            float ed = min(min(vEdge.x, vEdge.y), min(vEdge.z, vEdge.w));
            float rivet = 0.0;
            if (layerRivet[li] > 0.5 && vEdge.w < 999.0) {
                int k = vEdge.x == ed ? 0 : vEdge.y == ed ? 1 : vEdge.z == ed ? 2 : 3;
                float along = vEdge[(k + 3) % 4];
                float rp = 0.17 * s;
                vec2 q = vec2((fract(along / rp) - 0.5) * rp, ed - 0.1 * s);
                float rr = length(q) / (0.026 * s);
                rivet = (rr < 1.0 ? sqrt(1.0 - rr * rr) : 0.0) * smoothstep(0.6, 1.6, 0.052 * s / max(fwidth(ed), 1e-6));
                hgt += rivet * 0.012 * s;
            }
            vec3 sg = sgn * (dFdx(hgt) * r1 + dFdy(hgt) * r2);
            n = normalize(adet * nf - sg);
            // Paint wear on team colour (and the wear layers' own mask): bare steel shows.
            float wearN = wearLayer >= 0.0 ? texture(detailTex, vec3(wuv * 0.45, wearLayer)).a : 0.5;
            vec3 bare = vec3(0.42, 0.41, 0.39) * (0.8 + 0.4 * d.r);
            if (mode > 0.5 && mode < 1.5) {
                float wa = clamp(d.a * (team > 0.5 ? 1.0 : 0.5), 0.0, 1.0);
                albedo = mix(albedo, bare, wa);
                gBare = max(gBare, wa);
            }
            // Fake bevel: the last bw world units before an edge turn toward the edge (and catch the light).
            float bw = 0.045 * s;
            float px = fwidth(ed);
            if (ed < bw) {
                vec3 g = sgn * (dFdx(ed) * r1 + dFdy(ed) * r2) / adet;
                float gl = length(g);
                if (gl > 1e-4) {
                    // Full strength while the bevel covers 1.5 px or more, gone below half a pixel (no shimmer far away).
                    float t = (1.0 - ed / bw) * smoothstep(0.5, 1.5, bw / max(px, 1e-6));
                    n = normalize(n - (g / gl) * t * 1.1);
                    albedo = mix(albedo, bare * 1.35, t * smoothstep(0.3, 0.7, wearN) * 0.6);
                    gBare = max(gBare, t * smoothstep(0.3, 0.7, wearN) * 0.6);
                    specK += t * 0.25;
                }
            }
            // (V3) automatic skins: a crease just inside the bevel (edge darkening: the plates read as separate parts).
            if (autoSkin > 0.5) albedo *= 1.0 - 0.22 * smoothstep(0.55 * bw, bw, ed) * (1.0 - smoothstep(bw, 1.6 * bw, ed))
                                           * smoothstep(0.5, 1.5, bw / max(px, 1e-6));
            // Albedo detail (the layers keep R near 0.5: stretch it), cavity, a darker ring round each rivet.
            albedo *= clamp(1.0 + (d.r - 0.5) * 2.0, 0.62, 1.4);
            albedo *= mix(1.0, d.b, 0.42);
            albedo *= 1.0 + rivet * 0.35;
            specK *= mix(0.45, 1.0, d.b);
            // Grime: dark streaks down the walls, dirt toward the ground.
            if (abs(nf.y) < 0.75 && grimeLayer >= 0.0) {
                float gs = texture(detailTex, vec3(vec2(wuv.x * 0.3, -vLocalY * 0.3), grimeLayer)).r;
                albedo *= clamp(1.0 - (gs - 0.5) * 2.2, 0.55, 1.15);
            }
            albedo *= mix(0.55, 1.0, smoothstep(0.05, 1.2, vLocalY));
            // Emissive layer on a glow face: only its mask glows (automatic skins keep the face lit: a sensor stays a sensor).
            if (mode > 1.5 && mode < 2.5 && glow > 0.5) glow = autoSkin > 0.5 ? mix(0.6, 1.0, d.a) : d.a;
        }

        void main() {
            if (fade < 0.999 && bayer4(gl_FragCoord.xy) >= fade) discard;
            gObj = vObj;
            gTreadFace = abs(vColor.a * 255.0 - 220.0) < 4.0;
            if (vTread.y > 0.0) gObj.z -= vObj.y > vTread.z ? vTread.x : -vTread.x;
            // (9b) dying units (DeathAnim.PackShaderW): w = fade-out level (integer, /16) + char (fraction); 0 = alive.
            // (V7) w < 0 = the damage state (DamageRules.ShaderW): -damage, 0 at half health, 1 dead.
            float wPos = max(vInst.w, 0.0), dmgW = max(-vInst.w, 0.0);
            float fadeQ = floor(wPos);
            if (fadeQ > 0.5 && bayer4(gl_FragCoord.xy + vec2(2.0, 1.0)) >= 1.0 - fadeQ / 16.0) discard;
            float charF = wPos - fadeQ;
            vec3 n = normalize(vNormal);
            float m = vColor.a;
            vec3 albedo = vColor.rgb;
            float glow = 0.0;
            if (m < 0.25) albedo = vInst.rgb * (vColor.r * 1.08);
            else if (m < 0.75) glow = 1.0;
            float specK = 0.28, specBase = 0.28;
            // (V3) far path: past ~110 u (dithered 100-120) automatic skins take one fetch (dominant axis), no bevels.
            bool far = length(camPos - vWorld) > 100.0 + 20.0 * bayer4(gl_FragCoord.xy + vec2(1.0, 3.0));
            // texcoord2.x = ±(layer + 1 + baked data in the fraction): > 0.9 hand skin, < -0.9 automatic skin.
            if (detailOn > 0.5 && vSkin.x > 0.9) {
                // Hand skin (MeshBuilder.Skin.cs): planar UV in world units.
                float layer = floor(vSkin.x + 0.1) - 1.0;
                vec2 uv = vUv * abs(vSkin.y);
                uv.y = -uv.y; // atlas rows run top-down
                vec4 d = texture(detailTex, vec3(uv, layer));
                specK = 0.16; specBase = 0.16;
                // Skin.Paint (texcoord2.y < 0): alpha paints the face's colour over near black.
                applyDetail(n, albedo, glow, specK, m < 0.25 ? 1.0 : 0.0, d, layer, vSkin.y < 0.0, vUv, 1.0, 0.0);
            } else if (detailOn > 0.5 && materialsOn > 0.5 && vSkin.x < -0.9) {
                // (V3) automatic skin: object-space triplanar.
                float layer = floor(0.1 - vSkin.x) - 1.0;
                specK = 0.16; specBase = 0.16;
                if (far) {
                    vec3 an = abs(vObjN);
                    vec2 p = an.y >= max(an.x, an.z) ? gObj.xz : an.x >= an.z ? (gTreadFace ? vec2(-gObj.y, gObj.z) : vec2(gObj.z, -gObj.y)) : vec2(gObj.x, -gObj.y);
                    vec4 d = texture(detailTex, vec3(p * vSkin.y, layer));
                    albedo *= clamp(1.0 + (d.r - 0.5) * 2.0, 0.62, 1.4) * mix(1.0, d.b, 0.42);
                    specK *= mix(0.45, 1.0, d.b);
                } else {
                    vec2 wuv;
                    vec4 d = triplanar(layer, vSkin.y, wuv);
                    applyDetail(n, albedo, glow, specK, m < 0.25 ? 1.0 : 0.0, d, layer, false, wuv, autoScale, 1.0);
                }
            }
            // (V5) near tread faces: link grooves (pitch ~ 0.9 x half the track height) that scroll with gObj.z.
            if (vTread.y > 0.0 && gTreadFace) {
                float lk = fract(gObj.z / max(vTread.z * 0.9, 0.01));
                albedo *= mix(0.45, 1.3, smoothstep(0.08, 0.22, lk) * (1.0 - smoothstep(0.7, 0.86, lk)));
            }
            albedo = mix(albedo, vec3(0.075, 0.068, 0.06), charF * 0.8);
            glow *= 1.0 - charF;
            if (dmgW > 0.0) {
                // (V7) scorched panels: object-space noise patches that spread as the damage grows; soot streaks above.
                float pn = vnoise(gObj.xz * 1.4 + vec2(gObj.y * 0.8, 3.1)) * 0.6 + vnoise(gObj.zy * 3.3 + vec2(7.0, 1.0)) * 0.4;
                float burnt = smoothstep(1.02 - dmgW * 0.62, 1.12 - dmgW * 0.62, pn + 0.12 * vnoise(gObj.xz * 9.0));
                albedo = mix(albedo, vec3(0.055, 0.05, 0.045), burnt * 0.88);
                glow *= 1.0 - burnt;
                specK *= 1.0 - 0.7 * burnt;
            }
            vec3 V = normalize(camPos - vWorld);
            float ndl = max(dot(n, sunDir), 0.0);
            float sh = min(shadowFactor(vWorld, n), terrainShadowAt(vWorld)); // (9b-2) terrain self-shadows
            float rim = pow(1.0 - max(dot(n, V), 0.0), 4.0) * 0.4;
            vec3 c;
            if (materialsOn > 0.5) {
                // (V3) PBR-lite: roughness / metalness of the surface class, baked AO (texcoord2.x fraction,
                // UnitAo.Pack), the biome's sky light (SH9 diffuse, prefiltered cube specular; SH only on the far path).
                float ax = abs(vSkin.x), fr = ax - floor(ax + 0.1);
                float occl = fr < 0.2 ? 0.0 : clamp((fr - 0.25) * 2.6, 0.0, 0.85);
                int cls = int(matStyle + 0.5) * 6 + materialKind(vColor);
                float rough = mix(matRough[cls], 0.32, gBare), metal = mix(matMetal[cls], 0.85, gBare);
                float specW = clamp(specK / specBase, 0.0, 2.0) * (1.0 - occl);
                vec3 F0 = mix(vec3(0.04), albedo, metal);
                vec3 diffC = albedo * (1.0 - metal * 0.75);
                float ndv = max(dot(n, V), 1e-3);
                vec3 Fe = F0 + (max(vec3(1.0 - rough), F0) - F0) * pow(1.0 - ndv, 5.0);
                vec3 R = reflect(-V, n);
                vec3 env = far ? skyIrradiance(R) : skySpecular(R, rough);
                c = diffC * (skyIrradiance(n) * 0.95 * (1.0 - occl) + sunColor * ndl * mix(0.3, 0.95, sh) * (1.0 - 0.35 * occl))
                  + ggxSun(n, V, sunDir, F0, rough) * sunColor * sh * specW + env * Fe * specW + rim * skyAmb * 0.25;
                c += diffC * dynLights(vWorld, n); // (V7) dynamic lights
            } else {
                vec3 H = normalize(sunDir + V);
                float spec = pow(max(dot(n, H), 0.0), 48.0) * specK * ndl * sh;
                vec3 amb = mix(groundAmb, skyAmb, n.y * 0.5 + 0.5);
                c = albedo * (amb * 0.95 + sunColor * ndl * mix(0.3, 0.95, sh)) + sunColor * spec + rim * skyAmb * 0.5;
                c += albedo * dynLights(vWorld, n); // (V7) dynamic lights
            }
            c = mix(c, vColor.rgb * (1.6 * emis()), glow);
            c = applyFogOfWar(c, vWorld.xz);
            c = applyFog(c, vWorld);
            finalColor = vec4(c, 1.0);
        }
        """);

    private static readonly string UnitHoloFs = ShaderSource.Assemble("""
        #include common
        in vec3 vWorld;
        in vec3 vNormal;
        in vec4 vColor;
        in vec4 vInst;
        in float vLocalY;
        uniform float fade;
        out vec4 finalColor;
        void main() {
            float cut = vInst.w;
            vec3 n = normalize(vNormal);
            vec3 V = normalize(camPos - vWorld);
            float fres = pow(1.0 - abs(dot(n, V)), 2.0);
            vec3 holo = vec3(0.35, 0.78, 1.0);
            float lines = smoothstep(0.55, 1.0, sin(vWorld.y * 26.0 - time * 5.0) * 0.5 + 0.5);
            float above = vLocalY - cut;
            if (above > 0.0) {
                float a = 0.05 + 0.32 * fres + 0.07 * lines;
                finalColor = vec4(holo, a * fade);
                return;
            }
            float band = 1.0 - smoothstep(0.0, 0.1, -above);
            vec3 albedo = vColor.a < 0.25 ? vInst.rgb * vColor.r : vColor.rgb;
            float ndl = max(dot(n, sunDir), 0.0);
            vec3 lit = albedo * (0.5 + 0.6 * ndl);
            vec3 c = mix(lit, holo, 0.5) + holo * (fres * 0.6 + lines * 0.12) + vec3(0.85, 0.97, 1.0) * band * 1.3;
            finalColor = vec4(c, (0.62 + 0.25 * fres + band * 0.35) * fade);
        }
        """);

    private const string UnitDepthFs = """
        #version 330
        out vec4 finalColor;
        void main() { finalColor = vec4(1.0); }
        """;

    private static ShaderProgram? _unitLit, _unitHolo, _unitDepth;

    public static ShaderProgram UnitLit => _unitLit ??= new ShaderProgram(UnitVs, UnitLitFs);
    public static ShaderProgram UnitHolo => _unitHolo ??= new ShaderProgram(UnitVs, UnitHoloFs);
    public static ShaderProgram UnitDepth => _unitDepth ??= new ShaderProgram(UnitVs, UnitDepthFs);
}
