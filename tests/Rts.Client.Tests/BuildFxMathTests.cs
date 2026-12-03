using System.Numerics;
using Rts.Client.Rendering;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(V6) The pure maths of the builder and beam effects (no raylib).</summary>
public class BuildFxMathTests
{
    [Fact]
    public void FiftyBuildersStayWithinTheParticleBudget()
    {
        Assert.True(50 * BuildFxMath.MotesPerBuilder(50) <= 3000);
        for (int n = 1; n <= 2000; n += 37) Assert.True(n * BuildFxMath.MotesPerBuilder(n) <= BuildFxMath.ParticleBudget, $"{n}");
        Assert.Equal(BuildFxMath.MaxPerBuilder, BuildFxMath.MotesPerBuilder(1));
        Assert.True(BuildFxMath.MotesPerBuilder(50) >= 40); // 50 builders still get a dense stream
    }

    [Fact]
    public void EmittersAreTheClosestDistinctCandidates()
    {
        Vector3[] c = [new(10, 0, 0), new(1, 0, 0), new(5, 0, 0), new(2, 0, 0)];
        Span<int> pick = stackalloc int[3];
        int n = BuildFxMath.PickEmitters(c, Vector3.Zero, pick, 3);
        Assert.Equal(3, n);
        Assert.Equal([1, 3, 2], pick.ToArray());
        Assert.Equal(1, BuildFxMath.PickEmitters(c.AsSpan(0, 1), Vector3.Zero, pick, 3));
    }

    [Fact]
    public void TheScanPointSweepsTheFootprintAtTheBuildFront()
    {
        float minX = 0, maxX = 0, minZ = 0, maxZ = 0;
        for (int i = 0; i < 400; i++)
        {
            var p = BuildFxMath.ScanPoint(2f, 3f, 1.5f, i * 0.05f, 0.3f);
            Assert.InRange(p.X, -2f, 2f);
            Assert.InRange(p.Z, -3f, 3f);
            Assert.InRange(p.Y, 1.45f, 1.55f);
            minX = MathF.Min(minX, p.X); maxX = MathF.Max(maxX, p.X); minZ = MathF.Min(minZ, p.Z); maxZ = MathF.Max(maxZ, p.Z);
        }
        Assert.True(maxX - minX > 3.5f && maxZ - minZ > 5.5f); // it covers the footprint, not one spot
        Assert.Equal(0.5f, BuildFxMath.BuildFront(0.5f, 2.5f, 0f));
        Assert.Equal(1.5f, BuildFxMath.BuildFront(0.5f, 2.5f, 0.5f));
        Assert.Equal(2.5f, BuildFxMath.BuildFront(0.5f, 2.5f, 2f));
    }

    [Fact]
    public void NaniteMotesArePinnedAtBothEndsAndStayNearTheStream()
    {
        var a = new Vector3(0, 2, 0);
        var b = new Vector3(10, 0, 4);
        Assert.True(Vector3.Distance(BuildFxMath.NanoMote(a, b, 0, 1.3f, 0.2f, 1f), a) < 1e-4f);
        Assert.True(Vector3.Distance(BuildFxMath.NanoMote(a, b, 1, 1.3f, 0.2f, 1f), b) < 1e-4f);
        bool moved = false;
        for (int i = 1; i < 50; i++)
        {
            float f = i / 50f;
            var p = BuildFxMath.NanoMote(a, b, f, i * 0.1f, i * 0.618f, 0.8f);
            float off = Vector3.Distance(p, Vector3.Lerp(a, b, f));
            Assert.True(off <= 0.8f + 1e-4f, $"{off}");
            moved |= off > 0.05f;
        }
        Assert.True(moved);
        var straightUp = BuildFxMath.NanoMote(Vector3.Zero, new Vector3(0, 5, 0), 0.5f, 0.4f, 0.1f, 1f); // a vertical stream works too
        Assert.False(float.IsNaN(straightUp.X));
    }

    [Fact]
    public void ReclaimBlobsArcFromTheTargetToTheEngineer()
    {
        var from = new Vector3(0, 0, 0);
        var to = new Vector3(8, 1, 0);
        Assert.Equal(from, BuildFxMath.ReclaimBlob(from, to, 0, 1f));
        Assert.Equal(to, BuildFxMath.ReclaimBlob(from, to, 1, 1f));
        var mid = BuildFxMath.ReclaimBlob(from, to, 0.5f, 1f);
        Assert.True(mid.Y > 1.4f); // above the straight line
        var (r0, a0) = BuildFxMath.CapturePulse(0f, 0f);
        Assert.InRange(r0, 0.2f, 1.2f);
        Assert.InRange(a0, 0f, 1f);
    }

    [Fact]
    public void ContinuousBeamPulsesOverlapSoTheBeamNeverFades()
    {
        float pulse = 0.1f, life = BuildFxMath.BeamLife(pulse);
        Assert.True(life > pulse);
        Assert.Equal(1f, BuildFxMath.BeamFade(pulse, life, true)); // the next pulse arrives while the beam is full
        Assert.Equal(BuildFxMath.ShotSeconds, BuildFxMath.BeamLife(0));
        Assert.Equal(1f, BuildFxMath.BeamFade(0, BuildFxMath.ShotSeconds, false));
        Assert.Equal(0f, BuildFxMath.BeamFade(1f, BuildFxMath.ShotSeconds, false));
        float prev = 2f;
        for (float a = 0; a < BuildFxMath.ShotSeconds; a += 0.01f) { float f = BuildFxMath.BeamFade(a, BuildFxMath.ShotSeconds, false); Assert.True(f <= prev); prev = f; }
    }

    [Fact]
    public void RibbonSegmentsFollowTheBeamAndEndOnIt()
    {
        Assert.Equal(1, BuildFxMath.RibbonSegments(0.5f));
        Assert.Equal(10, BuildFxMath.RibbonSegments(60f));
        Assert.Equal(24, BuildFxMath.RibbonSegments(1000f));
        var a = new Vector3(0, 5, 0);
        var b = new Vector3(30, 0, 0);
        Assert.True(Vector3.Distance(BuildFxMath.RibbonPoint(a, b, 0, 5, Vector3.UnitZ, 1f, 0.7f), a) < 1e-4f);
        Assert.True(Vector3.Distance(BuildFxMath.RibbonPoint(a, b, 5, 5, Vector3.UnitZ, 1f, 0.7f), b) < 1e-4f);
        var (core, glow) = BuildFxMath.BeamWidths(10);
        var (core2, _) = BuildFxMath.BeamWidths(5000);
        Assert.True(core2 > core && glow > core);
        Assert.InRange(core2, 0.12f, 0.6f);
    }

    [Fact]
    public void TheSwitchIsOffOnLowAndOnFromMedium()
    {
        Assert.False(BuildFx.PresetOn(0));
        Assert.True(BuildFx.PresetOn(1));
        Assert.True(BuildFx.PresetOn(3));
        Assert.False(BuildFx.PresetOn(3, "off"));
    }
}
