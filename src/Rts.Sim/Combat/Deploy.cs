using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>
/// (U1) Deploying units (<see cref="UnitBlueprint.Deploy"/>: Demolisher, Trebuchet, Scathis). Called from the parallel
/// MovementSystem pass for units with a Deploy block; writes only the unit's own slot (UnitStore.Deploy, Flags).
/// <list type="bullet">
/// <item>No move goal: Packed → Deploying (Time s) → Deployed (<see cref="UnitFlags.Deployed"/>, the snapshot flag).</item>
/// <item>A move goal: a deployed or deploying unit packs first (Packing, the time it had deployed so far) and holds
///   still; only Packed moves. A move order during Packing keeps packing; a stop during Packing deploys again.</item>
/// </list>
/// Weapons with RequiresDeploy (WeaponInfo.RequiresDeploy) fire only while Deployed (WeaponSystem).
/// </summary>
public static class Deploy
{
    /// <summary>Advances unit i's deploy state by one tick. Returns true when the unit must hold still this tick.</summary>
    public static bool Step(SimWorld w, int i, UnitBlueprint bp)
    {
        var u = w.Units;
        ref var d = ref u.Deploy[i];
        float time = bp.Deploy!.Time;
        const float dt = SimWorld.Dt;
        bool wantsMove = u.Move[i].HasGoal;
        switch (d.Phase)
        {
            case DeployPhase.Packed:
                if (wantsMove) return false;
                d.Phase = DeployPhase.Deploying;
                d.Timer = time;
                break;
            case DeployPhase.Deployed:
                if (!wantsMove) break;
                d.Phase = DeployPhase.Packing;
                d.Timer = time;
                u.Flags[i] &= ~UnitFlags.Deployed;
                break;
            case DeployPhase.Deploying:
                if (wantsMove) { d.Phase = DeployPhase.Packing; d.Timer = time - d.Timer; break; }
                break;
            case DeployPhase.Packing:
                if (!wantsMove) { d.Phase = DeployPhase.Deploying; d.Timer = time - d.Timer; break; }
                break;
        }
        if (d.Phase is DeployPhase.Deploying or DeployPhase.Packing)
        {
            d.Timer -= dt;
            if (d.Timer <= 1e-4f)
            {
                d.Timer = 0;
                if (d.Phase == DeployPhase.Deploying) { d.Phase = DeployPhase.Deployed; u.Flags[i] |= UnitFlags.Deployed; Testing.SimCoverage.Hit(w, Testing.CoverageEvent.UnitDeployed); }
                else { d.Phase = DeployPhase.Packed; return false; }
            }
        }
        u.Move[i].Velocity = System.Numerics.Vector2.Zero;
        return true;
    }

    /// <summary>True when unit i may fire its RequiresDeploy weapons.</summary>
    public static bool IsDeployed(UnitStore u, int i) => (u.Flags[i] & UnitFlags.Deployed) != 0;
}
