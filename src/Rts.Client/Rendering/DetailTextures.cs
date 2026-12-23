using System.Runtime.InteropServices;
using System.Text.Json;
using Raylib_cs;
using Rts.Platform;
using Rts.Sim.Data;

namespace Rts.Client.Rendering;

/// <summary>
/// (Owner session 2026-11-17) The layers of the unit detail atlas, read from <c>data/textures/units/detail.json</c>
/// (written by <c>tools/art/build_detail_atlas.py</c>). Pure (no GL): models resolve skins by layer name at build
/// time, also in tests. No atlas = no layers, every skin resolves to none and models stay plain vertex colour.
/// </summary>
public static class DetailLayers
{
    /// <summary>A layer: its index in the atlas, name, class, what its alpha channel holds ("wear", "emissive",
    /// "decal" or "none") and the suggested tile size in world units.</summary>
    public sealed record Layer(int Index, string Name, string Class, string Alpha, float TileWorld);

    private static Layer[]? _layers;

    public static string Dir => Path.Combine(DataPaths.FindDataRoot(), "textures", "units");
    public static string AtlasPath => Path.Combine(Dir, "detail.png");

    public static IReadOnlyList<Layer> All => _layers ??= Load(Path.Combine(Dir, "detail.json"));

    /// <summary>Layer index + 1 of the named layer (the value a <see cref="Skin"/> stores), 0 when absent.</summary>
    public static int Index(string name)
    {
        var map = _byName ??= All.GroupBy(l => l.Name).ToDictionary(g => g.Key, g => g.First().Index + 1);
        return map.TryGetValue(name, out int i) ? i : 0;
    }

    private static Dictionary<string, int>? _byName;

    /// <summary>Bump depth of a layer (world units for the full height range) by its class: deep for panels, grilles,
    /// tread, hex cells and tracks, shallow for grain, grime and paint, none for decals and circuit traces (their
    /// height channel is nearly flat; the library agent measured the spread per layer).</summary>
    public static float BumpDepth(Layer l) => l.Alpha == "decal" ? 0f : l.Class switch
    {
        "panels_large" or "panels_angular" or "panels_fine" or "vents_grilles" or "deck_tread" or "track_links" => 0.03f,
        "hex_tech" => l.Alpha == "emissive" && l.Name.Contains("circuit") ? 0.004f : 0.025f,
        "paint_wear" => 0.012f,
        _ => 0.006f,
    };

    /// <summary>Shader mode of a layer's alpha: 0 none, 1 wear, 2 emissive, 3 decal (cut out where alpha &lt; 0.5).</summary>
    public static int Mode(Layer l) => l.Alpha switch { "wear" => 1, "emissive" => 2, "decal" => 3, _ => 0 };

    public static Layer[] Load(string jsonPath)
    {
        if (!File.Exists(jsonPath)) return [];
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("layers", out var arr)) root = arr;
            var list = new List<Layer>();
            foreach (var e in root.EnumerateArray())
            {
                string Str(string k, string d) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? d : d;
                float Num(string k, float d) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : d;
                list.Add(new Layer((int)Num("index", list.Count), Str("name", ""), Str("class", ""), Str("alpha", "none"), Num("tileWorld", 2f)));
            }
            return list.ToArray();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            Console.Error.WriteLine($"detail atlas: bad {jsonPath}: {ex.Message}");
            return [];
        }
    }
}

/// <summary>
/// (Owner session 2026-11-17) The unit detail atlas on the GPU: <c>detail.png</c> (layers of 512 x 512 stacked
/// vertically, RGBA = albedo detail, height, cavity, mask) as one GL_TEXTURE_2D_ARRAY with mipmaps and anisotropic
/// filtering, bound on <see cref="TextureSlot"/> for the unit shader (raw GL through raylib's glad pointers, like
/// <see cref="PostFx"/>). <see cref="Enabled"/> = <c>--detail on|off</c>.
/// </summary>
public sealed unsafe class DetailTextures
{
    public const int TextureSlot = 8;
    private const uint Tex2DArray = 0x8C1A;

    /// <summary>Detail textures on unit models (CLI <c>--detail off</c> turns them off, e.g. for comparisons).</summary>
    public static bool Enabled = true;

    private static DetailTextures? _inst;
    private static bool _tried;

    private readonly delegate* unmanaged<int, uint*, void> _genTex;
    private readonly delegate* unmanaged<uint, uint, void> _bindTex;
    private readonly delegate* unmanaged<uint, int, int, int, int, int, int, uint, uint, void*, void> _texImage3D;
    private readonly delegate* unmanaged<uint, uint, int, void> _texParam;
    private readonly delegate* unmanaged<uint, uint, float, void> _texParamF;
    private readonly delegate* unmanaged<uint, void> _genMipmap;
    private uint _tex;
    /// <summary>Layers the shader's per-layer uniform arrays hold (the atlas builder's cap).</summary>
    public const int MaxLayers = 32;

