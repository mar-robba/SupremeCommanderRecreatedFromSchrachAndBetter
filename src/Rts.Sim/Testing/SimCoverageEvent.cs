namespace Rts.Sim.Testing;

/// <summary>
/// One mechanic event counted by <see cref="SimCoverage"/> (the mechanic coverage report and gate, architecture/testing.md).
/// Append-only: the report, the gate lists in <c>tools/coverage/</c> and saved JSON reports name events by these names.
/// A new mechanic appends its events here, hooks them with one line where the mechanic does its work, and lists them in
/// one of the three gate lists (the test <c>CoverageListsTests</c> fails otherwise).
/// </summary>
public enum CoverageEvent : ushort
{
    // ---- construction (Economy) ----
    /// <summary>A unit finished construction (engineer or factory; ConstructionSystem.CompleteUnit).</summary>
    UnitCompleted,
    /// <summary>A factory released a finished unit (FactorySystem.Release).</summary>
    FactoryReleased,
    /// <summary>A structure upgrade finished (UpgradeSystem.Complete, not an enhancement).</summary>
    UpgradeCompleted,
    /// <summary>A commander / SCU enhancement finished (UpgradeSystem.Complete on an enhanceable unit).</summary>
    EnhancementCompleted,
    /// <summary>A unit changed army by capture (CaptureSystem.Complete).</summary>
    UnitCaptured,
    /// <summary>A reclaim finished on a unit.</summary>
    ReclaimedUnit,
    /// <summary>A reclaim finished on a wreck.</summary>
    ReclaimedWreck,
    /// <summary>A reclaim finished on a tree / rock prop.</summary>
    ReclaimedProp,
    /// <summary>A builder spent a tick guard-assisting an ally (ConstructionSystem guard-assist; per tick).</summary>
    AssistedBuild,

    // ---- combat ----
    /// <summary>A weapon of each <see cref="Combat.WeaponKind"/> fired (WeaponSystem.Emit).</summary>
    FiredDirect,
    FiredHoming,
    FiredBallistic,
    FiredBomb,
    FiredBeam,
    FiredTorpedo,
    /// <summary>A projectile ended on each impact kind (ProjectileSystem.Apply).</summary>
    HitUnit,
    HitGround,
    HitShield,
    HitWall,
    /// <summary>A unit reached a new veterancy level (Veterancy.AddKill).</summary>
    VeterancyLevelUp,
    /// <summary>An Overcharge shot was fired.</summary>
    OverchargeShot,
    /// <summary>An EMP weapon stunned at least one unit.</summary>
    EmpStun,
    /// <summary>A death blast went off (experimental / commander).</summary>
    DeathBlast,
    /// <summary>An experimental crushed a unit under it (ExperimentalSystem; per victim per tick).</summary>
    Crush,
    /// <summary>A unit died (any cause; SimWorld.KillUnit).</summary>
    UnitDied,

    // ---- strategic ----
    /// <summary>A silo finished a missile into its stockpile (SiloSystem.Update; not the sandbox's instant stockpile).</summary>
    SiloMissileBuilt,
    /// <summary>A silo launched a missile (SiloSystem.Update, Launch order).</summary>
    MissileLaunched,
    /// <summary>Missile defense shot a missile down (MissileSystem.ApplyIntercept).</summary>
    MissileIntercepted,
    /// <summary>A strategic missile detonated (ProjectileSystem.Apply, impact kind Detonation).</summary>
    MissileDetonated,
    /// <summary>A shield absorbed damage (ShieldSystem.Damage: a projectile, a beam, a test).</summary>
    ShieldAbsorbed,
    /// <summary>A shield collapsed (ShieldSystem.Collapse: health 0, no power, a nuke).</summary>
    ShieldCollapsed,

    // ---- transport ----
    /// <summary>A unit boarded a transport / land or naval carrier (TransportSystem.Board; Load, Ferry, pick-up).</summary>
    TransportLoaded,
    /// <summary>A transport set a land unit down (TransportSystem.ReleaseLand).</summary>
    TransportUnloaded,
    /// <summary>A ferry transport left its beacon with cargo (TransportSystem ferry route, state 0 -> 1).</summary>
    FerryTrip,
    /// <summary>An aircraft entered an air carrier / air staging (TransportSystem.Board on an air-layer hold).</summary>
    AircraftDocked,
    /// <summary>An air carrier / air staging released an aircraft (TransportSystem.Undock: serviced, or launch all).</summary>
    CarrierLaunched,

