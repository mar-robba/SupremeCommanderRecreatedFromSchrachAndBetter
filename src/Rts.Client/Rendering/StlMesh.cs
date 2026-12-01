using System.Numerics;
using Rts.Sim.Data;

namespace Rts.Client.Rendering;

/// <summary>
/// (Owner session 2026-12-01) Reads a binary STL file (a mesh the owner supplies, e.g. <c>data/models/fatboy.stl</c>):
/// triangles only, no colours. Converted from STL's Z-up to the model frame (x right, y up, z forward), centred on x/z,
/// standing on y = 0, uniformly scaled so its length (model z) is <c>length</c>, optionally turned 180° (front = the
/// file's -Y end). Cached per file and arguments; read once per process.
/// </summary>
public static class StlMesh
{
    private static readonly Dictionary<string, Vector3[]> Cache = new();

    /// <summary>Path of a model file under <c>data/models/</c>.</summary>
    public static string PathOf(string name) => Path.Combine(DataPaths.FindDataRoot(), "models", name);

    /// <summary>Triangle corners (3 per triangle, in the file's winding = counter-clockwise seen from outside).</summary>
    public static Vector3[] Load(string path, float length, bool frontIsMinusY)
    {
        string key = $"{path}|{length}|{frontIsMinusY}";
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var hit)) return hit;
            var raw = ReadBinary(File.ReadAllBytes(path));
            var min = new Vector3(float.MaxValue); var max = new Vector3(float.MinValue);
            foreach (var p in raw) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            var c = 0.5f * (min + max);
            float s = length / MathF.Max(max.Y - min.Y, 1e-6f);
            float dir = frontIsMinusY ? -1f : 1f;
            var v = new Vector3[raw.Length];
            for (int i = 0; i < raw.Length; i++)
            {
                var p = raw[i];
                // STL (x, y forward, z up) -> model (x = up x forward, y up, z forward): (x, y, z) -> (-x, z, y), a rotation
                // (winding kept); the 180° turn flips x and z.
                v[i] = new Vector3(-dir * (p.X - c.X) * s, (p.Z - min.Z) * s, dir * (p.Y - c.Y) * s);
            }
            Cache[key] = v;
            return v;
        }
    }

    /// <summary>Corners of a binary STL (header 80 bytes, count, 50 bytes per triangle).</summary>
    public static Vector3[] ReadBinary(ReadOnlySpan<byte> d)
    {
        if (d.Length < 84) throw new InvalidDataException("STL too short");
        int n = BitConverter.ToInt32(d.Slice(80, 4));
        if (n < 0 || 84L + 50L * n > d.Length) throw new InvalidDataException("not a binary STL (ASCII STL is not supported)");
        var v = new Vector3[n * 3];
        for (int t = 0; t < n; t++)
        {
            int o = 84 + 50 * t + 12;
            for (int k = 0; k < 3; k++, o += 12)
                v[3 * t + k] = new Vector3(BitConverter.ToSingle(d.Slice(o, 4)), BitConverter.ToSingle(d.Slice(o + 4, 4)), BitConverter.ToSingle(d.Slice(o + 8, 4)));
        }
        return v;
    }
}
