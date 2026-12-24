using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;
using Rts.Platform;
using Rts.Sim.Map;

namespace Rts.Client.Rendering;

/// <summary>
/// (V1) HDR frame pipeline. The 3D pass (3D overlays included) draws into a scene target (R11G11B10F colour, RGBA16F
/// with <see cref="Fp16"/>, + 24-bit depth, 4x MSAA resolved by glBlitFramebuffer, at <see cref="RenderScale"/> of the
/// window); <see cref="EndScene"/> then runs the bloom chain (threshold + 5-mip dual-filter down / up from half
/// resolution) and one composite pass into the window: upscale + sharpen when scaled, else FXAA without MSAA; decode
/// to linear light, exposure per biome, bloom, highlight tone map, 16³ grading LUT, dither. Nothing 3D draws after
/// the composite (the window gets no scene depth).
/// Colour convention: world shaders write display-encoded colour as they were tuned, and values above 1 are kept
/// (emissive). Raw GL entry points come from raylib's glad pointers (as <see cref="GpuTimer"/>). Off (or no GL
/// support) = the old path: everything draws straight into the window.
/// </summary>
public sealed unsafe class PostFx
{
    // Switches (GraphicsSettings, static, live). The CLI values win for the run (GraphicsSettings.Apply).
    public static bool Enabled = true, Bloom = true, Grading = true, Msaa = true, Fxaa = true, Fp16;
    public static float RenderScale = 1f, BloomStrength = 0.09f, BloomThreshold = 1.0f, Sharpen = 0.35f;
    /// <summary>Gain on emissive colours (unit glow strips, particle hot cores) while the scene target is bound: they go
    /// above 1 and feed the bloom. 1 on the old path, so Low looks exactly as before.</summary>
    public static float Emissive = 1.6f;
    public static float EmissiveNow => Active ? Emissive : 1f;
    /// <summary>CLI <c>--postfx SPEC</c> (<see cref="PostFxMath.ParseSpec"/>) and <c>--render-scale X</c>: win for the run.</summary>
    public static string? SpecCli;
    public static float RenderScaleCli;

    public static PostFxMath.Switches Current => new(Enabled, Msaa, Fxaa, Bloom, Grading, RenderScale, Sharpen, Fp16);

    public static void Set(in PostFxMath.Switches s)
    {
        Enabled = s.Enabled; Msaa = s.Msaa; Fxaa = s.Fxaa; Bloom = s.Bloom; Grading = s.Grading;
        RenderScale = PostFxMath.QuantizeScale(s.Scale); Sharpen = s.Sharpen; Fp16 = s.Fp16;
    }

    private const uint Fb = 0x8D40, ReadFb = 0x8CA8, DrawFb = 0x8CA9, Rb = 0x8D41, Color0 = 0x8CE0, DepthAtt = 0x8D00;
    private const uint Tex2D = 0x0DE1, Tex3D = 0x806F, MinF = 0x2801, MagF = 0x2800, WrapS = 0x2802, WrapT = 0x2803, WrapR = 0x8072;
    private const int Linear = 0x2601, Nearest = 0x2600, Clamp = 0x812F;
    private const int Rgba16F = 0x881A, R11G11B10F = 0x8C3A, Depth24 = 0x81A6, Rgb8 = 0x8051;
    private const uint Rgba = 0x1908, Rgb = 0x1907, DepthComp = 0x1902, FloatT = 0x1406, UIntT = 0x1405, UByte = 0x1401;

    private readonly delegate* unmanaged<int, uint*, void> _genFb, _genRb, _genTex, _delFb, _delRb, _delTex;
    private readonly delegate* unmanaged<uint, uint, void> _bindFb, _bindRb, _bindTex;
    private readonly delegate* unmanaged<uint, uint, uint, uint, int, void> _fbTex;
    private readonly delegate* unmanaged<uint, uint, uint, uint, void> _fbRb;
    private readonly delegate* unmanaged<uint, int, uint, int, int, void> _rbMs;
    private readonly delegate* unmanaged<int, int, int, int, int, int, int, int, uint, uint, void> _blit;
    private readonly delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> _texImage;
    private readonly delegate* unmanaged<uint, int, int, int, int, int, int, uint, uint, void*, void> _texImage3D;
    private readonly delegate* unmanaged<uint, uint, int, void> _texParam;
    private readonly delegate* unmanaged<uint, uint> _checkFb;
    private readonly delegate* unmanaged<uint, int*, void> _getInt;
    private readonly bool _ok;
    private readonly int _maxSamples;

