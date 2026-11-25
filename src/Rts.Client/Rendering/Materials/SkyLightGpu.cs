using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;

namespace Rts.Client.Rendering.Materials;

/// <summary>
/// (V3) GL side of <see cref="SkyLight"/>: the current biome's SH9 coefficients and prefiltered sky cube (RGBA16F,
/// <see cref="SkyLight.CubeLevels"/> mips, its own texture slot), rebuilt when <see cref="Atmosphere"/>'s sun or
/// ambients change (a biome switch), and the uniforms of the <c>skylight</c> shader chunk
/// (<see cref="Shaders.SkyLightFs"/>), set by <see cref="Atmosphere.Apply"/> on every world shader. The cube sampler
/// always gets <see cref="TextureSlot"/> (never shares a unit with a 2D sampler).
/// </summary>
public static unsafe class SkyLightGpu
{
    public const int TextureSlot = 11;
    private const uint TexCube = 0x8513, CubePosX = 0x8515;

    private static SkyParams? _params;
    private static readonly float[] _sh = new float[27];
    private static uint _tex;
    private static bool _glTried, _glOk;
    private static delegate* unmanaged<int, uint*, void> _genTex;
    private static delegate* unmanaged<uint, uint, void> _bindTex;
    private static delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> _texImage2D;
    private static delegate* unmanaged<uint, uint, int, void> _texParam;

    private static void Refresh()
    {
        var p = new SkyParams(Atmosphere.SunDir, Atmosphere.SunColor, Atmosphere.SkyAmbient, Atmosphere.GroundAmbient);
        if (_params == p) return;
        _params = p;
        var irr = SkyLight.Irradiance(p);
        for (int k = 0; k < 9; k++) { _sh[3 * k] = irr[k].X; _sh[3 * k + 1] = irr[k].Y; _sh[3 * k + 2] = irr[k].Z; }
        Upload(SkyLight.BuildCube(p, irr));
    }

    private static void Upload(float[] data)
    {
        if (!_glTried)
        {
            _glTried = true;
            if (NativeLibrary.TryLoad("raylib", typeof(Raylib).Assembly, null, out var lib))
            {
                nint Fn(string name) => NativeLibrary.TryGetExport(lib, "glad_" + name, out var v) ? *(nint*)v : 0;
                nint[] f = [Fn("glGenTextures"), Fn("glBindTexture"), Fn("glTexImage2D"), Fn("glTexParameteri")];
                if (Array.IndexOf(f, (nint)0) < 0)
                {
                    _genTex = (delegate* unmanaged<int, uint*, void>)f[0];
                    _bindTex = (delegate* unmanaged<uint, uint, void>)f[1];
                    _texImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)f[2];
                    _texParam = (delegate* unmanaged<uint, uint, int, void>)f[3];
                    _glOk = true;
                }
            }
        }
        if (!_glOk) return;
        uint tex = _tex;
        if (tex == 0) _genTex(1, &tex);
        Rlgl.ActiveTextureSlot(TextureSlot);
        _bindTex(TexCube, tex);
        fixed (float* d = data)
        {
            int o = 0;
            for (int lv = 0; lv < SkyLight.CubeLevels; lv++)
            {
                int s = SkyLight.CubeSize >> lv;
                for (int face = 0; face < 6; face++)
                {
                    _texImage2D(CubePosX + (uint)face, lv, 0x881A /* RGBA16F */, s, s, 0, 0x1908 /* RGBA */, 0x1406 /* FLOAT */, d + o);
                    o += s * s * 4;
                }
            }
        }
        _texParam(TexCube, 0x2801, 0x2703); // MIN_FILTER = LINEAR_MIPMAP_LINEAR
        _texParam(TexCube, 0x2800, 0x2601); // MAG_FILTER = LINEAR
        _texParam(TexCube, 0x2802, 0x812F); // WRAP_S = CLAMP_TO_EDGE
        _texParam(TexCube, 0x2803, 0x812F); // WRAP_T
        _texParam(TexCube, 0x8072, 0x812F); // WRAP_R
        _texParam(TexCube, 0x813D, SkyLight.CubeLevels - 1); // MAX_LEVEL
        _bindTex(TexCube, 0);
        Rlgl.ActiveTextureSlot(0);
        _tex = tex;
    }

    /// <summary>Sets the sky-light uniforms of a shader that includes the <c>skylight</c> chunk (no-op otherwise).</summary>
    public static void Apply(ShaderProgram p)
    {
        int loc = p.Loc("skySh[0]");
        if (loc < 0) return;
        Refresh();
        Raylib.SetShaderValueV(p.Shader, loc, _sh, ShaderUniformDataType.Vec3, 9);
        p.Set("skyCube", TextureSlot);
        p.Set("skyCubeOn", _tex != 0 ? 1f : 0f);
        p.Set("skyLightOn", UnitRenderer.MaterialsOn ? 1f : 0f);
        if (_tex == 0) return;
        Rlgl.ActiveTextureSlot(TextureSlot);
        _bindTex(TexCube, _tex);
        Rlgl.ActiveTextureSlot(0);
    }
}
