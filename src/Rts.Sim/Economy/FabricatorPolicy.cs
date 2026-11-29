using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// (M2) Per-world state of <see cref="FabricatorPolicy"/> (saved like every per-world table; absent = no army has a
/// policy, e.g. an old save). Created by the first <see cref="SetFabricatorPolicyCommand"/>.
/// </summary>
public sealed class FabricatorPolicyState
{
    private static readonly ConditionalWeakTable<SimWorld, FabricatorPolicyState> Table = new();

    public static FabricatorPolicyState Of(SimWorld w) => Table.GetValue(w, static x => new FabricatorPolicyState(x.Armies.Length));
    public static bool TryGet(SimWorld w, [NotNullWhen(true)] out FabricatorPolicyState? s) => Table.TryGetValue(w, out s);

    /// <summary>Per army: the energy-storage fraction below which its fabricators are paused; 0 = no policy.</summary>
    public readonly float[] Threshold;
    /// <summary>Per army: the policy has paused the fabricators (cleared when stored energy is back above
    /// threshold + <see cref="FabricatorPolicy.Band"/>).</summary>
    public readonly bool[] Off;
    /// <summary>The fabricators the policy paused (in pause order) and the army that owned each then (parallel
    /// lists): only these are resumed, so a fabricator paused by hand stays paused.</summary>
    public readonly List<UnitHandle> Held = new();
    public readonly List<int> HeldArmy = new();

    private FabricatorPolicyState(int armies)
    {
        Threshold = new float[armies];
        Off = new bool[armies];
    }
}

/// <summary>
/// (M2) Mass fabricator auto-toggle (<see cref="SetFabricatorPolicyCommand"/>; off by default). Per army with a
/// threshold T: when stored energy falls below T of the storage capacity the policy pauses every complete running
/// fabricator of the army (<see cref="UnitFlags.Paused"/>, in unit index order); while off it pauses new ones too
/// (every <see cref="SweepTicks"/> ticks); when stored energy is back at T + <see cref="Band"/> (hysteresis, so it does
/// not flap at the threshold) it resumes the ones it paused. Called by <see cref="EconomySystem.Run"/> before the
/// economy sums, SEQUENTIAL, deterministic (armies in order, units in index order). The rule is FAF's fabricator
/// energy toggle (pause on low stored energy, resume with a margin); the numbers are ours (economy.md "Priorities").
/// </summary>
public static class FabricatorPolicy
{
    /// <summary>Highest threshold a command can set (so threshold + band fits in the storage).</summary>
    public const float MaxThreshold = 0.9f;
    /// <summary>Hysteresis: the fabricators resume at threshold + Band of the energy storage.</summary>
    public const float Band = 0.1f;
    /// <summary>While off, new fabricators (finished, or unpaused by no one) are paused every this many ticks.</summary>
    public const int SweepTicks = 10;

    /// <summary><see cref="SetFabricatorPolicyCommand"/>: sets the army's threshold (clamped to 0..<see cref="MaxThreshold"/>);
    /// 0 switches the policy off and resumes the fabricators it holds paused at once.</summary>
    public static void Set(SimWorld w, SetFabricatorPolicyCommand c)
    {
        if ((uint)c.Army >= (uint)w.Armies.Length || !float.IsFinite(c.Threshold)) return;
        float t = Math.Clamp(c.Threshold, 0f, MaxThreshold);
        if (t <= 0 && !FabricatorPolicyState.TryGet(w, out _)) return; // off and never set: nothing to create
        var s = FabricatorPolicyState.Of(w);
        if (c.Army >= s.Threshold.Length) return;
        s.Threshold[c.Army] = t;
        if (t <= 0 && s.Off[c.Army]) Resume(w, s, c.Army);
    }

    /// <summary>The army's threshold (0 = no policy) and whether the policy holds its fabricators paused now.</summary>
    public static (float Threshold, bool Off) Of(SimWorld w, int army) =>
        FabricatorPolicyState.TryGet(w, out var s) && (uint)army < (uint)s.Threshold.Length
            ? (s.Threshold[army], s.Off[army]) : (0f, false);

    /// <summary>A fabricator paused by hand is no longer the policy's to resume (<see cref="PauseSystem.Apply"/>).</summary>
    public static void Forget(SimWorld w, UnitHandle h)
    {
        if (!FabricatorPolicyState.TryGet(w, out var s)) return;
        for (int k = s.Held.Count - 1; k >= 0; k--)
            if (s.Held[k] == h) { s.Held.RemoveAt(k); s.HeldArmy.RemoveAt(k); }
    }

    /// <summary>One step (see the class summary). Nothing to do when no army has a policy.</summary>
    public static void Run(SimWorld w)
    {
        if (!FabricatorPolicyState.TryGet(w, out var s)) return;
        int armies = Math.Min(w.Armies.Length, s.Threshold.Length);
        bool sweep = w.Tick % SweepTicks == 0;
        for (int a = 0; a < armies; a++)
        {
            float t = s.Threshold[a];
            if (t <= 0) continue;
            var eco = w.Armies[a].Eco;
            float frac = eco.EnergyMax > 0 ? eco.Energy / eco.EnergyMax : 0f;
            if (!s.Off[a])
            {
                if (frac >= t) continue;
                s.Off[a] = true;
                if (PauseRunning(w, s, a) > 0) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.FabricatorAutoPaused);
            }
            else if (frac >= MathF.Min(1f, t + Band)) Resume(w, s, a);
            else if (sweep) PauseRunning(w, s, a);
        }
    }

    /// <summary>Pauses every complete, running fabricator of the army that the policy does not already hold
    /// (unit index order); returns how many.</summary>
    private static int PauseRunning(SimWorld w, FabricatorPolicyState s, int a)
    {
        var u = w.Units;
        int n = 0;
        for (int i = 0; i < u.Capacity; i++)
        {
            if (!u.IsActive(i) || u.Army[i] != a || (u.Flags[i] & (UnitFlags.Paused | UnitFlags.UnderConstruction)) != 0) continue;
            if (!w.BpOf(i).Has(UnitCategory.MassFabricator)) continue;
            var h = u.HandleOf(i);
            if (s.Held.Contains(h)) continue; // held but unpaused by hand: leave it running
            u.Flags[i] |= UnitFlags.Paused;
            s.Held.Add(h);
            s.HeldArmy.Add(a);
            n++;
        }
        return n;
    }

    /// <summary>Resumes the fabricators the policy paused for the army (those still its own and still paused) and
    /// clears its hold.</summary>
    private static void Resume(SimWorld w, FabricatorPolicyState s, int a)
    {
        var u = w.Units;
        int resumed = 0, keep = 0;
        for (int k = 0; k < s.Held.Count; k++)
        {
            var h = s.Held[k];
            if (s.HeldArmy[k] != a) { s.Held[keep] = h; s.HeldArmy[keep] = s.HeldArmy[k]; keep++; continue; }
            if (CommandSystem.Owns(w, a, h) && (u.Flags[h.Index] & UnitFlags.Paused) != 0)
            {
                u.Flags[h.Index] &= ~UnitFlags.Paused;
                resumed++;
            }
        }
        s.Held.RemoveRange(keep, s.Held.Count - keep);
        s.HeldArmy.RemoveRange(keep, s.HeldArmy.Count - keep);
        s.Off[a] = false;
        if (resumed > 0) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.FabricatorAutoResumed);
    }
}
