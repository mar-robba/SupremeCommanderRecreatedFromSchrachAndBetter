using Rts.Client.Rendering.Cad;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(Track C, S3) The table of levels of detail: <see cref="CadLevels"/> on text made here and on the committed
/// light fixture (<c>test_simplify_cad.py --fixture</c>).</summary>
public class CadLevelsTests
{
    private const string Two = "# levels\nlivello\t1\ta.glb\t100\t4\t0.50\t0.50\nlivello\t2\ta.lod2.glb\t20\t3\t12.25\t40.00\nfermo\t2\ttorre/rinculo\nfermo\t2\tnastro\n";

    [Fact]
    public void ATableIsReadWithAPointAndItsFrozenNames()
    {
        var levels = CadLevels.Parse(Two.Replace("\n", "\r\n"), "a.livelli.txt");
        Assert.Equal(2, levels.Length);
        Assert.Equal((1, "a.glb", 100, 4, 0.5f, 0.5f), (levels[0].Number, levels[0].File, levels[0].Triangles, levels[0].Bones, levels[0].ErrorMm, levels[0].OutlineMm));
        Assert.Empty(levels[0].Frozen);
        Assert.Equal((2, "a.lod2.glb", 20, 3, 12.25f, 40f), (levels[1].Number, levels[1].File, levels[1].Triangles, levels[1].Bones, levels[1].ErrorMm, levels[1].OutlineMm));
        Assert.Equal(["torre/rinculo", "nastro"], levels[1].Frozen);
    }

    [Theory]
    [InlineData("", "no level")]
    [InlineData("livello\t1\ta.glb\t100\t4\t0\n", "expected")]
    [InlineData("livello\t2\ta.glb\t100\t4\t0\t0\n", "level 1 expected")]
    [InlineData("livello\t1\t../a.glb\t100\t4\t0\t0\n", "no file name")]
    [InlineData("livello\t1\ta.glb\t0\t4\t0\t0\n", "without triangles")]
    [InlineData("livello\t1\ta.glb\t-3\t4\t0\t0\n", "no count")]
    [InlineData("livello\t1\ta.glb\t100\t4\t0,5\t1\n", "no distance")]
    [InlineData("livello\t1\ta.glb\t100\t4\tNaN\t1\n", "no distance")]
    [InlineData("livello\t1\ta.glb\t100\t4\t1\t1\nlivello\t2\tb.glb\t100\t4\t2\t2\n", "no fewer triangles")]
    [InlineData("livello\t1\ta.glb\t100\t4\t2\t2\nlivello\t2\tb.glb\t10\t4\t1\t2\n", "errors smaller")]
    [InlineData("fermo\t1\tx\n", "no level 1 before")]
    [InlineData("livello\t1\ta.glb\t100\t4\t0\t0\nfermo\t1\t\n", "expected")]
    [InlineData("altro\n", "unknown record")]
    public void ABrokenTableIsRefused(string text, string message)
    {
        var e = Assert.Throws<CadFormatException>(() => CadLevels.Parse(text, "a.livelli.txt"));
        Assert.Equal("a.livelli.txt", e.FileName);
        Assert.Contains(message, e.Message);
    }

    /// <summary>The fixture's levels are the glbs beside them: the counts are true and every piece is named as level 1's are.</summary>
    [Fact]
    public void TheFixtureTableNamesItsFiles()
    {
        var folder = Path.GetFullPath(Path.Combine(Rts.Sim.Data.DataPaths.FindDataRoot(), "..", "tests", "Rts.Client.Tests", "Fixtures", "cad", "light", "banco_prova"));
        var levels = CadLevels.Load(folder, "banco_prova");
        Assert.True(levels.Length >= 2);
        Assert.Equal("banco_prova.glb", levels[0].File);
        foreach (var level in levels)
        {
            var glb = GlbReader.Read(Path.Combine(folder, level.File));
            Assert.Equal(level.Triangles, glb.Triangles);
            Assert.All(glb.Pieces, p => Assert.EndsWith(p.Path.EndsWith("_squadra", StringComparison.Ordinal) ? "guscio_squadra" : "guscio", p.Path));
            foreach (var frozen in level.Frozen) Assert.DoesNotContain(glb.Pieces, p => p.Path.StartsWith(frozen + "/", StringComparison.Ordinal));
        }
        Assert.Empty(CadLevels.Load(folder, "nessuno"));
    }
}
