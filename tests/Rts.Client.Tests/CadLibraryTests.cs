using System.Numerics;
using Raylib_cs;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;

namespace Rts.Client.Tests;

/// <summary>(Track C, G1) Any model folder of the owner's library loads as it is: no <c>model.json</c>, tracks in the sheet, a folder
/// outside <c>data/</c> (CadManifest.Default, CadBelt.cs, CadAsset.cs; rendering.md "CAD models").</summary>
public class CadLibraryTests
{
    private const string Belt = "cingolo\tnastro\tcarrello\t100 200 0\t2 0 0\t0 0 1\t0,0;10,0;10.5,5;0,5\t0\t-50\t50\n";
    private const string Joint = "giunto\tcarrello\t-\trotazione\t0 0 0\t0 1 0\t0\t-5\t5\n";

    private static KinematicSheet Parse(string text) => KinematicSheet.Parse("# prova\n" + text, "prova.txt", 6);

    [Fact]
    public void TheLauncherCarrierHasTwelveTracks()
    {
        var path = Path.Combine(Rts.Sim.Data.DataPaths.FindDataRoot(), "..", "tests", "Rts.Client.Tests", "Fixtures", "cad", "propulsione_lanciatore.cinematica.txt");
        var s = KinematicSheet.Load(path, 1361);
        Assert.Equal((147, 12, 456, 366), (s.Joints.Length, s.Belts.Length, s.Belts.Sum(b => b.Pads.Length), s.KeyCount));
        Assert.All(s.Belts, b =>
        {
            Assert.Equal(b.Pads.OrderBy(p => p.S), b.Pads);
            Assert.All(b.Pads.SelectMany(p => p.Pieces), i => Assert.Equal(b.Parent, s.PieceJoint[i])); // they stand still on it
            Assert.Equal(0, Vector3.Dot(b.Ahead, b.Up), 1e-4f);
        });
    }

    [Fact]
    public void ATrackIsKeptAsDataAndAClipMayMoveIt()
    {
        var s = Parse(Joint + "pezzo\t0\tcarrello\n" + Belt + "pattino\tnastro\t2,3\t0.0\t0\t0\t3.14\npattino\tnastro\t4\t12.5\t10\t2\t1.6\n"
            + "clip\tgiro\t2\t1\nchiave\tgiro\tnastro\t0\t0\tlineare\nchiave\tgiro\tnastro\t2\t40\tlineare\nchiave\tgiro\tcarrello\t1\t3\tmorbida\n");
        var b = Assert.Single(s.Belts);
        Assert.Equal(("carrello", new Vector3(100, 200, 0), Vector3.UnitX, 4, new Vector2(10.5f, 5)), (b.Parent, b.OriginMm, b.Ahead, b.Path.Length, b.Path[2]));
        Assert.Equal([2, 3], b.Pads[0].Pieces);
        Assert.Equal((12.5f, 10f, 2f, 1.6f), (b.Pads[1].S, b.Pads[1].X0, b.Pads[1].Z0, b.Pads[1].Angle));
        Assert.Equal([0, 2, 3, 4], s.PieceJoint.Keys.Order());
        var clip = Assert.Single(s.Clips);
        Assert.Equal(("carrello", "nastro"), (Assert.Single(clip.Tracks).Joint, Assert.Single(clip.BeltTracks).Belt));
        Assert.Equal(3, s.KeyCount);
    }

    [Theory]
    [InlineData("pattino\tnastro\t9\t0\t0\t0\t0\n", "line 4", "'9' is not a piece")]
    [InlineData("pattino\taltro\t1\t0\t0\t0\t0\n", "line 4", "unknown track 'altro'")]
    [InlineData("pattino\tnastro\t1,1\t0\t0\t0\t0\n", "line 4", "listed twice")]
    [InlineData("pattino\tnastro\t1\t0\t0\t0\n", "line 4", "7 expected")]
    [InlineData("cingolo\tnastro\t-\t0 0 0\t1 0 0\t0 0 1\t0,0;1,0;1,1\t0\t0\t0\n", "line 4", "declared twice")]
    [InlineData("cingolo\tb\tmai\t0 0 0\t1 0 0\t0 0 1\t0,0;1,0;1,1\t0\t0\t0\n", "line 4", "unknown parent 'mai'")]
    [InlineData("cingolo\tb\t-\t0 0 0\t1 0 0\t0 0 1\t0,0;1,0\t0\t0\t0\n", "line 4", "3 at least")]
    [InlineData("cingolo\tb\t-\t0 0 0\t0 0 0\t0 0 1\t0,0;1,0;1,1\t0\t0\t0\n", "line 4", "zero ahead axis")]
    public void ABrokenTrackIsRefusedWithItsLine(string line, string where, string what)
    {
        var e = Assert.Throws<CadFormatException>(() => Parse(Joint + Belt + line));
        Assert.Contains(where, e.Message);
        Assert.Contains(what, e.Message);
    }

