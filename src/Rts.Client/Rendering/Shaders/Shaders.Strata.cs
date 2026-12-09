namespace Rts.Client.Rendering;

/// <summary>(V2) The terrain strata shader (Medium / High / Ultra; Low draws <see cref="Terrain"/>, the pre-V2 shader).</summary>
public static partial class Shaders
{
    /// <summary>
    /// Near the camera (distance &lt; strataNear): the 8 generated strata of <c>TerrainStrataGpu</c> (two
    /// sampler2DArrays, uv = world xz / 8) layered over the base by the 7 masks of the weight textures, with the
    /// height blend of <c>TerrainStrataRules.HeightAlpha</c>; a layer is fetched only where its mask is &gt; 0.01
    /// (textureGrad with the derivatives taken outside the branches); rock layers on slopes &gt; ~0.45 are also projected
    /// on the two vertical planes (triplanar: no stripes on cliffs, the layered rock's bands run horizontally); the
    /// strata's tangent normals perturb the ground normal; roughness gives a mild sun highlight. Far away: one fetch of
    /// the baked whole-map colour (<c>TerrainStrataRules.FarBake</c>), faded in over the last 40 % of strataNear.
    /// AO and the ground lit factor still come from the vertex colours (R, G); shadows, fog of war, lava shores, the
    /// outside-map darkening and the haze are the pre-V2 shader's.
    /// </summary>
    private static readonly string TerrainStrataFs = ShaderSource.Assemble("""
        #include common
        #include shadow
        #include fogofwar
        #include terrainshadow
        #include lights
        #include watersky
        in vec3 vWorld;
        in vec3 vNormal;
        in vec4 vColor;
        uniform float waterLevel;
        uniform vec2 mapSize;
        uniform vec3 bShoreGlow;
        uniform sampler2DArray strataA, strataB; // albedo + height, normal xy + roughness
        uniform sampler2D strataW1, strataW2, strataMacro, strataFar;
        uniform vec2 strataWScale;   // 1 / (vertices per side)
        uniform float strataNear;    // end of the near path (world units from the camera)
        uniform float strataTri;     // 1 = triplanar rock on cliffs
        const int ORDER[7] = int[7](1, 2, 3, 6, 7, 5, 4);
        const float HS = 1.0, DEPTH = 0.22; // TerrainStrataRules.HeightStrength / BlendDepth
        float hAlpha(float m, float hb, float ht) {
            return smoothstep(-DEPTH, DEPTH, (2.0 * m - 1.0) * (1.0 + HS) + (ht - hb) * HS);
        }
        out vec4 finalColor;
        void main() {
            vec3 n = normalize(vNormal);
            vec2 p = vWorld.xz;
            float h = vWorld.y - waterLevel;
            float dist = length(vWorld - camPos);
            vec3 far = texture(strataFar, p / mapSize).rgb;
            float nearW = 1.0 - smoothstep(strataNear * 0.6, strataNear, dist);
            vec3 c = far;
            vec4 mac = vec4(0.5);
            float rough = 1.0;
            vec3 nn = n;
            if (nearW > 0.0) {
                vec2 wuv = (p + 0.5) * strataWScale;
                vec4 w1 = textureLod(strataW1, wuv, 0.0);
                vec4 w2 = textureLod(strataW2, wuv, 0.0);
                mac = textureLod(strataMacro, p / mapSize, 0.0);
                float m[7] = float[7](w1.r, w1.g, w1.b, w1.a, w2.r, w2.g, w2.b);
                vec2 uv = p * 0.125;
                vec2 gx = dFdx(uv), gy = dFdy(uv);
                // Triplanar side planes for the rock layers on cliffs.
                float tri = strataTri * smoothstep(0.33, 0.5, w2.a);
                vec2 uvX = vWorld.zy * 0.125, uvZ = vWorld.xy * 0.125;
                vec2 gxX = dFdx(uvX), gyX = dFdy(uvX), gxZ = dFdx(uvZ), gyZ = dFdy(uvZ);
                vec2 sw = pow(abs(n.xz), vec2(4.0));
                sw /= max(sw.x + sw.y, 1e-4);
                vec4 a = textureGrad(strataA, vec3(uv, 0.0), gx, gy);
                vec4 b = textureGrad(strataB, vec3(uv, 0.0), gx, gy);
                vec3 col = a.rgb;
                float hb = a.a;
                vec3 tn = vec3(b.x * 2.0 - 1.0, 0.0, b.y * 2.0 - 1.0); // world-space offset of the ground normal
                float rg = b.z;
                for (int i = 0; i < 7; i++) {
                    if (m[i] < 0.01) continue;
                    float L = float(ORDER[i]);
                    vec4 la = textureGrad(strataA, vec3(uv, L), gx, gy);
                    vec4 lb = textureGrad(strataB, vec3(uv, L), gx, gy);
                    vec3 ln = vec3(lb.x * 2.0 - 1.0, 0.0, lb.y * 2.0 - 1.0);
                    if (i >= 5 && tri > 0.01) {
                        vec4 xa = textureGrad(strataA, vec3(uvX, L), gxX, gyX);
                        vec4 xb = textureGrad(strataB, vec3(uvX, L), gxX, gyX);
                        vec4 za = textureGrad(strataA, vec3(uvZ, L), gxZ, gyZ);
                        vec4 zb = textureGrad(strataB, vec3(uvZ, L), gxZ, gyZ);
                        vec4 sa = xa * sw.x + za * sw.y;
                        // side tangent normals: plane X (u = z, v = y), plane Z (u = x, v = y), as a world offset
                        vec3 sn = vec3(0.0, xb.y * 2.0 - 1.0, xb.x * 2.0 - 1.0) * sw.x + vec3(zb.x * 2.0 - 1.0, zb.y * 2.0 - 1.0, 0.0) * sw.y;
                        la = mix(la, sa, tri);
                        lb.z = mix(lb.z, xb.z * sw.x + zb.z * sw.y, tri);
                        ln = mix(ln, sn, tri);
                    }
                    float al = hAlpha(m[i], hb, la.a);
                    col = mix(col, la.rgb, al);
                    hb = mix(hb, la.a, al);
                    tn = mix(tn, ln, al);
                    rg = mix(rg, lb.z, al);
                }
                col *= (0.86 + 0.22 * mac.r + 0.10 * (mac.b - 0.5)) * (vec3(1.0) + vec3(0.05, 0.02, -0.05) * ((mac.g - 0.5) * 2.0));
                c = mix(far, col, nearW);
                nn = normalize(n + tn * nearW); // the strata's relief over the ground normal (UDN), faded with the near path
                rough = mix(1.0, rg, nearW);
            }
            c *= vColor.r;
            float ndl = max(dot(nn, sunDir), 0.0);
            float sh = min(shadowFactor(vWorld, n), terrainShadowGround(vColor.g)); // (9b-2) terrain self-shadows
            sh *= cloudShadow(vWorld); // (V9) cloud shadows (1 with the switch off)
            vec3 amb = mix(groundAmb, skyAmb, nn.y * 0.5 + 0.5);
            vec3 col = c * (amb * 1.05 + sunColor * ndl * mix(0.45, 1.0, sh));
            col += c * dynLights(vWorld, nn); // (V7) dynamic lights
            col += c * sunColor * (caustics(vWorld, -h) * 0.6 * sh); // (V9) caustics on the sea bed, depth-faded
            vec3 hv = normalize(sunDir + normalize(camPos - vWorld));
            float gloss = 1.0 - rough;
            col += sunColor * (gloss * gloss * 0.35 * sh) * pow(max(dot(nn, hv), 0.0), mix(8.0, 60.0, gloss));
            col += bShoreGlow * (1.0 - smoothstep(-0.3, 1.0, h + (mac.b - 0.5) * 0.8)) * (0.8 + 0.2 * sin(time * 0.9 + mac.r * 9.0)); // lava shores
            vec2 o = max(vec2(0.0), max(-p, p - mapSize));
            col *= 1.0 - clamp(max(o.x, o.y) * 0.1, 0.0, 0.6);
            col = applyFogOfWar(col, vWorld.xz);
            col = applyFog(col, vWorld);
            finalColor = vec4(col, 1.0);
        }
        """);

    private static ShaderProgram? _terrainStrata;
    public static ShaderProgram TerrainStrata => _terrainStrata ??= new ShaderProgram(WorldVs, TerrainStrataFs);
}
