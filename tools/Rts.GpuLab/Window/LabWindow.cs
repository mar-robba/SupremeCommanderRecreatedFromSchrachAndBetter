using System.Runtime.InteropServices;
using Rts.Gpu;
using SDL;
using static SDL.SDL3;

namespace Rts.GpuLab.Window;

/// <summary>
/// A window of SDL3 and nothing more: the only file that names the window library until VK4 makes src/Rts.Platform.
/// It never takes the keyboard: someone may be working on the same screen.
/// </summary>
public sealed unsafe class LabWindow : IGpuSurfaceSource, IDisposable
{
    readonly SDL_Window* _window;

    public bool CloseAsked { get; private set; }

    /// <param name="system">"x11", "wayland", "windows"; null: SDL's choice.</param>
    public LabWindow(string title, int width, int height, string? system)
    {
        if (system != null) SDL_SetHint(SDL_HINT_VIDEO_DRIVER, system);
        Ask(SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO), "SDL_Init");
        _window = SDL_CreateWindow(title, width, height, SDL_WindowFlags.SDL_WINDOW_VULKAN | SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_NOT_FOCUSABLE);
        Ask(_window != null, "SDL_CreateWindow");
    }

    static void Ask(bool done, string call)
    {
        if (!done) throw new GpuException($"{call}: {SDL_GetError()}");
    }

    /// <summary>The window system in use, and how many screens it shows.</summary>
    public static string System
    {
        get
        {
            int screens = 0;
            SDL_free(SDL_GetDisplays(&screens));
            return $"{SDL_GetCurrentVideoDriver()}, screens: {screens}";
        }
    }

    public IReadOnlyList<string> InstanceExtensions
    {
        get
        {
            uint count = 0;
            byte** names = SDL_Vulkan_GetInstanceExtensions(&count);
            Ask(names != null, "SDL_Vulkan_GetInstanceExtensions");
            return Enumerable.Range(0, (int)count).Select(i => Marshal.PtrToStringUTF8((nint)names[i])!).ToList();
        }
    }

    public ulong CreateSurface(nint instance)
    {
        VkSurfaceKHR_T* surface = null;
        Ask(SDL_Vulkan_CreateSurface(_window, (VkInstance_T*)instance, null, &surface), "SDL_Vulkan_CreateSurface");
        return (ulong)surface;
    }

    /// <summary>Minimised, or known by the system to be out of sight: nothing to draw to.</summary>
    public bool Unseen => (SDL_GetWindowFlags(_window) & (SDL_WindowFlags.SDL_WINDOW_MINIMIZED | SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_OCCLUDED)) != 0;

    public (int Width, int Height) PixelSize
    {
        get
        {
            if (Unseen) return (0, 0);
            int width = 0, height = 0;
            Ask(SDL_GetWindowSizeInPixels(_window, &width, &height), "SDL_GetWindowSizeInPixels");
            return (width, height);
        }
    }

    /// <summary>Takes what the system sent since the last call.</summary>
    public void Pump()
    {
        SDL_Event e;
        while (SDL_PollEvent(&e)) CloseAsked |= e.Type is SDL_EventType.SDL_EVENT_QUIT or SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED;
    }

    // The system may refuse any of these or do it later: the swapchain must live with what happens.
    public void Resize(int width, int height) => SDL_SetWindowSize(_window, width, height);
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
        if (Unseen) throw new GpuException("the window system does not bring the window back");
    }

    public void FullScreen(bool on) => SDL_SetWindowFullscreen(_window, on);

    /// <summary>The number of the screen the window is on.</summary>
    public uint Screen => (uint)SDL_GetDisplayForWindow(_window);

    /// <summary>Asks for the screen after this one; false when there is one. On Wayland a program cannot move its window: nothing happens.</summary>
    public bool ToNextScreen()
    {
        int count = 0;
        SDL_DisplayID* screens = SDL_GetDisplays(&count);
        SDL_DisplayID here = SDL_GetDisplayForWindow(_window), next = default;
        for (int i = 0; i < count; i++) if (screens[i] == here) next = screens[(i + 1) % count];
        SDL_free(screens);
        if (count < 2) return false;
        SDL_Rect area;
        return SDL_GetDisplayBounds(next, &area) && SDL_SetWindowPosition(_window, area.x + 40, area.y + 40);
    }

    public void Dispose()
    {
        SDL_DestroyWindow(_window);
        SDL_Quit();
    }
}
