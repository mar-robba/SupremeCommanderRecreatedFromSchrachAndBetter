using System.Numerics;
using Raylib_cs;
using Rts.Sim.Map;

namespace Rts.Client;

/// <summary>
/// SupCom-style camera: looks at a ground focus point; the mouse wheel zooms smoothly. <see cref="CameraSettings.ZoomToCursor"/>:
/// Bar (default) = BAR's spring camera: wheel in moves the camera along the ray through the cursor (the ground point
/// stays under it), wheel out from the screen centre, the tilt is free (Ctrl + wheel, End resets) and does not follow
/// the zoom; Recentre = wheel in eases the focus onto the point under the cursor (it ends at the centre), wheel out
/// keeps the centre; KeepUnderCursor = the point stays under the cursor. In the last two the tilt follows the
/// distance, from an oblique close-up to a top-down strategic view.
/// Pan: arrow keys, screen edges, middle-mouse drag. Rotate: Alt + middle-mouse drag or PageUp/PageDown,
/// Home resets the rotation. Free look (owner session 2026-12-01, Supreme Commander's Space + mouse): hold
/// <see cref="Input.Hotkeys.FreeLook"/> (W) and move the mouse: left / right rotates, up / down tilts down to ground
/// level (Bar mode; the other modes only rotate); the cursor is hidden and comes back where it was on release, the
/// view stays.
/// </summary>
public sealed class RtsCamera
{
    public Vector3 Focus;
    /// <summary>Current (smoothed) distance from the focus point.</summary>
    public float Distance = 80f;
    /// <summary>Distance the zoom is easing towards.</summary>
    public float TargetDistance = 80f;
    public float Yaw = MathF.PI * 0.5f;
    private float _targetYaw = MathF.PI * 0.5f;
    /// <summary>Closest wheel zoom (owner session 2026-12-17: was 8, now <see cref="CameraZoomMath.MinZoomDistance"/>).</summary>
    public float MinDistance = CameraZoomMath.MinZoomDistance;
    public float MaxDistance;
    public Camera3D Camera;
    /// <summary>False in automated screenshot runs so stray desktop input cannot move the camera.</summary>
    public bool InputEnabled = true;
    private readonly Terrain _terrain;
    private Vector3? _zoomAnchor;
    private Vector2 _anchorMouse;
    /// <summary>Ground point (x, z) the focus eases onto during a wheel-in recentre (null = none).</summary>
    private Vector2? _recentre;
    /// <summary>(V11, Bar mode) Free tilt in radians (eased towards its target), used as <see cref="Pitch"/>.</summary>
    public float Tilt = CameraZoomMath.DefaultTilt;
    /// <summary>(V9) Fixed pitch from <c>--camera x,z,dist,tiltDeg</c> (screenshots of the sky at a low tilt).</summary>
    public static float? StartTilt;
    private float _targetTilt = CameraZoomMath.DefaultTilt;
    /// <summary>(Bar mode) A zoom step is easing: the focus moves on the homothety about <see cref="_barAnchor"/>.</summary>
    private bool _barActive;
    private Vector3 _barAnchor, _barTargetFocus;
    /// <summary>(V11) Following units (Input/CameraFollow sets <see cref="FollowPoint"/> every frame): the focus eases
    /// onto it, the wheel zooms about the centre; any pan turns it off.</summary>
    public bool Following;
    public Vector2 FollowPoint;
    /// <summary>(Owner session 2026-12-01) The game's keys may drive the camera this frame (false while chat or a
    /// text field has the keyboard); only the free look reads it.</summary>
    public bool KeysEnabled = true;
    /// <summary>Free look is held: the cursor is hidden; it goes back to <see cref="_freeLookMouse"/> near the window
    /// edge and on release.</summary>
    public bool FreeLooking { get; private set; }
    private Vector2 _freeLookMouse, _freeLookLast;

