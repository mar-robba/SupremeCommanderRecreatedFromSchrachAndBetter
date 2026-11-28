using System.Numerics;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (V5) Unit parts and animation in the renderer (docs/architecture/rendering.md "Unit parts and animation"): the
/// <c>--anim on|off</c> switch, near units drawn with their rig (<see cref="UnitModel.BodyNear"/> + parts placed from the
/// snapshot: barrel pitch and recoil, legs by gait and ground IK, rotors), a per-slot motion state (distance walked).
/// Off (Low), far units (beyond <see cref="AnimNearDistance"/>), LOD units, holograms and rigless models: the rigid path.
/// </summary>
public sealed unsafe partial class UnitRenderer
{
    /// <summary>The graphics preset's value (<see cref="Menus.GraphicsSettings"/>: Medium and up); the CLI wins.</summary>
    public static bool AnimPreset = true;
    /// <summary>CLI <c>--anim on|off</c> (null = the preset decides).</summary>
    public static bool? AnimCli;
    public static bool AnimOn => AnimCli ?? AnimPreset;

    /// <summary>Preset rule of the animation switch: on from Medium (the materials' rule).</summary>
    public static bool AnimPresetOn(int quality, string? postFxSpec = null) =>
        Materials.TerrainStrataRules.PresetLevel(quality, postFxSpec) >= 1;

    /// <summary>Units farther than this from the camera are drawn rigid (parts too small to see).</summary>
    public const float AnimNearDistance = 110f;

    /// <summary>Per unit slot: generation, last render position and distance travelled (gait phase, tread scroll).</summary>
    private struct Motion { public int Gen; public Vector3 Pos; public float Dist; }
    private Motion[] _motion = new Motion[256];

    // Rig inputs of the unit AddUnit is drawing (set by Draw around its call; -1 = none: cargo, ghosts, gallery).
    private int _rigK = -1;
    private SimSnapshot? _rigCur, _rigPrev;
    private float _rigTick;
    private Vector3 _camPos;
    private bool _animFrame;
    private Matrix4x4 _gm;
    private Func<float, float, float>? _groundFn;

    private void BeginParts(in FrameView fv, SimSnapshot cur, SimSnapshot? prev, float alpha)
    {
        _animFrame = AnimOn;
        _camPos = fv.CamPos;
        _rigCur = cur;
        _rigPrev = prev;
        _rigTick = prev != null ? prev.Tick + alpha : cur.Tick;
    }

    /// <summary>The unit is drawn with its parts this frame.</summary>
    private bool NearFor(UnitModel model, Vector3 pos) =>
        _animFrame && model.Parts.Length > 0 && Vector3.DistanceSquared(_camPos, pos) <= AnimNearDistance * AnimNearDistance;

    private static int NearCount(UnitModel m)
    {
        int n = (m.BodyNear?.Count ?? 0) + (m.TurretNear?.Count ?? 0);
        foreach (var p in m.Parts) n += p.Mesh.Count;
        return n;
    }

    private static void ClearNear(UnitModel m)
    {
        m.BodyNear?.Clear(); m.TurretNear?.Clear();
        foreach (var p in m.Parts) { p.Mesh.Clear(); p.Lower?.Clear(); }
    }

    /// <summary>Draws the near meshes and parts of <paramref name="m"/>; returns the draw calls issued.</summary>
    private static int DrawNear(UnitModel m, bool again)
    {
        if (m.Parts.Length == 0) return 0;
        int n = DrawOne(m.BodyNear, again) + DrawOne(m.TurretNear, again);
        foreach (var p in m.Parts) n += DrawOne(p.Mesh, again) + DrawOne(p.Lower, again);
        return n;
    }

    private static int DrawOne(InstancedMesh? im, bool again)
    {
        if (im == null || im.Count == 0) return 0;
        if (again) im.DrawAgain(); else im.Draw();
        return 1;
    }

    /// <summary>Distance travelled by the unit in slot <paramref name="index"/> up to <paramref name="pos"/>.</summary>
    private float Travelled(int index, int gen, Vector3 pos)
    {
        if (index < 0) return 0;
        if (index >= _motion.Length) Array.Resize(ref _motion, Math.Max(index + 1, _motion.Length * 2));
        ref var mo = ref _motion[index];
        if (mo.Gen != gen) { mo.Gen = gen; mo.Pos = pos; mo.Dist = 0; }
        float d = new Vector2(pos.X - mo.Pos.X, pos.Z - mo.Pos.Z).Length();
        if (d < 8f) mo.Dist += d; // a jump (teleport, back from far) does not spin the gait
        mo.Pos = pos;
        return mo.Dist;
    }

