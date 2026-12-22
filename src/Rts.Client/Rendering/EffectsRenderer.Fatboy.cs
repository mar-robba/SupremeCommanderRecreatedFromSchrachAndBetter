using System.Numerics;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (Owner session 2026-11-17) Fatboy effects, client only, from the snapshot: while the Fatboy's factory works
/// (<see cref="UnitView.WorkProgress"/> in [0, 1), no builder order) three gold nanolathe beams run from the crane head
/// and the two arm tips of its assembly well (<see cref="UnitModels.FatboyEmitters"/>) to the unit being built, which
/// rides at the model origin; its four exhaust stacks (<see cref="UnitModels.FatboyStackTops"/>) breathe smoke,
/// thicker while it moves. Points follow the model's terrain tilt like <see cref="UnitRenderer"/>.
/// </summary>
public sealed partial class EffectsRenderer
{
    private bool[]? _fatboyBp;
    private float _fatboySmoke;
    private static readonly Vector4 FatboySmokeCol = new(0.2f, 0.2f, 0.22f, 0.32f);

    private void FatboyFrame(float dt, SimSnapshot cur, SimSnapshot? prev, float alpha, FrameView fv)
    {
        if (_fatboyBp == null)
        {
            _fatboyBp = new bool[_ctx.Db.Count];
            for (int i = 0; i < _fatboyBp.Length; i++) _fatboyBp[i] = _ctx.Db[i].Visual.Shape == "fatboy";
        }
        _fatboySmoke += dt;
        int puffs = 0;
        while (_fatboySmoke > 0.11f) { _fatboySmoke -= 0.11f; puffs++; }
        float zs = Math.Clamp(Atmosphere.CameraDistance / 90f, 1f, 3f), t = Atmosphere.Time;
        using (LoopTimer.Time(UnitLoop.Fatboy)) // (R1)
        for (int k = 0; k < cur.UnitCount; k++)
        {
            ref var v = ref cur.Units[k];
            if ((uint)v.Bp >= (uint)_fatboyBp.Length || !_fatboyBp[v.Bp] || (v.Flags & UnitFlags.UnderConstruction) != 0) continue;
            var (pos, h) = UnitRenderer.Interpolate(v, prev, alpha);
            if (!fv.SphereVisible(pos + new Vector3(0, 2f, 0), 7f)) continue;
            var size = _ctx.Db[v.Bp].Visual.Size;
            var frame = FatboyFrameMatrix(pos, h, size);
            if (v.WorkProgress >= 0 && v.WorkProgress < 1 && v.WorkMode is BuilderMode.None or BuilderMode.Build)
            {
                var target = Vector3.Transform(new Vector3(0, 0.6f, 0), frame);
                for (int e = 0; e < UnitModels.FatboyEmitters.Length; e++)
                    DrawWorkBeam(Vector3.Transform(UnitModels.FatboyEmitters[e], frame), target, KennelBuild, 0.07f * zs, t + e * 0.37f + v.Index * 0.11f, fv);
            }
            if (puffs == 0) continue;
            bool moving = prev != null && prev.TryGetUnit(v.Index, v.Gen, out var pv) && Vector3.DistanceSquared(pv.Pos, v.Pos) > 1e-4f;
            for (int p = 0; p < puffs; p++)
            for (int s = 0; s < UnitModels.FatboyStackTops.Length; s++)
            {
                if (!moving && ((s + p + _frame) & 1) == 1) continue; // idle: half the puffs
                var mouth = Vector3.Transform(UnitModels.FatboyStackTops[s], frame);
                _ps.Smoke(mouth, moving ? 0.32f : 0.24f, moving ? 2.2f : 1.6f, FatboySmokeCol, new Vector3(0, moving ? 1.3f : 0.9f, 0), 3.2f);
            }
        }
    }

    /// <summary>Design units of <see cref="UnitModels"/>' Fatboy → world, with the land-unit terrain tilt of
    /// <see cref="UnitRenderer"/> (up = 85 % of the ground normal).</summary>
    private Matrix4x4 FatboyFrameMatrix(Vector3 pos, float heading, Vector3 size)
    {
        var fwd = new Vector3(MathF.Cos(heading), 0, MathF.Sin(heading));
        var up = Vector3.UnitY;
        if (_ctx.Terrain is { } terrain) up = Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, terrain.GetNormal(pos.X, pos.Z), 0.85f));
        var z = Vector3.Normalize(fwd - up * Vector3.Dot(fwd, up));
        var x = Vector3.Cross(up, z);
        var scale = Matrix4x4.CreateScale(size / UnitModels.FatboyDesignSize);
        return scale * new Matrix4x4(x.X, x.Y, x.Z, 0, up.X, up.Y, up.Z, 0, z.X, z.Y, z.Z, 0, pos.X, pos.Y, pos.Z, 1);
    }
}
