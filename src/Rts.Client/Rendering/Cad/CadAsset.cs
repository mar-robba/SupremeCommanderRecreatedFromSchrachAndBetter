using System.Diagnostics;
using System.Numerics;
using System.Text.Json;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, C2) A pose node of a CAD model: the static root (the hull: the pieces of no joint), a joint of the
/// kinematic sheet, or a virtual joint of the manifest. In the sheet's terms (CAD frame, mm, degrees); the matrices of
/// a pose are <see cref="CadPose"/>'s. Nodes come parents first.
/// </summary>
public sealed class CadNode
{
    /// <summary>The joint's name; "" = the static root.</summary>
    public string Name = "";
    /// <summary>Index of the parent node, −1 = the root itself (a sheet joint on the hull has parent 0).</summary>
    public int Parent = -1;
    /// <summary>A joint of the manifest (<c>virtualJoints</c>), not of the sheet.</summary>
    public bool Virtual;
    public CadJointKind Kind;
    /// <summary>The pivot as written: a literal in CAD mm (sheet joints, literal virtual pivots) or a marker on a piece.</summary>
    public CadPoint Pivot;
    /// <summary>(C3) The pivot in CAD mm at rest: the literal, or the marker's point (<see cref="CadMarkers"/>).</summary>
    public Vector3 PivotMm;
    /// <summary>Unit axis, CAD frame.</summary>
    public Vector3 Axis;
    public float Rest, Min, Max;
    /// <summary>The pieces this node moves itself (not its children's), by piece index.</summary>
    public int[] Pieces = [];

    public bool IsRoot => Parent < 0;
}

/// <summary>
/// (Track C) One CAD model as the game reads it: the folder <c>data/models/cad/NAME/</c> with <c>NAME.glb</c>,
/// <c>NAME.cinematica.txt</c> (both copied byte for byte by <c>tools/models/import_cad.py</c>) and the hand-written
/// <c>model.json</c>, read and checked against each other (C1), then (C2) the pose tree: the static root, the sheet's
/// joints, the manifest's virtual joints, the node of every piece and the team pieces. Scale-free: the game's model
/// frame at a blueprint's fit scale is <see cref="CadFrame"/>'s. Headless (no raylib). <see cref="TryGet"/> caches
/// one asset per folder for the session, a refusal included (one warning, then the manifest's fallback shape).
/// </summary>
public sealed class CadAsset
{
    public string Name = "";
    CadSkeleton? _skeleton;
    /// <summary>(S2) The bones it has on the card, made when first asked for.</summary>
    public CadSkeleton Skeleton => _skeleton ??= CadSkeleton.Of(this);
    public string Folder = "";
    public GlbModel Glb = null!;
    public KinematicSheet Sheet = null!;
    public CadManifest Manifest = new();
    /// <summary>Pose nodes, parents first: 0 = the static root, then the sheet's joints in sheet order, then the
    /// manifest's virtual joints in file order.</summary>
    public CadNode[] Nodes = [];
    /// <summary>Piece index → its pose node (the innermost joint after the virtual joints took their pieces).</summary>
    public int[] NodeOfPiece = [];
    /// <summary>Piece index → drawn in team colour (the manifest's <c>team</c> globs).</summary>
    public bool[] TeamPiece = [];
    /// <summary>Wall time of <see cref="Load"/> (the three files and the pose tree; printed, never gated).</summary>
    public double LoadMs;

    public static string Root => System.IO.Path.Combine(Rts.Sim.Data.DataPaths.FindDataRoot(), "models", "cad");
    /// <summary>(G1) A second folder of models, looked up after <see cref="Root"/>: <c>--cad-dir DIR</c>, or the stage's
    /// <c>cadlab/</c>; null (every other run) = none, so the heavy models of the library are never seen by a game.</summary>
    public static string? ExtraRoot;

    public static string Dir(string name) => Dir(name, Root, ExtraRoot);

    /// <summary>The folder of <paramref name="name"/>: in <paramref name="root"/>, or in <paramref name="extra"/> when the root has none, or
    /// (S3) when only the extra one has levels of detail (<c>--cad-dir cadlight</c> draws the light model in place of the one of <c>data/</c>).</summary>
    public static string Dir(string name, string root, string? extra)
    {
        string first = System.IO.Path.Combine(root, name);
        if (extra == null) return first;
        string second = System.IO.Path.Combine(extra, name);
        bool better = !Directory.Exists(first) ? Directory.Exists(second) : HasLevels(second, name) && !HasLevels(first, name);
        return better ? second : first;
    }

