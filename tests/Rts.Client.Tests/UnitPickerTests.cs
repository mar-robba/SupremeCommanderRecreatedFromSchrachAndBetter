using System.Numerics;
using Raylib_cs;
using Rts.Client.Input;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Tests;

/// <summary>(R1) <see cref="UnitPicker"/> chooses the unit the old rule chose: three calls of raylib's own function per unit, kept here
/// as the reference. The one difference allowed: points behind the camera, which the old rule mirrored onto the screen.</summary>
public class UnitPickerTests
{
    private const int W = 1280, H = 720;
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private static Camera3D Cam(Vector3 from, Vector3 to) => new(from, to, Vector3.UnitY, 45f, CameraProjection.Perspective);

    private static SimSnapshot Crowd(int n, float side, int seed)
    {
        var rnd = new Random(seed);
        var units = new UnitView[n];
        for (int k = 0; k < n; k++)
            units[k] = new UnitView { Index = k, Gen = 1, Bp = rnd.Next(Db.Count), Pos = new Vector3(rnd.NextSingle() * side, rnd.NextSingle() * 6f, rnd.NextSingle() * side) };
        return new SimSnapshot { Tick = 1, UnitCount = n, Units = units, PublishedAt = 1 };
    }

    private static bool Behind(Vector3 p, in Camera3D c) => Vector3.Dot(p - c.Position, Vector3.Normalize(c.Target - c.Position)) <= 1e-3f;

    private static int OldPick(SimSnapshot snap, in Camera3D cam, Vector2 mouse, bool skipBehind)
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
            var sp = Raylib.GetWorldToScreenEx(center, cam, W, H);
            float radiusPx = MathF.Max(10f, Vector2.Distance(sp, Raylib.GetWorldToScreenEx(edge, cam, W, H)));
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
        var rnd = new Random(11);
        int hits = 0;
        for (int i = 0; i < 400; i++)
        {
            var mouse = new Vector2(rnd.NextSingle() * W, rnd.NextSingle() * H);
            if (i % 2 == 0) mouse = Raylib.GetWorldToScreenEx(snap.Units[rnd.Next(snap.UnitCount)].Pos, cam, W, H) + new Vector2(rnd.Next(-12, 13), rnd.Next(-12, 13));
            int want = OldPick(snap, cam, mouse, false);
            // A crowd seen from its edge has units behind the camera only at the closest zoom.
            if (dist < 60f) want = OldPick(snap, cam, mouse, true);
            Assert.Equal(want, picker.Pick(snap, Db, cam, W, H, mouse));
            if (want >= 0) hits++;
        }
        Assert.InRange(hits, 100, 400);
        Assert.Equal(1, picker.Builds);
    }

    [Fact]
    public void AUnitBehindTheCameraIsNoAnswer()
    {
        var snap = Crowd(1, 1f, 1);
        snap.Units[0].Pos = new Vector3(0, 0, 20);
        var cam = Cam(new Vector3(0, 5, 0), new Vector3(0, 4, -10));
        var mirrored = Raylib.GetWorldToScreenEx(snap.Units[0].Pos + new Vector3(0, Db[snap.Units[0].Bp].Visual.Size.Y * 0.5f, 0), cam, W, H);
        Assert.Equal(0, OldPick(snap, cam, mirrored, false)); // the old rule found it, on the wrong side
        Assert.Equal(-1, new UnitPicker().Pick(snap, Db, cam, W, H, mirrored));
    }

    [Fact]
    public void TheFirstUnitWinsATie()
    {
        var snap = Crowd(3, 1f, 1);
        for (int k = 0; k < 3; k++) snap.Units[k] = snap.Units[0];
        var cam = Cam(new Vector3(0, 40, 30), Vector3.Zero);
        var at = Raylib.GetWorldToScreenEx(snap.Units[0].Pos, cam, W, H);
        Assert.Equal(0, new UnitPicker().Pick(snap, Db, cam, W, H, at));
    }

    [Fact]
    public void TheListIsBuiltAgainForANewSnapshotCameraOrWindow()
    {
        var snap = Crowd(50, 40f, 3);
        var cam = Cam(new Vector3(20, 40, 60), new Vector3(20, 0, 20));
        var picker = new UnitPicker();
        void Ask(int builds, int w = W) { picker.Pick(snap, Db, cam, w, H, new Vector2(600, 300)); Assert.Equal(builds, picker.Builds); }
        Ask(1); Ask(1);
        snap.PublishedAt = 2; Ask(2); // a pooled snapshot filled again: same object, same tick while paused
        cam.Position.X += 1; Ask(3);
        Ask(4, 1600);
        Ask(4, 1600);
        snap = Crowd(50, 40f, 4); Ask(5, 1600);
    }
}
