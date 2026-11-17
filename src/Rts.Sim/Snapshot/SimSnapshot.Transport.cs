using System.Numerics;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

/// <summary>Carriers, cargo and ferry routes of the snapshot (Transport/TransportSnapshotWriter.cs).</summary>
public sealed partial class SimSnapshot
{
    // ---- Transport module (cargo, ferry routes): see Transport/TransportSnapshotWriter.cs ----
    /// <summary>Carriers among Units (transports, air staging, Atlantis) with their cargo, [0..CargoViewCount).</summary>
    public CargoView[] CargoViews = new CargoView[8];
    public int CargoViewCount;
    /// <summary>Units inside carriers (ranges given by CargoView.Start/Count), [0..CargoUnitCount).</summary>
    public CargoUnitView[] CargoUnits = new CargoUnitView[16];
    public int CargoUnitCount;
    /// <summary>Ferry routes of the view army's team (all armies without fog), [0..FerryCount).</summary>
    public FerryView[] Ferries = new FerryView[4];
    public int FerryCount;
}
