using System.Numerics;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK7) The trees and rocks of a map as numbered rows that follow the <see cref="SnapshotMirror"/>, without the card: which rows changed, which rows
/// each cell of the map holds (grouped by mesh), which trees burn. A prop keeps its row as long as it exists.
/// </summary>
public sealed class PropRows
{
    public const int Meshes = 8, MaxRuns = 64;
    public const float Cell = PropRenderer.NatureCell;
    /// <summary>The tallest model at scale 1 with its sway, in map units.</summary>
    private const float Tallest = 3.2f;

    private readonly Dictionary<int, int> _rowOf = new();
    private readonly Stack<int> _free = new();
    private readonly List<int> _dirty = new(), _burning = new();
    private readonly List<(int First, int Count)> _changed = new();
    private readonly int _wide, _high;
    private readonly uint[]?[] _held;
    private readonly int[] _counts; // per cell and mesh
    private readonly float[] _low, _top;
    private PropRow[] _rows = new PropRow[256];
    private int[] _id = new int[256], _cell = new int[256], _seen = new int[256];
    private bool[] _isDirty = new bool[256], _burns = new bool[256];
    private int _end, _stamp, _version;
    private SnapshotMirror? _mirror;

    public PropRows(float width, float height)
    {
        (_wide, _high) = (Math.Max(1, (int)MathF.Ceiling(width / Cell)), Math.Max(1, (int)MathF.Ceiling(height / Cell)));
        int cells = _wide * _high;
        (_held, _counts, _low, _top) = (new uint[cells][], new int[cells * Meshes], new float[cells], new float[cells]);
        Array.Fill(_low, float.MaxValue);
        Array.Fill(_top, float.MinValue);
    }

    public int Count => _rowOf.Count;
    /// <summary>All rows up to the last one ever used; a row that no cell names holds nothing.</summary>
    public ReadOnlySpan<PropRow> Rows => _rows.AsSpan(0, _end);
    /// <summary>How many rows there is room for.</summary>
    public int Room => _rows.Length;
    /// <summary>The runs of rows that the last <see cref="Follow"/> wrote with something else in them. More than <see cref="MaxRuns"/> of them (a fire over
    /// scattered trees) become one, from the first changed row to the last: some hundred KB once cost less than a thousand copies with their barriers.</summary>
    public IReadOnlyList<(int First, int Count)> Changed => _changed;
    /// <summary>Counts the times something changed, also only the list of a cell.</summary>
    public int Version { get; private set; }

    /// <summary>The row of a prop, -1 = it has none.</summary>
    public int RowOf(int id) => _rowOf.GetValueOrDefault(id, -1);
    public int IdOf(int row) => _id[row];

    /// <summary>Takes over what the mirror learned since the last call: after one delta only the props it names, else every prop is compared, and
    /// still only those that differ count as changed (a full snapshot in the middle of a game, a replay that jumps back).</summary>
    public void Follow(SnapshotMirror mirror)
    {
        _changed.Clear();
        if (ReferenceEquals(mirror, _mirror) && mirror.PropVersion == _version) return;
        bool step = ReferenceEquals(mirror, _mirror) && mirror.PropVersion == _version + 1 && !mirror.PropsReplaced;
        (_mirror, _version) = (mirror, mirror.PropVersion);
        if (step)
            for (int k = 0; k < mirror.ChangedId.Count; k++) // a changed prop is there twice: the second time nothing differs
            {
                if (mirror.ChangedKind[k] == PropKind.Wreck) continue;
                int id = mirror.ChangedId[k], at = mirror.IndexOf(id);
                if (at >= 0) Put(mirror.Props[at]);
                else if (_rowOf.TryGetValue(id, out int gone)) Remove(gone);
            }
        else
        {
            _stamp++;
            foreach (ref readonly PropView p in mirror.Props)
            {
                if (p.Kind == PropKind.Wreck) continue;
                int row = Put(p); // first: it may give _seen more room
                _seen[row] = _stamp;
            }
            for (int row = 0; row < _end; row++)
                if (_cell[row] >= 0 && _seen[row] != _stamp) Remove(row);
        }
        Runs();
    }

    private int Put(in PropView p)
    {
        PropRow made = PropRow.Of(p);
        int cell = Math.Clamp((int)(p.Pos.Z / Cell), 0, _high - 1) * _wide + Math.Clamp((int)(p.Pos.X / Cell), 0, _wide - 1);
        if (!_rowOf.TryGetValue(p.Id, out int row))
        {
            if (!_free.TryPop(out row)) row = _end++;
            if (row == _rows.Length) Grow();
            _rowOf[p.Id] = row;
            _id[row] = p.Id;
            Mark(row); // whatever the row held before
            Hold(cell, made.Mesh, row);
        }
        else if (_cell[row] != cell || _rows[row].Mesh != made.Mesh)
        {
            LetGo(row);
            Hold(cell, made.Mesh, row);
        }
        if (_rows[row] != made) Mark(row);
        _rows[row] = made;
        _low[cell] = MathF.Min(_low[cell], made.Place.Y);
        _top[cell] = MathF.Max(_top[cell], made.Place.Y + Tallest * made.Scale);
        // Also when nothing differs: a replay that jumps back sets the same tree on fire again.
        if (made.BurnEnd is not (PropRow.Never or PropRow.LongAgo) && !_burns[row]) { _burns[row] = true; _burning.Add(row); }
        return row;
    }

    private void Remove(int row)
    {
        LetGo(row);
        _rowOf.Remove(_id[row]);
        _rows[row].BurnEnd = PropRow.Never; // leaves the list of what burns
        _cell[row] = -1;
        _free.Push(row);
        Version++;
    }

