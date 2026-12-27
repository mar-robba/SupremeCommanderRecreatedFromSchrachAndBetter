using Rts.Platform.Media;

namespace Rts.Platform;

/// <summary>What the window is asked to be. The numbers are GLFW's through raylib; a backend with others translates.</summary>
[Flags]
public enum WindowFlags
{
    None = 0,
    ResizableWindow = 0x4,
    Msaa4xHint = 0x20,
    VSyncHint = 0x40,
    HiddenWindow = 0x80,
    BorderlessWindowMode = 0x8000,
}

/// <summary>The one window of the program, its frames and its real clock.</summary>
public interface IWindow
{
    /// <summary>Opens the window; the flags for it are given before with <see cref="SetFlagsBeforeOpen"/>. The title in ASCII: SDL3 garbles the rest on X11.</summary>
    void Open(int width, int height, string title);
    void Close();
    bool ShouldClose();
    bool IsReady();
    bool IsFocused();
    void SetFlagsBeforeOpen(WindowFlags flags);
    bool HasFlag(WindowFlags flag);
    void AddFlag(WindowFlags flag);
    void RemoveFlag(WindowFlags flag);
    void ToggleBorderless();
    /// <summary>Size of the window in the pixels of the interface and of the mouse.</summary>
    int Width();
    int Height();
    /// <summary>Size in the pixels of the card, larger than <see cref="Width"/> on a scaled desktop.</summary>
    int RenderWidth();
    int RenderHeight();
    void SetSize(int width, int height);
    /// <summary>Puts the window at a place of the screen it is on, counted from that screen's corner. Wayland lets no program do it.</summary>
    void SetPosition(int x, int y);
    /// <summary>The icon in the title bar and the task list, where the desktop shows one.</summary>
    void SetIcon(Picture icon);
    int Monitor();
    int MonitorWidth(int monitor);
    int MonitorHeight(int monitor);
    void BeginFrame();
    /// <summary>Shows the picture, waits for the frame cap, then reads the input of the next frame.</summary>
    void EndFrame();
    /// <summary>Frames per second at most; 0 = no limit.</summary>
    void SetTargetFps(int fps);
    int Fps();
    /// <summary>Real seconds the last frame took. What is drawn uses FrameClock.</summary>
    float FrameTime();
    /// <summary>Real seconds since the window opened.</summary>
    double Time();
    /// <summary>The library writes warnings and errors to the console, not its news.</summary>
    void WarningsOnly();
}
