using System.Numerics;
using Rts.Client.Rendering.Materials;
using Rts.Client.ShaderData;
using Rts.Sim.Map;

namespace Rts.Client.Rendering;

/// <summary>(VK5) What sky.glsl reads for this frame: the biome's <see cref="SkyLook"/>, the wind so far, the shade of the clouds on the ground and
/// the light on the sea bed. One sky at every quality level; the two on the ground follow <see cref="WaterSky.On"/>.</summary>
public static class SceneSky
{
    /// <summary>The light of the current biome's sky on a surface, by its normal. It integrates over the whole sky: once per map, not per frame.</summary>
    public static SkyBands Light()
    {
        Vector3[] irradiance = SkyLight.Irradiance(new SkyParams(Atmosphere.SunDir, Atmosphere.SunColor, Atmosphere.SkyAmbient, Atmosphere.GroundAmbient));
        var bands = new SkyBands();
        for (int i = 0; i < irradiance.Length; i++) bands[i] = new Vector4(irradiance[i], 0);
        return bands;
    }

    public static Sky Of(Biome biome, float waterLevel, uint noise, uint repeating)
    {
        SkyLook look = SkyLook.For(biome);
        Vector3 sun = Atmosphere.SunDir;
        Vector2 wind = WaterSkyMath.Wind * (look.Wind * WaterSky.CloudTime);
        float glow = Math.Clamp(BiomePalettes.For(biome).WaterGlow, 0, 1); // lava throws no net of light
        return new Sky
        {
            Horizon = Atmosphere.FogColor * look.HorizonTint, Top = Atmosphere.SkyTop, Abyss = Atmosphere.Abyss,
            DiscFrom = look.SunDiscCos, DiscGain = look.SunDiscGain,
            CloudsFrom = 0.78f - 0.48f * look.CloudCover, CloudHeight = TerrainRenderer.CloudHeight,
            CloudThin = look.CloudColor * (Atmosphere.SkyAmbient * 1.2f + Atmosphere.SunColor * 0.55f), CloudThick = look.CloudColor * Atmosphere.SkyAmbient * 0.95f,
            Shade = WaterSky.On ? look.ShadowStrength : 0,
            Drift0 = wind * WaterSkyMath.CloudSpeed[0], Drift1 = wind * WaterSkyMath.CloudSpeed[1],
            ToCloud = new Vector2(sun.X, sun.Z) * (TerrainRenderer.CloudHeight / MathF.Max(sun.Y, 0.2f)),
            Noise = noise, Repeating = repeating, Time = Atmosphere.Time,
            Caustics = WaterSky.On && waterLevel > 0 ? (1 - glow) * WaterSkyMath.CausticsLodFade(Atmosphere.CameraDistance) : 0,
        };
    }
}
