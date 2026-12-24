using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Client.Rendering.Materials;

namespace Rts.Client.Rendering;

/// <summary>
/// (Owner session 2026-11-17) A detail-texture skin for the faces of a unit mesh: <see cref="Layer"/> = layer of the
/// detail atlas + 1 (0 = none, the face stays plain vertex colour; see <see cref="DetailLayers"/>), <see cref="Tile"/>
/// = world units per repeat of the pattern, <see cref="Rot"/> = rotation of the pattern on the face (radians),
/// <see cref="Anchor"/> = the pattern starts at the face's corner (panel seams line up with the face's edges) instead
/// of continuing across faces, <see cref="Paint"/> = the layer's alpha paints the face in two colours (the face's
/// colour where alpha is 1, near black where 0: hazard stripes on a yellow face) instead of its usual meaning.
/// </summary>
public readonly record struct Skin(int Layer, float Tile = 2f, float Rot = 0f, bool Anchor = true, bool Paint = false)
{
    public static readonly Skin None = default;
    /// <summary>The skin of a named detail layer (none when the atlas lacks it).</summary>
    public static Skin Of(string layer, float tile = 2f, float rot = 0f, bool anchor = true, bool paint = false) => new(DetailLayers.Index(layer), tile, rot, anchor, paint);
}

/// <summary>
/// Detail-texture data of <see cref="MeshBuilder"/> (owner session 2026-11-17). A skinned face gets, per vertex:
/// <c>texcoord</c> = planar UV on the face in world units (top and bottom faces: model x, z; other faces: a horizontal
/// axis along the face and its up axis), <c>texcoord2</c> = (layer + 1, ±1 / tile; negative = paint mode),
/// <c>tangent</c> = the distances to
/// up to four edges of the face polygon (world units, 1000 = no edge). The distance to an edge's line is linear on
/// the face, so the interpolated value is exact: the unit shader reads min(tangent) as "distance to the nearest edge"
/// for fake bevels and edge wear. Quads and triangles keep shared corners; bigger polygons are split into separate
/// fan triangles, each with the four polygon edges it can be near. Meshes without skinned faces upload none of these
/// arrays.
/// (V3) Automatic skins: a builder created inside <see cref="BeginAuto"/> (UnitModels.Build with unit materials on)
/// and given no hand skin (<see cref="MapSkin"/>, <see cref="Skin"/>) skins every face from the pure table
/// <see cref="UnitMaterials.For"/>: <c>texcoord2</c> = (−(layer + 1), 1 / tile), projected object-space triplanar in
/// the shader (no planar UV, <c>texcoord</c> = 0); faces the table leaves bare get (0, 0). Edge distances as above for
/// triangles and quads at least <see cref="AutoEdgeMinWidth"/> wide (narrow facets of round parts get none, so they
/// do not turn into one bevel); bigger polygons keep shared fan corners and no edges.
/// </summary>
public sealed partial class MeshBuilder
{
    private const float NoEdge = 1000f;
    private readonly List<Vector2> _uv = new();
    private readonly List<Vector2> _sk = new();
    private readonly List<Vector4> _edge = new();
    private bool _hasSkin;
    private bool _aoBaked;
    private Dictionary<uint, Skin>? _skinByColor;

    /// <summary>(V3) Narrowest face (world units) that gets edge distances for bevels under an automatic skin.</summary>
    public const float AutoEdgeMinWidth = 0.12f;

    private readonly record struct AutoCtx(MaterialStyle Style, float MaxDim);
    [ThreadStatic] private static AutoCtx? _autoScope;
    private readonly AutoCtx? _auto = _autoScope;

    private sealed class AutoScope(AutoCtx? prev) : IDisposable
    {
        public void Dispose() => _autoScope = prev;
    }

    /// <summary>(V3) Builders created on this thread until the result is disposed skin their faces automatically
    /// (style of the model, its longest side in world units).</summary>
    public static IDisposable BeginAuto(MaterialStyle style, float maxDim)
    {
        var prev = _autoScope;
        _autoScope = new AutoCtx(style, MathF.Max(0.1f, maxDim));
        return new AutoScope(prev);
    }

    /// <summary>(Owner session 2026-12-12) Plain faces: this builder's faces get no automatic detail layer (no panels,
    /// plates, louvres or grain: smooth painted surfaces), while the AO and the faction tone are still baked
    /// (<see cref="BakeAo"/>) and hand skins still apply. Set by a model that asks for it (UnitModels.Nitrous.cs).</summary>
    public bool Plain;

    /// <summary>(V3) True when faces without a hand skin get an automatic one.</summary>
    public bool AutoSkins => _auto != null && !Plain && _skinByColor == null && Skin.Layer <= 0;

    /// <summary>Skin of the faces whose colour has no entry in <see cref="MapSkin"/>.</summary>
    public Skin Skin;

    /// <summary>True when at least one face has a skin.</summary>
    public bool HasSkin => _hasSkin;