    /// <summary>A folder NAME/ with a one-triangle model of one material, its sheet and nothing else.</summary>
    private static string Folder(string root, string name, string material, string sheet = "# prova\n")
    {
        string dir = Path.Combine(root, name);
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, name + ".glb"), SyntheticGlb.Build(j => j["nodes"]![1]!["name"] = material + "__0000__scafo/prova"));
        File.WriteAllText(Path.Combine(dir, name + ".cinematica.txt"), sheet);
        return dir;
    }

    [Fact]
    public void AModelWithoutAManifestLoadsAndDraws()
    {
        string root = Directory.CreateTempSubdirectory("rts-cad-").FullName;
        try
        {
            var a = CadAsset.Load("legnoso", Folder(root, "legnoso", "legno"));
            Assert.Equal((CadManifest.NeutralPalette, "static", 0, 0), (a.Manifest.PaletteOf("legno"), a.Manifest.FitBox, a.Manifest.Drivers.Count, a.TeamPiece.Count(t => t)));
            var chunk = Assert.Single(CadMesh.BuildChunks(a, 1f, UnitModels.CadColors(a)));
            Assert.Equal((1, UnitModels.CadPalette(CadManifest.NeutralPalette)), (chunk.Builder.TriangleCount, UnitModels.CadColors(a)[0]));
            // every piece on a joint: the whole model is the fit box
            var b = CadAsset.Load("mosso", Folder(root, "mosso", "canna", "# prova\n" + Joint + "pezzo\t0\tcarrello\n"));
            Assert.Equal(("all", "barrel"), (b.Manifest.FitBox, b.Manifest.PaletteOf("canna")));
            // a model.json that exists is checked as before
            File.WriteAllText(Path.Combine(root, "mosso", "model.json"), """{ "format": 1, "name": "mosso", "fallbackShape": "tank", "materials": { "gomma": "black" } }""");
            Assert.Throws<CadFormatException>(() => CadAsset.Load("mosso", Path.Combine(root, "mosso")));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void TheDefaultMaterialsAreTheTanksOwn()
    {
        var tank = CadManifest.Load(Path.Combine(CadAsset.Dir("carro_hover", CadAsset.Root, null), "model.json"));
        foreach (var (slot, palette) in CadManifest.LibrarySlots.Zip(CadManifest.DefaultPalette)) Assert.Equal(tank.PaletteOf(slot), palette);
    }

    [Fact]
    public void AFolderOutsideDataIsSeenOnlyWhenAskedFor()
    {
        string root = Directory.CreateTempSubdirectory("rts-cad-").FullName;
        try
        {
            string dir = Folder(root, "pesante", "corazza");
            Directory.CreateDirectory(Path.Combine(root, "vuota"));
            Assert.Null(CadAsset.ExtraRoot); // a normal run
            Assert.DoesNotContain("pesante", CadAsset.Names());
            Assert.Equal(CadAsset.Names().Append("pesante").Order(StringComparer.Ordinal), CadAsset.Names(CadAsset.Root, root));
            Assert.Equal(dir, CadAsset.Dir("pesante", CadAsset.Root, root));
            Assert.StartsWith(CadAsset.Root, CadAsset.Dir("pesante", CadAsset.Root, null));
            Assert.StartsWith(CadAsset.Root, CadAsset.Dir("carro_hover", CadAsset.Root, root));
        }
        finally { Directory.Delete(root, true); }
    }
}
