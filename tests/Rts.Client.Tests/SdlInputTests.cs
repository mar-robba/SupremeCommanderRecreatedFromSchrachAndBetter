using System.Numerics;
using System.Text;
using Rts.Client.Input;
using Rts.Client.Menus;
using Rts.Platform;
using Rts.Sim.Data;
using SDL;
using static SDL.SDL3;

namespace Rts.Client.Tests;

/// <summary>
/// (VK4) The habits of architecture/platform.md "What a library behind the doors must keep", on SDL3: the events of the system are written by
/// hand and given to <see cref="SdlInput.Take"/>, without a window, and the game reads them through its doors. The expected answers are those of
/// <see cref="InputHabitsTests"/> and <see cref="InputDoorTests"/>, which play them into raylib and into a fake.
/// </summary>
[Collection("HotkeyTable")]
public sealed unsafe class SdlInputTests : IDisposable
{
    private readonly FakeInput _window = new(); // the window of 1280 × 720 in front; its input is replaced below
    private readonly SdlInput _in = new() { Area = new(1280, 720) };
    private readonly (ZoomToCursorMode, bool, bool) _settings = (CameraSettings.ZoomToCursor, CameraSettings.EdgeScroll, MenuUi.Automated);

    public SdlInputTests()
    {
        (UserInput.Backend, UserInput.Cursor, UserInput.Clipboard) = (_in, _in, _in);
        (CameraSettings.ZoomToCursor, CameraSettings.EdgeScroll, MenuUi.Automated) = (ZoomToCursorMode.Recentre, false, false);
        Window(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED);
        Window(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_ENTER);
    }

    public void Dispose()
    {
        _window.Dispose();
        (CameraSettings.ZoomToCursor, CameraSettings.EdgeScroll, MenuUi.Automated) = _settings;
    }

    // ------------------------------------------------------------------ the events, as SDL writes them

    private void Window(SDL_EventType type) => _in.Take(new SDL_Event { type = (uint)type });

    private void Down(SDL_Scancode place, bool repeat = false, SDL_Keycode letter = default) =>
        _in.Take(new SDL_Event { key = new() { type = SDL_EventType.SDL_EVENT_KEY_DOWN, scancode = place, key = letter, down = true, repeat = repeat } });

    private void Up(SDL_Scancode place) => _in.Take(new SDL_Event { key = new() { type = SDL_EventType.SDL_EVENT_KEY_UP, scancode = place } });

    private void Type(string text)
    {
        fixed (byte* t = Encoding.UTF8.GetBytes(text + "\0"))
            _in.Take(new SDL_Event { text = new() { type = SDL_EventType.SDL_EVENT_TEXT_INPUT, text = t } });
    }

    private void MouseTo(float x, float y, float xrel = 0, float yrel = 0) =>
        _in.Take(new SDL_Event { motion = new() { type = SDL_EventType.SDL_EVENT_MOUSE_MOTION, x = x, y = y, xrel = xrel, yrel = yrel } });

    private void Button(int number, bool down) => _in.Take(new SDL_Event
    {
        button = new() { type = down ? SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN : SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP, button = (byte)number, down = down },
    });

    private void Wheel(float y) => _in.Take(new SDL_Event { wheel = new() { type = SDL_EventType.SDL_EVENT_MOUSE_WHEEL, y = y } });

    // ------------------------------------------------------------------ keys

    [Fact]
    public void AKeyIsPressedForOneFrameAndDownWhileHeld()
    {
        Assert.False(MenuUi.KeyPressed(Key.Enter));
        Down(SDL_Scancode.SDL_SCANCODE_RETURN);
        Assert.True(MenuUi.KeyPressed(Key.Enter) && UserInput.KeyDown(Key.Enter));
        Assert.False(UserInput.KeyDown(Key.KpEnter)); // two keys, two numbers
        _in.NextFrame();
        Assert.False(MenuUi.KeyPressed(Key.Enter));
        Assert.True(UserInput.KeyDown(Key.Enter));
        Up(SDL_Scancode.SDL_SCANCODE_RETURN);
        Assert.False(UserInput.KeyDown(Key.Enter));
    }

    /// <summary>On a French keyboard the key right of Tab writes "a": for the game it is Q.</summary>
    [Fact]
    public void AKeyIsAPlaceNotALetter()
    {
        Down(SDL_Scancode.SDL_SCANCODE_Q, letter: SDL_Keycode.SDLK_A);
        Assert.True(UserInput.KeyPressed(Key.Q));
        Assert.False(UserInput.KeyPressed(Key.A));
    }

