using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>
/// (V9) The water surface (rendering.md "Water and sky"). With <see cref="WaterSky.On"/>, the frame pipeline active
/// and a water (not lava) palette: the wake texture is updated (decay pass + the queued foam stamps, ping-pong R16F),
/// the scene colour and depth drawn so far are copied (<see cref="PostFx.CopyColorDepth"/>), a half-resolution
/// screen-space reflection pass marches the mirror rays, then the water quad draws with <see cref="Shaders.WaterV9"/>
/// (true depth, refraction, reflection with the sky-cube fallback, shore waves from the baked distance field, wakes,
/// contact foam). Otherwise (Low, switch off, menus, lava, <c>--postfx off</c>) the old translucent water shader draws
/// exactly as before V9.
/// </summary>
public sealed unsafe partial class TerrainRenderer
{
    private const int SceneColorSlot = 1, SceneDepthSlot = 2, SsrSlot = 3, ShoreSlot = 9, WakeSlot = 10;
    /// <summary>Texture slot of the noise lattice of the <c>watersky</c> chunk (terrain, sky and water shaders).</summary>
    private const int NoiseSlot = 15;
    private uint _noiseTex;
    /// <summary>Game seconds between two wake decay passes (the stamps land every frame).</summary>
    private const float WakeDecayStep = 0.05f;

    private Material _waterV9Mat;
    private bool _v9Init, _v9Failed;
    private uint _shoreTex;
    private Vector2 _shoreUvScale;
    private uint _ssrFbo, _ssrTex;
    private int _ssrW, _ssrH;
    private readonly uint[] _wakeFbo = new uint[2], _wakeTex = new uint[2];
    private int _wakeW, _wakeH, _wakeCur;

    /// <summary>True when this frame draws the V9 water (else the old shader).</summary>
    private bool WaterV9Wanted => WaterSky.On && PostFx.Active && Palette.WaterGlow <= 0f && !_v9Failed;

    public void DrawWater()
    {
        if (_waterLevel <= 0) return;
        if (WaterV9Wanted && DrawWaterV9()) return;
        DrawWaterOld();
    }

    /// <summary>The pre-V9 water: one translucent quad, depth tint from the heightmap, waves, shoreline foam.</summary>
    private void DrawWaterOld()
    {
        var fv = FrameView.Current;
        var sp = Shaders.Water;
        Atmosphere.Apply(sp, fv);
        sp.Set("mapSize", new Vector2(_t.Width, _t.Height));
        sp.Set("waterLevel", _waterLevel);
        sp.Set("skyTop", Atmosphere.SkyTop);
        BindWaterPalette(sp); // (8b-3)
        FogRenderer.Bind(sp);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        Raylib.DrawMesh(_water, _waterMat, Matrix4x4.Identity);
        Rlgl.EnableBackfaceCulling();
    }

