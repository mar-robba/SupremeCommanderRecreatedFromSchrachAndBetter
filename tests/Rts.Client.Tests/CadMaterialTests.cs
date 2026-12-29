using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.ShaderData;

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
        Assert.Equal((0f, 1f, 0.7f), (row.Base.Y, row.Base.Z, row.Emissive.W));
        Assert.Equal((11u, CadMaterialRow.NoMap, CadMaterialRow.NoMap, CadMaterialRow.NoMap), (row.BaseMap, row.NormalMap, row.OrmMap, row.GlowMap));
        Assert.Equal((0.4f, 0.9f, 3u), (row.Rough, row.Metal, row.Sampler));
        Assert.Equal(64, System.Runtime.CompilerServices.Unsafe.SizeOf<CadMaterialRow>()); // std430 of cad-material.glsl
    }
}
