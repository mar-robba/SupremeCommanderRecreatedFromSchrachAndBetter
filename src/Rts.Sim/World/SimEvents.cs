using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.World;

public struct DamageEvent
{
    public UnitHandle Target;
    public UnitHandle Source;
    public int SourceArmy;
    public float Amount;
    /// <summary>(U1) Damage type (index into BlueprintDb.Armor, 0 = Normal): DamageSystem multiplies by the target's armour.</summary>
    public byte DamageType;
}

/// <summary>Area damage applied by DamageSystem to all units in Radius (linear falloff optional).</summary>
public struct AreaDamageEvent
{
    public Vector2 Center;
    public float Radius;
    public float Amount;
    public UnitHandle Source;
    public int SourceArmy;
    /// <summary>Only units currently on these layers are damaged (None = all layers). E.g. flak bursts only
    /// hurt aircraft, bombs exploding on the ground don't hurt planes flying overhead.</summary>
    public LayerMask Layers;
    /// <summary>ACU Overcharge shot (Combat/OverchargeSystem.Scale): damage vs commanders capped at OcCommanderCap
    /// (its structure multiplier is the "Overcharge" damage type of data/armor.json, see DamageType).</summary>
    public bool Overcharge;
    public float OcCommanderCap;
    /// <summary>(U1) Damage type (index into BlueprintDb.Armor, 0 = Normal): DamageSystem multiplies by the target's armour.</summary>
    public byte DamageType;
    /// <summary>(M3) A death weapon (Combat/DeathWeapons.Fire): it spares the wreck at its own centre (FA creates the
    /// wreck after the death weapon fired), see PropSystem.OnDamage.</summary>
    public bool DeathBlast;
    /// <summary>(M4) Damage lost at the edge (WeaponBlueprint.DamageFalloff): f = 1 - Falloff × d / r. Every site
    /// that is not a weapon keeps the old 0.5 (the constructor default).</summary>
    public float Falloff = 0.5f;
    /// <summary>(M4) WeaponBlueprint.DamageFriendly = false: own and allied units of SourceArmy are not hurt.</summary>
    public bool SparesFriends;

    public AreaDamageEvent() { }
}

public enum EffectKind : byte
{
    MuzzleFlash,
    Impact,
    Explosion,
    UnitDeath,
    BuildStarted,
    BuildComplete,
    Reclaim,
    // ---- Strategic (Rts.Sim/Strategic) ----
    /// <summary>A projectile hit a shield dome at Pos (Army = shield owner, Size = damage scale, BlueprintIndex/WeaponIndex = shooter's weapon).</summary>
    ShieldHit,
    /// <summary>A shield collapsed (knocked down or energy stall). Pos = dome center, Size = radius, BlueprintIndex = generator.</summary>
    ShieldDown,
    /// <summary>A shield came back up. Pos = dome center, Size = radius, BlueprintIndex = generator.</summary>
    ShieldUp,
    /// <summary>A silo launched a missile (Pos = launch point, BlueprintIndex/WeaponIndex = silo weapon).</summary>
    MissileLaunch,
    /// <summary>A missile was shot down by an interceptor at Pos (BlueprintIndex/WeaponIndex = the destroyed missile's weapon).</summary>
    MissileIntercepted,
    /// <summary>Strategic (nuclear) detonation at Pos (ground), Size = outer blast radius. Raised by the strategic
    /// missile (MissileSystem.Detonate, also for sandbox nukes) and by the sandbox instant blast; always visible
    /// through fog. One client visual (NukeFx) and one sound.</summary>
    Nuke,
    /// <summary>A unit was captured (Economy/CaptureSystem): Pos = unit, Army = NEW owner, BlueprintIndex = unit.</summary>
    Captured,
    // ---- Commander (Rts.Sim/Combat/OverchargeSystem) ----
    /// <summary>An ACU fired an Overcharge shot: Pos = muzzle, Size = the shot's DamageRadius, Army = shooter,
    /// BlueprintIndex/WeaponIndex = its weapon. Raised in addition to that shot's MuzzleFlash.</summary>
    Overcharge,
    /// <summary>An Overcharge shot hit: Pos = impact, Size = DamageRadius, BlueprintIndex/WeaponIndex = shooter's weapon.
    /// Raised in addition to the shot's Explosion.</summary>
    OverchargeHit,
    // ---- Commander (Rts.Sim/Commander/TeleportSystem) ----
    /// <summary>A personal teleporter started charging: Pos = unit, Size = unit radius, Army = owner, BlueprintIndex =
    /// unit blueprint. Raised once per jump; the ongoing charge is <c>UnitView.TeleportFrac</c> (or the front order).</summary>
    TeleportCharge,
    /// <summary>A teleporting unit left: Pos = origin, Size = unit radius, Army = owner, BlueprintIndex = unit blueprint.</summary>
    TeleportOut,
    /// <summary>A teleporting unit arrived: Pos = arrival point, Size = unit radius, Army = owner, BlueprintIndex = unit
    /// blueprint. Raised in the same tick as its TeleportOut.</summary>
    TeleportIn,
    // ---- Combat (Rts.Sim/Combat/WeaponSystem.Emit) ----
    /// <summary>(V6) A beam shot: Pos = muzzle, <see cref="EffectEvent.Pos2"/> = where it ends (the hit point, a shield
    /// dome or a wall it struck), Size = seconds it stays on (a pulse of a U1 Beam weapon: its TickInterval, so the
    /// pulses join into one beam; an instant shot: 0 = the client's default), Army = shooter, BlueprintIndex /
    /// WeaponIndex = its weapon. Raised for every instant shot (WeaponKind.Beam) and every Beam pulse, besides the
    /// MuzzleFlash (first pulse only) and the Impact / Explosion / ShieldHit of the hit.</summary>
    Beam,
}

/// <summary>Cosmetic events forwarded to the client (visual/audio effects). Never read by gameplay code.</summary>
public struct EffectEvent
{
    public EffectKind Kind;
    public Vector3 Pos;
    public float Size;
    public int Army;
    public int BlueprintIndex;
    /// <summary>Combat effects (MuzzleFlash / Impact / Explosion): index of the weapon in BlueprintIndex's
    /// Weapons array that caused it (client picks sounds/visuals per weapon). 0 for other kinds.</summary>
    public int WeaponIndex;
    /// <summary>(V6) Second point of a two-point effect: the end of a <see cref="EffectKind.Beam"/>. Zero for other kinds.</summary>
    public Vector3 Pos2;
    /// <summary>The unit whose weapon shot raised it (MuzzleFlash, Overcharge and Beam of a weapon shot): the client
    /// moves them to the barrel tip of the drawn model. default = none (generation 0 never names a living unit).</summary>
    public UnitHandle Source;
}

/// <summary>Event lists filled during a tick. Parallel systems write into ChunkedBuffers and drain here.</summary>
public sealed class SimEvents
{
    public readonly List<DamageEvent> Damage = new();
    public readonly List<AreaDamageEvent> AreaDamage = new();
    /// <summary>Effects since the last snapshot (cleared by the snapshot writer). Cosmetic: not saved.</summary>
    [Persistence.NoSave] public readonly List<EffectEvent> Effects = new();
}
