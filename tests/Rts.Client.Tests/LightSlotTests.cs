using Rts.Client.Rendering;
using Rts.Client.Rendering.Materials;

namespace Rts.Client.Tests;

/// <summary>(R1) Every texture the ground shader reads in one draw sits on a slot of its own. The light textures once
/// shared 12 and 13 with the strata weights, bound later: the ground was never lit, without any error.</summary>
public class LightSlotTests
{
    [Fact]
    public void GroundTexturesNeverShareASlot()
    {
        (string Name, int Slot)[] read =
        [
            ("lightData", Lights.DataSlot), ("lightIndex", Lights.IndexSlot),
            ("strataA", TerrainStrataGpu.SlotA), ("strataB", TerrainStrataGpu.SlotB),
            ("strataW1", TerrainRenderer.SlotW1), ("strataW2", TerrainRenderer.SlotW2),
            ("strataMacro", TerrainRenderer.SlotMacro), ("strataFar", TerrainRenderer.SlotFar),
            ("shadow map", ShadowMap.TextureSlot), ("self shadow", TerrainRenderer.SelfShadowSlot),
            ("fogPrev", FogRenderer.TexSlotPrev), ("fogCur", FogRenderer.TexSlotCur),
        ];
        foreach (var g in read.GroupBy(r => r.Slot))
            Assert.True(g.Count() == 1, $"slot {g.Key} is shared by {string.Join(", ", g.Select(r => r.Name))}");
    }

    [Fact]
    public void LightSlotsAreFreeInEveryShaderWithLights()
    {
        int[] others = [SkyLightGpu.TextureSlot, DetailTextures.TextureSlot, Lights.DepthSlot, 0, 1, 2, 3, 15];
        Assert.DoesNotContain(Lights.DataSlot, others);
        Assert.DoesNotContain(Lights.IndexSlot, others);
    }
}
