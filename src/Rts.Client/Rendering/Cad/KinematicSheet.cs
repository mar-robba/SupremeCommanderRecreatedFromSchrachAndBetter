using System.Globalization;
using System.Numerics;

namespace Rts.Client.Rendering.Cad;

public enum CadJointKind
{
    /// <summary><c>rotazione</c>: degrees about the axis through the pivot, right-hand rule.</summary>
    Rotation,
    /// <summary><c>traslazione</c>: millimetres along the axis.</summary>
    Translation,
}

public enum CadInterp
{
    /// <summary><c>lineare</c>: u.</summary>
    Linear,
    /// <summary><c>morbida</c>: smoothstep u·u·(3 − 2u).</summary>
    Smooth,
}

/// <summary>(Track C, C1) A joint of a kinematic sheet, in the sheet's own terms: CAD frame, millimetres, degrees.</summary>
public sealed class CadJoint
{
    public string Name = "";
    /// <summary>The parent joint's name; null = on the static hull.</summary>
    public string? Parent;
    /// <summary>Index of the parent in <see cref="KinematicSheet.Joints"/> (parents come first), −1 = none.</summary>
    public int ParentIndex = -1;
    public CadJointKind Kind;
    public Vector3 PivotMm;
    /// <summary>Unit axis (the sheet's axis, normalised).</summary>
    public Vector3 Axis;
    public float Rest, Min, Max;
    public int Line;
}

/// <summary>A key of a clip track: the value (degrees or mm) at a time; its mode governs the segment toward the next key.</summary>
public readonly record struct CadKey(float Time, float Value, CadInterp Interp);

/// <summary>A clip of the sheet; per joint its keys sorted by time.</summary>
public sealed class CadClipDef
{
    public string Name = "";
    public float Duration;
    public bool Cyclic;
    public int Line;
    /// <summary>(joint name, keys by time), in the order the sheet first names each joint for this clip.</summary>
    public List<(string Joint, CadKey[] Keys)> Tracks = new();
    /// <summary>(G1) The same for the caterpillar tracks it moves (<see cref="CadBelt"/>, mm of travel): nothing plays them until G4.</summary>
    public List<(string Belt, CadKey[] Keys)> BeltTracks = new();
}

/// <summary>
/// (Track C, C1) The "scheda cinematica" the owner's CAD library writes beside each glb (rendering.md "CAD models"):
/// tab-separated UTF-8 lines, <c>#</c> comments, numbers with a decimal point (read with the invariant culture: this
/// machine's locale writes a comma). Records:
/// <code>
/// giunto  NAME  PARENT|-  rotazione|traslazione  "PX PY PZ"  "DX DY DZ"  REST  MIN  MAX
/// pezzo   INDEX  JOINT
/// oggetto NAME   JOINT   (the glb object NAME and the objects below it, unless bound themselves)
/// clip    NAME  DURATION  CYCLIC(0|1)
/// chiave  CLIP  JOINT|TRACK  TIME  VALUE  lineare|morbida
/// cingolo NAME  PARENT|-  "OX OY OZ"  "AX AY AZ"  "SX SY SZ"  X0,Z0;X1,Z1;...  REST  MIN  MAX
/// pattino TRACK  PIECE,PIECE,...  S  X0  Z0  ANGLE_RAD
/// </code>
/// The pieces of a <c>pattino</c> (<see cref="CadBelt"/>, G1) have no <c>pezzo</c> line: they go to the track's parent.
/// Every breach is refused with a <see cref="CadFormatException"/> naming the line.
/// </summary>
public sealed class KinematicSheet
{
    public string File = "";
    /// <summary>The first comment line (the model's name and the units), without the <c>#</c>.</summary>
    public string Title = "";
    /// <summary>Joints in topological order: every parent before its children (sheet order otherwise).</summary>
    public CadJoint[] Joints = [];
    /// <summary>Piece index → its innermost joint's name; pieces not listed are static (on the hull).</summary>
    public Dictionary<int, string> PieceJoint = new();
    /// <summary>(TX1) The <c>oggetto</c> lines, object name → joint: what a level of detail with its own objects is bound by.</summary>
    public Dictionary<string, string> ObjectJoint = new(StringComparer.Ordinal);
    public CadClipDef[] Clips = [];
    /// <summary>(G1) The caterpillar tracks, in sheet order.</summary>
    public CadBelt[] Belts = [];

