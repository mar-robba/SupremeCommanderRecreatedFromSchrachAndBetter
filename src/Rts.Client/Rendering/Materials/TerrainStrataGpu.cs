using System.Diagnostics;
using System.Runtime.InteropServices;
using Raylib_cs;
using Rts.Sim.Map;

namespace Rts.Client.Rendering.Materials;

/// <summary>
/// (V2) The generated strata of <see cref="TerrainTextures"/> on the GPU: two GL_TEXTURE_2D_ARRAYs (8 layers of 512²
/// RGBA8 with mipmaps, trilinear + anisotropic, repeat): <see cref="SlotA"/> = albedo + height, <see cref="SlotB"/> =
/// normal + roughness (raw GL through raylib's glad pointers, as <see cref="DetailTextures"/> / <see cref="PostFx"/>).
/// One set per biome, generated on first use (the generation time is printed: budget 400 ms) and kept until the biome
/// changes. <see cref="Mean"/> = the layers' mean colours for the far colour bake.
/// </summary>
public sealed unsafe class TerrainStrataGpu
{
    public const int SlotA = 9, SlotB = 10;
    private const uint Tex2DArray = 0x8C1A;

    private static TerrainStrataGpu? _inst;
    private static bool _glTried;
    private static delegate* unmanaged<int, uint*, void> _genTex, _delTex;
    private static delegate* unmanaged<uint, uint, void> _bindTex;
    private static delegate* unmanaged<uint, int, int, int, int, int, int, uint, uint, void*, void> _texImage3D;
    private static delegate* unmanaged<uint, uint, int, void> _texParam;
    private static delegate* unmanaged<uint, uint, float, void> _texParamF;
    private static delegate* unmanaged<uint, void> _genMipmap;

    public Biome Biome { get; }
    public System.Numerics.Vector3[] Mean { get; }
    private readonly float[][][] _small = new float[3][][];
    public static double LastGenerateMs { get; private set; }
    private uint _texA, _texB;

    private TerrainStrataGpu(Biome biome, StrataSet set)
    {
        Biome = biome;
        Mean = set.Mean;
        for (int i = 0; i < _small.Length; i++) _small[i] = TerrainStrataRules.Downsample(set, 8 << i);
        _texA = Upload(set.AlbedoHeight, set.Size, set.Layers);
        _texB = Upload(set.NormalRough, set.Size, set.Layers);
    }

    private static bool InitGl()
    {
        if (_glTried) return _genTex != null;
        _glTried = true;
        if (!NativeLibrary.TryLoad("raylib", typeof(Raylib).Assembly, null, out var lib)) return false;
        nint Fn(string name) => NativeLibrary.TryGetExport(lib, "glad_" + name, out var v) ? *(nint*)v : 0;
        nint[] p = [Fn("glGenTextures"), Fn("glBindTexture"), Fn("glTexImage3D"), Fn("glTexParameteri"), Fn("glTexParameterf"),
            Fn("glGenerateMipmap"), Fn("glDeleteTextures")];
        if (Array.IndexOf(p, (nint)0) >= 0) return false;
        _genTex = (delegate* unmanaged<int, uint*, void>)p[0];
        _bindTex = (delegate* unmanaged<uint, uint, void>)p[1];
        _texImage3D = (delegate* unmanaged<uint, int, int, int, int, int, int, uint, uint, void*, void>)p[2];
        _texParam = (delegate* unmanaged<uint, uint, int, void>)p[3];
        _texParamF = (delegate* unmanaged<uint, uint, float, void>)p[4];
        _genMipmap = (delegate* unmanaged<uint, void>)p[5];
        _delTex = (delegate* unmanaged<int, uint*, void>)p[6];
        return true;
    }

    private static uint Upload(byte[] data, int size, int layers)
    {
        uint tex;
        _genTex(1, &tex);
        Rlgl.ActiveTextureSlot(SlotA);
        _bindTex(Tex2DArray, tex);
        fixed (byte* d = data)
            _texImage3D(Tex2DArray, 0, 0x8058 /* RGBA8 */, size, size, layers, 0, 0x1908 /* RGBA */, 0x1401 /* UNSIGNED_BYTE */, d);
        _genMipmap(Tex2DArray);
        _texParam(Tex2DArray, 0x2801, 0x2703); // MIN_FILTER = LINEAR_MIPMAP_LINEAR
        _texParam(Tex2DArray, 0x2800, 0x2601); // MAG_FILTER = LINEAR
        _texParam(Tex2DArray, 0x2802, 0x2901); // WRAP_S = REPEAT
        _texParam(Tex2DArray, 0x2803, 0x2901); // WRAP_T = REPEAT
        _texParamF(Tex2DArray, 0x84FE, 8f);    // MAX_ANISOTROPY
        _bindTex(Tex2DArray, 0);
        Rlgl.ActiveTextureSlot(0);
        return tex;
    }

    /// <summary>The strata of <paramref name="biome"/> (generated and uploaded on the first call for that biome), or
    /// null without the GL entry points.</summary>
    public static TerrainStrataGpu? For(Biome biome, BiomePalette pal)
    {
        if (_inst != null && _inst.Biome == biome) return _inst;
        if (!InitGl()) return null;
        var sw = Stopwatch.StartNew();
        var set = TerrainTextures.Generate(biome, pal);
        double gen = sw.Elapsed.TotalMilliseconds;
        _inst?.Release();
        _inst = new TerrainStrataGpu(biome, set);
        LastGenerateMs = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"terrain strata: {biome} {set.Layers}x{set.Size}² generated in {gen:F0} ms, uploaded at {LastGenerateMs:F0} ms");
        return _inst;
    }

    /// <summary>The strata box-filtered to n² (8, 16 or 32) per layer, for the far colour bake.</summary>
    public float[][] Small(int n) => _small[n >= 32 ? 2 : n >= 16 ? 1 : 0];

    /// <summary>Binds both arrays on <see cref="SlotA"/> / <see cref="SlotB"/> and sets the samplers strataA / strataB.</summary>
    public void Bind(ShaderProgram p)
    {
        Rlgl.ActiveTextureSlot(SlotA);
        _bindTex(Tex2DArray, _texA);
        Rlgl.ActiveTextureSlot(SlotB);
        _bindTex(Tex2DArray, _texB);
        Rlgl.ActiveTextureSlot(0);
        p.Set("strataA", SlotA);
        p.Set("strataB", SlotB);
    }

    private void Release()
    {
        uint a = _texA, b = _texB;
        if (a != 0) _delTex(1, &a);
        if (b != 0) _delTex(1, &b);
        _texA = _texB = 0;
    }
}
