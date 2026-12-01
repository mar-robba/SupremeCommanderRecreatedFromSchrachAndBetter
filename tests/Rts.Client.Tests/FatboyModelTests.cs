using Rts.Client.Rendering;
using Rts.Sim.Data;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>
/// (Owner session 2026-12-01) The Fatboy model, read from the owner's mesh data/models/fatboy.stl: within the 16-bit
/// vertex limit of a raylib mesh, every visible triangle of the file kept, standing on the ground and under its Visual.Size
/// height. Built without the GPU.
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
        _out.WriteLine($"body {s.BodyVerts} v / {s.BodyTris} t, y {s.MinY:0.00}..{s.MaxY:0.00}");
        Assert.InRange(s.BodyVerts, 1, 65534);
        int fileTris = StlMesh.Load(StlMesh.PathOf("fatboy.stl"), 8.5f, false).Length / 3;
        Assert.InRange(s.BodyTris, fileTris * 9 / 10, fileTris); // only zero-area slivers drop out (about 1,240 of 18,584)
        Assert.InRange(s.MinY, -0.03f, 0.02f);
        Assert.True(s.MaxY <= size.Y + 0.01f, $"model top {s.MaxY} above Visual.Size.Y {size.Y}");
    }

    [Fact]
    public void StlReaderRejectsTruncatedFiles()
    {
        var d = new byte[84 + 50];
        BitConverter.GetBytes(2).CopyTo(d, 80); // claims 2 triangles, holds 1
        Assert.Throws<InvalidDataException>(() => StlMesh.ReadBinary(d));
        BitConverter.GetBytes(1).CopyTo(d, 80);
        Assert.Equal(3, StlMesh.ReadBinary(d).Length);
    }
}
