using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(R3) <see cref="PoseTable"/> on snapshots made by hand: a crowd of every blueprint that wanders over hills.</summary>
public class PoseTableTests
{
    private const int Slots = 4096;
    internal static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
    internal static readonly Terrain Hills = PoseRulesTests.MakeHills();
    private static readonly Terrain Flat = new(128, 128, Enumerable.Repeat(10f, 129 * 129).ToArray(), 0f, [], [new Vector2(20, 20), new Vector2(100, 100)], 1);

    /// <summary>Every other slot, so that slot and place in the snapshot differ.</summary>
    internal static SimSnapshot Crowd(int tick, int n, Terrain terrain, int seed = 3)
    {
        var s = new SimSnapshot { Tick = tick, SlotToView = new int[Slots], Units = new UnitView[n], Weapons = new WeaponView[n * UnitStore.MaxWeapons], UnitCount = n };
        Array.Fill(s.SlotToView, -1);
        for (int k = 0; k < n; k++)
        {
            var rng = new Random(seed * 100_003 + k);
            var bp = Db[k % Db.Count];
            float speed = bp.IsStructure ? 0 : rng.NextSingle() * 1.5f, spin = bp.IsStructure ? 0 : rng.NextSingle() * 0.5f - 0.25f, h = rng.NextSingle() * 6 + tick * spin;
            var p = new Vector2(20 + rng.NextSingle() * 80, 20 + rng.NextSingle() * 80) + new Vector2(MathF.Cos(k), MathF.Sin(k)) * speed * tick;
            float y = terrain.GetHeight(p.X, p.Y) + (PoseRules.IsAir(bp) ? 5 + MathF.Sin(tick * 0.8f + k) : 0);
            s.Units[k] = new UnitView
            {
                Index = k * 2, Gen = 1, Bp = bp.Index, Army = k % 3, Pos = new Vector3(p.X, y, p.Y), Heading = DMath.WrapAngle(h),
                TurretHeading = DMath.WrapAngle(k + tick * 0.7f), HealthFrac = 0.75f, BuildFrac = 0.5f, Flags = k % 10 == 0 ? UnitFlags.UnderConstruction : 0,
            };
            s.SlotToView[k * 2] = k;
        }
        return s;
    }

    private static Matrix4x4 Body(PoseTable t, in UnitView v, float part, float time)
    {
        var kind = PoseRules.KindOf(Db[v.Bp]);
        var row = t.At(v.Index, part);
        var place = row.Position + new Vector3(0, PoseRules.Bob(kind, time, v.Index), 0);
        return kind == PoseKind.Naval ? PoseRules.Body(place, t.HeadingAt(v.Index, part), PoseRules.Rock(t.HeadingAt(v.Index, part), time, v.Index)) : PoseRules.Body(place, row.Rotation);
    }

    private static PoseRulesTests.OldPose Old(in UnitView v, SimSnapshot prev, float part, float time, Terrain terrain)
    {
        Assert.True(prev.TryGetUnit(v.Index, v.Gen, out var pv));
        float turn = DMath.AngleDiff(pv.Heading, v.Heading);
        UnitBlueprint bp = Db[v.Bp];
        Vector3 place = SnapshotInterpolator.LerpPos(pv.Pos, v.Pos, part);
        if (Rts.Sim.Naval.WalkingShips.IsWalkingShip(bp)) // (R5) in the table it stands on its legs, which gl added when it drew
            place.Y = UnitRenderer.WalkingShipY(place.Y, terrain.GetHeight(place.X, place.Z), -UnitRenderer.WalkDraft * bp.Visual.Size.Y, bp.Visual.Size.Y);
        return PoseRulesTests.Old(bp, v.Index, place, pv.Heading + turn * part,
            pv.TurretHeading + DMath.AngleDiff(pv.TurretHeading, v.TurretHeading) * part, turn, UnitRenderer.AnimOn ? (pv.Pos, v.Pos) : null, time, terrain);
    }

    /// <summary>At the instant of a tick the table and the code before it agree, on hills and for every blueprint; the next tick starts there.</summary>
    [Fact]
    public void AtATickEveryUnitStandsAsBefore()
    {
        using var table = new PoseTable(Db, Hills);
        SimSnapshot? prev = null;
        for (int tick = 0; tick < 5; tick++)
        {
            var cur = Crowd(tick, 1500, Hills);
            table.Build(cur, prev);
            for (int k = 0; prev != null && k < cur.UnitCount; k++)
            {
                ref var v = ref cur.Units[k];
                var old = Old(v, prev, 1, 7.3f, Hills);
                var body = Body(table, v, 1, 7.3f);
                PoseRulesTests.Same(old.Body, body, $"tick {tick}, {Db[v.Bp].Id}, body");
                PoseRulesTests.Same(old.Turret, PoseRules.Turret(body, table.At(v.Index, 1).TurretYaw), $"tick {tick}, {Db[v.Bp].Id}, turret");
                Assert.Equal(table.Before[v.Index].Position, table.At(v.Index, 0).Position);
            }
            prev = cur;
        }
    }