    static bool HasLevels(string dir, string name) => File.Exists(System.IO.Path.Combine(dir, name + CadLevels.Suffix));

    /// <summary>(S3) This model with the pieces of a level of detail: a level names a piece <c>[NODE/|BELT/pattino_K/]guscio[_squadra]</c>, and
    /// a pad stands on its belt's parent, as in the model itself.</summary>
    public CadAsset WithPieces(GlbModel glb)
    {
        CadSurface.Decode(glb); // a level of detail brings its own images
        var node = new int[glb.Pieces.Length];
        var team = new bool[glb.Pieces.Length];
        foreach (var p in glb.Pieces)
        {
            int slash = p.Path.LastIndexOf('/');
            string on = slash < 0 ? "" : p.Path[..slash];
            int pad = on.LastIndexOf("/pattino_", StringComparison.Ordinal);
            if (pad >= 0) on = Sheet.Belts.FirstOrDefault(b => b.Name == on[..pad])?.Parent ?? "";
            // (TX1) a hand-made level names its objects freely: the binding of the model itself (by name, the object's own first)
            int n = Glb.General && (slash < 0 || NodeIndex(on) < 0) ? BoundNode(p) : NodeIndex(on);
            if (n < 0) throw new CadFormatException(glb.File, p.NodeName, $"no joint '{on}'");
            (node[p.Index], team[p.Index]) = (n, TeamColour && p.Path.EndsWith("_squadra", StringComparison.Ordinal));
        }
        var nodes = Nodes.Select((n, k) => new CadNode
        {
            Name = n.Name, Parent = n.Parent, Virtual = n.Virtual, Kind = n.Kind, Pivot = n.Pivot, PivotMm = n.PivotMm, Axis = n.Axis,
            Rest = n.Rest, Min = n.Min, Max = n.Max, Pieces = Enumerable.Range(0, node.Length).Where(i => node[i] == k).ToArray(),
        }).ToArray();
        return new CadAsset { Name = Name, Folder = Folder, Glb = glb, Sheet = Sheet, Manifest = Manifest, Nodes = nodes, NodeOfPiece = node, TeamPiece = team };
    }

    /// <summary>The node a hand-made model puts an object of this name and these parents on: the first of them that is a piece
    /// of the model (its node, virtual joints and all) or has an <c>oggetto</c> line; the root without one.</summary>
    int BoundNode(GlbPiece piece)
    {
        foreach (string name in piece.Chain)
        {
            foreach (var own in Glb.Pieces) if (own.NodeName == name) return NodeOfPiece[own.Index];
            if (Sheet.ObjectJoint.TryGetValue(name, out var joint)) return NodeIndex(joint);
        }
        return 0;
    }

    /// <summary>Owner's decision (2026-12-29): a CAD or laboratory model is drawn as the laboratory defines it, with no team
    /// colour, until textured and playable models exist. The manifest's <c>team</c> and the levels' <c>_squadra</c> names are
    /// still read; true brings the team pieces back.</summary>
    public static readonly bool TeamColour = false;

    /// <summary>Index of the node named <paramref name="name"/>, −1 = none ("" = the root, 0).</summary>
    public int NodeIndex(string name)
    {
        for (int i = 0; i < Nodes.Length; i++) if (Nodes[i].Name == name) return i;
        return -1;
    }

    /// <summary>Whether node <paramref name="node"/> is <paramref name="ancestor"/> or below it.</summary>
    public bool IsUnder(int node, int ancestor)
    {
        for (int n = node; n >= 0; n = Nodes[n].Parent)
            if (n == ancestor) return true;
        return false;
    }

    /// <summary>The pieces fitted to a blueprint's footprint (<c>fitBox</c>): <c>static</c> = the root's, <c>all</c> = every piece.</summary>
    public bool InFitBox(int piece) => Manifest.FitBox == "all" || NodeOfPiece[piece] == 0;

    /// <summary>Bounds of the fit box in the CAD frame (metres).</summary>
    public (Vector3 Min, Vector3 Max) FitBoundsCad() => Glb.BoundsCad(p => InFitBox(p.Index));

    /// <summary>(G1b) How far (metres) the game raises a model so that nothing of it is under the ground at rest: a drawing's origin may be
    /// anywhere (the hip of a leg, the axis of a gun). Never lowers: a model drawn above its origin hovers there.</summary>
    public static float LiftM(float boxMinZ) => MathF.Max(0, -boxMinZ);

