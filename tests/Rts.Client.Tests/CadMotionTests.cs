using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;

namespace Rts.Client.Tests;

/// <summary>(Track C, C4) Secondary motion of the owner's tank: recoil in turn, hatch, antenna sway, thrusters,
/// <c>clips.onBuilt</c> (CadMotion.cs, CadJets.cs, CadAnimator.cs; rendering.md "CAD models").</summary>
public class CadMotionTests
{
    private const string Left = "torretta/cannone_sx/rinculo", Right = "torretta/cannone_dx/rinculo", Lid = "torretta/botola/cerniera",
        Roof = "torretta/remota/arma/rinculo", SwayX = "torretta/antenna_sinistra/oscilla_x", SwayY = "torretta/antenna_sinistra/oscilla_y";
    private static readonly Lazy<CadPose> Tank = new(() => new CadPose(CadAsset.Load("carro_hover"), 0.22f));

    private readonly CadAnimator _an = new();
    private readonly Matrix4x4[] _world = new Matrix4x4[Tank.Value.Asset.Nodes.Length];

    private static int N(string joint) => Tank.Value.Asset.NodeIndex(joint);

    private static AimChannel[] Weapons(CadShot shot = default, bool engaged = false, int count = 4) =>
        Enumerable.Range(0, count).Select(w => new AimChannel(0, 0, engaged, w == 0 ? shot : default)).ToArray();

    /// <summary>One frame of a unit that looks along world +x (model +Z → world +x) and stands at x.</summary>
    private CadUnitState At(double tick, AimChannel[]? w = null, float x = 40, float speed = 0, CadPose? pose = null, int gen = 1)
    {
        _an.BeginFrame(tick);
        var unit = new Matrix4x4(0, 0, -1, 0, 0, 1, 0, 0, 1, 0, 0, 0, x, 3, 50, 1);
        return _an.Animate(pose ?? Tank.Value, 0, gen, (MotionSignals.Still(unit) with { Speed = speed }).With(w ?? Weapons()), _world);
    }

    // ---------------------------------------------------------------- recoil

    [Fact]
    public void ALookAtTheTurnGivesTheBarrelsTheEffectsTook()
    {
        var t = new MuzzleMath.BarrelTurn();
        int next = 0;
        foreach (var (tick, shots) in new[] { (3, 1), (6, 1), (9, 3), (10, 2), (20, 1) })
        {
            Assert.Equal(next, MuzzleMath.FirstBarrel(t, tick)); // before the effects see the shot
            int flash = MuzzleMath.TakeBarrel(ref t, tick, consume: false);
            for (int k = 0; k < shots; k++) Assert.Equal(next + k, MuzzleMath.TakeBarrel(ref t, tick, consume: true));
            Assert.Equal(next, flash);
            Assert.Equal(next, MuzzleMath.FirstBarrel(t, tick)); // and after
            Assert.Equal(new CadShot(tick, next, shots), MuzzleMath.Fired(t, tick, tick));
            Assert.Equal(new CadShot(tick, next, shots), MuzzleMath.Fired(t, tick - 1, tick + 1)); // the cooldown's tick may be one early
            next += shots;
        }
    }

    [Fact]
    public void AShotTheEffectsMissedTakesTheNextBarrelOnceTheyArePastIt()
    {
        var t = new MuzzleMath.BarrelTurn();
        MuzzleMath.TakeBarrel(ref t, 10, true);
        Assert.Equal(new CadShot(10, 0, 1), MuzzleMath.Fired(t, 14, 13)); // the units draw before the effects: not seen yet
        Assert.Equal(new CadShot(10, 0, 1), MuzzleMath.Fired(t, 14, 14));
        Assert.Equal(new CadShot(14, 1, 1), MuzzleMath.Fired(t, 14, 18)); // snapshots four ticks apart
        Assert.Equal(default, MuzzleMath.Fired(default, -1, 50));
    }

