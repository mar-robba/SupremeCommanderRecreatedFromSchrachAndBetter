using System.Numerics;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

/// <summary>Shields, missile silos and strategic launches of the snapshot (Strategic/StrategicSnapshotWriter.cs).</summary>
public sealed partial class SimSnapshot
{
    // ---- Strategic module (shields, silos, launches): see Strategic/StrategicSnapshotWriter.cs ----
    /// <summary>Shield domes of units in this snapshot, [0..ShieldCount).</summary>
    public ShieldView[] Shields = new ShieldView[16];
    public int ShieldCount;
    /// <summary>Missile silos of the view army's team, [0..SiloCount).</summary>
    public SiloView[] Silos = new SiloView[8];
    public int SiloCount;
    /// <summary>Recent missile launches (strategic: global; tactical: own team and seen ones; newest last,
    /// <see cref="LaunchView.Kind"/>) and the total launch count (serials are not contiguous per viewer).</summary>
    public readonly List<LaunchView> Launches = new();
    public int LaunchSerial;
}
