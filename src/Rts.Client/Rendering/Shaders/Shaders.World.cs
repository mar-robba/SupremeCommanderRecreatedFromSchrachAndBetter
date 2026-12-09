using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>Terrain, water and sky shaders.</summary>
public static unsafe partial class Shaders
{
    // ------------------------------------------------------------------ terrain / water / sky

    private const string WorldVs = """
        #version 330
        in vec3 vertexPosition;
        in vec3 vertexNormal;
        in vec4 vertexColor;
        uniform mat4 mvp;
        uniform mat4 matModel;
        out vec3 vWorld;
        out vec3 vNormal;
        out vec4 vColor;
        void main() {
            vWorld = (matModel * vec4(vertexPosition, 1.0)).xyz;
            vNormal = vertexNormal;
            vColor = vertexColor;
            gl_Position = mvp * vec4(vertexPosition, 1.0);
        }
        """;

    private static readonly string TerrainFs = ShaderSource.Assemble("""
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
        uniform vec3 bGrass1, bGrass2, bDry, bDirt, bRock1, bRock2, bSand, bWet, bShoreGlow; // (8b-3) biome palette
        out vec4 finalColor;
        void main() {
            vec3 n = normalize(vNormal);
            vec2 p = vWorld.xz;
            float h = vWorld.y - waterLevel;
            float slope = 1.0 - n.y;
            float n1 = fbm(p * 0.03);
            float n2 = fbm(p * 0.19 + 31.0);
            float n3 = vnoise(p * 1.6);
            float n4 = vnoise(p * 6.0);
            vec3 grass1 = bGrass1;
            vec3 grass2 = bGrass2;
            vec3 dry = bDry;
            vec3 dirt = bDirt;
            vec3 rock1 = bRock1;
            vec3 rock2 = bRock2;
            vec3 sand = bSand;
            vec3 wet = bWet;
            vec3 c = mix(grass1, grass2, smoothstep(0.32, 0.68, n1));
            c = mix(c, dry, smoothstep(9.0, 20.0, h + (n2 - 0.5) * 10.0) * 0.75);
            c = mix(c, dirt, smoothstep(0.6, 0.72, n2) * 0.55);
            float beach = 1.0 - smoothstep(0.35, 1.1, h + (n2 - 0.5) * 0.9);
            c = mix(c, sand, beach);
            c = mix(c, wet, 1.0 - smoothstep(-0.3, 0.3, h));
            float rockT = smoothstep(0.14, 0.27, slope + (n2 - 0.5) * 0.12);
            vec3 rock = mix(rock2, rock1, smoothstep(0.3, 0.7, n3));
            rock *= 0.85 + 0.3 * smoothstep(0.2, 0.8, vnoise(vec2(p.x + p.y, vWorld.y * 3.0) * 0.8));
            c = mix(c, rock, rockT);
            float n5 = vnoise(p * 17.0) * 0.6 + vnoise(p * 41.0) * 0.4;
            float detail = 1.0 - smoothstep(25.0, 70.0, length(vWorld - camPos));
            c *= 0.86 + 0.18 * n3 + 0.08 * n4 + (n5 - 0.5) * 0.16 * detail;
            c *= vColor.r;
            float ndl = max(dot(n, sunDir), 0.0);
            float sh = min(shadowFactor(vWorld, n), terrainShadowGround(vColor.g)); // (9b-2) terrain self-shadows
            sh *= cloudShadow(vWorld); // (V9) cloud shadows (1 with the switch off)
            vec3 amb = mix(groundAmb, skyAmb, n.y * 0.5 + 0.5);
            vec3 col = c * (amb * 1.05 + sunColor * ndl * mix(0.45, 1.0, sh));
            col += c * dynLights(vWorld, n); // (V7) dynamic lights
            col += c * sunColor * (caustics(vWorld, -h) * 0.6 * sh); // (V9) caustics on the sea bed, depth-faded
            col += bShoreGlow * (1.0 - smoothstep(-0.3, 1.0, h + (n2 - 0.5) * 0.8)) * (0.8 + 0.2 * sin(time * 0.9 + n1 * 9.0)); // (8b-3) lava shores
            // Outside the playable area: darken.
            vec2 o = max(vec2(0.0), max(-p, p - mapSize));
            col *= 1.0 - clamp(max(o.x, o.y) * 0.1, 0.0, 0.6);
            col = applyFogOfWar(col, vWorld.xz);
            col = applyFog(col, vWorld);
            finalColor = vec4(col, 1.0);
        }
        """);

