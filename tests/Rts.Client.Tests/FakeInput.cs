using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using Rts.Platform;

namespace Rts.Client.Tests;

/// <summary>(VK1) The tests that replace what is behind the doors, or the shared key table, run alone: both are one for the whole program.</summary>
[CollectionDefinition("HotkeyTable", DisableParallelization = true)]
public class DoorsCollection;

/// <summary>
/// (VK1) Keyboard, mouse, pointer and clipboard that a test plays, put behind <see cref="UserInput"/> until <see cref="Dispose"/>, and a window of
/// 1280 × 720 in front with its own clock. Presses, characters and movement last one frame: <see cref="NextFrame"/>, like <see cref="IWindow.EndFrame"/>.
/// </summary>
public sealed class FakeInput : IInput, ICursor, IClipboard, IDisposable
{
    public readonly HashSet<Key> Held = [], Pressed = [], Repeated = [];
    public readonly HashSet<MouseKey> MouseHeld = [], MouseWent = [], MouseLeft = [];
    public readonly Queue<int> Chars = new();
    /// <summary>Where the game put the pointer, in order.</summary>
    public readonly List<Vector2> Moves = [];
    public Vector2 Mouse, Delta;
    public float WheelSteps;
    public bool Hidden, OnScreen = true, Focused = true;
    public string? Clip;
    public double Now = 100;
    private readonly (IInput, ICursor, IClipboard, IWindow) _before = (UserInput.Backend, UserInput.Cursor, UserInput.Clipboard, GameWindow.Backend);

    public FakeInput()
    {
        (UserInput.Backend, UserInput.Cursor, UserInput.Clipboard) = (this, this, this);
        GameWindow.Backend = Window.Create(this);
    }

    public void Dispose() => (UserInput.Backend, UserInput.Cursor, UserInput.Clipboard, GameWindow.Backend) = _before;

    public void Press(Key k) { Held.Add(k); Pressed.Add(k); }
    public void Press(MouseKey b) { MouseHeld.Add(b); MouseWent.Add(b); }
    public void Release(MouseKey b) { MouseHeld.Remove(b); MouseLeft.Add(b); }
    public void Type(string text) { foreach (char c in text) Chars.Enqueue(c); }
    public void MoveBy(float x, float y) { Mouse += new Vector2(x, y); Delta += new Vector2(x, y); }

    public void NextFrame(double seconds = 1 / 60.0)
    {
        Pressed.Clear(); Repeated.Clear(); MouseWent.Clear(); MouseLeft.Clear(); Chars.Clear();
        (Delta, WheelSteps) = (default, 0);
        Now += seconds;
    }

    public bool KeyDown(Key key) => Held.Contains(key);
    public bool KeyPressed(Key key) => Pressed.Contains(key);
    public bool KeyRepeated(Key key) => Repeated.Contains(key);
    public int NextKey() => 0;
    public int NextChar() => Chars.TryDequeue(out int c) ? c : 0;
    public void SetExitKey(Key key) { }
    public bool MouseDown(MouseKey button) => MouseHeld.Contains(button);
    public bool MousePressed(MouseKey button) => MouseWent.Contains(button);
    public bool MouseReleased(MouseKey button) => MouseLeft.Contains(button);
    public Vector2 MousePosition() => Mouse;
    public Vector2 MouseDelta() => Delta;
    public float Wheel() => WheelSteps;
    public void ShowCursor() => Hidden = false;
    public void HideCursor() => Hidden = true;
    public void Hold() => Hidden = true;
    public bool IsCursorHidden() => Hidden;
    public bool IsCursorOnScreen() => OnScreen;
    public void MoveTo(int x, int y) { Mouse = new(x, y); Moves.Add(Mouse); }
    public string? ClipboardText() => Clip;

    /// <summary>A window that answers size, focus and time; every other call is an error of the test.</summary>
    public class Window : DispatchProxy
    {
        private FakeInput _input = null!;

        public static IWindow Create(FakeInput input)
        {
            var w = Create<IWindow, Window>();
            ((Window)(object)w)._input = input;
            return w;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            nameof(IWindow.Width) => 1280,
            nameof(IWindow.Height) => 720,
            nameof(IWindow.IsFocused) => _input.Focused,
            nameof(IWindow.Time) => _input.Now,
            _ => throw new NotSupportedException(method.Name),
        };
    }
}

/// <summary>(VK1) An object behind a door that does nothing and gives back nothing, made from the interface: a new call of the door is in it by itself.</summary>
public static class Nothing
{
    public static object For(Type door)
    {
        var type = AssemblyBuilder.DefineDynamicAssembly(new("Nothing" + door.Name), AssemblyBuilderAccess.Run).DefineDynamicModule("m")
            .DefineType("Nothing", TypeAttributes.Public, typeof(object), [door]);
        foreach (var m in door.GetMethods())
        {
            var il = type.DefineMethod(m.Name, MethodAttributes.Public | MethodAttributes.Virtual, m.ReturnType, m.GetParameters().Select(p => p.ParameterType).ToArray()).GetILGenerator();
            if (m.ReturnType != typeof(void)) il.Emit(OpCodes.Ldloc, il.DeclareLocal(m.ReturnType)); // locals start at zero
            il.Emit(OpCodes.Ret);
        }
        return Activator.CreateInstance(type.CreateType())!;
    }
}
