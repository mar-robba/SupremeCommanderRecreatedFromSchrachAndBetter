using System.Numerics;
using Raylib_cs;
using Rts.Client.Input;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>(V11) Cinematic camera for replays and observers (key F3, flag <c>--cinematic</c>): an auto-director
/// (<see cref="CinematicDirector"/> over an <see cref="ActionScorer"/> fed by the snapshot's effect events) picks
/// the hottest cell, the camera flies there in an arc (smooth cut, the distance lifts mid-flight), then orbits slowly;
/// with no action it tours the camera bookmarks along a Catmull-Rom path. Letterbox bars, HUD hidden. Drives
/// <see cref="RtsCamera"/> only through LookAt / SetYaw / PitchOverride; reads only effect events (hard rule 3).</summary>
public sealed class CinematicCamera
{
    public bool Active { get; private set; }
    /// <summary>Flag `--cinematic`: start the session with the cinematic camera on.</summary>
    public static bool StartOn;
    public const float ShotDistance = 110f, Pitch = 0.62f, OrbitRate = 0.06f, TourRate = 0.07f;
    private CinematicDirector? _dir;
    private Vector2 _from, _to;
    private float _fromDist, _toDist, _fly = 1f, _tourU;
    private readonly List<Vector3> _tour = new();

    public void SetActive(bool on, RtsCamera cam)
    {
        Active = on;
        cam.PitchOverride = on ? Pitch : null;
        if (on)
        {
            _from = _to = new Vector2(cam.Focus.X, cam.Focus.Z);
            _fromDist = _toDist = cam.Distance;
            _fly = 1f;
        }
        else cam.LookAt(cam.Focus.X, cam.Focus.Z, cam.Distance);
    }

    /// <summary>One frame: feeds the scorer, lets the director cut, moves the camera.</summary>
    public void Update(float dt, RtsCamera cam, IReadOnlyList<EffectEvent> newEffects, CameraBookmarks? bookmarks, float mapW, float mapH)
    {
        _dir ??= new CinematicDirector(new ActionScorer(mapW, mapH));
        dt = MathF.Min(dt, 0.1f);
        foreach (var e in newEffects) _dir.Scorer.Add(e);
        int cut = _dir.Step(dt);
        var here = new Vector2(cam.Focus.X, cam.Focus.Z);
        if (cut >= 0)
        {
            _from = here; _fromDist = cam.Distance;
            _to = _dir.Scorer.CellCentre(cut);
            _toDist = ShotDistance;
            _fly = 0f;
        }
        float yaw = cam.Yaw + OrbitRate * dt;
        if (_fly < 1f)
        {
            _fly = MathF.Min(1f, _fly + dt / _dir.FlyTime);
            float e = CinematicMath.Ease(_fly);
            var p = Vector2.Lerp(_from, _to, e);
            float lift = MathF.Min(Vector2.Distance(_from, _to) * 0.5f, 400f);
            float d = float.Lerp(_fromDist, _toDist, e) + MathF.Sin(MathF.PI * e) * lift;
            cam.LookAt(p.X, p.Y, d);
        }
        else if (_dir.CurrentCell < 0 && bookmarks != null && BuildTour(bookmarks, here, cam.Distance))
        {
            _tourU = (_tourU + TourRate * dt) % (_tour.Count - 1);
            var p = CinematicMath.Path(_tour, _tourU);
            cam.LookAt(p.X, p.Z, p.Y);
        }
        cam.SetYaw(yaw);
    }

    private bool BuildTour(CameraBookmarks bm, Vector2 here, float dist)
    {
        _tour.Clear();
        for (int i = 0; i < CameraBookmarks.Slots; i++)
            if (bm.Recall(i) is CameraView v) _tour.Add(new Vector3(v.X, v.Distance, v.Z));
        if (_tour.Count < 2) return false;
        _tour.Add(_tour[0]); // loop back to the first bookmark
        return true;
    }

    /// <summary>Black bars top and bottom (2.39:1 inside the window).</summary>
    public static void DrawLetterbox()
    {
        int sw = Raylib.GetScreenWidth(), sh = Raylib.GetScreenHeight();
        int bar = CinematicLetterbox(sw, sh);
        if (bar <= 0) return;
        Raylib.DrawRectangle(0, 0, sw, bar, Color.Black);
        Raylib.DrawRectangle(0, sh - bar, sw, bar, Color.Black);
    }

    /// <summary>Height of each letterbox bar for a 2.39:1 picture (0 when the window is already that wide).</summary>
    public static int CinematicLetterbox(int sw, int sh) => Math.Max(0, (int)MathF.Round((sh - sw / 2.39f) * 0.5f));
}
