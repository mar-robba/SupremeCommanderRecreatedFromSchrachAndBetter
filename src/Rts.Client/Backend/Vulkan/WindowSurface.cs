using Rts.Gpu;
using Rts.Platform;

namespace Rts.Client;

/// <summary>(VK4) The window as <c>Rts.Gpu</c> asks for it: <c>Rts.Platform</c> and <c>Rts.Gpu</c> do not know each other. The laboratory compiles this file too.</summary>
public sealed class WindowSurface(SdlWindow window) : IGpuSurfaceSource
{
    public IReadOnlyList<string> InstanceExtensions => SdlWindow.VulkanExtensions;
    public ulong CreateSurface(nint instance) => window.VulkanSurface(instance);
    public (int Width, int Height) PixelSize => window.PixelSize;
}
