namespace Rts.Sim.Data;

public sealed partial class UnitBlueprint
{
    /// <summary>Blast when the complete unit dies (Combat/DeathWeapons). null = none. Old data: an
    /// <c>Experimental</c> block's DeathDamage / DeathRadius / DeathDelay become this block at load.</summary>
    public DeathWeaponBlueprint? DeathWeapon;

    /// <summary>Aircraft: blast where the crashing unit hits the ground (Combat/AirCrash). null = none.</summary>
    public DeathWeaponBlueprint? DeathImpact;

    /// <summary>(M3) Hit points of this unit's wreck as a fraction of <see cref="MaxHealth"/> (FAF 3810
    /// <c>Wreckage.HealthMult</c> = 0.9 on every unit); 0 = an indestructible wreck (the pre-M3 rule).</summary>
    public float WreckHealthFraction = 0.9f;
}