    [Theory]
    [InlineData(0, 1, 2, "10")]
    [InlineData(3, 1, 2, "01")]
    [InlineData(4, 2, 3, "011")] // barrels 1 and 2
    [InlineData(5, 2, 3, "101")] // barrels 2 and 0
    [InlineData(7, 6, 2, "11")]
    [InlineData(7, 0, 2, "00")]
    public void AShotUsesItsBarrelsModuloTheTips(int first, int count, int tips, string used) =>
        Assert.Equal(used, string.Concat(Enumerable.Range(0, tips).Select(b => CadMotion.Uses(new CadShot(5, first, count), b, tips) ? '1' : '0')));

    [Fact]
    public void TheBarrelOfTheFlashRecoilsAndItsTipMovesBack()
    {
        var pose = Tank.Value;
        var muzzles = new CadMuzzles(pose);
        var turn = new MuzzleMath.BarrelTurn();
        At(9);
        for (int shot = 0; shot < 4; shot++)
        {
            int tick = 10 + shot * 10;
            int flash = MuzzleMath.TakeBarrel(ref turn, tick, true) % muzzles.Barrels(0);
            var fired = Weapons(MuzzleMath.Fired(turn, tick, tick));
            var before = Tips(At(tick - 0.5, fired));
            var s = At(tick + 0.5, fired); // 0.05 s: all the way back
            Assert.Equal(650, s.Values[N(flash == 0 ? Left : Right)], 1f);
            Assert.Equal(0, s.Values[N(flash == 0 ? Right : Left)]);
            var after = Tips(s);
            Assert.Equal(0.65f * pose.Scale, Vector3.Distance(before[flash].Pos, after[flash].Pos), 1e-3f);
            Assert.Equal(before[1 - flash].Pos, after[1 - flash].Pos);
        }

        List<CadTip> Tips(CadUnitState _)
        {
            var tips = new List<CadTip>();
            muzzles.Record(_world, Matrix4x4.Identity, tips);
            return tips;
        }
    }

    [Fact]
    public void ABarrelGoesOnReturningWhileTheOtherFires()
    {
        var turn = new MuzzleMath.BarrelTurn();
        var last = new float[2];
        At(9);
        bool both = false;
        for (double tick = 10; tick < 40; tick += 0.1) // a shot every 3 ticks; a recoil lasts 5
        {
            int now = (int)Math.Floor(tick + 1e-6);
            if ((now - 10) % 3 == 0 && turn.Tick != now) MuzzleMath.TakeBarrel(ref turn, now, true);
            var s = At(tick, Weapons(MuzzleMath.Fired(turn, now, now)));
            float l = s.Values[N(Left)], r = s.Values[N(Right)];
            both |= l > 50 && r > 50;
            Assert.InRange(l - last[0], -40f, 135f); // never a jump home: the kick is 130 mm per 0.01 s, the return far slower
            Assert.InRange(r - last[1], -40f, 135f);
            (last[0], last[1]) = (l, r);
        }
        Assert.True(both);
    }

    [Fact]
    public void ANewShotPushesABarrelBackFromWhereItIs()
    {
        var m = CadMotion.Still;
        CadMotion.Recoil(ref m, true, 10, 10, 480);
        float a = CadMotion.Recoil(ref m, true, 10, 12.99, 480), b = CadMotion.Recoil(ref m, true, 13, 13.01, 480);
        Assert.InRange(a, 150f, 300f);
        Assert.Equal(a, b, 5f);
    }

    [Fact]
    public void TheRemotesRecoilAlongTheirBarrels()
    {
        var nodes = Tank.Value.Asset.Nodes;
        var axis = nodes[N(Roof)].Axis; // the guns are modelled at their rest, 6 degrees up
        Assert.Equal(6f, MathF.Atan2(axis.Z, axis.X) * 180 / MathF.PI + 180, 0.01f);
        Assert.Equal(150, nodes[N(Roof)].Max);
    }

    [Fact]
    public void AOneWeaponBlueprintLeavesTheOtherJointsAtRest()
    {
        At(9, Weapons(count: 1));
        var s = At(10.5, Weapons(new CadShot(10, 0, 1), engaged: true, count: 1));
        Assert.Equal(650, s.Values[N(Left)], 1f);
        foreach (var j in new[] { Roof, "remota_sinistra/arma/rinculo", "remota_destra/arma/rinculo" }) Assert.Equal(0, s.Values[N(j)]);
    }

