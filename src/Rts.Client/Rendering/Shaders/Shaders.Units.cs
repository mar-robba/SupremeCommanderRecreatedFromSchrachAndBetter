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
        layout(location = 10) in mat4 instTransform;
        layout(location = 14) in vec4 instData;
        uniform mat4 viewProj;
        out vec3 vWorld;
        out vec3 vNormal;
        out vec4 vColor;
        out vec4 vInst;
        out float vLocalY;
        void main() {
            vec4 wp = instTransform * vec4(vertexPosition, 1.0);
            vWorld = wp.xyz;
            vNormal = mat3(instTransform) * vertexNormal;
            vColor = vertexColor;
            vInst = instData;
            vLocalY = vertexPosition.y;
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
        uniform float fade;
        out vec4 finalColor;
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
            albedo = mix(albedo, vec3(0.075, 0.068, 0.06), charF * 0.8);
            glow *= 1.0 - charF;
            vec3 V = normalize(camPos - vWorld);
            float ndl = max(dot(n, sunDir), 0.0);
            float sh = min(shadowFactor(vWorld, n), terrainShadowAt(vWorld)); // (9b-2) terrain self-shadows
            vec3 H = normalize(sunDir + V);
            float spec = pow(max(dot(n, H), 0.0), 48.0) * 0.28 * ndl * sh;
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