    [Fact]
    public void ARepeatIsOnlyARepeat()
    {
        Down(SDL_Scancode.SDL_SCANCODE_BACKSPACE);
        Assert.Equal((true, false), (UserInput.KeyPressed(Key.Backspace), UserInput.KeyRepeated(Key.Backspace)));
        _in.NextFrame();
        Down(SDL_Scancode.SDL_SCANCODE_BACKSPACE, repeat: true);
        Assert.Equal((false, true, true), (UserInput.KeyPressed(Key.Backspace), UserInput.KeyRepeated(Key.Backspace), UserInput.KeyDown(Key.Backspace)));
        Assert.Equal(0, UserInput.NextKey()); // a repeat is no new key for the key editor
        _in.NextFrame();
        Assert.False(UserInput.KeyRepeated(Key.Backspace));
    }

    /// <summary>Both ends of a quick tap within one frame: the press is seen, and the release comes with the next frame.</summary>
    [Fact]
    public void AKeyPressedAndReleasedBetweenTwoFramesCountsAsPressed()
    {
        Down(SDL_Scancode.SDL_SCANCODE_S);
        Up(SDL_Scancode.SDL_SCANCODE_S);
        Button(1, true);
        Button(1, false);
        Assert.True(Hotkeys.Stop.Pressed() && UserInput.KeyDown(Key.S));
        Assert.Equal((true, true, false), (UserInput.MousePressed(MouseKey.Left), UserInput.MouseDown(MouseKey.Left), UserInput.MouseReleased(MouseKey.Left)));
        _in.NextFrame();
        Assert.False(UserInput.KeyDown(Key.S) || UserInput.KeyPressed(Key.S));
        Assert.Equal((false, false, true), (UserInput.MousePressed(MouseKey.Left), UserInput.MouseDown(MouseKey.Left), UserInput.MouseReleased(MouseKey.Left)));
        _in.NextFrame();
        Assert.False(UserInput.MouseReleased(MouseKey.Left));
    }

    /// <summary>The key editor empties the queue at the click, then takes the first key and the modifiers held with it.</summary>
    [Fact]
    public void KeysQueueInTheOrderTheyWerePressedAndEndWithZero()
    {
        foreach (var place in new[] { SDL_Scancode.SDL_SCANCODE_LSHIFT, SDL_Scancode.SDL_SCANCODE_G, SDL_Scancode.SDL_SCANCODE_KP_7 }) Down(place);
        Assert.Equal([340, 71, 327, 0, 0], new[] { UserInput.NextKey(), UserInput.NextKey(), UserInput.NextKey(), UserInput.NextKey(), UserInput.NextKey() });
        Down(SDL_Scancode.SDL_SCANCODE_H);
        _in.NextFrame();
        Assert.Equal(0, UserInput.NextKey()); // those of the frame, not older ones
    }

    /// <summary>The names SDL gives to its places say whether ours are the same: "Left Shift", "Keypad 7".</summary>
    [Fact]
    public void EveryKeyHasItsPlace()
    {
        var other = new Dictionary<string, Key>
        {
            ["Return"] = Key.Enter, ["'"] = Key.Apostrophe, [","] = Key.Comma, ["-"] = Key.Minus, ["."] = Key.Period, ["/"] = Key.Slash, [";"] = Key.Semicolon,
            ["="] = Key.Equal, ["["] = Key.LeftBracket, ["]"] = Key.RightBracket, ["\\"] = Key.Backslash, ["#"] = Key.Backslash, ["`"] = Key.Grave,
            ["Numlock"] = Key.NumLock, ["Keypad ."] = Key.KpDecimal, ["Keypad /"] = Key.KpDivide, ["Keypad *"] = Key.KpMultiply, ["Keypad -"] = Key.KpSubtract,
            ["Keypad +"] = Key.KpAdd, ["Keypad ="] = Key.KpEqual, ["Left Ctrl"] = Key.LeftControl, ["Right Ctrl"] = Key.RightControl, ["Left GUI"] = Key.LeftSuper,
            ["Right GUI"] = Key.RightSuper, ["Application"] = Key.KeyboardMenu, ["Menu"] = Key.KeyboardMenu,
        };
        string[] digits = ["Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine"];
        var found = new HashSet<Key>();
        for (int place = 0; place < (int)SDL_Scancode.SDL_SCANCODE_COUNT; place++)
        {
            string name = SDL_GetScancodeName((SDL_Scancode)place) ?? "";
            if (!other.TryGetValue(name, out Key key))
            {
                string ours = name.Length == 1 && char.IsDigit(name[0]) ? digits[name[0] - '0'] : name.Replace("Keypad ", "Kp").Replace(" ", "");
                if (ours == "" || char.IsDigit(ours[0]) || !Enum.TryParse(ours, out key) || key is Key.VolumeUp or Key.VolumeDown) key = Key.Null;
            }
            if ((SDL_Scancode)place is SDL_Scancode.SDL_SCANCODE_RETURN2 or SDL_Scancode.SDL_SCANCODE_KP_DECIMAL) key = Key.Null; // keys of old terminals, beside the real ones
            Assert.True(SdlKeys.Of((SDL_Scancode)place) == key, $"place {place} \"{name}\": {SdlKeys.Of((SDL_Scancode)place)}, expected {key}");
            found.Add(key);
        }
        Key[] phone = [Key.Back, Key.Menu, Key.VolumeUp, Key.VolumeDown]; // raylib's names for the buttons of a telephone
        Assert.Equal([], Enum.GetValues<Key>().Except(found).Except(phone));
        Assert.Equal(Key.Null, SdlKeys.Of((SDL_Scancode)5000));
    }

