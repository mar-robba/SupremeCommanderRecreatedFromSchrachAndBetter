using System.Numerics;
using System.Text.Json;

namespace Rts.Client.Rendering.Cad;

/// <summary>Where a point of a CAD model is: a literal (CAD mm) or a marker on a piece's rest-pose vertices.</summary>
public enum CadPointKind
{
    /// <summary><c>"X Y Z"</c>: CAD frame, millimetres.</summary>
    Literal,
    /// <summary><c>tip:±x|±y|±z:PIECE</c>: the centre of the piece's vertices within 1 cm of its extreme along that axis.</summary>
    Tip,
    /// <summary><c>tips:±axis:PIECE</c>: the same, split into one point per cluster (one round mouth = one tip).</summary>
    Tips,
    /// <summary><c>top:PIECE</c> = <c>tip:+z:PIECE</c>.</summary>
    Top,
    /// <summary><c>at:X Y Z:JOINT</c>: a point already measured (CAD mm, rest pose) that moves with that joint; JOINT <c>-</c> = the
    /// static hull. Only in <c>markers</c>. Written by the light models of simplify_cad.py, whose original pieces are gone.</summary>
    At,
}

/// <summary>A point of the manifest. <see cref="Axis"/> 0/1/2 = CAD x/y/z, <see cref="Sign"/> ±1.
/// <see cref="Piece"/> is a piece path, for <see cref="CadPointKind.At"/> the joint's name ("" = the static hull).</summary>
public readonly record struct CadPoint(CadPointKind Kind, Vector3 LiteralMm, int Axis, int Sign, string Piece)
{
    public override string ToString() => Kind switch
    {
        CadPointKind.Literal => FormattableString.Invariant($"{LiteralMm.X} {LiteralMm.Y} {LiteralMm.Z}"),
        CadPointKind.Top => "top:" + Piece,
        CadPointKind.At => FormattableString.Invariant($"at:{LiteralMm.X} {LiteralMm.Y} {LiteralMm.Z}:{(Piece.Length == 0 ? "-" : Piece)}"),
        _ => $"{(Kind == CadPointKind.Tips ? "tips" : "tip")}:{(Sign > 0 ? '+' : '-')}{"xyz"[Axis]}:{Piece}",
    };
}

/// <summary>A joint the CAD sheet lacks, added by the manifest (recoil, antenna sway), in the sheet's terms.</summary>
public sealed class CadVirtualJoint
{
    public string Name = "";
    public string Parent = "";
    public CadJointKind Kind;
    public CadPoint Pivot;
    /// <summary>Unit axis, CAD frame.</summary>
    public Vector3 Axis;
    public float Rest, Min, Max;
    /// <summary>Path globs of the pieces this joint takes from their joint.</summary>
    public string[] Pieces = [];
}

public enum CadDriverKind { WeaponYaw, WeaponPitch, WeaponRecoil, Scan, Hatch, Sway, Spin, Fixed, Rest, Clip, WeaponRaise }

/// <summary>One driver of the grammar of track C section 5.4. A/B/C = the numbers of the kind (scan: period s,
/// amplitude °, phase; hatch: open °; sway: amplitude °; spin: °/s; fixed, raise: value).</summary>
public sealed record CadDriver(CadDriverKind Kind, int Weapon = -1, int Barrel = -1, float A = 0, float B = 0, float C = 0, string Clip = "")
{
    /// <summary>Only the weapon aim drivers and <c>raise</c> can be inactive (their weapon holds no target): the others always apply.</summary>
    public bool CanBeInactive => Kind is CadDriverKind.WeaponYaw or CadDriverKind.WeaponPitch or CadDriverKind.WeaponRaise;
}

/// <summary><c>A</c> or <c>A | B</c>: A while A is active, else B.</summary>
public sealed record CadDriverRule(CadDriver Primary, CadDriver? Fallback);

/// <summary>(Track C, G3) Optional explicit locomotion roles in <c>model.json</c> (<c>locomotion</c>): ordered leg chains
/// (root → distal, 3..5 joints each) and spine joints (<c>yaw</c> or <c>pitch</c>). When absent, <see cref="CadLocomotion"/>
/// infers them via <see cref="CadRecognize"/>.</summary>
public sealed class CadLocomotionManifest
{
    public string[][] Legs = [];
    public List<(string Joint, CadJointRole Role)> Spine = new();
}

