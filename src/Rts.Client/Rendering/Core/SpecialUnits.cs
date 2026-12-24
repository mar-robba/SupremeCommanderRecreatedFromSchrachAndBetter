using System.Numerics;
using Rts.Client.ShaderData;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary>
/// (R5) Writes what a frame shows of units beside the units of the snapshot, before <see cref="UnitPass.Choose"/>. It reads only the snapshot and what the client
/// made of it, so it knows no more than the player: a structure seen once comes from <see cref="SimSnapshot.Ghosts"/> and from nowhere else.
/// </summary>
public static class SpecialUnits
{
    /// <summary>What was seen once and may be gone: half gray, its lamps dimmer. The fog of war darkens it further.</summary>
    static readonly uint LastSeen = FrameUnits.Tint(new(0.36f, 0.37f, 0.39f), 0.55f);

    /// <summary>The true size (0.56 wide) is a speck from the game's camera.</summary>
    const float DroneScale = 1.4f;

    /// <param name="drones">Of the effects, which draw their beams (<see cref="EffectsRenderer.Drones"/>); null: none.</param>
    public static void Collect(UnitPass units, PoseTable poses, SimSnapshot cur, float alpha, StationDrones? drones)
    {
        FrameUnits rows = units.OfFrame;
        rows.Clear();
        for (int i = 0; i < cur.GhostCount; i++)
        {
            ref readonly GhostView ghost = ref cur.Ghosts[i];
            rows.Add(ghost.Bp, ghost.Army, ghost.Pos, PoseRules.Rotation(ghost.Heading, Vector3.UnitY), ghost.Heading).Tint = LastSeen;
        }
        if (drones == null) return;
        drones.Update(poses, cur, alpha);
        foreach (StationDrones.Drone drone in drones.List)
        {
            Vector3 up = Vector3.UnitY * MathF.Cos(drone.Tilt) + PoseRules.Forward(drone.Heading) * MathF.Sin(drone.Tilt); // nose down
            rows.Add(units.Pool.Drone, drone.Army, drone.Pos, PoseRules.Rotation(drone.Heading, up), drone.Heading, DroneScale);
        }
    }
}