    // ---- naval ----
    /// <summary>A submarine dived (Submarines.Apply of SetSubmergedCommand, surfaced -> submerged).</summary>
    Submerged,
    /// <summary>A submarine surfaced (Submarines.Apply, submerged -> surfaced).</summary>
    Surfaced,
    /// <summary>A torpedo hit a unit (ProjectileSystem.Apply, weapon kind Torpedo).</summary>
    TorpedoHit,
    /// <summary>A walking ship moved a tick on dry ground (MovementSystem, its speed cut by LandSpeedFactor; per
    /// walker per tick, only ships that walk ashore, so a handful).</summary>
    WalkingShipOnLand,

    // ---- intel ----
    /// <summary>A stealth pass (StealthSystem.Run, each intel update) in which a radar / sonar stealth or a stealth
    /// field was active. (No jammer mechanic exists yet: M7 adds its events with it.)</summary>
    StealthActive,
    /// <summary>A stealth pass in which at least one cloak was active.</summary>
    CloakActive,

    // ---- commander ----
    /// <summary>A teleporter jumped (TeleportSystem.Jump).</summary>
    TeleportJump,

    // ---- game options ----
    VictoryAssassination,
    VictorySupremacy,
    VictoryAnnihilation,
    /// <summary>A unit given to an ally (DiplomacySystem.Apply of GiveUnitsCommand; per unit moved).</summary>
    UnitsGiven,
    /// <summary>Mass or energy given to an ally (DiplomacySystem.Apply of GiveResourcesCommand, amount > 0).</summary>
    ResourcesGiven,
    /// <summary>An army was defeated.</summary>
    ArmyDefeated,

    // ---- pings ----
    PingPlaced,

    // ---- engineering stations / Novax (12b-2) ----
    /// <summary>A station's drones took up a job found by their own scan (StationSystem.Step: assist, repair, reclaim).</summary>
    StationDroneWork,
    /// <summary>An orbital-layer unit (the Novax satellite) fired (WeaponSystem.Emit).</summary>
    NovaxShot,

    // ---- economy rules (M1) ----
    /// <summary>An engineer requested stockpile work on a missile silo it assists (SiloSystem.RequestAssistWork).</summary>
    SiloAssisted,
    /// <summary>An adjacent mass extractor / fabricator cut a structure's mass use (AdjacencySystem.Recompute).</summary>
    AdjacencyMassUse,
    /// <summary>An adjacent mass storage raised a mass fabricator's production (AdjacencySystem.Recompute).</summary>
    AdjacencyFabricatorBonus,
    /// <summary>Reclaiming a unit returned energy too (ConstructionSystem.ExecReclaim, a unit with an energy cost).</summary>
    ReclaimedUnitEnergy,

    // ---- wrecks, volatile deaths and crashes (M3) ----
    /// <summary>A unit with a death weapon died on a tick when death blasts went off (Combat/DeathWeapons.OnUnitDeath).</summary>
    DeathWeaponChain,
    /// <summary>A crashing aircraft hit the ground (Combat/AirCrash.Impact).</summary>
    AirCrashImpact,
    /// <summary>A wreck was shot or blasted apart (World/PropSystem.HurtWreck).</summary>
    WreckDestroyed,
    /// <summary>A structure was started on its own wreck and got the wreck's mass as build progress (ConstructionSystem.ExecBuild).</summary>
    RebuildCredit,
    /// <summary>A direct shot was stopped by a wreck (ProjectileSystem.Apply).</summary>
    ImpactWreck,

    // ---- weapon rules from blueprints (M4) ----
    /// <summary>A weapon's TargetPriorities picked a target over a nearer one of a lower priority (TargetingSystem, on acquisition).</summary>
    TargetPriorityChosen,
    /// <summary>A HullAimed weapon turned its unit's hull toward its target (Combat/HullAim.Steer, MovementSystem).</summary>
    HullTurnToTarget,
    /// <summary>A damage-over-time pulse after the first hit went off (Combat/DamageOverTime.Run).</summary>
    DotPulse,
    /// <summary>A DamageFriendly = false splash spared an own or allied unit (DamageSystem).</summary>
    FriendlySplashSpared,
    /// <summary>A missile ran out of fuel and fell ballistic (ProjectileSystem.Step).</summary>
    MissileOutOfFuel,

    // ---- economy priorities (M2) ----
    /// <summary>A Low-priority class that asked for a resource got less than all of it (EconomySystem.Run).</summary>
    EcoLowThrottled,
    /// <summary>A High-priority class got more of a resource than the Normal class that also asked for it (EconomySystem.Run).</summary>
    EcoHighProtected,
    /// <summary>An army's fabricator policy paused its mass fabricators below the energy threshold (FabricatorPolicy.Run).</summary>
    FabricatorAutoPaused,
    /// <summary>An army's fabricator policy resumed the fabricators it had paused (FabricatorPolicy.Run).</summary>
    FabricatorAutoResumed,

