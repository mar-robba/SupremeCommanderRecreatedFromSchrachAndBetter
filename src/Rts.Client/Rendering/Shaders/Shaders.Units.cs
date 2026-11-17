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
        uniform mat4 viewProj;
        out vec3 vWorld;
        out vec3 vNormal;
        out vec4 vColor;
        out vec4 vInst;
        out float vLocalY;
        out vec2 vUv;
        out vec2 vSkin;
        out vec4 vEdge;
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
            gl_Position = viewProj * wp;
        }
        """;

    private static readonly string UnitLitFs = ShaderSource.Assemble("""
        #include common
        #include shadow
        #include fogofwar
        #include terrainshadow
        in vec3 vWorld;
        in vec3 vNormal;
        in vec4 vColor;
        in vec4 vInst;
        in float vLocalY;
        in vec2 vUv;
        in vec2 vSkin;
        in vec4 vEdge;
        uniform float fade;
        // (owner session 2026-11-17) unit detail atlas (DetailTextures.cs): RGBA = albedo detail, height, cavity, mask.
        uniform sampler2DArray detailTex;
        uniform float detailOn;
        uniform float layerMode[16]; // alpha of each layer: 0 none, 1 wear, 2 emissive, 3 decal (cut out)
        uniform float layerBump[16]; // bump depth of each layer (world units for the full height range)
        uniform float layerRivet[16]; // 1 = rivet rows along the face edges
        uniform float wearLayer;     // a paint_wear layer for the edge-wear noise (-1 = none)
        uniform float grimeLayer;    // a grime_streaks layer for the streaks on walls (-1 = none)
        out vec4 finalColor;

        // Detail of a skinned face: albedo detail and cavity, bump from the height channel and fake bevels from the
        // distance to the face's edges (both through the surface gradient: Mikkelsen 2010, screen derivatives),
        // rivet rows along the plate edges, chipped paint and worn edges, grime streaks on walls and dirt toward the
        // ground. Changes n, albedo, glow and the specular weight.
        void applyDetail(inout vec3 n, inout vec3 albedo, inout float glow, inout float specK, float team) {
            float layer = vSkin.x - 1.0;
            bool paint = vSkin.y < 0.0; // Skin.Paint: alpha paints the face's colour over near black
            vec2 uv = vUv * abs(vSkin.y);
            uv.y = -uv.y; // atlas rows run top-down
            vec4 d = texture(detailTex, vec3(uv, layer));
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
                vec2 q = vec2((fract(along / 0.17) - 0.5) * 0.17, ed - 0.1);
                float rr = length(q) / 0.026;
                rivet = (rr < 1.0 ? sqrt(1.0 - rr * rr) : 0.0) * smoothstep(0.6, 1.6, 0.052 / max(fwidth(ed), 1e-6));
                hgt += rivet * 0.012;
            }
            vec3 sg = sgn * (dFdx(hgt) * r1 + dFdy(hgt) * r2);
            n = normalize(adet * nf - sg);
            // Paint wear on team colour (and the wear layers' own mask): bare steel shows.
            float wearN = wearLayer >= 0.0 ? texture(detailTex, vec3(vUv * 0.45, wearLayer)).a : 0.5;
            vec3 bare = vec3(0.42, 0.41, 0.39) * (0.8 + 0.4 * d.r);
            if (mode > 0.5 && mode < 1.5) albedo = mix(albedo, bare, clamp(d.a * (team > 0.5 ? 1.0 : 0.5), 0.0, 1.0));
            // Fake bevel: the last bw world units before an edge turn toward the edge (and catch the light).
            float bw = 0.045;
            float px = fwidth(ed);
            if (ed < bw) {
                vec3 g = sgn * (dFdx(ed) * r1 + dFdy(ed) * r2) / adet;
                float gl = length(g);
                if (gl > 1e-4) {
                    // Full strength while the bevel covers 1.5 px or more, gone below half a pixel (no shimmer far away).
                    float t = (1.0 - ed / bw) * smoothstep(0.5, 1.5, bw / max(px, 1e-6));
                    n = normalize(n - (g / gl) * t * 1.1);
                    albedo = mix(albedo, bare * 1.35, t * smoothstep(0.3, 0.7, wearN) * 0.6);
                    specK += t * 0.25;
                }
            }
            // Albedo detail (the layers keep R near 0.5: stretch it), cavity, a darker ring round each rivet.
            albedo *= clamp(1.0 + (d.r - 0.5) * 2.0, 0.62, 1.4);
            albedo *= mix(1.0, d.b, 0.42);
            albedo *= 1.0 + rivet * 0.35;
            specK *= mix(0.45, 1.0, d.b);
            // Grime: dark streaks down the walls, dirt toward the ground.
            if (abs(nf.y) < 0.75 && grimeLayer >= 0.0) {
                float gs = texture(detailTex, vec3(vec2(vUv.x * 0.3, -vLocalY * 0.3), grimeLayer)).r;
                albedo *= clamp(1.0 - (gs - 0.5) * 2.2, 0.55, 1.15);
            }
            albedo *= mix(0.55, 1.0, smoothstep(0.05, 1.2, vLocalY));
            if (mode > 1.5 && mode < 2.5 && glow > 0.5) glow = d.a; // emissive layer on a glow face: only its mask glows
        }

        void main() {
            if (fade < 0.999 && bayer4(gl_FragCoord.xy) >= fade) discard;
            // (9b) dying units (DeathAnim.PackShaderW): w = fade-out level (integer, /16) + char (fraction); 0 = alive.
            float fadeQ = floor(vInst.w);
            if (fadeQ > 0.5 && bayer4(gl_FragCoord.xy + vec2(2.0, 1.0)) >= 1.0 - fadeQ / 16.0) discard;
            float charF = vInst.w - fadeQ;
            vec3 n = normalize(vNormal);
            float m = vColor.a;
            vec3 albedo = vColor.rgb;
            float glow = 0.0;
            if (m < 0.25) albedo = vInst.rgb * (vColor.r * 1.08);
            else if (m < 0.75) glow = 1.0;
            float specK = 0.28;
            if (detailOn > 0.5 && vSkin.x > 0.5) { specK = 0.16; applyDetail(n, albedo, glow, specK, m < 0.25 ? 1.0 : 0.0); }
            albedo = mix(albedo, vec3(0.075, 0.068, 0.06), charF * 0.8);
            glow *= 1.0 - charF;
            vec3 V = normalize(camPos - vWorld);
            float ndl = max(dot(n, sunDir), 0.0);
            float sh = min(shadowFactor(vWorld, n), terrainShadowAt(vWorld)); // (9b-2) terrain self-shadows
            vec3 H = normalize(sunDir + V);
            float spec = pow(max(dot(n, H), 0.0), 48.0) * specK * ndl * sh;
            vec3 amb = mix(groundAmb, skyAmb, n.y * 0.5 + 0.5);
            float rim = pow(1.0 - max(dot(n, V), 0.0), 4.0) * 0.4;
            vec3 c = albedo * (amb * 0.95 + sunColor * ndl * mix(0.3, 0.95, sh)) + sunColor * spec + rim * skyAmb * 0.5;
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
