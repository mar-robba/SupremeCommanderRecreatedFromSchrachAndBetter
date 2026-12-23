using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Rts.Platform;

/// <summary>
/// (VK4) Keyboard, mouse, pointer and clipboard on SDL3. <see cref="Take"/> turns the system's events into the state of a frame and asks
/// nothing of a window, so the tests feed it by hand; what it must keep: docs/architecture/platform.md "What a library behind the doors must keep".
/// <para>
/// <b>The pointer in free look.</b> From the first <see cref="MoveTo"/> of a hidden pointer until <see cref="ShowCursor"/> the pointer is
/// ours: the system gives only movements (SDL's relative mode) and the position is their sum. A move asked of the system would come a few
/// events late, and on Wayland a program may not be allowed to move the pointer at all.
/// </para>
/// </summary>
public sealed unsafe class SdlInput : IInput, ICursor, IClipboard
{
    private readonly Presses _keys = new((int)Key.KeyboardMenu + 1), _buttons = new((int)MouseKey.Back + 1);
    private readonly Queue<int> _queue = new(64), _characters = new(64);
    private SDL_Window* _window;
    private Vector2 _pointer, _moved;
    private float _wheel;
    private bool _hidden, _over, _focused, _ours, _relative;
    private Key _exit;

    /// <summary>Size of the window in its own pixels: our pointer stays inside.</summary>
    internal Vector2 Area;

    internal bool ExitAsked => _exit != Key.Null && KeyPressed(_exit);

    /// <summary>From here on the calls reach the system. Characters come only while SDL's text input is on: always, the game decides who reads them.</summary>
    internal void Attach(SDL_Window* window)
    {
        _window = window;
        if (window != null) SDL_StartTextInput(window);
    }

    /// <summary>Before the events of the next frame: what lasts one frame ends.</summary>
    internal void NextFrame()
    {
        _keys.NextFrame();
        _buttons.NextFrame();
        _queue.Clear();
        _characters.Clear();
        (_wheel, _moved) = (0, Vector2.Zero);
        if (_ours != _relative) Relative(_ours);
    }

    internal void Take(in SDL_Event e)
    {
        switch (e.Type)
        {
            case SDL_EventType.SDL_EVENT_KEY_DOWN:
                int key = (int)SdlKeys.Of(e.key.scancode);
                if (key == 0) break;
                if (e.key.repeat) { _keys.Repeated[key] = true; break; }
                _keys.Press(key);
                _queue.Enqueue(key);
                break;
            case SDL_EventType.SDL_EVENT_KEY_UP:
                if (SdlKeys.Of(e.key.scancode) is var up and not Key.Null) _keys.Lift((int)up);
                break;
            case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                for (var text = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(e.text.text); text.Length > 0;)
                {
                    Rune.DecodeFromUtf8(text, out Rune character, out int bytes);
                    _characters.Enqueue(character.Value);
                    text = text[bytes..];
                }
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                var step = new Vector2(e.motion.xrel, e.motion.yrel);
                var before = _pointer;
                _pointer = _ours ? Vector2.Clamp(_pointer + step, Vector2.Zero, Vector2.Max(Area - Vector2.One, Vector2.Zero)) : new Vector2(e.motion.x, e.motion.y);
                _moved += _ours ? step : _pointer - before;
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN when Button(e.button.button) is var button and >= 0:
                _buttons.Press(button);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when Button(e.button.button) is var button and >= 0:
                _buttons.Lift(button);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                _wheel += e.wheel.y;
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_ENTER: _over = true; break;
            case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE: _over = false; break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED: _focused = true; break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                _focused = false;
                _keys.LiftAll(); // their release goes to the window that is in front now
                _buttons.LiftAll();
                break;
        }
    }

    /// <summary>SDL counts left, middle, right, side, extra from 1.</summary>
    private static int Button(int number) => number switch { 1 => (int)MouseKey.Left, 2 => (int)MouseKey.Middle, 3 => (int)MouseKey.Right, 4 => (int)MouseKey.Side, 5 => (int)MouseKey.Extra, _ => -1 };

    public bool KeyDown(Key key) => _keys.Down[(int)key];
    public bool KeyPressed(Key key) => _keys.Pressed[(int)key];
    public bool KeyRepeated(Key key) => _keys.Repeated[(int)key];
    public int NextKey() => _queue.TryDequeue(out int key) ? key : 0;
    public int NextChar() => _characters.TryDequeue(out int character) ? character : 0;
    public void SetExitKey(Key key) => _exit = key;
    public bool MouseDown(MouseKey button) => _buttons.Down[(int)button];
    public bool MousePressed(MouseKey button) => _buttons.Pressed[(int)button];
    public bool MouseReleased(MouseKey button) => _buttons.Released[(int)button];
    public Vector2 MousePosition() => _pointer;
    public Vector2 MouseDelta() => _moved;
    public float Wheel() => _wheel;

    public bool IsCursorHidden() => _hidden;
    public bool IsCursorOnScreen() => _over || _ours;

    public void HideCursor()
    {
        _hidden = true;
        if (_window != null) SDL_HideCursor();
    }

    public void ShowCursor()
    {
        bool place = _ours;
        (_hidden, _ours) = (false, false);
        if (_window == null) return;
        if (_relative) Relative(false);
        if (place) Warp();
        SDL_ShowCursor();
    }

    public void MoveTo(int x, int y)
    {
        _pointer = new Vector2(x, y);
        if (_hidden) _ours = true; // the system hears of it at the end of the frame: a look that ends now needs no relative mode
        else Warp();
    }

    /// <summary>Not while the player works in another window: it is their pointer.</summary>
    private void Warp()
    {
        if (_window != null && _focused) SDL_WarpMouseInWindow(_window, _pointer.X, _pointer.Y);
    }

    private void Relative(bool on)
    {
        _relative = on;
        if (_window != null) SDL_SetWindowRelativeMouseMode(_window, on);
    }

    public string? ClipboardText()
    {
        if (_window == null || !SDL_HasClipboardText()) return null;
        return SDL_GetClipboardText() is { Length: > 0 } text ? text : null;
    }

    /// <summary>
    /// Keys or buttons by number. A press and its release within one frame are shown in two: whoever waits for the press sees it down, and
    /// the release comes with the next frame.
    /// </summary>
    private sealed class Presses(int count)
    {
        public readonly bool[] Down = new bool[count], Pressed = new bool[count], Released = new bool[count], Repeated = new bool[count];
        private readonly bool[] _lift = new bool[count];

        public void Press(int i) => (Down[i], Pressed[i], _lift[i]) = (true, true, false);

        public void Lift(int i)
        {
            if (Pressed[i]) _lift[i] = true;
            else if (Down[i]) (Down[i], Released[i]) = (false, true);
        }

        public void LiftAll()
        {
            for (int i = 0; i < Down.Length; i++) Lift(i);
        }

        public void NextFrame()
        {
            Array.Clear(Pressed);
            Array.Clear(Released);
            Array.Clear(Repeated);
            for (int i = 0; i < _lift.Length; i++)
                if (_lift[i]) (Down[i], Released[i], _lift[i]) = (false, true, false);
        }
    }
}
