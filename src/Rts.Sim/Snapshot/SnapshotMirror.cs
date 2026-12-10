using System.Numerics;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

/// <summary>
/// (E4) The consumer side of a <see cref="SnapshotStream"/>: the props and the fog grid the view knows, rebuilt from full
/// snapshots and kept by the deltas (pure, no raylib: the client's renderers, picking and minimap read it, and the sim's
/// tests and fog invariants check it against a full write). Apply every snapshot taken, in order; a snapshot written
/// without a stream (<see cref="SimSnapshot.StreamSeq"/> 0) is always full.
/// </summary>
public sealed class SnapshotMirror
{
    private readonly Dictionary<int, int> _index = new();
    private PropView[] _props = new PropView[64];

    /// <summary>The props the view knows, [0..PropCount) (order: arrival; removals swap the last one in).</summary>
    public ReadOnlySpan<PropView> Props => _props.AsSpan(0, PropCount);
    public int PropCount { get; private set; }
    /// <summary><see cref="SimSnapshot.StreamSeq"/> of the last applied snapshot (-1 = none).</summary>
    public long Seq { get; private set; } = -1;
    /// <summary>False until a full snapshot arrives, and after a delta that does not follow this mirror's state.</summary>
    public bool Valid { get; private set; }
    /// <summary>Bumped by every apply that changed the props (or replaced them).</summary>
    public int PropVersion { get; private set; }
    /// <summary>The last apply replaced every prop (rebuild whatever is cached over them).</summary>
    public bool PropsReplaced { get; private set; }
    /// <summary>Positions of the props added, changed or removed by the last apply (empty when replaced).</summary>
    public readonly List<Vector3> ChangedAt = new();
    /// <summary>Kinds of the props of <see cref="ChangedAt"/> (same order).</summary>
    public readonly List<PropKind> ChangedKind = new();

    /// <summary>Fog grid of the view (0 unexplored, 128 explored, 255 in vision), row-major FogCols × FogRows.</summary>
    public byte[] Fog { get; private set; } = [];
    public int FogCols { get; private set; }
    public int FogRows { get; private set; }
    public float FogCellSize { get; private set; }
    /// <summary>The view has fog (a filtered snapshot).</summary>
    public bool HasFog { get; private set; }
    /// <summary>Bumped by every apply of a filtered snapshot.</summary>
    public int FogVersion { get; private set; }
    /// <summary>The last apply replaced the whole grid (else only <see cref="FogChanged"/>).</summary>
    public bool FogReplaced { get; private set; }
    /// <summary>Rectangles of cells the last apply changed (Offset unused).</summary>
    public readonly List<FogRect> FogChanged = new();

    /// <summary>Forget everything (a new game); the next snapshot must be full.</summary>
    public void Reset()
    {
        _index.Clear();
        PropCount = 0;
        Seq = -1;
        Valid = false;
        HasFog = false;
        PropVersion++;
        PropsReplaced = true;
    }

    /// <summary>Applies a taken snapshot. False = it is a delta this mirror cannot follow (none applied, or its base is
    /// newer than the last applied one): nothing changed; the caller asks for a full one
    /// (<see cref="SnapshotStream.RequestFull"/>).</summary>
    public bool Apply(SimSnapshot s)
    {
        if (s.StreamSeq != 0 && s.StreamSeq == Seq) return true;
        if ((!s.PropsFull || !s.FogFull) && (!Valid || s.PropBaseSeq > Seq)) { Valid = false; return false; }
        ChangedAt.Clear();
        ChangedKind.Clear();
        PropsReplaced = s.PropsFull;
        if (s.PropsFull)
        {
            _index.Clear();
            PropCount = 0;
            for (int k = 0; k < s.PropCount; k++) Put(s.Props[k]);
            PropVersion++;
        }
        else if (s.PropCount + s.PropRemovedCount > 0)
        {
            for (int k = 0; k < s.PropRemovedCount; k++) Remove(s.PropRemoved[k]);
            for (int k = 0; k < s.PropCount; k++)
            {
                ref readonly var p = ref s.Props[k];
                if (_index.TryGetValue(p.Id, out int i)) { Mark(_props[i]); _props[i] = p; }
                else Put(p);
                Mark(p);
            }
            PropVersion++;
        }
        ApplyFog(s);
        Seq = s.StreamSeq;
        Valid = true;
        return true;
    }

    /// <summary>Fog value at a world point (255 without fog).</summary>
    public byte FogAt(Vector2 p)
    {
        if (!HasFog || FogCellSize <= 0) return 255;
        int cx = Math.Clamp((int)(p.X / FogCellSize), 0, FogCols - 1);
        int cz = Math.Clamp((int)(p.Y / FogCellSize), 0, FogRows - 1);
        return Fog[cz * FogCols + cx];
    }

    /// <summary>Index of prop <paramref name="id"/> in <see cref="Props"/>, -1 if the view does not know it.</summary>
    public int IndexOf(int id) => _index.TryGetValue(id, out int i) ? i : -1;

    private void ApplyFog(SimSnapshot s)
    {
        FogChanged.Clear();
        HasFog = s.ViewArmy >= 0 && s.FogCols > 0;
        if (!HasFog) { FogReplaced = true; return; }
        FogVersion++;
        FogCellSize = s.FogCellSize;
        if (s.FogFull)
        {
            FogReplaced = true;
            int cells = s.FogCols * s.FogRows;
            if (Fog.Length != cells) Fog = new byte[cells];
            s.Fog.AsSpan(0, cells).CopyTo(Fog);
            FogCols = s.FogCols;
            FogRows = s.FogRows;
            return;
        }
        FogReplaced = false;
        for (int k = 0; k < s.FogRectCount; k++)
        {
            var r = s.FogRects[k];
            for (int y = 0; y < r.H; y++)
                s.FogDelta.AsSpan(r.Offset + y * r.W, r.W).CopyTo(Fog.AsSpan((r.Y + y) * FogCols + r.X, r.W));
            FogChanged.Add(r);
        }
    }

    private void Put(in PropView p)
    {
        if (PropCount == _props.Length) Array.Resize(ref _props, _props.Length * 2);
        _index[p.Id] = PropCount;
        _props[PropCount++] = p;
    }

    private void Remove(int id)
    {
        if (!_index.Remove(id, out int i)) return;
        Mark(_props[i]);
        int last = --PropCount;
        if (i != last)
        {
            _props[i] = _props[last];
            _index[_props[i].Id] = i;
        }
    }

    private void Mark(in PropView p)
    {
        ChangedAt.Add(p.Pos);
        ChangedKind.Add(p.Kind);
    }
}