    /// <summary>Faces of colour <paramref name="c"/> (rgb and material tag) get <paramref name="s"/>: a palette becomes a
    /// set of materials.</summary>
    public void MapSkin(Colour c, Skin s) => (_skinByColor ??= new())[Key(c)] = s;

    private static uint Key(Colour c) => (uint)c.R | (uint)c.G << 8 | (uint)c.B << 16 | (uint)c.A << 24;

    private Skin SkinFor(Colour c) => _skinByColor != null && _skinByColor.TryGetValue(Key(c), out var s) ? s : Skin;

    private void AddNoSkin()
    {
        _uv.Add(Vector2.Zero);
        _sk.Add(Vector2.Zero);
        _edge.Add(new Vector4(NoEdge));
    }

    /// <summary>(V3) A face under an automatic skin (see the type summary); <paramref name="area"/> in world units².</summary>
    private void AutoFace(ReadOnlySpan<Vector3> pts, Colour c, Vector3 n, bool flip, Vector3 center, float area)
    {
        var a = _auto!.Value;
        var auto = UnitMaterials.For(a.Style, UnitMaterials.KindOf(c.R, c.G, c.B, c.A), UnitMaterials.FacingOf(n), area, a.MaxDim);
        int layer = auto.Layer.Length == 0 ? 0 : DetailLayers.Index(auto.Layer);
        if (layer == 0 && auto.Fallback.Length > 0) layer = DetailLayers.Index(auto.Fallback);
        var sk = layer > 0 ? new Vector2(-layer, 1f / MathF.Max(1e-3f, auto.Tile)) : Vector2.Zero;
        bool edges = pts.Length <= 4 && MinWidth(pts) >= AutoEdgeMinWidth;
        SkinnedFace(pts, c, n, flip, center, new Skin(0, auto.Tile, 0, false), sk, edges);
    }

    /// <summary>Smallest extent of a polygon across one of its edges (its narrowest width), world units.</summary>
    public static float MinWidth(ReadOnlySpan<Vector3> pts)
    {
        int k = pts.Length;
        float best = float.MaxValue;
        for (int j = 0; j < k; j++)
        {
            var e = pts[(j + 1) % k] - pts[j];
            float el = e.Length();
            if (el < 1e-6f) continue;
            e /= el;
            float w = 0;
            foreach (var p in pts) { var d = p - pts[j]; w = MathF.Max(w, (d - Vector3.Dot(d, e) * e).Length()); }
            best = MathF.Min(best, w);
        }
        return best == float.MaxValue ? 0 : best;
    }

    private void SkinnedFace(ReadOnlySpan<Vector3> pts, Colour c, Vector3 n, bool flip, Vector3 center, Skin skin)
        => SkinnedFace(pts, c, n, flip, center, skin, new Vector2(skin.Layer, (skin.Paint ? -1f : 1f) / MathF.Max(1e-3f, skin.Tile)), true); // sign = paint mode

