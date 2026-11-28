namespace Rts.Sim.Data;

public sealed partial class UnitBlueprint
{
    /// <summary>Blast when the complete unit dies (Combat/DeathWeapons). null = none. Old data: an
    /// <c>Experimental</c> block's DeathDamage / DeathRadius / DeathDelay become this block at load.</summary>
    public DeathWeaponBlueprint? DeathWeapon;

    /// <summary>Aircraft: blast where the crashing unit hits the ground (Combat/AirCrash). null = none.</summary>
    public DeathWeaponBlueprint? DeathImpact;
}