/// <summary>
/// (Track C, C1) <c>model.json</c>, the hand-written manifest beside a CAD asset (rendering.md "CAD models"): how the
/// game draws and drives what the CAD files do not say (palette, team colour, virtual joints, markers, drivers,
/// effects, clips). Speaks the sheet's language: names, CAD frame, mm and degrees (track C decision D12).
/// <see cref="Parse"/> refuses unknown keys and bad syntax; <see cref="Check"/> refuses references to joints, pieces,
/// materials and clips the asset does not have, and globs that match nothing. Plain JSON, no comments.
/// </summary>
public sealed class CadManifest
{
    public const int FormatVersion = 1;

    /// <summary>The material slots of the owner's CAD library (<c>nucleo/materiali.py</c>).</summary>
    public static readonly string[] LibrarySlots =
        ["corazza", "corazza_secondaria", "metallo_scuro", "metallo_lucido", "canna", "gomma", "pericolo", "luce", "energia", "sensore"];

    /// <summary>The game palette entries a slot can be drawn with (colours: C2's <c>CadAsset</c>).</summary>
    public static readonly string[] PaletteNames =
        ["hull", "hull_dark", "dark", "metal_light", "barrel", "black", "hazard", "glow_warm", "glow_energy", "glass"];

    public static readonly string[] EffectKeys = ["thrusters", "lights"];
    public static readonly string[] ClipEvents = ["onBuilt"];
    private const int MaxWeapons = Rts.Sim.World.UnitStore.MaxWeapons;

    public string File = "";
    public int Format;
    public string Name = "";
    /// <summary><c>static</c> = the pieces on no joint (the hull) are fitted to Visual.Size; <c>all</c> = every piece.</summary>
    public string FitBox = "static";
    public string FallbackShape = "";
    /// <summary>(C2) The blueprint the sandbox's CAD tab places, drawn with this model by a model swap, while no
    /// blueprint has the shape <c>cad:NAME</c> ("" = none: the tab cannot place the model).</summary>
    public string StandIn = "";
    /// <summary>Material slot → palette name, in file order.</summary>
    public List<(string Slot, string Palette)> Materials = new();
    public string[] Team = [];
    public CadVirtualJoint[] VirtualJoints = [];
    /// <summary>Weapon index → its muzzle points, in barrel order.</summary>
    public SortedDictionary<int, CadPoint[]> Markers = new();
    /// <summary>Joint name → driver, in file order.</summary>
    public List<(string Joint, CadDriverRule Rule)> Drivers = new();
    public List<(string Effect, string Glob)> Effects = new();
    public List<(string Event, string Clip)> Clips = new();
    /// <summary>(G3) Optional explicit leg chains and spine joints; null = infer via <see cref="CadRecognize"/> at load.</summary>
    public CadLocomotionManifest? Locomotion;

    /// <summary>(G1) The palette entry of each library slot, in the slots' order: what a model without <c>model.json</c> is drawn with
    /// (the tank's hand-written choice); a material outside the library gets <see cref="NeutralPalette"/>.</summary>
    public static readonly string[] DefaultPalette =
        ["hull", "hull_dark", "dark", "metal_light", "barrel", "black", "hazard", "glow_warm", "glow_energy", "glass"];
    public const string NeutralPalette = "hull";

    /// <summary>(G1) The manifest of a model folder without <c>model.json</c>: the library's materials, the fit box = the static
    /// pieces (all, if none is static), no team pieces, no drivers. <paramref name="unknown"/> = the materials it had to guess. A
    /// hand-made glb's own materials get no entry: its names are free and it is drawn with its own numbers and images.</summary>
    public static CadManifest Default(string name, GlbModel glb, KinematicSheet sheet, out string[] unknown)
    {
        var extra = glb.Pieces.Select(p => p.Material).Distinct().Where(s => !LibrarySlots.Contains(s)).Order(StringComparer.Ordinal).ToArray();
        unknown = glb.General ? [] : extra.Where(s => FamilyPalette(s) == null).ToArray(); // free names: nothing to know
        return new CadManifest
        {
            File = name + " (default manifest)", Format = FormatVersion, Name = name,
            FitBox = glb.Pieces.Any(p => !sheet.PieceJoint.ContainsKey(p.Index)) ? "static" : "all",
            Materials = LibrarySlots.Zip(DefaultPalette).Concat(extra.Where(_ => !glb.General).Select(s => (s, FamilyPalette(s) ?? NeutralPalette))).ToList(),
        };
    }

