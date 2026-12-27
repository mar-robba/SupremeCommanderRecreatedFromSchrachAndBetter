using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Rts.Client.Input;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Platform;
using Rts.Sim;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>
/// (VK1) What the game does with key repeat, typed characters, wheel, the pointer's capture and double clicks, played through the doors
/// (<see cref="FakeInput"/>). The expected values were read in the game as it was before the doors (main at afad46e0): a library with other habits
/// (SDL3, VK4) must keep them. The rest of the input: <see cref="InputHabitsTests"/>.
/// </summary>
[Collection("HotkeyTable")]
public sealed class InputDoorTests : IDisposable
{
    private readonly FakeInput _in = new();
    private readonly (ZoomToCursorMode, bool, float, float, bool) _settings =
        (CameraSettings.ZoomToCursor, CameraSettings.EdgeScroll, CameraSettings.PanSpeed, CameraSettings.ZoomSpeed, MenuUi.Automated);

    public InputDoorTests()
    {
        (CameraSettings.ZoomToCursor, CameraSettings.EdgeScroll, CameraSettings.PanSpeed, CameraSettings.ZoomSpeed, MenuUi.Automated) =
            (ZoomToCursorMode.Recentre, false, 1, 1, false);
        _in.Mouse = new(640, 360);
    }

    public void Dispose()
    {
        _in.Dispose();
        (CameraSettings.ZoomToCursor, CameraSettings.EdgeScroll, CameraSettings.PanSpeed, CameraSettings.ZoomSpeed, MenuUi.Automated) = _settings;
    }

    // ------------------------------------------------------------------ text

    /// <summary>A field in focus, past the frame of the click.</summary>
    private NetTextField Field(string text = "", int max = 64, Func<char, bool>? allow = null)
    {
        var f = new NetTextField(text, max, allow);
        f.Focus();
        f.HandleKeys();
        _in.NextFrame();
        return f;
    }

    [Fact]
    public void AllTheCharactersOfAFrameAreTypedInOrder()
    {
        var f = Field();
        _in.Type("caf\u00e9 \u00df\u20ac");
        Assert.False(f.HandleKeys());
        Assert.Equal("caf\u00e9 \u00df\u20ac", f.Text);
        _in.NextFrame();
        foreach (int c in new[] { 8, 27, 127, 0x1F600, 'x' }) _in.Chars.Enqueue(c); // control characters and what does not fit a char are left out
        f.HandleKeys();
        Assert.Equal("caf\u00e9 \u00df\u20acx", f.Text);
    }

    [Fact]
    public void TheCharacterOfTheKeyThatOpensAFieldIsNotTypedInIt()
    {
        var f = new NetTextField();
        _in.Type("t");
        f.Focus();
        f.HandleKeys();
        Assert.Equal("", f.Text);
        Assert.Empty(_in.Chars); // taken, not left for the next frame
        _in.Type("t");
        f.HandleKeys();
        Assert.Equal("t", f.Text);
    }

    [Fact]
    public void AFieldKeepsItsLengthAndItsLetters()
    {
        var f = Field(max: 3, allow: char.IsDigit);
        _in.Type("1a2b34");
        f.HandleKeys();
        Assert.Equal("123", f.Text);
    }

    /// <summary>One letter at the press, one at each repeat of the system, none while the key is only held.</summary>
    [Fact]
    public void BackspaceRepeats()
    {
        var f = Field("abcdef");
        _in.Press(Key.Backspace);
        f.HandleKeys();
        Assert.Equal("abcde", f.Text);
        _in.NextFrame();
        f.HandleKeys();
        Assert.Equal("abcde", f.Text);
        for (int i = 0; i < 2; i++) { _in.NextFrame(); _in.Repeated.Add(Key.Backspace); f.HandleKeys(); }
        Assert.Equal("abc", f.Text);
    }

    [Fact]
    public void ControlBackspaceTakesAWordAndControlVPastesOneLine()
    {
        var f = Field("one two ");
        _in.Held.Add(Key.RightControl);
        _in.Press(Key.Backspace);
        f.HandleKeys();
        Assert.Equal("one ", f.Text);
        _in.NextFrame();
        _in.Clip = "a\r\nb\tc";
        _in.Press(Key.V);
        f.HandleKeys();
        Assert.Equal("one a bc", f.Text);
        _in.NextFrame();
        _in.Clip = null; // nothing there, or not text
        _in.Press(Key.V);
        f.HandleKeys();
        Assert.Equal("one a bc", f.Text);
    }

