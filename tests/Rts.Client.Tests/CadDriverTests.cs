using System.Numerics;
using Rts.Client.Rendering.Cad;

namespace Rts.Client.Tests;

/// <summary>(Track C, C4) The aim solver, the manifest's drivers and layer L1 of the animator on the owner's tank
/// (CadDrivers.cs, CadAnimator.cs; rendering.md "CAD models"). Unit at heading 0 looks along world +x, its left is −z.</summary>
public class CadDriverTests
{
    private const float Deg = MathF.PI / 180f;
    private const string Yaw0 = "torretta/brandeggio", Pitch0 = "torretta/elevazione", Launcher = "torretta/lanciamissili/elevazione",
        RoofYaw = "torretta/remota/brandeggio", RoofPitch = "torretta/remota/elevazione", LeftYaw = "remota_sinistra/brandeggio",
        RightYaw = "remota_destra/brandeggio", Pod = "torretta/sensore/pod/brandeggio";

    private static readonly Lazy<CadPose> Tank = new(() => new CadPose(CadAsset.Load("carro_hover"), 0.22f));

    private readonly CadAnimator _an = new();
    private readonly CadPose _pose = Tank.Value;
    private readonly Matrix4x4[] _world = new Matrix4x4[Tank.Value.Asset.Nodes.Length];

    private static int N(string joint) => Tank.Value.Asset.NodeIndex(joint);

    /// <summary>The matrix AddUnit draws a unit with (rows left, up, ahead, position).</summary>
    private static Matrix4x4 Unit(float headingDeg = 0, Vector3? upward = null)
    {
        var up = Vector3.Normalize(upward ?? Vector3.UnitY);
        var fwd = new Vector3(MathF.Cos(headingDeg * Deg), 0, MathF.Sin(headingDeg * Deg));
        var z = Vector3.Normalize(fwd - up * Vector3.Dot(fwd, up));
        var x = Vector3.Cross(up, z);
        return new Matrix4x4(x.X, x.Y, x.Z, 0, up.X, up.Y, up.Z, 0, z.X, z.Y, z.Z, 0, 40, 3, 50, 1);
    }

    /// <summary>A weapon aimed <paramref name="left"/> degrees to the left of world +x and <paramref name="up"/> up.</summary>
    private static AimChannel Aim(float left, float up = 0, bool engaged = true) => new(-left * Deg, up * Deg, engaged);
    private static AimChannel[] All(AimChannel w) => [w, w, w, w];

    private CadUnitState At(double tick, AimChannel[] w, Matrix4x4? unit = null, int index = 0)
    {
        _an.BeginFrame(tick);
        return _an.Animate(_pose, index, 1, MotionSignals.Still(unit ?? Unit()).With(w), _world);
    }

    private float V(string joint, double tick, params AimChannel[] w) => At(tick, w).Values[N(joint)];

    /// <summary>Degrees between where a joint's barrel points in the world and a weapon's direction. Ahead at value 0 is
    /// +Z of the model; the geometry is modelled at the joint's rest.</summary>
    private float Off(string joint, in AimChannel w, in Matrix4x4 unit)
    {
        int n = N(joint);
        var rest = Vector3.TransformNormal(Vector3.UnitZ, Matrix4x4.CreateFromAxisAngle(_pose.Axes[n], _pose.Asset.Nodes[n].Rest * Deg));
        var dir = Vector3.Normalize(Vector3.TransformNormal(Vector3.TransformNormal(rest, _world[n]), unit));
        return MathF.Acos(Math.Clamp(Vector3.Dot(dir, CadAim.Direction(w.Yaw, w.Pitch)), -1, 1)) / Deg;
    }

    [Fact]
    public void ALevelHullAimsItsTurretAndStopsAtTheLimits()
    {
        Assert.Equal(20, V(Yaw0, 0, Aim(45)), 3);
        Assert.Equal(-20, V(Yaw0, 100, Aim(-45)), 3);
        var w = Aim(10, 12);
        var s = At(200, [w]);
        Assert.Equal(10, s.Values[N(Yaw0)], 3);
        Assert.Equal(12, s.Values[N(Pitch0)], 3);
        Assert.InRange(Off(Pitch0, w, Unit()), 0, 0.05f);
        Assert.Equal(25, V(Pitch0, 300, Aim(0, 50)), 3);
        Assert.Equal(-8, V(Pitch0, 400, Aim(0, -30)), 3);
    }

