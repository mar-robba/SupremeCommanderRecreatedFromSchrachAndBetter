using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>Applies validated player commands at the start of a tick. Sequential.</summary>
public static class CommandSystem
{
    public static void Run(SimWorld w, IReadOnlyList<Command> commands)
    {
        foreach (var c in commands)
        {
            if (!CommandValidation.IsWellFormed(w, c)) { Testing.SimCoverage.Command(w, c, false); continue; } // (A3) malformed
            if (c is SandboxCommand sb) { Testing.SimCoverage.Command(w, c, true); SandboxSystem.Apply(w, sb); continue; } // ignored outside sandbox
            if ((uint)c.Army >= (uint)w.Armies.Length || w.Armies[c.Army].Defeated) { Testing.SimCoverage.Command(w, c, false); continue; }
            Testing.SimCoverage.Command(w, c, true);
            switch (c)
            {
                case IssueOrderCommand io: ApplyIssueOrder(w, io); break;
                case StopCommand sc:
                    foreach (var h in sc.Units)
                    {
                        if (!Owns(w, c.Army, h)) continue;
                        StopUnit(w, h.Index);
                        // Stop also cancels a commander/SCU enhancement in progress (refund, like any new order).
                        if (w.Units.Upgrade[h.Index].Active && w.BpOf(h.Index).IsEnhanceable) UpgradeSystem.Cancel(w, h.Index);
                    }
                    break;
                case FactoryEnqueueCommand fe: FactorySystem.Enqueue(w, fe); break;
                case FactoryDequeueCommand fd: FactorySystem.Dequeue(w, fd); break;
                case FactoryEditCommand fe2: FactorySystem.Edit(w, fe2); break; // (M6) queue edits
                case FactoryRepeatCommand fr:
                    foreach (var h in fr.Factories)
                        if (Owns(w, c.Army, h)) w.Units.Factory[h.Index].Repeat = fr.Repeat;
                    break;
                case UpgradeCommand uc: UpgradeSystem.Apply(w, uc); break;
                case CancelUpgradeCommand cu: UpgradeSystem.Apply(w, cu); break;
                case SetPausedCommand sp: PauseSystem.Apply(w, sp); break;
                case SetToggleCommand st: Toggles.Apply(w, st); break; // (M6) separate toggles
                case SetSiloAutoCommand sa: Strategic.SiloSystem.SetAuto(w, sa); break;
                case SetSubmergedCommand ss: Naval.Submarines.Apply(w, ss); break;
                case SetEcoPriorityCommand ep: EcoPriorities.Apply(w, ep); break; // (M2)
                case SetFabricatorPolicyCommand fp: FabricatorPolicy.Set(w, fp); break; // (M2)
                case SetOverchargeCommand oc: Combat.OverchargeSystem.Apply(w, oc); break;
                case SetAutoOverchargeCommand ao: Combat.OverchargeSystem.ApplyAuto(w, ao); break; // (M5)
                case SetTargetPresetCommand tp: Combat.TargetPresets.Apply(w, tp); break; // (M5)
                case SetFireStateCommand fs: Combat.FireStates.Apply(w, fs); break;
                case EnhanceCommand en: Commander.EnhancementSystem.Apply(w, en); break;
                case RemoveEnhancementCommand re: Commander.EnhancementSystem.Apply(w, re); break;
                case PlayerLeftCommand pl: MultiplayerSystem.Apply(w, pl); break;
                case PlayerReturnedCommand pr: MultiplayerSystem.Apply(w, pr); break;
                case GiveUnitsCommand gu: DiplomacySystem.Apply(w, gu); break; // (6b) team play
                case GiveResourcesCommand gr: DiplomacySystem.Apply(w, gr); break;
                case EnableCheatToolsCommand ec: DiplomacySystem.Apply(w, ec); break;
                case MoveWaypointCommand mw: QueueEditSystem.Apply(w, mw); break; // (7b) orders & selection UX
                case DeleteWaypointCommand dw: QueueEditSystem.Apply(w, dw); break;
                case FormationMoveCommand fm: QueueEditSystem.Apply(w, fm); break;
                case MapPingCommand mp: PingSystem.Apply(w, mp); break;
                case AreaOrderCommand ao: AreaOrders.Apply(w, ao); break; // (M6) area reclaim / repair / assist / capture / attack
                case SelfDestructCommand sd:
                    foreach (var h in sd.Units)
                        if (Owns(w, c.Army, h)) w.KillUnit(h.Index, UnitHandle.None);
                    break;
                case DebugSpawnCommand ds:
                    if (!w.CheatsEnabled || (uint)ds.BlueprintIndex >= (uint)w.Blueprints.Count) break;
                    if (!Rules.Restrictions.Check(w, ds.BlueprintIndex)) break; // (M8) lobby restrictions bind the sandbox too
                    float step = MathF.Max(2f, w.Blueprints[ds.BlueprintIndex].Radius * 2f + 0.6f); // (A3) no hull overlap
                    for (int k = 0; k < Math.Min(ds.Count, 500); k++)
                    {
                        var p = w.Terrain.Clamp(w.Terrain.Clamp(ds.Pos, 1f) + new Vector2(k % 10, k / 10) * step, 1f); // (A3) on the map, a spot the unit can take
                        if (CommandValidation.DebugSpawnSpot(w, w.Blueprints[ds.BlueprintIndex], p)) w.SpawnUnit(ds.BlueprintIndex, ds.Army, p, 0, complete: true);
                    }
                    break;
            }
        }
    }

