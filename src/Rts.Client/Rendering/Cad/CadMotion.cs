using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, C4) The latest shot of a weapon: its tick, the barrel it started from and how many barrels it used,
/// one after the other (<see cref="MuzzleMath.Fired"/>: the turn the effects count). <c>default</c> = none.</summary>
public readonly record struct CadShot(int Tick, int First, int Count);

/// <summary>What a recoil or a sway joint keeps from frame to frame (<see cref="CadUnitState.Motion"/>).</summary>
public struct CadJointMotion
{
    /// <summary>Recoil: the ticks of this barrel's last shot and of the one before, −inf = none.</summary>
    public double Shot, Before;
    /// <summary>Sway: angle (degrees) and its speed (degrees per second).</summary>
    public float Angle, Speed;
    /// <summary>Sway: the pivot's world position and velocity at the last frame that moved time; X NaN = not known yet.</summary>
    public Vector3 At, Velocity;
    /// <summary>Sway: the time of that frame, seconds.</summary>
    public double Time;
}

/// <summary>
/// (Track C, C4) The secondary motion of a CAD unit (rendering.md "CAD models"): recoil of the barrel in turn, the sway of
/// an antenna, the rest state of the hatch. Pure, one joint at a time, no allocation.
/// </summary>
public static class CadMotion
{
    /// <summary>Antenna: natural frequency (Hz), damping ratio, distance from the pivot to the whip's middle (metres).</summary>
    public const float SwayHz = 1.5f, SwayDamping = 0.25f, SwayArm = 1.4f;
    /// <summary>Shortest step (seconds) the antennas advance by.</summary>
    public const float MinStep = 0.001f;
    /// <summary>Hatch: seconds at rest before it opens (a unit adds up to <see cref="HatchSpread"/> of its own, so a
    /// group does not open in step); the speed (units per second) from which a unit moves.</summary>
    public const float HatchAfter = 4f, HatchSpread = 1.5f, MovingSpeed = 0.05f;

    public static CadJointMotion Still => new() { Shot = double.NegativeInfinity, Before = double.NegativeInfinity, At = new(float.NaN), Velocity = new(float.NaN) };

    /// <summary>Whether a shot used barrel <paramref name="barrel"/> of a weapon with <paramref name="barrels"/> tips.</summary>
    public static bool Uses(in CadShot s, int barrel, int barrels)
    {
        if (s.Count <= 0 || barrels <= 0 || barrel >= barrels) return false;
        int first = ((s.First % barrels) + barrels) % barrels;
        return (barrel - first + barrels) % barrels < s.Count;
    }

    /// <summary>The slide of a recoil joint (0..<paramref name="travel"/>) at render tick <paramref name="tick"/>. The barrel's own
    /// shots are kept, not the weapon's: a fast gun fires the other barrel while this one still returns; a new shot
    /// of this one pushes it back from where it is.</summary>
    public static float Recoil(ref CadJointMotion m, bool fired, int shotTick, double tick, float travel)
    {
        if (fired && shotTick != m.Shot) { m.Before = m.Shot; m.Shot = shotTick; }
        return MathF.Max(Slide(m.Shot), Slide(m.Before));

        float Slide(double shot) => UnitRig.Recoil((float)((tick - shot) * UnitRig.TickSeconds), travel);
    }

    /// <summary>A damped spring, <paramref name="dt"/> seconds of its free motion from (<paramref name="angle"/>,
    /// <paramref name="speed"/>): the exact solution, the same at any frame rate.</summary>
    public static void Spring(ref float angle, ref float speed, float dt)
    {
        const float w = 2 * MathF.PI * SwayHz, zw = SwayDamping * w;
        float wd = w * MathF.Sqrt(1 - SwayDamping * SwayDamping);
        var (s, c) = MathF.SinCos(wd * dt);
        float e = MathF.Exp(-zw * dt), a = angle, v = speed;
        angle = e * (a * c + (v + zw * a) / wd * s);
        speed = e * (v * c - (zw * v + w * w * a) / wd * s);
    }

    /// <summary>The sway about one axis of an antenna standing on <paramref name="at"/> (world). Its foot follows the unit and the turret;
    /// a change of the foot's velocity leaves the whip behind (a kick of the spring), so constant speed gives rest. Held
    /// within ±<paramref name="amplitude"/> degrees.</summary>
    /// <param name="axis">The joint's axis in its parent's frame, <paramref name="parent"/> and <paramref name="unit"/> as in <see cref="CadAim.ToParent"/>.</param>
    /// <param name="arm">Game units from the foot to the whip's middle.</param>
    public static float Sway(ref CadJointMotion m, Vector3 at, Vector3 axis, in Matrix4x4 parent, in Matrix4x4 unit, float arm, float amplitude, double time)
    {
        if (float.IsNaN(m.At.X)) { m.At = at; m.Time = time; return m.Angle; }
        float dt = (float)(time - m.Time);
        if (dt < MinStep) return m.Angle; // the way made goes to the next frame: a velocity over no time is noise
        m.Time = time;
        var velocity = (at - m.At) / dt;
        if (!float.IsNaN(m.Velocity.X))
        {
            var lag = CadAim.ToParent(m.Velocity - velocity, parent, unit);
            m.Speed += Vector3.Dot(Vector3.Cross(Vector3.UnitY, lag), axis) / arm * (180f / MathF.PI);
        }
        m.At = at;
        m.Velocity = velocity;
        Spring(ref m.Angle, ref m.Speed, dt);
        if (MathF.Abs(m.Angle) > amplitude)
        {
            m.Angle = MathF.CopySign(amplitude, m.Angle);
            if (m.Speed * m.Angle > 0) m.Speed = 0;
        }
        return m.Angle;
    }

    /// <summary>The hatch: open once the unit has been still, without a target, for <see cref="HatchAfter"/> seconds (its own
    /// share <paramref name="phase"/> of the spread added); closed at once when it moves or a weapon engages.</summary>
    public static bool Hatch(ref float still, float speed, bool engaged, float seconds, float phase)
    {
        still = speed >= MovingSpeed || engaged ? 0 : still + seconds;
        return still >= HatchAfter + HatchSpread * phase;
    }
}
