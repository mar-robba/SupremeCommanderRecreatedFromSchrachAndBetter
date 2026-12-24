using Rts.Client.Rendering;

namespace Rts.Client.Tests;

/// <summary>(VK5) The arithmetic of the ground on Vulkan.</summary>
[Collection("HotkeyTable")] // TerrainRenderer.ForceLod is of the whole process
public class SceneMapTests
{
    /// <summary>A cell of the chosen level is at most as many pixels wide as allowed, one of the next would be wider.</summary>
    [Fact]
    public void ThePieceTakesTheCoarsestLevelWhoseCellsAreSmallEnough()
    {
        const float pixelsAtOne = 1300; // 1080 lines at 45 degrees
        int before = 0;
        for (float distance = 1; distance < 6000; distance *= 1.1f)
        {
            int level = SceneMap.LevelAt(distance, pixelsAtOne);
            float Pixels(int l) => (1 << l) * pixelsAtOne / distance;
            Assert.InRange(level, before, 3);
            if (level > 0) Assert.True(Pixels(level) <= TerrainRenderer.LodCellPixels);
            if (level < 3) Assert.True(Pixels(level + 1) > TerrainRenderer.LodCellPixels);
            before = level;
        }
        Assert.Equal(3, before);
        Assert.Equal(0, SceneMap.LevelAt(0, pixelsAtOne)); // the camera inside the piece
    }

    [Fact]
    public void AHalvedTextureIsTheRoundedMeanOfFour()
    {
        byte[] four = [0, 10, 255, 1, 1, 10, 255, 1, 0, 20, 255, 1, 1, 20, 255, 0]; // 2 x 2
        Assert.Equal([1, 15, 255, 1], SceneMap.Halved(four, 2, 2));
        // One row left: it halves in width only, and stays one texel at the end.
        Assert.Equal([5, 0, 0, 0, 100, 0, 0, 0], SceneMap.Halved([0, 0, 0, 0, 10, 0, 0, 0, 100, 0, 0, 0, 100, 0, 0, 0], 4, 1));
        Assert.Equal([7, 8, 9, 10], SceneMap.Halved([7, 8, 9, 10], 1, 1));
    }
}