    public RtsCamera(Terrain terrain)
    {
        _terrain = terrain;
        MaxDistance = MathF.Max(terrain.Width, terrain.Height) * 1.25f;
        Focus = new Vector3(terrain.Width * 0.5f, 0, terrain.Height * 0.5f);
        Camera = new Camera3D { Up = Vector3.UnitY, FovY = 45f, Projection = CameraProjection.Perspective };
        UpdateCamera();
    }

    /// <summary>0 = fully zoomed in, 1 = fully zoomed out.</summary>
    public float ZoomT => (Distance - MinDistance) / (MaxDistance - MinDistance);

    /// <summary>(Studio) Elevation angle used instead of the zoom-based one (null = from the distance).</summary>
    public float? PitchOverride;

    /// <summary>Elevation angle: about 40 degrees when close, nearly top-down in the strategic view.</summary>
    public float Pitch
    {
        get
        {
            if ((PitchOverride ?? StartTilt) is float po) return po;
            // Automated screenshot runs (input off) keep the zoom-based pitch, so --camera views and the shot list
            // look as before whatever the wheel mode.
            if (CameraSettings.ZoomToCursor == ZoomToCursorMode.Bar && InputEnabled) return Tilt;
            float t = Math.Clamp((MathF.Log(Distance) - MathF.Log(10f)) / (MathF.Log(260f) - MathF.Log(10f)), 0f, 1f);
            return float.Lerp(0.70f, 1.40f, MathF.Pow(t, 1.3f));
        }
    }

    public void LookAt(float x, float z, float distance)
    {
        Focus = new Vector3(x, _terrain.GetHeight(x, z), z);
        Distance = TargetDistance = Math.Clamp(distance, MinDistance, MaxDistance);
        _zoomAnchor = null;
        _recentre = null;
        _barActive = false;
        UpdateCamera();
    }

    /// <summary>(Studio) Looks at a 3D point (its height kept) from a distance and a rotation (radians).</summary>
    public void LookAtPoint(Vector3 focus, float distance, float yaw)
    {
        Focus = focus;
        Distance = TargetDistance = Math.Clamp(distance, 1f, MaxDistance); // close-ups may go under MinDistance
        Yaw = _targetYaw = yaw;
        _zoomAnchor = null;
        _recentre = null;
        _barActive = false;
        UpdateCamera();
    }

    /// <summary>Sets the camera rotation (radians, default PI/2 = looking towards -Z).</summary>
    public void SetYaw(float yaw)
    {
        Yaw = _targetYaw = yaw;
        UpdateCamera();
    }

