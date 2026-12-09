using System.Text.Json.Serialization;
using Rts.Sim.Orders;

namespace Rts.Sim.Data;

public sealed partial class UnitBlueprint
{
    /// <summary>(M6) Separate toggles the unit has (FAF <c>General.ToggleCaps</c>), e.g. <c>"Toggles": ["Shield"]</c>.
    /// Empty (the default) = none: the unit only has Pause, today's behaviour. See Economy/Toggles.</summary>
    public ToggleKind[] Toggles = [];

    /// <summary>(M6) <see cref="Toggles"/> as bits.</summary>
    [JsonIgnore]
    public ToggleMask ToggleMask
    {
        get
        {
            var m = ToggleMask.None;
            foreach (var k in Toggles) m |= (ToggleMask)(1 << (int)k);
            return m;
        }
    }

    /// <summary>(M6) The abilities a toggle could switch that this unit has, whether it declares the toggle or not
    /// (shield, active sensors, jammer, stealth, cloak, production with upkeep). A unit whose abilities are all
    /// switched off pays no upkeep (<see cref="ToggleMask.Dormant"/>).</summary>
    [JsonIgnore]
    public ToggleMask ToggleAbilities
    {
        get
        {
            var m = ToggleMask.None;
            if (Shield != null) m |= ToggleMask.Shield;
            if (Intel.RadarRadius > 0 || Intel.SonarRadius > 0 || Intel.OmniRadius > 0) m |= ToggleMask.Intel;
            if (Intel.JamBlips > 0) m |= ToggleMask.Jamming;
            if (Intel.RadarStealth || Intel.SonarStealth || Intel.StealthFieldRadius > 0) m |= ToggleMask.Stealth;
            if (Intel.Cloak) m |= ToggleMask.Cloak;
            if (Economy.ProductionMass > 0 || Economy.ProductionEnergy > 0 || IsStation) m |= ToggleMask.Production;
            return m;
        }
    }
}