    [Fact]
    public void EveryBindingOfTheTableFires()
    {
        var places = Enumerable.Range(0, (int)SDL_Scancode.SDL_SCANCODE_COUNT).Select(p => (SDL_Scancode)p).Where(p => SdlKeys.Of(p) != Key.Null)
            .GroupBy(SdlKeys.Of).ToDictionary(g => g.Key, g => g.First());
        PlayTheTable(key => Down(places[key]), key => Up(places[key]), _in.NextFrame);
    }

    /// <summary>Every action of the table fires on each of its default keys with its modifiers, and only then. <see cref="InputHabitsTests"/> plays it into raylib.</summary>
    internal static void PlayTheTable(Action<Key> down, Action<Key> up, Action nextFrame)
    {
        int played = 0;
        foreach (var scheme in Enum.GetValues<KeyScheme>())
        {
        Hotkeys.LoadBindings("");
        Hotkeys.SetScheme(scheme);
            foreach (var action in Hotkeys.All.Where(h => h.Active))
                for (int i = 0; i < action.Keys.Length; i++)
                {
                    var held = new List<Key>();
                    if ((action.Mods & KeyMods.Ctrl) != 0) held.Add(Key.LeftControl);
                    if ((action.Mods & KeyMods.Shift) != 0) held.Add(Key.RightShift);
                    if ((action.Mods & KeyMods.Alt) != 0) held.Add(Key.LeftAlt);
                    held.ForEach(down);
                    nextFrame();
                    Assert.False(action.Pressed(), action.Id);
                    down(action.Keys[i]);
                    Assert.True(action.PressedIndex() == i && action.Down(i), $"{action.Id} on {action.Keys[i]}");
                    held.ForEach(up);
                    up(action.Keys[i]);
                    nextFrame(); // a key pressed and released in one frame is down until here
                    Assert.False(action.Down(i), action.Id);
                    nextFrame();
                    played++;
                }
        }
        Hotkeys.LoadBindings("");
        Assert.True(played > 80, $"{played} keys played");
    }

