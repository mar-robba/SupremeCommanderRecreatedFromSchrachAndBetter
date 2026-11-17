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
            };
        }
    }

    private static void WriteProps(SimWorld w, SimSnapshot s)
    {
        var props = w.Props;
        var propList = props.AliveList;
        Ensure(ref s.Props, propList.Length);
        s.PropCount = 0;
        foreach (int i in propList)
        {
            s.Props[s.PropCount++] = new PropView
            {
                Id = props.Id[i], Bp = props.BlueprintIndex[i], Pos = DMath.To3(props.Pos[i], w.Terrain.GetHeight(props.Pos[i])),
                Heading = props.Heading[i], Radius = props.Radius[i],
                Mass = props.Mass[i], MassMax = props.MassMax[i], Energy = props.Energy[i], EnergyMax = props.EnergyMax[i],
                Kind = props.Kind[i], Flags = props.Flags[i], Variant = props.Variant[i], FallHeading = props.FallHeading[i],
                StateTick = props.StateTick[i], BurnEnd = props.BurnEnd[i],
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
