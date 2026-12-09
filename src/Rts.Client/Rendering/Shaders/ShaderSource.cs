using System.Text;

namespace Rts.Client.Rendering;

/// <summary>
/// (V1) Tiny <c>#include</c>-style assembly of GLSL sources: <c>#version 330</c> goes first (any <c>#version</c> line of
/// the source or of a chunk is dropped), each <c>#include name</c> line is replaced by the registered chunk of that
/// name (chunks may include chunks), and a chunk is pasted at most once per shader. Pure string work (no GL), so the
/// client tests check it. Add a shared chunk to <see cref="Chunks"/> with a lower-case name.
/// </summary>
public static class ShaderSource
{
    public const string Version = "#version 330";
    private const int MaxDepth = 8;

    /// <summary>Shared GLSL chunks by include name (all compile-time constants, so no static init order issue).</summary>
    private static readonly Dictionary<string, string> Chunks = new()
    {
        ["common"] = Shaders.CommonFs,
        ["shadow"] = Shaders.ShadowFs,
        ["fogofwar"] = Shaders.FogOfWarFs,
        ["terrainshadow"] = TerrainRenderer.SelfShadowFs,
        ["skylight"] = Shaders.SkyLightFs, // (V3) Shaders.Lit.cs
        ["lights"] = Shaders.LightsFs, // (V7) Shaders.Lights.cs
        ["watersky"] = Shaders.WaterSkyFs, // (V9) Shaders.Water.cs
    };

    public static IEnumerable<string> ChunkNames => Chunks.Keys.Order(StringComparer.Ordinal);

    public static string Chunk(string name) => Chunks[name];

    /// <summary>The source with <c>#version 330</c> first and every include resolved.</summary>
    public static string Assemble(string source)
    {
        var sb = new StringBuilder(source.Length + 2048).Append(Version).Append('\n');
        Append(sb, source, new HashSet<string>(StringComparer.Ordinal), 0);
        return sb.ToString();
    }

    private static void Append(StringBuilder sb, string src, HashSet<string> seen, int depth)
    {
        if (depth > MaxDepth) throw new ArgumentException("shader includes nested deeper than " + MaxDepth);
        foreach (var raw in src.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var t = line.TrimStart();
            if (t.StartsWith("#version", StringComparison.Ordinal)) continue;
            if (t.StartsWith("#include", StringComparison.Ordinal))
            {
                string name = t[8..].Trim().Trim('"', '<', '>');
                if (!Chunks.TryGetValue(name, out var chunk)) throw new ArgumentException($"unknown shader include '{name}'");
                if (seen.Add(name)) Append(sb, chunk, seen, depth + 1);
                continue;
            }
            sb.Append(line).Append('\n');
        }
    }
}