    private static readonly string WaterFs = ShaderSource.Assemble("""
        #include common
        #include fogofwar
        #include lights
        in vec3 vWorld;
        in vec3 vNormal;
        in vec4 vColor;
        uniform sampler2D texture0;
        uniform vec2 mapSize;
        uniform float waterLevel;
        uniform vec3 skyTop;
        uniform vec3 shallowCol, deepCol, foamCol; // (8b-3) biome water tint
        uniform float waterGlow;                   // (8b-3) 0 = water, 1 = lava (emissive, flowing crust, little reflection)
        out vec4 finalColor;
        float wave(vec2 p) {
            return vnoise(p * 0.45 + vec2(time * 0.21, time * 0.13)) * 0.6
                 + vnoise(p * 1.1 - vec2(time * 0.17, -time * 0.23)) * 0.3
                 + vnoise(p * 2.7 + vec2(-time * 0.4, time * 0.31)) * 0.1;
        }
        void main() {
            vec2 p = vWorld.xz;
            vec2 uv = (p + 0.5) / (mapSize + 1.0);
            float ground = texture(texture0, uv).r;
            float depth = waterLevel - ground;
            if (depth < -0.02) discard;
            float e = 0.12;
            float h0 = wave(p), hx = wave(p + vec2(e, 0.0)), hz = wave(p + vec2(0.0, e));
            vec3 n = normalize(vec3((h0 - hx) / e * 0.28, 1.0, (h0 - hz) / e * 0.28));
            vec3 V = normalize(camPos - vWorld);
            float fres = 0.03 + 0.97 * pow(1.0 - max(dot(n, V), 0.0), 5.0);
            vec3 shallow = shallowCol;
            vec3 deep = deepCol;
            float dk = 1.0 - exp(-max(depth, 0.0) * 0.32);
            vec3 col = mix(shallow, deep, dk);
            col *= 0.65 + 0.4 * max(dot(n, sunDir), 0.0);
            if (waterGlow > 0.0) { // (8b-3) lava: molten glow under slowly drifting dark crust plates
                vec2 fp = p * 0.07 + vec2(time * 0.011, time * 0.007);
                float cr = fbm(fp + vec2(fbm(p * 0.031 - time * 0.004), fbm(p * 0.029 + 7.3)) * 1.6);
                float crust = smoothstep(0.47, 0.6, cr) * (0.55 + 0.45 * dk);
                vec3 molten = mix(shallow, deep, smoothstep(0.25, 0.55, cr)) * (0.92 + 0.12 * sin(time * 0.8 + cr * 14.0));
                vec3 rockCol = vec3(0.07, 0.045, 0.035) * (0.6 + 0.5 * max(dot(n, sunDir), 0.0)) + deep * 0.35 * (1.0 - smoothstep(0.6, 0.75, cr));
                col = mix(col, mix(molten * 1.25, rockCol, crust), waterGlow);
            }
            vec3 R = reflect(-V, n);
            vec3 sky = mix(fogColor, skyTop, clamp(R.y, 0.0, 1.0));
            col = mix(col, sky, fres * 0.55 * (1.0 - 0.85 * waterGlow));
            float spec = pow(max(dot(R, sunDir), 0.0), 160.0) * 1.6;
            col += sunColor * spec * (1.0 - 0.8 * waterGlow);
            col += dynLights(vWorld, n) * (0.22 + 0.5 * fres); // (V7) dynamic lights on the surface
            float fn = vnoise(p * 2.2 + vec2(time * 0.35, -time * 0.25));
            float edge = 1.0 - smoothstep(0.0, 0.45, depth);
            float lines = smoothstep(0.82, 1.0, sin(depth * 8.0 - time * 2.0) * 0.5 + 0.5) * (1.0 - smoothstep(0.0, 1.4, depth));
            float foam = clamp(edge * (0.45 + 0.7 * fn) + lines * 0.3 * smoothstep(0.3, 0.8, fn), 0.0, 1.0);
            col = mix(col, foamCol, foam * 0.85);
            float alpha = clamp(mix(0.32, 0.93, dk) + fres * 0.25 + foam * 0.6, 0.0, 1.0);
            alpha = mix(alpha, clamp(0.86 + dk + foam, 0.0, 1.0), waterGlow); // (8b-3) lava is (nearly) opaque
            col = applyFogOfWar(col, vWorld.xz);
            col = applyFog(col, vWorld);
            finalColor = vec4(col, alpha);
        }
        """);

    private const string SkyVs = """
        #version 330
        in vec3 vertexPosition;
        out vec2 vNdc;
        void main() {
            vNdc = vertexPosition.xy;
            gl_Position = vec4(vertexPosition.xy, 0.99999, 1.0);
        }
        """;

    private const string SkyFs = """
        #version 330
        in vec2 vNdc;
        uniform mat4 invViewProj;
        uniform vec3 camPos;
        uniform vec3 fogColor;
        uniform vec3 skyTop;
        uniform vec3 abyss;
        out vec4 finalColor;
        void main() {
            vec4 p = invViewProj * vec4(vNdc, 1.0, 1.0);
            vec3 dir = normalize(p.xyz / p.w - camPos);
            float y = dir.y;
            vec3 c = y > 0.0 ? mix(fogColor, skyTop, pow(clamp(y, 0.0, 1.0), 0.55))
                             : mix(fogColor, abyss, pow(clamp(-y * 1.6, 0.0, 1.0), 0.6));
            finalColor = vec4(c, 1.0);
        }
        """;

    private static ShaderProgram? _terrain, _water, _sky;

    public static ShaderProgram Terrain => _terrain ??= new ShaderProgram(WorldVs, TerrainFs);
    public static ShaderProgram Water => _water ??= new ShaderProgram(WorldVs, WaterFs);
    public static ShaderProgram Sky => _sky ??= new ShaderProgram(SkyVs, SkyFs);
}
