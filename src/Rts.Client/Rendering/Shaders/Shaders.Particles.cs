using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>Particle (quad batch and instanced) and strategic icon shaders.</summary>
public static unsafe partial class Shaders
{
    // ------------------------------------------------------------------ particles / icons (quad batches)

    private const string QuadVs = """
        #version 330
        in vec3 vertexPosition;
        in vec2 vertexTexCoord;
        in vec2 vertexTexCoord2;
        in vec4 vertexColor;
        uniform mat4 mvp;
        out vec2 fragTexCoord;
        out vec2 fragParams;
        out vec4 fragColor;
        out vec3 fragWorld;
        void main() {
            fragTexCoord = vertexTexCoord;
            fragParams = vertexTexCoord2;
            fragColor = vertexColor;
            fragWorld = vertexPosition;
            gl_Position = mvp * vec4(vertexPosition, 1.0);
        }
        """;

    /// <summary>Instanced particle quads (<see cref="ParticleInstances"/>): expands one instance into the same corners
    /// and uvs as QuadBatch.Billboard / Flat / Streak.</summary>
    private const string ParticleInstVs = """
        #version 330
        layout(location = 0) in vec2 corner;
        layout(location = 10) in vec4 iPosSize;
        layout(location = 11) in vec4 iDir;
        layout(location = 12) in vec4 iParams;
        layout(location = 13) in vec4 iColor;
        uniform mat4 viewProj;
        uniform vec3 camRight;
        uniform vec3 camUp;
        uniform vec3 camPos;
        out vec2 fragTexCoord;
        out vec2 fragParams;
        out vec4 fragColor;
        out vec3 fragWorld;
        void main() {
            vec3 c = iPosSize.xyz;
            float size = iPosSize.w;
            int mode = int(iParams.z + 0.5);
            vec2 uv = corner * 0.5 + 0.5;
            vec3 world;
            if (mode == 2) {
                vec3 side = cross(iDir.xyz, camPos - c);
                float l = length(side);
                side = l > 1e-5 ? side * (size * 0.5 / l) : vec3(0.0);
                vec3 tail = c - iDir.xyz * iDir.w;
                world = mix(tail, c, uv.y) + side * corner.x;
            } else {
                float cs = cos(iParams.w) * size * 0.5, sn = sin(iParams.w) * size * 0.5;
                vec3 r, u;
                if (mode == 1) { r = vec3(cs, 0.0, sn); u = vec3(-sn, 0.0, cs); }
                else { r = camRight * cs + camUp * sn; u = camUp * cs - camRight * sn; }
                world = c + r * corner.x + u * corner.y;
            }
            fragTexCoord = uv;
            fragParams = iParams.xy;
            fragColor = iColor;
            fragWorld = world;
            gl_Position = viewProj * vec4(world, 1.0);
        }
        """;

