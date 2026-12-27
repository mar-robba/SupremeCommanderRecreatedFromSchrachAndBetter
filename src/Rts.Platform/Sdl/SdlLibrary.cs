using SDL;
using static SDL.SDL3;

namespace Rts.Platform;

/// <summary>(VK8) SDL's parts have two owners, the window and the sound, that come and go in any order: each starts and ends its own here,
/// and the last one ends the library. A bare <c>SDL_Quit</c> by one would free what the other still holds.</summary>
internal static class SdlLibrary
{
    /// <summary>False: <c>SDL_GetError</c> says why.</summary>
    public static bool Start(SDL_InitFlags part)
    {
        // The name of tools/package's rtsgame.desktop: with it a desktop finds the icon.
        SDL_SetAppMetadata("RTS", (string?)null, "rtsgame");
        SDL_SetHint(SDL_HINT_NO_SIGNAL_HANDLERS, "1"); // Ctrl+C in the terminal ends the program, as .NET does it
        return SDL_Init(part);
    }

    public static void End(SDL_InitFlags part)
    {
        SDL_QuitSubSystem(part);
        if (SDL_WasInit(0) == 0) SDL_Quit();
    }
}
