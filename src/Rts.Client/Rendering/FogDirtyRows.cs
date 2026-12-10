using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary>
/// (E4) Where one fog texture differs from the client's fog copy (<see cref="SnapshotMirror.Fog"/>), kept per band of
/// <see cref="SnapshotStream.FogTile"/> rows as one column span (pure, no raylib; tests in <c>FogDirtyRowsTests</c>).
/// <see cref="FogRenderer"/> marks the rectangles of every applied delta on both of its textures and uploads a texture's
/// spans when it becomes the current one: a moving scout re-uploads a few 16-row strips, not the whole grid.
/// </summary>
public sealed class FogDirtyRows
{
    private int[] _min = [], _max = [];
    private int _cols, _rows;

    /// <summary>The whole grid is stale (first upload, a replaced grid, a missed delta).</summary>
    public bool All { get; private set; } = true;
    /// <summary>Some span is stale.</summary>
    public bool Any { get; private set; } = true;

    /// <summary>Sets the grid size; a new size makes everything stale.</summary>
    public void Resize(int cols, int rows)
    {
        if (cols == _cols && rows == _rows) return;
        _cols = cols;
        _rows = rows;
        int bands = (rows + SnapshotStream.FogTile - 1) / SnapshotStream.FogTile;
        _min = new int[bands];
        _max = new int[bands];
        MarkAll();
    }

    public void MarkAll()
    {
        All = Any = true;
    }

    /// <summary>Cells of <paramref name="r"/> are stale.</summary>
    public void Mark(in FogRect r)
    {
        if (All || r.W <= 0 || r.H <= 0) return;
        int b0 = Math.Max(0, r.Y / SnapshotStream.FogTile);
        int b1 = Math.Min(_min.Length - 1, (r.Y + r.H - 1) / SnapshotStream.FogTile);
        for (int b = b0; b <= b1; b++)
        {
            if (_max[b] <= _min[b]) { _min[b] = r.X; _max[b] = r.X + r.W; }
            else { _min[b] = Math.Min(_min[b], r.X); _max[b] = Math.Max(_max[b], r.X + r.W); }
            Any = true;
        }
    }

    /// <summary>The stale rectangles (x, y, w, h; the whole grid when <see cref="All"/>); clears them.</summary>
    public void Take(List<(int X, int Y, int W, int H)> rects)
    {
        rects.Clear();
        if (All) rects.Add((0, 0, _cols, _rows));
        else if (Any)
            for (int b = 0; b < _min.Length; b++)
            {
                if (_max[b] <= _min[b]) continue;
                int y = b * SnapshotStream.FogTile;
                rects.Add((_min[b], y, _max[b] - _min[b], Math.Min(_rows, y + SnapshotStream.FogTile) - y));
            }
        Array.Clear(_min);
        Array.Clear(_max);
        All = Any = false;
    }
}