    /// <summary>Settles the signs with the geometry itself: the tips go to the target's side and up.</summary>
    [Fact]
    public void TheDrawnTipsGoWhereTheWeaponAims()
    {
        var tips = CadMarkers.OfWeapon(_pose.Asset, 0);
        var unit = Unit(30);
        Vector3 Mid() => (World(tips[0]) + World(tips[1])) / 2;
        Vector3 World(CadMarker m) => Vector3.Transform(_pose.Point(m.PointsMm[0], m.Node, _world), unit);
        At(0, [new AimChannel(30 * Deg, 0, true)], unit);
        var ahead = Mid();
        At(100, [new AimChannel((30 - 15) * Deg, 10 * Deg, true)], unit); // yaw grows to the right: 15° left
        var moved = Mid() - ahead;
        Assert.True(Vector3.Dot(moved, new Vector3(unit.M11, unit.M12, unit.M13)) > 0.2f, "to the unit's left");
        Assert.True(moved.Y > 0.05f, "and up");
        // the turned mouth is the marker moved by the pose: on the line from the elevation pivot along the aim
        var pivot = Vector3.Transform(Vector3.Transform(_pose.Pivots[N(Pitch0)], _world[N(Yaw0)]), unit);
        var dir = CadAim.Direction(15 * Deg, 10 * Deg);
        var to = Mid() - pivot;
        var off = to - dir * Vector3.Dot(to, dir);
        var restOff = (tips[0].PointsMm[0] + tips[1].PointsMm[0]) / 2 - _pose.Asset.Nodes[N(Pitch0)].PivotMm; // the mouths sit a little above the axis
        Assert.Equal(new Vector2(restOff.Y, restOff.Z).Length() * 0.001f * _pose.Scale, off.Length(), 3);
    }

    /// <summary>The recorded tips = the markers moved by the pose; a barrel that does not point where its weapon aims has
    /// none; the launchers no yaw of their weapon turns always have theirs.</summary>
    [Fact]
    public void PosedTipsAreTheMarkersMovedByThePose()
    {
        var muzzles = new CadMuzzles(_pose);
        Assert.Equal([2, 6, 3, 4], Enumerable.Range(0, 4).Select(muzzles.Barrels));
        var unit = Unit(25, new Vector3(0.1f, 1, 0.05f));
        var w = new[] { new AimChannel(10 * Deg, 0.1f, true), new AimChannel(2, 0, true), new AimChannel(-2, 0.1f, true), new AimChannel(3, 0, true) };
        var tips = new List<CadTip> { default, default }; // another unit's before it
        At(0, w, unit);
        muzzles.Record(_world, unit, tips);
        for (int k = 0; k < 4; k++)
        {
            var points = CadMarkers.OfWeapon(_pose.Asset, k).SelectMany(m => m.PointsMm.Select(p => Vector3.Transform(_pose.Point(p, m.Node, _world), unit))).ToArray();
            for (int b = 0; b < 2 * points.Length; b++)
            {
                Assert.True(muzzles.Find(tips, 2, k, b, w[k].Yaw, 0.35f, out var tip), $"w{k} barrel {b}");
                Assert.InRange(Vector3.Distance(points[b % points.Length], tip), 0, 1e-4f);
            }
        }
        Assert.False(muzzles.Find(tips, 2, 0, 0, w[0].Yaw + 0.5f, 0.35f, out _)); // the turret stopped short of it
        Assert.False(muzzles.Find(tips, 2, 2, 1, w[2].Yaw + 0.5f, 0.35f, out _));
        Assert.True(muzzles.Find(tips, 2, 1, 0, w[1].Yaw + 0.5f, 0.35f, out _));
    }

    [Fact]
    public void AJointOnTheTurretCountsTheTurretsTurn()
    {
        var s = At(0, [Aim(15), Aim(0), Aim(90, 5), Aim(-120)]);
        Assert.Equal(75, s.Values[N(RoofYaw)], 3);
        Assert.Equal(5, s.Values[N(RoofPitch)], 3);
        Assert.Equal(90, s.Values[N(LeftYaw)], 3);
        Assert.Equal(-135, s.Values[N(Pod)], 3);
        // the parent's value of this frame, a held one included
        _an.Held = [(Yaw0, -20f)];
        Assert.Equal(110, At(0, [Aim(15), Aim(0), Aim(90, 5)], index: 9).Values[N(RoofYaw)], 3);
    }

