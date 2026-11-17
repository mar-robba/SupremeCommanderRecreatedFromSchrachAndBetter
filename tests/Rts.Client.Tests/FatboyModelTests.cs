using Rts.Client.Rendering;
using Rts.Sim.Data;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>
/// (Owner session 2026-11-17) The Fatboy model: within the 16-bit vertex limit of a raylib mesh, within the
/// experimental triangle budget of ROADMAP2 V4 (8,000-16,000 triangles for the model as drawn: body + turret at each
/// pivot), two turret pivots, standing on the ground, and inside its Visual.Size box (only the barrels and the blade's
/// prow and teeth may reach past the bow, the lowered ramp past the stern). Built without the GPU.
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
        Assert.InRange(drawn, 8000, 16000);
        Assert.InRange(s.MinY, -0.03f, 0.02f); // grousers on the track inclines dig in a little
        Assert.True(s.MaxY <= size.Y + 0.01f, $"model top {s.MaxY} above Visual.Size.Y {size.Y}");
    }
}
