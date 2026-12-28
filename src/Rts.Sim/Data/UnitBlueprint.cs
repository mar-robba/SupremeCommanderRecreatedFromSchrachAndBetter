using System.Numerics;
using System.Text.Json.Serialization;

namespace Rts.Sim.Data;

/// <summary>How a unit moves. Structures use None.</summary>
public enum MotionLayer { None, Land, Hover, Amphibious, Water, Sub, Air, Orbital }

/// <summary>Layers a unit can currently occupy / a weapon can target.</summary>
[Flags]
/// <remarks><see cref="Orbital"/> (satellites) is NOT part of <see cref="All"/>: no weapon can target it.</remarks>
public enum LayerMask : byte { None = 0, Land = 1, Water = 2, Sub = 4, Air = 8, All = 15, Orbital = 16 }

/// <summary>
/// Gameplay categories, used for targeting priorities, build lists, AI and UI.
/// In JSON, list them as strings: "Categories": ["Mobile", "Land", "Tech1", "DirectFire"].
/// </summary>
[Flags]
public enum UnitCategory : ulong
{
    None = 0,
    Structure = 1UL << 0,
    Mobile = 1UL << 1,
    Land = 1UL << 2,
    Air = 1UL << 3,
    Naval = 1UL << 4,
    Commander = 1UL << 5,
    Engineer = 1UL << 6,
    Factory = 1UL << 7,
    MassExtractor = 1UL << 8,
    MassFabricator = 1UL << 9,
    PowerGenerator = 1UL << 10,
    MassStorage = 1UL << 11,
    EnergyStorage = 1UL << 12,
    Defense = 1UL << 13,
    DirectFire = 1UL << 14,
    IndirectFire = 1UL << 15,
    AntiAir = 1UL << 16,
    AntiNaval = 1UL << 17,
    Scout = 1UL << 18,
    Radar = 1UL << 19,
    Sonar = 1UL << 20,
    Shield = 1UL << 21,
    Wall = 1UL << 22,
    Bomber = 1UL << 23,
    Fighter = 1UL << 24,
    Gunship = 1UL << 25,
    Transport = 1UL << 26,
    Tech1 = 1UL << 27,
    Tech2 = 1UL << 28,
    Tech3 = 1UL << 29,
    Experimental = 1UL << 30,
    Economy = 1UL << 31,
    Intel = 1UL << 32,
    Artillery = 1UL << 33,
    Strategic = 1UL << 34,
    HydroCarbon = 1UL << 35,
}

/// <summary>
/// Static definition of a unit type, loaded from data/blueprints/units/*.json (like SupCom .bp files).
/// Blueprints are immutable after loading and may be read from any thread.
/// Units: distances in world units (1 unit ~ 1 SupCom "ogrid"), time in seconds, rates per second.
/// </summary>
public sealed partial class UnitBlueprint
{
    /// <summary>Unique string id, e.g. "uef_t1_tank". Also the file name.</summary>
    public string Id = "";
    /// <summary>Runtime numeric index assigned by BlueprintDb (position in BlueprintDb.All).</summary>
    [JsonIgnore] public int Index;

    /// <summary>Supreme Commander / FA / FAF blueprint id of the unit this one stands for (e.g. "uel0201"), a row of docs/balance/reference-faf3810.csv; null = our own design. Not read by the sim (BalanceSheetTests, tools/balance/fidelity.py).</summary>
    public string? SupComId;
    public string Name = "";
    public string Description = "";
    /// <summary>Faction id (data/factions); "" in JSON = derived from the id prefix (<see cref="BlueprintDb.FactionOfId"/>).</summary>
    public string Faction = "";
    public int Tech = 1;
    public string[] Categories = [];
    [JsonIgnore] public UnitCategory CategoryFlags;

    public float MaxHealth = 100;
    public float RegenRate;