    private readonly float[] _modes = new float[MaxLayers], _bump = new float[MaxLayers], _rivet = new float[MaxLayers];
    private float _wearLayer = -1, _grimeLayer = -1;

    public int Layers { get; private set; }

    private DetailTextures()
    {
        if (!NativeLibrary.TryLoad("raylib", typeof(Raylib).Assembly, null, out var lib)) return;
        nint Fn(string name) => NativeLibrary.TryGetExport(lib, "glad_" + name, out var v) ? *(nint*)v : 0;
        nint[] p = [Fn("glGenTextures"), Fn("glBindTexture"), Fn("glTexImage3D"), Fn("glTexParameteri"), Fn("glTexParameterf"), Fn("glGenerateMipmap")];
        if (Array.IndexOf(p, (nint)0) >= 0) return;
        _genTex = (delegate* unmanaged<int, uint*, void>)p[0];
        _bindTex = (delegate* unmanaged<uint, uint, void>)p[1];
        _texImage3D = (delegate* unmanaged<uint, int, int, int, int, int, int, uint, uint, void*, void>)p[2];
        _texParam = (delegate* unmanaged<uint, uint, int, void>)p[3];
        _texParamF = (delegate* unmanaged<uint, uint, float, void>)p[4];
        _genMipmap = (delegate* unmanaged<uint, void>)p[5];
        Load();
    }

    private void Load()
    {
        var layers = DetailLayers.All;
        string path = DetailLayers.AtlasPath;
        if (layers.Count == 0 || !File.Exists(path)) return;
        var img = Raylib.LoadImage(path);
        if (img.Width <= 0 || img.Height < img.Width) { Raylib.UnloadImage(img); return; }
        Raylib.ImageFormat(ref img, PixelFormat.UncompressedR8G8B8A8);
        int size = img.Width, n = img.Height / img.Width;
        uint tex;
        _genTex(1, &tex);
        Rlgl.ActiveTextureSlot(TextureSlot);
        _bindTex(Tex2DArray, tex);
        _texImage3D(Tex2DArray, 0, 0x8058 /* RGBA8 */, size, size, n, 0, 0x1908 /* RGBA */, 0x1401 /* UNSIGNED_BYTE */, img.Data);
        _genMipmap(Tex2DArray);
        _texParam(Tex2DArray, 0x2801, 0x2703); // MIN_FILTER = LINEAR_MIPMAP_LINEAR
        _texParam(Tex2DArray, 0x2800, 0x2601); // MAG_FILTER = LINEAR
        _texParam(Tex2DArray, 0x2802, 0x2901); // WRAP_S = REPEAT
        _texParam(Tex2DArray, 0x2803, 0x2901); // WRAP_T = REPEAT
        _texParamF(Tex2DArray, 0x84FE, 8f);    // MAX_ANISOTROPY (core in 4.6, an extension everywhere else)
        _bindTex(Tex2DArray, 0);
        Rlgl.ActiveTextureSlot(0);
        Raylib.UnloadImage(img);
        _tex = tex;
        Layers = n;
        foreach (var l in layers)
        {
            if ((uint)l.Index >= MaxLayers) continue;
            _modes[l.Index] = DetailLayers.Mode(l);
            _bump[l.Index] = DetailLayers.BumpDepth(l);
            _rivet[l.Index] = l.Class == "panels_large" ? 1f : 0f;
            if (l.Class == "paint_wear" && _wearLayer < 0) _wearLayer = l.Index;
            if (l.Class == "grime_streaks" && _grimeLayer < 0) _grimeLayer = l.Index;
        }
        Console.WriteLine($"detail atlas: {n} layers of {size} px");
    }

    /// <summary>Binds the atlas for the unit shader and sets its uniforms (detailTex always gets its own slot, so
    /// the sampler array never shares a unit with a 2D sampler).</summary>
    public static void Bind(ShaderProgram p)
    {
        if (!_tried) { _tried = true; _inst = new DetailTextures(); }
        var d = _inst;
        bool on = Enabled && d != null && d._tex != 0;
        p.Set("detailTex", TextureSlot);
        p.Set("detailOn", on ? 1f : 0f);
        if (!on) return;
        Rlgl.ActiveTextureSlot(TextureSlot);
        d!._bindTex(Tex2DArray, d._tex);
        Rlgl.ActiveTextureSlot(0);
        SetArray(p, "layerMode[0]", d._modes);
        SetArray(p, "layerBump[0]", d._bump);
        SetArray(p, "layerRivet[0]", d._rivet);
        p.Set("wearLayer", d._wearLayer);
        p.Set("grimeLayer", d._grimeLayer);
    }

    private static void SetArray(ShaderProgram p, string name, float[] values)
    {
        int loc = p.Loc(name);
        if (loc >= 0) Raylib.SetShaderValueV(p.Shader, loc, values, ShaderUniformDataType.Float, values.Length);
    }
}
