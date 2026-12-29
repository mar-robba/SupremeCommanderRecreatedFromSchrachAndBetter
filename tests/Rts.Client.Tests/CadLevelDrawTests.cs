using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.ShaderData;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>(Track C, S3) Drawing the levels of detail, on the committed light fixture: what goes to the card, which level a size in
/// pixels gets, and a model without levels.</summary>
public class CadLevelDrawTests
{
    static readonly BlueprintDb Blueprints = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    static string Folder => Path.GetFullPath(Path.Combine(DataPaths.FindDataRoot(), "..", "tests", "Rts.Client.Tests", "Fixtures", "cad", "light", "banco_prova"));

    static CadAsset Asset(string folder) => CadAsset.Load("banco_prova", folder);

    static (CadMesh Cad, ModelMesh Mesh) OnCard(CadAsset a, (CadLevel Level, CadAsset Asset)[] levels, float scale)
    {
        CadMesh cad = CadMesh.Build(a, scale, UnitModels.CadColors(a), keep: true, levels);
        return (cad, ModelMesh.Jointed(Blueprints[0], cad));
    }

    [Fact]
    public void EachLevelIsARunOfTheModelWithItsErrorInGameUnits()
    {
        const float scale = 2;
        CadAsset a = Asset(Folder);
        var levels = CadLevels.Drawable(a);
        Assert.NotEmpty(levels);
        var (cad, mesh) = OnCard(a, levels, scale);
        ModelRow row = mesh.Row;
        Assert.Empty(cad.Coarse);
        Assert.Equal(1 + levels.Length, (int)row.LevelCount);
        Assert.Equal((uint)a.Glb.Triangles * 3, row.Levels[0].IndexCount);
        Assert.Equal((0f, 0u), (row.Levels[0].Error, row.Levels[0].FirstVertex));
        for (int k = 1; k < row.LevelCount; k++)
        {
            var (level, asset) = levels[k - 1];
            LevelRow run = row.Levels[k], before = row.Levels[k - 1];
            Assert.Equal(before.FirstIndex + before.IndexCount, run.FirstIndex);
            Assert.Equal((uint)level.Triangles * 3, run.IndexCount);
            Assert.Equal(level.ErrorMm / 1000 * scale, run.Error, 6);
            uint vertices = (uint)mesh.Vertices.Length - run.FirstVertex;
            if (k + 1 < row.LevelCount) vertices = row.Levels[k + 1].FirstVertex - run.FirstVertex;
            foreach (uint corner in mesh.Indices.Slice((int)run.FirstIndex, (int)run.IndexCount)) Assert.InRange(corner, 0u, vertices - 1);
            // every corner hangs on a bone of the model's one row of bones, the node of its piece
            var nodes = asset.Glb.Pieces.Select(p => asset.NodeOfPiece[p.Index]).ToHashSet();
            foreach (ref readonly UnitVertex v in mesh.Vertices.Slice((int)run.FirstVertex, (int)vertices))
                Assert.Contains(cad.NodeOfBone[v.Bone - UnitVertex.FirstMoving], nodes);
            Assert.All(level.Frozen, joint => Assert.DoesNotContain(a.NodeIndex(joint), nodes));
        }
        Assert.Equal((uint)cad.NodeOfBone.Length, row.BoneCount);
        Assert.Equal(a.Skeleton.NodeOfBone, cad.NodeOfBone.Take(a.Skeleton.Bones)); // the skeleton's bones stay where they were
        Assert.Equal(mesh.Vertices.Length, mesh.Skins.Length);
    }