    public static bool Owns(SimWorld w, int army, UnitHandle h) => w.Units.IsActive(h) && w.Units.Army[h.Index] == army;

    public static void StopUnit(SimWorld w, int i)
    {
        w.Units.Orders[i].Clear();
        w.Units.Move[i].HasGoal = false;
        foreach (ref var ws in w.Units.WeaponsOf(i)) { ws.HasGroundTarget = false; }
        ConstructionSystem.StopBuilder(w, i);
    }

    /// <param name="presetOffsets">(7b) formation offsets per collected unit (sorted by index), e.g. a line formation
    /// (Orders/QueueEditSystem); null = the usual box formation.</param>
    internal static void ApplyIssueOrder(SimWorld w, IssueOrderCommand io, Vector2[]? presetOffsets = null)
    {
        // Collect valid units (deduplicated, deterministic order by index).
        var units = new List<int>(io.Units.Length);
        foreach (var h in io.Units)
            if (Owns(w, io.Army, h) && !units.Contains(h.Index)) units.Add(h.Index);
        if (units.Count == 0) return;
        units.Sort();

        var order = io.Order;
        Testing.SimCoverage.OrderIssued(w, order.Type);
        if (Transport.TransportOrders.Handles(order.Type)) { Transport.TransportOrders.Issue(w, io, units); return; }
        if (order.Type == OrderType.Build && !CanBuild(w, units, order.BlueprintIndex)) return;

        bool formation = order.Type is OrderType.Move or OrderType.AttackMove or OrderType.Patrol;
        Vector2 facing = default; // (E6) box formations face the order direction on arrival (Orders/Formations.cs)
        Vector2[]? offsets = presetOffsets != null && presetOffsets.Length == units.Count ? presetOffsets
            : formation && units.Count > 1 ? Formations.BoxOffsets(w, units, order.Pos, out facing) : null;
        if (!io.Queue) MovementSystem.AssignGroup(w, units, formation); // formation pace (pathfinding)
        if (!io.Queue && offsets != null) MovementSystem.BeginFormation(w, units, offsets, order, facing != default ? facing : order.Aux); // (E6) virtual leader

        for (int k = 0; k < units.Count; k++)
        {
            int i = units[k];
            var bp = w.BpOf(i);
            var o = order;
            if (offsets != null) o.FormationOffset = offsets[k];
            if (facing != default && Formations.FacesOnArrival(o.Type, bp)) o.Aux = facing;
            var q = w.Units.Orders[i];

            // Structures: only factories accept orders (they become rally orders for produced units); silos accept
            // Launch orders (Strategic module), and only silo launchers do.
            bool launch = o.Type == OrderType.Launch;
            if (launch && !Strategic.SiloSystem.IsLauncher(bp)) continue;
            if (o.Type == OrderType.Teleport && bp.Teleport == null) continue; // personal teleporter only (Commander/TeleportSystem)
            if (!launch && bp.IsStructure && !bp.Has(UnitCategory.Factory)
                && !(bp.IsStation && o.Type is OrderType.Guard or OrderType.Repair or OrderType.Reclaim)) continue; // engineering stations: assist / repair / reclaim (Economy/StationSystem)
            if (o.Type == OrderType.Build && !Array.Exists(bp.BuildIndices, b => b == o.BlueprintIndex)) continue;

            if (!io.Queue)
            {
                StopUnit(w, i);
            }

            if (o.Type == OrderType.Patrol)
            {
                // Patrol cycles between the previous waypoint (or current position) and the new point.
                o.Aux = q.IsEmpty ? w.Units.Pos[i] : q.At(q.Count - 1).Destination;
                q.Enqueue(o);
                if (!io.Queue)
                {
                    var back = o;
                    back.Pos = w.Units.Pos[i];
                    back.FormationOffset = Vector2.Zero;
                    back.Aux = o.Destination;
                    q.Enqueue(back);
                }
            }
            else
            {
                q.Enqueue(o);
            }
        }
    }

    private static bool CanBuild(SimWorld w, List<int> units, int bpIndex)
    {
        if ((uint)bpIndex >= (uint)w.Blueprints.Count || !Rules.Restrictions.Check(w, bpIndex)) return false; // (M8)
        foreach (int i in units)
            if (Array.IndexOf(w.BpOf(i).BuildIndices, bpIndex) >= 0) return true;
        return false;
    }
}
