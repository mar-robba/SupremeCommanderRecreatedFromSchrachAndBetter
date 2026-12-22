using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(Track C, G1) The neutral signals a CAD model is animated by, and the game as their source (MotionSignals.cs,
/// GameSignals.cs; rendering.md "CAD models").</summary>
public class CadSignalTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
    private static int Bp => Enumerable.Range(0, Db.Count).First(i => Db[i].IsMobile && Db[i].Weapons.Length >= 2);

    private static SimSnapshot Snap(int tick, Vector3 pos, float heading, float hp, params WeaponView[] weapons)
    {
        var s = new SimSnapshot { Tick = tick, UnitCount = 2, SlotToView = Enumerable.Repeat(-1, 16).ToArray() };
        // the unit is view 1 of this snapshot, view 0 of an odd one: a view index is not a slot
        int k = tick % 2 == 0 ? 1 : 0;
        s.Units = new UnitView[2];
        s.Units[1 - k] = new UnitView { Index = 3, Gen = 1, Bp = Bp };
        s.Units[k] = new UnitView { Index = 9, Gen = 4, Bp = Bp, Pos = pos, Heading = heading, HealthFrac = hp };
        s.SlotToView[3] = 1 - k;
        s.SlotToView[9] = k;
        s.Weapons = new WeaponView[2 * UnitStore.MaxWeapons];
        weapons.CopyTo(s.Weapons, k * UnitStore.MaxWeapons);
        return s;
    }

    /// <summary>What UnitRenderer.Cad.cs gave the animator before G1 (CadSpeed, CadWeapons), kept here as the reference.</summary>
    private static (float Speed, AimChannel[] Weapons) Before(SimSnapshot? prev, SimSnapshot cur, int k, float tick, Func<int, int, int, int, CadShot>? shots)
    {
        var v = cur.Units[k];
        float speed = 0;
        if (prev != null && prev.Tick < cur.Tick && prev.TryGetUnit(v.Index, v.Gen, out var p))
            speed = new Vector2(v.Pos.X - p.Pos.X, v.Pos.Z - p.Pos.Z).Length() / ((cur.Tick - prev.Tick) * UnitRig.TickSeconds);
        int n = Math.Min(Db[v.Bp].Weapons.Length, UnitStore.MaxWeapons);
        int was = prev != null && prev.TryGetUnit(v.Index, v.Gen, out _) ? prev.SlotToView[v.Index] : -1;
        float alpha = was >= 0 ? tick - prev!.Tick : 1;
        var into = new AimChannel[n];
        for (int w = 0; w < n; w++)
        {
            var c = cur.WeaponOf(k, w);
            float yaw = c.Yaw, pitch = c.Pitch;
            if (was >= 0)
            {
                var q = prev!.WeaponOf(was, w);
                yaw = q.Yaw + DMath.AngleDiff(q.Yaw, c.Yaw) * alpha;
                pitch = q.Pitch + (c.Pitch - q.Pitch) * alpha;
            }
            into[w] = new AimChannel(yaw, pitch, c.Engaged, shots?.Invoke(v.Index, v.Gen, w, c.ShotTick) ?? default);
        }
        return (speed, into);
    }

    [Theory]
    [InlineData(false, 11f)]  // no older snapshot
    [InlineData(true, 10f)]
    [InlineData(true, 10.35f)]
    [InlineData(true, 11f)]
    public void TheGameGivesTheAnimatorTheValuesItGotBefore(bool hasPrev, float tick)
    {
        var prev = hasPrev ? Snap(10, new(40, 3, 50), 3.0f, 1f, new WeaponView { Yaw = 3.1f, Pitch = 0.1f }, new WeaponView { Yaw = -1, Pitch = 0 }) : null;
        var cur = Snap(11, new(40.3f, 3.2f, 50.4f), -3.1f, 0.4f, new WeaponView { Yaw = -3.0f, Pitch = 0.3f, Engaged = true, ShotTick = 11 }, new WeaponView { Yaw = -1.2f, Pitch = 0.05f });
        CadShot Shots(int index, int gen, int weapon, int shot) => new(shot, index + gen + weapon, 1);
        var unit = Matrix4x4.CreateTranslation(1, 2, 3);
        var s = GameSignals.Of(prev, cur, 0, tick, Db, unit, Shots);
        var (speed, weapons) = Before(prev, cur, 0, tick, Shots);
        Assert.Equal(speed, s.Speed);
        Assert.Equal(weapons, s.Aims.ToArray());
        Assert.Equal(MathF.Min(1, speed / MathF.Max(1, Db[Bp].Movement.MaxSpeed)), s.SpeedShare);
        Assert.Equal(unit, s.Unit);
        Assert.Equal(0.4f, s.Health);
        Assert.True(s.Alive && s.Engaged);
        // the heading goes the short way over ±π, in a tenth of a second
        Assert.Equal(hasPrev ? (2 * MathF.PI - 6.1f) / 0.1f : 0, s.Turn, 1e-2f);
        if (hasPrev) Assert.InRange(s.Speed, 4.99f, 5.01f); // 0.5 units in a tick; the climb does not count
    }

    [Fact]
    public void AnotherUnitInTheSameSlotIsNotTheOneBefore()
    {
        var prev = Snap(10, new(40, 3, 50), 0, 1f, new WeaponView { Yaw = 1 });
        prev.Units[1].Gen = 3;
        var cur = Snap(11, new(80, 3, 50), 1, 0f, new WeaponView { Yaw = 2 });
        var s = GameSignals.Of(prev, cur, 0, 10.5f, Db, Matrix4x4.Identity, null);
        Assert.Equal((0f, 0f, 2f, false), (s.Speed, s.Turn, s.Aims[0].Yaw, s.Alive));
        Assert.Equal(default, s.Aims[0].Shot);
    }

    [Fact]
    public void SignalsAreAPlainValue()
    {
        var a = MotionSignals.Still(Matrix4x4.Identity);
        Assert.True(a.Alive && a.Health == 1 && a.Aims.Length == 0 && !a.Engaged);
        var b = a.With([new AimChannel(1, 2, false), new AimChannel(3, 4, true)]);
        Assert.Equal((0, 2, true), (a.Aims.Length, b.Aims.Length, b.Engaged));
        var c = b;
        c.SetAims(1)[0] = default;
        Assert.Equal((2, 1f), (b.Aims.Length, b.Aims[0].Yaw)); // a copy has its own channels
        Assert.Equal(MotionSignals.MaxAims, a.With(new AimChannel[9]).Aims.Length);
    }
}
