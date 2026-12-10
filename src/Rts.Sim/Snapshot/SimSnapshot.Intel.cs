using System.Numerics;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

/// <summary>Fog of war, radar blips and ghosts of the snapshot (Intel/IntelSnapshotWriter.cs).</summary>
public sealed partial class SimSnapshot
{
    // ---- Fog of war (intel module): see SimRunner.ViewArmy and Intel/IntelSnapshotWriter.cs ----
    /// <summary>Army whose intel filtered this snapshot; -1 = no fog (everything visible, Fog empty). With a view
    /// army, Units only holds units it can see, Projectiles/Effects only what is in its vision (plus allied shots).</summary>
    public int ViewArmy = -1;
    /// <summary>Per fog cell (row-major FogCols x FogRows, cell = FogCellSize world units): 0 unexplored,
    /// 128 explored but not in vision, 255 in vision.</summary>
    public byte[] Fog = [];
    public int FogCols, FogRows;
    public float FogCellSize;
    /// <summary>Changes whenever the sim recomputed intel (re-upload the fog texture).</summary>
    public int FogVersion;
    /// <summary>(E4) True: <see cref="Fog"/> holds the whole grid. False (stream delta, same base as
    /// <see cref="PropBaseSeq"/>): <see cref="Fog"/> is NOT valid; the cells changed since the base are in
    /// <see cref="FogRects"/> + <see cref="FogDelta"/> (read the grid through a <see cref="SnapshotMirror"/>).</summary>
    public bool FogFull = true;
    /// <summary>(E4) Changed rectangles of a delta, [0..FogRectCount); their cells, row by row, in <see cref="FogDelta"/>.</summary>
    public FogRect[] FogRects = new FogRect[16];
    public int FogRectCount;
    public byte[] FogDelta = [];
    /// <summary>Radar/sonar contacts (enemy units detected but not visible), [0..BlipCount).</summary>
    public BlipView[] Blips = new BlipView[64];
    public int BlipCount;
    /// <summary>Last-seen enemy structures not currently visible ("ghosts"), [0..GhostCount).</summary>
    public GhostView[] Ghosts = new GhostView[64];
    public int GhostCount;
}

/// <summary>(E4) A rectangle of fog cells in a delta snapshot: columns [X, X+W), rows [Y, Y+H); its W×H bytes start at
/// <see cref="Offset"/> in <see cref="SimSnapshot.FogDelta"/>, row-major.</summary>
public struct FogRect
{
    public int X, Y, W, H, Offset;
}
