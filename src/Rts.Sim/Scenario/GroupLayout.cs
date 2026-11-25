using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Core;

namespace Rts.Sim.Scenario;

/// <summary>One unit of a placed group: blueprint index and ground position.</summary>
public readonly record struct GroupPlacement(int Blueprint, Vector2 Pos);

/// <summary>
/// Pure, deterministic formation of a sandbox group (no raylib). Mobile units stand in lines by entry row (row 0 =
/// front, toward <c>facing</c>), side by side with a spacing from their radius (experimentals get extra room), long
/// rows wrapped into several lines; the block is centred on the origin. Structures form an axis-aligned block on the
/// build grid (footprints on whole cells, so the sim's snap keeps them where they are): one line per row, a one-cell
/// lane between them, none when the group is <see cref="SandboxGroup.Packed"/> (adjacency) or for walls; behind the
/// mobile units when a group has both. Each placement is spawned as one 1-unit sandbox spawn at its position.
/// </summary>
public static class GroupLayout
{
    /// <summary>Gap between the mobile block and the structure block, and the default distance of the mirrored group.</summary>
    public const float BlockGap = 6f, MirrorGap = 45f;

    public static List<GroupPlacement> Place(SandboxGroup group, BlueprintDb db, string faction, Vector2 origin, Vector2 facing) =>
        Place(group.Resolve(db, faction), group.Packed, db, origin, facing);

    public static List<GroupPlacement> Place(List<(int Blueprint, int Count, int Row)> entries, bool packed, BlueprintDb db,
        Vector2 origin, Vector2 facing)
    {
        facing = DMath.LengthSquared(facing) > 1e-6f ? DMath.Normalize(facing) : new Vector2(1, 0);
        var mobile = entries.Where(e => !db[e.Blueprint].IsStructure).ToList();
        var structs = entries.Where(e => db[e.Blueprint].IsStructure).ToList();
        var res = new List<GroupPlacement>();
        // Local coordinates: x = lateral (to the right of the facing), d = depth behind the front line.
        var mob = MobileLocal(mobile, db, out float mobDepth);
        float structShift = mob.Count > 0 ? mobDepth + BlockGap : 0;
        var right = new Vector2(-facing.Y, facing.X);
        float half = (mob.Count > 0 ? mobDepth : 0) * 0.5f;
        foreach (var (bp, x, d) in mob)
            res.Add(new GroupPlacement(bp, origin + right * x - facing * (d - half)));
        if (structs.Count > 0)
        {
            // Structures do not rotate: lay them out along the cardinal axes nearest to the facing.
            var f = MathF.Abs(facing.X) >= MathF.Abs(facing.Y) ? new Vector2(MathF.Sign(facing.X), 0) : new Vector2(0, MathF.Sign(facing.Y));
            var r = new Vector2(-f.Y, f.X);
            var anchor = origin - facing * (structShift - half);
            res.AddRange(StructureBlock(structs, packed, db, anchor, f, r, centre: mob.Count == 0));
        }
        return res;
    }

    private static float Spacing(UnitBlueprint b)
    {
        float s = b.Radius * 2f + (b.Movement.Layer == MotionLayer.Air ? 1.6f : 0.9f);
        if (b.Tech >= 4 || b.Has(UnitCategory.Experimental)) s += 6f;
        return MathF.Max(1.4f, s);
    }