    private uint _msFbo, _msColor, _msDepth, _fbo, _color, _depth, _lut, _vao;
    private uint _depthCopyFbo, _depthCopyTex; // (V7) soft particles: a depth copy shaders can read
    private bool _depthCopyFailed;
    private uint _waterFbo, _waterColor; // (V9) water: a colour copy (+ the depth copy) for refraction / reflection
    private bool _waterCopyFailed;
    private bool _fp16;
    private readonly uint[] _mipFbo = new uint[PostFxMath.BloomMips], _mipTex = new uint[PostFxMath.BloomMips];
    private readonly (int W, int H)[] _mips = new (int, int)[PostFxMath.BloomMips];
    private int _w, _h, _samples = -1;
    private Biome? _lutBiome;
    private PostFxMath.Grade _grade = PostFxMath.GradeFor(Biome.Temperate);

    /// <summary>True between <see cref="BeginScene"/> and <see cref="EndScene"/> (the scene target is bound).</summary>
    public static bool Active { get; private set; }
    public static (int W, int H) SceneSize => _inst == null ? (0, 0) : (_inst._w, _inst._h);
    public static int Samples => _inst?._samples ?? 0;
    private static PostFx? _inst;
    private static bool _failed;

    private PostFx()
    {
        if (!NativeLibrary.TryLoad("raylib", typeof(Raylib).Assembly, null, out var lib)) return;
        nint Fn(string name) => NativeLibrary.TryGetExport(lib, "glad_" + name, out var v) ? *(nint*)v : 0;
        nint[] p =
        [
            Fn("glGenFramebuffers"), Fn("glGenRenderbuffers"), Fn("glGenTextures"), Fn("glDeleteFramebuffers"),
            Fn("glDeleteRenderbuffers"), Fn("glDeleteTextures"), Fn("glBindFramebuffer"), Fn("glBindRenderbuffer"),
            Fn("glBindTexture"), Fn("glFramebufferTexture2D"), Fn("glFramebufferRenderbuffer"),
            Fn("glRenderbufferStorageMultisample"), Fn("glBlitFramebuffer"), Fn("glTexImage2D"), Fn("glTexImage3D"),
            Fn("glTexParameteri"), Fn("glCheckFramebufferStatus"), Fn("glGetIntegerv"),
        ];
        if (Array.IndexOf(p, (nint)0) >= 0) return;
        _genFb = (delegate* unmanaged<int, uint*, void>)p[0]; _genRb = (delegate* unmanaged<int, uint*, void>)p[1];
        _genTex = (delegate* unmanaged<int, uint*, void>)p[2]; _delFb = (delegate* unmanaged<int, uint*, void>)p[3];
        _delRb = (delegate* unmanaged<int, uint*, void>)p[4]; _delTex = (delegate* unmanaged<int, uint*, void>)p[5];
        _bindFb = (delegate* unmanaged<uint, uint, void>)p[6]; _bindRb = (delegate* unmanaged<uint, uint, void>)p[7];
        _bindTex = (delegate* unmanaged<uint, uint, void>)p[8];
        _fbTex = (delegate* unmanaged<uint, uint, uint, uint, int, void>)p[9];
        _fbRb = (delegate* unmanaged<uint, uint, uint, uint, void>)p[10];
        _rbMs = (delegate* unmanaged<uint, int, uint, int, int, void>)p[11];
        _blit = (delegate* unmanaged<int, int, int, int, int, int, int, int, uint, uint, void>)p[12];
        _texImage = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)p[13];
        _texImage3D = (delegate* unmanaged<uint, int, int, int, int, int, int, uint, uint, void*, void>)p[14];
        _texParam = (delegate* unmanaged<uint, uint, int, void>)p[15];
        _checkFb = (delegate* unmanaged<uint, uint>)p[16];
        _getInt = (delegate* unmanaged<uint, int*, void>)p[17];
        int ms = 0;
        _getInt(0x8D57, &ms); // GL_MAX_SAMPLES
        _maxSamples = ms;
        _vao = Rlgl.LoadVertexArray();
        _ok = _vao != 0;
    }

    /// <summary>Binds the scene target (call after ClearBackground, before BeginMode3D). False = post-fx off or
    /// unavailable: draw as before, straight into the window.</summary>
    public static bool BeginScene(Colour clear)
    {
        Active = false;
        if (!Enabled || _failed) return false;
        _inst ??= new PostFx();
        if (!_inst._ok) { _failed = true; return false; }
        if (!_inst.Prepare()) { _failed = true; Console.Error.WriteLine("WARNING: post-fx scene target unavailable, drawing without it"); return false; }
        Rlgl.DrawRenderBatchActive();
        Active = true;
        RebindAfterOffscreen();
        Draw2D.Clear(clear);
        return true;
    }

    /// <summary>After an off-screen pass (shadow map): binds the scene target again, or the window when inactive.</summary>
    public static void RebindAfterOffscreen()
    {
        if (Active && _inst != null)
        {
            Rlgl.EnableFramebuffer(_inst._samples > 0 ? _inst._msFbo : _inst._fbo);
            Rlgl.Viewport(0, 0, _inst._w, _inst._h);
        }
        else
        {
            Rlgl.DisableFramebuffer();
            Rlgl.Viewport(0, 0, GameWindow.RenderWidth(), GameWindow.RenderHeight());
        }
    }

    /// <summary>(V7) Soft particles: copies the scene depth drawn so far (a renderbuffer shaders cannot read) into a
    /// depth texture of the scene size and binds the scene target again. Returns the texture, 0 when the pipeline is
    /// off or the copy is unavailable (particles then keep their hard edges).</summary>
    public static uint CopyDepth()
    {
        if (!Active || _inst == null || _inst._depthCopyFailed) return 0;
        return _inst.CopyDepthNow();
    }

    private uint CopyDepthNow()
    {
        Rlgl.DrawRenderBatchActive();
        if (_depthCopyFbo == 0)
        {
            uint id;
            _depthCopyTex = NewTex(_w, _h, Depth24, DepthComp, UIntT, Nearest);
            _genFb(1, &id); _depthCopyFbo = id;
            _bindFb(Fb, id);
            _fbTex(Fb, Color0, Tex2D, _color, 0); // a colour attachment keeps the FBO complete on GL 3.3; never written
            _fbTex(Fb, DepthAtt, Tex2D, _depthCopyTex, 0);
            bool ok = _checkFb(Fb) == 0x8CD5;
            _bindTex(Tex2D, 0);
            if (!ok)
            {
                uint f = _depthCopyFbo, t = _depthCopyTex;
                _delFb(1, &f); _delTex(1, &t);
                _depthCopyFbo = _depthCopyTex = 0;
                _depthCopyFailed = true;
                Console.Error.WriteLine("WARNING: scene depth copy unavailable, particles keep hard edges");
                RebindAfterOffscreen();
                return 0;
            }
        }
        _bindFb(ReadFb, _samples > 0 ? _msFbo : _fbo);
        _bindFb(DrawFb, _depthCopyFbo);
        _blit(0, 0, _w, _h, 0, 0, _w, _h, 0x100, (uint)Nearest); // depth only
        RebindAfterOffscreen();
        return _depthCopyTex;
    }

    /// <summary>(V9) Water: copies the scene drawn so far, colour (resolved, scene format, bilinear) and depth (the
    /// same depth texture as <see cref="CopyDepth"/>), in one blit, and binds the scene target again. Returns the two
    /// textures, (0, 0) when the pipeline is off or the copy is unavailable (the water then draws its old way).</summary>
    public static (uint Color, uint Depth) CopyColorDepth()
    {
        if (!Active || _inst == null || _inst._waterCopyFailed || _inst._depthCopyFailed) return (0, 0);
        return _inst.CopyColorDepthNow();
    }

    private (uint, uint) CopyColorDepthNow()
    {
        if (_waterFbo == 0)
        {
            if (CopyDepthNow() == 0) return (0, 0); // makes the depth texture
            uint id;
            _waterColor = NewTex(_w, _h, _fp16 ? Rgba16F : R11G11B10F, Rgba, FloatT, Linear);
            _genFb(1, &id); _waterFbo = id;
            _bindFb(Fb, id);
            _fbTex(Fb, Color0, Tex2D, _waterColor, 0);
            _fbTex(Fb, DepthAtt, Tex2D, _depthCopyTex, 0);
            bool ok = _checkFb(Fb) == 0x8CD5;
            _bindTex(Tex2D, 0);
            if (!ok)
            {
                uint f = _waterFbo, t = _waterColor;
                _delFb(1, &f); _delTex(1, &t);
                _waterFbo = _waterColor = 0;
                _waterCopyFailed = true;
                Console.Error.WriteLine("WARNING: scene colour copy unavailable, water draws without refraction");
                RebindAfterOffscreen();
                return (0, 0);
            }
        }
        Rlgl.DrawRenderBatchActive();
        _bindFb(ReadFb, _samples > 0 ? _msFbo : _fbo);
        _bindFb(DrawFb, _waterFbo);
        _blit(0, 0, _w, _h, 0, 0, _w, _h, 0x4100, (uint)Nearest); // colour (resolved) + depth
        RebindAfterOffscreen();
        return (_waterColor, _depthCopyTex);
    }

    /// <summary>Resolves, blooms and composites the scene into the window (call right after EndMode3D).</summary>
    public static void EndScene()
    {
        if (!Active || _inst == null) return;
        Rlgl.DrawRenderBatchActive();
        _inst.Compose();
        Active = false;
    }

    private bool Prepare()
    {
        var (w, h) = PostFxMath.SceneSize(GameWindow.RenderWidth(), GameWindow.RenderHeight(), RenderScale);
        int samples = Msaa && _maxSamples >= 4 ? 4 : 0;
        if (w != _w || h != _h || samples != _samples || Fp16 != _fp16)
        {
            Release();
            _w = w; _h = h; _samples = samples; _fp16 = Fp16;
            bool ok = Build();
            if (!ok && samples > 0) { Release(); _samples = 0; ok = Build(); } // no MSAA float targets: FXAA
            if (!ok) { Release(); _w = _h = 0; return false; }
        }
        var biome = Atmosphere.Biome;
        if (_lutBiome != biome) BuildLut(biome);
        return true;
    }

    private bool Build()
    {
        uint id;
        int fmt = _fp16 ? Rgba16F : R11G11B10F;
        _color = NewTex(_w, _h, fmt, Rgba, FloatT, Linear);
        _genFb(1, &id); _fbo = id;
        _bindFb(Fb, _fbo);
        _fbTex(Fb, Color0, Tex2D, _color, 0);
        if (_samples == 0)
        {
            _genRb(1, &id); _depth = id; // the 3D pass draws here: it needs depth (the MSAA target has its own)
            _bindRb(Rb, _depth); _rbMs(Rb, 0, Depth24, _w, _h);
            _bindRb(Rb, 0);
            _fbRb(Fb, DepthAtt, Rb, _depth);
        }
        bool ok = _checkFb(Fb) == 0x8CD5;
        if (ok && _samples > 0)
        {
            _genRb(1, &id); _msColor = id;
            _bindRb(Rb, _msColor); _rbMs(Rb, _samples, (uint)fmt, _w, _h);
            _genRb(1, &id); _msDepth = id;
            _bindRb(Rb, _msDepth); _rbMs(Rb, _samples, Depth24, _w, _h);
            _bindRb(Rb, 0);
            _genFb(1, &id); _msFbo = id;
            _bindFb(Fb, _msFbo);
            _fbRb(Fb, Color0, Rb, _msColor);
            _fbRb(Fb, DepthAtt, Rb, _msDepth);
            ok = _checkFb(Fb) == 0x8CD5;
        }
        PostFxMath.BloomMipSizes(_w, _h, _mips);
        for (int i = 0; ok && i < _mips.Length; i++)
        {
            _mipTex[i] = NewTex(_mips[i].W, _mips[i].H, R11G11B10F, Rgb, FloatT, Linear);
            _genFb(1, &id); _mipFbo[i] = id;
            _bindFb(Fb, id);
            _fbTex(Fb, Color0, Tex2D, _mipTex[i], 0);
            ok = _checkFb(Fb) == 0x8CD5;
        }
        _bindFb(Fb, 0);
        _bindTex(Tex2D, 0);
        return ok;
    }

    private uint NewTex(int w, int h, int internalFmt, uint fmt, uint type, int filter)
    {
        uint t;
        _genTex(1, &t);
        _bindTex(Tex2D, t);
        _texImage(Tex2D, 0, internalFmt, w, h, 0, fmt, type, null);
        _texParam(Tex2D, MinF, filter); _texParam(Tex2D, MagF, filter);
        _texParam(Tex2D, WrapS, Clamp); _texParam(Tex2D, WrapT, Clamp);
        return t;
    }

    private void BuildLut(Biome biome)
    {
        _lutBiome = biome;
        _grade = PostFxMath.GradeFor(biome);
        const int n = PostFxMath.LutSize;
        var data = new byte[n * n * n * 3];
        PostFxMath.BuildLut(_grade, data);
        uint t = _lut;
        if (t == 0) _genTex(1, &t);
        _lut = t;
        _bindTex(Tex3D, t);
        fixed (byte* d = data) _texImage3D(Tex3D, 0, Rgb8, n, n, n, 0, Rgb, UByte, d);
        _texParam(Tex3D, MinF, Linear); _texParam(Tex3D, MagF, Linear);
        _texParam(Tex3D, WrapS, Clamp); _texParam(Tex3D, WrapT, Clamp); _texParam(Tex3D, WrapR, Clamp);
        _bindTex(Tex3D, 0);
    }

    private void Release()
    {
        uint z = 0;
        void Fbo(ref uint v) { if (v != 0) { uint x = v; _delFb(1, &x); v = 0; } }
        void Tex(ref uint v) { if (v != 0) { uint x = v; _delTex(1, &x); v = 0; } }
        void Rbo(ref uint v) { if (v != 0) { uint x = v; _delRb(1, &x); v = 0; } }
        Fbo(ref _msFbo); Fbo(ref _fbo); Rbo(ref _msColor); Rbo(ref _msDepth); Rbo(ref _depth); Tex(ref _color);
        Fbo(ref _depthCopyFbo); Tex(ref _depthCopyTex);
        Fbo(ref _waterFbo); Tex(ref _waterColor); // (V9)
        for (int i = 0; i < _mipFbo.Length; i++) { Fbo(ref _mipFbo[i]); Tex(ref _mipTex[i]); }
        _ = z;
    }

    private void Compose()
    {
        if (_samples > 0)
        {
            _bindFb(ReadFb, _msFbo);
            _bindFb(DrawFb, _fbo);
            _blit(0, 0, _w, _h, 0, 0, _w, _h, 0x4000, (uint)Nearest); // colour only: nothing reads the depth
        }
        FrameProfiler.Sub("postfx:resolve");
        Rlgl.DisableDepthTest();
        Rlgl.DisableBackfaceCulling();
        float exposure = _grade.Exposure;
        bool bloom = Bloom;
        if (bloom)
        {
            var pre = Shaders.BloomPrefilter;
            Pass(_mipFbo[0], _mips[0], pre, _color, _w, _h);
            pre.Set("exposure", exposure);
            pre.Set("threshold", BloomThreshold);
            Draw();
            var down = Shaders.BloomDown;
            for (int i = 1; i < _mips.Length; i++) { Pass(_mipFbo[i], _mips[i], down, _mipTex[i - 1], _mips[i - 1].W, _mips[i - 1].H); Draw(); }
            FrameProfiler.Sub("postfx:bloomdown");
            var up = Shaders.BloomUp;
            Draw2D.BeginBlend(Blend.Additive);
            for (int i = _mips.Length - 2; i >= 0; i--) { Pass(_mipFbo[i], _mips[i], up, _mipTex[i + 1], _mips[i + 1].W, _mips[i + 1].H); Draw(); }
            Draw2D.EndBlend();
            FrameProfiler.Sub("postfx:bloomup");
        }
        int sw = GameWindow.RenderWidth(), sh = GameWindow.RenderHeight();
        var c = Shaders.Composite;
        Pass(0, (sw, sh), c, _color, _w, _h);
        Bind(1, _mipTex[0]);
        Rlgl.ActiveTextureSlot(2);
        _bindTex(Tex3D, _lut);
        c.Set("bloomTex", 1); c.Set("lut", 2);
        c.Set("exposure", exposure);
        c.Set("bloomStrength", bloom ? BloomStrength : 0f);
        c.Set("useLut", Grading ? 1f : 0f);
        bool scaled = _w != sw || _h != sh;
        c.Set("useFxaa", Fxaa && _samples == 0 && !scaled ? 1f : 0f);
        c.Set("scaled", scaled ? 1f : 0f);
        c.Set("sharpen", Sharpen);
        c.Set("time", Atmosphere.Time);
        Draw();
        _bindTex(Tex3D, 0);
        for (int s = 2; s >= 0; s--) { Rlgl.ActiveTextureSlot(s); _bindTex(Tex2D, 0); }
        Rlgl.DisableShader();
        Rlgl.EnableBackfaceCulling();
        Rlgl.DisableFramebuffer();
        Rlgl.Viewport(0, 0, sw, sh);
    }

    /// <summary>Binds a target and its viewport, the program, and the source texture on slot 0 with its texel size.</summary>
    private void Pass(uint fbo, (int W, int H) size, ShaderProgram p, uint src, int srcW, int srcH)
    {
        _bindFb(Fb, fbo);
        Rlgl.Viewport(0, 0, size.W, size.H);
        p.Use();
        Bind(0, src);
        p.Set("src", 0);
        p.Set("texel", new Vector2(1f / srcW, 1f / srcH));
    }

    private void Bind(int slot, uint tex)
    {
        Rlgl.ActiveTextureSlot(slot);
        _bindTex(Tex2D, tex);
    }

    private void Draw()
    {
        Rlgl.EnableVertexArray(_vao);
        Rlgl.DrawVertexArray(0, 3);
        Rlgl.DisableVertexArray();
    }
}