    // ---------------------------------------------------------------- hatch

    [Fact]
    public void TheHatchOpensAtRestAndClosesAtOnce()
    {
        At(0);
        for (double t = 0.5; t <= 39; t += 0.5) Assert.Equal(0, At(t).Values[N(Lid)]);
        for (double t = 39.5; t <= 60; t += 0.5) At(t);
        Assert.Equal(80, At(60.5).Values[N(Lid)]);
        Assert.Equal(77, At(61, speed: 2).Values[N(Lid)], 0.01f); // it moves: closing at 60 degrees a second
        for (double t = 61.5; t <= 76; t += 0.5) At(t, speed: 2);
        Assert.Equal(0, At(76.5, speed: 2).Values[N(Lid)]);
        for (double t = 77; t <= 135; t += 0.5) At(t);
        Assert.Equal(80, At(135.5).Values[N(Lid)]);
        Assert.Equal(77, At(136, Weapons(engaged: true)).Values[N(Lid)], 0.01f); // a target
        for (double t = 136.5; t <= 190; t += 0.5) At(t, Weapons(engaged: true));
        Assert.Equal(0, At(190.5, Weapons(engaged: true)).Values[N(Lid)]);
    }

    // ---------------------------------------------------------------- sway

    [Fact]
    public void TheSpringOvershootsAndSettlesAtAnyFrameRate()
    {
        float a = 5, v = 0, min = 0;
        for (int i = 0; i < 300; i++) { CadMotion.Spring(ref a, ref v, 0.01f); min = MathF.Min(min, a); }
        Assert.InRange(min, -3f, -1.5f); // exp(-pi z / sqrt(1 - z^2)) = 0.44 of the start
        Assert.InRange(a, -0.02f, 0.02f);
        float b = 5, w = 0, c = 5, u = 0;
        for (int i = 0; i < 30; i++) CadMotion.Spring(ref b, ref w, 0.01f);
        CadMotion.Spring(ref c, ref u, 0.3f);
        Assert.Equal(b, c, 1e-3f);
    }

    [Fact]
    public void AnAntennaLagsWhenTheTankStartsThenSettles()
    {
        int n = N(SwayY); // the axis across the tank
        float x = 40;
        for (double t = 0; t < 10; t += 0.2) Assert.Equal(0, At(t, x: x).Values[n]); // no input: rest
        float first = 0, min = 0, max = 0, last = 0;
        for (double t = 10; t < 60; t += 0.2)
        {
            x += 1.2f * 0.02f; // 1.2 units a second, at once
            last = At(t, x: x, speed: 1.2f).Values[n];
            if (first == 0) first = last;
            (min, max) = (MathF.Min(min, last), MathF.Max(max, last));
        }
        Assert.True(first < 0, "the whip lags behind"); // about CAD +Y (left) a positive turn leans it ahead
        Assert.InRange(min, -12f, -5f);
        Assert.InRange(max, 1.5f, 12f);
        Assert.InRange(last, -0.1f, 0.1f); // constant speed
        Assert.InRange(MathF.Abs(_an.StateOf(0, 1)!.Values[N(SwayX)]), 0f, 0.1f); // nothing sideways
    }

    [Fact]
    public void TheSwayStaysInsideTwelveDegrees()
    {
        float x = 40, far = 0;
        for (double t = 0; t < 40; t += 0.2)
        {
            x += (int)(t / 3) % 2 == 0 ? 0.3f : -0.3f;
            float v = At(t, x: x, speed: 15).Values[N(SwayY)];
            Assert.InRange(v, -12f, 12f);
            far = MathF.Max(far, MathF.Abs(v));
        }
        Assert.Equal(12f, far);
    }

    // ---------------------------------------------------------------- the animator

    [Fact]
    public void ASeekSnapsEverything()
    {
        float x = 40;
        for (double t = 0; t <= 60; t += 0.5) At(t, x: x);
        for (double t = 60.5; t < 63; t += 0.5) At(t, Weapons(new CadShot(60, 0, 1)), x += 1, 0);
        var s = At(300, Weapons(new CadShot(60, 0, 1)), 90);
        foreach (var j in new[] { Lid, Left, Right, SwayX, SwayY }) Assert.Equal(0, s.Values[N(j)]);
        s = At(20, Weapons(new CadShot(60, 0, 1)), 20); // back: that shot is still to come
        foreach (var j in new[] { Lid, Left, Right, SwayX, SwayY }) Assert.Equal(0, s.Values[N(j)]);
        Assert.Equal(0, At(20.5, x: 20).Values[N(SwayY)]); // the jump itself is no push
    }

