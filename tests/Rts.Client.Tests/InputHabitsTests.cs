using System.Numerics;
using Raylib_cs;
using Rts.Client.Input;
using Rts.Client.Menus;

namespace Rts.Client.Tests;

/// <summary>
/// (VK1) What a picture cannot show of the input, written on the game before the doors and unchanged after: a library with other habits
/// (SDL3, VK4) must give the same answers. The input is played into raylib's own state, without a window; key repeat, typed characters and
/// the pointer's capture cannot be played that way: <c>InputDoorTests</c> has them.
/// </summary>
public unsafe class InputHabitsTests : IDisposable
{
    private const int KeyUp = 1, KeyDown = 2, ButtonUp = 5, ButtonDown = 6, Wheel = 8;

    private static void Play(int type, int a, int b = 0)
    {
        var e = new AutomationEvent { Type = (uint)type };
        e.Params[0] = a;
        e.Params[1] = b;
        Raylib.PlayAutomationEvent(e);
    }

    public InputHabitsTests() => Empty();

    public void Dispose()
    {
        foreach (KeyboardKey k in Enum.GetValues<KeyboardKey>()) Play(KeyUp, (int)k);
        foreach (MouseButton m in Enum.GetValues<MouseButton>()) Play(ButtonUp, (int)m);
        Play(Wheel, 0);
        Empty();
    }

    private static void Empty()
    {
        while (Raylib.GetKeyPressed() != 0) { }
    }

    [Fact]
    public void AKeyIsPressedOnceAndDownWhileHeld()
    {
        Assert.False(MenuUi.Key(KeyboardKey.Enter));
        Play(KeyDown, (int)KeyboardKey.Enter);
        Assert.True(MenuUi.Key(KeyboardKey.Enter));
        Assert.True(Raylib.IsKeyDown(KeyboardKey.Enter));
        Assert.False(Raylib.IsKeyDown(KeyboardKey.KpEnter)); // two keys, two numbers
        Play(KeyUp, (int)KeyboardKey.Enter);
        Assert.False(MenuUi.Key(KeyboardKey.Enter));
        Assert.False(Raylib.IsKeyDown(KeyboardKey.Enter));
    }

    [Fact]
    public void HotkeysReadTheKeyboardAndItsModifiers()
    {
        Assert.False(Hotkeys.Stop.Pressed());
        Play(KeyDown, (int)Hotkeys.Stop.Key);
        Assert.True(Hotkeys.Stop.Pressed());
        Play(KeyDown, (int)KeyboardKey.RightControl); // either Control counts, and Control must match
        Assert.False(Hotkeys.Stop.Pressed());
    }

    /// <summary>The key editor empties the queue at the click, then takes the first key and the modifiers held with it.</summary>
    [Fact]
    public void KeysQueueInTheOrderTheyWerePressedAndEndWithZero()
    {
        foreach (var k in new[] { KeyboardKey.LeftShift, KeyboardKey.G, KeyboardKey.Kp7 }) Play(KeyDown, (int)k);
        Assert.Equal([340, 71, 327, 0, 0], new[] { Raylib.GetKeyPressed(), Raylib.GetKeyPressed(), Raylib.GetKeyPressed(), Raylib.GetKeyPressed(), Raylib.GetKeyPressed() });
    }

    [Fact]
    public void TheWheelAwayFromTheHandIsPositive()
    {
        Assert.Equal(0f, Raylib.GetMouseWheelMove());
        Play(Wheel, 0, 1);
        Assert.Equal(1f, Raylib.GetMouseWheelMove());
        Play(Wheel, 0, -2);
        Assert.Equal(-2f, Raylib.GetMouseWheelMove());
    }

    [Fact]
    public void MouseButtonsHaveTheirOwnState()
    {
        Play(ButtonDown, (int)MouseButton.Right);
        Assert.Equal((true, true), ((bool)Raylib.IsMouseButtonPressed(MouseButton.Right), (bool)Raylib.IsMouseButtonDown(MouseButton.Right)));
        Assert.Equal((false, false), ((bool)Raylib.IsMouseButtonDown(MouseButton.Left), (bool)Raylib.IsMouseButtonDown(MouseButton.Middle)));
        Play(ButtonUp, (int)MouseButton.Right);
        Assert.Equal((false, false), ((bool)Raylib.IsMouseButtonDown(MouseButton.Right), (bool)Raylib.IsMouseButtonReleased(MouseButton.Left)));
    }

    /// <summary>Written by the game of 2026-12-22, before the doors: the text stays, whatever the types are called.</summary>
    [Fact]
    public void AnOldSettingsFileKeepsItsKeys()
    {
        try
        {
            Hotkeys.LoadBindings("v1;Stop=Ctrl+F11;SelfDestruct=Ctrl+Shift+PageDown;Help=Kp7;Rotate90=Alt+Grave");
            Assert.Equal([300, 266 + 1, 327, 96], new[] { Hotkeys.Stop, Hotkeys.SelfDestruct, Hotkeys.Help, Hotkeys.Rotate90 }.Select(h => (int)h.Key));
            string saved = Hotkeys.ExportBindings();
            foreach (string part in new[] { "Stop=Ctrl+F11", "PageDown", "Kp7", "Grave" }) Assert.Contains(part, saved);
        }
        finally { Hotkeys.LoadBindings(""); }
    }
}
