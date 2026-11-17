using System.Numerics;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

/// <summary>Working engineering stations of the snapshot (Economy/StationSnapshotWriter).</summary>
public sealed partial class SimSnapshot
{
    /// <summary>Engineering stations among Units that work this tick, and where (Economy/StationViews.cs), [0..StationJobCount).</summary>
    public StationJobView[] StationJobs = new StationJobView[4];
    public int StationJobCount;
}
