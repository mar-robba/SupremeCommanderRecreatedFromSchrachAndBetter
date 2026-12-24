using System.Diagnostics;
using Rts.Platform.Media;

namespace Rts.Platform;

/// <summary>
/// (VK4) A window that is only a size: no window library, no screen, no desktop needed. Pictures taken by a program
/// (<c>--gfx vk --hidden --screenshot F.png</c>) and the tests draw behind it. It never asks to close.
/// </summary>
public sealed class SizeOnlyWindow : IWindow
{
    private readonly FramePace _pace = new();
    private WindowFlags _flags;
    private int _width, _height;
    private bool _open;

    /// <summary>Pixels of the card in one of the window, as on a screen with a scale.</summary>
    public float CardScale { get; init; } = 1;

    public void Open(int width, int height, string title) => (_width, _height, _open) = (width, height, true);
    public void Close() => _open = false;
    public bool ShouldClose() => false;
    public bool IsReady() => _open;
    public bool IsFocused() => false;
    public void SetFlagsBeforeOpen(WindowFlags flags) => _flags = flags;
    public bool HasFlag(WindowFlags flag) => (_flags & flag) == flag;
    public void AddFlag(WindowFlags flag) => _flags |= flag;
    public void RemoveFlag(WindowFlags flag) => _flags &= ~flag;
    public void ToggleBorderless() => _flags ^= WindowFlags.BorderlessWindowMode;
    public int Width() => _width;
    public int Height() => _height;
    public int RenderWidth() => (int)(_width * CardScale);
    public int RenderHeight() => (int)(_height * CardScale);
    public void SetSize(int width, int height) => (_width, _height) = (width, height);
    public void SetPosition(int x, int y) { }
    public void SetIcon(Picture icon) { }
    public int Monitor() => 0;
    public int MonitorWidth(int monitor) => _width;
    public int MonitorHeight(int monitor) => _height;
    public void BeginFrame() { }
    public void EndFrame() => _pace.EndFrame();
    public void SetTargetFps(int fps) => _pace.Target = fps;
    public int Fps() => _pace.Fps;
    public float FrameTime() => _pace.FrameTime;
    /// <summary>The clock stands at this second instead of going on (null = it goes).</summary>
    public double? Stopped { get; set; }
    public double Time() => Stopped ?? _pace.Time;
    public void WarningsOnly() { }
}

/// <summary>(VK4) The real clock of a window: frame cap, frame time, frames per second.</summary>
public sealed class FramePace
{
    private readonly long _start = Stopwatch.GetTimestamp();
    private double _last, _second;
    private int _frames;

    /// <summary>Frames per second at most; 0 = no limit.</summary>
    public int Target { get; set; }
    public int Fps { get; private set; }
    /// <summary>Seconds from the end of the frame before to the end of the last one, the wait included.</summary>
    public float FrameTime { get; private set; }
    public double Time => Stopwatch.GetElapsedTime(_start).TotalSeconds;

    /// <summary>Waits for the cap. The system wakes a sleeper up to a millisecond late: the rest is waited awake.</summary>
    public void EndFrame()
    {
        if (Target > 0)
        {
            double due = _last + 1.0 / Target;
            int sleep = (int)((due - Time) * 1000) - 1;
            if (sleep > 0) Thread.Sleep(sleep);
            while (Time < due) Thread.SpinWait(50);
        }
        double now = Time;
        FrameTime = (float)(now - _last);
        _last = now;
        _frames++;
        if (now - _second < 1) return;
        Fps = (int)Math.Round(_frames / (now - _second));
        (_second, _frames) = (now, 0);
    }
}
