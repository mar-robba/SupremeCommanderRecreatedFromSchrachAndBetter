using System.Numerics;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary>
/// (12b-2) Kennel drone meshes: one instance of <see cref="UnitModels.KennelDrone"/> per drone of
/// <see cref="StationDrones"/> (resting on its pad, flying, or circling the job), team-coloured, yawed to its heading
/// and pitched nose-down while it flies. The flight state is updated here first (idempotent; the effects pass draws the
/// drone beams from the same list).
/// </summary>
public sealed unsafe partial class UnitRenderer
{
    private UnitModel? _droneModel;
    /// <summary>Drone mesh scale: the true size (0.56 wide, on 0.57 pads) reads as a speck from the game camera.</summary>
    private const float DroneScale = 1.4f;

    /// <summary>Kennel drone flight state (set by GameSession from <see cref="EffectsRenderer.Drones"/>; null = no drones).</summary>
    public StationDrones? Drones;

    private void AddDrones(SimSnapshot cur, SimSnapshot? prev, float alpha, ReadOnlySpan<Vector4> teamCols, FrameView fv)
    {
        if (Drones == null) return;
        Drones.Update(cur, prev, alpha);
        if (Drones.List.Count == 0) return;
        _droneModel ??= UnitModels.KennelDrone();
        Use(_droneModel);
        foreach (var d in Drones.List)
        {
            if (!fv.SphereVisible(d.Pos, 0.6f)) continue;
            var col = (uint)d.Army < (uint)teamCols.Length ? teamCols[d.Army] : new Vector4(0.7f, 0.7f, 0.7f, 0);
            var fwd = new Vector3(MathF.Cos(d.Heading), 0, MathF.Sin(d.Heading));
            var x = new Vector3(MathF.Sin(d.Heading), 0, -MathF.Cos(d.Heading)); // model +X (see AddUnit)
            float c = MathF.Cos(d.Tilt), s = MathF.Sin(d.Tilt);
            var z = (fwd * c - Vector3.UnitY * s) * DroneScale; // nose down
            var y = (Vector3.UnitY * c + fwd * s) * DroneScale;
            x *= DroneScale;
            _droneModel.Body.Add(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, d.Pos.X, d.Pos.Y, d.Pos.Z, 1), col);
        }
    }
}
