namespace Rts.Client.Rendering;

/// <summary>
/// (V7) The dynamic light chunk (include <c>lights</c>, after <c>common</c>): <c>dynLights(wpos, n)</c> sums the
/// point lights of the fragment's light-grid cell (<see cref="Lights"/>, <see cref="LightGrid"/>): at most <see cref="LightGrid.PerCell"/> lights,
/// those that give the most light in the cell, smooth window falloff (1 - d²/r²)² and a wrapped Lambert term (explosions light the side of a unit
/// facing away a little too). Returns light to multiply by the surface albedo; 0 when <c>lightsOn</c> is 0 (Low),
/// so the shaders that add it draw exactly as before. Included by the terrain, strata, water, unit, wreck and nature
/// shaders; <c>dynLightsFlat(wpos)</c> (no normal) by the particle shader for lit smoke.
/// </summary>
public static partial class Shaders
{
    public const string LightsFs = "const int LIGHT_CELLS = " + LightGrid.CellsText + ", LIGHTS_PER_CELL = " + LightGrid.PerCellText + ";\n" + """
        uniform sampler2D lightData;  // 256 x 2: row 0 = position + radius, row 1 = colour (premultiplied)
        uniform sampler2D lightIndex; // LIGHTS_PER_CELL / 4 texels per cell, LIGHT_CELLS rows: light indices (-1 = none), the most light first
        uniform vec4 lightGrid;       // xy = grid min (world xz), zw = cells per world unit
        uniform float lightsOn;
        vec3 dynLightsN(vec3 wpos, vec3 n, float useN) {
            if (lightsOn < 0.5) return vec3(0.0);
            vec2 g = (wpos.xz - lightGrid.xy) * lightGrid.zw;
            if (g.x < 0.0 || g.y < 0.0 || g.x >= float(LIGHT_CELLS) || g.y >= float(LIGHT_CELLS)) return vec3(0.0);
            ivec2 cell = ivec2(g);
            vec3 sum = vec3(0.0);
            for (int t = 0; t < LIGHTS_PER_CELL / 4; t++) {
                vec4 ids = texelFetch(lightIndex, ivec2(cell.x * (LIGHTS_PER_CELL / 4) + t, cell.y), 0);
                for (int k = 0; k < 4; k++) {
                    float id = ids[k];
                    if (id < 0.0) return sum;
                    vec4 pr = texelFetch(lightData, ivec2(int(id), 0), 0);
                    vec3 d = pr.xyz - wpos;
                    float q = dot(d, d) / (pr.w * pr.w);
                    if (q >= 1.0) continue;
                    float att = (1.0 - q) * (1.0 - q);
                    float ndl = mix(1.0, clamp(dot(n, d) * inversesqrt(max(dot(d, d), 1e-4)) * 0.7 + 0.3, 0.0, 1.0), useN);
                    sum += texelFetch(lightData, ivec2(int(id), 1), 0).rgb * (att * ndl);
                }
            }
            return sum;
        }
        vec3 dynLights(vec3 wpos, vec3 n) { return dynLightsN(wpos, n, 1.0); }
        vec3 dynLightsFlat(vec3 wpos) { return dynLightsN(wpos, vec3(0.0, 1.0, 0.0), 0.0); }
        """;
}
