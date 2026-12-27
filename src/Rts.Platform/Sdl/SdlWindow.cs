using System.Runtime.InteropServices;
using Rts.Platform.Media;
using SDL;
using static SDL.SDL3;

namespace Rts.Platform;

/// <summary>The window system refuses: no desktop, or a desktop without Vulkan. The message is for the player.</summary>
public sealed class WindowException(string message) : Exception(message);

/// <summary>
/// (VK4) The window on SDL3, to be drawn on by Vulkan: whoever draws takes <see cref="VulkanExtensions"/>, <see cref="VulkanSurface"/> and
/// <see cref="PixelSize"/>. What the system says is read once per frame, in <see cref="EndFrame"/>, and holds for the whole frame.
/// X11 or Wayland is SDL's choice; the environment variable <c>SDL_VIDEO_DRIVER</c> (x11, wayland) is stronger.
/// </summary>
public sealed unsafe class SdlWindow : IWindow, IDisposable
{
    private const SDL_WindowFlags OutOfSight = SDL_WindowFlags.SDL_WINDOW_MINIMIZED | SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_OCCLUDED;
    /// <summary>Out of sight nothing waits for the screen: without a limit the loop would run a core hot for nobody.</summary>
    private const int UnseenFps = 60;

    private readonly FramePace _pace = new();
    private SDL_Window* _window;
    private WindowFlags _asked;
    private SDL_WindowFlags _is;
    private int _width, _height, _pixelWidth, _pixelHeight, _targetFps;
    private bool _closeAsked;

    public SdlInput Input { get; } = new();

    /// <summary>"x11", "wayland", "windows"; null: SDL's choice.</summary>
    public string? System { get; init; }

    /// <summary>False: the window never takes the keyboard (the laboratory: someone may be working on the same screen).</summary>
    public bool TakesKeyboard { get; init; } = true;

    public void Open(int width, int height, string title)
    {
        if (System != null) SDL_SetHint(SDL_HINT_VIDEO_DRIVER, System);
        SDL_SetHint(SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH, "1"); // the click that brings the window in front is a click
        SDL_SetHint(SDL_HINT_MOUSE_RELATIVE_SYSTEM_SCALE, "1"); // free look keeps the speed of the pointer
        SDL_SetHint(SDL_HINT_MOUSE_EMULATE_WARP_WITH_RELATIVE, "0"); // SdlInput does it
        SDL_SetHint(SDL_HINT_VIDEO_MINIMIZE_ON_FOCUS_LOSS, "0"); // full screen stays while the player works on another screen
        Ask(SdlLibrary.Start(SDL_InitFlags.SDL_INIT_VIDEO), "SDL_Init");
        var flags = SDL_WindowFlags.SDL_WINDOW_VULKAN | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY;
        if (HasFlag(WindowFlags.ResizableWindow)) flags |= SDL_WindowFlags.SDL_WINDOW_RESIZABLE;
        if (HasFlag(WindowFlags.HiddenWindow)) flags |= SDL_WindowFlags.SDL_WINDOW_HIDDEN;
        if (!TakesKeyboard) flags |= SDL_WindowFlags.SDL_WINDOW_NOT_FOCUSABLE;
        _window = SDL_CreateWindow(title, width, height, flags);
        Ask(_window != null, "SDL_CreateWindow");
        Input.Attach(_window);
        Pump();
    }

    private static void Ask(bool done, string call)
    {
        if (!done) throw new WindowException($"The game's window cannot be opened ({call}: {SDL_GetError()}).");
    }

    public void Close()
    {
        if (_window == null) return;
        Input.Attach(null);
        SDL_DestroyWindow(_window);
        _window = null;
        SdlLibrary.End(SDL_InitFlags.SDL_INIT_VIDEO);
    }

    public void Dispose() => Close();

    public void BeginFrame() { }

    public void EndFrame()
    {
        _pace.Target = Unseen && (_targetFps == 0 || _targetFps > UnseenFps) ? UnseenFps : _targetFps;
        _pace.EndFrame();
        Pump();
    }

    /// <summary>Takes what the system sent since the last call.</summary>
    public void Pump()
    {
        Input.NextFrame();
        SDL_Event e;
        while (SDL_PollEvent(&e))
        {
            _closeAsked |= e.Type is SDL_EventType.SDL_EVENT_QUIT or SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED;
            if (e.Type == SDL_EventType.SDL_EVENT_WINDOW_ENTER_FULLSCREEN) _asked |= WindowFlags.BorderlessWindowMode;
            if (e.Type == SDL_EventType.SDL_EVENT_WINDOW_LEAVE_FULLSCREEN) _asked &= ~WindowFlags.BorderlessWindowMode;
            Input.Take(e);
        }
        _is = SDL_GetWindowFlags(_window);
        int width, height;
        if (SDL_GetWindowSize(_window, &width, &height) && width > 0 && height > 0) (_width, _height) = (width, height);
        if (SDL_GetWindowSizeInPixels(_window, &width, &height) && width > 0 && height > 0) (_pixelWidth, _pixelHeight) = (width, height);
        Input.Area = new(_width, _height);
    }

    public bool ShouldClose() => _closeAsked || Input.ExitAsked;
    public bool IsReady() => _window != null;
    public bool IsFocused() => (_is & SDL_WindowFlags.SDL_WINDOW_INPUT_FOCUS) != 0;

    public void SetFlagsBeforeOpen(WindowFlags flags) => _asked = flags;
    public bool HasFlag(WindowFlags flag) => (_asked & flag) == flag;
    /// <summary>Of an open window only vsync changes, and whoever shows the pictures reads it (GpuSwapchain); the size of a window is the player's from the start.</summary>
    public void AddFlag(WindowFlags flag) => _asked |= flag;
    public void RemoveFlag(WindowFlags flag) => _asked &= ~flag;

