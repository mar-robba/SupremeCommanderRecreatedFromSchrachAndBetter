using System.Numerics;

namespace Rts.Platform;

/// <summary>(VK4) No keyboard, no mouse, an empty clipboard: the input of a <see cref="SizeOnlyWindow"/>.</summary>
public sealed class NoInput : IInput, ICursor, IClipboard
{
    private Vector2 _pointer;
    private bool _hidden;

    public bool KeyDown(Key key) => false;
    public bool KeyPressed(Key key) => false;
    public bool KeyRepeated(Key key) => false;
    public int NextKey() => 0;
    public int NextChar() => 0;
    public void SetExitKey(Key key) { }
    public bool MouseDown(MouseKey button) => false;
    public bool MousePressed(MouseKey button) => false;
    public bool MouseReleased(MouseKey button) => false;
    public Vector2 MousePosition() => _pointer;
    public Vector2 MouseDelta() => Vector2.Zero;
    public float Wheel() => 0;

    public void ShowCursor() => _hidden = false;
    public void HideCursor() => _hidden = true;
    public void Hold() => _hidden = true;
    public bool IsCursorHidden() => _hidden;
    public bool IsCursorOnScreen() => false;
    public void MoveTo(int x, int y) => _pointer = new Vector2(x, y);

    public string? ClipboardText() => null;
}
