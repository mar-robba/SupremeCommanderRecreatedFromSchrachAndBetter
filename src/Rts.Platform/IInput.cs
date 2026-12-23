using System.Numerics;

namespace Rts.Platform;

/// <summary>Keyboard and mouse as they are in this frame. State changes once per frame, at <see cref="IWindow.EndFrame"/>.</summary>
public interface IInput
{
    bool KeyDown(Key key);
    /// <summary>Went down in this frame; the system's repeat of a held key does not count. A key that went down and up again between two frames counts as pressed.</summary>
    bool KeyPressed(Key key);
    /// <summary>The system repeated a held key in this frame (its delay and rate); the first press does not count.</summary>
    bool KeyRepeated(Key key);
    /// <summary>The next key pressed since the last frame, in order, as a number of <see cref="Key"/>; 0 = no more.</summary>
    int NextKey();
    /// <summary>The next character typed since the last frame (Unicode, keyboard layout and dead keys applied, repeats included); 0 = no more.</summary>
    int NextChar();
    /// <summary>The key that makes <see cref="IWindow.ShouldClose"/> true; Null = none.</summary>
    void SetExitKey(Key key);
    bool MouseDown(MouseKey button);
    bool MousePressed(MouseKey button);
    bool MouseReleased(MouseKey button);
    Vector2 MousePosition();
    /// <summary>Pixels since the last frame; a <see cref="ICursor.MoveTo"/> does not count as movement.</summary>
    Vector2 MouseDelta();
    /// <summary>Steps of the wheel in this frame, away from the hand positive; a touchpad gives fractions.</summary>
    float Wheel();
}

/// <summary>The system's pointer over the window.</summary>
public interface ICursor
{
    void ShowCursor();
    void HideCursor();
    /// <summary>Hides the pointer and takes it: every movement of the hand counts, wherever the pointer would have gone, until <see cref="ShowCursor"/>.</summary>
    void Hold();
    bool IsCursorHidden();
    bool IsCursorOnScreen();
    /// <summary>Puts the pointer at a pixel of the window.</summary>
    void MoveTo(int x, int y);
}

public interface IClipboard
{
    /// <summary>The text the system holds; null = none, or not text.</summary>
    string? ClipboardText();
}
