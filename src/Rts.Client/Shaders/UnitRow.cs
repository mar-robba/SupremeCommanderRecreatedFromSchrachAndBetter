using System.Numerics;
using System.Runtime.InteropServices;

namespace Rts.Client.ShaderData;

/// <summary>
/// One unit at one tick as shaders read it (row.glsl): 64 bytes, index = the unit's slot, a table for the previous tick and
/// one for the current. What has no slot (dying units, drones, ghosts) has the same row in a table of the frame's own, with
/// <see cref="NoPreviousPose"/>. The contract is section 5 of docs/roadmap2/track-R-render-core.md; the other tables: UnitTables.cs.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct UnitRow
{
    /// <summary>In <see cref="Flags"/>: a new unit, a teleport, a slot used again. Only the current row counts; its writer sets it.</summary>
    public const uint NoPreviousPose = 1;

    /// <summary>In <see cref="Flags"/>: <see cref="Built"/> is what is left of a thing that burns away, not how high it is built.</summary>
    public const uint BurnsAway = 2;

    /// <summary>In <see cref="Flags"/>, beside <see cref="BurnsAway"/>: it goes under water, so there are no embers. Alone: the glow of who stands deep (<see cref="Damage"/> = how strong).</summary>
    public const uint Drowned = 4;

    /// <summary>In the upper half of <see cref="Flags"/>: how far a model is pressed together from above, as a building that falls in. The rest of the row turns it.</summary>
    /// <param name="left">Of its height.</param>
    public static uint Pressed(float left) => (uint)MathF.Round(Math.Clamp(1 - left, 0, 1) * 65535) << 16;

    public Vector3 Position;
    public float Scale;
    public Quaternion Rotation;

    /// <summary>Radians, never wrapped: from 3.1 to 3.2 and not to -3.1, because both sides mix them plainly.</summary>
    public float TurretYaw, TurretPitch;

    /// <summary>0 to 1 both: the damage taken, the part that is built.</summary>
    public float Damage, Built;

    /// <summary>The model in the low 16 bits (the blueprint's number: <see cref="ModelRow"/>), the army above.</summary>
    public uint ModelAndArmy;
    public uint Flags;

    /// <summary>The first bone row in the low 22 bits, how many above.</summary>
    public uint Bones;

    /// <summary>A color over the unit's own: red in the low byte, green, blue, and how much of it on top. 0 = none.</summary>
    public uint Tint;

    /// <summary>The same rule as row.glsl: the row between two ticks, with its position from the camera.</summary>
    public static UnitRow Between(in View view, in UnitRow before, in UnitRow now)
    {
        UnitRow pose = now;
        pose.Position = PlaceBetween(view, before, now);
        if ((now.Flags & NoPreviousPose) != 0) return pose;
        float t = view.Part;
        pose.Scale = Mix(before.Scale, now.Scale, t);
        Quaternion nearer = Quaternion.Dot(before.Rotation, now.Rotation) < 0 ? -before.Rotation : before.Rotation;
        pose.Rotation = Quaternion.Normalize(nearer * (1 - t) + now.Rotation * t);
        pose.TurretYaw = Mix(before.TurretYaw, now.TurretYaw, t);
        pose.TurretPitch = Mix(before.TurretPitch, now.TurretPitch, t);
        pose.Damage = Mix(before.Damage, now.Damage, t);
        pose.Built = Mix(before.Built, now.Built, t);
        return pose;
    }

    /// <summary>Only the position of <see cref="Between"/>: enough to know who is in view.</summary>
    public static Vector3 PlaceBetween(in View view, in UnitRow before, in UnitRow now)
    {
        Vector3 place = view.FromCamera(now.Position);
        return (now.Flags & NoPreviousPose) != 0 ? place : view.FromCamera(before.Position) * (1 - view.Part) + place * view.Part;
    }

    static float Mix(float a, float b, float t) => a * (1 - t) + b * t;

    /// <summary>A point of the model, from the camera; <c>this</c> is a pose of <see cref="Between"/>.</summary>
    public readonly Vector3 Placed(Vector3 inModel) => Position + Vector3.Transform(inModel * Scale, Rotation);

    /// <summary>The way back from <see cref="Placed"/>.</summary>
    public readonly Vector3 InModel(Vector3 placed) => Vector3.Transform(placed - Position, Quaternion.Conjugate(Rotation)) / Scale;
}
