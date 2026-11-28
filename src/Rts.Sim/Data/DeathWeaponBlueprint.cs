using System.Text.Json.Serialization;

namespace Rts.Sim.Data;

/// <summary>
/// SupCom / FA death weapon (FA blueprint weapons labelled <c>DeathWeapon</c> and, for aircraft, <c>DeathImpact</c>):
/// an area blast of <see cref="Damage"/> within <see cref="Radius"/> that hurts every army (FA DamageFriendly) on the
/// <see cref="Layers"/> (empty = every layer but Orbital). <see cref="UnitBlueprint.DeathWeapon"/> fires
/// <see cref="Delay"/> s after a complete unit dies (at least one tick: a blast never lands on the death tick, so chains
/// resolve one link per tick, <see cref="Combat.DeathWeapons"/>); <see cref="UnitBlueprint.DeathImpact"/> fires where
/// a crashing aircraft hits the ground (<see cref="Combat.AirCrash"/>, Delay unused).
/// </summary>
public sealed class DeathWeaponBlueprint
{
    public float Damage;
    public float Radius;
    /// <summary>Seconds after the death (FA fires at once: 0 = the next tick).</summary>
    public float Delay;
    /// <summary>Layer names (as weapon TargetLayers); empty = all.</summary>
    public string[] Layers = [];
    /// <summary>Parsed <see cref="Layers"/> (LayerMask.None = all), set by BlueprintDb.FinalizeDb.</summary>
    [JsonIgnore] public LayerMask Mask;
}