    public int JointIndex(string name)
    {
        for (int i = 0; i < Joints.Length; i++) if (Joints[i].Name == name) return i;
        return -1;
    }

    public CadClipDef? Clip(string name) => Clips.FirstOrDefault(c => c.Name == name);

    public int KeyCount => Clips.Sum(c => c.Tracks.Sum(t => t.Keys.Length) + c.BeltTracks.Sum(t => t.Keys.Length));

    public static KinematicSheet Load(string path, int? pieceCount = null) =>
        Parse(System.IO.File.ReadAllText(path), System.IO.Path.GetFileName(path), pieceCount);

    /// <summary>The sheet <c>NAME.cinematica.txt</c> of the folder <paramref name="dir"/> for its glb; no file = an empty
    /// sheet, a still model.</summary>
    public static KinematicSheet Of(string dir, string name, GlbModel glb)
    {
        string path = System.IO.Path.Combine(dir, name + ".cinematica.txt");
        return System.IO.File.Exists(path)
            ? Parse(System.IO.File.ReadAllText(path), System.IO.Path.GetFileName(path), glb.Pieces.Length, glb)
            : Parse("", System.IO.Path.GetFileName(path), glb.Pieces.Length, glb);
    }

    /// <param name="pieceCount">The glb's piece count: a <c>pezzo</c> line outside 0..pieceCount−1 is refused.</param>
    /// <param name="glb">The model, for the <c>oggetto</c> lines (objects by name); without it such a line is refused.</param>
    public static KinematicSheet Parse(string text, string file, int? pieceCount = null, GlbModel? glb = null)
    {
        var objects = new Dictionary<string, (int Line, string Joint)>(StringComparer.Ordinal);
        var sheet = new KinematicSheet { File = file };
        var joints = new List<CadJoint>();
        var clips = new List<CadClipDef>();
        var pieceLine = new Dictionary<int, int>();
        var keys = new List<(int Line, string Clip, string Joint, CadKey Key)>();
        var belts = new List<CadBelt>();
        var pads = new List<(int Line, string Belt, CadPad Pad)>();
        string[] lines = text.Split('\n');
        for (int li = 0; li < lines.Length; li++)
        {
            int ln = li + 1;
            string line = lines[li].TrimEnd('\r');
            if (line.Length == 0) continue;
            if (line[0] == '#')
            {
                if (sheet.Title.Length == 0) sheet.Title = line[1..].Trim();
                continue;
            }
            string[] f = line.Split('\t');
            string where = $"line {ln}";
            switch (f[0])
            {
                case "giunto":
                {
                    Fields(f, 9, file, where, "giunto NAME PARENT|- rotazione|traslazione PIVOT AXIS REST MIN MAX");
                    var j = new CadJoint
                    {
                        Name = Name(f[1], file, where), Parent = f[2] == "-" ? null : Name(f[2], file, where), Line = ln,
                        Kind = f[3] switch
                        {
                            "rotazione" => CadJointKind.Rotation,
                            "traslazione" => CadJointKind.Translation,
                            _ => throw new CadFormatException(file, where, $"joint kind '{f[3]}': rotazione or traslazione expected"),
                        },
                        PivotMm = Triple(f[4], file, where, "pivot"),
                        Rest = Number(f[6], file, where, "rest"), Min = Number(f[7], file, where, "min"), Max = Number(f[8], file, where, "max"),
                    };
                    var axis = Triple(f[5], file, where, "axis");
                    if (axis.Length() < 1e-9f) throw new CadFormatException(file, where, $"joint '{j.Name}' has a zero axis");
                    j.Axis = Vector3.Normalize(axis);
                    if (j.Min > j.Max) throw new CadFormatException(file, where, $"joint '{j.Name}': min {j.Min} above max {j.Max}");
                    if (j.Rest < j.Min || j.Rest > j.Max) throw new CadFormatException(file, where, $"joint '{j.Name}': rest {j.Rest} outside [{j.Min}, {j.Max}]");
                    if (joints.Any(o => o.Name == j.Name)) throw new CadFormatException(file, where, $"joint '{j.Name}' declared twice");
                    joints.Add(j);
                    break;
                }
                case "pezzo":
                {
                    Fields(f, 3, file, where, "pezzo INDEX JOINT");
                    if (!int.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out int idx))
                        throw new CadFormatException(file, where, $"'{f[1]}' is not a piece index");
                    if (pieceCount is int pc && idx >= pc)
                        throw new CadFormatException(file, where, $"piece {idx} is not in the glb (pieces 0..{pc - 1})");
                    if (pieceLine.TryGetValue(idx, out int first))
                        throw new CadFormatException(file, where, $"piece {idx} listed twice (first on line {first})");
                    pieceLine[idx] = ln;
                    sheet.PieceJoint[idx] = Name(f[2], file, where);
                    break;
                }
                case "oggetto":
                {
                    Fields(f, 3, file, where, "oggetto NAME JOINT");
                    string obj = Name(f[1], file, where);
                    if (glb == null || !glb.ObjectNames.Contains(obj))
                        throw new CadFormatException(file, where, $"object '{obj}' is not in {glb?.File ?? "a glb"}");
                    if (!objects.TryAdd(obj, (ln, Name(f[2], file, where))))
                        throw new CadFormatException(file, where, $"object '{obj}' listed twice (first on line {objects[obj].Line})");
                    break;
                }
                case "clip":
                {
                    Fields(f, 4, file, where, "clip NAME DURATION CYCLIC");
                    var c = new CadClipDef
                    {
                        Name = Name(f[1], file, where), Duration = Number(f[2], file, where, "duration"), Line = ln,
                        Cyclic = f[3] switch
                        {
                            "0" => false,
                            "1" => true,
                            _ => throw new CadFormatException(file, where, $"cyclic flag '{f[3]}': 0 or 1 expected"),
                        },
                    };
                    if (c.Duration < 0) throw new CadFormatException(file, where, $"clip '{c.Name}' has a negative duration");
                    if (clips.Any(o => o.Name == c.Name)) throw new CadFormatException(file, where, $"clip '{c.Name}' declared twice");
                    clips.Add(c);
                    break;
                }
                case "chiave":
                {
                    Fields(f, 6, file, where, "chiave CLIP JOINT TIME VALUE lineare|morbida");
                    var k = new CadKey(Number(f[3], file, where, "time"), Number(f[4], file, where, "value"), f[5] switch
                    {
                        "lineare" => CadInterp.Linear,
                        "morbida" => CadInterp.Smooth,
                        _ => throw new CadFormatException(file, where, $"interpolation '{f[5]}': lineare or morbida expected"),
                    });
                    keys.Add((ln, Name(f[1], file, where), Name(f[2], file, where), k));
                    break;
                }
                case "cingolo":
                    Fields(f, 10, file, where, "cingolo NAME PARENT|- ORIGIN AHEAD UP PATH REST MIN MAX");
                    Name(f[1], file, where);
                    if (belts.Any(o => o.Name == f[1])) throw new CadFormatException(file, where, $"track '{f[1]}' declared twice");
                    belts.Add(CadBelt.Parse(f, file, where, ln));
                    break;
                case "pattino":
                    Fields(f, 7, file, where, "pattino TRACK PIECES S X0 Z0 ANGLE");
                    pads.Add((ln, f[1], CadBelt.ParsePad(f, file, where, pieceCount)));
                    break;
                default:
                    throw new CadFormatException(file, where, $"unknown record '{f[0]}' (giunto, pezzo, oggetto, clip, chiave, cingolo, pattino)");
            }
        }

