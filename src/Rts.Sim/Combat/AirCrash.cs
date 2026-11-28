using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>A killed aircraft on its way down (<see cref="AirCrash"/>). The unit itself is dead: only this body falls.</summary>
public struct CrashingUnit
{
    /// <summary>The dead unit (slot + generation: the client matches its death to this body; never alive again).</summary>
    public UnitHandle Unit;
    public int Bp;
    public int Army;
    /// <summary>Tick of the death (the crash ends at most <see cref="AirCrash.MaxFallTicks"/> later).</summary>
    public int StartTick;
    /// <summary>World position (x, y up, z) and velocity per second.</summary>
    public Vector3 Pos;
    public Vector3 Vel;
    public float Heading;
    /// <summary>Mass of the wreck it leaves where it lands (0 = none).</summary>
    public float WreckMass;
}

/// <summary>Per-world state of <see cref="AirCrash"/> (plain data, saved with the world).</summary>
public sealed class AirCrashState
{
    private static readonly ConditionalWeakTable<SimWorld, AirCrashState> Table = new();

    public static AirCrashState Of(SimWorld w) => Table.GetValue(w, static _ => new AirCrashState());
    public static bool TryGet(SimWorld w, [NotNullWhen(true)] out AirCrashState? s) => Table.TryGetValue(w, out s);

    /// <summary>Falling bodies in death order.</summary>
    public readonly List<CrashingUnit> Falling = new();
}

/// <summary>
/// Air crashes (FA: a killed aircraft falls and its <c>DeathImpact</c> weapon fires where it hits the ground; BAR
/// gadget <c>unit_crashing_aircraft</c>: stronger gravity while crashing, a time limit). The aircraft dies as always
/// (kill credit, death hooks, <see cref="EffectKind.UnitDeath"/> at the death point), so it takes no orders, is never
/// targeted and is not counted by victory, caps or invariants; what falls is a <see cref="CrashingUnit"/> body:
/// <see cref="OnUnitDeath"/> (first death hook) starts one for a complete aircraft at least <see cref="MinDrop"/> over
/// its surface, and ConstructionSystem then leaves no wreck at the death point. <see cref="Run"/> (sequential, in
/// ExperimentalSystem.Run, before DamageSystem) moves each body along its velocity (horizontal drag, gravity ×
/// <see cref="GravityFactor"/>); on reaching the land / water surface (or after <see cref="MaxFallTicks"/>) it fires
/// <see cref="UnitBlueprint.DeathImpact"/> (else the unit's DeathWeapon) there on the land, water and sub layers,
/// raises an Explosion and leaves the wreck at the impact point. Snapshot: <c>SimSnapshot.Crashes</c>.
/// </summary>
public static class AirCrash
{
    /// <summary>Lowest height over the surface at which a killed aircraft falls (as the client's DeathAnim.MinAirDrop).</summary>
    public const float MinDrop = 1.5f;
    /// <summary>Gravity multiplier while crashing (BAR unit_crashing_aircraft gravityMult).</summary>
    public const float GravityFactor = 1.7f;
    /// <summary>Horizontal speed kept per tick (air drag: a fighter at 15 u/s drifts about 12 u before it lands).</summary>
    public const float DragPerTick = 0.92f;
    /// <summary>Longest fall (BAR: 450 frames = 15 s).</summary>
    public const int MaxFallTicks = 150;
    /// <summary>Layers an impact blast hurts when its block names none (aircraft overhead are not hit).</summary>
    public const LayerMask ImpactLayers = LayerMask.Land | LayerMask.Water | LayerMask.Sub;

    /// <summary>True while the death hooks of unit i run and i has just started to crash (its wreck and death weapon
    /// wait for the impact).</summary>
    public static bool IsCrashing(SimWorld w, int i) =>
        TryGet(w, out var s) && s.Falling.Count > 0 && s.Falling[^1].Unit.Index == i && s.Falling[^1].StartTick == w.Tick;

    private static bool TryGet(SimWorld w, [NotNullWhen(true)] out AirCrashState? s) => AirCrashState.TryGet(w, out s);

