using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// (M2) Economy priority of a consumer (<see cref="EconState.Priority"/>). In a stall <see cref="EconomySystem"/> serves
/// the classes in order High, Normal, Low: each class gets one efficiency per resource (uniform inside the class)
/// from what the classes before it left. Append-only (saves, replays and the wire format store the value);
/// Normal = 0, so a default / an old save's unit is Normal.
/// </summary>
public enum EcoPriority : byte
{
    Normal = 0,
    High = 1,
    Low = 2,
}

/// <summary>(M2) Category defaults and <see cref="SetEcoPriorityCommand"/>.</summary>
public static class EcoPriorities
{
    /// <summary>Number of classes (the length of per-class arrays, indexed by the enum value).</summary>
    public const int Count = 3;

    /// <summary>The classes in the order the economy serves them.</summary>
    public static ReadOnlySpan<byte> ServeOrder => [(byte)EcoPriority.High, (byte)EcoPriority.Normal, (byte)EcoPriority.Low];

    /// <summary>The priority a new unit starts with: High for pure upkeep consumers (shields, stealth fields,
    /// radar / sonar / omni, intel jammers: energy upkeep, no build power, not an extractor / fabricator), Normal for
    /// everything else (builders, factories, upgrades, silos, fabricators, extractors). FAF has no consumer priority
    /// (the FA engine scales every consumer alike); the rule is ours (docs/architecture/economy.md "Priorities").</summary>
    public static EcoPriority DefaultFor(UnitBlueprint bp)
    {
        if (bp.Economy.MaintenanceEnergy <= 0 || bp.Economy.BuildRate > 0) return EcoPriority.Normal;
        if (bp.HasAny(UnitCategory.MassExtractor | UnitCategory.MassFabricator)) return EcoPriority.Normal;
        var intel = bp.Intel;
        bool upkeepUser = bp.Shield != null || bp.HasAny(UnitCategory.Intel | UnitCategory.Radar | UnitCategory.Sonar)
            || intel.RadarRadius > 0 || intel.SonarRadius > 0 || intel.OmniRadius > 0 || intel.StealthFieldRadius > 0
            || intel.RadarStealth || intel.SonarStealth || intel.Cloak || intel.JamBlips > 0;
        return upkeepUser ? EcoPriority.High : EcoPriority.Normal;
    }

    /// <summary>Units that consume and so take a priority (the same set as the pause button).</summary>
    public static bool CanSet(UnitBlueprint bp) => PauseSystem.CanPause(bp);

    /// <summary><see cref="SetEcoPriorityCommand"/>: sets the priority of the army's own consumers. Sequential.</summary>
    public static void Apply(SimWorld w, SetEcoPriorityCommand c)
    {
        if ((uint)c.Priority >= Count) return;
        var u = w.Units;
        foreach (var h in c.Units)
        {
            if (!CommandSystem.Owns(w, c.Army, h) || !CanSet(w.BpOf(h.Index))) continue;
            u.Econ[h.Index].Priority = c.Priority;
        }
    }
}