    /// <summary>The whole screen as a window without a border, and back to the size and place it had.</summary>
    public void ToggleBorderless()
    {
        // The flag says what is there: a system that refuses leaves it, one that changes the window by itself moves it (Pump).
        if (SDL_SetWindowFullscreen(_window, !HasFlag(WindowFlags.BorderlessWindowMode))) _asked ^= WindowFlags.BorderlessWindowMode;
    }

    public int Width() => _width;
    public int Height() => _height;
    public int RenderWidth() => _pixelWidth;
    public int RenderHeight() => _pixelHeight;
    // The system may refuse these two or do them later.
    public void SetSize(int width, int height) => SDL_SetWindowSize(_window, width, height);
    public void SetPosition(int x, int y)
    {
        SDL_Rect screen = Area(Monitor());
        SDL_SetWindowPosition(_window, screen.x + x, screen.y + y);
    }

    public void SetIcon(Picture icon)
    {
        fixed (byte* pixels = icon.Rgba)
        {
            SDL_Surface* picture = SDL_CreateSurfaceFrom(icon.Width, icon.Height, SDL_PIXELFORMAT_RGBA32, (nint)pixels, icon.Width * 4);
            SDL_SetWindowIcon(_window, picture); // copies it
            SDL_DestroySurface(picture);
        }
    }

    public int Monitor() => Math.Max(0, Array.IndexOf(Screens(), SDL_GetDisplayForWindow(_window)));
    public int MonitorWidth(int monitor) => Area(monitor).w;
    public int MonitorHeight(int monitor) => Area(monitor).h;

    private static SDL_DisplayID[] Screens()
    {
        int count = 0;
        SDL_DisplayID* ids = SDL_GetDisplays(&count);
        var screens = new Span<SDL_DisplayID>(ids, ids == null ? 0 : count).ToArray();
        SDL_free(ids);
        return screens;
    }

    private static SDL_Rect Area(int monitor)
    {
        SDL_Rect area = default;
        var screens = Screens();
        if ((uint)monitor < (uint)screens.Length) SDL_GetDisplayBounds(screens[monitor], &area);
        return area;
    }

    public void SetTargetFps(int fps) => _targetFps = fps;
    public int Fps() => _pace.Fps;
    public float FrameTime() => _pace.FrameTime;
    public double Time() => _pace.Time;
    public void WarningsOnly() => SDL_SetLogPriorities(SDL_LogPriority.SDL_LOG_PRIORITY_WARN);

    // For whoever draws with Vulkan.

    /// <summary>Minimised, or known by the system to be out of sight: nothing to draw to.</summary>
    public bool Unseen => (_is & OutOfSight) != 0;

    /// <summary>Size in the pixels of the card, 0 when out of sight.</summary>
    public (int Width, int Height) PixelSize => Unseen ? (0, 0) : (_pixelWidth, _pixelHeight);

    /// <summary>The extensions of the Vulkan instance that the window system wants.</summary>
    public static IReadOnlyList<string> VulkanExtensions
    {
        get
        {
            uint count = 0;
            byte** names = SDL_Vulkan_GetInstanceExtensions(&count);
            Ask(names != null, "SDL_Vulkan_GetInstanceExtensions");
            return Enumerable.Range(0, (int)count).Select(i => Marshal.PtrToStringUTF8((nint)names[i])!).ToList();
        }
    }

    /// <summary>A VkSurfaceKHR of this window for a VkInstance, both as numbers.</summary>
    public ulong VulkanSurface(nint instance)
    {
        VkSurfaceKHR_T* surface = null;
        Ask(SDL_Vulkan_CreateSurface(_window, (VkInstance_T*)instance, null, &surface), "SDL_Vulkan_CreateSurface");
        return (ulong)surface;
    }

    // For the laboratory's loop of window events (tools/Rts.GpuLab), the only one that plays the player.

    /// <summary>The window system in use, and how many screens it shows.</summary>
    public static string Describe() => $"{SDL_GetCurrentVideoDriver()}, screens: {Screens().Length}";

    public void Minimise() => SDL_MinimizeWindow(_window);
    /// <summary>On Wayland a program can minimise its window, not bring it back: only the player can.</summary>
    public static bool CanRestore => SDL_GetCurrentVideoDriver() != "wayland";

    /// <summary>
    /// Back in sight, waiting for it. A window manager may ignore the plain request of a program that does not have the
    /// keyboard, or come to it late (both seen on X11): then the window is hidden and shown again, until it is there.
    /// </summary>
    public void Restore()
    {
        SDL_RestoreWindow(_window);
        for (int wait = 0; wait < 300 && Unseen; wait++)
        {
            // Restored while hidden: SDL keeps "minimised" over a hide, and minimises the window again when it is shown.
            if (wait % 40 == 39) { SDL_HideWindow(_window); SDL_RestoreWindow(_window); SDL_ShowWindow(_window); }
            Thread.Sleep(10);
            Pump();
        }
        if (Unseen) throw new WindowException("the window system does not bring the window back");
    }

    /// <summary>Asks for the screen after this one; false when there is one. On Wayland a program cannot move its window: nothing happens.</summary>
    public bool ToNextScreen()
    {
        int count = Screens().Length;
        if (count < 2) return false;
        SDL_Rect area = Area((Monitor() + 1) % count);
        SDL_SetWindowPosition(_window, area.x + 40, area.y + 40);
        return true;
    }
}