    /// <summary>Game units per metre that fit the fit box into <paramref name="size"/> (Visual.Size: X wide, Z long;
    /// track C decision D9).</summary>
    public float FitScale(Vector3 size)
    {
        var (min, max) = FitBoundsCad();
        return FitScale(size, min, max);
    }

    /// <summary>The same from the fit box alone (CAD frame, metres): the one rule of the scale a model is drawn at, with no side of
    /// <paramref name="size"/> under 0.1 (<see cref="CadTestUnits"/> asks it too, so hit box and muzzles follow the drawing).</summary>
    public static float FitScale(Vector3 size, Vector3 fitMin, Vector3 fitMax) =>
        CadFrame.FitScale(MathF.Max(0.1f, size.X), MathF.Max(0.1f, size.Z), fitMax.Y - fitMin.Y, fitMax.X - fitMin.X);

    /// <summary>Reads the three files of <paramref name="name"/> (from <paramref name="dir"/>, default
    /// <see cref="Dir"/>) and builds the pose tree; throws <see cref="CadFormatException"/> on a broken contract,
    /// <see cref="IOException"/> when a file is missing.</summary>
    public static CadAsset Load(string name, string? dir = null)
    {
        var sw = Stopwatch.StartNew();
        dir ??= Dir(name);
        var glb = GlbReader.Read(System.IO.Path.Combine(dir, name + ".glb"));
        var sheet = KinematicSheet.Of(dir, name, glb);
        string json = System.IO.Path.Combine(dir, "model.json");
        string[] unknown = [];
        var manifest = System.IO.File.Exists(json) ? CadManifest.Load(json) : CadManifest.Default(name, glb, sheet, out unknown); // (G1)
        if (unknown.Length > 0) Console.WriteLine($"cad: WARNING '{name}' uses materials outside the library ({string.Join(", ", unknown)}): drawn as '{CadManifest.NeutralPalette}'");
        if (sheet.Belts.Length > 0) Console.WriteLine($"cad: '{name}' has {sheet.Belts.Length} tracks ({sheet.Belts.Sum(b => b.Pads.Length)} pads): they stand still until module G4");
        if (manifest.Name != name) throw new CadFormatException(manifest.File, "name", $"'{manifest.Name}', the folder is '{name}'");
        manifest.Check(glb, sheet);
        CadSurface.Decode(glb);
        var a = new CadAsset { Name = name, Folder = dir, Glb = glb, Sheet = sheet, Manifest = manifest };
        a.BuildTree();
        a.LoadMs = sw.Elapsed.TotalMilliseconds;
        return a;
    }

    /// <summary>The pose tree (rules of <see cref="CadManifest.Check"/>, which already refused anything that breaks them).</summary>
    private void BuildTree()
    {
        var nodes = new List<CadNode> { new() { Name = "", Parent = -1, Pivot = new CadPoint(CadPointKind.Literal, default, 0, 0, "") } };
        foreach (var j in Sheet.Joints)
            nodes.Add(new CadNode
            {
                Name = j.Name, Parent = j.ParentIndex < 0 ? 0 : j.ParentIndex + 1, Kind = j.Kind,
                Pivot = new CadPoint(CadPointKind.Literal, j.PivotMm, 0, 0, ""), Axis = j.Axis, Rest = j.Rest, Min = j.Min, Max = j.Max,
            });
        Nodes = nodes.ToArray(); // NodeIndex below reads the nodes added so far
        var node = new int[Glb.Pieces.Length];
        for (int i = 0; i < node.Length; i++) node[i] = Sheet.PieceJoint.TryGetValue(i, out var jn) ? NodeIndex(jn) : 0;
        foreach (var v in Manifest.VirtualJoints)
        {
            int index = nodes.Count;
            nodes.Add(new CadNode
            {
                Name = v.Name, Parent = NodeIndex(v.Parent), Virtual = true, Kind = v.Kind, Pivot = v.Pivot, Axis = v.Axis,
                Rest = v.Rest, Min = v.Min, Max = v.Max,
            });
            Nodes = nodes.ToArray();
            foreach (var p in Glb.Pieces)
                if (v.Pieces.Any(g => CadManifest.GlobMatch(g, p.Path))) node[p.Index] = index;
        }
        for (int n = 0; n < Nodes.Length; n++)
        {
            var list = new List<int>();
            for (int i = 0; i < node.Length; i++) if (node[i] == n) list.Add(i);
            Nodes[n].Pieces = list.ToArray();
        }
        NodeOfPiece = node;
        foreach (var n in Nodes)
        {
            var at = CadMarkers.Resolve(this, n.Pivot).PointsMm;
            if (at.Length != 1) throw new CadFormatException(Manifest.File, $"virtualJoints '{n.Name}'", $"the pivot '{n.Pivot}' has {at.Length} points, one expected");
            n.PivotMm = at[0];
        }
        TeamPiece = Glb.Pieces.Select(p => TeamColour && Manifest.Team.Any(g => CadManifest.GlobMatch(g, p.Path))).ToArray();
    }

