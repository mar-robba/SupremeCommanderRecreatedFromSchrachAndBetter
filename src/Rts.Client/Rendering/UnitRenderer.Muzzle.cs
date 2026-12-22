using System.Numerics;
using Rts.Client.Rendering.Cad;
using Rts.Sim.Core;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// Shots leave the barrel tip (docs/architecture/rendering.md "Shots leave the barrel tip"): <see cref="AddUnit"/> records
/// where each drawn weapon turret stands this frame (the unit's matrix and turret basis, per slot);
/// <see cref="TryMuzzle"/> turns that pose and a <see cref="UnitModel.Muzzles"/> tip into a world point for
/// <see cref="EffectsRenderer"/>, which draws after the units. A pose is valid from this frame's <see cref="Draw"/> to
/// <see cref="EndMuzzleFrame"/>: units not drawn (culled, submerged, cloaked, icons only) have none and the effects keep
/// the sim's muzzle.
/// </summary>
public sealed unsafe partial class UnitRenderer
{
    /// <summary>Largest gap between a weapon's aim and the drawn turret (every pivot is drawn with the unit's turret
    /// heading) for which the weapon's shots leave the drawn barrels.</summary>
    public const float MuzzleYawTolerance = 0.35f;

    private struct MuzzlePose { public int Gen, Frame; public UnitModel? Model; public Matrix4x4 Body; public Vector3 Up, Tz; public bool Near; }
    private MuzzlePose[] _muzzlePose = new MuzzlePose[256];
    private int _poseFrame = 1;

    /// <summary>Called by <see cref="AddUnit"/> for a unit drawn from the snapshot (not a hologram, ghost or cargo).</summary>
    private void RecordMuzzlePose(UnitModel model, int index, in Matrix4x4 m, Vector3 up, Vector3 tz, bool near)
    {
        if (_rigK < 0 || _rigCur == null || index < 0 || model.Muzzles.Length == 0 || model.TurretMode != TurretMode.Weapon) return;
        if (index >= _muzzlePose.Length) Array.Resize(ref _muzzlePose, Math.Max(index + 1, _muzzlePose.Length * 2));
        _muzzlePose[index] = new MuzzlePose
        {
            Gen = _rigCur.Units[_rigK].Gen, Frame = _poseFrame, Model = model, Body = m, Up = up, Tz = tz,
            Near = near && model.Parts.Length > 0,
        };
    }

    /// <summary>(Track C, C4) A unit drawn with its jointed CAD model: where its tips start in <see cref="_cadTips"/>.</summary>
    private struct CadMuzzlePose { public int Gen, Frame, First; public CadMuzzles? Muzzles; }
    private CadMuzzlePose[] _cadMuzzle = new CadMuzzlePose[256];
    private readonly List<CadTip> _cadTips = new();

    /// <summary>Called by <see cref="AddCad"/>, the model's node matrices holding this unit's pose.</summary>
    private void RecordCadMuzzles(CadMesh j, int index, int gen, in Matrix4x4 m)
    {
        if (index >= _cadMuzzle.Length) Array.Resize(ref _cadMuzzle, Math.Max(index + 1, _cadMuzzle.Length * 2));
        _cadMuzzle[index] = new CadMuzzlePose { Gen = gen, Frame = _poseFrame, First = _cadTips.Count, Muzzles = j.Muzzles };
        j.Muzzles.Record(j.World, m, _cadTips);
    }

    /// <summary>Ends this frame's poses (the effects have used them); a frame without <see cref="Draw"/> then has none.</summary>
    public void EndMuzzleFrame() => _poseFrame++;

    /// <summary>World position of barrel <paramref name="barrel"/> (taken modulo the turret's tips) of weapon
    /// <paramref name="weapon"/> of unit <paramref name="src"/> as drawn this frame; false = not drawn this frame, no
    /// tips, or that weapon does not aim where the drawn turret points.</summary>
    public bool TryMuzzle(SimSnapshot cur, UnitHandle src, int weapon, int barrel, out Vector3 tip)
    {
        tip = default;
        int i = src.Index;
        if (src.Generation == 0 || (uint)i >= (uint)cur.SlotToView.Length) return false;
        if ((uint)i < (uint)_cadMuzzle.Length && _cadMuzzle[i] is { Muzzles: { } cad } cp && cp.Frame == _poseFrame && cp.Gen == src.Generation)
        {
            // (track C, C4) drawn with its CAD model: each weapon's own joints, never the unit's turret heading
            int ck = cur.SlotToView[i];
            if (ck < 0 || cur.Units[ck].Gen != src.Generation) return false;
            int cw = Math.Clamp(weapon, 0, Math.Clamp(_db[cur.Units[ck].Bp].Weapons.Length, 1, UnitStore.MaxWeapons) - 1);
            return cad.Find(_cadTips, cp.First, cw, barrel, cur.WeaponOf(ck, cw).Yaw, MuzzleYawTolerance, out tip);
        }
        if ((uint)i >= (uint)_muzzlePose.Length) return false;
        ref readonly var p = ref _muzzlePose[i];
        if (p.Frame != _poseFrame || p.Gen != src.Generation || p.Model == null) return false;
        int k = cur.SlotToView[i];
        if (k < 0 || cur.Units[k].Gen != src.Generation) return false;
        var model = p.Model;
        int nw = Math.Min(_db[cur.Units[k].Bp].Weapons.Length, UnitStore.MaxWeapons);
        int n = model.Muzzles.Length;
        if (nw <= 0 || n == 0 || model.TurretPivots.Length == 0) return false;
        int wi = Math.Clamp(weapon, 0, nw - 1);
        if (MathF.Abs(DMath.AngleDiff(cur.WeaponOf(k, wi).Yaw, cur.Units[k].TurretHeading)) > MuzzleYawTolerance) return false;
        int pi = Math.Min(wi, model.TurretPivots.Length - 1);
        var wp = Vector3.Transform(model.TurretPivots[pi], p.Body);
        var tx = Vector3.Cross(p.Up, p.Tz);
        var tm = new Matrix4x4(tx.X, tx.Y, tx.Z, 0, p.Up.X, p.Up.Y, p.Up.Z, 0, p.Tz.X, p.Tz.Y, p.Tz.Z, 0, wp.X, wp.Y, wp.Z, 1);
        float pitch = cur.WeaponOf(k, Math.Min(pi, nw - 1)).Pitch; // the pitch AddTurretParts draws at pivot pi
        tip = MuzzleTips.World(model.Muzzles[((barrel % n) + n) % n], tm, pitch, p.Near);
        return true;
    }
}
