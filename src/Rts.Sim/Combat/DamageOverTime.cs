using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>(M4) One pending damage-over-time pulse (saved): an area pulse at <see cref="Center"/> (Radius &gt; 0) or a
/// pulse on <see cref="Target"/>.</summary>
public struct DotPulse
{
    public Vector2 Center;
    public float Radius;
    public float Amount;
    public UnitHandle Source;
    public UnitHandle Target;
    public int SourceArmy;
    public LayerMask Layers;
    public float Falloff;
    public bool SparesFriends;
    /// <summary>Pulses still to come (this one included).</summary>
    public int Left;
    public int IntervalTicks;
    public int DueTick;
}

/// <summary>(M4) Per-world list of pending DoT pulses (saved), in the order the hits were applied.</summary>
public sealed class DotState
{
    private static readonly ConditionalWeakTable<SimWorld, DotState> Table = new();

    public static DotState Of(SimWorld w) => Table.GetValue(w, static _ => new DotState());
    public static bool TryGet(SimWorld w, [NotNullWhen(true)] out DotState? s) => Table.TryGetValue(w, out s);

    public readonly List<DotPulse> Pending = new();
}

/// <summary>
/// (M4) FA damage over time (<see cref="WeaponBlueprint.DoT"/>: DoTPulses, DoTTime): a hit of a DoT weapon applies its
/// first pulse at once (the normal damage event) and <see cref="Queue"/> (SEQUENTIAL: ProjectileSystem.Apply,
/// WeaponSystem.Emit) stores the remaining <c>Pulses - 1</c>. <see cref="Run"/> (start of DamageSystem.Run, before the
/// event loops) turns the due ones into this tick's damage events in list order (= hit order), so the order is fixed for
/// any thread count. An area pulse hits whatever stands in the circle then; a single-target pulse is lost with its target.
/// </summary>
public static class DamageOverTime
{
    /// <summary>Queues the pulses after the first one of a DoT hit (sequential code only).</summary>
    public static void Queue(SimWorld w, WeaponBlueprint wb, in AreaDamageEvent area, bool isArea, UnitHandle target, float amount, UnitHandle source, int army)
    {
        var dot = wb.DoT;
        if (dot == null || dot.Pulses <= 1) return;
        int iv = Math.Max(1, (int)MathF.Round(dot.Interval / SimWorld.Dt));
        DotState.Of(w).Pending.Add(new DotPulse
        {
            Center = area.Center, Radius = isArea ? area.Radius : 0, Amount = amount, Source = source, Target = target,
            SourceArmy = army, Layers = area.Layers, Falloff = area.Falloff, SparesFriends = area.SparesFriends,
            Left = dot.Pulses - 1, IntervalTicks = iv, DueTick = w.Tick + iv,
        });
    }

    /// <summary>Due pulses -> this tick's damage events (sequential, DamageSystem.Run before its loops).</summary>
    public static void Run(SimWorld w)
    {
        if (!DotState.TryGet(w, out var s) || s.Pending.Count == 0) return;
        var list = s.Pending;
        int n = 0;
        for (int k = 0; k < list.Count; k++)
        {
            var p = list[k];
            if (p.DueTick <= w.Tick)
            {
                Testing.SimCoverage.Hit(w, Testing.CoverageEvent.DotPulse);
                if (p.Radius > 0)
                {
                    w.Events.AreaDamage.Add(new AreaDamageEvent
                    {
                        Center = p.Center, Radius = p.Radius, Amount = p.Amount, Source = p.Source, SourceArmy = p.SourceArmy,
                        Layers = p.Layers, Falloff = p.Falloff, SparesFriends = p.SparesFriends,
                    });
                }
                else if (w.Units.IsActive(p.Target))
                {
                    w.Events.Damage.Add(new DamageEvent { Target = p.Target, Source = p.Source, SourceArmy = p.SourceArmy, Amount = p.Amount });
                }
                else continue; // target gone: the rest of its pulses are lost
                if (--p.Left <= 0) continue;
                p.DueTick = w.Tick + p.IntervalTicks;
            }
            list[n++] = p;
        }
        list.RemoveRange(n, list.Count - n);
    }

    /// <summary>Coverage hook for a friendly unit a DamageFriendly = false splash spared (DamageSystem, sequential).</summary>
    public static void Spared(SimWorld w) => Testing.SimCoverage.Hit(w, Testing.CoverageEvent.FriendlySplashSpared);
}