    private bool DrawWaterV9()
    {
        if (!_v9Init) InitWaterV9();
        if (_v9Failed) return false;
        Rlgl.DrawRenderBatchActive();
        UpdateWake();
        PostFx.RebindAfterOffscreen();
        FrameProfiler.Sub("water:wake");

        // Strategic zoom (no reflections): no scene copies either; the surface takes its depth from the heightmap
        // and the blend unit does its refraction mix (WaterV9 copyOn = 0).
        float ssrK = WaterSkyMath.SsrLodFade(Atmosphere.CameraDistance);
        bool copy = ssrK > 0f;
        var (color, depth) = copy ? PostFx.CopyColorDepth() : (0u, 0u);
        if (copy && (color == 0 || depth == 0)) return false;
        FrameProfiler.Sub("water:copy");
        var fv = FrameView.Current;
        float near = (float)Rlgl.GetCullDistanceNear(), far = (float)Rlgl.GetCullDistanceFar();

        // Half-resolution screen-space reflections (rgb + confidence), blending off.
        var (sw, sh) = PostFx.SceneSize;
        EnsureSsr(Math.Max(1, sw / 2), Math.Max(1, sh / 2));
        var ssr = Shaders.WaterSsr;
        ssr.Set("sceneColor", SceneColorSlot);
        ssr.Set("sceneDepth", SceneDepthSlot);
        ssr.SetMatrix("invViewProj", fv.InvViewProjGl);
        ssr.SetMatrix("viewProj", fv.ViewProjGl);
        ssr.Set("camPos", fv.CamPos);
        ssr.Set("waterLevel", _waterLevel);
        ssr.Set("depthParams", new Vector2(near, far));
        BindTex(SceneColorSlot, color);
        BindTex(SceneDepthSlot, depth);
        if (copy)
        {
            Rlgl.EnableFramebuffer(_ssrFbo);
            Rlgl.Viewport(0, 0, _ssrW, _ssrH);
            FullscreenPass(ssr);
            PostFx.RebindAfterOffscreen();
        }
        FrameProfiler.Sub("water:ssr");

        // The surface.
        var sp = Shaders.WaterV9;
        Atmosphere.Apply(sp, fv);
        sp.Set("time", WaterSky.CloudTime); // waves and foam noise on the game clock (the old water keeps the wall clock)
        sp.Set("mapSize", new Vector2(_t.Width, _t.Height));
        sp.Set("waterLevel", _waterLevel);
        BindWaterPalette(sp);
        BindWaterSky(sp);
        FogRenderer.Bind(sp);
        sp.Set("sceneColor", SceneColorSlot);
        sp.Set("sceneDepth", SceneDepthSlot);
        sp.Set("ssrTex", SsrSlot);
        sp.Set("ssrK", ssrK);
        sp.Set("shoreTex", ShoreSlot);
        sp.Set("wakeTex", WakeSlot);
        sp.Set("screenTexel", new Vector2(1f / Math.Max(1, sw), 1f / Math.Max(1, sh)));
        sp.SetMatrix("invViewProj", fv.InvViewProjGl);
        sp.Set("depthParams", new Vector2(near, far));
        sp.Set("shoreUvScale", _shoreUvScale);
        sp.Set("shoreRange", WaterSkyMath.ShoreRange);
        sp.Set("wakeTime", WaterSky.GameTime);
        sp.Set("copyOn", copy ? 1f : 0f);
        BindTex(SceneColorSlot, color);
        BindTex(SceneDepthSlot, depth);
        BindTex(SsrSlot, _ssrTex);
        BindTex(ShoreSlot, _shoreTex);
        BindTex(WakeSlot, _wakeTex[_wakeCur]);
        Rlgl.DisableBackfaceCulling();
        if (!copy)
        {
            Rlgl.SetBlendFactors(1, 0x88F9, 0x8006); // GL_ONE, GL_SRC1_COLOR (dual source), GL_FUNC_ADD
            Raylib.BeginBlendMode(BlendMode.Custom);
        }
        Raylib.DrawMesh(_water, _waterV9Mat, Matrix4x4.Identity);
        if (!copy)
        {
            Rlgl.DrawRenderBatchActive();
            Raylib.EndBlendMode();
        }
        Rlgl.EnableBackfaceCulling();
        foreach (int s in (ReadOnlySpan<int>)[SceneColorSlot, SceneDepthSlot, SsrSlot, ShoreSlot, WakeSlot]) BindTex(s, 0);
        FrameProfiler.Sub("water:surface");
        return true;
    }

    private static void BindTex(int slot, uint tex)
    {
        Rlgl.ActiveTextureSlot(slot);
        Rlgl.EnableTexture(tex);
        Rlgl.ActiveTextureSlot(0);
    }

    /// <summary>Draws the fullscreen triangle (<see cref="_sky"/>'s mesh) with <paramref name="p"/> into the bound
    /// target: no blending, no depth.</summary>
    private void FullscreenPass(ShaderProgram p)
    {
        Rlgl.DisableColorBlend();
        Rlgl.DisableDepthTest();
        Rlgl.DisableDepthMask();
        Rlgl.DisableBackfaceCulling();
        Rlgl.EnableShader(p.Shader.Id);
        Rlgl.EnableVertexArray(_sky.VaoId);
        Rlgl.DrawVertexArray(0, 3);
        Rlgl.DisableVertexArray();
        Rlgl.DisableShader();
        Rlgl.EnableBackfaceCulling();
        Rlgl.EnableDepthMask();
        Rlgl.EnableDepthTest();
        Rlgl.EnableColorBlend();
    }

    private void InitWaterV9()
    {
        _v9Init = true;
        WaterSky.ResetQueue();
        _waterV9Mat = Raylib.LoadMaterialDefault();
        _waterV9Mat.Shader = Shaders.WaterV9.Shader;
        _waterV9Mat.Maps[(int)MaterialMapIndex.Albedo].Texture = _heightTex;

        // Distance-to-shore field, baked once (R8, bilinear, clamp).
        int stride = WaterSkyMath.ShoreStride(_t.Width, _t.Height);
        var dist = WaterSkyMath.ShoreDistance(_t.Heights, _t.Width, _t.Height, _waterLevel, stride);
        var bytes = WaterSkyMath.ShoreBytes(dist);
        int fw = _t.Width / stride + 1, fh = _t.Height / stride + 1;
        fixed (byte* bp = bytes) _shoreTex = Rlgl.LoadTexture(bp, fw, fh, PixelFormat.UncompressedGrayscale, 1);
        _shoreUvScale = new Vector2(1f / (stride * fw), 1f / (stride * fh));
        LinearClamp(_shoreTex, fw, fh, PixelFormat.UncompressedGrayscale);

        // Wake ping-pong (R16F, cleared).
        (_wakeW, _wakeH) = WaterSkyMath.WakeSize(_t.Width, _t.Height);
        for (int i = 0; i < 2; i++)
        {
            _wakeTex[i] = Rlgl.LoadTexture(null, _wakeW, _wakeH, PixelFormat.UncompressedR16, 1);
            LinearClamp(_wakeTex[i], _wakeW, _wakeH, PixelFormat.UncompressedR16);
            _wakeFbo[i] = NewFbo(_wakeTex[i]);
            if (_wakeFbo[i] == 0) { FailV9("wake"); return; }
            Rlgl.EnableFramebuffer(_wakeFbo[i]);
            Rlgl.Viewport(0, 0, _wakeW, _wakeH);
            Rlgl.ClearColor(0, 0, 0, 0);
            Rlgl.ClearScreenBuffers();
        }
        PostFx.RebindAfterOffscreen();
        if (_shoreTex == 0) FailV9("shore");
    }

