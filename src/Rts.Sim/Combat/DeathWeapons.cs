using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Experimental;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>
/// Death weapons (FA <c>DeathWeapon</c>, data <see cref="UnitBlueprint.DeathWeapon"/>, also the old
/// <c>Experimental.DeathDamage</c> block): a complete unit that dies (not one removed silently) queues a
/// <see cref="PendingBlast"/> in <see cref="ExperimentalState.Blasts"/> due <c>max(1, Delay / Dt)</c> ticks later at
/// its death point. <see cref="Run"/> (SEQUENTIAL, start of ExperimentalSystem.Run) turns the due ones, ordered by due
/// tick then unit index, into <see cref="AreaDamageEvent"/>s (every army, the block's layers) and big
/// <see cref="EffectKind.Explosion"/> effects, applied by this tick's DamageSystem. A unit killed there queues its own
/// blast for a later tick, so a base of power generators goes up link by link, never inside one DamageSystem pass
/// (no area damage may be added while DamageSystem iterates). A crashing aircraft (<see cref="AirCrash"/>) fires its
/// blast where it lands instead.
/// </summary>
public static class DeathWeapons
{
    [ThreadStatic, Persistence.NoSave] private static List<PendingBlast>? t_due;

    /// <summary>Death hook (UnitLifecycle.OnDeath). Never applies damage here.</summary>
    public static void OnUnitDeath(SimWorld w, int i, UnitBlueprint bp)
    {
        var x = bp.DeathWeapon;
        var u = w.Units;
        if (x == null || x.Damage <= 0 || x.Radius <= 0 || !u.IsComplete(i) || u.BuildFraction[i] <= 0) return;
        if (AirCrash.IsCrashing(w, i)) return; // it blasts where it lands
        var s = ExperimentalState.Of(w);
        if (s.LastBlastTick == w.Tick) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.DeathWeaponChain);
        s.Blasts.Add(new PendingBlast
        {
            Center = u.Pos[i],
            Elevation = u.Elevation[i],
            Radius = x.Radius,
            Damage = x.Damage,
            Army = u.Army[i],
            DueTick = w.Tick + Math.Max(1, (int)MathF.Round(x.Delay / SimWorld.Dt)),
            Bp = bp.Index,
            Unit = i,
            Layers = x.Mask,
        });
    }

    /// <summary>Applies the due blasts (by due tick, then unit index). Sequential, before DamageSystem.</summary>
    public static void Run(SimWorld w)
    {
        if (!ExperimentalState.TryGet(w, out var s) || s.Blasts.Count == 0) return;
        var due = t_due ??= new();
        due.Clear();
        int n = 0;
        for (int k = 0; k < s.Blasts.Count; k++)
        {
            var b = s.Blasts[k];
            if (b.DueTick > w.Tick) { s.Blasts[n++] = b; continue; }
            due.Add(b);
        }
        s.Blasts.RemoveRange(n, s.Blasts.Count - n);
        if (due.Count == 0) return;
        if (due.Count > 1) due.Sort(static (a, b) => a.DueTick != b.DueTick ? a.DueTick.CompareTo(b.DueTick) : a.Unit.CompareTo(b.Unit));
        s.LastBlastTick = w.Tick;
        foreach (var b in due) Fire(w, b.Center, b.Elevation, b.Radius, b.Damage, b.Army, b.Bp, b.Layers);
        due.Clear();
    }

    /// <summary>One death blast now: area damage to every army (applied by this tick's DamageSystem) + the effect.</summary>
    public static void Fire(SimWorld w, System.Numerics.Vector2 center, float elevation, float radius, float damage, int army, int bp, LayerMask layers)
    {
        Testing.SimCoverage.Hit(w, Testing.CoverageEvent.DeathBlast);
        w.Events.AreaDamage.Add(new AreaDamageEvent
        {
            Center = center, Radius = radius, Amount = damage,
            Source = UnitHandle.None, SourceArmy = army, Layers = layers, DeathBlast = true,
        });
        w.Events.Effects.Add(new EffectEvent
        {
            Kind = EffectKind.Explosion,
            Pos = DMath.To3(center, elevation),
            Size = radius,
            Army = army,
            BlueprintIndex = bp,
        });
    }
}