    /// <summary>The level goes by the pixels its error covers, one under <see cref="UnitLod.Band"/> to go coarser and one over it to come back:
    /// a unit at a threshold keeps the level it had.</summary>
    [Fact]
    public void TheLevelFollowsTheSizeInPixelsWithABand()
    {
        CadAsset a = Asset(Folder);
        ModelRow row = OnCard(a, CadLevels.Drawable(a), 1).Mesh.Row;
        const float pixels = 1304; // 1080 lines, FovY 45
        float one = row.Levels[1].Error * pixels; // the distance at which the error of level 2 covers one pixel
        Assert.Equal(0, UnitSelection.LevelAt(row, 0, 0.5f * one, pixels));
        Assert.Equal(1, UnitSelection.LevelAt(row, 0, 2 * one, pixels));
        foreach (float near in (float[])[0.95f, 1.05f, 0.95f, 1.05f]) // trembling on the threshold
        {
            Assert.Equal(0, UnitSelection.LevelAt(row, 0, near * one, pixels));
            Assert.Equal(1, UnitSelection.LevelAt(row, 1, near * one, pixels));
        }
        Assert.Equal(1, UnitSelection.LevelAt(row, 0, one / (1 - UnitLod.Band) * 1.01f, pixels));
        Assert.Equal(0, UnitSelection.LevelAt(row, 1, one / (1 + UnitLod.Band) * 0.99f, pixels));
    }

    [Fact]
    public void AModelWithoutLevelsIsOneLevelAsBefore()
    {
        string copy = Copy("");
        try
        {
            File.Delete(Path.Combine(copy, "banco_prova.livelli.txt"));
            CadAsset a = Asset(copy);
            var levels = CadLevels.Drawable(a);
            Assert.Empty(levels);
            var (cad, mesh) = OnCard(a, levels, 1);
            Assert.Equal((1u, (uint)a.Skeleton.Bones), (mesh.Row.LevelCount, mesh.Row.BoneCount));
            Assert.Equal(a.Skeleton.NodeOfBone, cad.NodeOfBone);
            Assert.Equal(0, UnitSelection.LevelAt(mesh.Row, 0, 1e6f, 1304));
        }
        finally { Directory.Delete(Path.GetDirectoryName(copy)!, recursive: true); }
    }

    /// <summary>A table made from another glb, or a level that is not there: the model is drawn without levels, not refused.</summary>
    [Theory]
    [InlineData("livello\t1\tbanco_prova.glb\t999\t4\t0\t0\n")]
    [InlineData("livello\t1\tbanco_prova.glb\t164\t4\t0\t0\nlivello\t2\tmanca.glb\t10\t3\t1\t1\n")]
    [InlineData("altro\n")]
    public void ABadTableGivesNoLevels(string table)
    {
        string copy = Copy("");
        try
        {
            File.WriteAllText(Path.Combine(copy, "banco_prova.livelli.txt"), table);
            Assert.Empty(CadLevels.Drawable(Asset(copy)));
        }
        finally { Directory.Delete(Path.GetDirectoryName(copy)!, recursive: true); }
    }

    /// <summary><c>--cad-dir</c>: the folder that alone has levels is drawn; else <c>data/</c> comes first, as ever.</summary>
    [Fact]
    public void AFolderWithLevelsWinsOverOneWithout()
    {
        string light = Copy("light"), plain = Copy("plain");
        try
        {
            File.Delete(Path.Combine(plain, "banco_prova.livelli.txt"));
            string Root(string model) => Path.GetDirectoryName(model)!;
            Assert.Equal(light, CadAsset.Dir("banco_prova", Root(plain), Root(light)));
            Assert.Equal(light, CadAsset.Dir("banco_prova", Root(light), Root(plain)));
            Assert.Equal(plain, CadAsset.Dir("banco_prova", Root(plain), Root(plain)));
            Assert.Equal(plain, CadAsset.Dir("banco_prova", Root(plain), null));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(light)!, recursive: true);
            Directory.Delete(Path.GetDirectoryName(plain)!, recursive: true);
        }
    }

    /// <summary>A copy of the fixture, in a folder of its own.</summary>
    static string Copy(string tag)
    {
        string to = Path.Combine(Directory.CreateTempSubdirectory("cadlevels" + tag).FullName, "banco_prova");
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(Folder)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        return to;
    }
}
