using System.Numerics;
using Rts.Platform;
using Rts.Client.Input;
using Rts.Client.Rendering;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(R1) <see cref="UnitPicker"/> chooses the unit the old rule chose: three calls of raylib's own function per unit, kept here
/// as the reference. The one difference allowed: points behind the camera, which the old rule mirrored onto the screen.
/// (R3) Between two ticks the old rule is asked about the places that are drawn. Box and type selection the same way.</summary>
public class UnitPickerTests
{
    private const int W = 1280, H = 720;
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private static Camera3 Cam(Vector3 from, Vector3 to) => new(from, to, Vector3.UnitY, 45f, Projection.Perspective);

    private static SimSnapshot Crowd(int n, float side, int seed)
    {
        var rnd = new Random(seed);
        var units = new UnitView[n];
        for (int k = 0; k < n; k++)
            units[k] = new UnitView { Index = k, Gen = 1, Bp = rnd.Next(Db.Count), Pos = new Vector3(rnd.NextSingle() * side, rnd.NextSingle() * 6f, rnd.NextSingle() * side) };
        return new SimSnapshot { Tick = 1, UnitCount = n, Units = units, SlotToView = Enumerable.Range(0, n).ToArray(), Weapons = new WeaponView[n * UnitStore.MaxWeapons], PublishedAt = 1 };
    }

    private static PoseTable Table(SimSnapshot cur, SimSnapshot? prev = null)
    {
        var table = new PoseTable(Db, null, 1);
        table.Build(cur, prev);
        return table;
    }

    private static int PickAtTick(UnitPicker picker, SimSnapshot snap, in Camera3 cam, int w, Vector2 mouse)
    {
        using var table = Table(snap);
        return picker.Pick(snap, Db, table, 1, cam, w, H, mouse);
    }

    /// <summary>The next tick: every unit has gone up to 2.5 units, one in 16 has teleported, one in 16 is new (a slot used again).</summary>
    private static SimSnapshot Next(SimSnapshot prev, int seed)
    {
        var rnd = new Random(seed);
        var units = prev.Units.AsSpan(0, prev.UnitCount).ToArray();
        for (int k = 0; k < units.Length; k++)
        {
            (float sin, float cos) = MathF.SinCos(rnd.NextSingle() * MathF.Tau);
            float way = k % 16 == 5 ? SnapshotInterpolator.SnapDistance + 5 : k % 3 == 0 ? 0 : rnd.NextSingle() * 2.5f;
            units[k].Pos += new Vector3(cos * way, 0, sin * way);
            if (k % 16 == 9) units[k].Gen++;
        }
        return new SimSnapshot { Tick = prev.Tick + 1, UnitCount = units.Length, Units = units, SlotToView = prev.SlotToView, Weapons = prev.Weapons, PublishedAt = prev.PublishedAt + 1 };
    }

    /// <summary>A snapshot whose units stand where they are drawn at a part of the tick: what the old rules are asked about.</summary>
    private static SimSnapshot Drawn(SimSnapshot prev, SimSnapshot cur, float alpha)
    {
        var units = cur.Units.AsSpan(0, cur.UnitCount).ToArray();
        for (int k = 0; k < units.Length; k++)
            if (prev.Units[k].Gen == units[k].Gen) units[k].Pos = SnapshotInterpolator.LerpPos(prev.Units[k].Pos, units[k].Pos, alpha);
        return new SimSnapshot { Tick = cur.Tick, UnitCount = units.Length, Units = units };
    }

    private static bool Behind(Vector3 p, in Camera3 c) => Vector3.Dot(p - c.Position, Vector3.Normalize(c.Target - c.Position)) <= 1e-3f;

    private static int OldPick(SimSnapshot snap, in Camera3 cam, Vector2 mouse, bool skipBehind)
    {
        float best = float.MaxValue;
        int result = -1;
        for (int k = 0; k < snap.UnitCount; k++)
        {
            ref var v = ref snap.Units[k];
            var bp = Db[v.Bp];
            var center = v.Pos + new Vector3(0, bp.Visual.Size.Y * 0.5f, 0);
            var edge = center + new Vector3(MathF.Max(bp.Radius, bp.Visual.Size.X * 0.5f), 0, 0);
            if (skipBehind && (Behind(center, cam) || Behind(edge, cam))) continue;
            var sp = Draw3D.WorldToScreenEx(center, cam, W, H);
            float radiusPx = MathF.Max(10f, Vector2.Distance(sp, Draw3D.WorldToScreenEx(edge, cam, W, H)));
            float d = Vector2.Distance(sp, mouse);
            if (d < radiusPx && d < best) { best = d; result = k; }
        }
        return result;
    }

