using System.Runtime.CompilerServices;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.World;

namespace Rts.Sim.Testing;

/// <summary>
/// Per-world mechanic coverage counters (architecture/testing.md): how often each <see cref="CoverageEvent"/>, order
/// type and command type happened, and per blueprint how many were built, killed something, died. Hooks are one line
/// where a mechanic does its work. Contracts: the counters are never read by sim logic, never part of
/// <c>StateHash</c> or of a save (the table is [NoSave]; a loaded game counts from zero), so coverage cannot change a
/// result. Every increment is an <see cref="Interlocked"/> add on a per-world array: order-free sums, safe from
/// <c>Par.For</c> bodies, the same totals with any thread count. Hooks fire at event moments, never per unit per tick.
/// </summary>
public sealed class SimCoverage
{
    [NoSave] private static readonly ConditionalWeakTable<SimWorld, SimCoverage> Table = new();

    internal static readonly int OrderTypeCount = Enum.GetValues<OrderType>().Length;
    internal static readonly int EventCount = Enum.GetValues<CoverageEvent>().Length;

    public readonly int[] Events = new int[EventCount];
    public readonly int[] OrdersIssued = new int[OrderTypeCount];
    public readonly int[] OrdersFinished = new int[OrderTypeCount];
    /// <summary>Commands applied / refused, by command record name (CommandSystem is sequential: plain dictionary).</summary>
    public readonly Dictionary<string, int> CommandsApplied = new();
    public readonly Dictionary<string, int> CommandsRefused = new();
    /// <summary>Per blueprint index: finished construction, killed a unit, died.</summary>
    public readonly int[] Built, Kills, Died;

    private SimCoverage(SimWorld w)
    {
        int n = w.Blueprints.Count;
        Built = new int[n];
        Kills = new int[n];
        Died = new int[n];
    }

    /// <summary>The coverage of a world (created on first use).</summary>
    public static SimCoverage Of(SimWorld w) => Table.GetValue(w, static x => new SimCoverage(x));

    /// <summary>Count one mechanic event. Safe from any thread.</summary>
    public static void Hit(SimWorld w, CoverageEvent e) => Interlocked.Increment(ref Of(w).Events[(int)e]);

    public static void OrderIssued(SimWorld w, OrderType t) => Interlocked.Increment(ref Of(w).OrdersIssued[(int)t]);

    /// <summary>The executing system dropped the front order of a queue (done, or impossible); call before <c>Pop</c>.</summary>
    public static void OrderFinished(SimWorld w, OrderQueue q)
    {
        if (!q.IsEmpty) Interlocked.Increment(ref Of(w).OrdersFinished[(int)q.Current.Type]);
    }

    /// <summary><see cref="OrderFinished"/> then <c>q.Pop()</c>: the hook replaces a <c>q.Pop()</c> one for one.</summary>
    public static void Pop(SimWorld w, OrderQueue q)
    {
        OrderFinished(w, q);
        q.Pop();
    }

    /// <summary>CommandSystem: a command reached its handler (applied) or was refused by the gate in front of it.</summary>
    public static void Command(SimWorld w, Command c, bool applied)
    {
        var d = applied ? Of(w).CommandsApplied : Of(w).CommandsRefused;
        string k = c.GetType().Name;
        d[k] = d.GetValueOrDefault(k) + 1;
    }

    public static void Fired(SimWorld w, WeaponKind k)
    {
        var e = k switch
        {
            WeaponKind.Direct => CoverageEvent.FiredDirect,
            WeaponKind.Homing => CoverageEvent.FiredHoming,
            WeaponKind.Ballistic => CoverageEvent.FiredBallistic,
            WeaponKind.Bomb => CoverageEvent.FiredBomb,
            WeaponKind.Beam => CoverageEvent.FiredBeam,
            WeaponKind.Torpedo => CoverageEvent.FiredTorpedo,
            _ => (CoverageEvent)ushort.MaxValue,
        };
        if (e != (CoverageEvent)ushort.MaxValue) Hit(w, e);
    }

    /// <summary>WeaponSystem.Emit (sequential merge of the shots): the weapon kind fired, and an Overcharge shot.</summary>
    internal static void Shot(SimWorld w, int bp, int weapon, bool overcharge)
    {
        var ws = CombatState.Of(w).Catalog.Units[bp].Weapons;
        if ((uint)weapon < (uint)ws.Length) Fired(w, ws[weapon].Kind);
        if (overcharge) Hit(w, CoverageEvent.OverchargeShot);
        if (w.Blueprints[bp].Movement.Layer == MotionLayer.Orbital) Hit(w, CoverageEvent.NovaxShot);
    }

