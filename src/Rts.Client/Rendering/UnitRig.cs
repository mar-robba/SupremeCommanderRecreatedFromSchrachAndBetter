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
    /// <summary>Factory arm: slides back and forth along the model's z while the factory builds, at rest otherwise.</summary>
    Work,
    /// <summary>Build light: flashes while the factory builds, steady otherwise.</summary>
    Blink,
    /// <summary>Mass extractor piston: pumps up and down while the extractor runs (not paused).</summary>
    Pump,
    /// <summary>(R5) The leg of a ship that walks ashore: folded at the hull or standing on the ground, its two limbs as long as that takes.</summary>
    Reach,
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

    /// <summary>Tread scroll in world units: the distance travelled, wrapped every <see cref="TreadWrap"/> units (a multiple
    /// of every detail tile, so the texture does not jump; small numbers keep the shader's float precise).</summary>
    public static float TreadPhase(float distance)
    {
        float r = distance % TreadWrap;
        return r < 0 ? r + TreadWrap : r;
    }
    public const float TreadWrap = 256f;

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

    /// <summary>Shortest rotation turning unit direction <paramref name="a"/> into <paramref name="b"/>.</summary>
    public static Quaternion FromTo(Vector3 a, Vector3 b)
    {
        float d = Vector3.Dot(a, b);
        if (d > 0.999999f) return Quaternion.Identity;
        if (d < -0.999999f)
        {
            var ax = Vector3.Cross(Vector3.UnitX, a);
            if (ax.LengthSquared() < 1e-6f) ax = Vector3.Cross(Vector3.UnitY, a);
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(ax), MathF.PI);
        }
        return Quaternion.Normalize(new Quaternion(Vector3.Cross(a, b), 1 + d));
    }

    /// <summary>Rigid bone matrix (row-vector, model space): the rest bone <paramref name="from"/> → <paramref name="restEnd"/>
    /// turned and moved onto <paramref name="to"/> → <paramref name="newEnd"/> (same length: the IK keeps it).</summary>
    public static Matrix4x4 Bone(Vector3 from, Vector3 restEnd, Vector3 to, Vector3 newEnd) =>
        Matrix4x4.CreateTranslation(-from)
        * Matrix4x4.CreateFromQuaternion(FromTo(Vector3.Normalize(restEnd - from), Vector3.Normalize(newEnd - to)))
        * Matrix4x4.CreateTranslation(to);

    /// <summary>Pose of a two-bone leg (rest hip, knee, foot) reaching for <paramref name="foot"/> (model space; pulled
    /// in when out of reach): the upper and lower bone matrices, to be followed by the unit's matrix.</summary>
    public static (Matrix4x4 Upper, Matrix4x4 Lower) LegPose(Vector3 hip, Vector3 knee0, Vector3 foot0, Vector3 bend,
                                                             float upperLen, float lowerLen, ref Vector3 foot)
    {
        var knee = Knee(hip, ref foot, upperLen, lowerLen, bend);
        return (Bone(hip, knee0, hip, knee), Bone(knee0, foot0, knee, foot));
    }

    /// <summary>Ground plane under a walker's footprint: the height at (<paramref name="x"/>, <paramref name="z"/>) and the
    /// normal from four samples <paramref name="span"/> away (a big walker stands on the ground under its feet, not on
    /// the bump under its centre).</summary>
    public static (float Height, Vector3 Normal) GroundPlane(Func<float, float, float> ground, float x, float z, float span)
    {
        float e = ground(x + span, z), w = ground(x - span, z), n = ground(x, z + span), s = ground(x, z - span);
        var nrm = Vector3.Normalize(new Vector3((w - e) / (2 * span), 1f, (s - n) / (2 * span)));
        return (0.25f * (e + w + n + s), nrm);
    }

    /// <summary>Ground under a foot relative to the body's plane, limited so a bump never folds the leg past
    /// its hip (<paramref name="hipY"/> = the hip's height above the body plane).</summary>
    public static float FootGround(float residual, float hipY) => Math.Clamp(residual, -0.6f * hipY, 0.45f * hipY);

    /// <summary>Pitch of an aircraft from its climb: atan of vertical over horizontal speed, limited to ±0.5 rad.</summary>
    public static float ClimbPitch(float vy, float vh) =>
        Math.Clamp(MathF.Atan2(vy, MathF.Max(1f, vh)), -0.5f, 0.5f);

    /// <summary>Hover tilt of a gunship / VTOL: nose down with forward speed (fraction of its top speed), ≤ 0.22 rad.</summary>
    public static float HoverTilt(float speed, float maxSpeed) =>
        maxSpeed > 1e-3f ? 0.22f * Math.Clamp(speed / maxSpeed, 0f, 1f) : 0f;

    /// <summary>Part matrix (row-vector): rotate <paramref name="local"/> about <paramref name="pivot"/> (model space of the
    /// parent), then the parent's matrix.</summary>
    /// <summary>Phase offset of a structure part from its pivot's bearing (pistons and lights of one model out of step).</summary>
    public static float PartPhase(Vector3 pivot) => pivot.X == 0 && pivot.Z == 0 ? 0 : MathF.Atan2(pivot.Z, pivot.X);

    /// <summary>Factory arm slide along z (±<paramref name="amount"/>, period ~4 s) while working, 0 at rest.</summary>
    public static float WorkSlide(float time, float amount, int unitIndex, bool working) =>
        working ? amount * MathF.Sin(time * 1.6f + unitIndex * 0.7f) : 0;

    /// <summary>Build light state: on half of a 0.8 s cycle while working (phase from <paramref name="phase"/>), always on at rest.</summary>
    public static bool LightOn(float time, int unitIndex, float phase, bool working) =>
        !working || MathF.Sin(time * 7.85f + unitIndex * 0.7f + phase) >= 0;

    /// <summary>Piston lift (0..<paramref name="stroke"/>, period 1.6 s) while running, 0 when stopped.</summary>
    public static float PumpLift(float time, float stroke, int unitIndex, float phase, bool running) =>
        running ? stroke * 0.5f * (1 - MathF.Cos(time * 3.93f + unitIndex * 0.7f + phase)) : 0;

    public static Matrix4x4 About(Vector3 pivot, in Matrix4x4 local, in Matrix4x4 parent) =>
        Matrix4x4.CreateTranslation(-pivot) * local * Matrix4x4.CreateTranslation(pivot) * parent;
}