    /// <summary>The system sends the release to the window that is in front now: a key held while the player leaves must not stay down.</summary>
    [Fact]
    public void WhatIsHeldEndsWhenTheWindowGoesBehind()
    {
        Down(SDL_Scancode.SDL_SCANCODE_UP);
        Button(2, true);
        _in.NextFrame();
        Assert.True(Hotkeys.Pan.Down(0) && UserInput.MouseDown(MouseKey.Middle));
        Window(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
        Assert.False(Hotkeys.Pan.Down(0) || UserInput.MouseDown(MouseKey.Middle));
        Up(SDL_Scancode.SDL_SCANCODE_UP); // late, or twice
        Button(2, false);
        _in.NextFrame();
        Assert.False(UserInput.KeyDown(Key.Up) || UserInput.MouseReleased(MouseKey.Middle));
    }

    [Fact]
    public void OnlyTheExitKeyEnds()
    {
        UserInput.SetExitKey(Key.Null);
        Down(SDL_Scancode.SDL_SCANCODE_ESCAPE);
        Assert.False(_in.ExitAsked);
        UserInput.SetExitKey(Key.Escape);
        Assert.True(_in.ExitAsked);
    }

    // ------------------------------------------------------------------ text

    private NetTextField Field(string text = "")
    {
        var f = new NetTextField(text, 64);
        f.Focus();
        f.HandleKeys();
        _in.NextFrame();
        return f;
    }

    /// <summary>A dead key and its letter are one character, a word from an input method is one event, and an emoji is one character of four bytes.</summary>
    [Fact]
    public void AllTheCharactersOfAFrameComeInOrder()
    {
        Type("caf\u00e9");
        Type(" \u00df\u20ac");
        Type("\U0001F600x");
        Assert.Equal([.. "caf\u00e9 \u00df\u20ac".Select(c => (int)c), 0x1F600, 'x', 0], Enumerable.Range(0, 10).Select(_ => UserInput.NextChar()));
        var f = Field();
        Type("\u00e8 \U0001F600w");
        f.HandleKeys();
        Assert.Equal("\u00e8 w", f.Text);
        Type("old");
        _in.NextFrame();
        Assert.Equal(0, UserInput.NextChar());
    }

    [Fact]
    public void TheCharacterOfTheKeyThatOpensAFieldIsNotTypedInIt()
    {
        var f = new NetTextField();
        Down(SDL_Scancode.SDL_SCANCODE_T);
        Type("t");
        f.Focus();
        f.HandleKeys();
        Assert.Equal("", f.Text);
        _in.NextFrame();
        Down(SDL_Scancode.SDL_SCANCODE_T, repeat: true);
        Type("t");
        f.HandleKeys();
        Assert.Equal("t", f.Text);
    }

    [Fact]
    public void BackspaceRepeatsAndEnterDoesNot()
    {
        var f = Field("abcdef");
        Down(SDL_Scancode.SDL_SCANCODE_BACKSPACE);
        f.HandleKeys();
        for (int i = 0; i < 2; i++) { _in.NextFrame(); Down(SDL_Scancode.SDL_SCANCODE_BACKSPACE, repeat: true); f.HandleKeys(); }
        _in.NextFrame();
        f.HandleKeys();
        Assert.Equal("abc", f.Text);
        Down(SDL_Scancode.SDL_SCANCODE_KP_ENTER);
        Assert.True(f.HandleKeys());
        _in.NextFrame();
        Down(SDL_Scancode.SDL_SCANCODE_KP_ENTER, repeat: true);
        Assert.False(f.HandleKeys());
    }

    [Fact]
    public void WithoutAWindowTheClipboardIsEmpty() => Assert.Null(UserInput.ClipboardText());

    // ------------------------------------------------------------------ mouse

    [Fact]
    public void ButtonsHaveTheirOwnState()
    {
        MouseKey[] ours = [MouseKey.Left, MouseKey.Middle, MouseKey.Right, MouseKey.Side, MouseKey.Extra];
        for (int i = 0; i < ours.Length; i++)
        {
            Button(i + 1, true);
            Assert.Equal([ours[i]], Enum.GetValues<MouseKey>().Where(UserInput.MousePressed));
            _in.NextFrame();
            Button(i + 1, false);
            Assert.Equal([ours[i]], Enum.GetValues<MouseKey>().Where(UserInput.MouseReleased));
            _in.NextFrame();
        }
        Button(9, true); // a button the game has no name for
        Assert.DoesNotContain(Enum.GetValues<MouseKey>(), UserInput.MouseDown);
    }

    /// <summary>One step is 1, a touchpad gives fractions; the steps of a frame add up.</summary>
    [Fact]
    public void TheWheelAwayFromTheHandIsPositive()
    {
        Wheel(1);
        Assert.Equal(1f, UserInput.Wheel());
        _in.NextFrame();
        Wheel(-0.25f);
        Wheel(-0.5f);
        Assert.Equal(-0.75f, UserInput.Wheel());
        _in.NextFrame();
        Assert.Equal(0f, UserInput.Wheel());
    }

    [Fact]
    public void ThePointerIsWhereItWentAndItsMovementsAddUp()
    {
        MouseTo(100, 50.5f);
        _in.NextFrame();
        MouseTo(110, 50.5f);
        MouseTo(108, 60);
        Assert.Equal((new Vector2(108, 60), new Vector2(8, 9.5f)), (UserInput.MousePosition(), UserInput.MouseDelta()));
        UserInput.MovePointer(500, 400); // to be there at once, and not a movement
        MouseTo(500, 400, 392, 340);
        Assert.Equal((new Vector2(500, 400), new Vector2(8, 9.5f)), (UserInput.MousePosition(), UserInput.MouseDelta()));
        _in.NextFrame();
        Assert.Equal(Vector2.Zero, UserInput.MouseDelta());
    }

    /// <summary>
    /// Free look with the hand going right for more than the width of the window. While the pointer is ours the system's own position says
    /// nothing (it stands still, or tells of a move that was asked long ago): only the movements count.
    /// </summary>
    [Fact]
    public void FreeLookNeverStopsAtTheEdgeOfTheWindowNorJumps()
    {
        var sim = GameSession.CreateSimulation(BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir), new GameConfig { MapSize = 128, Seed = 3 }, out _);
        var cam = new RtsCamera(sim.World.Terrain);
        cam.LookAt(64, 64, 60);
        void Frame() { cam.Update(1 / 60f, false, _ => null); _in.NextFrame(); }
        float yaw = cam.Yaw;
        MouseTo(1200, 300);
        Down(SDL_Scancode.SDL_SCANCODE_W);
        Frame();
        Assert.True(cam.FreeLooking && UserInput.IsCursorHidden());
        MouseTo(1245, 300, 45); // near the edge: the pointer goes back to the start
        Frame();
        Assert.Equal(new Vector2(1200, 300), UserInput.MousePosition());
        Window(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE); // what some systems say of a pointer that is held
        for (int i = 0; i < 100; i++) { MouseTo(1245, 300, 9); MouseTo(3, 3, 6, 0); Frame(); }
        for (int i = 0; i < 200; i++) Frame(); // it eases
        Assert.Equal(yaw + 1545 * CameraZoomMath.FreeLookYawPerPixel, cam.Yaw, 2);
        Assert.True(UserInput.IsCursorOnScreen());
        Up(SDL_Scancode.SDL_SCANCODE_W);
        Frame();
        Assert.False(cam.FreeLooking || UserInput.IsCursorHidden());
        Assert.Equal(new Vector2(1200, 300), UserInput.MousePosition());
        MouseTo(1190, 310, -10, 10); // the system's again
        Assert.Equal(new Vector2(1190, 310), UserInput.MousePosition());

        Down(SDL_Scancode.SDL_SCANCODE_W);
        Frame();
        Assert.True(cam.FreeLooking && UserInput.IsCursorHidden());
        Window(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST); // Alt+Tab with the key held: no release comes
        Frame();
        Assert.False(cam.FreeLooking || UserInput.IsCursorHidden());
        Assert.False(UserInput.IsCursorOnScreen());
    }