    /// <summary>ProjectileSystem.Apply (sequential): how a projectile ended: unit, wall, ground, shield; torpedo hits.</summary>
    internal static void Impact(SimWorld w, in ProjectileImpact imp)
    {
        var cat = CombatState.Of(w).Catalog;
        switch (imp.Kind)
        {
            case ImpactKind.Shield: Hit(w, CoverageEvent.HitShield); break;
            case ImpactKind.Ground: Hit(w, CoverageEvent.HitGround); break;
            case ImpactKind.Wreck: Hit(w, CoverageEvent.ImpactWreck); break;
            case ImpactKind.Detonation: Hit(w, CoverageEvent.MissileDetonated); break;
            case ImpactKind.Unit when imp.Unit >= 0 && w.Units.IsActive(imp.Unit):
                Hit(w, cat.Units[w.Units.Bp[imp.Unit]].IsWall ? CoverageEvent.HitWall : CoverageEvent.HitUnit);
                var ws = cat.Units[w.Projectiles.SourceBp[imp.Projectile]].Weapons;
                int wi = w.Projectiles.WeaponIndex[imp.Projectile];
                if ((uint)wi < (uint)ws.Length && ws[wi].Kind == WeaponKind.Torpedo) Hit(w, CoverageEvent.TorpedoHit);
                break;
        }
    }

    /// <summary>StealthSystem.Run: the OR of the stealth bits active this pass (radar / sonar stealth, field; cloak).</summary>
    internal static void Stealth(SimWorld w, byte bits)
    {
        if ((bits & (Systems.StealthSystem.RadarBit | Systems.StealthSystem.SonarBit | Systems.StealthSystem.FieldBit)) != 0) Hit(w, CoverageEvent.StealthActive);
        if ((bits & Systems.StealthSystem.CloakBit) != 0) Hit(w, CoverageEvent.CloakActive);
    }

    /// <summary>CleanupSystem: an army was defeated, by the victory rule of the game options (counted per mode).</summary>
    public static void Defeated(SimWorld w)
    {
        Hit(w, CoverageEvent.ArmyDefeated);
        switch (w.Options.Victory)
        {
            case VictoryCondition.Assassination: Hit(w, CoverageEvent.VictoryAssassination); break;
            case VictoryCondition.Supremacy: Hit(w, CoverageEvent.VictorySupremacy); break;
            case VictoryCondition.Annihilation: Hit(w, CoverageEvent.VictoryAnnihilation); break;
        }
    }

    /// <summary>ConstructionSystem.CompleteUnit: one unit of blueprint <paramref name="bp"/> finished.</summary>
    public static void Completed(SimWorld w, int bp)
    {
        var c = Of(w);
        Interlocked.Increment(ref c.Events[(int)CoverageEvent.UnitCompleted]);
        if ((uint)bp < (uint)c.Built.Length) Interlocked.Increment(ref c.Built[bp]);
    }

    /// <summary>UpgradeSystem.Complete: an enhancement or a structure upgrade finished; an upgrade also counts its target
    /// blueprint as built (a T2 factory or mex is usually upgraded, not built).</summary>
    public static void Upgraded(SimWorld w, bool enhancement, int targetBp)
    {
        var c = Of(w);
        Interlocked.Increment(ref c.Events[(int)(enhancement ? CoverageEvent.EnhancementCompleted : CoverageEvent.UpgradeCompleted)]);
        if (!enhancement && (uint)targetBp < (uint)c.Built.Length) Interlocked.Increment(ref c.Built[targetBp]);
    }

    /// <summary>SimWorld.KillUnit: <paramref name="victim"/> died, killed by <paramref name="killer"/> (None = no unit).</summary>
    public static void Killed(SimWorld w, int victim, UnitHandle killer)
    {
        var c = Of(w);
        Interlocked.Increment(ref c.Events[(int)CoverageEvent.UnitDied]);
        int vb = w.Units.Bp[victim];
        if ((uint)vb < (uint)c.Died.Length) Interlocked.Increment(ref c.Died[vb]);
        if (!w.Units.IsActive(killer)) return;
        int kb = w.Units.Bp[killer.Index];
        if ((uint)kb < (uint)c.Kills.Length) Interlocked.Increment(ref c.Kills[kb]);
    }
}
