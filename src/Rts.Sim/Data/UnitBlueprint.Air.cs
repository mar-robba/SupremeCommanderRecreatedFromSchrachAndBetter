using System.Text.Json.Serialization;

namespace Rts.Sim.Data;

/// <summary>
/// (E8) How an aircraft flies (docs/architecture/pathing.md "Aircraft flight"): Fighter = intercept passes,
/// Bomber = attack runs, Gunship = slow hover circling its target at a standoff radius, Transport = VTOL.
/// <see cref="Auto"/> (the JSON default) = derived from categories and weapons (<see cref="UnitBlueprint.FlightRole"/>);
/// <see cref="None"/> = not an aircraft.
/// </summary>
public enum AirRole : byte
{
    Auto = 0,
    None,
    Fighter,
    Bomber,
    Gunship,
    Transport,
}

public sealed partial class UnitBlueprint
{
    /// <summary>(E8) How this aircraft flies; <see cref="AirRole.Auto"/> (default) = derived, see
    /// <see cref="FlightRole"/>. Set it in data only where the derivation is wrong.</summary>
    public AirRole AirRole;

    /// <summary>(E8) The flight role: <see cref="AirRole"/> when set, else derived: not an Air-layer unit = None; a
    /// VTOL carrier or the Transport category = Transport; Gunship category = Gunship; Bomber category or a bomb weapon
    /// (Ballistic, MuzzleVelocity 0) = Bomber (the fighter-bomber too: it flies runs on ground targets and passes on
    /// air targets); anything else (fighters, scouts) = Fighter. A few flag tests: cheap enough to call per tick.</summary>
    [JsonIgnore]
    public AirRole FlightRole
    {
        get
        {
            if (AirRole != AirRole.Auto) return AirRole;
            if (Movement.Layer != MotionLayer.Air || !IsMobile) return AirRole.None;
            if (IsVtol || Has(UnitCategory.Transport)) return AirRole.Transport;
            if (Has(UnitCategory.Gunship)) return AirRole.Gunship;
            if (Has(UnitCategory.Bomber)) return AirRole.Bomber;
            foreach (var w in Weapons)
                if (w.Ballistic && w.MuzzleVelocity <= 0) return AirRole.Bomber;
            return AirRole.Fighter;
        }
    }
}