    public void Update(float dt, bool mouseOverUi, Func<Vector2, Vector3?> pickGround)
    {
        dt = MathF.Min(dt, 0.1f);
        if (!InputEnabled)
        {
            EndFreeLook();
            ClampFocus(dt);
            UpdateCamera();
            return;
        }
        var mouse = FrameClock.Mouse;
        bool alt = Raylib.IsKeyDown(KeyboardKey.LeftAlt) || Raylib.IsKeyDown(KeyboardKey.RightAlt);
        bool ctrl = Raylib.IsKeyDown(KeyboardKey.LeftControl) || Raylib.IsKeyDown(KeyboardKey.RightControl);
        var focusBeforePan = Focus;
        bool bar = CameraSettings.ZoomToCursor == ZoomToCursorMode.Bar;

        // Free look (Supreme Commander's Space + mouse, here W): the mouse rotates and tilts round the focus.
        if (KeysEnabled && Input.Hotkeys.FreeLook.Down(0))
        {
            if (!FreeLooking) { FreeLooking = true; _freeLookMouse = _freeLookLast = mouse; Raylib.HideCursor(); }
            else
            {
                CameraZoomMath.FreeLook(ref _targetYaw, ref _targetTilt, mouse - _freeLookLast, bar);
                _freeLookLast = mouse;
                // The hidden cursor moves freely (no warp per frame: some systems drop motion after a warp); near
                // the window edge it goes back to where the look started, so the motion never stops.
                if (CameraZoomMath.NearEdge(mouse, Raylib.GetScreenWidth(), Raylib.GetScreenHeight()))
                {
                    Raylib.SetMousePosition((int)_freeLookMouse.X, (int)_freeLookMouse.Y);
                    _freeLookLast = _freeLookMouse;
                }
            }
            mouse = _freeLookMouse; // the wheel zoom aims where the look started
        }
        else EndFreeLook();

        // Rotation.
        if (Input.Hotkeys.Rotate.Down(0)) _targetYaw += 1.6f * dt;
        if (Input.Hotkeys.Rotate.Down(1)) _targetYaw -= 1.6f * dt;
        if (Input.Hotkeys.ResetRotation.Pressed()) _targetYaw = MathF.PI * 0.5f;
        if (alt && Raylib.IsMouseButtonDown(MouseButton.Middle)) _targetYaw += Raylib.GetMouseDelta().X * 0.006f;
        Yaw += (_targetYaw - Yaw) * (1f - MathF.Exp(-dt * 14f));

        // Keyboard / edge pan, speed proportional to zoom. (WASD is left to unit hotkeys: A = attack-move, S = stop.)
        float pan = Distance * 1.2f * dt * CameraSettings.PanSpeed;
        var fwd = new Vector3(MathF.Cos(Yaw), 0, MathF.Sin(Yaw));
        var right = new Vector3(-fwd.Z, 0, fwd.X);
        var move = Vector3.Zero;
        if (Input.Hotkeys.Pan.Down(0)) move -= fwd;
        if (Input.Hotkeys.Pan.Down(1)) move += fwd;
        if (Input.Hotkeys.Pan.Down(2)) move += right;
        if (Input.Hotkeys.Pan.Down(3)) move -= right;
        if (CameraSettings.EdgeScroll && !FrameClock.Fixed && !FreeLooking && Raylib.IsWindowFocused() && Raylib.IsCursorOnScreen() && !mouseOverUi)
        {
            int sw = Raylib.GetScreenWidth(), sh = Raylib.GetScreenHeight();
            const int edge = 3;
            if (mouse.X <= edge) move += right;
            if (mouse.X >= sw - edge - 1) move -= right;
            if (mouse.Y <= edge) move -= fwd;
            if (mouse.Y >= sh - edge - 1) move += fwd;
        }
        if (move != Vector3.Zero) { Focus += Vector3.Normalize(move) * pan; _zoomAnchor = null; _recentre = null; }

        // Middle mouse drag pans the map.
        if (!alt && Raylib.IsMouseButtonDown(MouseButton.Middle))
        {
            var d = Raylib.GetMouseDelta();
            float k = Distance / Raylib.GetScreenHeight() * 0.9f;
            Focus += right * d.X * k + fwd * d.Y * k;
            _zoomAnchor = null;
            _recentre = null;
        }

        // (V11) A pan ends a follow; otherwise the focus eases onto the followed units.
        if (Focus != focusBeforePan) Following = false;
        else if (Following)
        {
            float kf = 1f - MathF.Exp(-dt * 8f);
            Focus.X += (FollowPoint.X - Focus.X) * kf;
            Focus.Z += (FollowPoint.Y - Focus.Z) * kf;
        }

        float wheel = mouseOverUi ? 0 : Raylib.GetMouseWheelMove();
        if (bar)
        {
            // A pan during a zoom step carries the step along (the homothety moves with the view).
            var panned = Focus - focusBeforePan;
            if (_barActive && panned != Vector3.Zero) { _barAnchor += panned; _barTargetFocus += panned; }
            // Free tilt (Ctrl + wheel, End resets): independent of the zoom in this mode.
            if (ctrl && wheel != 0) { _targetTilt = CameraZoomMath.ClampTilt(_targetTilt + wheel * CameraZoomMath.TiltStep); wheel = 0; }
            if (Input.Hotkeys.ResetTilt.Pressed()) _targetTilt = CameraZoomMath.DefaultTilt;
            Tilt += (_targetTilt - Tilt) * (1f - MathF.Exp(-dt * 14f));
            if (wheel != 0)
            {
                // BAR spring camera: wheel in along the ray through the cursor, wheel out from the screen centre.
                var barAnchor = Focus;
                if (wheel > 0 && !Following && pickGround(mouse) is Vector3 g) barAnchor = g;
                float step = MathF.Pow(0.82f, wheel * CameraSettings.ZoomSpeed);
                _barTargetFocus = CameraZoomMath.BarBegin(Focus, Distance, ref TargetDistance, barAnchor, step, MinDistance, MaxDistance);
                _barAnchor = barAnchor;
                _barActive = true;
            }
            if (_barActive) CameraZoomMath.BarEase(ref Focus, ref Distance, TargetDistance, _barTargetFocus, _barAnchor, dt, ref _barActive);
            ClampFocus(dt);
            UpdateCamera();
            return;
        }
        if (CameraSettings.ZoomToCursor == ZoomToCursorMode.Recentre)
        {
            // Zoom to cursor (owner, 2026-12-01): wheel in = the focus eases onto the ground point under the
            // cursor while the distance eases, so the point ends at the centre; wheel out keeps the centre.
            if (wheel != 0)
            {
                TargetDistance = Math.Clamp(TargetDistance * MathF.Pow(0.82f, wheel * CameraSettings.ZoomSpeed), MinDistance, MaxDistance);
                if (wheel > 0 && !Following)
                {
                    if (_recentre == null || Vector2.Distance(mouse, _anchorMouse) > 3f)
                    {
                        if (pickGround(mouse) is Vector3 g)
                            _recentre = new Vector2(Math.Clamp(g.X, 0, _terrain.Width), Math.Clamp(g.Z, 0, _terrain.Height));
                        _anchorMouse = mouse;
                    }
                }
                else _recentre = null;
            }
            var f2 = new Vector2(Focus.X, Focus.Z);
            CameraZoomMath.Step(ref f2, ref Distance, TargetDistance, ref _recentre, dt);
            Focus.X = f2.X; Focus.Z = f2.Y;
            ClampFocus(dt);
            UpdateCamera();
            return;
        }

        // KeepUnderCursor: remember the ground point under the cursor and keep it there while easing.
        if (wheel != 0)
        {
            TargetDistance = Math.Clamp(TargetDistance * MathF.Pow(0.82f, wheel * CameraSettings.ZoomSpeed), MinDistance, MaxDistance);
            if (_zoomAnchor == null || Vector2.Distance(mouse, _anchorMouse) > 3f)
            {
                _zoomAnchor = Following ? null : pickGround(mouse);
                _anchorMouse = mouse;
            }
        }
        if (_zoomAnchor != null && Vector2.Distance(mouse, _anchorMouse) > 3f) _zoomAnchor = null;

        float before = Distance;
        Distance += (TargetDistance - Distance) * (1f - MathF.Exp(-dt * 11f));
        if (CameraZoomMath.Arrived(Distance, TargetDistance)) Distance = TargetDistance;

        ClampFocus(dt);
        UpdateCamera();
        if (_zoomAnchor is Vector3 anchor && MathF.Abs(before - Distance) > 1e-4f)
        {
            if (pickGround(mouse) is Vector3 now)
            {
                Focus.X += anchor.X - now.X;
                Focus.Z += anchor.Z - now.Z;
                ClampFocus(0);
                UpdateCamera();
            }
        }
        if (CameraZoomMath.Arrived(Distance, TargetDistance)) _zoomAnchor = null;
    }

