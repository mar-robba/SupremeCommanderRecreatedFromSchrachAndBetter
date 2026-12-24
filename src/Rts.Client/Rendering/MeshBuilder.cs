using System.Numerics;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client.Rendering;

/// <summary>
/// Material tags stored in the vertex color ALPHA channel of unit meshes; the unit shader decodes them:
/// Metal = plain albedo (rgb), Team = army color modulated by rgb brightness, Glow = emissive rgb.
/// </summary>
public static class Mat
{
    public const byte Metal = 255;
    public const byte Team = 0;
    public const byte Glow = 128;

    public static Colour M(byte r, byte g, byte b) => new(r, g, b, Metal);
    public static Colour T(byte k) => new(k, k, k, Team);
    public static Colour G(byte r, byte g, byte b) => new(r, g, b, Glow);
}

/// <summary>A cross-section of a loft: profile point p maps to (Off.X + p.X*Scale.X, Off.Y + p.Y*Scale.Y, Z).</summary>
public readonly record struct Station(float Z, float Sx, float Sy, float Ox = 0, float Oy = 0)
{
    public Station(float z, float s) : this(z, s, s) { }
}

public enum Axis { X, Y, Z }

/// <summary>
/// Builds low-poly, flat-shaded meshes from convex primitives (lofts of a 2D profile through stations).
/// Face winding is fixed automatically using the part centroid, so mirrored/rotated parts are always outward.
/// Coordinates: model forward +Z, up +Y.
/// </summary>
public sealed partial class MeshBuilder
{
    private readonly List<Vector3> _pos = new();
    private readonly List<Vector3> _nrm = new();
    private readonly List<Colour> _col = new();
    private readonly List<ushort> _idx = new();

    /// <summary>Extra transform applied to every part (row-vector, applied after the part transform).</summary>
    public Matrix4x4 Transform = Matrix4x4.Identity;

    public int VertexCount => _pos.Count;
    public int TriangleCount => _idx.Count / 3;
    /// <summary>The vertices added so far (after <see cref="Transform"/>), e.g. for clearance tests.</summary>
    public IReadOnlyList<Vector3> Positions => _pos;
    /// <summary>The triangle list (three vertex indices per triangle), e.g. for <see cref="MuzzleTips"/>.</summary>
    public IReadOnlyList<ushort> Indices => _idx;

    // ---------------------------------------------------------------- core

