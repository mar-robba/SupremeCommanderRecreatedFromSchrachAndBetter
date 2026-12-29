using System.Numerics;

namespace Rts.Client.Input;

/// <summary>What a left-drag lays while a structure is being placed.</summary>
public enum DragShape : byte
{
    /// <summary>Shift+drag: a straight line of copies.</summary>
    Line,
    /// <summary>Shift+Alt+drag: rows × columns of copies.</summary>
    Rectangle,
    /// <summary>A drag with a wall section: every cell from the press point to the cursor.</summary>
    Wall,
}

/// <summary>Size of a laid shape; <see cref="Capped"/> = the drag asked for more copies than the maximum.</summary>
public readonly record struct ShapeSize(int Columns, int Rows, bool Capped);

/// <summary>One copy to build and the engineers that get its order (indices in the lists given to
/// <see cref="PlacementShapes.Split"/>).</summary>
public readonly record struct CopyShare(int Copy, int[] Engineers);

/// <summary>
/// Pure layout math of the structure drags (I6a): line, rectangle, wall fill, and the split of the copies among the
/// selected engineers. <see cref="Line"/> is the Shift+drag line (SupCom): copies of a footprint laid from the anchor (where the
/// drag started) toward the cursor, exactly one footprint apart so they never overlap. The drag direction is snapped
/// to the nearest of the 8 grid directions (axis or 45-degree diagonal, measured in footprint units) and the line
/// length is the projection of the drag on that direction, rounded to whole footprints. Anchor and cursor are
/// snapped structure centers (<c>OccupancyGrid.SnapStructure</c>); the steps are whole cells, so results stay snapped.
/// </summary>
public static class PlacementShapes
{
    /// <summary>Upper bound of ghosts in one line (keeps a long drag cheap and the order queue sane).</summary>
    public const int MaxCount = 64;

    /// <summary>Upper bound of the copies of a rectangle.</summary>
    public const int MaxRectangle = 100;

    /// <summary>Upper bound of the sections of one wall drag.</summary>
    public const int MaxWall = 128;

    /// <summary>tan(22.5 deg): above this minor/major ratio the drag snaps to a diagonal.</summary>
    private const float DiagonalRatio = 0.41421356f;

    /// <summary>What a left press starts while a structure is being placed (null = no drag: it places the single ghost).
    /// A wall section always drags; Shift+Alt asks for a rectangle. <paramref name="canLine"/> = false for extractors.</summary>
    public static DragShape? OnPress(bool shift, bool alt, bool wall, bool canLine) =>
        !canLine || !(shift || wall) ? null : shift && alt ? DragShape.Rectangle : wall ? DragShape.Wall : DragShape.Line;

    /// <summary>The shape of a drag already open: Alt pressed with Shift turns it into a rectangle, and it stays one.</summary>
    public static DragShape WhileDragging(DragShape current, bool shift, bool alt) => shift && alt ? DragShape.Rectangle : current;

    /// <summary>Cursor text when no selected builder has a free place in its order queue.</summary>
    public const string QueueFull = "order queue full";

    /// <summary>The builders that get copy <paramref name="copy"/> of a line (all of them get the line, in order):
    /// those with more than <paramref name="copy"/> free places.</summary>
    public static int[] LineBuilders(IReadOnlyList<int> room, int copy) =>
        Enumerable.Range(0, room.Count).Where(e => room[e] > copy).ToArray();

    /// <summary>Fills <paramref name="into"/> with the ghost centers, anchor first; returns the count (at least 1).</summary>
    public static int Line(Vector2 anchor, Vector2 cursor, int footX, int footZ, List<Vector2> into, int max = MaxCount)
    {
        into.Clear();
        footX = Math.Max(1, footX);
        footZ = Math.Max(1, footZ);
        float u = (cursor.X - anchor.X) / footX, v = (cursor.Y - anchor.Y) / footZ;
        float au = MathF.Abs(u), av = MathF.Abs(v);
        int sx = 0, sz = 0;
        float len;
        if (av <= au * DiagonalRatio) { sx = MathF.Sign(u); len = au; }
        else if (au <= av * DiagonalRatio) { sz = MathF.Sign(v); len = av; }
        else { sx = MathF.Sign(u); sz = MathF.Sign(v); len = (au + av) * 0.5f; }
        int count = Math.Clamp((int)MathF.Floor(len + 0.5f) + 1, 1, Math.Max(1, max));
        var step = new Vector2(sx * footX, sz * footZ);
        for (int i = 0; i < count; i++) into.Add(anchor + step * i);
        return count;
    }

    /// <summary>
    /// Rows × columns of copies from the anchor toward the cursor, <paramref name="gap"/> free cells apart, row by row
    /// (anchor first). Over <paramref name="max"/> copies the longer side is shortened until the rectangle fits.
    /// </summary>
    public static ShapeSize Rectangle(Vector2 anchor, Vector2 cursor, int footX, int footZ, int gap, List<Vector2> into, int max = MaxRectangle)
    {
        into.Clear();
        int stepX = Math.Max(1, footX) + Math.Max(0, gap), stepZ = Math.Max(1, footZ) + Math.Max(0, gap);
        int cols = Math.Abs(Cells(cursor.X - anchor.X, stepX)) + 1, rows = Math.Abs(Cells(cursor.Y - anchor.Y, stepZ)) + 1;
        max = Math.Max(1, max);
        bool capped = (long)cols * rows > max;
        cols = Math.Min(cols, max);
        rows = Math.Min(rows, max);
        while (cols * rows > max)
            if (cols >= rows) cols--; else rows--;
        float dx = cursor.X < anchor.X ? -stepX : stepX, dz = cursor.Y < anchor.Y ? -stepZ : stepZ;
        for (int r = 0; r < rows; r++)
        for (int c = 0; c < cols; c++) into.Add(anchor + new Vector2(c * dx, r * dz));
        return new ShapeSize(cols, rows, capped);
    }

