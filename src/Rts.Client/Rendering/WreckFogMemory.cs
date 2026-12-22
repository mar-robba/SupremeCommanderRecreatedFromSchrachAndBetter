using System.Numerics;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (10b-2, G11; M7) The wrecks of the snapshot (pure, no raylib; tests in <c>RangeRingFogMemoryTests</c>). Since M7 the
/// sim does the fog memory of props (Intel/PropFog.cs): a fogged snapshot holds only the props the view army's team
/// knows, each in the state it last saw (never-explored cells: none). So this class only picks the wrecks out of the
/// props (trees and rocks: <c>PropRenderer.Nature</c>) into a reused buffer; <see cref="FogAt"/> serves the deposit and
/// minimap fog tests. (E4) It reads the client's <see cref="SnapshotMirror"/>: after a delta only the changed props
/// are visited (<see cref="SnapshotMirror.ChangedId"/>); a replaced set or a missed apply rebuilds the list.
/// </summary>
public sealed class WreckFogMemory
{
    private PropView[] _out = new PropView[64];
    private int _outCount;
    private readonly Dictionary<int, int> _at = new();
    private SnapshotMirror? _mirror;
    private int _version = int.MinValue;

    /// <summary>Wrecks to draw this frame (live in vision, last seen under the fog: the sim decided).</summary>
    public ReadOnlySpan<PropView> Wrecks => _out.AsSpan(0, _outCount);
    /// <summary>Bumped whenever <see cref="Wrecks"/> changed.</summary>
    public int Version { get; private set; }

    /// <summary>Fog value at a world point: 0 unexplored, 128 explored, 255 in vision (255 when the view has no fog).</summary>
    public static byte FogAt(SnapshotMirror m, Vector2 p) => m.FogAt(p);

    /// <summary>Call every frame; works only when the mirror's props changed.</summary>
    public void Update(SnapshotMirror m)
    {
        if (ReferenceEquals(m, _mirror) && m.PropVersion == _version) return;
        bool step = ReferenceEquals(m, _mirror) && m.PropVersion == _version + 1 && !m.PropsReplaced;
        _mirror = m;
        _version = m.PropVersion;
        Version++;
        if (!step)
        {
            _outCount = 0;
            _at.Clear();
            var all = m.Props;
            for (int k = 0; k < all.Length; k++)
                if (all[k].Kind == PropKind.Wreck) Put(all[k]);
            return;
        }
        var props = m.Props;
        for (int k = 0; k < m.ChangedId.Count; k++)
        {
            if (m.ChangedKind[k] != PropKind.Wreck) continue;
            int id = m.ChangedId[k], i = m.IndexOf(id);
            if (i >= 0 && props[i].Kind == PropKind.Wreck) Put(props[i]);
            else Remove(id);
        }
    }

    private void Put(in PropView p)
    {
        if (_at.TryGetValue(p.Id, out int i)) { _out[i] = p; return; }
        if (_outCount == _out.Length) Array.Resize(ref _out, _outCount * 2);
        _at[p.Id] = _outCount;
        _out[_outCount++] = p;
    }

    private void Remove(int id)
    {
        if (!_at.Remove(id, out int i)) return;
        int last = --_outCount;
        if (i == last) return;
        _out[i] = _out[last];
        _at[_out[i].Id] = i;
    }

    public void Clear()
    {
        _outCount = 0;
        _at.Clear();
        _mirror = null;
        _version = int.MinValue;
        Version++;
    }
}