    private void Mark(int row)
    {
        if (_isDirty[row]) return;
        _isDirty[row] = true;
        _dirty.Add(row);
    }

    private void Runs()
    {
        if (_dirty.Count == 0) return;
        Version++;
        _dirty.Sort();
        foreach (int row in _dirty)
        {
            _isDirty[row] = false;
            if (_changed.Count > 0 && _changed[^1] is var (first, count) && first + count == row) _changed[^1] = (first, count + 1);
            else _changed.Add((row, 1));
        }
        if (_changed.Count > MaxRuns)
        {
            var (first, last) = (_dirty[0], _dirty[^1]);
            _changed.Clear();
            _changed.Add((first, last - first + 1));
        }
        _dirty.Clear();
    }

    private void Grow()
    {
        int room = _rows.Length * 2;
        Array.Resize(ref _rows, room);
        Array.Resize(ref _id, room);
        Array.Resize(ref _cell, room);
        Array.Resize(ref _seen, room);
        Array.Resize(ref _isDirty, room);
        Array.Resize(ref _burns, room);
    }

    /// <summary>Into the cell's list, at the end of its mesh: each later mesh gives its first row's place and takes the one behind its last.</summary>
    private void Hold(int cell, uint mesh, int row)
    {
        Span<int> counts = _counts.AsSpan(cell * Meshes, Meshes);
        int at = 0;
        foreach (int n in counts) at += n;
        ref uint[]? held = ref _held[cell];
        if (held == null || at == held.Length) Array.Resize(ref held, Math.Max(8, at * 2));
        for (int m = Meshes - 1; m > mesh; m--)
        {
            int first = at - counts[m];
            held[at] = held[first];
            at = first;
        }
        held[at] = (uint)row;
        counts[(int)mesh]++;
        _cell[row] = cell;
    }

    private void LetGo(int row)
    {
        int cell = _cell[row], mesh = (int)_rows[row].Mesh, first = 0;
        Span<int> counts = _counts.AsSpan(cell * Meshes, Meshes);
        uint[] held = _held[cell]!;
        for (int m = 0; m < mesh; m++) first += counts[m];
        int hole = first + held.AsSpan(first, counts[mesh]).IndexOf((uint)row), end = first;
        for (int m = mesh; m < Meshes; m++)
        {
            end += counts[m];
            if (counts[m] == 0) continue;
            held[hole] = held[end - 1];
            hole = end - 1;
        }
        counts[mesh]--;
    }

    /// <summary>The rows of a cell with one mesh.</summary>
    public ReadOnlySpan<uint> Held(int cell, int mesh)
    {
        int first = 0;
        for (int m = 0; m < mesh; m++) first += _counts[cell * Meshes + m];
        return _held[cell].AsSpan(first, _counts[cell * Meshes + mesh]);
    }

    public int Cells => _wide * _high;

    /// <summary>The numbers of the rows in the cells that the camera sees, by level (near, far) and mesh, and where each of the 16 groups lies. A cell
    /// has one level for all its props, by the distance of its middle.</summary>
    public int Choose(FrameView view, ref uint[] list, Span<(int First, int Count)> groups)
    {
        if (_seenCells.Length < Cells) _seenCells = new int[Cells];
        groups.Clear();
        int seen = 0, all = 0;
        for (int cell = 0; cell < Cells; cell++)
        {
            if (_held[cell] == null || _low[cell] > _top[cell]) continue;
            float tall = (_top[cell] - _low[cell]) / 2;
            var middle = new Vector3((cell % _wide + 0.5f) * Cell, _low[cell] + tall, (cell / _wide + 0.5f) * Cell);
            if (!view.SphereVisible(middle, MathF.Sqrt(Cell * Cell / 2 + tall * tall) + 2)) continue; // 2: a crown leans over the edge
            bool far = Vector3.DistanceSquared(view.CamPos, middle) > PropRenderer.NatureFarDistance * PropRenderer.NatureFarDistance;
            _seenCells[seen++] = far ? ~cell : cell;
            for (int m = 0; m < Meshes; m++) groups[far ? Meshes + m : m].Count += _counts[cell * Meshes + m];
        }
        for (int g = 0; g < groups.Length; g++) { groups[g].First = all; all += groups[g].Count; groups[g].Count = 0; }
        if (list.Length < all) list = new uint[Math.Max(all, list.Length * 2)];
        for (int i = 0; i < seen; i++)
        {
            bool far = _seenCells[i] < 0;
            int cell = far ? ~_seenCells[i] : _seenCells[i], from = 0;
            uint[] held = _held[cell]!;
            for (int m = 0; m < Meshes; m++)
            {
                int n = _counts[cell * Meshes + m];
                ref var group = ref groups[far ? Meshes + m : m];
                for (int k = 0, to = group.First + group.Count; k < n; k++) list[to + k] = held[from + k];
                (group.Count, from) = (group.Count + n, from + n);
            }
        }
        return all;
    }

    private int[] _seenCells = [];

    /// <summary>The rows of the trees that burn or still glow at a tick; those that are cold leave the list.</summary>
    public IReadOnlyList<int> Burning(int tick)
    {
        for (int i = _burning.Count - 1; i >= 0; i--)
        {
            int row = _burning[i], end = _rows[row].BurnEnd;
            if (end != PropRow.Never && tick < end + PropRow.EmberTicks) continue;
            _burns[row] = false;
            _burning[i] = _burning[^1];
            _burning.RemoveAt(_burning.Count - 1);
        }
        return _burning;
    }
}
