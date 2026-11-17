using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Experimental;

/// <summary>A satellite center and the satellite it built (None while it has none).</summary>
public struct SatelliteLink
{
    public UnitHandle Center, Satellite;
}

/// <summary>Per-world state of <see cref="NovaxCenter"/>: one link per living satellite center, in spawn order.
/// Plain data (saved like every per-world table).</summary>
public sealed class NovaxState
{
    private static readonly ConditionalWeakTable<SimWorld, NovaxState> Table = new();

    public static NovaxState Of(SimWorld w) => Table.GetValue(w, static _ => new NovaxState());
    public static bool TryGet(SimWorld w, [NotNullWhen(true)] out NovaxState? s) => Table.TryGetValue(w, out s);

    public readonly List<SatelliteLink> Links = new();

    private NovaxState() { }
}

/// <summary>
/// Satellite centers (UEF Novax Center; blueprint block <c>Satellite</c>): a structure that builds one unit of the
/// orbital layer with its own build power and keeps exactly one.
/// <list type="bullet">
/// <item>A complete center with no living satellite spawns the next one, unfinished, on its pad (if the unit cap has
/// room) and works on it every tick through <see cref="ConstructionSystem.Work"/>: it pays like a factory, stalls
/// with the economy, and engineers and stations can assist it. A paused or stunned center waits.</item>
/// <item>The finished satellite climbs to its orbit by itself (MovementSystem, orbital layer) and takes orders like
/// an aircraft.</item>
/// <item>The satellite dies with its center (death hook; a center removed silently or one whose owner changed is
/// caught by <see cref="Run"/> the next tick). When the satellite dies, the center starts the next one.</item>
/// </list>
/// Called from <see cref="ExperimentalSystem"/> (InitUnit, OnUnitDeath, Run). SEQUENTIAL.
/// </summary>
public static class NovaxCenter
{
    /// <summary>Height of the pad the satellite is built on, as a fraction of the center's visual height.</summary>
    public const float PadHeight = 0.55f;

    public static void InitUnit(SimWorld w, int i, UnitBlueprint bp)
    {
        if (bp.SatelliteIndex < 0) return;
        var s = NovaxState.Of(w);
        var h = w.Units.HandleOf(i);
        foreach (var l in s.Links) if (l.Center == h) return;
        s.Links.Add(new SatelliteLink { Center = h, Satellite = UnitHandle.None });
    }

    /// <summary>Death hook: the satellite of a dying center dies with it.</summary>
    public static void OnUnitDeath(SimWorld w, int i, UnitBlueprint bp)
    {
        if (bp.SatelliteIndex < 0 || !NovaxState.TryGet(w, out var s)) return;
        var h = w.Units.HandleOf(i);
        for (int k = 0; k < s.Links.Count; k++)
        {
            if (s.Links[k].Center != h) continue;
            var sat = s.Links[k].Satellite;
            s.Links.RemoveAt(k);
            if (w.Units.IsActive(sat)) w.KillUnit(sat.Index, UnitHandle.None);
            return;
        }
    }

    /// <summary>The satellite of center i (None = none yet), for tests and tools.</summary>
    public static UnitHandle SatelliteOf(SimWorld w, int i)
    {
        if (!NovaxState.TryGet(w, out var s)) return UnitHandle.None;
        var h = w.Units.HandleOf(i);
        foreach (var l in s.Links) if (l.Center == h) return l.Satellite;
        return UnitHandle.None;
    }

    public static void Run(SimWorld w)
    {
        if (!NovaxState.TryGet(w, out var s) || s.Links.Count == 0) return;
        var u = w.Units;
        for (int k = 0; k < s.Links.Count; k++)
        {
            var link = s.Links[k];
            if (!u.IsActive(link.Center))
            {
                // The center left without its death hook finding the link: its satellite goes too.
                s.Links.RemoveAt(k--);
                if (u.IsActive(link.Satellite)) w.KillUnit(link.Satellite.Index, UnitHandle.None);
                continue;
            }
            int c = link.Center.Index;
            var bp = w.BpOf(c);
            if (bp.SatelliteIndex < 0) continue;
            int army = u.Army[c];
            if (u.IsActive(link.Satellite) && u.Army[link.Satellite.Index] != army)
            {
                // Captured or given away (either of the two): the link is broken, the old satellite falls.
                w.KillUnit(link.Satellite.Index, UnitHandle.None);
                link.Satellite = UnitHandle.None;
            }
            ref var e = ref u.Econ[c];
            e.MassRequest = 0;
            e.EnergyRequest = 0;
            if (!u.IsComplete(c) || (u.Flags[c] & (UnitFlags.Paused | UnitFlags.Stunned)) != 0)
            {
                ConstructionSystem.Idle(w, c);
                s.Links[k] = link;
                continue;
            }
            if (!u.IsActive(link.Satellite))
            {
                link.Satellite = UnitHandle.None;
                var a = w.Armies[army];
                if (a.UnitCount < a.UnitCap)
                {
                    link.Satellite = w.SpawnUnit(bp.SatelliteIndex, army, u.Pos[c], u.Heading[c], complete: false);
                    if (u.IsActive(link.Satellite))
                        u.Elevation[link.Satellite.Index] = u.Elevation[c] + bp.Visual.Size.Y * PadHeight;
                }
            }
            s.Links[k] = link;
            if (u.IsActive(link.Satellite) && !u.IsComplete(link.Satellite.Index))
                ConstructionSystem.Work(w, c, link.Satellite, BuilderMode.Build);
            else
                ConstructionSystem.Idle(w, c);
        }
    }
}
