using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

public struct ProjectileView
{
    public int Id;
    public Vector3 Pos;
    public Vector3 Vel;
    public int Army;
    public int SourceBp;
    public int WeaponIndex;
    /// <summary>Behaviour bits (e.g. <see cref="ProjectileFlags.Overcharge"/>: draw it bigger).</summary>
    public ProjectileFlags Flags;
    /// <summary>The unit that fired it (<c>ProjectileStore.Source</c>): the client starts the shot at that unit's
    /// drawn barrel tip (rendering.md "Shots leave the barrel tip").</summary>
    public UnitHandle Source;
}

/// <summary>
/// A reclaimable prop (unit wreck). Props don't move; track them across snapshots by <see cref="Id"/>.
/// To reclaim one, issue <c>Order.ReclaimAt(UnitHandle.None, Pos)</c> (the sim picks the nearest prop to Pos).
/// </summary>
public struct PropView
{
    /// <summary>Unique, never reused id.</summary>
    public int Id;
    /// <summary>Blueprint of the unit that left this wreck (draw its mesh darkened/broken), -1 = generic prop.</summary>
    public int Bp;
    /// <summary>World position (y = terrain height; may be under water).</summary>
    public Vector3 Pos;
    public float Heading;
    /// <summary>Footprint radius (structures: half footprint, units: unit radius).</summary>
    public float Radius;
    /// <summary>Remaining reclaimable mass / energy and the initial amounts (Mass/MassMax = how much is left).</summary>
    public float Mass, MassMax;
    public float Energy, EnergyMax;
    // ---- wave 8b: map props (trees, rocks)
    /// <summary>Wreck / tree / rock (<see cref="Rts.Sim.World.PropKind"/>).</summary>
    public Rts.Sim.World.PropKind Kind;
    /// <summary>Tree state: fallen / burning / burnt.</summary>
    public Rts.Sim.World.PropFlags Flags;
    /// <summary>Tree species / rock shape.</summary>
    public byte Variant;
    /// <summary>Direction a fallen tree points to.</summary>
    public float FallHeading;
    /// <summary>Sim tick of the last Flags change (fall / burn animations: age = snapshot Tick - StateTick).</summary>
    public int StateTick;
    /// <summary>Sim tick when a burning tree burns out.</summary>
    public int BurnEnd;
    /// <summary>(M3) Wreck hit points left and at the start (0 = indestructible: trees, rocks).</summary>
    public float Health, HealthMax;
}

/// <summary>(M3) A killed aircraft falling to the ground (sim <c>Combat.AirCrash</c>): the unit is already gone from
/// <c>Units</c>; this body lands <c>AirCrash.FallTicks</c> ticks later, where its wreck appears and its impact blasts.</summary>
public struct CrashView
{
    /// <summary>Slot and generation of the dead unit (the client matches its death to this body).</summary>
    public int Index, Gen;
    public int Bp;
    public int Army;
    /// <summary>Sim tick of the death (a fall lasts at most <c>AirCrash.MaxFallTicks</c>).</summary>
    public int StartTick;
    /// <summary>World position (x, y up, z) and velocity per second at this snapshot's tick.</summary>
    public Vector3 Pos, Vel;
    public float Heading;
}

/// <summary>Projectiles, props / wrecks, falling aircraft and the effect events of the snapshot (SnapshotWriter.World.cs).</summary>
public sealed partial class SimSnapshot
{
    public ProjectileView[] Projectiles = new ProjectileView[256];
    public int ProjectileCount;

    /// <summary>Reclaimable props / wrecks, [0..PropCount).</summary>
    public PropView[] Props = new PropView[64];
    public int PropCount;

    /// <summary>(M3) Falling aircraft, [0..CrashCount) (fog: only those over visible ground).</summary>
    public CrashView[] Crashes = new CrashView[8];
    public int CrashCount;

    public readonly List<EffectEvent> Effects = new();
}
