using System.Numerics;
using Rts.Client.ShaderData;
using Rts.Sim.Data;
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
    /// <param name="deaths">Of the effects too: who arrives, and who dies.</param>
    /// <param name="time">As <see cref="UnitPass.Draw"/> gets it: what stands on a ship moves with it.</param>
    public static void Collect(UnitPass units, PoseTable poses, SimSnapshot? prev, SimSnapshot cur, float alpha, float time, StationDrones? drones, DeathAnimator? deaths)
    {
        FrameUnits rows = units.OfFrame;
        rows.Clear();
        units.Bones.Begin(poses, prev, cur, alpha, time);
        for (int i = 0; i < cur.GhostCount; i++)
        {
            ref readonly GhostView ghost = ref cur.Ghosts[i];
            rows.Add(ghost.Bp, ghost.Army, ghost.Pos, PoseRules.Rotation(ghost.Heading, Vector3.UnitY)).Tint = LastSeen;
        }
        // Never all units in a frame: both lists are found once a tick.
        foreach (int slot in poses.Lists[UnitList.Upgrading])
        {
            ref readonly UnitView unit = ref cur.At(slot);
            float was = prev != null && prev.TryGetUnit(unit.Index, unit.Gen, out UnitView before) && before.UpgradeBp == unit.UpgradeBp ? before.UpgradeFrac : unit.UpgradeFrac;
            Rising(unit, unit.UpgradeBp, MathF.Max(0.02f, was + (unit.UpgradeFrac - was) * alpha), 1.012f); // a little larger: their walls would flicker in one another
        }
        foreach (var (slot, look) in units.Selection.Special)
        {
            ref readonly UnitView unit = ref cur.At(slot);
            if (look == UnitLook.WarpingIn && deaths != null && deaths.WarpFrac(slot, unit.Gen, out float there))
            {
                Rising(unit, unit.Bp, there, 1);
                continue;
            }
            UnitRow at = poses.At(slot, alpha);
            if (look == UnitLook.WarpingIn) // over in the middle of a tick: solid, with its shadow, until the next one puts it into the lists
            {
                ref UnitRow whole = ref rows.Add(unit.Bp, unit.Army, at.Position, at.Rotation);
                (whole.TurretYaw, whole.Damage) = (at.TurretYaw, at.Damage);
                continue;
            }
            at = Moving(at, units.Pool[unit.Bp], time, slot);
            ref UnitRow glow = ref rows.Add(unit.Bp, unit.Army, at.Position, at.Rotation, scale: 1.012f);
            glow.TurretYaw = at.TurretYaw; // of the map; Add wants one from the front of the body
            glow.Flags |= UnitRow.Drowned;
            glow.Damage = units.Selection.Deep(unit);
        }
        for (int i = 0; i < (deaths?.Count ?? 0); i++)
            if (deaths!.TryGetPose(i, out DeathPose pose, out int model, out int army, out float turn)) Dying(rows, pose, model, army, turn, deaths.Sinks(i));
        for (int i = 0; i < cur.CargoViewCount; i++)
            if (cur.TryGetUnit(cur.CargoViews[i].Unit, cur.CargoViews[i].Gen, out UnitView carrier) && units.Selection.LookOf(carrier) is UnitLook.Solid or UnitLook.Cad)
                Carried(rows, units.Pool, Moving(poses.At(carrier.Index, alpha), units.Pool[carrier.Bp], time, carrier.Index), cur.CargoViews[i], cur.CargoUnits);
        if (drones == null) return;
        drones.Update(poses, cur, alpha);
        foreach (StationDrones.Drone drone in drones.List)
        {
            Vector3 up = Vector3.UnitY * MathF.Cos(drone.Tilt) + PoseRules.Forward(drone.Heading) * MathF.Sin(drone.Tilt); // nose down
            rows.Add(units.Pool.Drone, drone.Army, drone.Pos, PoseRules.Rotation(drone.Heading, up), scale: DroneScale);
        }

        void Rising(in UnitView unit, int model, float built, float larger)
        {
            UnitRow at = poses.At(unit.Index, alpha);
            rows.Add(model, unit.Army, at.Position, at.Rotation, scale: larger).Built = MathF.Min(built, 0.999f);
        }
    }

    /// <summary>The row with what the shader adds to it by itself (<c>Stand</c>): the bob of what flies, the waves under a ship.</summary>
    public static UnitRow Moving(UnitRow at, in ModelRow model, float time, int slot)
    {
        var kind = (PoseKind)model.Kind;
        at.Position.Y += PoseRules.Bob(kind, time, slot);
        if (kind != PoseKind.Naval) return at;
        Vector3 ahead = Vector3.Transform(Vector3.UnitZ, at.Rotation);
        float heading = MathF.Atan2(ahead.Z, ahead.X);
        at.Rotation = PoseRules.Rotation(heading, PoseRules.Rock(heading, time, slot));
        return at;
    }

    /// <summary>Who is carried: off the map, so not in the units of the snapshot. The carrier's army, turrets ahead.</summary>
    static void Carried(FrameUnits rows, MeshPool pool, in UnitRow carrier, in CargoView view, CargoUnitView[] all)
    {
        Span<(Vector3 At, float Scale)> places = stackalloc (Vector3, float)[CargoPlaces.Most];
        ReadOnlySpan<CargoUnitView> cargo = all.AsSpan(view.Start, Math.Min(view.Count, CargoPlaces.Most));
        var (model, army) = PoseTable.Who(carrier);
        int seen = CargoPlaces.Of(pool, model, view.Layer == (byte)CargoLayer.Land, cargo, places);
        for (int k = 0; k < seen; k++)
            rows.Add(cargo[k].Bp, army, carrier.Placed(places[k].At), carrier.Rotation, scale: places[k].Scale).Damage = 1 - cargo[k].HealthFrac;
    }

    /// <summary>Who falls, sinks or falls in: burnt in patches that spread, pressed together, and in the end full of holes.</summary>
    /// <param name="turn">Of the turret, from the front of the body.</param>
    public static ref UnitRow Dying(FrameUnits rows, in DeathPose pose, int model, int army, float turn, bool sinks)
    {
        Matrix4x4 turned = DeathAnim.Matrix(pose with { Pos = default, Squash = 1 });
        ref UnitRow row = ref rows.Add(model, army, pose.Pos, Quaternion.CreateFromRotationMatrix(turned), turn);
        row.Flags |= UnitRow.BurnsAway | (sinks ? UnitRow.Drowned : 0) | UnitRow.Pressed(pose.Squash);
        row.Built = pose.Visible;
        row.Damage = 0.75f + 0.25f * pose.Char; // from half on it shows
        return ref row;
    }
}