    /// <summary>
    /// Every cell of the straight run from the anchor to the cursor, anchor first. Each step moves along ONE axis, so
    /// consecutive sections always share a side: a diagonal wall has no corner gaps.
    /// </summary>
    public static ShapeSize Wall(Vector2 anchor, Vector2 cursor, int footX, int footZ, List<Vector2> into, int max = MaxWall)
    {
        into.Clear();
        footX = Math.Max(1, footX);
        footZ = Math.Max(1, footZ);
        int u = Cells(cursor.X - anchor.X, footX), v = Cells(cursor.Y - anchor.Y, footZ);
        int nx = Math.Abs(u), nz = Math.Abs(v), sx = Math.Sign(u), sz = Math.Sign(v);
        into.Add(anchor);
        for (int ix = 0, iz = 0; (ix < nx || iz < nz) && into.Count < max;)
        {
            // The axis whose next cell border comes first on the ideal line.
            if ((1L + 2 * ix) * nz < (1L + 2 * iz) * nx) ix++; else iz++;
            into.Add(anchor + new Vector2(ix * sx * footX, iz * sz * footZ));
        }
        return new ShapeSize(into.Count, 1, nx + nz + 1 > max);
    }

    private static int Cells(float d, int step) => (int)MathF.Round(d / step, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Splits the copies among the engineers, nearest first. In rounds: every engineer gets one copy before any gets
    /// a second; within a round the closest (engineer, copy) pair goes first, measured from the engineer's last copy
    /// (from where it stands at the start). Ties: lower engineer, then lower copy. With more engineers than copies the
    /// spare ones help on the copy nearest to them. The result is in issue order: sent one by one as queued orders,
    /// every engineer walks its own copies in the order it was given them. <paramref name="room"/> = free places in each
    /// engineer's order queue (null = no limit): a full engineer gets nothing more, copies nobody has room for are left out.
    /// </summary>
    public static List<CopyShare> Split(IReadOnlyList<Vector2> engineers, IReadOnlyList<Vector2> copies, IReadOnlyList<int>? room = null)
    {
        var res = new List<CopyShare>(copies.Count);
        if (engineers.Count == 0 || copies.Count == 0) return res;
        var at = engineers.ToArray();
        var busy = new bool[at.Length];
        var given = new int[at.Length];
        var taken = new bool[copies.Count];
        bool Full(int e) => room != null && given[e] >= room[e];
        for (int left = copies.Count; left > 0;)
        {
            for (int e = 0; e < busy.Length; e++) busy[e] = Full(e);
            if (Array.TrueForAll(busy, b => b)) break;
            for (int turn = 0; turn < at.Length && left > 0; turn++, left--)
            {
                int be = -1, bc = -1;
                float best = float.PositiveInfinity;
                for (int e = 0; e < at.Length; e++)
                {
                    if (busy[e]) continue;
                    for (int c = 0; c < copies.Count; c++)
                    {
                        if (taken[c]) continue;
                        float d = Vector2.DistanceSquared(at[e], copies[c]);
                        if (be >= 0 && d >= best) continue;
                        (best, be, bc) = (d, e, c);
                    }
                }
                if (be < 0) break; // everybody with room has its copy of this round
                busy[be] = taken[bc] = true;
                given[be]++;
                at[be] = copies[bc];
                res.Add(new CopyShare(bc, [be]));
            }
        }
        if (engineers.Count <= copies.Count) return res;
        for (int e = 0; e < at.Length; e++)
        {
            if (given[e] > 0 || Full(e) || res.Count == 0) continue;
            int bi = 0;
            for (int i = 1; i < res.Count; i++)
            {
                float d = Vector2.DistanceSquared(engineers[e], copies[res[i].Copy]), b = Vector2.DistanceSquared(engineers[e], copies[res[bi].Copy]);
                if (d < b || d == b && res[i].Copy < res[bi].Copy) bi = i;
            }
            res[bi] = res[bi] with { Engineers = [.. res[bi].Engineers, e] };
        }
        return res;
    }

    /// <summary>Cursor text of a drag: what will be built, what is skipped and what it costs.</summary>
    public static string Hint(DragShape shape, ShapeSize size, int ok, int blocked, float mass, float energy, int gap, string gapKey)
    {
        string s = ok == 0 ? "nothing to build" : $"{ok} to build";
        if (shape == DragShape.Rectangle) s = $"{size.Columns} × {size.Rows}: {s}";
        if (blocked > 0) s += $", {blocked} blocked (skipped)";
        if (ok > 0) s += string.Create(System.Globalization.CultureInfo.InvariantCulture, $"  ·  {ok * mass:N0} mass, {ok * energy:N0} energy");
        if (shape == DragShape.Rectangle) s += $"  ·  gap {gap}" + (gapKey.Length > 0 ? $" ({gapKey})" : "");
        if (size.Capped) s += $"  ·  maximum reached";
        return s;
    }
}
