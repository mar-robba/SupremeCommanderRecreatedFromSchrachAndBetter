using SDL;
using static SDL.SDL_Scancode;

namespace Rts.Platform;

/// <summary>(VK4) SDL3's places on the keyboard as <see cref="Key"/>. A key that is not here does not exist for the game (volume keys, the key beside the left Shift).</summary>
internal static class SdlKeys
{
    private static readonly Key[] Table = Make();

    public static Key Of(SDL_Scancode place) => (uint)place < (uint)Table.Length ? Table[(int)place] : Key.Null;

    private static Key[] Make()
    {
        var table = new Key[(int)SDL_SCANCODE_COUNT];
        for (int i = 0; i < 26; i++) table[(int)SDL_SCANCODE_A + i] = Key.A + i;
        for (int i = 0; i < 9; i++) (table[(int)SDL_SCANCODE_1 + i], table[(int)SDL_SCANCODE_KP_1 + i]) = (Key.One + i, Key.Kp1 + i);
        for (int i = 0; i < 12; i++) table[(int)SDL_SCANCODE_F1 + i] = Key.F1 + i;
        foreach (var (place, key) in new[]
        {
            (SDL_SCANCODE_0, Key.Zero), (SDL_SCANCODE_KP_0, Key.Kp0), (SDL_SCANCODE_SPACE, Key.Space), (SDL_SCANCODE_APOSTROPHE, Key.Apostrophe),
            (SDL_SCANCODE_COMMA, Key.Comma), (SDL_SCANCODE_MINUS, Key.Minus), (SDL_SCANCODE_PERIOD, Key.Period), (SDL_SCANCODE_SLASH, Key.Slash),
            (SDL_SCANCODE_SEMICOLON, Key.Semicolon), (SDL_SCANCODE_EQUALS, Key.Equal), (SDL_SCANCODE_LEFTBRACKET, Key.LeftBracket),
            (SDL_SCANCODE_BACKSLASH, Key.Backslash), (SDL_SCANCODE_NONUSHASH, Key.Backslash), (SDL_SCANCODE_RIGHTBRACKET, Key.RightBracket),
            (SDL_SCANCODE_GRAVE, Key.Grave), (SDL_SCANCODE_ESCAPE, Key.Escape), (SDL_SCANCODE_RETURN, Key.Enter), (SDL_SCANCODE_TAB, Key.Tab),
            (SDL_SCANCODE_BACKSPACE, Key.Backspace), (SDL_SCANCODE_INSERT, Key.Insert), (SDL_SCANCODE_DELETE, Key.Delete), (SDL_SCANCODE_RIGHT, Key.Right),
            (SDL_SCANCODE_LEFT, Key.Left), (SDL_SCANCODE_DOWN, Key.Down), (SDL_SCANCODE_UP, Key.Up), (SDL_SCANCODE_PAGEUP, Key.PageUp),
            (SDL_SCANCODE_PAGEDOWN, Key.PageDown), (SDL_SCANCODE_HOME, Key.Home), (SDL_SCANCODE_END, Key.End), (SDL_SCANCODE_CAPSLOCK, Key.CapsLock),
            (SDL_SCANCODE_SCROLLLOCK, Key.ScrollLock), (SDL_SCANCODE_NUMLOCKCLEAR, Key.NumLock), (SDL_SCANCODE_PRINTSCREEN, Key.PrintScreen),
            (SDL_SCANCODE_PAUSE, Key.Pause), (SDL_SCANCODE_KP_PERIOD, Key.KpDecimal), (SDL_SCANCODE_KP_DIVIDE, Key.KpDivide),
            (SDL_SCANCODE_KP_MULTIPLY, Key.KpMultiply), (SDL_SCANCODE_KP_MINUS, Key.KpSubtract), (SDL_SCANCODE_KP_PLUS, Key.KpAdd),
            (SDL_SCANCODE_KP_ENTER, Key.KpEnter), (SDL_SCANCODE_KP_EQUALS, Key.KpEqual), (SDL_SCANCODE_LSHIFT, Key.LeftShift),
            (SDL_SCANCODE_LCTRL, Key.LeftControl), (SDL_SCANCODE_LALT, Key.LeftAlt), (SDL_SCANCODE_LGUI, Key.LeftSuper), (SDL_SCANCODE_RSHIFT, Key.RightShift),
            (SDL_SCANCODE_RCTRL, Key.RightControl), (SDL_SCANCODE_RALT, Key.RightAlt), (SDL_SCANCODE_RGUI, Key.RightSuper),
            (SDL_SCANCODE_APPLICATION, Key.KeyboardMenu), (SDL_SCANCODE_MENU, Key.KeyboardMenu),
        }) table[(int)place] = key;
        return table;
    }
}
