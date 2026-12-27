using System.Numerics;
using Raylib_cs;
using Rts.Platform;

namespace Rts.Client;

/// <summary>(VK1) Keyboard, mouse, pointer and clipboard on raylib (GLFW).</summary>
public sealed class RaylibInput : IInput, ICursor, IClipboard
{
    public static readonly RaylibInput Instance = new();

    public bool KeyDown(Key key) => Raylib.IsKeyDown(key.Rl());
    public bool KeyPressed(Key key) => Raylib.IsKeyPressed(key.Rl());
    public bool KeyRepeated(Key key) => Raylib.IsKeyPressedRepeat(key.Rl());
    public int NextKey() => Raylib.GetKeyPressed();
    public int NextChar() => Raylib.GetCharPressed();
    public void SetExitKey(Key key) => Raylib.SetExitKey(key.Rl());
    public bool MouseDown(MouseKey button) => Raylib.IsMouseButtonDown(button.Rl());
    public bool MousePressed(MouseKey button) => Raylib.IsMouseButtonPressed(button.Rl());
    public bool MouseReleased(MouseKey button) => Raylib.IsMouseButtonReleased(button.Rl());
    public Vector2 MousePosition() => Raylib.GetMousePosition();
    public Vector2 MouseDelta() => Raylib.GetMouseDelta();
    public float Wheel() => Raylib.GetMouseWheelMove();

    public void ShowCursor() => Raylib.ShowCursor();
    public void HideCursor() => Raylib.HideCursor();
    /// <summary>Only hidden: who holds it brings it back at the window's edge (RtsCamera).</summary>
    public void Hold() => Raylib.HideCursor();
    public bool IsCursorHidden() => Raylib.IsCursorHidden();
    public bool IsCursorOnScreen() => Raylib.IsCursorOnScreen();
    public void MoveTo(int x, int y) => Raylib.SetMousePosition(x, y);

    public string? ClipboardText() => Raylib.GetClipboardText_();
}