    private static readonly string ParticleFs = ShaderSource.Assemble("""
        #include common
        #include lights
        uniform vec3 camRight;
        uniform vec3 camUp;
        uniform float smokeLit; // (V7) 1 = smoke takes a sun term and the dynamic lights (Lights.ApplyParticles)
        uniform float softOn;   // (V7) 1 = smoke / fire fade where they meet the scene depth (PostFx.CopyDepth)
        uniform sampler2D sceneDepth;
        uniform vec4 softParams; // 1 / width, 1 / height, near, far of the depth copy
        float linDepth(float d) {
            float n = softParams.z, f = softParams.w;
            return 2.0 * n * f / (f + n - (d * 2.0 - 1.0) * (f - n));
        }
        in vec2 fragTexCoord;
        in vec2 fragParams;
        in vec4 fragColor;
        in vec3 fragWorld;
        out vec4 finalColor;
        void main() {
            vec2 p = fragTexCoord * 2.0 - 1.0;
            float r = length(p);
            int shape = int(fragParams.x + 0.5);
            float seed = fragParams.y;
            float a = 0.0;
            vec3 col = fragColor.rgb;
            if (shape == 0) {            // soft glow with hot core
                a = max(0.0, 1.0 - r); a *= a;
                col = mix(col, vec3(emis()), smoothstep(0.55, 0.0, r) * 0.6);
            } else if (shape == 1) {     // smoke puff
                float nz = vnoise(p * 2.3 + seed * 17.0) * 0.6 + vnoise(p * 5.0 - seed * 7.0) * 0.4;
                a = smoothstep(1.0, 0.3, r + (nz - 0.5) * 0.55);
                col *= 0.8 + 0.4 * nz;
                if (smokeLit > 0.5) {
                    // (V7) volume: a puff normal from the quad position + noise (a ball facing the camera), a wrapped
                    // sun term (lit side brighter, the far side in its own shade) and the glow of fires / blasts nearby.
                    vec2 q = p + (vec2(nz, vnoise(p * 4.1 + seed * 3.0)) - 0.5) * 0.7;
                    vec3 toCam = normalize(camPos - fragWorld);
                    vec3 nrm = normalize(camRight * q.x + camUp * q.y + toCam * sqrt(max(0.2, 1.0 - dot(q, q))));
                    float sunW = clamp(dot(nrm, sunDir) * 0.6 + 0.4, 0.0, 1.0);
                    col *= mix(0.58, 1.18, sunW);
                    col += dynLightsFlat(fragWorld) * (0.12 + 0.5 * dot(col, vec3(0.333))) * (0.6 + 0.4 * nz);
                }
            } else if (shape == 2) {     // shockwave ring
                a = smoothstep(0.14, 0.0, abs(r - 0.82)) + 0.15 * smoothstep(0.82, 0.3, r);
            } else if (shape == 3) {     // streak (u across, v along)
                float x = abs(p.x);
                float body = (1.0 - smoothstep(0.0, 1.0, x)) * smoothstep(1.0, 0.55, abs(p.y));
                float head = smoothstep(-0.2, 1.0, p.y);
                a = body * (0.35 + 0.65 * head);
                col = mix(col, vec3(emis()), (1.0 - smoothstep(0.0, 0.35, x)) * 0.6 * head);
            } else if (shape == 4) {     // solid disk
                a = smoothstep(1.0, 0.8, r);
            } else if (shape == 5) {     // scorch decal
                float nz = vnoise(p * 3.0 + seed * 11.0) * 0.7 + vnoise(p * 7.0 + seed * 5.0) * 0.3;
                a = smoothstep(1.0, 0.25, r + (nz - 0.5) * 0.7);
                col *= 0.7 + 0.5 * nz;
            } else if (shape == 6) {     // fireball: noisy hot blob
                float nz = vnoise(p * 3.0 + seed * 13.0 + time * 1.5);
                a = smoothstep(1.0, 0.35, r + (nz - 0.5) * 0.5);
                col = mix(col, vec3(1.0, 0.95, 0.8) * emis(), smoothstep(0.6, 0.0, r + (nz - 0.5) * 0.3) * 0.8);
            } else if (shape == 8) {     // (V7) ribbon segment: soft across (u), even along (v)
                a = 1.0 - smoothstep(0.2, 1.0, abs(p.x));
                if (smokeLit > 0.5) col *= mix(0.8, 1.1, clamp(sunDir.y, 0.0, 1.0));
            } else {                     // soft square (debris chunk)
                vec2 q = abs(p);
                a = smoothstep(1.0, 0.7, max(q.x, q.y));
            }
            if (softOn > 0.5 && (shape == 1 || shape == 6)) {
                // (V7) soft edges: fade over the last metres before the puff meets terrain, a hull or the water
                float gap = linDepth(texture(sceneDepth, gl_FragCoord.xy * softParams.xy).r) - linDepth(gl_FragCoord.z);
                a *= clamp(gap / (shape == 1 ? 1.5 : 0.8), 0.0, 1.0);
            }
            finalColor = vec4(col, fragColor.a * a);
        }
        """);

    private const string IconFs = """
        #version 330
        in vec2 fragTexCoord;
        in vec2 fragParams;
        in vec4 fragColor;
        uniform sampler2D texture0;
        out vec4 finalColor;
        void main() {
            vec4 t = texture(texture0, fragTexCoord);
            float sum = t.r + t.g + t.b;
            vec3 c = (t.r * fragColor.rgb + t.g * vec3(1.0) + t.b * vec3(0.04, 0.05, 0.07)) / max(sum, 0.001);
            finalColor = vec4(c, t.a * fragColor.a);
        }
        """;

    private static ShaderProgram? _particle, _particleInst, _icon;

    public static ShaderProgram Particle => _particle ??= new ShaderProgram(QuadVs, ParticleFs);
    public static ShaderProgram ParticleInst => _particleInst ??= new ShaderProgram(ParticleInstVs, ParticleFs);
    public static ShaderProgram Icon => _icon ??= new ShaderProgram(QuadVs, IconFs);
}