    private static List<(int Bp, float X, float D)> MobileLocal(List<(int Blueprint, int Count, int Row)> mobile, BlueprintDb db, out float depth)
    {
        var res = new List<(int, float, float)>();
        float d = 0;
        bool first = true;
        foreach (var row in mobile.Select(e => e.Row).Distinct().OrderBy(r => r))
        {
            var units = new List<int>();
            foreach (var e in mobile)
                if (e.Row == row) for (int i = 0; i < e.Count; i++) units.Add(e.Blueprint);
            int perLine = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(units.Count) * 1.6f), 1, 14);
            if (!first) d += 2f; // gap between rows
            first = false;
            for (int start = 0; start < units.Count; start += perLine)
            {
                var line = units.Skip(start).Take(perLine).ToList();
                float width = line.Sum(bp => Spacing(db[bp]));
                float lineDepth = line.Max(bp => Spacing(db[bp]));
                float x = -width * 0.5f;
                foreach (var bp in line)
                {
                    float s = Spacing(db[bp]);
                    res.Add((bp, x + s * 0.5f, d + lineDepth * 0.5f));
                    x += s;
                }
                d += lineDepth;
            }
        }
        depth = d;
        return res;
    }

    /// <summary>Structures on whole cells: each line runs along r, lines stack against f (front line first).</summary>
    private static List<GroupPlacement> StructureBlock(List<(int Blueprint, int Count, int Row)> structs, bool packed, BlueprintDb db,
        Vector2 anchor, Vector2 f, Vector2 r, bool centre)
    {
        const int MaxLine = 40; // cells along a line before it wraps
        var cells = new List<(int Bp, int A, int B, int W, int H)>(); // A = along r, B = depth along -f, W/H in those axes
        int b0 = 0;
        foreach (var row in structs.Select(e => e.Row).Distinct().OrderBy(x => x))
        {
            int a = 0, lineDepth = 0;
            foreach (var e in structs)
            {
                if (e.Row != row) continue;
                var bp = db[e.Blueprint];
                int gap = packed || bp.Has(UnitCategory.Wall) ? 0 : 1;
                // Footprint extent along the line axis / the depth axis.
                bool alongX = r.X != 0;
                int w = alongX ? bp.FootprintX : bp.FootprintZ, h = alongX ? bp.FootprintZ : bp.FootprintX;
                for (int i = 0; i < e.Count; i++)
                {
                    if (a > 0 && a + w > MaxLine) { b0 += lineDepth + (packed ? 0 : 1); a = 0; lineDepth = 0; }
                    cells.Add((e.Blueprint, a, b0, w, h));
                    a += w + gap;
                    lineDepth = Math.Max(lineDepth, h);
                }
            }
            b0 += lineDepth + (packed ? 0 : 1);
        }
        int totalA = cells.Count == 0 ? 0 : cells.Max(c => c.A + c.W), totalB = cells.Count == 0 ? 0 : cells.Max(c => c.B + c.H);
        // Block origin (corner cell) so that the block is centred on the anchor (or starts at it, behind mobile units).
        // Whole numbers everywhere: footprints then sit on whole cells and never overlap after the sim's snap.
        anchor = new Vector2(MathF.Round(anchor.X), MathF.Round(anchor.Y));
        int offA = -(totalA / 2), offB = centre ? -(totalB / 2) : 0;
        var res = new List<GroupPlacement>(cells.Count);
        foreach (var c in cells)
        {
            // Centre of the footprint in (along, depth) space, then world; snapped to whole cells by the corner.
            float ca = offA + c.A + c.W * 0.5f, cb = offB + c.B + c.H * 0.5f;
            var p = anchor + r * ca - f * cb;
            var bp = db[c.Bp];
            float hx = bp.FootprintX * 0.5f, hz = bp.FootprintZ * 0.5f;
            res.Add(new GroupPlacement(c.Bp, new Vector2(MathF.Round(p.X - hx) + hx, MathF.Round(p.Y - hz) + hz)));
        }
        return res;
    }

    /// <summary>The sandbox spawn commands that place a layout (one unit per command, finished units).</summary>
    public static List<SandboxSpawnCommand> Commands(List<GroupPlacement> placements, int localArmy, int army) =>
        placements.Select(p => new SandboxSpawnCommand(localArmy, army, p.Blueprint, p.Pos, 1, Complete: true)).ToList();

    /// <summary>The mirrored copy's origin: ahead of the group by its depth plus <see cref="MirrorGap"/>.</summary>
    public static Vector2 MirrorOrigin(List<GroupPlacement> placements, Vector2 origin, Vector2 facing)
    {
        facing = DMath.LengthSquared(facing) > 1e-6f ? DMath.Normalize(facing) : new Vector2(1, 0);
        float depth = 0;
        foreach (var p in placements) depth = MathF.Max(depth, MathF.Abs(DMath.Dot(p.Pos - origin, facing)));
        return origin + facing * (depth * 2f + MirrorGap);
    }
}
