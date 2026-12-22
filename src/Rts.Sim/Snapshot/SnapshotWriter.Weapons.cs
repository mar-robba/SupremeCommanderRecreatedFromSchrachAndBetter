using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

public static partial class SnapshotWriter
{
    /// <summary>Seconds per sim tick (the weapon cooldown counts down by this each tick).</summary>
    private const float TickSeconds = 0.1f;

    /// <summary>(V5) The weapons of unit slot <paramref name="i"/> into the block of view index <paramref name="k"/>:
    /// turret yaw and pitch, whether it holds a target, and the shot tick. WeaponSystem lowers the cooldown by a tick each tick (never below
    /// -1 tick) and adds the period on a shot, so a cooldown above zero tells how many ticks ago the last shot was.</summary>
    private static void WriteWeapons(SimWorld w, SimSnapshot s, int k, int i, UnitBlueprint bp)
    {
        int n = Math.Min(bp.Weapons.Length, UnitStore.MaxWeapons);
        Ensure(ref s.Weapons, (k + 1) * UnitStore.MaxWeapons);
        var ws = w.Units.Weapons;
        for (int wi = 0; wi < n; wi++)
        {
            ref readonly var st = ref ws[i * UnitStore.MaxWeapons + wi];
            ref var v = ref s.Weapons[k * UnitStore.MaxWeapons + wi];
            v.Yaw = st.TurretHeading;
            v.Pitch = st.TurretPitch;
            v.Engaged = st.HasGroundTarget || w.Units.IsActive(st.Target); // the test WeaponSystem aims by
            float rof = bp.Weapons[wi].RateOfFire;
            float period = rof > 0 ? 1f / rof : 1e6f; // as CombatCatalog
            v.ShotTick = st.Cooldown > 1e-4f ? w.Tick - (int)MathF.Floor((period - st.Cooldown) / TickSeconds + 0.5f) : -1;
        }
    }
}