        sheet.Joints = Topological(joints, file);
        var names = sheet.Joints.Select(j => j.Name).ToHashSet();
        PlaceBelts(sheet, belts, pads, names, pieceLine, file);
        foreach (var (obj, (line, joint)) in objects.OrderBy(o => o.Value.Line))
            if (!names.Contains(joint))
                throw new CadFormatException(file, $"line {line}", $"object '{obj}' names the unknown joint '{joint}'");
        if (objects.Count > 0) BindObjects(sheet, glb!, objects, pieceLine, file);
        var beltNames = belts.Select(b => b.Name).ToHashSet();
        foreach (var (idx, joint) in sheet.PieceJoint.OrderBy(p => p.Key))
            if (!names.Contains(joint))
                throw new CadFormatException(file, $"line {pieceLine[idx]}", $"piece {idx} names the unknown joint '{joint}'");

        foreach (var c in clips)
        {
            foreach (var group in keys.Where(k => k.Clip == c.Name).GroupBy(k => k.Joint))
            {
                var sorted = group.OrderBy(k => k.Key.Time).ThenBy(k => k.Line).ToArray();
                for (int i = 1; i < sorted.Length; i++)
                    if (!(sorted[i].Key.Time > sorted[i - 1].Key.Time))
                        throw new CadFormatException(file, $"line {sorted[i].Line}", $"clip '{c.Name}' joint '{group.Key}': two keys at {sorted[i].Key.Time} s (times must increase)");
                (beltNames.Contains(group.Key) ? c.BeltTracks : c.Tracks).Add((group.Key, sorted.Select(k => k.Key).ToArray()));
            }
        }
        foreach (var k in keys)
        {
            var c = clips.FirstOrDefault(o => o.Name == k.Clip)
                ?? throw new CadFormatException(file, $"line {k.Line}", $"a key of the unknown clip '{k.Clip}'");
            if (!names.Contains(k.Joint) && !beltNames.Contains(k.Joint)) throw new CadFormatException(file, $"line {k.Line}", $"a key of the unknown joint '{k.Joint}'");
            if (k.Key.Time < 0 || k.Key.Time > c.Duration + 1e-6f)
                throw new CadFormatException(file, $"line {k.Line}", $"key time {k.Key.Time} outside clip '{c.Name}' [0, {c.Duration}]");
        }
        sheet.Clips = clips.ToArray();
        return sheet;
    }

    /// <summary>Each piece goes to the joint of the nearest bound name of its chain. A <c>pezzo</c> or pad line is the
    /// piece's own binding: it wins over one inherited from above, and an <c>oggetto</c> of the piece itself beside it is refused.</summary>
    private static void BindObjects(KinematicSheet sheet, GlbModel glb, Dictionary<string, (int Line, string Joint)> objects,
        Dictionary<int, int> pieceLine, string file)
    {
        foreach (var (name, bound) in objects) sheet.ObjectJoint[name] = bound.Joint;
        foreach (var p in glb.Pieces)
            for (int i = 0; i < p.Chain.Length; i++)
            {
                if (!objects.TryGetValue(p.Chain[i], out var bound)) continue;
                if (!pieceLine.TryGetValue(p.Index, out int first))
                {
                    pieceLine[p.Index] = bound.Line;
                    sheet.PieceJoint[p.Index] = bound.Joint;
                }
                else if (i == 0 && p.Chain[i] == p.NodeName)
                    throw new CadFormatException(file, $"line {bound.Line}", $"object '{p.NodeName}' is piece {p.Index}, already listed on line {first}");
                break;
            }
    }

    /// <summary>(G1) The tracks with their pads; a pad's pieces go to the track's parent joint, where they stand still.</summary>
    private static void PlaceBelts(KinematicSheet sheet, List<CadBelt> belts, List<(int Line, string Belt, CadPad Pad)> pads, HashSet<string> joints,
        Dictionary<int, int> pieceLine, string file)
    {
        foreach (var b in belts)
        {
            if (joints.Contains(b.Name)) throw new CadFormatException(file, $"line {b.Line}", $"track '{b.Name}' has the name of a joint");
            if (b.Parent != null && !joints.Contains(b.Parent)) throw new CadFormatException(file, $"line {b.Line}", $"track '{b.Name}' has the unknown parent '{b.Parent}'");
        }
        foreach (var p in pads)
        {
            var b = belts.FirstOrDefault(o => o.Name == p.Belt) ?? throw new CadFormatException(file, $"line {p.Line}", $"a pad of the unknown track '{p.Belt}'");
            foreach (int i in p.Pad.Pieces)
            {
                if (!pieceLine.TryAdd(i, p.Line)) throw new CadFormatException(file, $"line {p.Line}", $"piece {i} listed twice (first on line {pieceLine[i]})");
                if (b.Parent != null) sheet.PieceJoint[i] = b.Parent;
            }
        }
        foreach (var g in pads.GroupBy(p => p.Belt)) belts.First(b => b.Name == g.Key).Pads = g.Select(p => p.Pad).ToArray();
        sheet.Belts = belts.ToArray();
    }

    /// <summary>Parents first; a joint keeps its sheet position among those whose parents are placed. Refuses an
    /// unknown or cyclic parent.</summary>
    private static CadJoint[] Topological(List<CadJoint> joints, string file)
    {
        foreach (var j in joints)
            if (j.Parent != null && !joints.Any(o => o.Name == j.Parent))
                throw new CadFormatException(file, $"line {j.Line}", $"joint '{j.Name}' has the unknown parent '{j.Parent}'");
        var order = new List<CadJoint>();
        var placed = new HashSet<string>();
        while (order.Count < joints.Count)
        {
            bool any = false;
            foreach (var j in joints)
            {
                if (placed.Contains(j.Name) || (j.Parent != null && !placed.Contains(j.Parent))) continue;
                order.Add(j);
                placed.Add(j.Name);
                any = true;
            }
            if (!any)
            {
                var stuck = joints.First(j => !placed.Contains(j.Name));
                throw new CadFormatException(file, $"line {stuck.Line}", $"joint '{stuck.Name}' is in a cycle of parents");
            }
        }
        for (int i = 0; i < order.Count; i++)
            order[i].ParentIndex = order[i].Parent == null ? -1 : order.FindIndex(o => o.Name == order[i].Parent);
        return order.ToArray();
    }

    private static void Fields(string[] f, int n, string file, string where, string grammar)
    {
        if (f.Length != n) throw new CadFormatException(file, where, $"{f.Length} tab-separated fields, {n} expected ({grammar})");
    }

    private static string Name(string s, string file, string where)
    {
        if (s.Length == 0 || s.Trim() != s) throw new CadFormatException(file, where, $"'{s}' is not a name");
        return s;
    }

    /// <summary>A number with a decimal point (invariant culture), finite.</summary>
    public static float Number(string s, string file, string where, string what)
    {
        if (!double.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                CultureInfo.InvariantCulture, out double d) || !double.IsFinite(d))
            throw new CadFormatException(file, where, $"{what} '{s}' is not a number (decimal point, not comma)");
        return (float)d;
    }

    /// <summary>Three numbers separated by spaces in one field.</summary>
    public static Vector3 Triple(string s, string file, string where, string what)
    {
        var p = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 3) throw new CadFormatException(file, where, $"{what} '{s}': three numbers separated by spaces expected");
        return new Vector3(Number(p[0], file, where, what), Number(p[1], file, where, what), Number(p[2], file, where, what));
    }
}