    /// <summary>Ends a free look (key released, cinematic camera, input off): shows the cursor again.</summary>
    public void EndFreeLook()
    {
        if (!FreeLooking) return;
        FreeLooking = false;
        Raylib.SetMousePosition((int)_freeLookMouse.X, (int)_freeLookMouse.Y);
        Raylib.ShowCursor();
    }

    /// <summary>Cancels a wheel-in recentre (any pan does it).</summary>
    public void CancelRecentre() { _recentre = null; _barActive = false; }

    private void ClampFocus(float dt)
    {
        Focus.X = Math.Clamp(Focus.X, 0, _terrain.Width);
        Focus.Z = Math.Clamp(Focus.Z, 0, _terrain.Height);
        float ground = MathF.Max(_terrain.GetHeight(Focus.X, Focus.Z), _terrain.WaterLevel);
        Focus.Y = dt > 0 ? float.Lerp(Focus.Y, ground, MathF.Min(1, dt * 6)) : Focus.Y;
    }

    private void UpdateCamera()
    {
        float p = Pitch;
        var back = new Vector3(MathF.Cos(Yaw) * MathF.Cos(p), MathF.Sin(p), MathF.Sin(Yaw) * MathF.Cos(p));
        Camera.Target = Focus;
        Camera.Position = Focus + back * Distance;
        // Never go below the terrain when very close on hills (the clearance shrinks in a close-up).
        float minY = MathF.Max(_terrain.GetHeight(Camera.Position.X, Camera.Position.Z), _terrain.WaterLevel) + CameraZoomMath.GroundClearance(Distance);
        if (Camera.Position.Y < minY) Camera.Position.Y = minY;
    }
}