    private void Face(ReadOnlySpan<Vector3> pts, Colour c, Vector3 centroid)
    {
        if (pts.Length < 3) return;
        var center = Vector3.Zero;
        foreach (var p in pts) center += p;
        center /= pts.Length;
        // Newell normal (robust for slightly non-planar quads).
        var n = Vector3.Zero;
        for (int i = 0; i < pts.Length; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Length];
            n.X += (a.Y - b.Y) * (a.Z + b.Z);
            n.Y += (a.Z - b.Z) * (a.X + b.X);
            n.Z += (a.X - b.X) * (a.Y + b.Y);
        }
        float len = n.Length();
        if (len < 1e-7f) return;
        n /= len;
        bool flip = Vector3.Dot(n, center - centroid) < 0;
        if (flip) n = -n;
        var skin = SkinFor(c);
        if (skin.Layer > 0) { SkinnedFace(pts, c, n, flip, center, skin); return; } // MeshBuilder.Skin.cs
        if (AutoSkins) { AutoFace(pts, c, n, flip, center, 0.5f * len); return; } // (V3) automatic skin, MeshBuilder.Skin.cs
        if (_pos.Count + pts.Length > 65535) throw new InvalidOperationException("mesh too large for 16-bit indices");
        int baseIdx = _pos.Count;
        foreach (var p in pts)
        {
            _pos.Add(p);
            _nrm.Add(n);
            _col.Add(c);
            AddNoSkin();
        }
        for (int i = 1; i + 1 < pts.Length; i++)
        {
            if (!flip)
            {
                _idx.Add((ushort)baseIdx); _idx.Add((ushort)(baseIdx + i)); _idx.Add((ushort)(baseIdx + i + 1));
            }
            else
            {
                _idx.Add((ushort)baseIdx); _idx.Add((ushort)(baseIdx + i + 1)); _idx.Add((ushort)(baseIdx + i));
            }
        }
    }

    private static Vector3 MapAxis(Axis axis, float u, float v, float w) => axis switch
    {
        Axis.Z => new Vector3(u, v, w),
        Axis.X => new Vector3(w, v, u),
        _ => new Vector3(u, w, v),
    };

    /// <summary>
    /// Lofts a convex 2D profile through stations along an axis. For Axis.Z the profile is (x, y);
    /// Axis.Y: (x, z); Axis.X: (z, y). Ends are capped (capColor defaults to the side color).
    /// </summary>
    public void Loft(ReadOnlySpan<Vector2> profile, ReadOnlySpan<Station> stations, Axis axis, Colour side, Colour? cap = null, Matrix4x4? xf = null, bool capStart = true, bool capEnd = true)
    {
        var m = (xf ?? Matrix4x4.Identity) * Transform;
        int n = profile.Length;
        var rings = new Vector3[stations.Length][];
        var centroid = Vector3.Zero;
        int cnt = 0;
        for (int s = 0; s < stations.Length; s++)
        {
            var st = stations[s];
            rings[s] = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var p = MapAxis(axis, st.Ox + profile[i].X * st.Sx, st.Oy + profile[i].Y * st.Sy, st.Z);
                rings[s][i] = Vector3.Transform(p, m);
                centroid += rings[s][i];
                cnt++;
            }
        }
        centroid /= cnt;
        Span<Vector3> quad = stackalloc Vector3[4];
        for (int s = 0; s + 1 < stations.Length; s++)
        {
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var a = rings[s][i]; var b = rings[s][j]; var c = rings[s + 1][j]; var d = rings[s + 1][i];
                // Collapse degenerate edges (tapered to a point) into triangles.
                if (Vector3.DistanceSquared(a, b) < 1e-10f) { quad[0] = a; quad[1] = c; quad[2] = d; Face(quad[..3], side, centroid); }
                else if (Vector3.DistanceSquared(c, d) < 1e-10f) { quad[0] = a; quad[1] = b; quad[2] = c; Face(quad[..3], side, centroid); }
                else { quad[0] = a; quad[1] = b; quad[2] = c; quad[3] = d; Face(quad, side, centroid); }
            }
        }
        var cc = cap ?? side;
        if (capStart) Face(rings[0], cc, centroid);
        if (capEnd) Face(rings[^1], cc, centroid);
    }

    /// <summary>
    /// Lofts through arbitrary rings of points (every ring the same count, each a convex polygon, consecutive rings
    /// joined point to point). <paramref name="sides"/> colours the band from point i to point i+1 of each ring (its
    /// length is the ring's point count; a single entry colours every band). Faces are turned outward via the part
    /// centroid, so the solid should be star-shaped round it. Ends are capped (capColor defaults to the first side).
    /// </summary>
    public void LoftRings(ReadOnlySpan<Vector3[]> rings, ReadOnlySpan<Colour> sides, Colour? cap = null, Matrix4x4? xf = null, bool capStart = true, bool capEnd = true)
    {
        var m = (xf ?? Matrix4x4.Identity) * Transform;
        int n = rings[0].Length;
        var tr = new Vector3[rings.Length][];
        var centroid = Vector3.Zero;
        for (int s = 0; s < rings.Length; s++)
        {
            if (rings[s].Length != n) throw new ArgumentException("rings differ in point count");
            tr[s] = new Vector3[n];
            for (int i = 0; i < n; i++) { tr[s][i] = Vector3.Transform(rings[s][i], m); centroid += tr[s][i]; }
        }
        centroid /= rings.Length * n;
        Span<Vector3> quad = stackalloc Vector3[4];
        for (int s = 0; s + 1 < rings.Length; s++)
        {
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var col = sides[sides.Length == 1 ? 0 : i];
                var a = tr[s][i]; var b = tr[s][j]; var c = tr[s + 1][j]; var d = tr[s + 1][i];
                if (Vector3.DistanceSquared(a, b) < 1e-10f) { quad[0] = a; quad[1] = c; quad[2] = d; Face(quad[..3], col, centroid); }
                else if (Vector3.DistanceSquared(c, d) < 1e-10f) { quad[0] = a; quad[1] = b; quad[2] = c; Face(quad[..3], col, centroid); }
                else if (NonPlanar(a, b, c, d))
                {
                    // A twisted quad: two flat triangles (an honest facet crease) instead of one bent normal.
                    quad[0] = a; quad[1] = b; quad[2] = c; Face(quad[..3], col, centroid);
                    quad[0] = a; quad[1] = c; quad[2] = d; Face(quad[..3], col, centroid);
                }
                else { quad[0] = a; quad[1] = b; quad[2] = c; quad[3] = d; Face(quad, col, centroid); }
            }
        }
        var cc = cap ?? sides[0];
        if (capStart) Face(tr[0], cc, centroid);
        if (capEnd) Face(tr[^1], cc, centroid);
    }

    private static bool NonPlanar(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var n = Vector3.Cross(b - a, c - a);
        float len = n.Length();
        if (len < 1e-9f) return false;
        float size = MathF.Max((c - a).Length(), (d - b).Length());
        return MathF.Abs(Vector3.Dot(d - a, n / len)) > 0.004f * size;
    }

    // ---------------------------------------------------------------- primitives

    public static Vector2[] Rect(float w, float h) => [new(-w / 2, -h / 2), new(w / 2, -h / 2), new(w / 2, h / 2), new(-w / 2, h / 2)];

    /// <summary>Rectangle with chamfered corners (octagon), chamfer in absolute units.</summary>
    public static Vector2[] Chamfered(float w, float h, float c)
    {
        float x = w / 2, y = h / 2;
        c = MathF.Min(c, MathF.Min(x, y) * 0.95f);
        return [new(-x + c, -y), new(x - c, -y), new(x, -y + c), new(x, y - c), new(x - c, y), new(-x + c, y), new(-x, y - c), new(-x, -y + c)];
    }

    public static Vector2[] NGon(int sides, float r, float phase = 0)
    {
        var p = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = phase + i * MathF.Tau / sides;
            p[i] = new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r);
        }
        return p;
    }

    /// <summary>Axis-aligned box: center, size (x, y, z).</summary>
    public void Box(Vector3 c, Vector3 size, Colour col, Colour? top = null, Matrix4x4? xf = null)
    {
        Loft(Rect(size.X, size.Y), [new Station(c.Z - size.Z / 2, 1, 1, c.X, c.Y), new Station(c.Z + size.Z / 2, 1, 1, c.X, c.Y)], Axis.Z, col, null, xf);
        if (top is Colour t)
        {
            // Thin colored plate on top.
            var plate = new Vector3(size.X * 0.999f, 0.002f, size.Z * 0.999f);
            Loft(Rect(plate.X, plate.Z), [new Station(c.Y + size.Y / 2, 1, 1, c.X, c.Z), new Station(c.Y + size.Y / 2 + 0.004f, 1, 1, c.X, c.Z)], Axis.Y, t, null, xf);
        }
    }

    /// <summary>Box from min corner to max corner.</summary>
    public void BoxMinMax(Vector3 min, Vector3 max, Colour col, Matrix4x4? xf = null) => Box((min + max) * 0.5f, max - min, col, null, xf);

    /// <summary>Box with chamfered long edges (along Z).</summary>
    public void BevelBox(Vector3 c, Vector3 size, float bevel, Colour col, Colour? cap = null, Matrix4x4? xf = null)
    {
        Loft(Chamfered(size.X, size.Y, bevel), [new Station(c.Z - size.Z / 2, 1, 1, c.X, c.Y), new Station(c.Z + size.Z / 2, 1, 1, c.X, c.Y)], Axis.Z, col, cap, xf);
    }

    /// <summary>Vertical tapered block: bottom footprint (bx, bz) at y0, top footprint (tx, tz) at y1.</summary>
    public void Frustum(Vector3 bottomCenter, float bx, float bz, float tx, float tz, float height, Colour col, Colour? top = null, Matrix4x4? xf = null, float chamfer = 0)
    {
        var prof = chamfer > 0 ? Chamfered(1, 1, chamfer) : Rect(1, 1);
        Loft(prof, [new Station(bottomCenter.Y, bx, bz, bottomCenter.X, bottomCenter.Z), new Station(bottomCenter.Y + height, tx, tz, bottomCenter.X, bottomCenter.Z)], Axis.Y, col, top, xf);
    }

    /// <summary>Cylinder/cone along an axis, from 'from' center with radii r0..r1 over 'length'.</summary>
    public void Cylinder(Vector3 from, Axis axis, float length, float r0, float r1, int sides, Colour col, Colour? cap = null, Matrix4x4? xf = null, float phase = -1)
    {
        if (phase < 0) phase = MathF.PI / sides;
        var prof = NGon(sides, 1, phase);
        (float u, float v, float w) = axis switch
        {
            Axis.Z => (from.X, from.Y, from.Z),
            Axis.X => (from.Z, from.Y, from.X),
            _ => (from.X, from.Z, from.Y),
        };
        Loft(prof, [new Station(w, r0, r0, u, v), new Station(w + length, r1, r1, u, v)], axis, col, cap, xf);
    }

    /// <summary>Low-poly sphere (or ellipsoid with scale).</summary>
    public void Sphere(Vector3 c, Vector3 radii, int rings, int sides, Colour col, Matrix4x4? xf = null, float minLat = 0f)
    {
        var prof = NGon(sides, 1, MathF.PI / sides);
        var st = new List<Station>();
        for (int k = 0; k <= rings; k++)
        {
            float t = k / (float)rings;
            if (t < minLat) continue;
            float a = MathF.PI * t;
            float y = -MathF.Cos(a);
            float s = MathF.Sin(a);
            st.Add(new Station(c.Y + y * radii.Y, s * radii.X, s * radii.Z, c.X, c.Z));
        }
        Loft(prof, st.ToArray(), Axis.Y, col, null, xf);
    }

    /// <summary>Flat convex polygon in the XZ plane extruded vertically from y0 to y1 (e.g. wings).</summary>
    public void Slab(ReadOnlySpan<Vector2> xz, float y0, float y1, Colour col, Colour? cap = null, Matrix4x4? xf = null)
    {
        Loft(xz, [new Station(y0, 1, 1), new Station(y1, 1, 1)], Axis.Y, col, cap, xf);
    }

    /// <summary>Flat convex polygon in the ZY plane extruded along X (e.g. tail fins, track sides).</summary>
    public void SideSlab(ReadOnlySpan<Vector2> zy, float x0, float x1, Colour col, Colour? cap = null, Matrix4x4? xf = null)
    {
        Loft(zy, [new Station(x0, 1, 1), new Station(x1, 1, 1)], Axis.X, col, cap, xf);
    }

    // ---------------------------------------------------------------- output

    public (float minY, float maxY, float radius) Bounds()
    {
        float minY = float.MaxValue, maxY = float.MinValue, r2 = 0;
        foreach (var p in _pos)
        {
            minY = MathF.Min(minY, p.Y);
            maxY = MathF.Max(maxY, p.Y);
            r2 = MathF.Max(r2, p.LengthSquared());
        }
        return _pos.Count == 0 ? (0, 0, 0) : (minY, maxY, MathF.Sqrt(r2));
    }

    /// <summary>The mesh, copied out of the builder; <see cref="InstancedMesh"/> takes it to the card. The streams of the skin (detail UVs, skin, edge
    /// distances: MeshBuilder.Skin.cs) are there only when a face has a skin.</summary>
    /// <param name="toneFirst">With the tone of the faction's palette (V13, <see cref="BakeAo"/>) in the colours. gl's meshes are made without: their
    /// colours were always copied before the tone, and the first Build has them so, a second one toned.</param>
    public MeshData Build(bool toneFirst = false)
    {
        if (_pos.Count == 0) Box(new Vector3(0, 0.5f, 0), Vector3.One, Mat.M(128, 128, 128));
        if (toneFirst) BakeAo();
        var colours = _col.ToArray();
        BakeAo(); // (V3) baked AO, unit materials on only (MeshBuilder.Skin.cs)
        return _hasSkin
            ? new MeshData(_pos.ToArray(), _nrm.ToArray(), colours, _idx.ToArray(), _uv.ToArray(), _sk.ToArray(), _edge.ToArray())
            : new MeshData(_pos.ToArray(), _nrm.ToArray(), colours, _idx.ToArray());
    }
}
