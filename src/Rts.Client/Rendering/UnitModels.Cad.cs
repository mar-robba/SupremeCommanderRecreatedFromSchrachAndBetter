using System.Numerics;
using Rts.Platform;
using Rts.Client.Rendering.Cad;
using Rts.Sim.Data;

namespace Rts.Client.Rendering;

/// <summary>
/// (Track C, C2) The shape <c>cad:NAME</c>: a blueprint drawn with the CAD model of <c>data/models/cad/NAME/</c>
/// (rendering.md "CAD models"). <see cref="Builders"/> gives its proxy (<see cref="CadProxy"/>: body, turret at the
/// turret joint, the barrels as the part <c>barrel0</c>), so every path that reads a model's meshes works unchanged;
/// <see cref="Build"/> adds <see cref="UnitModel.Jointed"/>, the jointed model on the GPU (<see cref="CadMesh"/>, shared
/// per asset and scale for the session), drawn by <c>UnitRenderer.Cad.cs</c>. The CAD switch off, or an asset that
/// cannot load (one warning), gives the manifest's fallback shape instead (the procedural Nitrous for the hover tank).
/// Built at the blueprint's fit scale (track C decision D9), uniform.
/// </summary>
public static partial class UnitModels
{
    public const string CadPrefix = "cad:";

    /// <summary>The game palette of the manifest's <c>materials</c> (<see cref="CadManifest.PaletteNames"/>):
    /// colour + material tag of the unit shader.</summary>
    public static Colour CadPalette(string entry) => entry switch
    {
        "hull" => Hull,
        "hull_dark" => HullDark,
        "dark" => new Colour((byte)50, (byte)53, (byte)58, Materials.UnitMaterials.TagDark),
        "metal_light" => HullLight,
        "barrel" => new Colour((byte)62, (byte)65, (byte)70, Materials.UnitMaterials.TagDark),
        "black" => Black,
        "hazard" => Mat.M(196, 158, 52),
        "glow_warm" => GlowY,
        "glow_energy" => GlowC,
        "glass" => Glass,
        _ => Hull,
    };

    /// <summary>Per piece its vertex colour: the team colour for the manifest's <c>team</c> pieces, else its
    /// material's palette entry.</summary>
    public static Colour[] CadColors(CadAsset a) =>
        a.Glb.Pieces.Select(p => a.TeamPiece[p.Index] ? Team
            : a.Manifest.PaletteOf(p.Material) is { } named ? CadPalette(named) : OwnOf(a.Glb, p) ?? CadPalette("hull")).ToArray();

    /// <summary>(TX1) A hand-made glb's material without a palette name: its own base colour, factor × the mean of its image (of
    /// the piece's first face; OpenGL and the stand-in show this, the Vulkan unit shaders read the material per face).</summary>
    private static Colour? OwnOf(GlbModel glb, GlbPiece p)
    {
        if (!glb.General || p.FaceMaterial.Length == 0 || p.FaceMaterial[0] < 0) return null;
        var s = glb.Surfaces[p.FaceMaterial[0]];
        var c = CadSurface.Shown(s.BaseColour);
        if (s.Base is { } image) // its 1×1 size, gamma encoded like the factor, multiplied as the shader does
            c *= new Vector4(image.Mips[^1][0], image.Mips[^1][1], image.Mips[^1][2], 255) / 255f;
        return new Colour((byte)Math.Clamp(c.X * 255 + 0.5f, 0, 255), (byte)Math.Clamp(c.Y * 255 + 0.5f, 0, 255), (byte)Math.Clamp(c.Z * 255 + 0.5f, 0, 255), (byte)255);
    }

    /// <summary>The asset name of a <c>cad:NAME</c> shape (false = another shape).</summary>
    public static bool IsCadShape(string shape, out string name)
    {
        name = shape.StartsWith(CadPrefix, StringComparison.Ordinal) ? shape[CadPrefix.Length..] : "";
        return name.Length > 0;
    }

    /// <summary>The shape drawn for a shape: a <c>cad:NAME</c> whose asset loads stays while <paramref name="cadOn"/>,
    /// else the asset's fallback shape ("" = the default box); any other shape is itself.</summary>
    public static string DrawnShape(string shape, bool cadOn)
    {
        if (!IsCadShape(shape, out var name)) return shape;
        if (!cadOn) return CadAsset.FallbackOf(name); // the switch off never reads the 28 MB asset
        return CadAsset.TryGet(name, out _, out _) ? shape : CadAsset.FallbackOf(name);
    }

    /// <summary>The shape <see cref="Build"/> and <see cref="Builders"/> draw for <paramref name="bp"/>: its swap or
    /// Visual.Shape (<see cref="ShapeOf"/>) with the CAD switch and fallback applied.</summary>
    public static string DrawnShape(UnitBlueprint bp) => DrawnShape(ShapeOf(bp), UnitRenderer.CadOn);