    [Fact]
    public void AClipWinsOverTheSecondaryMotion()
    {
        for (double t = 0; t <= 60; t += 0.5) At(t);
        Assert.Equal(80, _an.StateOf(0, 1)!.Values[N(Lid)]);
        _an.Play("carro_hover", new CadClipRequest("dimostrazione", 0)); // its first key: lid shut
        for (double t = 60.5; t <= 65; t += 0.5) At(t);
        Assert.Equal(0, _an.StateOf(0, 1)!.Values[N(Lid)]);
        Assert.Equal(650, At(65.5, Weapons(new CadShot(65, 0, 1))).Values[N(Left)], 1f); // a joint it does not key
    }

    private static readonly Lazy<CadPose> WithClip = new(() =>
    {
        string dir = Path.Combine(Path.GetTempPath(), $"rts-cad-{Guid.NewGuid():N}", "carro_hover");
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var f in Directory.GetFiles(CadAsset.Dir("carro_hover"))) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
            string m = Path.Combine(dir, "model.json");
            File.WriteAllText(m, File.ReadAllText(m).Replace("\"effects\":", "\"clips\": { \"onBuilt\": \"dimostrazione\" }, \"effects\":"));
            return new CadPose(CadAsset.Load("carro_hover", dir), 0.22f);
        }
        finally { Directory.Delete(Path.GetDirectoryName(dir)!, true); }
    });

    [Fact]
    public void TheBuiltClipPlaysOnceForAUnitSeenUnderConstruction()
    {
        var pose = WithClip.Value;
        float length = CadClip.Of(pose.Asset, "dimostrazione")!.Duration;
        Assert.Null(At(0, pose: pose).Clip); // first seen finished
        _an.BeginFrame(1);
        _an.SeenBuilding(0, 2);
        Assert.Equal("dimostrazione", At(2, pose: pose, gen: 2).Clip!.Name);
        double end = 2 + length * 10 + 5; // 0.25 s to fade out, and a little
        double t = 2.5;
        for (; t < end; t += 0.5) At(t, pose: pose, gen: 2);
        for (; t < end + 2 * length * 10; t += 0.5) Assert.True(At(t, pose: pose, gen: 2) is { Clip: null } or { Weight: 0 });

        _an.SeenBuilding(0, 3);
        Assert.Null(At(t + CadAnimator.JumpTicks + 5, pose: pose, gen: 3).Clip); // finished in a seek
    }

    [Fact]
    public void TheShippedModelHasNoBuiltClip()
    {
        _an.BeginFrame(1);
        _an.SeenBuilding(0, 1);
        Assert.Null(At(2).Clip);
    }

    [Fact]
    public void SixThrustersBlowDown()
    {
        var jets = new List<CadJet>();
        At(1);
        var set = new CadJetSet(Tank.Value);
        set.Record(_world, MotionSignals.Still(Matrix4x4.Identity) with { SpeedShare = 3f }, jets);
        Assert.Equal(6, jets.Count);
        Assert.Equal(3, jets.Count(j => j.Pos.X > 0));
        Assert.All(jets, j =>
        {
            Assert.True(j.Down.Y < -0.7f, j.Down.ToString());
            Assert.InRange(j.Radius, 0.85f * 0.22f, 0.95f * 0.22f);
            Assert.InRange(j.Pos.Y, 0.1f, 2f * 0.22f);
            Assert.Equal(1f, j.Speed);
        });
    }

    [Fact]
    public void AFrameAllocatesNothing()
    {
        var w = Weapons(new CadShot(8, 0, 2), engaged: true);
        for (int i = 0; i < 50; i++) At(i * 0.2, w, 40 + i * 0.01f, 1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 50; i < 250; i++) At(i * 0.2, w, 40 + i * 0.01f, 1);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
