using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// (A3) The shape check every command passes before <see cref="CommandSystem"/> applies it (docs/architecture/orders.md
/// "Command validation"): handle arrays and strings present, every float finite, every enum a defined value. A command
/// that fails is dropped whole, like a command of a non-existing army. The UI and the AI never produce such commands,
/// so the check changes no result of a normal game; it keeps a malformed command (a bad peer, a damaged replay, the fuzz
/// player of <c>Testing/FuzzPlayer</c>) from crashing or poisoning the sim. What a well-formed command may still ask for
/// (a foreign unit, an off-map point, an unbuildable blueprint) is each system's own check. Handles stored in an
/// order (target, spawned) must name an existing slot and a generation that is not in the future: such a handle would
/// become valid, for another unit, once the slot is reused (no client or AI can see a unit before it exists).
/// </summary>
public static class CommandValidation
{
    public static bool IsWellFormed(SimWorld w, Command c) => c switch
    {
        IssueOrderCommand io => io.Units != null && WellFormed(io.Order) && NotFuture(w, io.Order.Target) && NotFuture(w, io.Order.Spawned),
        StopCommand s => s.Units != null,
        FactoryEnqueueCommand fe => fe.Factories != null,
        FactoryDequeueCommand fd => fd.Factories != null,
        FactoryRepeatCommand fr => fr.Factories != null,
        SelfDestructCommand sd => sd.Units != null,
        DebugSpawnCommand ds => Finite(ds.Pos),
        GiveUnitsCommand gu => gu.Units != null,
        GiveResourcesCommand gr => float.IsFinite(gr.Mass) && float.IsFinite(gr.Energy),
        EnhanceCommand en => en.Units != null && en.Enhancement != null,
        RemoveEnhancementCommand re => re.Units != null && Enum.IsDefined(re.Slot),
        SetFireStateCommand fs => fs.Units != null && Enum.IsDefined(fs.State),
        SetPausedCommand sp => sp.Units != null,
        SetSiloAutoCommand sa => sa.Units != null,
        SetSubmergedCommand ss => ss.Units != null,
        SetEcoPriorityCommand ep => ep.Units != null && Enum.IsDefined(ep.Priority),
        SetFabricatorPolicyCommand fp => float.IsFinite(fp.Threshold),
        PlayerLeftCommand pl => Enum.IsDefined(pl.Action),
        SetOverchargeCommand oc => oc.Units != null,
        SetAutoOverchargeCommand ao => ao.Units != null, // (M5)
        SetTargetPresetCommand tp => tp.Units != null && Enum.IsDefined(tp.Preset), // (M5)
        MapPingCommand mp => Enum.IsDefined(mp.Kind) && Finite(mp.Pos),
        MoveWaypointCommand mw => mw.Units != null && Finite(mw.From) && Finite(mw.To),
        DeleteWaypointCommand dw => dw.Units != null && Finite(dw.At),
        FormationMoveCommand fm => fm.Units != null && Enum.IsDefined(fm.Type) && Finite(fm.From) && Finite(fm.To) && Finite(fm.Facing),
        SandboxSpawnCommand sp => Finite(sp.Pos),
        SandboxToggleCommand st => Enum.IsDefined(st.Toggle),
        SandboxSetAiCommand sa => sa.Difficulty is null || Enum.IsDefined(sa.Difficulty.Value),
        SandboxUnitActionCommand ua => ua.Units != null && Enum.IsDefined(ua.Action) && float.IsFinite(ua.Amount),
        SandboxClearAreaCommand ca => Finite(ca.Center) && float.IsFinite(ca.Radius),
        SandboxNukeCommand nk => Finite(nk.Target) && float.IsFinite(nk.InnerRadius) && float.IsFinite(nk.OuterRadius)
                                 && float.IsFinite(nk.InnerDamage) && float.IsFinite(nk.OuterDamage),
        AreaOrderCommand ao => ao.Units != null && Enum.IsDefined(ao.Type) && Finite(ao.Center) && float.IsFinite(ao.Radius), // (M6)
        SetToggleCommand st => st.Units != null && Enum.IsDefined(st.Kind), // (M6)
        FactoryEditCommand fq => fq.Factories != null && Enum.IsDefined(fq.Op) && fq.Count >= 0, // (M6)
        UpgradeCommand u => u.Units != null,
        CancelUpgradeCommand cu => cu.Units != null,
        _ => true,
    };

    /// <summary>An order a command may carry: a defined type, finite position, heading and offsets.</summary>
    public static bool WellFormed(in Order o) =>
        Enum.IsDefined(o.Type) && Finite(o.Pos) && Finite(o.Aux) && Finite(o.FormationOffset) && float.IsFinite(o.Heading);

    /// <summary>None, or a slot in range whose generation is not in the future (a stale handle of a dead unit is fine).</summary>
    public static bool NotFuture(SimWorld w, UnitHandle h) =>
        h.IsNone || (uint)h.Index < (uint)w.Units.Capacity && h.Generation <= w.Units.Gen[h.Index];

    /// <summary>Where <see cref="DebugSpawnCommand"/> may put a unit (the point is already clamped to the map): a mobile
    /// unit on a cell its layer can traverse, a structure on a free footprint of terrain it could be built on (land, or
    /// water deep enough: <see cref="Naval.NavalRules.CellBuildable"/>; the deposit rule is waived). The command places units on a raw grid
    /// (no search), so a spot that fails is skipped.</summary>
    public static bool DebugSpawnSpot(SimWorld w, UnitBlueprint bp, Vector2 p)
    {
        if (bp.IsStructure)
        {
            var (x0, z0, x1, z1) = OccupancyGrid.Footprint(bp, OccupancyGrid.SnapStructure(bp, p));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (w.Occupancy.IsBlocked(x, z) || !w.Terrain.CellInBounds(x, z) || !Naval.NavalRules.CellBuildable(w.Terrain, bp, x, z)) return false;
            return true;
        }
        var layer = bp.Movement.Layer;
        if (layer is MotionLayer.Air or MotionLayer.Orbital) return true;
        if (layer == MotionLayer.None) layer = MotionLayer.Land;
        return w.Terrain.CanTraverse(layer, (int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));
    }

    static bool Finite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
}