    [Theory]
    [InlineData(0.2f, 0.1f)]
    [InlineData(-0.25f, 0.2f)]
    [InlineData(0.05f, -0.35f)]
    public void ATiltedHullStillAimsWithinADegree(float nx, float nz)
    {
        var unit = Unit(70, new Vector3(nx, 1, nz));
        for (int k = 0; k < 12; k++)
        {
            // around the horizon of the tilted hull, 8° over it: inside the remotes' 0..15
            var local = new Vector3(MathF.Sin(k * 30 * Deg) * MathF.Cos(8 * Deg), MathF.Sin(8 * Deg), MathF.Cos(k * 30 * Deg) * MathF.Cos(8 * Deg));
            var d = Vector3.TransformNormal(local, unit);
            var w = new AimChannel(MathF.Atan2(d.Z, d.X), MathF.Asin(d.Y), true);
            var main = new AimChannel(70 * Deg, 0.1f, true);
            At(k * 100, [main, w, w, w], unit);
            Assert.InRange(Off(RoofPitch, w, unit), 0, 0.1f);
            Assert.InRange(Off("remota_sinistra/elevazione", w, unit), 0, 0.1f);
        }
        var gun = Vector3.TransformNormal(Vector3.Normalize(new Vector3(-0.2f, 0.1f, 1)), unit);
        var g = new AimChannel(MathF.Atan2(gun.Z, gun.X), MathF.Asin(gun.Y), true);
        At(5000, [g], unit);
        Assert.InRange(Off(Pitch0, g, unit), 0, 0.1f);
    }

    [Fact]
    public void IdleJointsRestScanOrFollowTheSimHome()
    {
        var idle = Aim(7, 0, engaged: false);
        var s = At(0, All(idle));
        Assert.Equal(7, s.Values[N(Yaw0)], 3); // no fallback: the sim's own way home
        Assert.Equal(8, s.Values[N(Launcher)]);
        Assert.Equal(6, s.Values[N(RoofPitch)]);
        Assert.Equal(20, V(Launcher, 100, All(Aim(0)))); // engaged: raised, the sim reports a flat pitch for missiles
        Assert.Equal(0, s.Values[N("torretta/botola/cerniera")]);
    }

    [Fact]
    public void ScansStayInTheirSweepAndOutOfStep()
    {
        float roof = 0, left = 0, apart = 0, units = 0;
        var idle = All(Aim(0, 0, engaged: false));
        for (double t = 0; t <= 95; t += 0.5)
        {
            var v = (float[])At(t, idle).Values.Clone();
            var u = At(t, idle, index: 1).Values;
            roof = MathF.Max(roof, MathF.Abs(v[N(RoofYaw)]));
            left = MathF.Max(left, MathF.Abs(v[N(LeftYaw)]));
            apart = MathF.Max(apart, MathF.Abs(v[N(LeftYaw)] - v[N(RightYaw)]));
            units = MathF.Max(units, MathF.Abs(v[N(LeftYaw)] - u[N(LeftYaw)]));
        }
        Assert.InRange(roof, 49.5f, 50.01f);
        Assert.InRange(left, 69.5f, 70.01f);
        Assert.True(apart > 60 && units > 60, $"{apart} {units}");
    }

    [Fact]
    public void ANewTargetIsReachedAtTheRateThenFollowedExactly()
    {
        var idle = All(Aim(0, 0, engaged: false));
        float from = At(0, idle).Values[N(LeftYaw)], last = from;
        double t = 0;
        int slewing = 0;
        for (; t < 40; )
        {
            t += 0.5; // 0.05 s
            float now = V(LeftYaw, t, All(Aim(160)));
            if (MathF.Abs(now - 160) < 1e-3f) break;
            Assert.Equal(4.5f, MathF.Abs(now - last), 2); // 90°/s
            last = now;
            slewing++;
        }
        Assert.InRange(slewing, 15, 60);
        // there: exact, faster than the rate, across ±180 too
        Assert.Equal(-150, V(LeftYaw, t += 0.5, All(Aim(210))), 2);
        Assert.Equal(100, V(LeftYaw, t += 0.5, All(Aim(100))), 2);
        // idle again: the scan at its own rate
        last = V(LeftYaw, t, All(Aim(100)));
        float back = V(LeftYaw, t += 0.5, idle);
        Assert.InRange(MathF.Abs(back - last), 1.9f, 2.1f); // 40°/s
    }

    [Fact]
    public void AnAllRoundJointTakesTheShorterArc()
    {
        var node = new CadNode { Kind = CadJointKind.Rotation, Axis = Vector3.UnitZ, Min = -180, Max = 180 };
        byte source = 1;
        bool locked = false;
        float v = 170, travelled = 0;
        for (int k = 0; k < 20 && !locked; k++)
        {
            float next = CadDrivers.Step(node, v, new CadTarget(-160, 90, false, 1), 0.05f, false, ref source, ref locked);
            travelled += MathF.Min(MathF.Abs(next - v), 360 - MathF.Abs(next - v));
            Assert.InRange(next, -180, 180);
            v = next;
        }
        Assert.Equal(-160, v);
        Assert.Equal(30, travelled, 2);
    }