    /// <summary>Writes a skinned face: <paramref name="sk"/> = its texcoord2, <paramref name="edges"/> = edge
    /// distances (false: polygons of any size keep shared fan corners and get <see cref="NoEdge"/>). Planar UVs only
    /// for hand skins (skin.Layer &gt; 0).</summary>
    private void SkinnedFace(ReadOnlySpan<Vector3> pts, Colour c, Vector3 n, bool flip, Vector3 center, Skin skin, Vector2 sk, bool edges)
    {
        _hasSkin = true;
        int k = pts.Length;
        bool planar = skin.Layer > 0;
        Vector3 ua, va;
        if (MathF.Abs(n.Y) > 0.75f) { ua = Vector3.UnitX; va = Vector3.UnitZ; }
        else { ua = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, n)); va = Vector3.Cross(n, ua); }
        if (skin.Rot != 0)
        {
            float cs = MathF.Cos(skin.Rot), sn = MathF.Sin(skin.Rot);
            (ua, va) = (ua * cs + va * sn, va * cs - ua * sn);
        }
        float u0 = 0, v0 = 0;
        if (skin.Anchor)
        {
            u0 = v0 = float.MaxValue;
            foreach (var p in pts) { u0 = MathF.Min(u0, Vector3.Dot(p, ua)); v0 = MathF.Min(v0, Vector3.Dot(p, va)); }
        }
        // Inward normals of the polygon's edges, in the face plane (zero for a degenerate edge).
        Span<Vector3> m = stackalloc Vector3[k];
        for (int j = 0; j < k; j++)
        {
            var mj = Vector3.Cross(n, pts[(j + 1) % k] - pts[j]);
            float l = mj.Length();
            if (l < 1e-6f) { m[j] = Vector3.Zero; continue; }
            mj /= l;
            if (Vector3.Dot(mj, center - pts[j]) < 0) mj = -mj;
            m[j] = mj;
        }
        Vector2 Uv(Vector3 p) => planar ? new(Vector3.Dot(p, ua) - u0, Vector3.Dot(p, va) - v0) : Vector2.Zero;
        float Dist(Vector3 p, int j, ReadOnlySpan<Vector3> pp, ReadOnlySpan<Vector3> mm) =>
            mm[j] == Vector3.Zero ? NoEdge : MathF.Max(0f, Vector3.Dot(p - pp[j], mm[j]));

        if (k <= 4 || !edges)
        {
            if (_pos.Count + k > 65535) throw new InvalidOperationException("mesh too large for 16-bit indices");
            int baseIdx = _pos.Count;
            foreach (var p in pts)
            {
                _pos.Add(p); _nrm.Add(n); _col.Add(c);
                _uv.Add(Uv(p)); _sk.Add(sk);
                _edge.Add(!edges ? new Vector4(NoEdge)
                    : new Vector4(Dist(p, 0, pts, m), Dist(p, 1, pts, m), Dist(p, 2, pts, m), k > 3 ? Dist(p, 3, pts, m) : NoEdge));
            }
            for (int i = 1; i + 1 < k; i++)
            {
                _idx.Add((ushort)baseIdx);
                _idx.Add((ushort)(baseIdx + (flip ? i + 1 : i)));
                _idx.Add((ushort)(baseIdx + (flip ? i : i + 1)));
            }
            return;
        }

        // Bigger polygon: separate fan triangles (0, i, i+1). Each keeps the edges it can be near: its own outer edge
        // i, the two edges at the shared corner 0 (edges 0 and k-1), and the nearer of its neighbours' outer edges.
        if (_pos.Count + 3 * (k - 2) > 65535) throw new InvalidOperationException("mesh too large for 16-bit indices");
        Span<int> best = stackalloc int[4];
        for (int i = 1; i + 1 < k; i++)
        {
            var tc = (pts[0] + pts[i] + pts[i + 1]) / 3f;
            best[0] = i; best[1] = 0; best[2] = k - 1;
            int prev = i - 1, next = i + 1;
            bool prevFree = prev >= 1, nextFree = next <= k - 2;
            best[3] = prevFree && nextFree ? (Dist(tc, prev, pts, m) <= Dist(tc, next, pts, m) ? prev : next)
                    : prevFree ? prev : nextFree ? next : -1;
            int baseIdx = _pos.Count;
            ReadOnlySpan<int> tri = flip ? [0, i + 1, i] : [0, i, i + 1];
            for (int t = 0; t < 3; t++)
            {
                var p = pts[tri[t]];
                _pos.Add(p); _nrm.Add(n); _col.Add(c);
                _uv.Add(Uv(p)); _sk.Add(sk);
                var ev = new Vector4(NoEdge);
                for (int q = 0; q < 4; q++)
                    if (best[q] >= 0) ev[q] = Dist(p, best[q], pts, m);
                _edge.Add(ev);
                _idx.Add((ushort)(baseIdx + t));
            }
        }
    }

    /// <summary>(V3) Bakes <see cref="UnitAo"/> into the fraction of texcoord2.x of every vertex (<see cref="UnitAo.Pack"/>),
    /// only inside <see cref="BeginAuto"/> (unit materials on: hand-skinned builders get it too); once per builder,
    /// <see cref="Upload"/> calls it. (V13) It also applies the faction palette rule <see cref="UnitMaterials.Tone"/>
    /// to every vertex colour (rgb only, the material tag is kept).</summary>
    public void BakeAo()
    {
        if (_auto == null || _aoBaked || _pos.Count == 0) return;
        _aoBaked = true;
        var occl = UnitAo.Bake(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_pos),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_nrm),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_idx), UnitAo.RadiusFor(_auto.Value.MaxDim));
        for (int i = 0; i < _pos.Count; i++) { var s = _sk[i]; _sk[i] = new Vector2(UnitAo.Pack(s.X, occl[i]), s.Y); }
        var style = _auto.Value.Style; // (V13) faction palette rule, materials-on path only (UnitMaterials.Tone)
        for (int i = 0; i < _col.Count; i++)
        {
            var c = _col[i];
            var (r, g, b) = UnitMaterials.Tone(style, c.R, c.G, c.B, c.A);
            _col[i] = new Colour(r, g, b, c.A);
        }
        _hasSkin = true;
    }

    private unsafe void UploadSkin(ref Mesh mesh)
    {
        if (!_hasSkin) return;
        mesh.AllocTexCoords();
        mesh.AllocTexCoords2();
        mesh.AllocTangents();
        var uv = mesh.TexCoordsAs<Vector2>();
        var sk = mesh.TexCoords2As<Vector2>();
        var e = mesh.TangentsAs<Vector4>();
        for (int i = 0; i < _pos.Count; i++) { uv[i] = _uv[i]; sk[i] = _sk[i]; e[i] = _edge[i]; }
    }

    /// <summary>Test hook: detail UV, skin and edge distances of vertex <paramref name="i"/>.</summary>
    public (Vector2 Uv, Vector2 Skin, Vector4 Edges) SkinData(int i) => (_uv[i], _sk[i], _edge[i]);
}
