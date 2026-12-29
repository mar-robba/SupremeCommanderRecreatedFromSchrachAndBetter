using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Sim.Data;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, C2) The jointed CAD model at rest, headless (rendering.md "CAD models"): the chunks, the pose
/// tree, the team share, the proxy and the <c>cad:</c> shape in <see cref="UnitModels.Builders"/>. A synthetic
/// blueprint carries the shape; the static swaps and the static CAD switch are never touched (tests run in parallel).</summary>
public sealed class CadModelTests(ITestOutputHelper output)
{
    private static readonly Lazy<CadAsset> Tank = new(() => CadAsset.Load("carro_hover"));

    private static float Scale => Tank.Value.FitScale(new Vector3(1.8f, 1.0f, 2.7f));

    private static UnitBlueprint Bp(string shape, bool weapon = true) => new()
    {
        Id = "test_cad_" + shape.Replace(':', '_'),
        Visual = new VisualBlueprint { Shape = shape, Size = new Vector3(1.8f, 1.0f, 2.7f) },
        Weapons = weapon ? [new WeaponBlueprint()] : [],
    };

    [Fact]
    public void ChunksFitAndKeepEveryVertexAndTriangle()
    {
        var a = Tank.Value;
        var chunks = CadMesh.BuildChunks(a, Scale, UnitModels.CadColors(a));
        Assert.All(chunks, c => Assert.InRange(c.Builder.VertexCount, 1, CadMesh.MaxChunkVertices));
        Assert.Equal(a.Glb.Vertices, chunks.Sum(c => c.Builder.VertexCount));
        Assert.Equal(a.Glb.Triangles, chunks.Sum(c => c.Builder.TriangleCount));
        Assert.All(chunks, c => Assert.All(c.Pieces, p => Assert.Equal(c.Node, a.NodeOfPiece[p])));
        output.WriteLine($"{chunks.Count} chunks over {a.Nodes.Length} nodes");
    }

    [Fact]
    public void EveryPieceIsInExactlyOneNodeParentsFirst()
    {
        var a = Tank.Value;
        var count = new int[a.Glb.Pieces.Length];
        foreach (var n in a.Nodes) foreach (int p in n.Pieces) count[p]++;
        Assert.All(count, c => Assert.Equal(1, c));
        Assert.True(a.Nodes[0].IsRoot);
        for (int n = 1; n < a.Nodes.Length; n++) Assert.InRange(a.Nodes[n].Parent, 0, n - 1);
        Assert.Equal(a.Sheet.Joints.Length + 1 + a.Manifest.VirtualJoints.Length, a.Nodes.Length);
    }

    [Fact]
    public void TeamGlobsCover15To25PercentOfTheVisibleSurfaceAndAreDrawnInTheirOwnColours()
    {
        var a = Tank.Value;
        float share = a.VisibleShare(i => a.Manifest.Team.Any(g => CadManifest.GlobMatch(g, a.Glb.Pieces[i].Path)));
        output.WriteLine($"team share {share:P1}");
        Assert.InRange(share, 0.15f, 0.25f);
        // owner, 2026-12-29: no team colour on laboratory models for now
        Assert.False(CadAsset.TeamColour);
        Assert.All(a.TeamPiece, t => Assert.False(t));
        Assert.All(UnitModels.CadColors(a), c => Assert.NotEqual(Mat.Team, c.A));
    }