    /// <summary>Body parts of a near unit (legs, body rotors); <paramref name="m"/> = the unit's matrix.</summary>
    private void AddBodyParts(UnitModel model, int index, in Matrix4x4 m, Vector4 col, float time)
    {
        float dist = 0, amp = 0;
        bool legs = false, moves = false;
        foreach (var p in model.Parts) { legs |= p.Channel == RigChannel.Leg; moves |= p.Channel is RigChannel.Leg or RigChannel.Tread; }
        if (moves && _rigK >= 0 && _rigCur != null)
        {
            ref var v = ref _rigCur.Units[_rigK];
            dist = Travelled(v.Index, v.Gen, new Vector3(m.M41, m.M42, m.M43));
            if (legs && _rigPrev != null && _rigPrev.TryGetUnit(v.Index, v.Gen, out var pv))
                amp = WalkAmplitude(new Vector2(v.Pos.X - pv.Pos.X, v.Pos.Z - pv.Pos.Z).Length() / UnitRig.TickSeconds, _db[v.Bp].Movement.MaxSpeed);
        }
        foreach (var p in model.Parts)
        {
            if (p.OnTurret) continue;
            switch (p.Channel)
            {
                case RigChannel.Leg:
                    AddLeg(model, p, in m, col, dist, amp);
                    break;
                case RigChannel.Spin:
                    p.Mesh.Add(UnitRig.About(p.Pivot, Matrix4x4.CreateRotationY(UnitRig.Spin(time, p.Amount, index)), m), col);
                    break;
                case RigChannel.Tread: // the shader scrolls the links (Shaders.Units.cs, instData2)
                    p.Mesh.Add(m, col, new Vector4(UnitRig.TreadPhase(dist), 1, p.Pivot.Y, 0));
                    break;
                case RigChannel.Work:
                    p.Mesh.Add(Matrix4x4.CreateTranslation(0, 0, UnitRig.WorkSlide(time, p.Amount, index, Working())) * m, col);
                    break;
                case RigChannel.Blink:
                    if (UnitRig.LightOn(time, index, UnitRig.PartPhase(p.Pivot), Working())) p.Mesh.Add(m, col);
                    break;
                case RigChannel.Pump:
                    p.Mesh.Add(Matrix4x4.CreateTranslation(0, UnitRig.PumpLift(time, p.Amount, index, UnitRig.PartPhase(p.Pivot), Running()), 0) * m, col);
                    break;
                default:
                    p.Mesh.Add(m, col);
                    break;
            }
        }
    }

    /// <summary>The near unit being drawn builds (factory arms, build lights): WorkMode Build with a target, not paused.</summary>
    private bool Working()
    {
        if (_rigK < 0 || _rigCur == null) return false;
        ref var v = ref _rigCur.Units[_rigK];
        return v.WorkMode == BuilderMode.Build && v.WorkProgress >= 0 && (v.Flags & UnitFlags.Paused) == 0;
    }

    /// <summary>The near structure being drawn runs (mex pistons): not paused.</summary>
    private bool Running() => _rigK < 0 || _rigCur == null || (_rigCur.Units[_rigK].Flags & UnitFlags.Paused) == 0;

    private void AddLeg(UnitModel model, UnitPart p, in Matrix4x4 m, Vector4 col, float dist, float amp)
    {
        float cycle = MathF.Max(0.05f, model.LegCycle);
        float phase = UnitRig.GaitPhase(dist, cycle, p.Amount);
        _gm = m;
        _groundFn ??= GroundInModel;
        _hipY = p.Pivot.Y;
        var foot = UnitRig.Foot(p.Foot, Vector3.UnitZ, 0.5f * cycle, 0.35f * p.Pivot.Y, amp, phase, _terrain != null ? _groundFn : static (_, _) => 0f);
        var (upper, lower) = UnitRig.LegPose(p.Pivot, p.Knee, p.Foot, p.Bend, p.UpperLen, p.LowerLen, ref foot);
        p.Mesh.Add(upper * m, col);
        p.Lower?.Add(lower * m, col);
    }

