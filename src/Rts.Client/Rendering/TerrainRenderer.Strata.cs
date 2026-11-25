using System.Diagnostics;
using System.Numerics;
using Raylib_cs;
using Rts.Client.Rendering.Materials;

namespace Rts.Client.Rendering;

/// <summary>
/// (V2) Terrain strata: the GPU side of <see cref="TerrainStrataRules"/>. Built once per renderer, the first time the
/// strata path draws (Low never pays it): the biome's strata arrays (<see cref="TerrainStrataGpu"/>, slots 9 / 10), the
/// two weight textures of the height vertices (<see cref="SlotW1"/> / <see cref="SlotW2"/>: 7 masks + slope), the
/// macro breakup mask (<see cref="MacroSize"/>², <see cref="SlotMacro"/>) and the far LOD colour of the whole map
/// (<see cref="SlotFar"/>, 1-4 texels per unit, mipmapped). The geometry (LOD chunks) is unchanged and carries no strata
/// data, so another terrain mesh can reuse all of it.
/// </summary>
public sealed unsafe partial class TerrainRenderer
{
    public const int SlotW1 = 11, SlotW2 = 12, SlotMacro = 13, SlotFar = 14;
    public const int MacroSize = 1025;

    /// <summary>Strata level of the graphics preset (GraphicsSettings.Apply): 0 = off (Low: the pre-V2 shader and cost),
    /// 1 = on without triplanar cliffs and a shorter near range (Medium), 2 = full (High / Ultra).</summary>
    public static int StrataLevel = 2;
    /// <summary>CLI <c>--strata on|off</c> (wins over the preset).</summary>
    public static bool? StrataCli;
    public static int StrataActiveLevel => StrataCli is bool b ? (b ? 2 : 0) : StrataLevel;
    /// <summary>Near path end (world units from the camera) per level; the far colour fades in over its last 40 %.</summary>
    public static float StrataNearDistance(int level) => level >= 2 ? 320f : 220f;
    public static double LastStrataBuildMs { get; private set; }

    private Texture2D _strataW1, _strataW2, _strataMacro, _strataFar;
    private bool _strataBuilt, _strataOk;

    private void BuildStrata()
    {
        _strataBuilt = true;
        var sw = Stopwatch.StartNew();
        var gpu = TerrainStrataGpu.For(Biome, Palette);
        if (gpu == null) return;
        double texMs = sw.Elapsed.TotalMilliseconds;
        int vw = _t.Width + 1, vh = _t.Height + 1;
        uint seed = TerrainTextures.Seed(Biome, 99);
        var (a, b) = TerrainStrataRules.Weights(_t.Heights, vw, vh, _waterLevel, seed);
        var macro = TerrainStrataRules.Macro(MacroSize, _t.Width, _t.Height, seed);
        int tpu = Math.Clamp(2048 / Math.Max(_t.Width, _t.Height), 1, 4);
        var far = TerrainStrataRules.FarBake(a, b, vw, vh, macro, MacroSize, gpu.Small(8 * tpu), 8 * tpu, tpu, out int fw, out int fh);
        double cpuMs = sw.Elapsed.TotalMilliseconds - texMs;
        _strataW1 = Upload(a, vw, vh, false);
        _strataW2 = Upload(b, vw, vh, false);
        _strataMacro = Upload(macro, MacroSize, MacroSize, false);
        _strataFar = Upload(far, fw, fh, true);
        _strataOk = true;
        LastStrataBuildMs = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"terrain strata: textures {texMs:F0} ms, weights {vw}x{vh} + macro {MacroSize}² + far {fw}x{fh} {cpuMs:F0} ms, total {LastStrataBuildMs:F0} ms");
    }

    private static Texture2D Upload(byte[] rgba, int w, int h, bool mips)
    {
        Texture2D tex;
        fixed (byte* d = rgba)
        {
            var img = new Image { Data = d, Width = w, Height = h, Mipmaps = 1, Format = PixelFormat.UncompressedR8G8B8A8 };
            tex = Raylib.LoadTextureFromImage(img);
        }
        if (mips) Raylib.GenTextureMipmaps(ref tex);
        Raylib.SetTextureFilter(tex, mips ? TextureFilter.Trilinear : TextureFilter.Bilinear);
        Raylib.SetTextureWrap(tex, TextureWrap.Clamp);
        return tex;
    }

    /// <summary>The strata path is drawable (built on first use; false without the GL entry points).</summary>
    private bool StrataReady()
    {
        if (!_strataBuilt) BuildStrata();
        return _strataOk;
    }

    private void BindStrata(ShaderProgram sp, int level)
    {
        TerrainStrataGpu.For(Biome, Palette)?.Bind(sp); // the same set unless another biome's renderer replaced it
        BindTex(sp, "strataW1", SlotW1, _strataW1);
        BindTex(sp, "strataW2", SlotW2, _strataW2);
        BindTex(sp, "strataMacro", SlotMacro, _strataMacro);
        BindTex(sp, "strataFar", SlotFar, _strataFar);
        sp.Set("strataWScale", new Vector2(1f / (_t.Width + 1), 1f / (_t.Height + 1)));
        sp.Set("strataNear", StrataNearDistance(level));
        sp.Set("strataTri", level >= 2 ? 1f : 0f);
        sp.Set("bShoreGlow", Palette.ShoreGlow);
    }

    private static void BindTex(ShaderProgram sp, string name, int slot, Texture2D tex)
    {
        Rlgl.ActiveTextureSlot(slot);
        Rlgl.EnableTexture(tex.Id);
        Rlgl.ActiveTextureSlot(0);
        sp.Set(name, slot);
    }

    private void DisposeStrata()
    {
        if (!_strataOk) return;
        Raylib.UnloadTexture(_strataW1);
        Raylib.UnloadTexture(_strataW2);
        Raylib.UnloadTexture(_strataMacro);
        Raylib.UnloadTexture(_strataFar);
        _strataOk = false;
    }
}
