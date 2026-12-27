using Rts.Gpu;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK4) A window that is drawn by Vulkan: what a window is comes from the one inside, the picture from <see cref="VulkanFrame"/>.</summary>
public sealed class VulkanWindow(IWindow inside, GpuOptions options, VulkanDraw2D flat) : IWindow
{
    public void Open(int width, int height, string title)
    {
        try { inside.Open(width, height, title); }
        catch (WindowException)
        {
            GpuDevice.ListAdapters(); // without any driver SDL names a missing extension; this names the driver, and what to install
            throw;
        }
        try { Gfx.Frame = new VulkanFrame(options, flat, inside.HasFlag(WindowFlags.VSyncHint)); }
        catch { inside.Close(); throw; }
    }

    public void Close()
    {
        Gfx.Frame.Dispose();
        Gfx.Closed();
        inside.Close();
    }

    public void BeginFrame()
    {
        inside.BeginFrame();
        Gfx.Frame.Vsync = inside.HasFlag(WindowFlags.VSyncHint);
        Gfx.Frame.Begin(inside.RenderWidth(), inside.RenderHeight());
    }

    public void EndFrame()
    {
        Gfx.Frame.End();
        inside.EndFrame();
        if (UserInput.KeyPressed(Key.F12)) ShotCapture.Keep(Gfx.Frame.LastScreen()); // (VK8) here as raylib does it: what was seen, before the game answers the key
    }

    public bool ShouldClose() => inside.ShouldClose();
    public bool IsReady() => inside.IsReady();
    public bool IsFocused() => inside.IsFocused();
    public void SetFlagsBeforeOpen(WindowFlags flags) => inside.SetFlagsBeforeOpen(flags);
    public bool HasFlag(WindowFlags flag) => inside.HasFlag(flag);
    public void AddFlag(WindowFlags flag) => inside.AddFlag(flag);
    public void RemoveFlag(WindowFlags flag) => inside.RemoveFlag(flag);
    public void ToggleBorderless() => inside.ToggleBorderless();
    public int Width() => inside.Width();
    public int Height() => inside.Height();
    public int RenderWidth() => inside.RenderWidth();
    public int RenderHeight() => inside.RenderHeight();
    public void SetSize(int width, int height) => inside.SetSize(width, height);
    public void SetPosition(int x, int y) => inside.SetPosition(x, y);
    public void SetIcon(Picture icon) => inside.SetIcon(icon);
    public int Monitor() => inside.Monitor();
    public int MonitorWidth(int monitor) => inside.MonitorWidth(monitor);
    public int MonitorHeight(int monitor) => inside.MonitorHeight(monitor);
    public void SetTargetFps(int fps) => inside.SetTargetFps(fps);
    public int Fps() => inside.Fps();
    public float FrameTime() => inside.FrameTime();
    public double Time() => inside.Time();
    public void WarningsOnly() => inside.WarningsOnly();
}
