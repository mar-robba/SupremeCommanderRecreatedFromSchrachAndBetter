using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>One barrel tip of a turret mesh (turret space: relative to the turret pivot, forward +Z, up +Y).</summary>
/// <param name="Tip">The centre of the barrel's mouth.</param>
/// <param name="Pivot">The pitch pivot of the barrel part (when <paramref name="Pitches"/>).</param>
/// <param name="Pitches">The tip belongs to a <see cref="RigChannel.Pitch"/> part: near units draw it elevated.</param>
public readonly record struct MuzzleTip(Vector3 Tip, Vector3 Pivot, bool Pitches);

/// <summary>
/// Finds the barrel tips of a turret mesh (docs/architecture/rendering.md "Shots leave the barrel tip"): the source is
/// the turret builder's <c>barrel*</c> parts on the Pitch / Recoil channel, else the whole turret mesh. The tips are
/// the faces at the front of that source: the vertices within <see cref="Band"/> of the z extent from the foremost one,
/// grouped by the overlapping x spans of the triangles that touch them (one hexagonal barrel stays one group, two side
/// by side barrels make two; a plain x-gap rule would split a round barrel, and every face has its own vertices, so
/// welding by position does not join them either). Tip = the centre of a group's in-band box in x and y, at its
/// foremost z; sorted by x.
/// </summary>
public static class MuzzleTips
{
    /// <summary>Share of the source's z extent that counts as "the front".</summary>
    public const float Band = 0.03f;
    /// <summary>Most tips kept per turret (the ones nearest the centre line).</summary>
    public const int MaxTips = 8;

    /// <summary>Tips of a turret builder (before <c>UnitModels.Rig</c> splits its parts off).</summary>
    public static MuzzleTip[] Find(MeshBuilder t)
    {
        var pos = t.Positions;
        var idx = t.Indices;
        if (t.Parts != null)
        {
            var tips = new List<MuzzleTip>();
            foreach (var mk in t.Parts)
            {
                if (!mk.Name.StartsWith("barrel") || mk.Channel is not (RigChannel.Pitch or RigChannel.Recoil)) continue;
                foreach (var p in Front(pos, idx, mk.V0, mk.V1)) tips.Add(new MuzzleTip(p, mk.Pivot, mk.Channel == RigChannel.Pitch));
            }
            if (tips.Count > 0) return Trim(tips);
        }
        var all = new List<MuzzleTip>();
        foreach (var p in Front(pos, idx, 0, pos.Count)) all.Add(new MuzzleTip(p, Vector3.Zero, false));
        return Trim(all);
    }

    private static MuzzleTip[] Trim(List<MuzzleTip> tips)
    {
        tips.Sort((a, b) => a.Tip.X.CompareTo(b.Tip.X));
        while (tips.Count > MaxTips) // drop the outermost
            tips.RemoveAt(MathF.Abs(tips[0].Tip.X) > MathF.Abs(tips[^1].Tip.X) ? 0 : tips.Count - 1);
        return tips.ToArray();
    }

    /// <summary>Front tips of the triangles whose vertices all lie in [<paramref name="v0"/>, <paramref name="v1"/>).</summary>
    public static List<Vector3> Front(IReadOnlyList<Vector3> pos, IReadOnlyList<ushort> idx, int v0, int v1)
    {
        var tips = new List<Vector3>();
        float minZ = float.MaxValue, maxZ = float.MinValue;
        for (int t = 0; t + 2 < idx.Count; t += 3)
        {
            if (!Inside(idx, t, v0, v1)) continue;
            for (int c = 0; c < 3; c++) { float z = pos[idx[t + c]].Z; minZ = MathF.Min(minZ, z); maxZ = MathF.Max(maxZ, z); }
        }
        if (maxZ < minZ) return tips;
        float cut = maxZ - MathF.Max(1e-4f, Band * (maxZ - minZ));

        // x spans of the triangles that touch the band (their in-band vertices only).
        var spans = new List<(float x0, float x1)>();
        for (int t = 0; t + 2 < idx.Count; t += 3)
        {
            if (!Inside(idx, t, v0, v1)) continue;
            float x0 = float.MaxValue, x1 = float.MinValue;
            for (int c = 0; c < 3; c++)
            {
                var p = pos[idx[t + c]];
                if (p.Z < cut) continue;
                x0 = MathF.Min(x0, p.X); x1 = MathF.Max(x1, p.X);
            }
            if (x1 >= x0) spans.Add((x0, x1));
        }
        spans.Sort((a, b) => a.x0.CompareTo(b.x0));
        float eps = 1e-4f * MathF.Max(1f, maxZ - minZ);
        var groups = new List<(float x0, float x1)>();
        foreach (var s in spans)
        {
            if (groups.Count > 0 && s.x0 <= groups[^1].x1 + eps) groups[^1] = (groups[^1].x0, MathF.Max(groups[^1].x1, s.x1));
            else groups.Add(s);
        }

        // Per group: the in-band vertices' box (x, y centre) and the foremost z.
        foreach (var g in groups)
        {
            var lo = new Vector3(float.MaxValue);
            var hi = new Vector3(float.MinValue);
            for (int t = 0; t + 2 < idx.Count; t += 3)
            {
                if (!Inside(idx, t, v0, v1)) continue;
                for (int c = 0; c < 3; c++)
                {
                    var p = pos[idx[t + c]];
                    if (p.Z < cut || p.X < g.x0 - eps || p.X > g.x1 + eps) continue;
                    lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p);
                }
            }
            if (hi.X >= lo.X) tips.Add(new Vector3((lo.X + hi.X) / 2, (lo.Y + hi.Y) / 2, hi.Z));
        }
        return tips;
    }

    private static bool Inside(IReadOnlyList<ushort> idx, int t, int v0, int v1) =>
        idx[t] >= v0 && idx[t] < v1 && idx[t + 1] >= v0 && idx[t + 1] < v1 && idx[t + 2] >= v0 && idx[t + 2] < v1;

    /// <summary>The model-space tip of <paramref name="m"/> at a turret pivot drawn with <paramref name="turret"/>
    /// (the turret's world matrix, as <c>UnitRenderer.AddUnit</c> builds it), elevated by <paramref name="pitch"/> when the
    /// barrel is a drawn Pitch part (<paramref name="pitched"/>: a near unit with <c>--anim on</c>).</summary>
    public static Vector3 World(in MuzzleTip m, in Matrix4x4 turret, float pitch, bool pitched)
    {
        var local = m.Tip;
        if (pitched && m.Pitches && pitch != 0)
            local = Vector3.Transform(local, UnitRig.About(m.Pivot, Matrix4x4.CreateRotationX(-pitch), Matrix4x4.Identity));
        return Vector3.Transform(local, turret);
    }
}