    [Fact]
    public void AHeldPointerStaysInTheWindow()
    {
        MouseTo(1270, 10);
        _in.NextFrame();
        UserInput.HoldPointer(); // from this moment, without a move
        MouseTo(0, 0, 500, -500);
        Assert.Equal((new Vector2(1279, 0), new Vector2(500, -500)), (UserInput.MousePosition(), UserInput.MouseDelta()));
        UserInput.ShowCursor();
        UserInput.HideCursor(); // hidden for a cursor drawn by the game: still the system's
        MouseTo(30, 40, 9, 9);
        Assert.Equal(new Vector2(30, 40), UserInput.MousePosition());
    }

    [Fact]
    public void ThePointerIsOnTheWindowBetweenEnteringAndLeaving()
    {
        Assert.True(UserInput.IsCursorOnScreen());
        Window(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE);
        Assert.False(UserInput.IsCursorOnScreen());
        Window(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_ENTER);
        Assert.True(UserInput.IsCursorOnScreen());
    }

    // ------------------------------------------------------------------ cost

    [Fact]
    public void AFrameOfEventsAllocatesNothing()
    {
        void Frame()
        {
            for (int i = 0; i < 20; i++) { MouseTo(i, i, 1, 1); Down(SDL_Scancode.SDL_SCANCODE_A); Up(SDL_Scancode.SDL_SCANCODE_A); }
            Button(1, true);
            Button(1, false);
            Wheel(1);
            _in.NextFrame();
        }
        for (int i = 0; i < 100; i++) Frame(); // compiled, queues grown
        Assert.Equal(0, Allocations.Of(() => { for (int i = 0; i < 1000; i++) Frame(); }));
    }
}