    /// <summary>Collision/selection radius of mobile units (and structures, for targeting).</summary>
    public float Radius = 0.5f;
    /// <summary>Structure footprint in grid cells (blocks pathing). Ignored for mobile units.</summary>
    public int FootprintX = 1;
    public int FootprintZ = 1;
    /// <summary>Water structures (Structure + Naval): minimum water depth over every footprint cell (0 = any water
    /// surface). Naval factories use Terrain.MinShipDepth so ships can leave them. See Naval/NavalRules.</summary>
    public float MinWaterDepth;

    public EconomyBlueprint Economy = new();
    public MovementBlueprint Movement = new();
    public IntelBlueprint Intel = new();
    public WeaponBlueprint[] Weapons = [];
    public VisualBlueprint Visual = new();

    /// <summary>Blueprint ids this unit can build (engineers: structures, factories: units).</summary>
    public string[] Builds = [];
    [JsonIgnore] public int[] BuildIndices = [];
    /// <summary>
    /// Builder ids that can also build this unit: at load it is appended to each builder's BuildIndices (after the
    /// builder's own Builds, in blueprint load order). Lets a new unit add itself to existing build lists without
    /// editing the builder's file. Unknown builder ids are ignored, so a unit may name builders added by other modules.
    /// </summary>
    public string[] BuiltBy = [];

    /// <summary>Id of the blueprint this structure upgrades into in place (SupCom T1→T2→T3 factories/mexes). "" = none.</summary>
    public string UpgradesTo = "";
    /// <summary>Resolved UpgradesTo (-1 = none) and its inverse (the blueprint that upgrades into this one, -1 = none).</summary>
    [JsonIgnore] public int UpgradesToIndex = -1;
    [JsonIgnore] public int UpgradesFromIndex = -1;

    /// <summary>Fraction of mass cost left as reclaimable wreck on death (SupCom ~0.81 for most units).</summary>
    public float WreckMassFraction = 0.81f;

    [JsonIgnore] public bool IsStructure => (CategoryFlags & UnitCategory.Structure) != 0;
    [JsonIgnore] public bool IsMobile => !IsStructure;
    public bool Has(UnitCategory c) => (CategoryFlags & c) == c;
    public bool HasAny(UnitCategory c) => (CategoryFlags & c) != 0;
}

public sealed class EconomyBlueprint
{
    public float BuildCostMass;
    public float BuildCostEnergy;
    /// <summary>Work units needed. Seconds to build = BuildTime / builder BuildRate.</summary>
    public float BuildTime = 1;
    /// <summary>Build power of this unit as a builder (engineer/factory/commander).</summary>
    public float BuildRate;
    public float ProductionMass;
    public float ProductionEnergy;
    /// <summary>Continuous upkeep while the unit is active (e.g. mass extractor energy, shields).</summary>
    public float MaintenanceEnergy;
    public float StorageMass;
    public float StorageEnergy;
    /// <summary>True for mass extractors: must be placed on a mass deposit.</summary>
    public bool RequiresMassDeposit;
    public bool RequiresHydroDeposit;
}

public sealed class MovementBlueprint
{
    public MotionLayer Layer = MotionLayer.None;
    public float MaxSpeed;
    public float Acceleration = 3;
    /// <summary>Degrees per second.</summary>
    public float TurnRate = 90;
    /// <summary>Flight altitude for air units.</summary>
    public float Altitude;
    /// <summary>Max terrain slope (rise/run) this unit can climb.</summary>
    public float MaxSlope = 0.75f;
    /// <summary>Divers (Layer Sub) only: spawn surfaced instead of submerged (Atlantis). See Naval/Submarines.</summary>
    public bool StartSurfaced;
    /// <summary>Speed multiplier on dry ground (1 = none). Ships that walk on land (Salem): see Naval/WalkingShips.</summary>
    public float LandSpeedFactor = 1f;
}

