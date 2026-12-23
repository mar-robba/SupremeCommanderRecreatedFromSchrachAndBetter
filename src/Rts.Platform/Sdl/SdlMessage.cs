using static SDL.SDL3;

namespace Rts.Platform;

/// <summary>(VK4) A message of the system's own, for when the game has no window to write in. Waits until the player closes it.</summary>
public static class SdlMessage
{
    /// <summary>False: this desktop shows none (then the console has it).</summary>
    public static unsafe bool Show(string title, string text) =>
        SDL_ShowSimpleMessageBox(SDL.SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, title, text, null);
}
