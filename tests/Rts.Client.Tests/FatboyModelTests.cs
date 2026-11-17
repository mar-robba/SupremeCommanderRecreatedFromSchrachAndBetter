using Rts.Client.Rendering;
using Rts.Sim.Data;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>
/// (Owner session 2026-11-17) The Fatboy model: within the 16-bit vertex limit of a raylib mesh, a low-detail
/// geometry (its surface detail comes from the detail textures: at most 16,000 triangles as drawn, body + turret at
/// each pivot, the top of ROADMAP2 V4's experimental band), two turret pivots, standing on the ground, under its
/// Visual.Size height, and no part of the hull in a turret's way when it turns. Built without the GPU.
/// </summary>
public class FatboyModelTests
{
    private readonly ITestOutputHelper _out;
    public FatboyModelTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void FatboyModelStaysWithinTheBudgets()
    {
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var bp = db[db.IndexOf("uef_x_fatboy")];
        Assert.Equal("fatboy", bp.Visual.Shape);
        var size = bp.Visual.Size;
        var s = UnitModels.FatboyMeshStats(size.X, size.Y, size.Z);
        int drawn = s.BodyTris + s.Pivots * s.TurretTris;
        _out.WriteLine($"body {s.BodyVerts} v / {s.BodyTris} t, turret {s.TurretVerts} v / {s.TurretTris} t x {s.Pivots}, drawn {drawn} t, y {s.MinY:0.00}..{s.MaxY:0.00}");
        Assert.InRange(s.BodyVerts, 1, 65534);
        Assert.InRange(s.TurretVerts, 1, 65534);
        Assert.Equal(2, s.Pivots);
        Assert.InRange(drawn, 500, 16000);
        Assert.InRange(s.MinY, -0.03f, 0.02f);
        Assert.True(s.MaxY <= size.Y + 0.01f, $"model top {s.MaxY} above Visual.Size.Y {size.Y}");
    }

    [Fact]
    public void TurningTurretsNeverCutThroughTheHull()
    {
        var bad = UnitModels.FatboyClearanceViolations();
        foreach (var p in bad.Take(10)) _out.WriteLine($"in a sweep above the barrels: {p.X:0.00}, {p.Y:0.00}, {p.Z:0.00}");
        Assert.Empty(bad);
    }
}
