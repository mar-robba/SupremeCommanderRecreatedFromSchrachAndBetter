using System.Globalization;
using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G1) A pad of a <see cref="CadBelt"/>: the pieces that make it, its arc length on the closed path (mm) and
/// where it was modelled: the point of the path and the direction of travel there (radians).</summary>
public sealed record CadPad(int[] Pieces, float S, float X0, float Z0, float Angle);

/// <summary>
/// (Track C, G1) A caterpillar track of a kinematic sheet (record <c>cingolo</c>; "belt" in the code, "track" = the keys of one
/// joint in a clip): a closed path in its own plane, along which its pads (records <c>pattino</c>) travel. Kept as data:
/// until module G4 moves them, the pads stand still on the belt's parent joint.
/// </summary>
public sealed class CadBelt
{
    public string Name = "";
    /// <summary>The joint that carries it; null = the static hull.</summary>
    public string? Parent;
    /// <summary>The frame of the path, CAD frame at rest: x along <see cref="Ahead"/>, z along <see cref="Up"/>.</summary>
    public Vector3 OriginMm, Ahead, Up;
    /// <summary>The corners of the closed path, mm (the last joins the first).</summary>
    public Vector2[] Path = [];
    /// <summary>Travel along the path, mm.</summary>
    public float Rest, Min, Max;
    public CadPad[] Pads = [];
    public int Line;

    internal static CadBelt Parse(string[] f, string file, string where, int line)
    {
        var b = new CadBelt
        {
            Name = f[1], Parent = f[2] == "-" ? null : f[2], Line = line,
            OriginMm = KinematicSheet.Triple(f[3], file, where, "origin"),
            Ahead = Unit(f[4], "ahead"), Up = Unit(f[5], "up"),
            Path = f[6].Split(';').Select(p =>
            {
                var xz = p.Split(',');
                if (xz.Length != 2) throw new CadFormatException(file, where, $"path point '{p}': x,z expected");
                return new Vector2(KinematicSheet.Number(xz[0], file, where, "path x"), KinematicSheet.Number(xz[1], file, where, "path z"));
            }).ToArray(),
            Rest = KinematicSheet.Number(f[7], file, where, "rest"), Min = KinematicSheet.Number(f[8], file, where, "min"),
            Max = KinematicSheet.Number(f[9], file, where, "max"),
        };
        if (b.Path.Length < 3) throw new CadFormatException(file, where, $"track '{b.Name}': a path of {b.Path.Length} points, 3 at least");
        if (b.Rest < b.Min || b.Rest > b.Max) throw new CadFormatException(file, where, $"track '{b.Name}': rest {b.Rest} outside [{b.Min}, {b.Max}]");
        return b;

        Vector3 Unit(string s, string what)
        {
            var v = KinematicSheet.Triple(s, file, where, what);
            return v.Length() < 1e-9f ? throw new CadFormatException(file, where, $"track '{f[1]}' has a zero {what} axis") : Vector3.Normalize(v);
        }
    }

    internal static CadPad ParsePad(string[] f, string file, string where, int? pieceCount)
    {
        var pieces = f[2].Split(',').Select(s =>
            int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int i) && !(i >= pieceCount)
                ? i : throw new CadFormatException(file, where, $"'{s}' is not a piece of the glb")).ToArray();
        return new CadPad(pieces, KinematicSheet.Number(f[3], file, where, "arc length"), KinematicSheet.Number(f[4], file, where, "x0"),
            KinematicSheet.Number(f[5], file, where, "z0"), KinematicSheet.Number(f[6], file, where, "angle"));
    }
}