    [Fact]
    public void ProxyFitsKeepsTheBoundsAndSplitsTurretAndBarrels()
    {
        var a = Tank.Value;
        float s = Scale;
        var p = CadProxy.Build(a, s, UnitModels.CadColors(a), turret: true, recoil: 0.1f);
        Assert.InRange(p.Vertices, 1000, CadProxy.MaxVertices);
        Assert.Equal(a.NodeIndex("torretta/brandeggio"), p.TurretNode);
        Assert.Equal(a.NodeIndex("torretta/elevazione"), p.BarrelNode);
        Assert.NotNull(p.Turret);
        var part = Assert.Single(p.Turret!.Parts!);
        Assert.Equal("barrel0", part.Name);
        Assert.Equal(RigChannel.Pitch, part.Channel);
        // the proxy's bounds (body + turret moved back by its pivot) within 1 % of the model's
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var v in p.Body.Positions) { min = Vector3.Min(min, v); max = Vector3.Max(max, v); }
        foreach (var v in p.Turret.Positions) { min = Vector3.Min(min, v + p.TurretPivot); max = Vector3.Max(max, v + p.TurretPivot); }
        var (cmin, cmax) = a.Glb.BoundsCad();
        var tmin = CadFrame.PointM(cmin, s);
        var tmax = CadFrame.PointM(cmax, s);
        var (emin, emax) = (Vector3.Min(tmin, tmax), Vector3.Max(tmin, tmax));
        float tol = 0.01f * (emax - emin).Length();
        for (int ax = 0; ax < 3; ax++)
        {
            Assert.InRange(min[ax], emin[ax] - tol, emin[ax] + tol);
            Assert.InRange(max[ax], emax[ax] - tol, emax[ax] + tol);
        }
        output.WriteLine($"proxy {p.Vertices} vertices, {p.Triangles} triangles, cell {p.Cell:0.0000} u, {p.BuildMs:F0} ms");
    }

    [Fact]
    public void BuildersGiveTheProxyLikeARiggedTank()
    {
        var bp = Bp("cad:carro_hover");
        var mb = UnitModels.Builders(bp);
        Assert.NotNull(mb.Turret);
        Assert.Single(mb.Pivots);
        Assert.Equal(TurretMode.Weapon, mb.Mode);
        Assert.NotEmpty(mb.Muzzles);
        Assert.Contains(mb.Turret!.Parts!, x => x.Name == "barrel0");
        Assert.InRange(mb.Body.VertexCount + mb.Turret.VertexCount, 1000, CadProxy.MaxVertices);
        // the cull radius holds the model's farthest vertex from (0, mid-height, 0)
        var nitrous = UnitModels.Builders(Bp("nitrous"));
        Assert.True(mb.Radius >= 0.5f * MathF.Sqrt(1.8f * 1.8f + 2.7f * 2.7f), $"radius {mb.Radius}");
        output.WriteLine($"cad radius {mb.Radius:F2}, nitrous {nitrous.Radius:F2}, muzzles {mb.Muzzles.Length}");
        var body = UnitModels.Builders(Bp("cad:carro_hover", weapon: false));
        Assert.Null(body.Turret);
    }

    [Fact]
    public void TheModelFacesPlusZLikeEveryUnitModel()
    {
        // CAD +X forward -> model +Z (CadFrame): the hull is longer along z than x, the barrels stick out forward of
        // their pitch pivot and the muzzles lie ahead of it. A turned frame would break C3's turret yaw and C4's muzzles.
        var mb = UnitModels.Builders(Bp("cad:carro_hover"));
        var t = mb.Turret!;
        var part = t.Parts!.Single(x => x.Name == "barrel0");
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        for (int i = part.V0; i < part.V1; i++) { min = Vector3.Min(min, t.Positions[i] - part.Pivot); max = Vector3.Max(max, t.Positions[i] - part.Pivot); }
        Assert.True(max.Z > 3 * MathF.Max(-min.Z, 0.01f), $"barrels from the pivot: z {min.Z:F2}..{max.Z:F2}");
        Assert.True(max.Z > 2 * MathF.Max(max.X, -min.X), $"barrels from the pivot: x {min.X:F2}..{max.X:F2}, z ..{max.Z:F2}");
        Assert.All(mb.Muzzles, m => Assert.True(m.Tip.Z > part.Pivot.Z + 0.5f * max.Z, $"muzzle {m.Tip}"));
        var (bmin, bmax) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var v in mb.Body.Positions) { bmin = Vector3.Min(bmin, v); bmax = Vector3.Max(bmax, v); }
        Assert.True(bmax.Z - bmin.Z > bmax.X - bmin.X, $"hull {bmax - bmin}");
        Assert.True(bmin.Y > -0.05f && bmax.Y > 0.3f, $"hull y {bmin.Y:F2}..{bmax.Y:F2}"); // up = +Y, on the ground
        output.WriteLine($"barrels z {min.Z:F2}..{max.Z:F2} from the pivot, hull {bmax - bmin}");
    }

    [Fact]
    public void SwitchOffAndBrokenAssetsFallBack()
    {
        Assert.Equal("nitrous", UnitModels.DrawnShape("cad:carro_hover", cadOn: false));
        Assert.Equal("cad:carro_hover", UnitModels.DrawnShape("cad:carro_hover", cadOn: true));
        Assert.Equal("tank", UnitModels.DrawnShape("tank", cadOn: true));
        var dir = Path.Combine(Path.GetTempPath(), "rts-cad-test-" + Guid.NewGuid().ToString("N"), "carro_hover");
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var f in Directory.GetFiles(CadAsset.Dir("carro_hover"))) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
            var glb = Path.Combine(dir, "carro_hover.glb");
            var bytes = File.ReadAllBytes(glb);
            bytes[0] = (byte)'X'; // bad magic
            File.WriteAllBytes(glb, bytes);
            int before = CadAsset.Warnings;
            var errors = new string[8]; // (G1b) eight ask at once: one load, one warning, one answer
            Parallel.For(0, errors.Length, i => Assert.False(CadAsset.TryGet("carro_hover", out _, out errors[i], dir)));
            Assert.All(errors, e => Assert.Same(errors[0], e));
            Assert.True(CadAsset.TryPeek("carro_hover", out var a, out var error, dir)); // known, and it cannot load
            Assert.Null(a);
            Assert.Contains("carro_hover.glb", error);
            Assert.False(CadAsset.TryGet("carro_hover", out _, out _, dir)); // cached: no second warning
            Assert.Equal(before + 1, CadAsset.Warnings);
            Assert.Equal("nitrous", CadAsset.FallbackOf("carro_hover", dir));
        }
        finally { Directory.Delete(Path.GetDirectoryName(dir)!, true); }
    }
}
