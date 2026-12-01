namespace Rts.Client;

/// <summary>User camera options (Settings → Gameplay, applied by <see cref="Menus.GraphicsSettings"/>), read by
/// <see cref="RtsCamera"/> every frame. Defaults = the behavior before these settings existed.</summary>
public static class CameraSettings
{
    /// <summary>Pan when the mouse touches the screen edge.</summary>
    public static bool EdgeScroll = true;
    /// <summary>Keyboard / edge pan speed multiplier (0.5..2).</summary>
    public static float PanSpeed = 1f;
    /// <summary>Mouse-wheel zoom step multiplier (0.5..2).</summary>
    public static float ZoomSpeed = 1f;
    /// <summary>(V11) What the wheel zoom does with the point under the cursor (default Bar, owner 2026-12-01;
    /// Settings → Gameplay "Wheel zoom").</summary>
    public static ZoomToCursorMode ZoomToCursor = ZoomToCursorMode.Bar;
}

/// <summary>(V11) Wheel-zoom behaviour: Recentre = zooming in moves the view centre onto the point under the
/// cursor, zooming out keeps the centre; KeepUnderCursor = the point under the cursor stays under it (before V11);
/// Bar = BAR's spring camera: zooming in moves the camera along the ray through the cursor (the point stays under
/// it), zooming out from the centre, free tilt (Ctrl + wheel) independent of the zoom. Append-only (saved as int).</summary>
public enum ZoomToCursorMode { Recentre, KeepUnderCursor, Bar }
