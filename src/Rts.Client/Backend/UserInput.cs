using System.Numerics;
using Rts.Platform;

namespace Rts.Client;

/// <summary>
/// (VK1) The door to keyboard, mouse, pointer and clipboard: the game asks here, never a library. What each call means:
/// <see cref="IInput"/>, <see cref="ICursor"/>, <see cref="IClipboard"/>. Game actions ask <see cref="Input.Hotkeys"/> instead,
/// and what is drawn asks <see cref="FrameClock"/> for the pointer.
/// </summary>
public static class UserInput
{
    public static IInput Backend = RaylibInput.Instance;
    public static ICursor Cursor = RaylibInput.Instance;
    public static IClipboard Clipboard = RaylibInput.Instance;

    public static bool KeyDown(Key key) => Backend.KeyDown(key);
    public static bool KeyPressed(Key key) => Backend.KeyPressed(key);
    public static bool KeyRepeated(Key key) => Backend.KeyRepeated(key);
    public static int NextKey() => Backend.NextKey();
    public static int NextChar() => Backend.NextChar();
    public static void SetExitKey(Key key) => Backend.SetExitKey(key);
    public static bool MouseDown(MouseKey button) => Backend.MouseDown(button);
    public static bool MousePressed(MouseKey button) => Backend.MousePressed(button);
    public static bool MouseReleased(MouseKey button) => Backend.MouseReleased(button);
    public static Vector2 MousePosition() => Backend.MousePosition();
    public static Vector2 MouseDelta() => Backend.MouseDelta();
    public static float Wheel() => Backend.Wheel();

    public static void ShowCursor() => Cursor.ShowCursor();
    public static void HideCursor() => Cursor.HideCursor();
    public static void HoldPointer() => Cursor.Hold();
    public static bool IsCursorHidden() => Cursor.IsCursorHidden();
    public static bool IsCursorOnScreen() => Cursor.IsCursorOnScreen();
    public static void MovePointer(int x, int y) => Cursor.MoveTo(x, y);

    public static string? ClipboardText() => Clipboard.ClipboardText();
}