/// <summary>(V11) Pure maths of the wheel zoom (no raylib, tested in CameraZoomMathTests).</summary>
public static class CameraZoomMath
{
    /// <summary>Easing rate (1/s) shared by the distance and the recentring focus.</summary>
    public const float Rate = 11f;
    /// <summary>(Bar mode) Easing rate (1/s) of a zoom step: 95 % of the step in 0.25 s.</summary>
    public const float BarRate = 12f;
    /// <summary>(Bar mode) Tilt limits: near ground level (5 degrees) to top-down (89), step per wheel notch (5),
    /// default = the old zoom-based pitch at the start distance 80 (about 62 degrees).</summary>
    public const float MinTilt = 5f * MathF.PI / 180f, MaxTilt = 89f * MathF.PI / 180f, TiltStep = 5f * MathF.PI / 180f, DefaultTilt = 1.09f;

    public static float ClampTilt(float tilt) => Math.Clamp(tilt, MinTilt, MaxTilt);

    /// <summary>(Owner session 2026-12-17) Closest wheel zoom: 0.2 u from the focus, a view about 0.17 u high (a
    /// tank's road wheel fills the screen; it was 8 u before, a T1 tank a fifth of the view height).</summary>
    public const float MinZoomDistance = 0.2f;
    /// <summary>Clip planes of the game's 3D pass: the near plane at distance 2.5 u and more (as before), shorter
    /// in a close-up (<see cref="NearPlane"/>).</summary>
    public const float DefaultNear = 0.5f, Far = 6000f;

    /// <summary>Near clip plane for a camera <paramref name="distance"/> from its focus: a fifth of it, 0.03 ..
    /// <see cref="DefaultNear"/> (0.5 from 2.5 u up, so the usual views keep their depth precision).</summary>
    public static float NearPlane(float distance) => Math.Clamp(distance * 0.2f, 0.03f, DefaultNear);

    /// <summary>Least camera height over the ground / water: 2 u from 8 u up (as before), a quarter of the
    /// distance in a close-up, at least 0.05 u (clear of <see cref="NearPlane"/>).</summary>
    public static float GroundClearance(float distance) => Math.Clamp(distance * 0.25f, 0.05f, 2f);

