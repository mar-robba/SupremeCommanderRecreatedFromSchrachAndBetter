using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>Global lighting / haze parameters shared by every world shader (SupCom-like warm sun, cool sky).</summary>
public static class Atmosphere
{
    public static Vector3 SunDir => TerrainRenderer.SunDir;
    // (8b-3) Set per biome by every TerrainRenderer (TerrainRenderer.Biome.cs, BiomePalettes); these = Temperate.
    public static Vector3 SunColor = new(1.05f, 0.98f, 0.88f);
    public static Vector3 SkyAmbient = new(0.40f, 0.46f, 0.56f);
    public static Vector3 GroundAmbient = new(0.26f, 0.24f, 0.21f);
    public static Vector3 FogColor = new(0.63f, 0.71f, 0.79f);
    public static Vector3 SkyTop = new(0.27f, 0.45f, 0.74f);
    public static Vector3 Abyss = new(0.11f, 0.13f, 0.17f);
    public static Vector2 FogRange = new(300, 900);
    public static float Time;
    /// <summary>(V1) Biome of the last <see cref="TerrainRenderer"/> drawn: picks the post-fx exposure and grading LUT.</summary>
    public static Rts.Sim.Map.Biome Biome;
    public static float CameraDistance = 80;

    /// <summary>Called once per frame (inside the 3D pass) with the camera distance from its focus point.</summary>
    public static void Update(float cameraDistance)
    {
        CameraDistance = cameraDistance;
        Time = (float)Raylib.GetTime();
        // Haze only affects what is much farther than the focus point (oblique close-up views), never the
        // strategic top-down view.
        FogRange = new Vector2(cameraDistance * 1.25f + 30f, cameraDistance * 4.5f + 260f);
    }

    public static void Apply(ShaderProgram p, FrameView f)
    {
        p.Set("sunDir", SunDir);
        p.Set("sunColor", SunColor);
        p.Set("skyAmb", SkyAmbient);
        p.Set("groundAmb", GroundAmbient);
        p.Set("fogColor", FogColor);
        p.Set("fogRange", FogRange);
        p.Set("camPos", f.CamPos);
        p.Set("time", Time);
        p.Set("emissive", PostFx.EmissiveNow);
        Materials.SkyLightGpu.Apply(p); // (V3) sky light of the shaders with the skylight chunk (no-op for the others)
        Lights.Apply(p); // (V7) dynamic light grid of the shaders with the lights chunk (no-op for the others)
    }
}