    private void FailV9(string what)
    {
        _v9Failed = true;
        PostFx.RebindAfterOffscreen();
        Console.Error.WriteLine($"WARNING: water {what} target unavailable, the old water draws");
    }

    private static void LinearClamp(uint tex, int w, int h, PixelFormat fmt)
    {
        if (tex == 0) return;
        var t = new Texture2D { Id = tex, Width = w, Height = h, Mipmaps = 1, Format = fmt };
        Raylib.SetTextureFilter(t, TextureFilter.Bilinear);
        Raylib.SetTextureWrap(t, TextureWrap.Clamp);
    }

    private static uint NewFbo(uint colorTex)
    {
        if (colorTex == 0) return 0;
        uint fbo = Rlgl.LoadFramebuffer();
        if (fbo == 0) return 0;
        Rlgl.FramebufferAttach(fbo, colorTex, FramebufferAttachType.ColorChannel0, FramebufferAttachTextureType.Texture2D, 0);
        if (Rlgl.FramebufferComplete(fbo)) return fbo;
        Rlgl.UnloadFramebuffer(fbo);
        return 0;
    }

    private void EnsureSsr(int w, int h)
    {
        if (_ssrFbo != 0 && _ssrW == w && _ssrH == h) return;
        DisposeSsr();
        _ssrW = w; _ssrH = h;
        _ssrTex = Rlgl.LoadTexture(null, w, h, PixelFormat.UncompressedR16G16B16A16, 1);
        LinearClamp(_ssrTex, w, h, PixelFormat.UncompressedR16G16B16A16);
        _ssrFbo = NewFbo(_ssrTex);
        if (_ssrFbo == 0) FailV9("reflection");
    }

    private void DisposeSsr()
    {
        if (_ssrFbo != 0) Rlgl.UnloadFramebuffer(_ssrFbo);
        if (_ssrTex != 0) Rlgl.UnloadTexture(_ssrTex);
        _ssrFbo = _ssrTex = 0;
    }