public sealed class IntelBlueprint
{
    public float VisionRadius = 10;
    public float RadarRadius;
    public float SonarRadius;
    public float OmniRadius;
    /// <summary>Hidden from enemy radar while active (omni and vision still see it). See Intel/Stealth.</summary>
    public bool RadarStealth;
    /// <summary>Hidden from enemy sonar while active (omni still sees it).</summary>
    public bool SonarStealth;
    /// <summary>Cloak: hidden from enemy vision while active, unless enemy omni covers it. Implies radar + sonar stealth
    /// (a cloaked unit leaves no blip either; only omni reveals it).</summary>
    public bool Cloak;
    /// <summary>&gt; 0: projects a stealth field: allied units within this radius (itself included) get radar + sonar
    /// stealth while it is active.</summary>
    public float StealthFieldRadius;
    /// <summary>(M7) Radar jammer: &gt; 0 = number of false radar blips shown to enemies whose radar covers the unit
    /// (FAF <c>JammerBlips</c>); 0 = no jammer. See Intel/JammerSystem.</summary>
    public int JamBlips;
    /// <summary>(M7) Farthest distance of the false blips from the jammer (FAF <c>JamRadius.Max</c>).</summary>
    public float JamRadius;
    /// <summary>(M7) Nearest distance of the false blips from the jammer (FAF <c>JamRadius.Min</c>; ≤ JamRadius).</summary>
    public float JamRadiusMin;
    // Stealth/cloak/fields/jammers are active while the unit is complete, not Paused (H toggles them) and the army's energy is
    // not stalled; their upkeep is Economy.MaintenanceEnergy (or the enhancement's MaintenanceEnergyAdd).
}

