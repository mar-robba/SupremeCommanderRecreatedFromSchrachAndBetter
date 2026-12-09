using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>
/// (V9) The sky (rendering.md "Water and sky"). Switch off (<see cref="WaterSky.On"/>, Low): the pre-V9 gradient, a
/// fullscreen triangle at the far plane drawn before the terrain. Switch on: the sky dome (<see cref="Shaders.SkyDome"/>:
/// sun disc and glow, two drifting cloud layers, the biome's <see cref="SkyLook"/>) drawn after the terrain with the
/// depth test and no depth writes, so only the pixels the terrain leaves uncovered run its shader.
/// </summary>
public sealed unsafe partial class TerrainRenderer
{
    private Material _skyDomeMat;
    private bool _skyDomeInit;

    /// <summary>The pre-V9 background gradient (before the terrain, no depth writes).</summary>
    private void DrawSkyGradient(FrameView fv)
    {
        var sky = Shaders.Sky;
        sky.SetMatrix("invViewProj", fv.InvViewProjGl);
        sky.Set("camPos", fv.CamPos);
        sky.Set("fogColor", Atmosphere.FogColor);
        sky.Set("skyTop", Atmosphere.SkyTop);
        sky.Set("abyss", Atmosphere.Abyss);
        Rlgl.DisableDepthMask();
        Rlgl.DisableBackfaceCulling();
        Raylib.DrawMesh(_sky, _skyMat, Matrix4x4.Identity);
        Rlgl.EnableBackfaceCulling();
        Rlgl.EnableDepthMask();
    }

    /// <summary>(V9) The sky dome, after the opaque terrain: the far-plane triangle passes the depth test only where
    /// nothing was drawn.</summary>
    private void DrawSkyDome(FrameView fv)
    {
        var sp = Shaders.SkyDome;
        if (!_skyDomeInit)
        {
            _skyDomeInit = true;
            _skyDomeMat = Raylib.LoadMaterialDefault();
            _skyDomeMat.Shader = sp.Shader;
        }
        var look = SkyLook.For(Biome);
        Atmosphere.Apply(sp, fv);
        BindWaterSky(sp); // cloud offsets and cover (TerrainRenderer.Water.cs)
        sp.SetMatrix("invViewProj", fv.InvViewProjGl);
        sp.Set("skyTop", Atmosphere.SkyTop);
        sp.Set("abyss", Atmosphere.Abyss);
        sp.Set("cloudCol", look.CloudColor);
        sp.Set("horizonTint", look.HorizonTint);
        sp.Set("sunDiscCos", look.SunDiscCos);
        sp.Set("sunDiscGain", look.SunDiscGain);
        sp.Set("domeHeight", CloudHeight);
        Rlgl.DisableDepthMask();
        Rlgl.DisableBackfaceCulling();
        Raylib.DrawMesh(_sky, _skyDomeMat, Matrix4x4.Identity);
        Rlgl.EnableBackfaceCulling();
        Rlgl.EnableDepthMask();
    }
}
