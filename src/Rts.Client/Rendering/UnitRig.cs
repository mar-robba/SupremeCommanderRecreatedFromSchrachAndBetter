using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>(V5) What drives a part of a unit model (docs/architecture/rendering.md "Unit parts and animation").</summary>
public enum RigChannel : byte
{
    /// <summary>Turns about the parent's up axis by the weapon's turret yaw.</summary>
    Yaw,
    /// <summary>Elevates about the part's local X axis by the weapon's barrel pitch.</summary>
    Pitch,
    /// <summary>Slides back along the part's local -Z after the weapon's shot (and keeps the pitch of a Pitch parent).</summary>
    Recoil,
    /// <summary>Turns about the part's local Y axis at a constant speed (rotors, dishes).</summary>
    Spin,
    /// <summary>A walking leg: placed by the gait and the ground IK each frame.</summary>
    Leg,
    /// <summary>Tread faces: a texture phase in the unit shader from the distance travelled.</summary>
    Tread,
}

/// <summary>
/// (V5) Pure rig maths of the unit parts, from snapshot data only: recoil curve from the shot tick, angle
/// interpolation, spin, gait phase from the distance walked, foot placement on the ground and two-bone leg IK.
/// No raylib, no state: tested by <c>UnitRigTests</c>.
/// </summary>
public static class UnitRig
{
    public const float TickSeconds = 0.1f;
    /// <summary>Recoil: time to slide fully back, then time to return (s).</summary>
    public const float RecoilKick = 0.05f, RecoilReturn = 0.45f;

    /// <summary>Seconds since the shot of <paramref name="shotTick"/> at render tick <paramref name="renderTick"/>
    /// (= previous snapshot tick + alpha); +inf when the weapon has no recent shot.</summary>
    public static float SinceShot(int shotTick, float renderTick) =>
        shotTick < 0 ? float.PositiveInfinity : (renderTick - shotTick) * TickSeconds;

    /// <summary>Recoil slide (≥ 0, up to <paramref name="distance"/>): a fast kick back, then an eased return.
    /// Zero before the shot and once it is over.</summary>
    public static float Recoil(float sinceShot, float distance)
    {
        if (!(sinceShot >= 0) || float.IsInfinity(sinceShot)) return 0;
        if (sinceShot < RecoilKick) return distance * sinceShot / RecoilKick;
        float t = Math.Clamp((sinceShot - RecoilKick) / RecoilReturn, 0f, 1f);
        return distance * (1 - t * t * (3 - 2 * t));
    }

    /// <summary>Shortest-way interpolation of an angle.</summary>
    public static float LerpAngle(float a, float b, float t)
    {
        float d = (b - a) % MathF.Tau;
        if (d > MathF.PI) d -= MathF.Tau; else if (d < -MathF.PI) d += MathF.Tau;
        return a + d * t;
    }

    /// <summary>Spin angle of a rotor at <paramref name="time"/> s, offset per unit so a group does not turn in step.</summary>
    public static float Spin(float time, float speed, int unitIndex) => time * speed + unitIndex * 0.7f;

    /// <summary>Gait phase (radians, 0..2π) from the distance walked: one full cycle per <paramref name="stride"/>,
    /// so the feet do not slide whatever the speed. <paramref name="offset"/> = the leg's share of the cycle (0..1).</summary>
    public static float GaitPhase(float distance, float stride, float offset)
    {
        float c = stride > 1e-4f ? distance / stride + offset : offset;
        return (c - MathF.Floor(c)) * MathF.Tau;
    }

    /// <summary>Foot of a leg at gait <paramref name="phase"/>: the rest point (world xz) moved along
    /// <paramref name="fwd"/> by ±stride/2 (stance moves it back under the walking body, swing brings it forward and
    /// lifts it by up to <paramref name="lift"/>), on the ground height at that point. <paramref name="amp"/> 0..1
    /// fades the step in with speed; a standing unit keeps its feet at rest on the ground.</summary>
    public static Vector3 Foot(Vector3 rest, Vector3 fwd, float stride, float lift, float amp, float phase, Func<float, float, float> ground)
    {
        // phase 0..π = stance (foot on the ground, moving back), π..2π = swing (in the air, moving forward).
        float s = phase < MathF.PI ? 0.5f - phase / MathF.PI : -0.5f + (phase - MathF.PI) / MathF.PI;
        float up = phase < MathF.PI ? 0 : MathF.Sin(phase - MathF.PI);
        var p = rest + fwd * (amp * stride * s);
        p.Y = ground(p.X, p.Z) + amp * lift * up;
        return p;
    }

    /// <summary>Two-bone IK: the knee of a leg from <paramref name="hip"/> to <paramref name="foot"/> with bone lengths
    /// <paramref name="upper"/> and <paramref name="lower"/>, bent towards <paramref name="bend"/>. A foot out of reach is
    /// pulled in along the hip-foot line (<paramref name="foot"/> is updated).</summary>
    public static Vector3 Knee(Vector3 hip, ref Vector3 foot, float upper, float lower, Vector3 bend)
    {
        var d = foot - hip;
        float len = d.Length();
        var dir = len > 1e-5f ? d / len : -Vector3.UnitY;
        float max = (upper + lower) * 0.999f, min = MathF.Abs(upper - lower) * 1.001f + 1e-4f;
        float r = Math.Clamp(len, min, max);
        if (r != len) foot = hip + dir * r;
        float a = (upper * upper - lower * lower + r * r) / (2 * r);
        float hgt = MathF.Sqrt(MathF.Max(0, upper * upper - a * a));
        var perp = bend - dir * Vector3.Dot(bend, dir);
        perp = perp.LengthSquared() > 1e-8f ? Vector3.Normalize(perp) : Vector3.UnitY;
        return hip + dir * a + perp * hgt;
    }

    /// <summary>Pitch of an aircraft from its climb: atan of vertical over horizontal speed, limited to ±0.5 rad.</summary>
    public static float ClimbPitch(float vy, float vh) =>
        Math.Clamp(MathF.Atan2(vy, MathF.Max(1f, vh)), -0.5f, 0.5f);

    /// <summary>Hover tilt of a gunship / VTOL: nose down with forward speed (fraction of its top speed), ≤ 0.22 rad.</summary>
    public static float HoverTilt(float speed, float maxSpeed) =>
        maxSpeed > 1e-3f ? 0.22f * Math.Clamp(speed / maxSpeed, 0f, 1f) : 0f;

    /// <summary>Part matrix (row-vector): rotate <paramref name="local"/> about <paramref name="pivot"/> (model space of the
    /// parent), then the parent's matrix.</summary>
    public static Matrix4x4 About(Vector3 pivot, in Matrix4x4 local, in Matrix4x4 parent) =>
        Matrix4x4.CreateTranslation(-pivot) * local * Matrix4x4.CreateTranslation(pivot) * parent;
}
