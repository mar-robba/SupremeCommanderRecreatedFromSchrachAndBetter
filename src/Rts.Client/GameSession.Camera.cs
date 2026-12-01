using Rts.Client.Input;
using Rts.Client.Rendering;

namespace Rts.Client;

/// <summary>(V11) Camera input of a frame: follow the selected units (Ctrl+F) and the cinematic camera (F3,
/// <c>--cinematic</c>), else the player's camera (RtsCamera.Update).</summary>
public sealed partial class GameSession
{
    private readonly CameraFollow _follow = new();
    private readonly CinematicCamera _cinematic = new();
    private bool _cinematicStarted;

    /// <summary>True while the cinematic camera drives the view (the HUD is hidden, letterbox drawn).</summary>
    public bool CinematicActive => _cinematic.Active;

    private void CameraFrame(float dt, bool overUi)
    {
        var ctx = Ctx;
        bool keys = !KeyboardCaptured && _sandbox?.TextFocused != true;
        if (!_cinematicStarted) { _cinematicStarted = true; if (CinematicCamera.StartOn) _cinematic.SetActive(true, _camera); }
        if (keys && Hotkeys.Cinematic.Pressed()) _cinematic.SetActive(!_cinematic.Active, _camera);
        if (_cinematic.Active)
        {
            _camera.EndFreeLook();
            _cinematic.Update(dt, _camera, _interp.NewEffects, _selection.Bookmarks, ctx.Terrain.Width, ctx.Terrain.Height);
            return;
        }
        _follow.Update(_camera, _interp.Current, _selection.Selected, keys);
        _camera.KeysEnabled = keys; // (owner session 2026-12-01) free look (W) not while typing
        _camera.Update(dt, overUi, ctx.PickGround);
    }
}