    /// <summary>The easing distance has arrived: within 0.01 u from 1 u up, a hundredth of the target below (no
    /// visible snap at the closest zoom).</summary>
    public static bool Arrived(float distance, float target) => MathF.Abs(target - distance) < 0.01f * MathF.Min(1f, target);

    /// <summary>(Free look) Radians per pixel of mouse motion: rotation (as Alt + middle drag) and tilt.</summary>
    public const float FreeLookYawPerPixel = 0.006f, FreeLookTiltPerPixel = 0.005f;

    /// <summary>(Free look, owner session 2026-12-01) One frame of mouse motion <paramref name="delta"/> (pixels)
    /// while the free-look key is held: right turns the view the way Alt + middle drag does, up lowers the camera
    /// towards ground level (down = towards top-down), clamped to <see cref="MinTilt"/>..<see cref="MaxTilt"/>.
    /// Without <paramref name="tilt"/> (Recentre / KeepUnderCursor, whose pitch follows the zoom) it only rotates.</summary>
    public static void FreeLook(ref float yaw, ref float targetTilt, Vector2 delta, bool tilt)
    {
        yaw += delta.X * FreeLookYawPerPixel;
        if (tilt) targetTilt = ClampTilt(targetTilt + delta.Y * FreeLookTiltPerPixel);
    }

    /// <summary>(Free look) The hidden cursor is within <see cref="FreeLookEdge"/> pixels of the window edge: time to put
    /// it back where the look started.</summary>
    public static bool NearEdge(Vector2 mouse, int width, int height) =>
        mouse.X < FreeLookEdge || mouse.Y < FreeLookEdge || mouse.X > width - FreeLookEdge || mouse.Y > height - FreeLookEdge;

    public const float FreeLookEdge = 40f;

    /// <summary>(Bar mode) Starts a wheel step of factor <paramref name="step"/> (&lt;1 = in) on the target distance
    /// (clamped to min / max) and returns the focus the step ends on: the homothety about <paramref name="anchor"/>
    /// (the ground point under the cursor; the focus itself when zooming out) that takes the current distance to
    /// the new target. The camera then moves along the ray through the anchor, so the anchor stays at its pixel.</summary>
    public static Vector3 BarBegin(Vector3 focus, float distance, ref float targetDistance, Vector3 anchor, float step, float min, float max)
    {
        targetDistance = Math.Clamp(targetDistance * step, min, max);
        return anchor + (focus - anchor) * (targetDistance / distance);
    }

    /// <summary>(Bar mode) One frame of a zoom step: eases the distance and puts the focus on the same homothety
    /// (focus = anchor + (targetFocus - anchor) * distance / targetDistance), so every frame keeps the anchor at its
    /// pixel; <paramref name="active"/> turns false on arrival.</summary>
    public static void BarEase(ref Vector3 focus, ref float distance, float targetDistance, Vector3 targetFocus, Vector3 anchor, float dt, ref bool active)
    {
        distance += (targetDistance - distance) * (1f - MathF.Exp(-dt * BarRate));
        if (Arrived(distance, targetDistance)) distance = targetDistance;
        focus = anchor + (targetFocus - anchor) * (distance / targetDistance);
        if (distance == targetDistance) { focus = targetFocus; active = false; }
    }

    /// <summary>One frame: eases the distance towards <paramref name="targetDistance"/> and, while a recentre target
    /// is set, the focus (x, z) towards it with the same easing, so both arrive together. The target is cleared once
    /// both have arrived.</summary>
    public static void Step(ref Vector2 focus, ref float distance, float targetDistance, ref Vector2? recentre, float dt)
    {
        float k = 1f - MathF.Exp(-dt * Rate);
        distance += (targetDistance - distance) * k;
        if (Arrived(distance, targetDistance)) distance = targetDistance;
        if (recentre is Vector2 t)
        {
            focus += (t - focus) * k;
            if (Vector2.Distance(focus, t) < 0.01f) focus = t;
            if (focus == t && distance == targetDistance) recentre = null;
        }
    }
}
