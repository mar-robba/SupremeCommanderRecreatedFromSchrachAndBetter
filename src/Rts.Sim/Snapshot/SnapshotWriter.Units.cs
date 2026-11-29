using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

public static partial class SnapshotWriter
{
    /// <summary>The units (all, or those the view army sees), each with its orders and factory queue.</summary>
    private static void WriteUnits(SimWorld w, SimSnapshot s, byte[]? view, int viewArmy)
    {
        var u = w.Units;
        if (s.SlotToView.Length != u.Capacity) s.SlotToView = new int[u.Capacity];
        Array.Fill(s.SlotToView, -1);
        Ensure(ref s.Units, u.AliveCount);
        s.UnitCount = 0;
        s.OrderCount = 0;
        s.FactoryQueueCount = 0;

        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            if (!u.IsActive(i)) continue;
            if (view != null && view[i] != IntelSnapshotWriter.Visible) continue;
            var bp = w.BpOf(i);
            ref var v = ref s.Units[s.UnitCount];
            v.Index = i;
            v.Gen = u.Gen[i];
            v.Bp = u.Bp[i];
            v.Army = u.Army[i];
            v.Pos = DMath.To3(u.Pos[i], u.Elevation[i]);
            v.Heading = u.Heading[i];
            v.TurretHeading = bp.Weapons.Length > 0 ? u.Weapons[i * UnitStore.MaxWeapons].TurretHeading : u.Heading[i];
            float maxHp = Combat.Veterancy.MaxHealth(bp, u.Kills[i]); // veterancy-effective max health
            v.MaxHealth = maxHp;
            v.HealthFrac = maxHp > 0 ? u.Health[i] / maxHp : 1;
            v.BuildFrac = u.BuildFraction[i];
            v.Flags = u.Flags[i];
            v.Status = Systems.StealthSystem.StatusOf(w, i, viewArmy); // stealth/cloak (own/allied), EMP stun
            v.FactoryRepeat = u.Factory[i].Repeat;
            v.Kills = u.Kills[i];
            v.FireState = u.FireStates[i];
            ref readonly var econ = ref u.Econ[i];
            v.AdjMassProd = econ.AdjMassProd;
            v.AdjEnergyProd = econ.AdjEnergyProd;
            v.AdjEnergyUse = econ.AdjEnergyUse;
            v.AdjMassUse = econ.AdjMassUse;
            v.EcoPriority = view != null && w.IsEnemy(viewArmy, u.Army[i]) ? Systems.EcoPriority.Normal : econ.Priority; // (M2)
            ref readonly var bs = ref u.Builder[i];
            v.WorkMode = bs.Mode;
            v.CaptureFrac = Systems.CaptureSystem.Progress(w, i); // an enemy is capturing this unit
            v.TeleportFrac = Commander.TeleportSystem.Progress(w, i); // personal teleporter charge, -1 = none
            v.WorkProgress = -1;
            var building = u.Factory[i].Current.IsNone ? u.Builder[i].Target : u.Factory[i].Current;
            if (u.IsActive(building)) v.WorkProgress = u.BuildFraction[building.Index];
            ref readonly var up = ref u.Upgrade[i];
            v.UpgradeBp = up.Active ? up.TargetBp : -1;
            v.UpgradeFrac = up.Active ? up.Fraction : 0;
            if (up.Active) v.WorkProgress = up.Fraction; // an upgrading structure works on its upgrade
            else if (u.Builder[i].Mode == BuilderMode.Upgrade && u.IsActive(building) && u.Upgrade[building.Index].Active)
                v.WorkProgress = u.Upgrade[building.Index].Fraction; // engineer assisting an upgrade
            else if (bs.Mode == BuilderMode.Capture && u.IsActive(building))
                v.WorkProgress = Systems.CaptureSystem.Progress(w, building.Index); // captor: the target's capture progress
            else if (bs.Mode == BuilderMode.Stockpile && u.IsActive(building))
                v.WorkProgress = Strategic.SiloSystem.Progress(w, building.Index); // engineer assisting a silo: its missile progress

            WriteOrders(w, s, ref v, i, view, viewArmy);
            WriteFactoryQueue(w, s, ref v, i, view, viewArmy);
            WriteWeapons(w, s, s.UnitCount, i, bp); // (V5) per-weapon yaw / pitch / shot tick: SnapshotWriter.Weapons.cs

            s.SlotToView[i] = s.UnitCount;
            s.UnitCount++;
        }
    }
}
