using System.Runtime.InteropServices;
using Raylib_cs;
using Rts.Platform;

namespace Rts.Client.Rendering;

/// <summary>
/// (R1) GPU memory by owner in a measured run. <see cref="DriverTimer"/> reports every texture, buffer and renderbuffer name the
/// driver hands out; <see cref="Claim"/> gives the names made since the last claim to an owner (the profiler does it at each
/// stage, the session after each renderer it builds); <see cref="Report"/> asks OpenGL for the size of all that still exist.
/// NOT counted: what raylib made before the wrappers (its default font and batch), the window's own buffers, shaders,
/// the driver's padding and staging copies. The kernel's figure for this process (fdinfo) includes them.
/// </summary>
public static unsafe class GpuMemory
{
    private static readonly List<(int Kind, uint Id)> _new = new();
    private static readonly Dictionary<(int Kind, uint Id), string> _owner = new();

    private const string Targets = "render targets";
    private static readonly HashSet<uint> _targets = new();

    internal static void Created(int kind, uint id)
    {
        _new.Add((kind, id));
        if (kind == 0) _targets.Remove(id); // a name given again
        _copy.Remove((kind, id));
    }

    /// <summary>The texture hangs on a framebuffer: a render target, whoever made it.</summary>
    internal static void IsTarget(uint id) { if (id != 0) _targets.Add(id); }

    private static readonly Dictionary<(int Kind, uint Id), long> _copy = new();

    /// <summary>The newest buffer was filled from CPU memory: raylib's UploadMesh, which keeps its arrays (<see cref="CpuMemory"/>).</summary>
    internal static void FilledFromCpu(long bytes) { if (_new.Count > 0 && _new[^1].Kind == 1) _copy[_new[^1]] = bytes; }

    /// <summary>CPU copies of the meshes that still exist, by owner.</summary>
    internal static string MeshCopies()
    {
        var isBuf = (delegate* unmanaged<uint, byte>)Fn("IsBuffer");
        if (!DriverTimer.Installed || isBuf == null) return "mesh copies: n/a";
        Claim("other");
        var sum = new Dictionary<string, long>();
        foreach (var (k, bytes) in _copy)
            if (isBuf(k.Id) != 0) sum[_owner[k]] = sum.GetValueOrDefault(_owner[k]) + bytes;
        return $"mesh copies: total={sum.Values.Sum() / 1048576.0:F1} " + string.Join(" ", sum.OrderByDescending(s => s.Value).Select(s => $"{s.Key}={s.Value / 1048576.0:F1}"));
    }

    public static void Claim(string owner)
    {
        if (_new.Count == 0) return;
        foreach (var k in _new) _owner[k] = owner;
        _new.Clear();
    }

    /// <summary>Owner of what a frame stage creates ("units:gather" = the units).</summary>
    public static string OwnerOf(string stage) => stage switch
    {
        _ when stage.StartsWith("units") || stage is "water+subs" => "units",
        _ when stage.StartsWith("terrain") || stage.StartsWith("water") || stage == "sky" => "ground+water",
        _ when stage.StartsWith("props") => "props",
        _ when stage.StartsWith("postfx") => "render targets",
        _ when stage.StartsWith("fx") || stage == "effects" => "effects",
        "fog" => "fog",
        _ => "interface",
    };

    private static nint Fn(string name) => NativeLibrary.TryLoad("raylib", typeof(Raylib).Assembly, null, out var lib) && NativeLibrary.TryGetExport(lib, "glad_gl" + name, out var v) ? *(nint*)v : 0;

    /// <summary>Driver, version and the limits the renderer meets.</summary>
    public static string DriverInfo()
    {
        var str = (delegate* unmanaged<uint, byte*>)Fn("GetString");
        var geti = (delegate* unmanaged<uint, int*, void>)Fn("GetIntegerv");
        if (str == null || geti == null) return "driver n/a";
        int I(uint e) { int v = 0; geti(e, &v); return v; }
        string S(uint e) => Marshal.PtrToStringUTF8((nint)str(e)) ?? "?";
        return $"{S(0x1F01)} | GL {S(0x1F02)} | texture units {I(0x8872)} (all stages {I(0x8B4D)}), max samples {I(0x8D57)}, array layers {I(0x88FF)}, texture side {I(0x0D33)}";
    }

