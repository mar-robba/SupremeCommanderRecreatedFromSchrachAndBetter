using Rts.Client.Rendering;

namespace Rts.Client.Tests;

/// <summary>(Owner session 2026-12-01) F2 turns the strategic icons off: no icon fade, unit meshes at any distance;
/// props keep their own fade.</summary>
public class StrategicIconsToggleTests
{
    [Fact]
    public void IconsOffKeepUnitMeshesAtAnyZoom()
    {
        float far = IconRenderer.HideMeshDistance * 4;
        Assert.True(IconRenderer.Enabled);
        Assert.Equal(1f, IconRenderer.IconFade(far));
        Assert.False(IconRenderer.MeshesVisible(far));
        Assert.Equal(0f, UnitRenderer.UnitMeshFade(far));
        try
        {
            IconRenderer.Enabled = false;
            Assert.Equal(0f, IconRenderer.IconFade(far));
            Assert.True(IconRenderer.MeshesVisible(far));
            Assert.Equal(1f, UnitRenderer.UnitMeshFade(far));
            Assert.Equal(0f, UnitRenderer.MeshFade(far)); // props still fade out
        }
        finally { IconRenderer.Enabled = true; }
    }
}