    /// <summary>Death hook (UnitLifecycle.OnDeath, FIRST): a complete aircraft high enough starts to fall.</summary>
    public static void OnUnitDeath(SimWorld w, int i, UnitBlueprint bp)
    {
        var u = w.Units;
        if (bp.Movement.Layer != MotionLayer.Air || !u.IsComplete(i) || u.BuildFraction[i] <= 0) return;
        if ((u.Flags[i] & UnitFlags.Carried) != 0) return; // docked / carried: dies with its carrier
        var p = u.Pos[i];
        float y = u.Elevation[i];
        if (y - w.Terrain.GetSurfaceHeight(p) < MinDrop) return;
        float mass = bp.Economy.BuildCostMass * bp.WreckMassFraction;
        var v = u.Move[i].Velocity;
        AirCrashState.Of(w).Falling.Add(new CrashingUnit
        {
            Unit = u.HandleOf(i), Bp = bp.Index, Army = u.Army[i], StartTick = w.Tick,
            Pos = new Vector3(p.X, y, p.Y), Vel = new Vector3(v.X, 0, v.Y), Heading = u.Heading[i],
            WreckMass = mass > 0.01f ? mass : 0,
        });
    }

    /// <summary>Moves the falling bodies; impacts blast and leave their wreck. Sequential, before DamageSystem.</summary>
    public static void Run(SimWorld w)
    {
        if (!TryGet(w, out var s) || s.Falling.Count == 0) return;
        var t = w.Terrain;
        int n = 0;
        for (int k = 0; k < s.Falling.Count; k++)
        {
            var c = s.Falling[k];
            bool hit = Step(t, ref c.Pos, ref c.Vel, out float surface);
            if (!hit && w.Tick - c.StartTick < MaxFallTicks) { s.Falling[n++] = c; continue; }
            Impact(w, c, new Vector2(c.Pos.X, c.Pos.Z), surface);
        }
        s.Falling.RemoveRange(n, s.Falling.Count - n);
    }

    /// <summary>One tick of a fall (pure: <see cref="Run"/> and the client's crash animation use the same steps):
    /// horizontal drag, gravity × <see cref="GravityFactor"/>, kept on the map and never under the land / water
    /// surface. True when the body reached the surface (pos = the impact point).</summary>
    public static bool Step(Terrain t, ref Vector3 pos, ref Vector3 vel, out float surface)
    {
        const float dt = SimWorld.Dt;
        vel = new Vector3(vel.X * DragPerTick, vel.Y - Ballistics.Gravity * GravityFactor * dt, vel.Z * DragPerTick);
        var ground = t.Clamp(new Vector2(pos.X + vel.X * dt, pos.Z + vel.Z * dt));
        float y = pos.Y + vel.Y * dt;
        surface = t.GetSurfaceHeight(ground);
        pos = new Vector3(ground.X, MathF.Max(y, surface), ground.Y);
        return y <= surface;
    }

    /// <summary>Ticks until a body at pos / vel lands (at most <paramref name="maxTicks"/>, at least 1) and where:
    /// the same steps as <see cref="Run"/>, so a client that starts from a snapshot's <c>CrashView</c> lands exactly
    /// where the sim puts the wreck.</summary>
    public static int FallTicks(Terrain t, Vector3 pos, Vector3 vel, int maxTicks, out Vector3 impact)
    {
        int k = 0;
        while (true)
        {
            k++;
            bool hit = Step(t, ref pos, ref vel, out _);
            if (hit || k >= maxTicks) break;
        }
        impact = pos;
        return k;
    }

    private static void Impact(SimWorld w, in CrashingUnit c, Vector2 at, float surface)
    {
        var bp = w.Blueprints[c.Bp];
        Testing.SimCoverage.Hit(w, Testing.CoverageEvent.AirCrashImpact);
        var x = bp.DeathImpact ?? bp.DeathWeapon;
        if (x != null && x.Damage > 0 && x.Radius > 0)
            DeathWeapons.Fire(w, at, surface, x.Radius, x.Damage, c.Army, c.Bp, x.Mask == LayerMask.None ? ImpactLayers : x.Mask);
        else
            w.Events.Effects.Add(new EffectEvent { Kind = EffectKind.Explosion, Pos = DMath.To3(at, surface), Size = MathF.Max(1f, bp.Radius), Army = c.Army, BlueprintIndex = c.Bp });
        if (c.WreckMass > 0) Systems.ConstructionSystem.SpawnWreck(w, bp, at, c.Heading, c.WreckMass);
    }

    /// <summary>Hash of the falling bodies (determinism checks; 0 when none ever fell).</summary>
    public static ulong Hash(SimWorld w)
    {
        if (!TryGet(w, out var s)) return 0;
        ulong h = 1469598103934665603UL;
        void Mix(ulong v) { h ^= v; h *= 1099511628211UL; }
        foreach (var c in s.Falling)
        {
            Mix((ulong)c.Unit.Index); Mix((ulong)c.StartTick);
            Mix(BitConverter.SingleToUInt32Bits(c.Pos.X)); Mix(BitConverter.SingleToUInt32Bits(c.Pos.Y)); Mix(BitConverter.SingleToUInt32Bits(c.Pos.Z));
        }
        return h;
    }
}