    /// <summary>Between two ticks, on flat ground, nothing but an aircraft's bank and pitch may differ from the code before.</summary>
    [Fact]
    public void BetweenTicksOnFlatGroundNothingMoves()
    {
        using var table = new PoseTable(Db, Flat);
        var (a, b) = (Crowd(1, 1500, Flat), Crowd(2, 1500, Flat));
        table.Build(a, null);
        table.Build(b, a);
        foreach (float part in new[] { 0.1f, 0.25f, 0.5f, 0.8f })
            for (int k = 0; k < b.UnitCount; k++)
            {
                ref var v = ref b.Units[k];
                var old = Old(v, a, part, 3.1f, Flat);
                var place = table.PlaceAt(v.Index, part);
                Assert.Equal(place, table.At(v.Index, part).Position);
                if (PoseRules.IsAir(Db[v.Bp])) { Assert.True((place + new Vector3(0, PoseRules.Bob(PoseKind.Air, 3.1f, v.Index), 0) - old.Body.Translation).Length() < 0.001f); continue; }
                var body = Body(table, v, part, 3.1f);
                PoseRulesTests.Same(old.Body, body, $"{part}: {Db[v.Bp].Id}, body");
                PoseRulesTests.Same(old.Turret, PoseRules.Turret(body, table.At(v.Index, part).TurretYaw), $"{part}: {Db[v.Bp].Id}, turret");
            }
    }

    [Fact]
    public void ATurretThatPassesHalfATurnGoesOnAndDoesNotTurnBack()
    {
        using var table = new PoseTable(Db, Flat);
        SimSnapshot? prev = null;
        for (int tick = 0; tick < 40; tick++)
        {
            var cur = Crowd(tick, 3, Flat);
            table.Build(cur, prev);
            if (tick > 0) Assert.InRange(table.Now[2].TurretYaw - table.Before[2].TurretYaw, 0.699f, 0.701f);
            prev = cur;
        }
        Assert.True(table.Now[2].TurretYaw > 20);
    }

    [Fact]
    public void ANewUnitAReusedSlotAndATeleportSnap()
    {
        using var table = new PoseTable(Db, Flat);
        var (a, b) = (Crowd(1, 60, Flat), Crowd(2, 60, Flat));
        a.SlotToView[2] = -1;                       // new
        b.Units[2].Gen = 2;                         // another unit in the slot
        b.Units[3].Pos += new Vector3(25, 0, 0);    // teleported
        table.Build(a, null);
        Assert.All(a.Units, v => Assert.Equal(UnitRow.NoPreviousPose, table.Now[v.Index].Flags));
        table.Build(b, a);
        for (int k = 0; k < 60; k++)
        {
            ref var v = ref b.Units[k];
            Assert.Equal(k is 1 or 2 or 3 ? UnitRow.NoPreviousPose : 0, table.Now[v.Index].Flags);
            if (k is not (1 or 2 or 3)) continue;
            Assert.Equal(v.Pos, table.PlaceAt(v.Index, 0.3f));
            Assert.Equal(v.Heading, table.HeadingAt(v.Index, 0.3f));
            Assert.Equal(v.TurretHeading, table.At(v.Index, 0.3f).TurretYaw);
        }
    }

    [Fact]
    public void TheRowHoldsWhatTheSnapshotSays()
    {
        using var table = new PoseTable(Db, Flat);
        var a = Crowd(1, 60, Flat);
        a.Units[5].HealthFrac = 0.25f;
        for (int i = 0; i < a.Weapons.Length; i++) a.Weapons[i].Pitch = 0.4f;
        table.Build(a, null);
        var row = table.Now[10];
        Assert.Equal((0.75f, 1f, 1f), (row.Damage, row.Built, row.Scale));
        Assert.Equal(0.5f, table.Now[0].Built); // under construction
        Assert.Equal(((uint)a.Units[5].Bp, (uint)a.Units[5].Army), (row.ModelAndArmy & 0xFFFF, row.ModelAndArmy >> 16));
        Assert.All(a.Units, v => Assert.Equal(Db[v.Bp].Weapons.Length > 0 ? 0.4f : 0, table.Now[v.Index].TurretPitch));
    }

    /// <summary>The number of threads changes no bit, and a table that was not asked at every tick catches up from the snapshots alone.</summary>
    [Fact]
    public void ThreadsAndAMissedTickChangeNothing()
    {
        using var alone = new PoseTable(Db, Hills, 0);
        using var many = new PoseTable(Db, Hills, 4);
        using var late = new PoseTable(Db, Hills, 2);
        var s = Enumerable.Range(0, 5).Select(t => Crowd(t, 2000, Hills)).ToArray();
        for (int t = 0; t < 5; t++)
        {
            alone.Build(s[t], t > 0 ? s[t - 1] : null);
            many.Build(s[t], t > 0 ? s[t - 1] : null);
            Assert.True(MemoryMarshal.AsBytes(alone.Now).SequenceEqual(MemoryMarshal.AsBytes(many.Now)));
            Assert.True(MemoryMarshal.AsBytes(alone.Before).SequenceEqual(MemoryMarshal.AsBytes(many.Before)));
        }
        late.Build(s[0], null);
        s[0].Tick = 3; // the pool gives the same object back with another tick
        Array.Copy(s[3].Units, s[0].Units, 2000);
        late.Build(s[4], s[0]);
        for (int k = 0; k < 2000; k++)
        {
            Assert.Equal(alone.Before[k * 2].Position, late.Before[k * 2].Position);
            Assert.Equal(alone.Now[k * 2].Rotation, late.Now[k * 2].Rotation);
        }
    }

    [Fact]
    public void ATickAllocatesNothing()
    {
        using var table = new PoseTable(Db, Hills);
        var (a, b) = (Crowd(1, 2000, Hills), Crowd(2, 2000, Hills));
        void Pass() { table.Build(b, a); table.Build(a, b); }
        table.Build(a, null);
        Pass();
        Assert.Equal(0, Allocations.Of(Pass));
    }
}