    // ------------------------------------------------------------------ the session cache

    private static readonly object Lock = new(), Loading = new(); // (G1b) two: a peek never waits for a load
    private static readonly Dictionary<string, (CadAsset? Asset, string Error)> Cache = new(StringComparer.Ordinal);
    /// <summary>Warnings printed so far (one per folder that failed to load; tests read it).</summary>
    public static int Warnings { get; private set; }

    /// <summary>The asset <paramref name="name"/> (from <paramref name="dir"/>, default <see cref="Dir"/>), loaded once
    /// per folder for the session. False = it cannot load: <paramref name="error"/> names the file and the key, and
    /// the first failure of a folder printed one warning.</summary>
    public static bool TryGet(string name, out CadAsset? asset, out string error, string? dir = null)
    {
        if (TryPeek(name, out asset, out error, dir)) return asset != null;
        dir = System.IO.Path.GetFullPath(dir ?? Dir(name));
        lock (Loading)
        {
            if (!TryPeek(name, out asset, out error, dir))
            {
                (CadAsset? Asset, string Error) hit;
                try { hit = (Load(name, dir), ""); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
                {
                    hit = (null, e.Message);
                    Warnings++;
                    Console.WriteLine($"cad: WARNING the model '{name}' cannot load ({e.Message}); drawing its fallback shape '{FallbackOf(name, dir)}'");
                }
                lock (Lock) Cache[dir] = hit;
                (asset, error) = hit;
            }
            return asset != null;
        }
    }

    /// <summary>(G1b) What <see cref="TryGet"/> found before, without loading anything: false = nobody asked for this model yet
    /// (or its load is still running), true with a null <paramref name="asset"/> = it cannot load.</summary>
    public static bool TryPeek(string name, out CadAsset? asset, out string error, string? dir = null)
    {
        dir = System.IO.Path.GetFullPath(dir ?? Dir(name));
        lock (Lock)
        {
            bool known = Cache.TryGetValue(dir, out var hit);
            (asset, error) = known ? hit : (null, "");
            return known;
        }
    }

    /// <summary>The shape drawn when the asset cannot load or the CAD switch is off: the manifest's
    /// <c>fallbackShape</c>, read leniently (a manifest that fails its checks still names it); "" = none (the
    /// default box).</summary>
    public static string FallbackOf(string name, string? dir = null) => ManifestText(name, "fallbackShape", dir);

    /// <summary>One text key of a <c>model.json</c>, read leniently and without the model; "" = none.</summary>
    public static string ManifestText(string name, string key, string? dir = null)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(dir ?? Dir(name), "model.json")));
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(key, out var f)
                   && f.ValueKind == JsonValueKind.String ? f.GetString() ?? "" : "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return ""; }
    }

    /// <summary>The model folders of <see cref="Root"/> (those with a <c>model.json</c>) and of <see cref="ExtraRoot"/>, by name.</summary>
    public static string[] Names() => Names(Root, ExtraRoot);

    /// <summary>The model folders of <paramref name="root"/> with a <c>model.json</c> and those of <paramref name="extra"/> with a glb.</summary>
    public static string[] Names(string root, string? extra)
    {
        var names = Directory.Exists(root) ? Directory.GetDirectories(root).Where(d => File.Exists(System.IO.Path.Combine(d, "model.json"))) : [];
        if (extra != null && Directory.Exists(extra)) names = names.Concat(Directory.GetDirectories(extra).Where(IsModelFolder));
        return names.Select(d => System.IO.Path.GetFileName(d)).Distinct().Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>(G1) <c>NAME/</c> holds <c>NAME.glb</c> (the only file a model must have).</summary>
    public static bool IsModelFolder(string dir)
    {
        string name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(dir));
        return File.Exists(System.IO.Path.Combine(dir, name + ".glb"));
    }

    // ------------------------------------------------------------------ the visible surface

    /// <summary>
    /// The share of the model's visible surface (at rest) that the pieces <paramref name="filter"/> keeps cover: the
    /// model is rasterised with a depth buffer from above and from the four sides (<paramref name="res"/> pixels over
    /// its longest side, orthographic), and each covered pixel counts for the piece seen there. A triangle smaller than
    /// a pixel still marks its centroid's pixel. Used to tune the manifest's <c>team</c> globs (track C: 15-25 %).
    /// </summary>
    public float VisibleShare(Func<int, bool> filter, int res = 192)
    {
        var (seen, all) = VisiblePixels(Glb, res);
        long hit = 0;
        for (int i = 0; i < seen.Length; i++) if (filter(i)) hit += seen[i];
        return all == 0 ? 0 : (float)hit / all;
    }

    /// <summary>The same rasterisation, counted per piece: the pixels each one covers, and all covered pixels.</summary>
    public static (long[] PerPiece, long All) VisiblePixels(GlbModel Glb, int res = 192)
    {
        var (min, max) = Glb.BoundsCad();
        var ext = max - min;
        float px = MathF.Max(ext.X, MathF.Max(ext.Y, ext.Z)) / res;
        var world = Glb.Pieces.Select(p => p.Positions.Select(v => Vector3.Transform(v, p.Local)).ToArray()).ToArray();
        var perPiece = new long[Glb.Pieces.Length];
        long all = 0;
        // (u axis, v axis, depth axis, depth sign): top (+Z down), left (+Y), right (−Y), front (+X), back (−X)
        foreach (var (u, v, d, sign) in new[] { (0, 1, 2, 1f), (0, 2, 1, 1f), (0, 2, 1, -1f), (1, 2, 0, 1f), (1, 2, 0, -1f) })
        {
            int w = (int)MathF.Ceiling(ext[u] / px) + 1, h = (int)MathF.Ceiling(ext[v] / px) + 1;
            var depth = new float[w * h];
            Array.Fill(depth, float.NegativeInfinity);
            var owner = new int[w * h];
            Array.Fill(owner, -1);
            for (int pi = 0; pi < world.Length; pi++)
            {
                var pos = world[pi];
                var idx = Glb.Pieces[pi].Indices;
                for (int t = 0; t + 2 < idx.Length; t += 3)
                    Raster(pos[idx[t]], pos[idx[t + 1]], pos[idx[t + 2]], pi);
            }
            for (int k = 0; k < owner.Length; k++)
                if (owner[k] >= 0) { all++; perPiece[owner[k]]++; }

            void Raster(Vector3 a, Vector3 b, Vector3 c, int piece)
            {
                float ax = (a[u] - min[u]) / px, ay = (a[v] - min[v]) / px, az = sign * a[d];
                float bx = (b[u] - min[u]) / px, by = (b[v] - min[v]) / px, bz = sign * b[d];
                float cx = (c[u] - min[u]) / px, cy = (c[v] - min[v]) / px, cz = sign * c[d];
                float area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
                int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(ax, MathF.Min(bx, cx)))), x1 = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(ax, MathF.Max(bx, cx))));
                int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(ay, MathF.Min(by, cy)))), y1 = Math.Min(h - 1, (int)MathF.Ceiling(MathF.Max(ay, MathF.Max(by, cy))));
                bool any = false;
                if (MathF.Abs(area) > 1e-9f)
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float qx = x + 0.5f, qy = y + 0.5f;
                            float l0 = ((bx - qx) * (cy - qy) - (cx - qx) * (by - qy)) / area;
                            float l1 = ((cx - qx) * (ay - qy) - (ax - qx) * (cy - qy)) / area;
                            float l2 = 1 - l0 - l1;
                            if (l0 < 0 || l1 < 0 || l2 < 0) continue;
                            any = true;
                            Put(x, y, l0 * az + l1 * bz + l2 * cz, piece);
                        }
                if (!any) Put((int)((ax + bx + cx) / 3), (int)((ay + by + cy) / 3), (az + bz + cz) / 3, piece);
            }

            void Put(int x, int y, float z, int piece)
            {
                if ((uint)x >= (uint)w || (uint)y >= (uint)h) return;
                int k = y * w + x;
                if (z > depth[k]) { depth[k] = z; owner[k] = piece; }
            }
        }
        return (perPiece, all);
    }
}