    /// <summary>The asset and fit scale of a <c>cad:</c> shape that loads (false = another shape or a failed asset).</summary>
    private static bool CadOf(UnitBlueprint bp, string shape, out CadAsset asset, out float scale)
    {
        asset = null!;
        scale = 0;
        if (!IsCadShape(shape, out var name) || !CadAsset.TryGet(name, out var a, out _)) return false;
        asset = a!;
        scale = a!.FitScale(bp.Visual.Size);
        return true;
    }

    private static readonly object CadLock = new();
    private static readonly Dictionary<(string Folder, float Scale), CadProxyResult> CadProxies = new();
    private static readonly Dictionary<(string Folder, float Scale), CadMesh> CadMeshes = new();
    /// <summary>(C2) <c>--cad-info</c>: print each jointed model's numbers when it is built.</summary>
    public static bool CadInfo;

    /// <summary>The proxy of a <c>cad:</c> shape at the blueprint's scale (cached per asset and scale; the builders are
    /// copied, since <see cref="Build"/> splits the parts off them).</summary>
    private static CadProxyResult CadProxyOf(CadAsset a, float scale, bool turret)
    {
        lock (CadLock)
        {
            var key = (a.Folder + (turret ? "|t" : "|b"), scale);
            if (!CadProxies.TryGetValue(key, out var p))
                CadProxies[key] = p = CadProxy.Build(a, scale, CadColors(a), turret, 0.48f * scale);
            return p;
        }
    }

    /// <summary>The proxy into <paramref name="b"/> (body) and the returned turret builder; its pivot into
    /// <paramref name="pivots"/>. No AO bake, no automatic skin (track C decision D5).</summary>
    private static MeshBuilder? CadShape(UnitBlueprint bp, string shape, MeshBuilder b, List<Vector3> pivots, bool hasWeapon)
    {
        b.Plain = true;
        b.SkipAo();
        if (!CadOf(bp, shape, out var a, out float s)) return null;
        var p = CadProxyOf(a, s, hasWeapon);
        var lift = LiftOf(a, s);
        CopyInto(p.Body, b, lift);
        if (p.Turret == null) return null;
        var t = MeshBuilder.Unskinned();
        CopyInto(p.Turret, t, default); // about its pivot
        if (p.Turret.Parts != null) t.Parts = new List<PartMark>(p.Turret.Parts);
        pivots.Add(p.TurretPivot + lift);
        return t;
    }

    /// <summary>(G1b) <see cref="CadAsset.LiftM"/> in the model frame, the same for the proxy and the jointed model.</summary>
    private static Vector3 LiftOf(CadAsset a, float scale) => new(0, CadAsset.LiftM(a.Glb.BoundsCad().Min.Z) * scale, 0);

    private static void CopyInto(MeshBuilder src, MeshBuilder dst, Vector3 lift)
    {
        int n = src.VertexCount;
        var pos = new Vector3[n];
        var nrm = new Vector3[n];
        var col = new Colour[n];
        for (int i = 0; i < n; i++) { pos[i] = src.Positions[i] + lift; nrm[i] = src.NormalAt(i); col[i] = src.ColorAt(i); }
        var idx = new int[src.Indices.Count];
        for (int i = 0; i < idx.Length; i++) idx[i] = src.Indices[i];
        dst.AddVertices(pos, nrm, col, idx);
    }

    /// <summary>Cull radius of a <c>cad:</c> model about (0, (minY + maxY) / 2, 0) at any pose within its joints'
    /// limits (0 = another shape): per piece, its farthest vertex from its node's pivot plus the chain of pivots to the
    /// root (each joint's pivot from its parent's, a translation joint its travel), a bound that holds at every pose.</summary>
    internal static float CadRadius(UnitBlueprint bp, string shape, float minY, float maxY)
    {
        if (!CadOf(bp, shape, out var a, out float s)) return 0;
        var centre = new Vector3(0, 0.5f * (minY + maxY), 0) - LiftOf(a, s); // the pieces below are not lifted
        var pivot = a.Nodes.Select(n => n.IsRoot ? centre : n.Pivot.Kind == CadPointKind.Literal ? CadFrame.PointMm(n.Pivot.LiteralMm, s) : centre).ToArray();
        var reach = new float[a.Nodes.Length]; // the farthest the node's pivot can get from the centre
        for (int n = 1; n < a.Nodes.Length; n++)
        {
            var nd = a.Nodes[n];
            float travel = nd.Kind == CadJointKind.Translation ? MathF.Max(MathF.Abs(nd.Max - nd.Rest), MathF.Abs(nd.Min - nd.Rest)) * CadFrame.MmToM * s : 0;
            reach[n] = reach[nd.Parent] + Vector3.Distance(pivot[n], pivot[nd.Parent]) + travel;
        }
        float r = 0;
        foreach (var p in a.Glb.Pieces)
        {
            int n = a.NodeOfPiece[p.Index];
            var xf = CadFrame.PieceToModel(p.Local, s);
            float far = 0;
            foreach (var v in p.Positions) far = MathF.Max(far, Vector3.Distance(Vector3.Transform(v, xf), pivot[n]));
            r = MathF.Max(r, reach[n] + far);
        }
        return r * 1.02f;
    }