    /// <summary>Enter counts at the press, on both keys, never at a repeat: a held Enter does not send twice.</summary>
    [Fact]
    public void EnterSendsOnceAndEscapeLeaves()
    {
        var f = Field("x");
        _in.Press(Key.Enter);
        Assert.True(f.HandleKeys());
        _in.NextFrame();
        _in.Repeated.Add(Key.Enter);
        Assert.False(f.HandleKeys());
        _in.NextFrame();
        _in.Press(Key.KpEnter);
        Assert.True(f.HandleKeys());
        _in.NextFrame();
        _in.Press(Key.Escape);
        Assert.False(f.HandleKeys());
        Assert.False(f.Focused);
    }

    // ------------------------------------------------------------------ camera

    private static Simulation Game() =>
        GameSession.CreateSimulation(BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir), new GameConfig { MapSize = 128, Seed = 3 }, out _);

    private static RtsCamera Camera()
    {
        var cam = new RtsCamera(Game().World.Terrain);
        cam.LookAt(64, 64, 60);
        return cam;
    }

    private void Frame(RtsCamera cam, bool overUi = false)
    {
        cam.Update(1 / 60f, overUi, _ => null);
        _in.NextFrame();
    }

    [Fact]
    public void AStepOfTheWheelIsAFactorAndAFractionIsAPartOfIt()
    {
        var cam = Camera();
        foreach (float steps in new[] { 1f, -2f, 0.25f })
        {
            float before = cam.TargetDistance;
            _in.WheelSteps = steps;
            Frame(cam);
            Assert.Equal(before * MathF.Pow(0.82f, steps), cam.TargetDistance, 3); // away from the hand = nearer
        }
        float still = cam.TargetDistance;
        _in.WheelSteps = 3;
        Frame(cam, overUi: true); // the wheel belongs to the panel under the pointer
        Assert.Equal(still, cam.TargetDistance);
    }

    [Fact]
    public void FreeLookHidesThePointerAndGivesItBackWhereItWas()
    {
        var cam = Camera();
        float yaw = cam.Yaw;
        _in.Mouse = new(900.5f, 300.5f);
        _in.Press(Hotkeys.FreeLook.Key);
        Frame(cam);
        Assert.True(cam.FreeLooking && _in.Hidden);
        Assert.Empty(_in.Moves); // no move per frame: some systems lose motion after one
        for (int i = 0; i < 5; i++) { _in.MoveBy(10, 0); Frame(cam); }
        Assert.Empty(_in.Moves);
        for (int i = 0; i < 200; i++) Frame(cam); // it eases
        Assert.Equal(yaw + 50 * CameraZoomMath.FreeLookYawPerPixel, cam.Yaw, 3);
        _in.Held.Clear();
        Frame(cam);
        Assert.False(cam.FreeLooking || _in.Hidden);
        Assert.Equal([new Vector2(900, 300)], _in.Moves); // whole pixels
        Frame(cam);
        Assert.Single(_in.Moves);
    }

    [Fact]
    public void FreeLookNeverStopsAtTheEdgeOfTheWindowNorJumps()
    {
        var cam = Camera();
        float yaw = cam.Yaw;
        _in.Mouse = new(1200, 300);
        _in.Press(Hotkeys.FreeLook.Key);
        Frame(cam);
        for (int i = 0; i < 10; i++) { _in.MoveBy(15, 0); Frame(cam); } // from 1240 on it is near the edge: back to the start
        Assert.Equal(3, _in.Moves.Count);
        Assert.All(_in.Moves, m => Assert.Equal(new Vector2(1200, 300), m));
        for (int i = 0; i < 200; i++) Frame(cam);
        Assert.Equal(yaw + 150 * CameraZoomMath.FreeLookYawPerPixel, cam.Yaw, 3); // every pixel of the hand, none of the way back
        cam.InputEnabled = false; // the cinematic camera, a menu
        Frame(cam);
        Assert.False(cam.FreeLooking || _in.Hidden);
    }

    /// <summary>A pause menu or the end of the game while the key is held: the camera is not asked any more, the frame itself gives the pointer
    /// back. A session without its renderers is enough: this comes first in its frame, before the two ways part.</summary>
    [Fact]
    public void AMenuOrTheEndDuringFreeLookGivesThePointerBack()
    {
        var cam = Camera();
        _in.Press(Hotkeys.FreeLook.Key);
        Frame(cam);
        Assert.True(cam.FreeLooking && _in.Hidden);
        var session = (GameSession)RuntimeHelpers.GetUninitializedObject(typeof(GameSession));
        typeof(GameSession).GetField("_camera", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(session, cam);
        Assert.Throws<NullReferenceException>(() => session.Frame(1 / 60f, interactive: false)); // the renderers it does not have
        Assert.False(cam.FreeLooking || _in.Hidden);
        Assert.Equal([new Vector2(640, 360)], _in.Moves);
    }

    [Fact]
    public void TheMiddleButtonDragsTheMapAndWithAltTurnsIt()
    {
        var cam = Camera();
        var (from, yaw) = (cam.Focus, cam.Yaw);
        _in.Press(MouseKey.Middle);
        _in.MoveBy(0, 40);
        Frame(cam);
        Assert.Equal(40 * 60f / 720 * 0.9f, Vector2.Distance(new(cam.Focus.X, cam.Focus.Z), new(from.X, from.Z)), 2);
        Assert.Equal(yaw, cam.Yaw);
        from = cam.Focus;
        _in.Held.Add(Key.LeftAlt);
        _in.MoveBy(100, 0);
        Frame(cam);
        for (int i = 0; i < 200; i++) Frame(cam);
        Assert.Equal((from.X, from.Z), (cam.Focus.X, cam.Focus.Z));
        Assert.Equal(yaw + 100 * 0.006f, cam.Yaw, 3);
    }

    /// <summary>The edge scrolls only with the pointer on the window and the window in front.</summary>
    [Fact]
    public void TheEdgeScrollsOnlyUnderThePointer()
    {
        CameraSettings.EdgeScroll = true;
        var cam = Camera();
        bool Moves(float x, bool onScreen = true, bool focused = true, bool overUi = false)
        {
            var from = cam.Focus;
            (_in.Mouse, _in.OnScreen, _in.Focused) = (new(x, 360), onScreen, focused);
            Frame(cam, overUi);
            return (cam.Focus.X, cam.Focus.Z) != (from.X, from.Z);
        }
        Assert.True(Moves(3) && Moves(1276));
        Assert.False(Moves(4) || Moves(1275));
        Assert.False(Moves(0, onScreen: false) || Moves(0, focused: false) || Moves(0, overUi: true));
    }

    // ------------------------------------------------------------------ double click

    [Theory]
    [InlineData(0.30, 3)]
    [InlineData(0.40, 1)]
    public void TwoClicksOnAUnitWithinADoubleTapSelectItsKind(double pause, int selected)
    {
        var sim = Game();
        var db = sim.World.Blueprints;
        int tank = db.Factions.RoleBlueprint(sim.World.Armies[0].Faction, FactionRoles.TankT1);
        for (int i = 0; i < 3; i++) sim.World.SpawnUnit(tank, 0, new Vector2(56 + i * 8, 64), 0);
        var runner = new SimRunner(sim);
        var cam = new RtsCamera(sim.World.Terrain);
        cam.LookAt(64, 64, 60);
        using var poses = new PoseTable(db, sim.World.Terrain); // as in the game: a click falls on the place a unit is drawn at
        var ctx = new GameContext
        {
            Db = db, Terrain = sim.World.Terrain, Runner = runner, Snapshots = new SnapshotInterpolator(runner) { Poses = poses }, Camera = cam,
            TerrainRenderer = null!, Feedback = new FeedbackMarkers(), ReadOnly = true, // no orders: the pointer over the ground asks nothing
        };
        var control = new SelectionController(ctx);
        var unit = ctx.Snapshots.Current.Units.First(u => u.Bp == tank);
        _in.Mouse = Draw3D.WorldToScreenEx(unit.Pos, cam.Camera, 1280, 720);
        void Click()
        {
            _in.Press(MouseKey.Left);
            control.Update(false);
            _in.NextFrame();
            _in.Release(MouseKey.Left);
            control.Update(false); // the release selects
        }
        Click();
        Assert.Single(control.Selected);
        _in.NextFrame(pause - 1 / 60.0);
        Click();
        Assert.Equal(selected, control.Selected.Count);
    }
}