    [Theory]
    [InlineData(40f)]
    [InlineData(110f)]
    [InlineData(400f)]
    public void ChoosesTheUnitTheOldRuleChose(float dist)
    {
        var snap = Crowd(600, 120f, 7);
        var mid = new Vector3(60, 0, 60);
        var cam = Cam(mid + Vector3.Normalize(new Vector3(0, 1.2f, 1)) * dist, mid);
        var picker = new UnitPicker();
        using var table = Table(snap);
        var rnd = new Random(11);
        int hits = 0;
        for (int i = 0; i < 400; i++)
        {
            var mouse = new Vector2(rnd.NextSingle() * W, rnd.NextSingle() * H);
            if (i % 2 == 0) mouse = Draw3D.WorldToScreenEx(snap.Units[rnd.Next(snap.UnitCount)].Pos, cam, W, H) + new Vector2(rnd.Next(-12, 13), rnd.Next(-12, 13));
            int want = OldPick(snap, cam, mouse, false);
            // A crowd seen from its edge has units behind the camera only at the closest zoom.
            if (dist < 60f) want = OldPick(snap, cam, mouse, true);
            Assert.Equal(want, picker.Pick(snap, Db, table, 1, cam, W, H, mouse));
            if (want >= 0) hits++;
        }
        Assert.InRange(hits, 100, 400);
        Assert.Equal(1, picker.Builds);
    }

    [Theory]
    [InlineData(25f, 0f)]
    [InlineData(40f, 0.7f)]
    [InlineData(110f, 0f)]
    [InlineData(110f, 2.2f)]
    [InlineData(400f, 0.7f)]
    public void AClickFallsOnTheUnitWhereItIsDrawn(float dist, float yaw)
    {
        var prev = Crowd(600, 120f, 7);
        var cur = Next(prev, 8);
        using var table = Table(cur, prev);
        var mid = new Vector3(60, 0, 60);
        var cam = Cam(mid + Vector3.Normalize(new Vector3(MathF.Sin(yaw), 1.2f, MathF.Cos(yaw))) * dist, mid);
        var picker = new UnitPicker();
        var rnd = new Random(11);
        int hits = 0, notAsAtTheTick = 0;
        float[] alphas = [0, 0.1f, 0.35f, 0.5f, 0.8f, 1];
        foreach (float alpha in alphas)
        {
            var drawn = Drawn(prev, cur, alpha);
            for (int i = 0; i < 400; i++)
            {
                var mouse = Draw3D.WorldToScreenEx(drawn.Units[rnd.Next(drawn.UnitCount)].Pos, cam, W, H) + new Vector2(rnd.Next(-20, 21), rnd.Next(-20, 21));
                int want = OldPick(drawn, cam, mouse, true);
                Assert.Equal(want, picker.Pick(cur, Db, table, alpha, cam, W, H, mouse));
                if (want >= 0) hits++;
                if (want != OldPick(cur, cam, mouse, true)) notAsAtTheTick++;
            }
        }
        Assert.True(hits > 600, $"{hits} hits");
        Assert.True(notAsAtTheTick > (dist < 200 ? 100 : 1), $"the drawn place decided {notAsAtTheTick} times"); // else the test proves nothing
        Assert.Equal(1, picker.Builds); // no list for a part of the tick
        // The mouse is always beside a unit here. Close by, a big unit fills the screen and is judged almost always.
        Assert.True(picker.Judged < 2400 * 600 / (dist < 100 ? 6 : 12), $"{picker.Judged} units judged for 2,400 questions");
    }

