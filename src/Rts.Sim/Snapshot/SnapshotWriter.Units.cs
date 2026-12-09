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
            float maxHp = Combat.Veterancy.MaxHealth(bp, u.VetLevel[i]); // veterancy-effective max health
            v.MaxHealth = maxHp;
            v.HealthFrac = maxHp > 0 ? u.Health[i] / maxHp : 1;
            v.BuildFrac = u.BuildFraction[i];
            v.Flags = u.Flags[i];
            v.Status = Systems.StealthSystem.StatusOf(w, i, viewArmy); // stealth/cloak (own/allied), EMP stun
            v.FactoryRepeat = u.Factory[i].Repeat;
            v.Kills = u.Kills[i];
            v.FireState = u.FireStates[i];
            v.TargetPreset = u.TargetPresets[i]; // (M5)
            v.ToggleOff = u.ToggleOff[i]; // (M6)
            v.VetLevel = u.VetLevel[i];
            v.VetExperience = u.VetExperience[i];
            v.OverchargeReload = bp.Weapons.Length > 0 && Combat.OverchargeSystem.WeaponIndex(bp) >= 0 ? Combat.OverchargeSystem.CooldownOf(w, i) : -1f;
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
            WriteWorkTarget(w, ref v, i, building, bs.Mode); // (V6) the beams' end point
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

    /// <summary>(V6) <see cref="UnitView.WorkTarget"/> / <see cref="UnitView.WorkPos"/>: the unit the build power works
    /// on, else (reclaiming with no unit target) the prop of the current Reclaim order or engineer patrol job.</summary>
    private static void WriteWorkTarget(SimWorld w, ref UnitView v, int i, UnitHandle building, BuilderMode mode)
    {
        var u = w.Units;
        v.WorkTarget = -1;
        v.WorkPos = default;
        if (u.IsActive(building))
        {
            int t = building.Index;
            v.WorkTarget = t;
            v.WorkPos = DMath.To3(u.Pos[t], u.Elevation[t] + w.BpOf(t).Visual.Size.Y * 0.5f);
            return;
        }
        if (mode != BuilderMode.Reclaim) return;
        var q = u.Orders[i];
        if (q.IsEmpty || q.Current.Type is not (OrderType.Reclaim or OrderType.Patrol) || !w.Props.IsActive(q.Current.Spawned)) return;
        var pp = w.Props.Pos[q.Current.Spawned.Index];
        v.WorkTarget = UnitView.WorkOnProp;
        v.WorkPos = DMath.To3(pp, w.Terrain.GetHeight(pp) + 0.3f);
    }
}
