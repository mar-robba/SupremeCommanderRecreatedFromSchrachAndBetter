using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK1) The door to the window: the game asks here, never a library. What each call means: <see cref="IWindow"/>.</summary>
public static class GameWindow
{
    /// <summary>The library behind the door.</summary>
    public static IWindow Backend = new RaylibWindow();

    public static void Open(int width, int height, string title) => Backend.Open(width, height, title);
    public static void Close() => Backend.Close();
    public static bool ShouldClose() => Backend.ShouldClose();
    public static bool IsReady() => Backend.IsReady();
    public static bool IsFocused() => Backend.IsFocused();
    public static void SetFlagsBeforeOpen(WindowFlags flags) => Backend.SetFlagsBeforeOpen(flags);
    public static bool HasFlag(WindowFlags flag) => Backend.HasFlag(flag);
    public static void AddFlag(WindowFlags flag) => Backend.AddFlag(flag);
    public static void RemoveFlag(WindowFlags flag) => Backend.RemoveFlag(flag);
    public static void ToggleBorderless() => Backend.ToggleBorderless();
    public static int Width() => Backend.Width();
    public static int Height() => Backend.Height();
    public static int RenderWidth() => Backend.RenderWidth();
    public static int RenderHeight() => Backend.RenderHeight();
    public static void SetSize(int width, int height) => Backend.SetSize(width, height);
    public static void SetPosition(int x, int y) => Backend.SetPosition(x, y);
    public static void SetIcon(Picture icon) => Backend.SetIcon(icon);
    public static int Monitor() => Backend.Monitor();
    public static int MonitorWidth(int monitor) => Backend.MonitorWidth(monitor);
    public static int MonitorHeight(int monitor) => Backend.MonitorHeight(monitor);
    public static void BeginFrame() => Backend.BeginFrame();
    public static void EndFrame() => Backend.EndFrame();
    public static void SetTargetFps(int fps) => Backend.SetTargetFps(fps);
    public static int Fps() => Backend.Fps();
    public static float FrameTime() => Backend.FrameTime();
    public static double Time() => Backend.Time();
    public static void WarningsOnly() => Backend.WarningsOnly();
}
