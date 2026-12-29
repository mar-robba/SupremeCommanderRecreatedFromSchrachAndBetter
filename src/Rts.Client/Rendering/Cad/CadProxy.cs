using System.Diagnostics;
using System.Numerics;
using Rts.Platform;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, C2) The rest-pose proxy of a CAD model: a body and an optional turret (turret space: relative to
/// <see cref="TurretPivot"/>) whose barrel subtree is the part <c>barrel0</c> on <see cref="RigChannel.Pitch"/>, so
/// every path that knows a rigged tank (holograms, deaths, wrecks, cargo, the icon zoom, <see cref="MuzzleTips"/>,
/// <see cref="HitboxFit"/>, V5's parts) draws and reads it unchanged.</summary>
public sealed class CadProxyResult
{
    public required MeshBuilder Body;
    public MeshBuilder? Turret;
    /// <summary>The turret joint's pivot in the model frame (the turret mesh is relative to it).</summary>
    public Vector3 TurretPivot;
    /// <summary>The nodes split off as the turret and its barrels (−1 = none).</summary>
    public int TurretNode = -1, BarrelNode = -1;
    /// <summary>The clustering cell (game units) and the vertices kept.</summary>
    public float Cell;
    public int Vertices, Triangles;
    public double BuildMs;
}

/// <summary>
/// (Track C, C2) Builds the proxy of a CAD model at rest (rendering.md "CAD models"): every vertex in the model frame
/// at the blueprint's scale, grouped (body / turret / barrels: the nodes driven by <c>weapon:0:yaw</c> and
/// <c>weapon:0:pitch</c> in the manifest, the barrels below the turret), then clustered on a grid: one vertex per
/// (group, colour, dominant normal axis, cell), at the mean of its members but on a group's bounding plane when a
/// member lies on it (the bounds and the barrel mouths stay where they are), normal = the members' mean; triangles that
/// collapse or repeat are dropped. The cell is the finest (searched) whose vertex total fits <see cref="MaxVertices"/>.
/// Pure (no GPU).
/// </summary>
public static class CadProxy
{
    public const int MaxVertices = 65535;
    const int MaxColours = 64;

    /// <summary>How unlike two vertex colours are; another material tag (alpha) is further than any colour.</summary>
    static int Apart(Colour a, Colour b) =>
        (a.A == b.A ? 0 : 1 << 20) + (a.R - b.R) * (a.R - b.R) + (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B);

    /// <summary>The node whose primary driver is <paramref name="kind"/> of weapon 0 (−1 = none).</summary>
    public static int DrivenNode(CadAsset a, CadDriverKind kind)
    {
        foreach (var (joint, rule) in a.Manifest.Drivers)
            if (rule.Primary.Kind == kind && rule.Primary.Weapon == 0) return a.NodeIndex(joint);
        return -1;
    }

    /// <param name="turret">Split the turret off (the blueprint has a weapon); false = one body.</param>
    /// <param name="recoil">The barrel part's recoil travel (game units).</param>
    public static CadProxyResult Build(CadAsset a, float scale, Colour[] pieceColors, bool turret, float recoil, int maxVertices = MaxVertices)
    {
        var sw = Stopwatch.StartNew();
        int turretNode = turret ? DrivenNode(a, CadDriverKind.WeaponYaw) : -1;
        int barrelNode = turretNode >= 0 ? DrivenNode(a, CadDriverKind.WeaponPitch) : -1;
        if (barrelNode >= 0 && (!a.IsUnder(barrelNode, turretNode) || barrelNode == turretNode || a.Nodes[barrelNode].Pivot.Kind != CadPointKind.Literal)) barrelNode = -1;
        var pivot = turretNode >= 0 && a.Nodes[turretNode].Pivot.Kind == CadPointKind.Literal ? CadFrame.PointMm(a.Nodes[turretNode].Pivot.LiteralMm, scale) : Vector3.Zero;
        if (turretNode >= 0 && a.Nodes[turretNode].Pivot.Kind != CadPointKind.Literal) turretNode = barrelNode = -1;

        // every vertex in its group's space, its colour index
        var colours = new List<Colour>();
        var colourOf = new Dictionary<uint, int>();
        int total = a.Glb.Vertices;
        var pos = new Vector3[total];
        var nrm = new Vector3[total];
        var pieceGroup = new byte[a.Glb.Pieces.Length];
        var pieceColour = new byte[a.Glb.Pieces.Length];
        var pieceStart = new int[a.Glb.Pieces.Length];
        int o = 0;
        foreach (var p in a.Glb.Pieces)
        {
            int node = a.NodeOfPiece[p.Index];
            byte g = barrelNode >= 0 && a.IsUnder(node, barrelNode) ? (byte)2 : turretNode >= 0 && a.IsUnder(node, turretNode) ? (byte)1 : (byte)0;
            pieceGroup[p.Index] = g;
            var c = pieceColors[p.Index];
            uint key = (uint)c.R | (uint)c.G << 8 | (uint)c.B << 16 | (uint)c.A << 24;
            if (!colourOf.TryGetValue(key, out int ci))
            {
                // the cell key holds 6 bits of colour: a model with more takes the nearest one it already has
                if (colours.Count < MaxColours) { ci = colours.Count; colours.Add(c); }
                else ci = Enumerable.Range(0, MaxColours).MinBy(k => Apart(colours[k], c));
                colourOf[key] = ci;
            }
            pieceColour[p.Index] = (byte)ci;
            pieceStart[p.Index] = o;
            var xf = CadFrame.PieceToModel(p.Local, scale);
            var shift = g == 0 ? Vector3.Zero : pivot;
            for (int i = 0; i < p.VertexCount; i++, o++)
            {
                pos[o] = Vector3.Transform(p.Positions[i], xf) - shift;
                var n = Vector3.TransformNormal(p.Normals[i], xf);
                nrm[o] = n.LengthSquared() > 1e-20f ? Vector3.Normalize(n) : Vector3.UnitY;
            }
        }
        var gMin = new Vector3[3];
        var gMax = new Vector3[3];
        for (int g = 0; g < 3; g++) { gMin[g] = new Vector3(float.MaxValue); gMax[g] = new Vector3(float.MinValue); }
        foreach (var p in a.Glb.Pieces)
        {
            int g = pieceGroup[p.Index];
            for (int i = pieceStart[p.Index], e = i + p.VertexCount; i < e; i++) { gMin[g] = Vector3.Min(gMin[g], pos[i]); gMax[g] = Vector3.Max(gMax[g], pos[i]); }
        }

        ulong Key(int v, int group, int colour, float cell)
        {
            var q = (pos[v] - gMin[group]) / cell;
            var n = nrm[v];
            float ax = MathF.Abs(n.X), ay = MathF.Abs(n.Y), az = MathF.Abs(n.Z);
            int bucket = ax >= ay && ax >= az ? (n.X >= 0 ? 0 : 1) : ay >= az ? (n.Y >= 0 ? 2 : 3) : (n.Z >= 0 ? 4 : 5);
            return (ulong)(uint)Math.Min(65535, (int)q.X) | (ulong)(uint)Math.Min(65535, (int)q.Y) << 16 | (ulong)(uint)Math.Min(65535, (int)q.Z) << 32
                 | (ulong)bucket << 48 | (ulong)colour << 51 | (ulong)group << 57;
        }

        int Count(float cell)
        {
            var set = new HashSet<ulong>();
            foreach (var p in a.Glb.Pieces)
            {
                int g = pieceGroup[p.Index], c = pieceColour[p.Index];
                for (int i = pieceStart[p.Index], e = i + p.VertexCount; i < e; i++) set.Add(Key(i, g, c, cell));
            }
            return set.Count;
        }

        // the finest cell whose vertex total fits (a few steps of a 1/cell² estimate)
        var ext = Vector3.Max(gMax[0] - gMin[0], Vector3.Zero);
        float size = MathF.Max(ext.X, MathF.Max(ext.Y, ext.Z));
        float cellTry = MathF.Max(1e-5f, size / 400f), best = float.MaxValue, worst = 0;
        for (int it = 0; it < 12; it++)
        {
            int n = Count(cellTry);
            if (n <= maxVertices) { best = MathF.Min(best, cellTry); if (n > 0.9f * maxVertices) break; }
            else worst = MathF.Max(worst, cellTry);
            float next = cellTry * MathF.Sqrt((float)n / maxVertices) * (n > maxVertices ? 1.03f : 0.99f);
            if (best < float.MaxValue) next = Math.Clamp(next, worst, best); // stay between the finest that fits and the coarsest that does not
            if (MathF.Abs(next - cellTry) < 1e-3f * cellTry) break;
            cellTry = next;
        }
        if (best == float.MaxValue) best = cellTry;
        float cellSize = best;

        // clusters
        var id = new Dictionary<ulong, int>();
        var sum = new List<Vector3>();
        var nsum = new List<Vector3>();
        var cnt = new List<int>();
        var cmin = new List<Vector3>();
        var cmax = new List<Vector3>();
        var cgroup = new List<byte>();
        var ccol = new List<byte>();
        var cluster = new int[total];
        foreach (var p in a.Glb.Pieces)
        {
            int g = pieceGroup[p.Index], c = pieceColour[p.Index];
            for (int i = pieceStart[p.Index], e = i + p.VertexCount; i < e; i++)
            {
                ulong k = Key(i, g, c, cellSize);
                if (!id.TryGetValue(k, out int ci))
                {
                    ci = sum.Count;
                    id[k] = ci;
                    sum.Add(Vector3.Zero); nsum.Add(Vector3.Zero); cnt.Add(0);
                    cmin.Add(new Vector3(float.MaxValue)); cmax.Add(new Vector3(float.MinValue));
                    cgroup.Add((byte)g); ccol.Add((byte)c);
                }
                sum[ci] += pos[i]; nsum[ci] += nrm[i]; cnt[ci]++;
                cmin[ci] = Vector3.Min(cmin[ci], pos[i]); cmax[ci] = Vector3.Max(cmax[ci], pos[i]);
                cluster[i] = ci;
            }
        }
        int nc = sum.Count;
        var rep = new Vector3[nc];
        var rn = new Vector3[nc];
        for (int ci = 0; ci < nc; ci++)
        {
            var m = sum[ci] / cnt[ci];
            int g = cgroup[ci];
            for (int ax = 0; ax < 3; ax++)
            {
                if (cmin[ci][ax] == gMin[g][ax]) m[ax] = gMin[g][ax];
                else if (cmax[ci][ax] == gMax[g][ax]) m[ax] = gMax[g][ax];
            }
            rep[ci] = m;
            rn[ci] = nsum[ci].LengthSquared() > 1e-12f ? Vector3.Normalize(nsum[ci]) : Vector3.UnitY;
        }

        // triangles per group (collapsed and repeated ones dropped)
        var tris = new List<int>[3] { new(), new(), new() };
        var seen = new HashSet<(int, int, int)>();
        foreach (var p in a.Glb.Pieces)
        {
            int g = pieceGroup[p.Index], s0 = pieceStart[p.Index];
            var idx = p.Indices;
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                int c0 = cluster[s0 + idx[t]], c1 = cluster[s0 + idx[t + 1]], c2 = cluster[s0 + idx[t + 2]];
                if (c0 == c1 || c1 == c2 || c0 == c2) continue;
                // one rotation per triangle: the smallest index first, the winding kept
                var key = c0 < c1 && c0 < c2 ? (c0, c1, c2) : c1 < c2 ? (c1, c2, c0) : (c2, c0, c1);
                if (!seen.Add(key)) continue;
                tris[g].Add(c0); tris[g].Add(c1); tris[g].Add(c2);
            }
        }

        // the builders: body = group 0; turret = group 1 then the barrels (group 2) marked as the part barrel0
        var local = new int[nc];
        MeshBuilder Fill(MeshBuilder b, int group)
        {
            var vp = new List<Vector3>();
            var vn = new List<Vector3>();
            var vc = new List<Colour>();
            for (int ci = 0; ci < nc; ci++)
            {
                if (cgroup[ci] != group) continue;
                local[ci] = vp.Count;
                vp.Add(rep[ci]); vn.Add(rn[ci]); vc.Add(colours[ccol[ci]]);
            }
            var ix = tris[group].Select(c => local[c]).ToArray();
            b.AddVertices(vp.ToArray(), vn.ToArray(), vc.ToArray(), ix);
            return b;
        }
        var body = MeshBuilder.Unskinned();
        Fill(body, 0);
        MeshBuilder? tb = null;
        if (turretNode >= 0)
        {
            tb = MeshBuilder.Unskinned();
            Fill(tb, 1);
            if (barrelNode >= 0)
            {
                int v0 = tb.VertexCount;
                Fill(tb, 2);
                tb.Part("barrel0", v0, RigChannel.Pitch, CadFrame.PointMm(a.Nodes[barrelNode].Pivot.LiteralMm, scale) - pivot, recoil);
            }
            if (tb.VertexCount == 0) tb = null;
        }
        return new CadProxyResult
        {
            Body = body, Turret = tb, TurretPivot = pivot, TurretNode = tb != null ? turretNode : -1, BarrelNode = tb != null ? barrelNode : -1,
            Cell = cellSize, Vertices = body.VertexCount + (tb?.VertexCount ?? 0), Triangles = body.TriangleCount + (tb?.TriangleCount ?? 0),
            BuildMs = sw.Elapsed.TotalMilliseconds,
        };
    }
}