public sealed partial class WeaponBlueprint
{
    public string Name = "Weapon";
    public float Range = 10;
    public float MinRange;
    public float Damage = 10;
    /// <summary>Area damage radius; 0 = single target.</summary>
    public float DamageRadius;
    /// <summary>Shots per second.</summary>
    public float RateOfFire = 1;
    public int ProjectilesPerShot = 1;
    /// <summary>Projectile speed (units/s). 0 = instant hit (beam).</summary>
    public float MuzzleVelocity = 25;
    /// <summary>Ballistic arc (artillery) instead of straight line.</summary>
    public bool Ballistic;
    /// <summary>Low-arc ballistic weapons (the Mavor): lob the shell on the high arc when terrain blocks the low one
    /// (<see cref="Combat.LineOfFire.IsArcClear"/>, decided each tick in WeaponSystem).</summary>
    public bool HighArcWhenBlocked;
    /// <summary>Random spread radius at target, in world units.</summary>
    public float Spread;
    public string[] TargetLayers = ["Land", "Water"];
    [JsonIgnore] public LayerMask TargetMask;
    /// <summary>Degrees per second the turret can rotate.</summary>
    public float TurretTurnRate = 180;
    /// <summary>Max angle (degrees) between turret and target to fire.</summary>
    public float FiringTolerance = 5;
    /// <summary>Visual hint for the client: "shell", "laser", "missile", "flak", "bomb".</summary>
    public string ProjectileVisual = "shell";
    /// <summary>Energy needed per shot (e.g. some T2+ weapons). 0 = free.</summary>
    public float EnergyPerShot;
    /// <summary>EMP: seconds the units hit are stunned (no move, fire or build). 0 = no stun. See Combat/EmpStun.</summary>
    public float StunDuration;
    /// <summary>EMP stun radius around the impact (0 = the hit unit, or DamageRadius for area weapons).</summary>
    public float StunRadius;
    /// <summary>Highest tech the stun affects (experimentals are Tech 4, so 3 = they are immune). Commanders are immune.</summary>
    public int StunMaxTech = 3;
    /// <summary>Can fire while its unit is submerged (an amphibious walker on the seabed). Torpedoes always can;
    /// other weapons only with this flag.</summary>
    public bool FiresSubmerged;
    /// <summary>ACU Overcharge mode of this weapon (Combat/OverchargeSystem). null = none.</summary>
    public OverchargeBlueprint? Overcharge;
    /// <summary>(M4) FA <c>TargetPriorities</c>: ordered entries, each = space-separated <see cref="UnitCategory"/>
    /// names a target must all have (<c>-Name</c> = must not have, <c>All</c> = any unit), e.g.
    /// <c>["Tech3 Bomber", "Bomber", "Air", "All"]</c>. The first entry a target matches is its priority, read before
    /// the tier rule (Combat/TargetPriorities). Empty = every target has the same priority (the tier rule alone).</summary>
    public string[] TargetPriorities = [];
    /// <summary>(M4) Turret arc in degrees relative to the hull heading (FA TurretYaw ± TurretYawRange):
    /// -180..180 = all round. Targets outside the arc are not acquired unless <see cref="HullAimed"/>.</summary>
    public float YawMin = -180;
    public float YawMax = 180;
    /// <summary>(Track C, G6) How high and low the barrel reaches (degrees over the horizontal) and how fast (degrees a second, 0 = at
    /// once). With any of the three set the shot waits for the elevation as for the yaw, and a target outside the arc is not fired at;
    /// without them the elevation is the aim's, at once. Not for bombs.</summary>
    public float PitchMin = -90;
    public float PitchMax = 90;
    public float TurretPitchRate;
    /// <summary>(Track C, G6) The number of the weapon of this unit whose mount carries this one, -1 = none: it has no yaw of its own,
    /// points where that mount points and fires when that is at its own target (Combat/WeaponArcs "rides"). Its arc and
    /// <see cref="HullAimed"/> are the mount's. A mount cannot itself ride.</summary>
    public int RidesWeapon = -1;
    /// <summary>(Track C, G6) Seconds the weapon must be on its aim without a break before it starts to fire, 0 = none: the time its
    /// drawn mount may need to get there from anywhere its idle motion left it (WeaponSystem, kept in the salvo timer).</summary>
    public float AimDelay;
    /// <summary>(M4) No turret (FA Turreted = false / SlavedToBody): the unit turns its hull toward the target
    /// while it has no move goal (MovementSystem facing request, Combat/HullAim).</summary>
    public bool HullAimed;
    /// <summary>(M4) Area damage lost at the blast edge (fraction): 0 = FA full damage inside the radius,
    /// 0.5 = half damage at the edge (the old rule).</summary>
    public float DamageFalloff = 0.5f;
    /// <summary>(M4) FA DamageFriendly: false = the splash spares the shooter's own and allied armies.</summary>
    public bool DamageFriendly = true;
    /// <summary>(M4) FA DoTPulses / DoTTime: the hit repeats <c>Pulses</c> times (each the full Damage, the first on
    /// impact) every <c>Interval</c> seconds (Combat/DamageOverTime). null = one hit.</summary>
    public DotBlueprint? DoT;
    /// <summary>(M4) Missile turn rate in degrees per second (homing weapons). 0 = the old 5 rad/s.</summary>
    public float TurnRate;
    /// <summary>(M4) Missile fuel in seconds: after it the missile stops steering and falls ballistic. 0 = no fuel limit
    /// (the old lifetime).</summary>
    public float FuelTime;
}

/// <summary>(M4) Damage over time of a weapon (FA DoTPulses, DoTTime / DoTPulses).</summary>
public sealed class DotBlueprint
{
    public int Pulses = 1;
    /// <summary>Seconds between pulses.</summary>
    public float Interval = 0.5f;
}

public sealed class VisualBlueprint
{
    /// <summary>Procedural mesh family: "commander","engineer","tank","bot","artillery","aa","scout","factory",
    /// "mex","pgen","storage","defense","radar","wall","fighter","bomber","gunship","transport","frigate",
    /// "destroyer","cruiser","sub","experimental". Unknown shapes fall back to a box.</summary>
    public string Shape = "box";
    /// <summary>Size in world units: [width (x), height (y), length (z)].</summary>
    public Vector3 Size = new(1, 1, 1);
    /// <summary>Strategic icon for zoomed-out view: "land_direct","land_artillery","land_aa","land_engineer",
    /// "commander","air_fighter","air_bomber","air_gunship","air_transport","naval","factory","eco_mass",
    /// "eco_energy","defense","intel","shield","experimental".</summary>
    public string Icon = "land_direct";
}