    /// <summary>A target crossing behind a turret that stops at ±20 sends it from one stop to the other at its rate.</summary>
    [Fact]
    public void AHeldTurretChangesSideAtItsRate()
    {
        Assert.Equal(20, V(Yaw0, 0, Aim(170)), 3);
        Assert.Equal(11, V(Yaw0, 1, Aim(190)), 2); // 0.1 s at 90°/s
        Assert.Equal(2, V(Yaw0, 2, Aim(190)), 2);
        Assert.Equal(-20, V(Yaw0, 10, Aim(190)), 2);
        Assert.Equal(-19, V(Yaw0, 11, Aim(-19)), 2);
        Assert.Equal(19, V(Yaw0, 12, Aim(19)), 2); // inside the limits again: exact
    }

    [Fact]
    public void ASeekSnaps()
    {
        var idle = All(Aim(0, 0, engaged: false));
        V(Launcher, 1011, All(Aim(0)));
        Assert.Equal(8, V(Launcher, 500, idle)); // a rewind: at the new source's value at once
        Assert.Equal(20, V(Launcher, 600, All(Aim(0)))); // a jump forward too
        Assert.Equal(14, V(Launcher, 601, idle), 3); // 0.1 s at 60°/s without one
    }

    [Fact]
    public void AWeaponTheBlueprintLacksFallsBack()
    {
        var s = At(0, [Aim(10, 5)]); // the Riptide: one weapon
        Assert.Equal(10, s.Values[N(Yaw0)], 3);
        Assert.Equal(8, s.Values[N(Launcher)]);
        Assert.Equal(6, s.Values[N(RoofPitch)]);
        Assert.Equal((byte)2, s.Source[N(RoofYaw)]); // scanning
        s = At(0, [], index: 5);
        Assert.Equal(0, s.Values[N(Yaw0)]);
        Assert.Equal((byte)3, s.Source[N(Yaw0)]); // no fallback: rest
    }

    [Fact]
    public void AClipDoesNotLeakIntoTheAim()
    {
        var w = new[] { Aim(10, 5) };
        At(0, w);
        _an.Play("carro_hover", new CadClipRequest("dimostrazione", 3f));
        for (int t = 1; t <= 5; t++) At(t, w);
        var s = At(6, w);
        Assert.Equal(1, s.Weight);
        Assert.Equal(10, s.Driven[N(Yaw0)], 3);
        _an.Play("carro_hover", CadClipRequest.None);
        for (int t = 7; t <= 10; t++) At(t, w);
        Assert.Equal(10, V(Yaw0, 11, w), 3);
        Assert.Equal(5, V(Pitch0, 11, w), 3);
    }

    [Fact]
    public void TheOtherDriversAndTheirRates()
    {
        CadDriver D(string s) => CadManifest.Driver(s, "f", "w");
        Assert.Equal(new CadDriver(CadDriverKind.WeaponRaise, 1, A: 20), D("weapon:1:raise:20"));
        Assert.Throws<CadFormatException>(() => D("weapon:1:raise"));
        Assert.NotNull(CadManifest.Rule("weapon:1:raise:20 | rest", "f", "w").Fallback);
        var a = new CadAsset
        {
            Name = "m",
            Nodes =
            [
                new CadNode(),
                new CadNode { Name = "spin", Parent = 0, Axis = Vector3.UnitZ, Min = -180, Max = 180 },
                new CadNode { Name = "fixed", Parent = 0, Axis = Vector3.UnitZ, Rest = 3, Min = 0, Max = 40 },
                new CadNode { Name = "clip", Parent = 0, Axis = Vector3.UnitZ, Min = 0, Max = 40 },
                new CadNode { Name = "later", Parent = 0, Axis = Vector3.UnitZ, Rest = 4, Min = 0, Max = 40 },
            ],
            Sheet = new KinematicSheet { Clips = [new CadClipDef { Name = "c", Duration = 4, Cyclic = true, Tracks = { ("clip", [new(0, 0, CadInterp.Linear), new(4, 40, CadInterp.Linear)]) } }] },
        };
        foreach (var (joint, rule) in new[] { ("spin", "spin:900"), ("fixed", "fixed:50"), ("clip", "clip:c"), ("later", "state:hatch:30") })
            a.Manifest.Drivers.Add((joint, CadManifest.Rule(rule, "f", "w")));
        var pose = new CadPose(a, 1);
        var an = new CadAnimator();
        var world = new Matrix4x4[a.Nodes.Length];
        an.BeginFrame(0);
        var s = an.Animate(pose, 0, 1, world);
        Assert.Equal([0f, 0f, 40f, 0f, 4f], s.Values); // fixed stops at its limit; a kind of part b rests
        an.BeginFrame(1);
        an.Animate(pose, 0, 1, world);
        Assert.Equal(90, s.Values[1], 3);
        Assert.Equal(1, s.Values[3], 3); // 0.1 s of 4 s to 40
        an.BeginFrame(3);
        an.Animate(pose, 0, 1, world);
        Assert.Equal(-90, s.Values[1], 3); // wrapped
    }
}
