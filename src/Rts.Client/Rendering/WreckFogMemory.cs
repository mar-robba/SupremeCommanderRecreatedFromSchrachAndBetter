using System.Numerics;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (10b-2, G11; M7) The wrecks of the snapshot (pure, no raylib; tests in <c>RangeRingFogMemoryTests</c>). Since M7 the
/// sim does the fog memory of props (Intel/PropFog.cs): a fogged snapshot holds only the props the view army's team
/// knows, each in the state it last saw (never-explored cells: none). So this class only picks the wrecks out of the
/// props (trees and rocks: <c>PropRenderer.Nature</c>), once per snapshot, into a reused buffer; <see cref="FogAt"/> /
/// <see cref="HasFog"/> serve the deposit and minimap fog tests.
/// </summary>
public sealed class WreckFogMemory
{
    private PropView[] _out = new PropView[64];
    private int _outCount;
    private SimSnapshot? _snap;
    private int _tick = int.MinValue;

    /// <summary>Wrecks to draw this frame (live in vision, last seen under the fog: the sim decided).</summary>
    public ReadOnlySpan<PropView> Wrecks => _out.AsSpan(0, _outCount);

    /// <summary>Fog value at a world point: 0 unexplored, 128 explored, 255 in vision (255 when the snapshot has no fog).</summary>
    public static byte FogAt(SimSnapshot s, Vector2 p)
    {
        if (s.ViewArmy < 0 || s.FogCols <= 0 || s.FogCellSize <= 0 || s.Fog.Length < s.FogCols * s.FogRows) return 255;
        int cx = Math.Clamp((int)(p.X / s.FogCellSize), 0, s.FogCols - 1);
        int cz = Math.Clamp((int)(p.Y / s.FogCellSize), 0, s.FogRows - 1);
        return s.Fog[cz * s.FogCols + cx];
    }

    public static bool HasFog(SimSnapshot s) => s.ViewArmy >= 0 && s.FogCols > 0 && s.Fog.Length >= s.FogCols * s.FogRows;

    /// <summary>Call every frame; works only when the snapshot (reference or tick) changed.</summary>
    public void Update(SimSnapshot cur)
    {
        if (ReferenceEquals(cur, _snap) && cur.Tick == _tick) return;
        _snap = cur;
        _tick = cur.Tick;
        _outCount = 0;
        for (int k = 0; k < cur.PropCount; k++)
        {
            ref var p = ref cur.Props[k];
            if (p.Kind != PropKind.Wreck) continue;
            if (_outCount == _out.Length) Array.Resize(ref _out, _outCount * 2);
            _out[_outCount++] = p;
        }
    }

    public void Clear()
    {
        _outCount = 0;
        _snap = null;
        _tick = int.MinValue;
    }
}
