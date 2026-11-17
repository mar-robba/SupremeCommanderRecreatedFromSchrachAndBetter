using System.Numerics;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

/// <summary>An engineering station at work, in the snapshot: where its build power goes this tick (the client draws
/// the Hive's beam / the Kennel's drones from the station to this point).</summary>
public struct StationJobView
{
    /// <summary>Station unit slot / generation (look it up with SimSnapshot.TryGetUnit).</summary>
    public int Unit, Gen;
    /// <summary>The point worked on: the center of the target unit, or the prop being reclaimed.</summary>
    public Vector3 To;
    /// <summary>What it does there (Repair, Build / Assist / Upgrade, Reclaim).</summary>
    public BuilderMode Mode;
}

/// <summary>Writes <see cref="SimSnapshot.StationJobs"/> (called by SnapshotWriter after the units, so fog applies:
/// only stations present in the snapshot are listed).</summary>
internal static class StationSnapshotWriter
{
    public static void Write(SimWorld w, SimSnapshot s)
    {
        s.StationJobCount = 0;
        if (!StationState.TryGet(w, out var st)) return;
        var u = w.Units;
        foreach (var h in st.Stations)
        {
            if (!u.IsActive(h) || !StationSystem.WorkPoint(w, st, h.Index, out var to)) continue;
            if (!s.TryGetUnit(h.Index, h.Generation, out _)) continue;
            if (s.StationJobs.Length <= s.StationJobCount) Array.Resize(ref s.StationJobs, s.StationJobs.Length * 2);
            s.StationJobs[s.StationJobCount++] = new StationJobView { Unit = h.Index, Gen = h.Generation, To = to, Mode = u.Builder[h.Index].Mode };
        }
    }
}
