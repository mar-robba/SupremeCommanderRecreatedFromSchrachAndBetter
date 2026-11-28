using System.Numerics;
using Rts.Client.Rendering.Materials;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(V3) Baked AO and sky light of the unit materials (pure maths, no GL).</summary>
public class UnitLightTests
{
    private static void AddBox(List<Vector3> pos, List<Vector3> nrm, List<ushort> idx, Vector3 lo, Vector3 hi)
    {
        Vector3[] axes = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ];
        foreach (var a in axes)
            foreach (float sgn in new[] { -1f, 1f })
            {
                var n = a * sgn;
                var u = a == Vector3.UnitY ? Vector3.UnitX : Vector3.UnitY;
                var v = Vector3.Cross(n, u);
                var c = (lo + hi) * 0.5f;
                var h = (hi - lo) * 0.5f;
                int b = pos.Count;
                foreach (var (su, sv) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                {
                    var p = c + n * Vector3.Dot(h, Vector3.Abs(n)) + u * su * Vector3.Dot(h, Vector3.Abs(u)) + v * sv * Vector3.Dot(h, Vector3.Abs(v));
                    pos.Add(p);
                    nrm.Add(n);
                }
                foreach (int k in new[] { 0, 1, 2, 0, 2, 3 }) idx.Add((ushort)(b + k));
            }
    }

    private static int Find(List<Vector3> pos, List<Vector3> nrm, Vector3 p, Vector3 n)
    {
        for (int i = 0; i < pos.Count; i++)
            if (Vector3.Distance(pos[i], p) < 1e-4f && Vector3.Distance(nrm[i], n) < 1e-4f) return i;
        throw new InvalidOperationException($"no vertex at {p}");
    }

    [Fact]
    public void BoxOnAPlateIsDarkerAtTheJoint()
    {
        var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var idx = new List<ushort>();
        AddBox(pos, nrm, idx, new Vector3(-2, 0, -2), new Vector3(2, 0.2f, 2));
        AddBox(pos, nrm, idx, new Vector3(-0.5f, 0.2f, -0.5f), new Vector3(0.5f, 1.2f, 0.5f));
        var ao = UnitAo.Bake(pos.ToArray(), nrm.ToArray(), idx.ToArray(), UnitAo.RadiusFor(4f));
        float joint = ao[Find(pos, nrm, new Vector3(0.5f, 0.2f, 0.5f), Vector3.UnitX)];
        float top = ao[Find(pos, nrm, new Vector3(0.5f, 1.2f, 0.5f), Vector3.UnitX)];
        float open = ao[Find(pos, nrm, new Vector3(2, 0.2f, 2), Vector3.UnitY)];
        float roof = ao[Find(pos, nrm, new Vector3(0.5f, 1.2f, 0.5f), Vector3.UnitY)];
        Assert.True(joint > top + 0.1f, $"joint {joint} top {top}");
        Assert.True(joint > open + 0.1f, $"joint {joint} open {open}");
        Assert.True(roof < 0.02f, $"an open roof stays open: {roof}");
    }

    [Theory]
    [InlineData(0f, 0.6f)]
    [InlineData(5f, 0.4f)]
    [InlineData(-7f, 1f)]
    [InlineData(-3f, 0f)]
    public void OcclusionPacksIntoTheSkinCode(float code, float occl)
    {
        var (c, o) = UnitAo.Unpack(UnitAo.Pack(code, occl));
        Assert.Equal(code, c);
        Assert.Equal(occl, o, 3);
        Assert.Equal((5f, 0f), UnitAo.Unpack(5f)); // no AO baked (materials off): plain codes read as before
    }

    [Fact]
    public void Sh9OfAConstantSkyIsThatConstant()
    {
        var c = new Vector3(0.4f, 0.5f, 0.6f);
        var irr = SkyLight.ToIrradiance(SkyLight.Project(_ => c));
        foreach (var n in new[] { Vector3.UnitY, -Vector3.UnitY, Vector3.UnitX, Vector3.Normalize(new Vector3(1, -2, 3)) })
            Assert.True(Vector3.Distance(SkyLight.Eval(irr, n), c) < 0.01f, $"{n}: {SkyLight.Eval(irr, n)}");
    }

    [Fact]
    public void SkyLightIsBrighterFromAboveAndTheRoughestMipIsTheIrradiance()
    {
        var p = new SkyParams(Vector3.Normalize(new Vector3(0.4f, 0.8f, 0.3f)), new Vector3(1f, 0.95f, 0.85f),
            new Vector3(0.45f, 0.5f, 0.6f), new Vector3(0.2f, 0.18f, 0.15f));
        var irr = SkyLight.Irradiance(p);
        Assert.True(SkyLight.Eval(irr, Vector3.UnitY).Y > SkyLight.Eval(irr, -Vector3.UnitY).Y + 0.1f);
        var cube = SkyLight.BuildCube(p, irr);
        int total = 0;
        for (int lv = 0; lv < SkyLight.CubeLevels; lv++) total += 6 * 4 * (SkyLight.CubeSize >> lv) * (SkyLight.CubeSize >> lv);
        Assert.Equal(total, cube.Length);
        int last = cube.Length - 6 * 4; // the 1x1 level, face +X first
        var e = SkyLight.Eval(irr, Vector3.UnitX);
        Assert.Equal(e.X, cube[last], 3);
        Assert.Equal(e.Z, cube[last + 2], 3);
        Assert.True(Vector3.Distance(SkyLight.CubeDir(0, 15, 15, 31), Vector3.UnitX) < 1e-4f);
        Assert.True(Vector3.Distance(SkyLight.CubeDir(2, 15, 15, 31), Vector3.UnitY) < 1e-4f);
        Assert.True(Vector3.Distance(SkyLight.CubeDir(5, 15, 15, 31), -Vector3.UnitZ) < 1e-4f);
    }
}
