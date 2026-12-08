using System.Numerics;
using System.Text.Json.Serialization;

namespace Rts.Sim.Data;

// (U1) Blueprint schema v2: weapon mounts, salvos, beams, deploy, armour, descriptive fields. Every field defaults to
// the behaviour before U1 (a blueprint that does not name them plays exactly as before).

/// <summary>(U1) Muzzle salvo (FA MuzzleSalvoSize / MuzzleSalvoDelay): one trigger pull fires <see cref="Count"/> shots,
/// the first at once and then one every <see cref="Delay"/> seconds while the target stays in range. The weapon's
/// reload (1 / RateOfFire + RackReload) starts at the first shot.</summary>
public sealed class SalvoBlueprint
{
    public int Count = 1;
    /// <summary>Seconds between two shots of the salvo.</summary>
    public float Delay = 0.1f;
}

/// <summary>(U1) Beam weapon (FA BeamLifetime / BeamCollisionDelay): once fired it stays on for <see cref="Duration"/>
/// seconds and deals the weapon's Damage every <see cref="TickInterval"/> seconds (a pulse beam = one tick; a
/// continuous beam = many). Run as a salvo of round(Duration / TickInterval) pulses (Combat/CombatCatalog).</summary>
public sealed class BeamBlueprint
{
    public float Duration = 1f;
    public float TickInterval = 0.1f;
}

/// <summary>(U1) Deploying unit (Demolisher, Trebuchet, Scathis): it sets up for <see cref="Time"/> seconds when it stops
/// and packs for the same time before it moves (Combat/Deploy). Weapons with <see cref="WeaponBlueprint.RequiresDeploy"/>
/// fire only while deployed.</summary>
public sealed class DeployBlueprint
{
    public float Time = 2f;
}

public sealed partial class WeaponBlueprint
{
    /// <summary>(M5) Overkill avoidance (Combat/Overkill): automatic targets whose health is already covered by the
    /// damage of projectiles in flight (and of shots reserved this tick) are passed over. false = today's behaviour; set on
    /// artillery and ground missile weapons (FAF's database has no such flag).</summary>
    public bool AvoidOverkill;
    /// <summary>(U1) Muzzle salvo; null = one shot per reload (before U1).</summary>
    public SalvoBlueprint? Salvo;
    /// <summary>(U1) Extra seconds after each salvo before the next (FA RackSalvoReloadTime); 0 = none.</summary>
    public float RackReload;
    /// <summary>(U1) Beam timing; null = an instant weapon hits once per shot.</summary>
    public BeamBlueprint? Beam;
    /// <summary>(U1) Barrel offsets in model space of the turret (X right, Y up, Z forward along the turret heading):
    /// shots leave from them in turn. Empty = from the unit centre at the catalog muzzle height (before U1).</summary>
    public Vector3[] Muzzles = [];
    /// <summary>(U1) Rig part the weapon is mounted on (V5 part names, architecture/rendering.md "unit parts", e.g.
    /// "turret", "barrel"); null = the rig's default. Read by the client only.</summary>
    public string? Mount;
    /// <summary>(U1) Fires only while its unit is deployed (<see cref="UnitBlueprint.Deploy"/>); a unit without a Deploy
    /// block counts as always deployed.</summary>
    public bool RequiresDeploy;
    /// <summary>(U1) Damage type, a row of data/armor.json (<see cref="ArmorTable"/>); "Normal" by default.</summary>
    public string DamageType = ArmorTable.NormalName;
    [JsonIgnore] public byte DamageTypeIndex;
}

public sealed partial class UnitBlueprint
{
    /// <summary>(U1) Deploy / pack timing; null = the unit never deploys.</summary>
    public DeployBlueprint? Deploy;
    /// <summary>(U1) Armour class, a column of data/armor.json; "" = derived at load: Structure, Commander,
    /// Experimental (by category) else Normal.</summary>
    public string ArmorType = "";
    [JsonIgnore] public byte ArmorIndex;
    /// <summary>(U1) FAF veterancy: mass killed for each veteran level (read by M5); empty = the kill-count rule
    /// (Combat/Veterancy).</summary>
    public float[] VeteranMass = [];
    /// <summary>(M5) FAF VeteranMassMult: level k needs k × this × BuildCostMass when <see cref="VeteranMass"/> is empty;
    /// 0 = FAF's tech default (T1 2, T2 1.5, T3 1.25, commander / experimental 2; Combat/Veterancy.MassMult).</summary>
    public float VeteranMassMult;
    /// <summary>(U1) FA strategic icon name (e.g. "icon_land1_directfire"); null = the client's icon from Visual.Icon.</summary>
    public string? StrategicIcon;
    /// <summary>(U1) Sound hooks: event name ("Fire", "Move", "Death", ...) → sound id (track I audio). Not read by the sim.</summary>
    public Dictionary<string, string> Sounds = new();
    /// <summary>(U1) Ability lines for the HUD, derived at load by <see cref="UnitAbilities.Derive"/>.</summary>
    [JsonIgnore] public string[] Abilities = [];
}
