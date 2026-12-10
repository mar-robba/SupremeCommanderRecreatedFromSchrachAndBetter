using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

/// <summary>Copies the world into a snapshot (on the sim thread, between ticks).</summary>
/// <remarks>Partial class, one file per part of the snapshot (<c>SnapshotWriter.*.cs</c>, docs/architecture/core.md
/// "Snapshot"). <see cref="Write(SimWorld, SimSnapshot, int)"/> calls the parts in a fixed order: keep it.</remarks>
public static partial class SnapshotWriter
{
    public static void Write(SimWorld w, SimSnapshot s) => Write(w, s, -1);

    /// <summary>viewArmy &gt;= 0: fog of war, the snapshot only contains what that army knows (IntelSnapshotWriter).</summary>
    public static void Write(SimWorld w, SimSnapshot s, int viewArmy) => Write(w, s, viewArmy, null);

    /// <summary>(E4) <paramref name="stream"/> != null: props and fog as deltas for that consumer (<see cref="SnapshotStream"/>);
    /// null: everything (<see cref="SimSnapshot.PropsFull"/>, <see cref="SimSnapshot.FogFull"/>).</summary>
    public static void Write(SimWorld w, SimSnapshot s, int viewArmy, SnapshotStream? stream)
    {
        if (stream != null) stream.Begin(w, s, viewArmy);
        else s.StreamSeq = s.PropBaseSeq = 0;
        var view = IntelSnapshotWriter.Begin(w, s, viewArmy, stream);
        s.Tick = w.Tick;
        s.WinningTeam = w.WinningTeam;
        s.Options = w.Options;
        WriteUnits(w, s, view, viewArmy); // SnapshotWriter.Units.cs (orders, factory queues: SnapshotWriter.Orders.cs)
        WriteProjectiles(w, s, view, viewArmy); // SnapshotWriter.World.cs
        WriteProps(w, s, view, viewArmy, stream); // (M7) fog memory of props; (E4) deltas
        WriteCrashes(w, s, view, viewArmy); // (M3) SnapshotWriter.World.cs
        WriteArmies(w, s); // SnapshotWriter.Armies.cs
        WriteEconBreakdown(w, s, viewArmy); // (M2) SnapshotWriter.Economy.cs
        Strategic.StrategicSnapshotWriter.Write(w, s, viewArmy);
        Transport.TransportSnapshotWriter.Write(w, s, viewArmy);
        StationSnapshotWriter.Write(w, s); // engineering stations at work
        PingSystem.WriteSnapshot(w, s, viewArmy); // (7b) map pings
        WriteEffects(w, s, view, viewArmy); // SnapshotWriter.World.cs
    }

    private static void Ensure<T>(ref T[] arr, int size)
    {
        if (arr.Length < size) Array.Resize(ref arr, Math.Max(size, arr.Length * 2));
    }
}