    /// <summary>The palette entry of a material that is not a library slot, by its name family: the first word names the
    /// family (<c>corazza_uef</c> is armour, <c>carica_emp</c> an energy charge), a later word the shade. Null = unknown.</summary>
    public static string? FamilyPalette(string material)
    {
        var words = material.ToLowerInvariant().Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return null;
        bool Has(params string[] any) => words.Skip(1).Any(w => any.Contains(w));
        return words[0] switch
        {
            "corazza" => Has("nera", "nero", "scura") ? "dark" : Has("secondaria", "rossa", "rosso") ? "hull_dark" : "hull",
            "metallo" => Has("lucido", "chiaro") ? "metal_light" : "dark",
            "insegna" => "metal_light",
            "carica" or "energia" => "glow_energy",
            "luce" => "glow_warm",
            "sensore" or "vetro" => "glass",
            "canna" => "barrel",
            "gomma" => "black",
            "pericolo" => "hazard",
            _ => null,
        };
    }

    public string? PaletteOf(string slot)
    {
        foreach (var (s, p) in Materials) if (s == slot) return p;
        return null;
    }

    public static CadManifest Load(string path) =>
        Parse(System.IO.File.ReadAllText(path), System.IO.Path.GetFileName(path));

    public static CadManifest Parse(string json, string file)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException e) { throw new CadFormatException(file, "JSON", e.Message); }
        using (doc)
        {
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) throw new CadFormatException(file, "JSON", "the manifest is not a JSON object");
            var m = new CadManifest { File = file };
            Obj(r, file, "manifest"); // a key twice at the top is refused like anywhere else
            Keys(r, file, "", ["format", "name", "fitBox", "fallbackShape", "standIn", "materials", "team", "virtualJoints", "markers", "drivers", "effects", "clips", "locomotion"]);
            if (!r.TryGetProperty("format", out var fe) || fe.ValueKind != JsonValueKind.Number || !fe.TryGetInt32(out m.Format) || m.Format != FormatVersion)
                throw new CadFormatException(file, "format", $"\"format\": {FormatVersion} expected");
            m.Name = Str(r, "name", file, "name", required: true);
            m.FitBox = Str(r, "fitBox", file, "fitBox", required: false, fallback: "static");
            if (m.FitBox is not ("static" or "all")) throw new CadFormatException(file, "fitBox", $"'{m.FitBox}': static or all expected");
            m.FallbackShape = Str(r, "fallbackShape", file, "fallbackShape", required: true);
            m.StandIn = Str(r, "standIn", file, "standIn", required: false);

            if (r.TryGetProperty("materials", out var mats))
                foreach (var p in Obj(mats, file, "materials"))
                {
                    string where = "materials." + p.Name;
                    string pal = AsStr(p.Value, file, where);
                    if (!PaletteNames.Contains(pal)) throw new CadFormatException(file, where, $"unknown palette entry '{pal}' ({string.Join(", ", PaletteNames)})");
                    m.Materials.Add((p.Name, pal));
                }
            if (r.TryGetProperty("team", out var team)) m.Team = Strs(team, file, "team").Select(g => Glob(g, file, "team")).ToArray();

            if (r.TryGetProperty("virtualJoints", out var vjs))
            {
                if (vjs.ValueKind != JsonValueKind.Array) throw new CadFormatException(file, "virtualJoints", "an array expected");
                var list = new List<CadVirtualJoint>();
                int i = 0;
                foreach (var v in vjs.EnumerateArray()) list.Add(VirtualJoint(v, file, $"virtualJoints[{i++}]"));
                m.VirtualJoints = list.ToArray();
            }

            if (r.TryGetProperty("markers", out var mk))
                foreach (var p in Obj(mk, file, "markers"))
                {
                    string where = "markers." + p.Name;
                    if (p.Name.Length < 2 || p.Name[0] != 'w' || !int.TryParse(p.Name.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int w) || w >= MaxWeapons)
                        throw new CadFormatException(file, where, $"a marker key is w0..w{MaxWeapons - 1} (a weapon of the blueprint)");
                    var pts = Strs(p.Value, file, where).Select(s => Point(s, file, where, allowLiteral: false)).ToArray();
                    if (pts.Length == 0) throw new CadFormatException(file, where, "no markers");
                    m.Markers[w] = pts;
                }

            if (r.TryGetProperty("drivers", out var dr))
                foreach (var p in Obj(dr, file, "drivers"))
                    m.Drivers.Add((p.Name, Rule(AsStr(p.Value, file, "drivers." + p.Name), file, "drivers." + p.Name)));

            if (r.TryGetProperty("effects", out var ef))
                foreach (var p in Obj(ef, file, "effects"))
                {
                    if (!EffectKeys.Contains(p.Name)) throw new CadFormatException(file, "effects." + p.Name, $"unknown effect ({string.Join(", ", EffectKeys)})");
                    m.Effects.Add((p.Name, Glob(AsStr(p.Value, file, "effects." + p.Name), file, "effects." + p.Name)));
                }

            if (r.TryGetProperty("clips", out var cl))
                foreach (var p in Obj(cl, file, "clips"))
                {
                    if (!ClipEvents.Contains(p.Name)) throw new CadFormatException(file, "clips." + p.Name, $"unknown clip event ({string.Join(", ", ClipEvents)})");
                    m.Clips.Add((p.Name, AsStr(p.Value, file, "clips." + p.Name)));
                }
            if (r.TryGetProperty("locomotion", out var loc))
            {
                Obj(loc, file, "locomotion");
                Keys(loc, file, "locomotion.", ["legs", "spine"]);
                var lm = new CadLocomotionManifest();
                if (loc.TryGetProperty("legs", out var legsEl))
                {
                    if (legsEl.ValueKind != JsonValueKind.Array) throw new CadFormatException(file, "locomotion.legs", "an array of joint-name arrays expected");
                    var chains = new List<string[]>();
                    int li = 0;
                    foreach (var chainEl in legsEl.EnumerateArray())
                    {
                        string where = $"locomotion.legs[{li++}]";
                        var chain = Strs(chainEl, file, where);
                        if (chain.Length < 3 || chain.Length > 5) throw new CadFormatException(file, where, $"a leg chain needs 3..5 joints, got {chain.Length}");
                        if (chain.Any(string.IsNullOrEmpty)) throw new CadFormatException(file, where, "empty joint name");
                        chains.Add(chain);
                    }
                    lm.Legs = chains.ToArray();
                }
                if (loc.TryGetProperty("spine", out var spineEl))
                    foreach (var p in Obj(spineEl, file, "locomotion.spine"))
                    {
                        string roleStr = AsStr(p.Value, file, "locomotion.spine." + p.Name);
                        var role = roleStr switch
                        {
                            "yaw" => CadJointRole.SpineYaw,
                            "pitch" => CadJointRole.SpinePitch,
                            _ => throw new CadFormatException(file, "locomotion.spine." + p.Name, $"'{roleStr}': yaw or pitch expected"),
                        };
                        lm.Spine.Add((p.Name, role));
                    }
                m.Locomotion = lm;
            }
            return m;
        }
    }

    /// <summary>
    /// Refuses what the asset cannot back: a piece material with no palette entry, a material key that is neither used
    /// nor a library slot, a glob that matches no piece, a marker on a piece that does not exist (paths are exact), a
    /// virtual joint whose name is taken, whose parent is unknown, whose rest is outside its limits, or whose pieces sit
    /// on a joint the parent does not descend from (the piece would lose motion), a driver of an unknown joint, a clip
    /// event naming an unknown clip.
    /// </summary>
    public void Check(GlbModel glb, KinematicSheet sheet)
    {
        var used = glb.Pieces.Select(p => p.Material).Distinct().ToArray();
        foreach (var slot in used)
            if (PaletteOf(slot) == null && !glb.General) throw new CadFormatException(File, "materials", $"no palette entry for the material '{slot}' the pieces use");
        foreach (var (slot, _) in Materials)
            if (!used.Contains(slot) && !LibrarySlots.Contains(slot)) throw new CadFormatException(File, "materials." + slot, "neither a material of the pieces nor a slot of the CAD library");
        var paths = glb.Pieces.Select(p => p.Path).ToArray();
        foreach (var g in Team) Must(paths, g, "team");
        foreach (var (e, g) in Effects) Must(paths, g, "effects." + e);

        // joint of each piece as the virtual joints reassign them (sheet first)
        var parentOf = new Dictionary<string, string?>();
        foreach (var j in sheet.Joints) parentOf[j.Name] = j.Parent;
        var jointOf = glb.Pieces.ToDictionary(p => p.Index, p => sheet.PieceJoint.TryGetValue(p.Index, out var j) ? j : null);
        bool Descends(string? node, string? ancestor)
        {
            for (var n = node; ; n = parentOf[n])
            {
                if (n == ancestor) return true;
                if (n == null) return false;
            }
        }
        for (int i = 0; i < VirtualJoints.Length; i++)
        {
            var v = VirtualJoints[i];
            string where = $"virtualJoints[{i}] '{v.Name}'";
            if (parentOf.ContainsKey(v.Name)) throw new CadFormatException(File, where, "a joint of that name already exists");
            if (!parentOf.ContainsKey(v.Parent)) throw new CadFormatException(File, where, $"unknown parent joint '{v.Parent}'");
            if (v.Pivot.Kind != CadPointKind.Literal) PieceOf(glb, v.Pivot.Piece, where + " pivot");
            foreach (var g in v.Pieces)
            {
                foreach (var p in Must(paths, g, where + " pieces").Select(k => glb.Pieces[k]))
                {
                    if (!Descends(v.Parent, jointOf[p.Index]))
                        throw new CadFormatException(File, where, $"piece '{p.Path}' sits on '{jointOf[p.Index] ?? "(the static hull)"}', which the parent '{v.Parent}' does not descend from");
                    jointOf[p.Index] = v.Name;
                }
            }
            parentOf[v.Name] = v.Parent;
        }
        foreach (var (w, pts) in Markers)
            foreach (var pt in pts)
            {
                if (pt.Kind != CadPointKind.At) PieceOf(glb, pt.Piece, $"markers.w{w}");
                else if (pt.Piece.Length > 0 && !parentOf.ContainsKey(pt.Piece)) throw new CadFormatException(File, $"markers.w{w}", $"'{pt}': unknown joint '{pt.Piece}'");
            }
        foreach (var (joint, rule) in Drivers)
        {
            if (!parentOf.ContainsKey(joint)) throw new CadFormatException(File, "drivers." + joint, "unknown joint");
            foreach (var d in new[] { rule.Primary, rule.Fallback })
                if (d is { Kind: CadDriverKind.Clip } && sheet.Clip(d.Clip) == null)
                    throw new CadFormatException(File, "drivers." + joint, $"unknown clip '{d.Clip}'");
        }
        foreach (var (e, c) in Clips)
            if (sheet.Clip(c) == null) throw new CadFormatException(File, "clips." + e, $"unknown clip '{c}'");
        if (Locomotion != null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Locomotion.Legs.Length; i++)
            {
                var chain = Locomotion.Legs[i];
                string where = $"locomotion.legs[{i}]";
                for (int k = 0; k < chain.Length; k++)
                {
                    string jn = chain[k];
                    if (!parentOf.ContainsKey(jn)) throw new CadFormatException(File, where, $"unknown joint '{jn}'");
                    if (!seen.Add(jn)) throw new CadFormatException(File, where, $"joint '{jn}' appears more than once in locomotion");
                    if (k > 0 && !Descends(jn, chain[k - 1]))
                        throw new CadFormatException(File, where, $"joint '{jn}' does not descend from '{chain[k - 1]}'");
                }
            }
            foreach (var (jn, _) in Locomotion.Spine)
            {
                string where = "locomotion.spine." + jn;
                if (!parentOf.ContainsKey(jn)) throw new CadFormatException(File, where, "unknown joint");
                if (!seen.Add(jn)) throw new CadFormatException(File, where, $"joint '{jn}' appears more than once in locomotion");
            }
        }
    }

    /// <summary>Indices of the pieces a glob matches; refused when it matches none.</summary>
    private int[] Must(string[] paths, string glob, string where)
    {
        var hits = Enumerable.Range(0, paths.Length).Where(i => GlobMatch(glob, paths[i])).ToArray();
        if (hits.Length == 0) throw new CadFormatException(File, where, $"'{glob}' matches no piece");
        return hits;
    }

    private GlbPiece PieceOf(GlbModel glb, string path, string where) =>
        glb.Pieces.FirstOrDefault(p => p.Path == path) ?? throw new CadFormatException(File, where, $"no piece '{path}'");

    /// <summary>Path globs: segments split by <c>/</c>; <c>*</c> inside a segment = any characters but <c>/</c>; a
    /// whole segment <c>**</c> = any number of segments (none included).</summary>
    public static bool GlobMatch(string glob, string path) => Segs(glob.Split('/'), 0, path.Split('/'), 0);

    private static bool Segs(string[] g, int gi, string[] p, int pi)
    {
        if (gi == g.Length) return pi == p.Length;
        if (g[gi] == "**")
        {
            for (int k = pi; k <= p.Length; k++)
                if (Segs(g, gi + 1, p, k)) return true;
            return false;
        }
        return pi < p.Length && Seg(g[gi], 0, p[pi], 0) && Segs(g, gi + 1, p, pi + 1);
    }

    private static bool Seg(string g, int gi, string s, int si)
    {
        if (gi == g.Length) return si == s.Length;
        if (g[gi] == '*')
        {
            for (int k = si; k <= s.Length; k++)
                if (Seg(g, gi + 1, s, k)) return true;
            return false;
        }
        return si < s.Length && g[gi] == s[si] && Seg(g, gi + 1, s, si + 1);
    }

    private static string Glob(string g, string file, string where)
    {
        if (g.Length == 0 || g.StartsWith('/') || g.EndsWith('/') || g.Contains("//")) throw new CadFormatException(file, where, $"'{g}' is not a path glob");
        foreach (var s in g.Split('/'))
            if (s.Contains("**") && s != "**") throw new CadFormatException(file, where, $"'{g}': ** must be a whole segment");
        return g;
    }

    private static CadVirtualJoint VirtualJoint(JsonElement v, string file, string where)
    {
        if (v.ValueKind != JsonValueKind.Object) throw new CadFormatException(file, where, "an object expected");
        Keys(v, file, where + ".", ["name", "parent", "kind", "pivot", "axis", "rest", "min", "max", "pieces"]);
        var j = new CadVirtualJoint
        {
            Name = Str(v, "name", file, where + ".name", required: true),
            Parent = Str(v, "parent", file, where + ".parent", required: true),
            Kind = Str(v, "kind", file, where + ".kind", required: true) switch
            {
                "rotazione" => CadJointKind.Rotation,
                "traslazione" => CadJointKind.Translation,
                var k => throw new CadFormatException(file, where + ".kind", $"'{k}': rotazione or traslazione expected"),
            },
            Pivot = Point(Str(v, "pivot", file, where + ".pivot", required: true), file, where + ".pivot", allowLiteral: true),
            Rest = Num(v, "rest", file, where), Min = Num(v, "min", file, where), Max = Num(v, "max", file, where),
            Pieces = v.TryGetProperty("pieces", out var ps) ? Strs(ps, file, where + ".pieces").Select(g => Glob(g, file, where + ".pieces")).ToArray() : [],
        };
        var axis = KinematicSheet.Triple(Str(v, "axis", file, where + ".axis", required: true), file, where + ".axis", "axis");
        if (axis.Length() < 1e-9f) throw new CadFormatException(file, where + ".axis", "a zero axis");
        j.Axis = Vector3.Normalize(axis);
        if (j.Min > j.Max) throw new CadFormatException(file, where, $"min {j.Min} above max {j.Max}");
        if (j.Rest < j.Min || j.Rest > j.Max) throw new CadFormatException(file, where, $"rest {j.Rest} outside [{j.Min}, {j.Max}]");
        return j;
    }

    /// <summary>A point: <c>top:PIECE</c>, <c>tip:±x|±y|±z:PIECE</c>, <c>tips:...</c>; a pivot (<paramref name="allowLiteral"/>) may be
    /// <c>"X Y Z"</c> (mm), a marker <c>at:X Y Z:JOINT</c>.</summary>
    public static CadPoint Point(string s, string file, string where, bool allowLiteral)
    {
        if (s.StartsWith("top:", StringComparison.Ordinal))
            return new CadPoint(CadPointKind.Top, default, 2, 1, PiecePath(s[4..], s, file, where));
        bool tips = s.StartsWith("tips:", StringComparison.Ordinal);
        if (tips || s.StartsWith("tip:", StringComparison.Ordinal))
        {
            var rest = s[(tips ? 5 : 4)..];
            int c = rest.IndexOf(':');
            string ax = c < 0 ? "" : rest[..c];
            if (ax.Length != 2 || ax[0] is not ('+' or '-') || "xyz".IndexOf(ax[1]) < 0)
                throw new CadFormatException(file, where, $"'{s}': tip:+x|-x|+y|-y|+z|-z:PIECE expected");
            return new CadPoint(tips ? CadPointKind.Tips : CadPointKind.Tip, default, "xyz".IndexOf(ax[1]), ax[0] == '+' ? 1 : -1, PiecePath(rest[(c + 1)..], s, file, where));
        }
        if (!allowLiteral)
        {
            int c = s.IndexOf(':', Math.Min(3, s.Length));
            if (!s.StartsWith("at:", StringComparison.Ordinal))
                throw new CadFormatException(file, where, $"'{s}': a marker is top:PIECE, tip:±axis:PIECE, tips:±axis:PIECE or at:X Y Z:JOINT");
            if (c < 0 || c == s.Length - 1) throw new CadFormatException(file, where, $"'{s}': at:X Y Z:JOINT expected ('-' = the static hull)");
            string joint = s[(c + 1)..];
            return new CadPoint(CadPointKind.At, KinematicSheet.Triple(s[3..c], file, where, "point"), 0, 0, joint == "-" ? "" : joint);
        }
        return new CadPoint(CadPointKind.Literal, KinematicSheet.Triple(s, file, where, "point"), 0, 0, "");
    }

    private static string PiecePath(string p, string whole, string file, string where)
    {
        if (p.Length == 0 || p.Contains('*') || p.StartsWith('/') || p.EndsWith('/')) throw new CadFormatException(file, where, $"'{whole}': a marker names one piece path (no glob)");
        return p;
    }

    /// <summary>A driver string: <c>A</c> or <c>A | B</c> (one level; only a weapon aim driver can be inactive, so
    /// only it may have a fallback).</summary>
    public static CadDriverRule Rule(string s, string file, string where)
    {
        var parts = s.Split('|');
        if (parts.Length > 2) throw new CadFormatException(file, where, $"'{s}': one '|' at most");
        var a = Driver(parts[0].Trim(), file, where);
        var b = parts.Length == 2 ? Driver(parts[1].Trim(), file, where) : null;
        if (b != null && !a.CanBeInactive)
            throw new CadFormatException(file, where, $"'{s}': '{parts[0].Trim()}' always applies, so the fallback would never be used");
        return new CadDriverRule(a, b);
    }

    public static CadDriver Driver(string s, string file, string where)
    {
        var f = s.Split(':');
        CadFormatException Bad(string why) => new(file, where, $"driver '{s}': {why}");
        float N(int i, string what)
        {
            if (i >= f.Length) throw Bad(what + " missing");
            return KinematicSheet.Number(f[i], file, where, what);
        }
        int I(int i, string what, int max)
        {
            if (i >= f.Length || !int.TryParse(f[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int v) || v >= max)
                throw Bad($"{what} 0..{max - 1} expected");
            return v;
        }
        void Count(int min, int max)
        {
            if (f.Length < min || f.Length > max) throw Bad($"{min - 1}..{max - 1} arguments expected");
        }
        switch (f[0])
        {
            case "weapon":
                int w = I(1, "weapon", MaxWeapons);
                string ch = f.Length > 2 ? f[2] : "";
                switch (ch)
                {
                    case "yaw": Count(3, 3); return new CadDriver(CadDriverKind.WeaponYaw, w);
                    case "pitch": Count(3, 3); return new CadDriver(CadDriverKind.WeaponPitch, w);
                    case "recoil": Count(4, 4); return new CadDriver(CadDriverKind.WeaponRecoil, w, I(3, "barrel", 64));
                    case "raise": Count(4, 4); return new CadDriver(CadDriverKind.WeaponRaise, w, A: N(3, "value"));
                    default: throw Bad("weapon:N:yaw, weapon:N:pitch, weapon:N:recoil:B or weapon:N:raise:V expected");
                }
            case "scan":
            {
                Count(3, 4);
                float period = N(1, "period");
                if (period <= 0) throw Bad("the period must be positive");
                return new CadDriver(CadDriverKind.Scan, A: period, B: N(2, "amplitude"), C: f.Length > 3 ? N(3, "phase") : 0);
            }
            case "state":
                if (f.Length < 2 || f[1] != "hatch") throw Bad("state:hatch[:OPEN] expected");
                Count(2, 3);
                return new CadDriver(CadDriverKind.Hatch, A: f.Length > 2 ? N(2, "open angle") : 80);
            case "sway": Count(2, 2); return new CadDriver(CadDriverKind.Sway, A: N(1, "amplitude"));
            case "spin": Count(2, 2); return new CadDriver(CadDriverKind.Spin, A: N(1, "rate"));
            case "fixed": Count(2, 2); return new CadDriver(CadDriverKind.Fixed, A: N(1, "value"));
            case "rest": Count(1, 1); return new CadDriver(CadDriverKind.Rest);
            case "clip":
                Count(2, 2);
                if (f[1].Length == 0) throw Bad("a clip name expected");
                return new CadDriver(CadDriverKind.Clip, Clip: f[1]);
            default:
                throw Bad("unknown kind (weapon, scan, state, sway, spin, fixed, rest, clip)");
        }
    }

    private static void Keys(JsonElement o, string file, string prefix, string[] known)
    {
        foreach (var p in o.EnumerateObject())
            if (!known.Contains(p.Name)) throw new CadFormatException(file, prefix + p.Name, $"unknown key (known: {string.Join(", ", known)})");
    }

    private static List<JsonProperty> Obj(JsonElement e, string file, string where)
    {
        if (e.ValueKind != JsonValueKind.Object) throw new CadFormatException(file, where, "an object expected");
        var list = e.EnumerateObject().ToList();
        for (int i = 0; i < list.Count; i++)
            for (int k = 0; k < i; k++)
                if (list[k].Name == list[i].Name) throw new CadFormatException(file, where + "." + list[i].Name, "the key appears twice");
        return list;
    }

    private static string AsStr(JsonElement e, string file, string where)
    {
        if (e.ValueKind != JsonValueKind.String) throw new CadFormatException(file, where, "a string expected");
        return e.GetString() ?? "";
    }

    private static string Str(JsonElement o, string key, string file, string where, bool required, string fallback = "")
    {
        if (!o.TryGetProperty(key, out var e))
        {
            if (required) throw new CadFormatException(file, where, "missing");
            return fallback;
        }
        string s = AsStr(e, file, where);
        if (s.Length == 0) throw new CadFormatException(file, where, "empty");
        return s;
    }

    private static string[] Strs(JsonElement e, string file, string where)
    {
        if (e.ValueKind != JsonValueKind.Array) throw new CadFormatException(file, where, "an array of strings expected");
        return e.EnumerateArray().Select(x => AsStr(x, file, where)).ToArray();
    }

    private static float Num(JsonElement o, string key, string file, string where)
    {
        if (!o.TryGetProperty(key, out var e) || e.ValueKind != JsonValueKind.Number || !e.TryGetDouble(out double d) || !double.IsFinite(d))
            throw new CadFormatException(file, where + "." + key, "a number expected");
        return (float)d;
    }
}
