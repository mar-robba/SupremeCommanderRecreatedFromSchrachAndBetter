using Rts.Client.Rendering;
using Rts.Client.Rendering.Materials;
using Rts.Client.ShaderData;

namespace Rts.Client.Tests;

public class UnitSkinsTests
{
    [Fact]
    public void EveryLayerOfTheAtlasIsOnTheCard() => UnitGpu.Run(device =>
    {
        using var skins = new UnitSkins(device);
        Assert.Equal(MaterialBlock.Classes, UnitMaterials.ClassCount);
        Assert.InRange(DetailLayers.All.Count, 1, MaterialBlock.MaxLayers);
        var numbers = DetailLayers.All.Select(l => skins.Made.Layers[l.Index].Pattern).ToArray();
        Assert.DoesNotContain(0u, numbers);
        Assert.Equal(numbers.Length, numbers.Distinct().Count());
        Assert.All(DetailLayers.All, l => Assert.Equal((DetailLayers.Mode(l), DetailLayers.BumpDepth(l)), ((int)skins.Made.Layers[l.Index].Mode, skins.Made.Layers[l.Index].Bump)));
        Assert.Contains(skins.Made.Wear, numbers);
        Assert.Contains(skins.Made.Grime, numbers);
    });
}