    /// <summary>(V5) Aircraft: nose up / down with the climb, a gunship (hovering flight) nose down with its forward
    /// speed; from the unit's previous and current snapshot views.</summary>
    private void FlightPitch(ref Vector3 up, Vector3 fwd)
    {
        if (_rigK < 0 || _rigCur == null || _rigPrev == null) return;
        ref var v = ref _rigCur.Units[_rigK];
        if (!_rigPrev.TryGetUnit(v.Index, v.Gen, out var pv)) return;
        var bp = _db[v.Bp];
        float vh = new Vector2(v.Pos.X - pv.Pos.X, v.Pos.Z - pv.Pos.Z).Length() / UnitRig.TickSeconds;
        float vy = (v.Pos.Y - pv.Pos.Y) / UnitRig.TickSeconds;
        float pitch = bp.Has(Rts.Sim.Data.UnitCategory.Gunship) || bp.IsVtol
            ? -UnitRig.HoverTilt(vh, bp.Movement.MaxSpeed) : UnitRig.ClimbPitch(vy, vh);
        if (MathF.Abs(pitch) < 1e-3f) return;
        up = Vector3.Normalize(up * MathF.Cos(pitch) - fwd * MathF.Sin(pitch));
    }

    /// <summary>A near walker stands on the ground plane under its footprint (<see cref="UnitRig.GroundPlane"/>): its
    /// height and 85 % of its tilt, like the terrain normal of the rigid path; the feet then reach the residual.</summary>
    private void FitWalker(UnitModel model, ref Vector3 pos, ref Vector3 up)
    {
        if (_terrain == null || model.FootSpan < 0.8f || pos.Y < _terrain.WaterLevel) return;
        _hFn ??= _terrain.GetHeight;
        var (h, n) = UnitRig.GroundPlane(_hFn, pos.X, pos.Z, model.FootSpan);
        pos.Y += h - _terrain.GetHeight(pos.X, pos.Z);
        up = Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, n, 0.85f));
    }
    private Func<float, float, float>? _hFn;

    /// <summary>Ground height under a model-space point of the unit drawn with matrix <see cref="_gm"/>, in its model
    /// space (the body is tilted to the terrain normal, so this is the residual of the slope under each foot).</summary>
    private float GroundInModel(float x, float z)
    {
        var w = Vector3.Transform(new Vector3(x, 0, z), _gm);
        float upY = MathF.Max(0.3f, _gm.M22);
        return UnitRig.FootGround((_terrain!.GetHeight(w.X, w.Z) - w.Y) / upY, _hipY);
    }
    private float _hipY;

    /// <summary>Turret parts of a near unit at turret pivot <paramref name="n"/> (barrels: pitch + recoil of weapon n).</summary>
    private void AddTurretParts(UnitModel model, int index, int n, in Matrix4x4 tm, Vector4 col, float time)
    {
        float pitch = 0, recoil = float.PositiveInfinity;
        if (_rigK >= 0 && _rigCur != null)
        {
            int nw = _db[_rigCur.Units[_rigK].Bp].Weapons.Length;
            if (nw > 0)
            {
                ref readonly var wv = ref _rigCur.WeaponOf(_rigK, Math.Min(n, Math.Min(nw, UnitStore.MaxWeapons) - 1));
                pitch = wv.Pitch;
                recoil = UnitRig.SinceShot(wv.ShotTick, _rigTick);
            }
        }
        foreach (var p in model.Parts)
        {
            if (!p.OnTurret) continue;
            switch (p.Channel)
            {
                case RigChannel.Pitch:
                case RigChannel.Recoil:
                {
                    var local = p.Channel == RigChannel.Pitch ? Matrix4x4.CreateRotationX(-pitch) : Matrix4x4.Identity;
                    p.Mesh.Add(Matrix4x4.CreateTranslation(0, 0, -UnitRig.Recoil(recoil, p.Amount)) * UnitRig.About(p.Pivot, local, tm), col);
                    break;
                }
                case RigChannel.Spin:
                    p.Mesh.Add(UnitRig.About(p.Pivot, Matrix4x4.CreateRotationY(UnitRig.Spin(time, p.Amount, index)), tm), col);
                    break;
                default:
                    p.Mesh.Add(tm, col);
                    break;
            }
        }
    }
}
