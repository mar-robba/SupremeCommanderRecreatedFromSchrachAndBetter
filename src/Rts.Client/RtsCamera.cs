using System.Numerics;
using Raylib_cs;
using Rts.Sim.Map;

namespace Rts.Client;

/// <summary>
/// SupCom-style camera: looks at a ground focus point; the mouse wheel zooms smoothly towards the cursor
/// (wheel in: the focus eases onto the ground point under the cursor, which ends at the centre of the view;
/// wheel out: the centre stays; <see cref="CameraSettings.ZoomToCursor"/> = KeepUnderCursor keeps the old
/// behaviour, the point under the cursor stays under it) from an oblique close-up to a top-down strategic view.
/// Pan: arrow keys, screen edges, middle-mouse drag. Rotate: Alt + middle-mouse drag or PageUp/PageDown,
/// Home resets the rotation.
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
    public float MinDistance = 8f;
    public float MaxDistance;
    public Camera3D Camera;
    /// <summary>False in automated screenshot runs so stray desktop input cannot move the camera.</summary>
    public bool InputEnabled = true;
    private readonly Terrain _terrain;
    private Vector3? _zoomAnchor;
    private Vector2 _anchorMouse;
    /// <summary>Ground point (x, z) the focus eases onto during a wheel-in recentre (null = none).</summary>
    private Vector2? _recentre;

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
            if (PitchOverride is float po) return po;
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
            ClampFocus(dt);
            UpdateCamera();
            return;
        }
        var mouse = Raylib.GetMousePosition();
        bool alt = Raylib.IsKeyDown(KeyboardKey.LeftAlt) || Raylib.IsKeyDown(KeyboardKey.RightAlt);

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
        if (CameraSettings.EdgeScroll && Raylib.IsWindowFocused() && Raylib.IsCursorOnScreen() && !mouseOverUi)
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

        float wheel = mouseOverUi ? 0 : Raylib.GetMouseWheelMove();
        if (CameraSettings.ZoomToCursor == ZoomToCursorMode.Recentre)
        {
            // Zoom to cursor (owner, 2026-12-01): wheel in = the focus eases onto the ground point under the
            // cursor while the distance eases, so the point ends at the centre; wheel out keeps the centre.
            if (wheel != 0)
            {
                TargetDistance = Math.Clamp(TargetDistance * MathF.Pow(0.82f, wheel * CameraSettings.ZoomSpeed), MinDistance, MaxDistance);
                if (wheel > 0)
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
                _zoomAnchor = pickGround(mouse);
                _anchorMouse = mouse;
            }
        }
        if (_zoomAnchor != null && Vector2.Distance(mouse, _anchorMouse) > 3f) _zoomAnchor = null;

        float before = Distance;
        Distance += (TargetDistance - Distance) * (1f - MathF.Exp(-dt * 11f));
        if (MathF.Abs(TargetDistance - Distance) < 0.01f) Distance = TargetDistance;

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
        if (MathF.Abs(TargetDistance - Distance) < 0.01f) _zoomAnchor = null;
    }

    /// <summary>Cancels a wheel-in recentre (any pan does it).</summary>
    public void CancelRecentre() => _recentre = null;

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
        // Never go below the terrain when very close on hills.
        float minY = MathF.Max(_terrain.GetHeight(Camera.Position.X, Camera.Position.Z), _terrain.WaterLevel) + 2f;
        if (Camera.Position.Y < minY) Camera.Position.Y = minY;
    }
}

/// <summary>(V11) Pure maths of the wheel zoom (no raylib, tested in CameraZoomMathTests).</summary>
public static class CameraZoomMath
{
    /// <summary>Easing rate (1/s) shared by the distance and the recentring focus.</summary>
    public const float Rate = 11f;

    /// <summary>One frame: eases the distance towards <paramref name="targetDistance"/> and, while a recentre target
    /// is set, the focus (x, z) towards it with the same easing, so both arrive together. The target is cleared once
    /// both have arrived.</summary>
    public static void Step(ref Vector2 focus, ref float distance, float targetDistance, ref Vector2? recentre, float dt)
    {
        float k = 1f - MathF.Exp(-dt * Rate);
        distance += (targetDistance - distance) * k;
        if (MathF.Abs(targetDistance - distance) < 0.01f) distance = targetDistance;
        if (recentre is Vector2 t)
        {
            focus += (t - focus) * k;
            if (Vector2.Distance(focus, t) < 0.01f) focus = t;
            if (focus == t && distance == targetDistance) recentre = null;
        }
    }
}