    [Theory]
    [InlineData(40f)]
    [InlineData(110f)]
    public void ABoxAndATypeTakeTheUnitsTheOldLoopsTook(float dist)
    {
        var prev = Crowd(600, 120f, 7);
        for (int k = 0; k < 600; k++) prev.Units[k].Army = k % 3;
        var cur = Next(prev, 8);
        using var table = Table(cur, prev);
        var mid = new Vector3(60, 0, 60);
        var cam = Cam(mid + Vector3.Normalize(new Vector3(0, 1.2f, 1)) * dist, mid);
        var rnd = new Random(5);
        int most = 0, onlyStructures = 0;
        for (int i = 0; i < 60; i++)
        {
            float alpha = rnd.NextSingle();
            var drawn = Drawn(prev, cur, alpha);
            var ask = new ScreenSelection(cur, table, alpha, OrderOverlay.ScreenProjector.From(cam, W, H));
            var before = new List<UnitHandle>();
            for (int n = rnd.Next(4); n > 0; n--) { int k = rnd.Next(600); if (!before.Contains(new(k, cur.Units[k].Gen))) before.Add(new(k, cur.Units[k].Gen)); }
            var box = new RectF(rnd.Next(W), rnd.Next(H), rnd.Next(i % 2 == 0 ? 60 : 500), rnd.Next(i % 2 == 0 ? 60 : 400));
            List<UnitHandle> want = [.. before], got = [.. before];
            OldBox(drawn, cam, box, want);
            ask.AddBox(got, box, Db, a => a != 1);
            Assert.Equal(want, got);
            most = Math.Max(most, got.Count - before.Count);
            if (got.Count > before.Count && Db[cur.Units[got[^1].Index].Bp].IsStructure) onlyStructures++;

            var type = cur.Units[rnd.Next(600)];
            want = [.. before]; got = [.. before];
            OldType(drawn, cam, type.Bp, type.Army, want);
            ask.AddType(got, type.Bp, type.Army);
            Assert.Equal(want, got);
        }
        Assert.True(most >= 10 && onlyStructures > 0, $"{most} units in a box, {onlyStructures} boxes of structures");
    }

    private static void OldBox(SimSnapshot snap, in Camera3 cam, RectF r, List<UnitHandle> selected)
    {
        bool anyMobile = false;
        var picked = new List<(UnitHandle h, bool mobile)>();
        for (int k = 0; k < snap.UnitCount; k++)
        {
            ref var v = ref snap.Units[k];
            if (v.Army == 1 || Behind(v.Pos, cam)) continue;
            if (!RectF.Contains(Draw3D.WorldToScreenEx(v.Pos, cam, W, H), r)) continue;
            bool mobile = Db[v.Bp].IsMobile;
            anyMobile |= mobile;
            picked.Add((new UnitHandle(v.Index, v.Gen), mobile));
        }
        foreach (var (h, mobile) in picked)
            if ((mobile || !anyMobile) && !selected.Contains(h)) selected.Add(h);
    }

    private static void OldType(SimSnapshot snap, in Camera3 cam, int bp, int army, List<UnitHandle> selected)
    {
        for (int k = 0; k < snap.UnitCount; k++)
        {
            ref var u = ref snap.Units[k];
            if (u.Army != army || u.Bp != bp || Behind(u.Pos, cam)) continue;
            var sp = Draw3D.WorldToScreenEx(u.Pos, cam, W, H);
            if (sp.X < 0 || sp.Y < 0 || sp.X > W || sp.Y > H) continue;
            var uh = new UnitHandle(u.Index, u.Gen);
            if (!selected.Contains(uh)) selected.Add(uh);
        }
    }

    [Fact]
    public void AUnitBehindTheCameraIsNoAnswer()
    {
        var snap = Crowd(1, 1f, 1);
        snap.Units[0].Pos = new Vector3(0, 0, 20);
        var cam = Cam(new Vector3(0, 5, 0), new Vector3(0, 4, -10));
        var mirrored = Draw3D.WorldToScreenEx(snap.Units[0].Pos + new Vector3(0, Db[snap.Units[0].Bp].Visual.Size.Y * 0.5f, 0), cam, W, H);
        Assert.Equal(0, OldPick(snap, cam, mirrored, false)); // the old rule found it, on the wrong side
        Assert.Equal(-1, PickAtTick(new UnitPicker(), snap, cam, W, mirrored));
    }

    [Fact]
    public void TheFirstUnitWinsATie()
    {
        var snap = Crowd(3, 1f, 1);
        for (int k = 0; k < 3; k++) snap.Units[k] = snap.Units[0];
        var cam = Cam(new Vector3(0, 40, 30), Vector3.Zero);
        var at = Draw3D.WorldToScreenEx(snap.Units[0].Pos, cam, W, H);
        Assert.Equal(0, PickAtTick(new UnitPicker(), snap, cam, W, at));
    }

    [Fact]
    public void TheListIsBuiltAgainForANewSnapshotCameraOrWindow()
    {
        var snap = Crowd(50, 40f, 3);
        var cam = Cam(new Vector3(20, 40, 60), new Vector3(20, 0, 20));
        var picker = new UnitPicker();
        void Ask(int builds, int w = W) { PickAtTick(picker, snap, cam, w, new Vector2(600, 300)); Assert.Equal(builds, picker.Builds); }
        Ask(1); Ask(1);
        snap.PublishedAt = 2; Ask(2); // a pooled snapshot filled again: same object, same tick while paused
        cam.Position.X += 1; Ask(3);
        Ask(4, 1600);
        Ask(4, 1600);
        snap = Crowd(50, 40f, 4); Ask(5, 1600);
    }
}
