using System.Numerics;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(V5) The per-weapon snapshot views (SnapshotWriter.Weapons.cs): turret yaw / pitch and the shot tick.</summary>
public class WeaponViewTests
{
    [Fact]
    public void YawPitchAndShotTickFollowTheWeapon()
    {
        var sim = CombatWorld.Flat();
        var p = new Vector2(50, 64);
        var mine = TestUtil.Spawn(sim, "uef_t1_tank", 0, p);
        TestUtil.Spawn(sim, "uef_t1_tank", 1, p + new Vector2(0, 12), MathF.PI);
        var snap = new SimSnapshot();
        var shots = new List<int>();
        int last = -1, newShots = 0;
        for (int t = 0; t < 80; t++)
        {
            sim.Step([]);
            SnapshotWriter.Write(sim.World, snap);
            int k = snap.SlotToView[mine.Index];
            ref readonly var wv = ref snap.WeaponOf(k, 0);
            ref readonly var ws = ref sim.World.Units.Weapons[mine.Index * UnitStore.MaxWeapons];
            Assert.Equal(ws.TurretHeading, wv.Yaw);
            Assert.Equal(ws.TurretPitch, wv.Pitch);
            Assert.True(wv.ShotTick <= snap.Tick);
            if (wv.ShotTick >= 0 && wv.ShotTick != last)
            {
                Assert.True(wv.ShotTick > last, "the shot tick only grows");
                newShots++;
                last = wv.ShotTick;
                shots.Add(wv.ShotTick);
            }
        }
        Assert.True(newShots >= 2, $"the tank fired {newShots} times in 8 s");
        // The enemy is straight ahead (+z): the turret turned towards it.
        int kk = snap.SlotToView[mine.Index];
        Assert.InRange(MathF.Abs(Core.DMath.AngleDiff(snap.WeaponOf(kk, 0).Yaw, MathF.PI / 2)), 0f, 0.3f);
        // Between two shots the tick stays the same (one value per shot).
        for (int j = 1; j < shots.Count; j++) Assert.True(shots[j] - shots[j - 1] >= 2);
    }
}