    // ---- lobby rules (M8) ----
    /// <summary>Full share: a dead commander's units went to the strongest living ally (Rules/FullShare).</summary>
    FullShareTransfer,
    /// <summary>A build, enqueue, upgrade or spawn of a restricted blueprint was refused (Rules/Restrictions).</summary>
    RestrictedBuildRefused,
    /// <summary>No-rush: a unit was held inside its army's zone (Rules/NoRush).</summary>
    NoRushHeld,
    /// <summary>No-rush: a weapon target inside another army's zone was dropped (Rules/NoRush).</summary>
    NoRushTargetDropped,

    // ---- blueprint schema v2 (U1) ----
    /// <summary>A salvo shot after the first of its trigger pull fired (WeaponBlueprint.Salvo, WeaponSystem).</summary>
    SalvoShot,
    /// <summary>A beam pulse after the first hit of a running beam (WeaponBlueprint.Beam, WeaponSystem).</summary>
    BeamPulse,
    /// <summary>A deploying unit finished setting up (UnitBlueprint.Deploy, Combat/Deploy).</summary>
    UnitDeployed,
    /// <summary>A damage type × armour multiplier other than 1 applied to a hit (data/armor.json, DamageSystem).</summary>
    ArmorMultiplied,

    // ---- intel completion (M7) ----
    /// <summary>A radar jammer started making false blips (Intel/JammerSystem).</summary>
    JammerActive,
    /// <summary>An enemy contact out of sight kept its identity on radar (Intel/IntelSystem identification).</summary>
    ContactIdentified,
    /// <summary>A prop changed or appeared out of a team's sight and the team keeps its last-seen state (Intel/PropFog).</summary>
    PropRemembered,

    // ---- aircraft flight (E8) ----
    /// <summary>A bomber flew on past its target after a run and turned back for the next one (MovementSystem.Air).</summary>
    BomberRunTurn,
    /// <summary>A fighter overshot its air target and broke away to turn for another pass (MovementSystem.Air).</summary>
    FighterPass,
    /// <summary>A gunship reached its standoff ring and circles its target (MovementSystem.Vtol StepGunship).</summary>
    GunshipCircle,
    /// <summary>A formation order grouped several aircraft into one air group at the slowest member's pace (MovementSystem.AssignGroup).</summary>
    AirGroupFormed,

    // ---- crowd movement (E5) ----
    /// <summary>A path solve left its goal field's route around a packed sector (Pathfinding/Congestion, PathSolver.Detour).</summary>
    CongestionDetour,
    /// <summary>A stuck unit ahead of a packed sector asked for a new path (Congestion.WantsReroute, PathSystem gather).</summary>
    CongestionReplan,

    // ---- smart targeting, veterancy, ACU (M5) ----
    /// <summary>A weapon's target preset picked a target over a nearer candidate outside the preset (TargetingSystem, Combat/TargetPresets).</summary>
    TargetPresetChosen,
    /// <summary>An AvoidOverkill weapon passed over a target whose incoming damage already covers its health (Combat/Overkill).</summary>
    OverkillAvoided,
    /// <summary>A dying unit's mass was shared as experience among the enemies that damaged it (Combat/Veterancy.Disperse).</summary>
    VeterancyShared,
    /// <summary>An ACU in auto-Overcharge mode charged an Overcharge shot by itself (Combat/OverchargeSystem).</summary>
    AutoOvercharge,

    // ---- abilities restored (U5) ----
    /// <summary>A deflector sent an enemy tactical missile back to its launcher, or destroyed it when the launcher was dead (Strategic/MissileDeflection).</summary>
    MissileDeflected,

    // ---- orders and automation (M6) ----
    /// <summary>An area command (reclaim / repair / assist / capture / attack) was expanded into orders (Orders/AreaCommands).</summary>
    AreaOrderExpanded,
    /// <summary>A builder on attack-move started a repair / assist / reclaim job on the way (Economy/EngineerPatrol).</summary>
    AttackMoveJob,
    /// <summary>A factory guarding a factory copied the item that factory is building (FactorySystem.Assist).</summary>
    FactoryAssistCopied,
    /// <summary>A factory queue was edited: insert at front, move an entry or change a count (Orders/QueueEditCommands).</summary>
    FactoryQueueEdited,
    /// <summary>A unit's separate toggle (shield / intel / stealth / production / weapon / jamming / cloak) changed (Economy/Toggles).</summary>
    ToggleChanged,

    // ---- formations (E6) ----
    /// <summary>A group Move / AttackMove formed up behind its virtual leader (MovementSystem.Formation).</summary>
    FormationFormed,
    /// <summary>A moving formation folded into a column for a narrow way (MovementSystem.Formation UpdateFold).</summary>
    FormationColumn,
    /// <summary>An attack-move formation held to fight, then moved on and re-formed (MovementSystem.Formation).</summary>
    FormationReformed,
}