    public static string Report()
    {
        var isTex = (delegate* unmanaged<uint, byte>)Fn("IsTexture");
        var isBuf = (delegate* unmanaged<uint, byte>)Fn("IsBuffer");
        var isRb = (delegate* unmanaged<uint, byte>)Fn("IsRenderbuffer");
        var bindBuf = (delegate* unmanaged<uint, uint, void>)Fn("BindBuffer");
        var bindTex = (delegate* unmanaged<uint, uint, void>)Fn("BindTexture");
        var bindRb = (delegate* unmanaged<uint, uint, void>)Fn("BindRenderbuffer");
        var bufSize = (delegate* unmanaged<uint, uint, long*, void>)Fn("GetBufferParameteri64v");
        var level = (delegate* unmanaged<uint, int, uint, int*, void>)Fn("GetTexLevelParameteriv");
        var rbPar = (delegate* unmanaged<uint, uint, int*, void>)Fn("GetRenderbufferParameteriv");
        var error = (delegate* unmanaged<uint>)Fn("GetError");
        if (!DriverTimer.Installed || isTex == null || isBuf == null || isRb == null || bufSize == null || level == null || rbPar == null || error == null) return "gpu memory MB: n/a";
        Claim("other");
        while (error() != 0) { }
        var sum = new Dictionary<string, (long Buf, long Tex)>();
        foreach (var ((kind, id), claimed) in _owner)
        {
            string owner = kind == 2 || kind == 0 && _targets.Contains(id) ? Targets : claimed;
            long b = 0, t = 0;
            if (kind == 1 && isBuf(id) != 0) { bindBuf(0x8F36, id); bufSize(0x8F36, 0x8764, &b); bindBuf(0x8F36, 0); }
            else if (kind == 0 && isTex(id) != 0) t = Texture(id);
            else if (kind == 2 && isRb(id) != 0)
            {
                bindRb(0x8D41, id);
                int P(uint e) { int v = 0; rbPar(0x8D41, e, &v); return v; }
                long bits = 0;
                for (uint e = 0x8D50; e <= 0x8D55; e++) bits += P(e);
                t = (long)P(0x8D42) * P(0x8D43) * bits / 8 * Math.Max(1, P(0x8CAB));
                bindRb(0x8D41, 0);
            }
            sum.TryGetValue(owner, out var s);
            sum[owner] = (s.Buf + b, s.Tex + t);
        }
        long all = sum.Values.Sum(s => s.Buf + s.Tex);
        return $"gpu memory MB (buffers+textures): total={all / 1048576.0:F1} " + string.Join(" ", sum.OrderByDescending(s => s.Value.Buf + s.Value.Tex)
            .Select(s => $"{s.Key.Replace(' ', '-')}={s.Value.Buf / 1048576.0:F1}+{s.Value.Tex / 1048576.0:F1}")) + " | " + Kernel();

        long Texture(uint id)
        {
            foreach (uint target in (ReadOnlySpan<uint>)[0x0DE1, 0x8C1A, 0x8513, 0x806F, 0x9100]) // 2D, 2D array, cube, 3D, multisample
            {
                bindTex(target, id);
                if (error() != 0) continue; // made for another target
                uint q = target == 0x8513 ? 0x8515u : target;
                long bytes = 0;
                for (int l = 0; l < 16; l++)
                {
                    int G(uint e) { int v = 0; level(q, l, e, &v); return v; }
                    long texels = (long)G(0x1000) * G(0x1001) * Math.Max(1, G(0x8071));
                    if (texels == 0) break;
                    if (G(0x86A1) != 0) bytes += G(0x86A0);
                    else
                    {
                        long bits = G(0x805C) + G(0x805D) + G(0x805E) + G(0x805F) + G(0x884A) + G(0x88F1) + G(0x8C3F);
                        bytes += texels * bits / 8 * Math.Max(1, G(0x9106));
                    }
                    if (target == 0x9100) break;
                }
                bindTex(target, 0);
                while (error() != 0) { }
                return bytes * (target == 0x8513 ? 6 : 1);
            }
            return 0;
        }
    }

    /// <summary>What the kernel counts for this process (amdgpu: /proc/self/fdinfo), or that it does not say.</summary>
    private static string Kernel()
    {
        long vram = 0, gtt = 0;
        var seen = new HashSet<string>();
        if (Directory.Exists("/proc/self/fdinfo"))
            foreach (var f in Directory.GetFiles("/proc/self/fdinfo"))
                try
                {
                    var lines = File.ReadAllLines(f);
                    long Kb(string key) => lines.FirstOrDefault(l => l.StartsWith(key)) is string s && long.TryParse(s[key.Length..].Replace("KiB", "").Trim(), out long v) ? v : 0;
                    if (lines.FirstOrDefault(l => l.StartsWith("drm-client-id:")) is not string client || !seen.Add(client)) continue;
                    vram += Kb("drm-memory-vram:");
                    gtt += Kb("drm-memory-gtt:");
                }
                catch (IOException) { }
        return seen.Count == 0 ? "kernel: n/a" : $"kernel: vram={vram / 1024} gtt={gtt / 1024}";
    }
}