    /// <summary>The jointed model of a <c>cad:</c> shape for <see cref="Build"/> (null = another shape or a failed
    /// asset); built and uploaded once per asset and scale for the session (needs the GL context).</summary>
    private static CadMesh? CadJointed(UnitBlueprint bp, string shape)
    {
        if (!CadOf(bp, shape, out var a, out float s)) return null;
        lock (CadLock)
        {
            var key = (a.Folder, s);
            if (CadMeshes.TryGetValue(key, out var m)) return m;
            return CadMeshes[key] = MakeJointed(bp, a, s, keep: false);
        }
    }

    /// <summary>(Vulkan) The same with its chunks in <see cref="CadMesh.Kept"/> for <see cref="ModelMesh.Jointed"/>, made anew for each game: the pool belongs to one.</summary>
    public static CadMesh? KeptJointed(UnitBlueprint bp)
    {
        if (!CadOf(bp, ShapeOf(bp), out var a, out float s)) return null;
        lock (CadLock) return MakeJointed(bp, a, s, keep: true);
    }

    private static CadMesh MakeJointed(UnitBlueprint bp, CadAsset a, float s, bool keep)
    {
        var levels = keep ? CadLevels.Drawable(a) : [];
        var m = CadMesh.Build(a, s, CadColors(a), keep, levels);
        m.Pose.Root = Matrix4x4.CreateTranslation(LiftOf(a, s));
        var proxy = CadProxyOf(a, s, bp.Weapons.Length > 0);
        Console.WriteLine($"cad: {a.Name} for {bp.Id} at {s:0.0000} u/m: {a.Glb.Pieces.Length} pieces, {m.Vertices:N0} vertices, {m.Triangles:N0} triangles, " +
                          $"{a.Nodes.Length} nodes, {m.Chunks.Length} chunks; load {a.LoadMs:F0} ms (glb {a.Glb.ReadMs:F0}), chunks {m.BuildMs:F0} ms, " +
                          $"upload {m.UploadMs:F0} ms; proxy {proxy.Vertices:N0} vertices, cell {proxy.Cell:0.0000} u, {proxy.BuildMs:F0} ms");
        foreach (var problem in CadDebug.Problems(a, CadDebug.Pose, CadDebug.Clip)) Console.WriteLine($"cad: WARNING {problem}");
        if (m.Coarse.Length > 0)
            Console.WriteLine($"cad: {a.Name}: levels of detail " + string.Join(", ", m.Coarse.Select(l =>
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"{l.Number} = {l.Triangles:N0} triangles from {UnitLod.SwitchDistance(l.Error, UnitLod.PixelsAtUnitDistance(1080, 2.414f), 1):0} u"))) + " (at 1080 lines)");
        if (CadInfo) PrintCadInfo(a, m, proxy);
        return m;
    }

    /// <summary><c>--cad-info</c>: the pose nodes with their pieces, vertices and chunks, the team share.</summary>
    private static void PrintCadInfo(CadAsset a, CadMesh m, CadProxyResult proxy)
    {
        Console.WriteLine($"cad-info: {a.Name}: folder {a.Folder}; glb {a.Glb.Bytes / 1e6:F1} MB, {a.Glb.Primitives:N0} faces; sheet {a.Sheet.Joints.Length} joints, " +
                          $"{a.Sheet.Clips.Length} clips, {a.Sheet.KeyCount} keys; fit box {a.Manifest.FitBox}, fallback '{a.Manifest.FallbackShape}', stand-in '{a.Manifest.StandIn}'");
        for (int n = 0; n < a.Nodes.Length; n++)
        {
            var nd = a.Nodes[n];
            int verts = nd.Pieces.Sum(p => a.Glb.Pieces[p].VertexCount);
            Console.WriteLine($"cad-info:   node {n,2} {(nd.IsRoot ? "(static hull)" : nd.Name),-40} parent {nd.Parent,2} {(nd.Virtual ? "virtual " : "")}{(nd.IsRoot ? "" : nd.Kind.ToString().ToLowerInvariant())} " +
                              $"pieces {nd.Pieces.Length,3}, vertices {verts,7:N0}, chunks {m.ChunksOfNode[n].Length}");
        }
        Console.WriteLine($"cad-info:   team pieces {a.TeamPiece.Count(t => t)}, visible team share {a.VisibleShare(i => a.TeamPiece[i]):P1}; proxy turret node {proxy.TurretNode}, barrel node {proxy.BarrelNode}, " +
                          $"{proxy.Triangles:N0} triangles");
    }
}
