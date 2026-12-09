namespace Rts.Client.Rendering;

/// <summary>
/// (V9) Sky dome shader (<c>TerrainRenderer.Sky.cs</c>, rendering.md "Water and sky"): the pre-V9 gradient (horizon
/// haze → zenith, the abyss below the horizon) with the biome's horizon tint, a glow and a disc round the sun, and the
/// two drifting cloud layers of the <c>watersky</c> chunk on a plane above the camera, thinning into the horizon haze.
/// Drawn after the terrain with the depth test, so only the pixels nothing covers are shaded.
/// </summary>
public static partial class Shaders
{
    private static readonly string SkyDomeFs = ShaderSource.Assemble("""
        #include common
        #include watersky
        in vec2 vNdc;
        uniform mat4 invViewProj;
        uniform vec3 skyTop;
        uniform vec3 abyss;
        uniform vec3 cloudCol;     // SkyLook.CloudColor
        uniform vec3 horizonTint;  // SkyLook.HorizonTint
        uniform float sunDiscCos;  // SkyLook.SunDiscCos: cos of the disc radius
        uniform float sunDiscGain; // SkyLook.SunDiscGain (HDR: the bloom picks the disc up)
        uniform float domeHeight;  // cloud plane above the camera (world units)
        out vec4 finalColor;
        void main() {
            vec4 p = invViewProj * vec4(vNdc, 1.0, 1.0);
            vec3 dir = normalize(p.xyz / p.w - camPos);
            float y = dir.y;
            vec3 hor = fogColor * horizonTint;
            if (y <= 0.0) {
                finalColor = vec4(mix(hor, abyss, pow(clamp(-y * 1.6, 0.0, 1.0), 0.6)), 1.0);
                return;
            }
            vec3 c = mix(hor, skyTop, pow(y, 0.55));
            float sd = max(dot(dir, sunDir), 0.0);
            c += sunColor * (pow(sd, 6.0) * 0.14 + pow(sd, 48.0) * 0.3);             // glow round the sun
            c += sunColor * (smoothstep(sunDiscCos - 0.00015, sunDiscCos + 0.00004, sd) * sunDiscGain);
            // Clouds where the view ray meets a plane above the camera (+ 0.08: the horizon pushed back, no
            // singularity; WaterSkyMath.DomeXz), the same layers as the cloud shadows on the ground.
            vec2 xz = camPos.xz + dir.xz * (domeHeight / (y + 0.08));
            float d = cloudCoverage(cloudLayer0(xz) * 0.72 + cloudLayer1(xz) * 0.28);
            d *= smoothstep(0.0, 0.22, y);                                           // into the horizon haze
            float core = smoothstep(0.55, 1.0, d);                                   // thick cores are darker
            vec3 cl = cloudCol * mix(skyAmb * 1.2 + sunColor * 0.55, skyAmb * 0.95, core * 0.6)
                    * (0.82 + 0.35 * pow(sd, 3.0));                                  // brighter towards the sun
            cl = mix(hor, cl, smoothstep(0.0, 0.3, y) * 0.5 + 0.5);
            finalColor = vec4(mix(c, cl, d * 0.92), 1.0);
        }
        """);

    private static ShaderProgram? _skyDome;

    /// <summary>(V9) The sky dome (vertex stage = the old gradient's fullscreen triangle at the far plane).</summary>
    public static ShaderProgram SkyDome => _skyDome ??= new ShaderProgram(SkyVs, SkyDomeFs);
}
