using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

public static partial class SnapshotWriter
{
    private static void WriteProjectiles(SimWorld w, SimSnapshot s, byte[]? view, int viewArmy)
    {
        var p = w.Projectiles;
        Ensure(ref s.Projectiles, p.AliveCount);
        s.ProjectileCount = 0;
        for (int k = 0; k < p.AliveCount; k++)
        {
            int i = p.AliveList[k];
            if (!p.Alive[i]) continue;
            if (view != null && !IntelSnapshotWriter.ProjectileVisible(w, viewArmy, p.Army[i], p.Pos[i])) continue;
            s.Projectiles[s.ProjectileCount++] = new ProjectileView
            {
                Id = p.Id[i], Pos = p.Pos[i], Vel = p.Vel[i], Army = p.Army[i], SourceBp = p.SourceBp[i], WeaponIndex = p.WeaponIndex[i], Flags = p.Flags[i],
                Source = p.Source[i],
            };
        }
    }

    /// <summary>Props; fog (M7): only what the view army's team knows (Intel/PropFog.cs: explored cells, last seen).</summary>
    private static void WriteProps(SimWorld w, SimSnapshot s, byte[]? view, int viewArmy, SnapshotStream? stream)
    {
        if (stream != null && !stream.Full) { stream.WritePropDeltas(w, s, viewArmy, view != null); return; } // (E4)
        s.PropsFull = true;
        s.PropRemovedCount = 0;
        WriteAllProps(w, s, view, viewArmy);
        stream?.AfterFullProps(s);
    }

    private static void WriteAllProps(SimWorld w, SimSnapshot s, byte[]? view, int viewArmy)
    {
        var props = w.Props;
        var propList = props.AliveList;
        Ensure(ref s.Props, propList.Length);
        s.PropCount = 0;
        if (view != null) { Systems.PropFog.WriteProps(w, s, viewArmy, IntelSnapshotWriter.PropMarks(w)); return; }
        foreach (int i in propList)
        {
            s.Props[s.PropCount++] = new PropView
            {
                Id = props.Id[i], Bp = props.BlueprintIndex[i], Pos = DMath.To3(props.Pos[i], w.Terrain.GetHeight(props.Pos[i])),
                Heading = props.Heading[i], Radius = props.Radius[i],
                Mass = props.Mass[i], MassMax = props.MassMax[i], Energy = props.Energy[i], EnergyMax = props.EnergyMax[i],
                Kind = props.Kind[i], Flags = props.Flags[i], Variant = props.Variant[i], FallHeading = props.FallHeading[i],
                StateTick = props.StateTick[i], BurnEnd = props.BurnEnd[i],
                Health = props.Health[i], HealthMax = props.HealthMax[i], FallTick = props.FallTick[i],
            };
        }
    }

    /// <summary>(M3) Falling aircraft (<see cref="Combat.AirCrash"/>); fog: as projectiles.</summary>
    private static void WriteCrashes(SimWorld w, SimSnapshot s, byte[]? view, int viewArmy)
    {
        s.CrashCount = 0;
        if (!Combat.AirCrashState.TryGet(w, out var st) || st.Falling.Count == 0) return;
        Ensure(ref s.Crashes, st.Falling.Count);
        foreach (var c in st.Falling)
        {
            if (view != null && !IntelSnapshotWriter.ProjectileVisible(w, viewArmy, c.Army, c.Pos)) continue;
            s.Crashes[s.CrashCount++] = new CrashView
            {
                Index = c.Unit.Index, Gen = c.Unit.Generation, Bp = c.Bp, Army = c.Army, StartTick = c.StartTick,
                Pos = c.Pos, Vel = c.Vel, Heading = c.Heading,
            };
        }
    }

    /// <summary>The effect events of the tick (fog: only the visible ones); clears the world's list.</summary>
    private static void WriteEffects(SimWorld w, SimSnapshot s, byte[]? view, int viewArmy)
    {
        s.Effects.Clear();
        if (view != null) IntelSnapshotWriter.AddVisibleEffects(w, s, viewArmy);
        else s.Effects.AddRange(w.Events.Effects);
        w.Events.Effects.Clear();
    }
}
