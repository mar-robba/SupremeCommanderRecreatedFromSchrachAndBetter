using Raylib_cs;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK1) The window on raylib (GLFW).</summary>
public sealed class RaylibWindow : IWindow
{
    public void Open(int width, int height, string title) => Raylib.InitWindow(width, height, title);
    public void Close() => Raylib.CloseWindow();
    public bool ShouldClose() => Raylib.WindowShouldClose();
    public bool IsReady() => Raylib.IsWindowReady();
    public bool IsFocused() => Raylib.IsWindowFocused();
    public void SetFlagsBeforeOpen(WindowFlags flags) => Raylib.SetConfigFlags(flags.Rl());
    public bool HasFlag(WindowFlags flag) => Raylib.IsWindowState(flag.Rl());
    public void AddFlag(WindowFlags flag) => Raylib.SetWindowState(flag.Rl());
    public void RemoveFlag(WindowFlags flag) => Raylib.ClearWindowState(flag.Rl());
    public void ToggleBorderless() => Raylib.ToggleBorderlessWindowed();
    public int Width() => Raylib.GetScreenWidth();
    public int Height() => Raylib.GetScreenHeight();
    public int RenderWidth() => Raylib.GetRenderWidth();
    public int RenderHeight() => Raylib.GetRenderHeight();
    public void SetSize(int width, int height) => Raylib.SetWindowSize(width, height);
    public void SetPosition(int x, int y)
    {
        var screen = Raylib.GetMonitorPosition(Raylib.GetCurrentMonitor());
        Raylib.SetWindowPosition((int)screen.X + x, (int)screen.Y + y);
    }
    public unsafe void SetIcon(Picture icon)
    {
        fixed (byte* p = icon.Rgba) Raylib.SetWindowIcon(MediaPicture.Borrow(icon, p));
    }
    public int Monitor() => Raylib.GetCurrentMonitor();
    public int MonitorWidth(int monitor) => Raylib.GetMonitorWidth(monitor);
    public int MonitorHeight(int monitor) => Raylib.GetMonitorHeight(monitor);
    public void BeginFrame() => Raylib.BeginDrawing();
    public void EndFrame() => Raylib.EndDrawing();
    public void SetTargetFps(int fps) => Raylib.SetTargetFPS(fps);
    public int Fps() => Raylib.GetFPS();
    public float FrameTime() => Raylib.GetFrameTime();
    public double Time() => Raylib.GetTime();
    public void WarningsOnly() => Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
}
