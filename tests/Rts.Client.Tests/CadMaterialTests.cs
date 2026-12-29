using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.ShaderData;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>(TX1) What a textured corner and a material carry to the shaders.</summary>
public class CadMaterialTests
{
    [Fact]
    public void ATexturedCornerKeepsPlaceAndMaterialAndReadsAsNoSkin()
    {
        var uv = new Vector2(-3.25f, 17.000123f);
        SkinVertex v = SkinVertex.Textured(2, uv);
        SkinVertex[] skins = [v, new SkinVertex { Skin = 0x0001_0203, Place = 7 }];

        CadMaterialPool.Renumber(skins, [5, 9]);

        Assert.Equal(9u << 16, skins[0].Skin); // no layer, not closed, row 9
        Assert.Equal(uv, new Vector2(BitConverter.UInt32BitsToSingle(skins[0].Edges01), BitConverter.UInt32BitsToSingle(skins[0].Edges23)));
        Assert.Equal((0x0001_0203u, 7u), (skins[1].Skin, skins[1].Place)); // an ordinary corner stays as it is
    }

    [Fact]
    public void AMaterialRowHasGammaEncodedColoursAndNoMapWhereThereIsNoImage()
    {
        var image = new CadImage();
        var surface = new CadSurface { BaseColour = new Vector4(0.5f, 0, 1, 1), Roughness = 0.4f, Metallic = 0.9f, NormalScale = 0.7f, Base = image };

        var row = CadMaterialRow.Of(surface, m => m == null ? CadMaterialRow.NoMap : 11u, 3);

        Assert.Equal(0.7354f, row.Base.X, 3); // linear 0.5
        Assert.Equal((0f, 0.7f), (row.Base.Y, row.Emissive.W));
        Assert.Equal(1f, row.Base.Z, 5);
        Assert.Equal((11u, CadMaterialRow.NoMap, CadMaterialRow.NoMap, CadMaterialRow.NoMap), (row.BaseMap, row.NormalMap, row.OrmMap, row.GlowMap));
        Assert.Equal((0.4f, 0.9f, 3u), (row.Rough, row.Metal, row.Smoothing));
        Assert.Equal(64, System.Runtime.CompilerServices.Unsafe.SizeOf<CadMaterialRow>()); // std430 of cad-material.glsl
    }

    /// <summary>A hand-made glb through <see cref="ModelMesh.Jointed"/>: its corners carry 1 + the place of their material in the
    /// model's own list, one number for a material used twice, and their places on the images.</summary>
    [Fact]
    public void JointedNumbersTheMaterialsOfTexturedCorners()
    {
        string dir = Directory.CreateTempSubdirectory("cadmat").FullName;
        try
        {
            var g = new TestGlb();
            int red = g.Painted("Rosso", g.Image(TestImages.Png(4, 4))), grey = g.Painted("Grigio", g.Image(TestImages.Png(4, 4, 100, 100)));
            g.Node("a", mesh: g.Mesh(red, uv: true));
            g.Node("b", mesh: g.Mesh(grey, uv: true));
            g.Node("c", mesh: g.Mesh(red, uv: true));
            File.WriteAllBytes(Path.Combine(dir, "prova.glb"), g.Build());
            var a = CadAsset.Load("prova", dir);
            ModelMesh mesh = ModelMesh.Jointed(Blueprint, CadMesh.Build(a, 1, UnitModels.CadColors(a), keep: true));

            Assert.Equal(2, mesh.Surfaces.Count);
            Assert.Equal(9, mesh.Skins.Length);
            var skins = mesh.Skins.ToArray();
            Assert.All(skins, v => Assert.Equal((SkinVertex.TexturedPlace, 0u), (v.Place, v.Skin & 0xFFFF)));
            Assert.Equal([1u, 1, 1, 2, 2, 2, 1, 1, 1], skins.Select(v => v.Skin >> 16));
            Vector2[] places = [new(0, 0), new(1, 0), new(0, 1)];
            Assert.Equal(Enumerable.Range(0, 9).Select(i => places[i % 3]),
                skins.Select(v => new Vector2(BitConverter.UInt32BitsToSingle(v.Edges01), BitConverter.UInt32BitsToSingle(v.Edges23))));
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>The marker of a textured corner is one no other corner has: not the halves of any number, and none of a model
    /// of the CAD exporter.</summary>
    [Fact]
    public void OnlyATexturedCornerHasTheTexturedPlace()
    {
        Assert.Equal(uint.MaxValue, SkinVertex.Textured(1, default).Place);
        foreach (float odd in new[] { float.NaN, -float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MinValue, -1f })
            Assert.NotEqual(SkinVertex.TexturedPlace, SkinVertex.Halves(odd, odd));

        string folder = Path.GetFullPath(Path.Combine(DataPaths.FindDataRoot(), "..", "tests", "Rts.Client.Tests", "Fixtures", "cad", "light", "banco_prova"));
        var a = CadAsset.Load("banco_prova", folder);
        ModelMesh mesh = ModelMesh.Jointed(Blueprint, CadMesh.Build(a, 1, UnitModels.CadColors(a), keep: true));
        Assert.Empty(mesh.Surfaces);
        Assert.All(mesh.Skins.ToArray(), v => Assert.NotEqual(SkinVertex.TexturedPlace, v.Place));
    }

    static readonly Rts.Sim.Data.UnitBlueprint Blueprint = Rts.Sim.Data.BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir)[0];
}
