using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>Applies queued damage events in deterministic order and kills units at 0 HP. Sequential.</summary>
public static class DamageSystem
{
    // Scratch, cleared before use. Per thread: several SimWorlds may step at once in one process (multiplayer loopback tests).
    [ThreadStatic, Persistence.NoSave] private static List<int>? t_tmp;
    private static List<int> _tmp => t_tmp ??= new();

    public static void Run(SimWorld w)
    {
        var u = w.Units;
        Combat.DamageOverTime.Run(w); // (M4) due DoT pulses become this tick's events (hit order)
        PropSystem.OnDamage(w); // area damage and nukes ignite / knock over trees (before the events are consumed)
        Strategic.MissileSystem.ApplyDetonations(w); // nuke blasts (ignore shields)
        var armor = w.Blueprints.Armor;
        foreach (var a in w.Events.AreaDamage)
        {
            _tmp.Clear();
            w.Grid.QueryRadius(u, a.Center, a.Radius + 2f, _tmp);
            foreach (int j in _tmp)
            {
                if (!u.IsActive(j)) continue;
                if (a.Layers != LayerMask.None && (OrderSystem.LayerOf(w, j) & a.Layers) == 0) continue;
                if (w.BpOf(j).Movement.Layer == MotionLayer.Orbital) continue; // a satellite is above every blast
                float r = a.Radius + w.BpOf(j).Radius;
                float d = DMath.Distance(u.Pos[j], a.Center);
                if (d > r) continue;
                if (a.SparesFriends && !w.IsEnemy(a.SourceArmy, u.Army[j])) { Combat.DamageOverTime.Spared(w); continue; } // (M4) DamageFriendly = false
                if (Strategic.ShieldSystem.ProtectsFromArea(w, a.SourceArmy, a.Center, j)) continue; // blast outside an enemy dome
                // (M4) Linear falloff: Falloff lost at the edge (0 = FA full damage, 0.5 = the old rule).
                float f = 1f - a.Falloff * (d / MathF.Max(r, 0.01f));
                if (!armor.IsIdentity(a.DamageType)) f *= ArmorMult(w, armor, a.DamageType, j); // (U1) data/armor.json
                Apply(w, j, a.Overcharge ? Combat.OverchargeSystem.Scale(w, j, a, a.Amount * f) : a.Amount * f, a.Source);
            }
        }
        foreach (var d in w.Events.Damage)
        {
            if (!u.IsActive(d.Target)) continue;
            float m = armor.IsIdentity(d.DamageType) ? 1f : ArmorMult(w, armor, d.DamageType, d.Target.Index); // (U1)
            Apply(w, d.Target.Index, d.Amount * m, d.Source);
        }
        w.Events.Damage.Clear();
        w.Events.AreaDamage.Clear();

        // Regeneration (blueprint RegenRate + veterancy bonus), up to the veterancy max health.
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            if (!u.IsActive(i) || !u.IsComplete(i)) continue;
            var bp = w.BpOf(i);
            int level = u.VetLevel[i];
            if (bp.RegenRate <= 0 && level == 0) continue; // fast path
            float regen = Combat.Veterancy.Regen(bp, level);
            if (regen <= 0) continue;
            float max = Combat.Veterancy.MaxHealth(bp, level);
            if (u.Health[i] < max) u.Health[i] = MathF.Min(max, u.Health[i] + regen * SimWorld.Dt);
        }
    }

    /// <summary>(U1) Damage type × the armour of unit j (data/armor.json); counts ArmorMultiplied when it is not 1.</summary>
    private static float ArmorMult(SimWorld w, ArmorTable armor, byte damageType, int j)
    {
        float m = armor.Mult(damageType, w.BpOf(j).ArmorIndex);
        if (m != 1f) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.ArmorMultiplied);
        return m;
    }

    public static void Apply(SimWorld w, int target, float amount, UnitHandle source)
    {
        var u = w.Units;
        if (!u.IsActive(target) || amount <= 0) return;
        Combat.Veterancy.Record(w, target, source, amount); // (M5) veterancy ledger (enemy damagers, fixed event order)
        u.Health[target] -= amount;
        u.LastHitTick[target] = w.Tick;
        if (u.Health[target] > 0) return;
        if (u.IsActive(source) && w.IsEnemy(u.Army[source.Index], u.Army[target])) w.Armies[u.Army[source.Index]].Stats.UnitsKilled++;
        w.KillUnit(target, source);
    }
}
