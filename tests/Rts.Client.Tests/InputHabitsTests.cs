using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Client.Input;
using Rts.Client.Menus;

namespace Rts.Client.Tests;

/// <summary>
/// (VK1) What a picture cannot show of the input, written on the game before the doors and unchanged after: a library with other habits
/// (SDL3, VK4) must give the same answers. The input is played into raylib's own state, without a window; key repeat, typed characters and
/// the pointer's capture cannot be played that way: <c>InputDoorTests</c> has them.
/// </summary>
[Collection("HotkeyTable")] // loads bindings into the shared table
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
        foreach (Key k in Enum.GetValues<Key>()) Play(KeyUp, (int)k);
        foreach (MouseKey m in Enum.GetValues<MouseKey>()) Play(ButtonUp, (int)m);
        Play(Wheel, 0);
        Empty();
    }

    private static void Empty()
    {
        while (UserInput.NextKey() != 0) { }
    }

    [Fact]
    public void AKeyIsPressedOnceAndDownWhileHeld()
    {
        Assert.False(MenuUi.KeyPressed(Key.Enter));
        Play(KeyDown, (int)Key.Enter);
        Assert.True(MenuUi.KeyPressed(Key.Enter));
        Assert.True(UserInput.KeyDown(Key.Enter));
        Assert.False(UserInput.KeyDown(Key.KpEnter)); // two keys, two numbers
        Play(KeyUp, (int)Key.Enter);
        Assert.False(MenuUi.KeyPressed(Key.Enter));
        Assert.False(UserInput.KeyDown(Key.Enter));
    }

    [Fact]
    public void HotkeysReadTheKeyboardAndItsModifiers()
    {
        Assert.False(Hotkeys.Stop.Pressed());
        Play(KeyDown, (int)Hotkeys.Stop.Key);
        Assert.True(Hotkeys.Stop.Pressed());
        Play(KeyDown, (int)Key.RightControl); // either Control counts, and Control must match
        Assert.False(Hotkeys.Stop.Pressed());
    }

    [Fact]
    public void EveryBindingOfTheTableFires() => SdlInputTests.PlayTheTable(k => Play(KeyDown, (int)k), k => Play(KeyUp, (int)k), Empty);

    /// <summary>The key editor empties the queue at the click, then takes the first key and the modifiers held with it.</summary>
    [Fact]
    public void KeysQueueInTheOrderTheyWerePressedAndEndWithZero()
    {
        foreach (var k in new[] { Key.LeftShift, Key.G, Key.Kp7 }) Play(KeyDown, (int)k);
        Assert.Equal([340, 71, 327, 0, 0], new[] { UserInput.NextKey(), UserInput.NextKey(), UserInput.NextKey(), UserInput.NextKey(), UserInput.NextKey() });
    }

    [Fact]
    public void TheWheelAwayFromTheHandIsPositive()
    {
        Assert.Equal(0f, UserInput.Wheel());
        Play(Wheel, 0, 1);
        Assert.Equal(1f, UserInput.Wheel());
        Play(Wheel, 0, -2);
        Assert.Equal(-2f, UserInput.Wheel());
    }

    [Fact]
    public void MouseButtonsHaveTheirOwnState()
    {
        Play(ButtonDown, (int)MouseKey.Right);
        Assert.Equal((true, true), ((bool)UserInput.MousePressed(MouseKey.Right), (bool)UserInput.MouseDown(MouseKey.Right)));
        Assert.Equal((false, false), ((bool)UserInput.MouseDown(MouseKey.Left), (bool)UserInput.MouseDown(MouseKey.Middle)));
        Play(ButtonUp, (int)MouseKey.Right);
        Assert.Equal((false, false), ((bool)UserInput.MouseDown(MouseKey.Right), (bool)UserInput.MouseReleased(MouseKey.Left)));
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
