namespace Rts.Gpu;

/// <summary>A call of the graphics driver failed, or this layer was used wrongly.</summary>
public class GpuException(string message) : Exception(message);

/// <summary>There is no card this layer can use. The message is written for the player: card, and what is missing.</summary>
public sealed class GpuUnavailableException(string message) : GpuException(message);

/// <summary>The window's surface was lost while the program ran, and the window gives no other: nothing more can be shown. The device still answers.</summary>
public sealed class GpuSurfaceLostException(string reason) : GpuException("The window can no longer be drawn to: " + reason);

/// <summary>The device is lost: nothing more can be drawn. <see cref="Report"/> says what was running.</summary>
public sealed class GpuDeviceLostException(GpuLostReport report) : GpuException("The graphics device was lost: " + report.Reason)
{
    public GpuLostReport Report { get; } = report;
}