    /// <summary>Wake texture: decays by the game time that passed (in steps of <see cref="WakeDecayStep"/>), then the
    /// queued stamps land as soft discs blended with MAX.</summary>
    private void UpdateWake()
    {
        if (_wakeFbo[0] == 0) return;
        float dt = WaterSky.PendingDt;
        if (dt >= WakeDecayStep)
        {
            WaterSky.PendingDt = 0;
            int src = _wakeCur, dst = 1 - _wakeCur;
            var d = Shaders.WakeDecay;
            d.Set("prevTex", 0);
            d.Set("texel", new Vector2(1f / _wakeW, 1f / _wakeH));
            d.Set("decay", WaterSkyMath.WakeDecay(dt));
            d.Set("blurK", MathF.Min(0.5f, dt * 1.5f));
            BindTex(0, _wakeTex[src]);
            Rlgl.EnableFramebuffer(_wakeFbo[dst]);
            Rlgl.Viewport(0, 0, _wakeW, _wakeH);
            FullscreenPass(d);
            BindTex(0, 0);
            _wakeCur = dst;
        }
        var stamps = WaterSky.Stamps;
        if (stamps.Count == 0) return;
        Rlgl.EnableFramebuffer(_wakeFbo[_wakeCur]);
        Rlgl.Viewport(0, 0, _wakeW, _wakeH);
        // Never rlPushMatrix / rlPopMatrix here: rlgl has ONE stack for both modes and a modelview push redirects to
        // its CPU transform, so a projection + modelview push / pop pair inside BeginMode3D came back with the two
        // matrices swapped and every later raylib-MVP draw of the frame (water, effects) vanished. Save and set them.
        var savedProj = Rlgl.GetMatrixProjection();
        var savedView = Rlgl.GetMatrixModelview();
        Rlgl.SetMatrixProjection(Raymath.MatrixOrtho(0, _t.Width, 0, _t.Height, -1, 1));
        Rlgl.SetMatrixModelView(Matrix4x4.Identity);
        Rlgl.DisableDepthTest();
        Rlgl.DisableBackfaceCulling();
        Rlgl.SetBlendFactors(1, 1, 0x8008); // GL_ONE, GL_ONE, GL_MAX
        Raylib.BeginBlendMode(BlendMode.Custom);
        Raylib.BeginShaderMode(Shaders.WakeStamp.Shader);
        Rlgl.Begin(DrawMode.Quads);
        foreach (var s in stamps)
        {
            float x0 = s.Pos.X - s.Radius, x1 = s.Pos.X + s.Radius, z0 = s.Pos.Y - s.Radius, z1 = s.Pos.Y + s.Radius;
            Rlgl.Color4f(Math.Clamp(s.Strength, 0f, 1f), 0f, 0f, 1f);
            Rlgl.TexCoord2f(0, 0); Rlgl.Vertex3f(x0, z0, 0);
            Rlgl.TexCoord2f(0, 1); Rlgl.Vertex3f(x0, z1, 0);
            Rlgl.TexCoord2f(1, 1); Rlgl.Vertex3f(x1, z1, 0);
            Rlgl.TexCoord2f(1, 0); Rlgl.Vertex3f(x1, z0, 0);
        }
        Rlgl.End();
        Rlgl.DrawRenderBatchActive(); // drawn now, with the ortho matrices, into the wake target
        Raylib.EndShaderMode();
        Raylib.EndBlendMode();
        Rlgl.EnableBackfaceCulling();
        Rlgl.EnableDepthTest();
        Rlgl.SetMatrixProjection(savedProj);
        Rlgl.SetMatrixModelView(savedView);
        stamps.Clear();
    }

    /// <summary>Uniforms of the <c>watersky</c> chunk (cloud drift, cover, shadow strength, sun shift, caustics) for
    /// this biome; <c>wsOn</c> = 0 with the switch off (the term vanishes: the shaders draw as before V9).</summary>
    internal void BindWaterSky(ShaderProgram sp)
    {
        var look = SkyLook.For(Biome);
        bool on = WaterSky.On;
        sp.Set("wsOn", on ? 1f : 0f);
        if (!on) return;
        if (_noiseTex == 0)
        {
            var lat = WaterSkyMath.NoiseLattice();
            int n = WaterSkyMath.NoiseSize;
            fixed (byte* bp = lat) _noiseTex = Rlgl.LoadTexture(bp, n, n, PixelFormat.UncompressedR8G8B8A8, 1);
            var nt = new Texture2D { Id = _noiseTex, Width = n, Height = n, Mipmaps = 1, Format = PixelFormat.UncompressedR8G8B8A8 };
            Raylib.SetTextureFilter(nt, TextureFilter.Bilinear);
            Raylib.SetTextureWrap(nt, TextureWrap.Repeat);
        }
        sp.Set("noiseTex", NoiseSlot);
        BindTex(NoiseSlot, _noiseTex);
        float t = WaterSky.CloudTime;
        sp.Set("cloudOff0", WaterSkyMath.Wind * (look.Wind * WaterSkyMath.CloudSpeed[0] * t));
        sp.Set("cloudOff1", WaterSkyMath.Wind * (look.Wind * WaterSkyMath.CloudSpeed[1] * t));
        sp.Set("cloudCover", look.CloudCover);
        sp.Set("cloudShadowK", look.ShadowStrength);
        var sun = Atmosphere.SunDir;
        sp.Set("cloudSunShift", new Vector2(sun.X, sun.Z) * (CloudHeight / MathF.Max(sun.Y, 0.2f)));
        sp.Set("causticsOn", _waterLevel > 0
            ? (1f - Math.Clamp(Palette.WaterGlow, 0f, 1f)) * WaterSkyMath.CausticsLodFade(Atmosphere.CameraDistance) : 0f);
    }

    /// <summary>Height of the cloud plane above the ground for the cloud shadows (world units).</summary>
    public const float CloudHeight = 300f;

    private void DisposeWaterV9()
    {
        DisposeSsr();
        for (int i = 0; i < 2; i++)
        {
            if (_wakeFbo[i] != 0) Rlgl.UnloadFramebuffer(_wakeFbo[i]);
            if (_wakeTex[i] != 0) Rlgl.UnloadTexture(_wakeTex[i]);
            _wakeFbo[i] = _wakeTex[i] = 0;
        }
        if (_shoreTex != 0) Rlgl.UnloadTexture(_shoreTex);
        if (_noiseTex != 0) Rlgl.UnloadTexture(_noiseTex);
        _shoreTex = _noiseTex = 0;
    }
}
