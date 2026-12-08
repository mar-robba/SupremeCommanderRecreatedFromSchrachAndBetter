using System.Runtime.CompilerServices;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>(M5) Per-world overkill cache (<see cref="Overkill"/>). Rebuilt every tick from saved state (the projectiles
/// in flight) before its first use, so nothing here is saved.</summary>
public sealed class OverkillState
{
    private static readonly ConditionalWeakTable<SimWorld, OverkillState> Table = new();

    public static OverkillState Of(SimWorld w) => Table.GetValue(w, static _ => new OverkillState());

    /// <summary>Damage on its way to each unit slot: projectiles in flight + shots reserved this tick.</summary>
    [Persistence.NoSave] public float[]? Incoming;
    /// <summary>True after a <see cref="Overkill.Rebuild"/> in a world with AvoidOverkill weapons.</summary>
    [Persistence.NoSave] public bool Live;
}

/// <summary>
/// (M5) Overkill avoidance for slow weapons (<see cref="Data.WeaponBlueprint.AvoidOverkill"/>: artillery, ground missiles).
/// <list type="bullet">
/// <item><see cref="Rebuild"/> (SEQUENTIAL, before TargetingSystem): Incoming[j] = the summed Damage of every projectile
///   in flight whose target is unit j (projectile alive-list order).</item>
/// <item>TargetingSystem (parallel, read only): an AvoidOverkill weapon does not acquire, and drops, an automatic target
///   whose health ≤ Incoming (<see cref="Covered"/>).</item>
/// <item><see cref="Reserve"/> (SEQUENTIAL, before WeaponSystem, unit alive-list order): each AvoidOverkill weapon that is
///   ready to fire at an automatic target either reserves its shot (Incoming += Damage × projectiles) or, when the target
///   is already covered by earlier reservations, drops it (coverage <see cref="Testing.CoverageEvent.OverkillAvoided"/>),
///   so several weapons ready on the same tick do not all fire at a target one shot kills.</item>
/// </list>
/// Forced targets (Attack orders) always fire. Silo / TML weapons (Manual) are not targeted here.
/// </summary>
public static class Overkill
{
    private const float CooldownEps = 1e-4f; // = WeaponSystem's

    public static void Rebuild(SimWorld w)
    {
        var s = OverkillState.Of(w);
        if (!CombatState.Of(w).Catalog.AnyAvoidOverkill) { s.Live = false; return; }
        var u = w.Units;
        var inc = s.Incoming;
        if (inc == null || inc.Length != u.Capacity) s.Incoming = inc = new float[u.Capacity];
        else Array.Clear(inc);
        var p = w.Projectiles;
        for (int k = 0; k < p.AliveCount; k++)
        {
            int j = p.AliveList[k];
            if (!p.Alive[j]) continue;
            var t = p.Target[j];
            if (u.IsActive(t)) inc[t.Index] += p.Damage[j];
        }
        s.Live = true;
    }

    /// <summary>True when the damage on its way to unit j already covers its health (read-only; parallel safe).</summary>
    public static bool Covered(OverkillState s, UnitStore u, int j) => s.Live && s.Incoming![j] >= u.Health[j];

    public static void Reserve(SimWorld w)
    {
        var s = OverkillState.Of(w);
        if (!s.Live) return;
        var inc = s.Incoming!;
        var u = w.Units;
        var cat = CombatState.Of(w).Catalog;
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            var info = cat.Units[u.Bp[i]];
            if (!info.AnyAvoidOverkill || !u.IsActive(i) || !u.IsComplete(i)) continue;
            var q = u.Orders[i];
            var forced = !q.IsEmpty && q.Current.Type == OrderType.Attack ? q.Current.Target : UnitHandle.None;
            var bp = w.BpOf(i);
            var ws = u.WeaponsOf(i);
            for (int wi = 0; wi < info.Weapons.Length; wi++)
            {
                if (!info.Weapons[wi].AvoidOverkill) continue;
                ref var st = ref ws[wi];
                if (st.HasGroundTarget || !u.IsActive(st.Target) || st.Target == forced) continue;
                if ((st.SalvoLeft > 0 ? st.SalvoTimer : st.Cooldown) > CooldownEps) continue; // not firing this tick
                int j = st.Target.Index;
                if (inc[j] >= u.Health[j])
                {
                    st.Target = UnitHandle.None;
                    st.RetargetTimer = 0;
                    Testing.SimCoverage.Hit(w, Testing.CoverageEvent.OverkillAvoided);
                    continue;
                }
                var wb = bp.Weapons[wi];
                inc[j] += wb.Damage * Math.Max(1, wb.ProjectilesPerShot);
            }
        }
    }
}
