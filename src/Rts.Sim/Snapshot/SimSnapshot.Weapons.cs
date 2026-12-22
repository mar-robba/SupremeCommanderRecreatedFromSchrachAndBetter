namespace Rts.Sim.Snapshot;

/// <summary>(V5) One weapon of a unit view: what the client's part rigs animate (turret yaw, barrel pitch, recoil).</summary>
public struct WeaponView
{
    /// <summary>World-space turret yaw (radians), <c>WeaponState.TurretHeading</c>.</summary>
    public float Yaw;
    /// <summary>Barrel elevation (radians, + = up), <c>WeaponState.TurretPitch</c>.</summary>
    public float Pitch;
    /// <summary>The shot counter: the tick of the weapon's latest shot, -1 = none within its reload period. A new
    /// value is a new shot (recoil, muzzle sync). Derived from the cooldown, so the sim keeps no extra state.</summary>
    public int ShotTick;
    /// <summary>(Track C, C4) The weapon holds something to shoot at: an active target or a ground-attack point (in
    /// range or not), what WeaponSystem turns it to. False = the turret goes home. Snapshot only.</summary>
    public bool Engaged;
}

/// <summary>(V5) Per-weapon views of the units (SnapshotWriter.Weapons.cs).</summary>
public sealed partial class SimSnapshot
{
    /// <summary>Fixed block of <see cref="World.UnitStore.MaxWeapons"/> per unit view: weapon <c>wi</c> of
    /// <c>Units[k]</c> is <c>Weapons[k * MaxWeapons + wi]</c>; only the blueprint's weapons are written.</summary>
    public WeaponView[] Weapons = new WeaponView[256 * World.UnitStore.MaxWeapons];

    /// <summary>The view of weapon <paramref name="wi"/> of the unit at view index <paramref name="k"/>.</summary>
    public ref readonly WeaponView WeaponOf(int k, int wi) => ref Weapons[k * World.UnitStore.MaxWeapons + wi];
}
