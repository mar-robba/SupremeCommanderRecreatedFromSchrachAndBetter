using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Map;

namespace Rts.Client.Rendering;

/// <summary>What a unit leans on: it decides which rules of <see cref="PoseRules"/> apply.</summary>
public enum PoseKind : byte
{
    /// <summary>Leans with the ground.</summary>
    Ground,
    /// <summary>Leans with the ground, upright on the water.</summary>
    Hover,
    /// <summary>Always upright.</summary>
    Structure,
    /// <summary>Upright, rocked by the waves.</summary>
    Naval,
    /// <summary>Banks into turns, noses up and down.</summary>
    Air,
}

/// <summary>
/// (R3) How a unit stands: pure functions, in two halves. Once per tick (<see cref="Up"/>, <see cref="Rotation"/>; <see cref="PoseTable"/>
/// stores the result): ground tilt, bank, flight pitch. Every frame, for what is drawn only (<see cref="Bob"/>, <see cref="Rock"/>, the
/// matrices): what follows the clock and not the tick. A model's forward is +Z, its up +Y; heading h points along (cos h, sin h) in (x, z).
/// </summary>
public static class PoseRules
{
    public static bool IsAir(UnitBlueprint bp) => bp.Movement.Layer == MotionLayer.Air || (bp.Has(UnitCategory.Air) && bp.IsMobile);

    public static bool IsNaval(UnitBlueprint bp) =>
        bp.Movement.Layer is MotionLayer.Water or MotionLayer.Sub || UnitModels.BaseShape(bp.Visual.Shape) is "frigate" or "destroyer" or "cruiser" or "sub";

    public static PoseKind KindOf(UnitBlueprint bp) =>
        IsAir(bp) ? PoseKind.Air : IsNaval(bp) ? PoseKind.Naval : bp.IsStructure ? PoseKind.Structure
        : bp.Movement.Layer == MotionLayer.Hover ? PoseKind.Hover : PoseKind.Ground;

    public static Vector3 Forward(float heading) => new(MathF.Cos(heading), 0, MathF.Sin(heading));

    // ---- once per tick ----

    /// <summary>An aircraft's bank (radians) for its turn between two snapshots.</summary>
    public static float Bank(float turnPerTick) => Math.Clamp(turnPerTick * 4.5f, -0.75f, 0.75f);

    /// <summary>(V5) An aircraft's pitch from its last two places: nose up and down with the climb, a gunship (hovering flight) nose down
    /// with its forward speed.</summary>
    public static float FlightPitch(UnitBlueprint bp, Vector3 before, Vector3 now)
    {
        float vh = new Vector2(now.X - before.X, now.Z - before.Z).Length() / UnitRig.TickSeconds;
        float vy = (now.Y - before.Y) / UnitRig.TickSeconds;
        return bp.Has(UnitCategory.Gunship) || bp.IsVtol ? -UnitRig.HoverTilt(vh, bp.Movement.MaxSpeed) : UnitRig.ClimbPitch(vy, vh);
    }

    /// <summary>The unit's up at <paramref name="pos"/>; <paramref name="bank"/> and <paramref name="pitch"/> count for aircraft only.</summary>
    public static Vector3 Up(PoseKind kind, Vector3 pos, float heading, float bank, float pitch, Terrain? terrain)
    {
        if (kind == PoseKind.Air)
        {
            if (bank == 0 && pitch == 0) return Vector3.UnitY;
            var fwd = Forward(heading);
            var side = Vector3.Cross(Vector3.UnitY, fwd);
            var up = Vector3.Normalize(Vector3.UnitY * MathF.Cos(bank) - side * MathF.Sin(bank));
            return MathF.Abs(pitch) < 1e-3f ? up : Vector3.Normalize(up * MathF.Cos(pitch) - fwd * MathF.Sin(pitch));
        }
        if (kind is PoseKind.Naval or PoseKind.Structure || terrain == null) return Vector3.UnitY;
        if (kind == PoseKind.Hover && pos.Y <= terrain.WaterLevel + 0.05f) return Vector3.UnitY;
        return Lean(terrain.GetNormal(pos.X, pos.Z));
    }

    /// <summary>A body takes 85 % of the ground's tilt.</summary>
    public static Vector3 Lean(Vector3 groundNormal) => Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, groundNormal, 0.85f));

    /// <summary>Heading and up as one rotation: the row's.</summary>
    public static Quaternion Rotation(float heading, Vector3 up) => up == Vector3.UnitY
        ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f - heading)
        : Quaternion.CreateFromRotationMatrix(Body(Vector3.Zero, heading, up));

    // ---- every frame, for what is drawn ----

    /// <summary>How far the air or the waves lift a unit now.</summary>
    public static float Bob(PoseKind kind, float time, int index) => kind switch
    {
        PoseKind.Air => MathF.Sin(time * 1.7f + index * 0.37f) * 0.08f,
        PoseKind.Naval => MathF.Sin(time * 1.3f + index * 0.61f) * 0.05f,
        _ => 0,
    };

    /// <summary>The up of a ship among the waves.</summary>
    public static Vector3 Rock(float heading, float time, int index)
    {
        float t = time * 1.3f + index * 0.61f;
        var fwd = Forward(heading);
        var side = Vector3.Cross(Vector3.UnitY, fwd);
        return Vector3.Normalize(Vector3.UnitY + side * (MathF.Sin(t * 0.8f) * 0.03f) + fwd * (MathF.Sin(t * 1.1f) * 0.02f));
    }

    /// <summary>The matrix of a body (row vectors): forward as near to the heading as <paramref name="up"/> allows.</summary>
    public static Matrix4x4 Body(Vector3 pos, float heading, Vector3 up)
    {
        var fwd = Forward(heading);
        var z = Vector3.Normalize(fwd - up * Vector3.Dot(fwd, up));
        return Basis(Vector3.Cross(up, z), up, z, pos);
    }

    public static Matrix4x4 Body(Vector3 pos, Quaternion rotation)
    {
        var m = Matrix4x4.CreateFromQuaternion(rotation);
        m.M41 = pos.X; m.M42 = pos.Y; m.M43 = pos.Z;
        return m;
    }

    /// <summary>The directions of a turret that points along the map's <paramref name="yaw"/> and turns in the plane of its body; the row
    /// is the body's own forward when that yaw is straight up from the plane.</summary>
    public static Matrix4x4 Turret(in Matrix4x4 body, float yaw)
    {
        var up = new Vector3(body.M21, body.M22, body.M23);
        var tf = Forward(yaw);
        var z = tf - up * Vector3.Dot(tf, up);
        z = z.LengthSquared() > 1e-6f ? Vector3.Normalize(z) : new Vector3(body.M31, body.M32, body.M33);
        return Basis(Vector3.Cross(up, z), up, z, default);
    }

    private static Matrix4x4 Basis(Vector3 x, Vector3 y, Vector3 z, Vector3 pos) =>
        new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, pos.X, pos.Y, pos.Z, 1);
}
