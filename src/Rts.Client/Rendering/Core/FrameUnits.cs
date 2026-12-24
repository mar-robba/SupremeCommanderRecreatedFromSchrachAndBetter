using System.Numerics;
using Rts.Client.ShaderData;

namespace Rts.Client.Rendering;

/// <summary>
/// The frame's own table: solid things that are drawn from a unit's model and have no slot, or stand elsewhere than their unit (<see cref="SpecialUnits"/> writes
/// it, <see cref="UnitPass"/> sends it and draws it in the same calls as the units). A row is a pose of this frame on the map, already gone from tick to frame, and
/// nothing in it moves by itself: no waves, no bob, and a turret that would spin stands at the yaw it is given (<c>Stand</c> of units.glsl).
/// </summary>
public sealed class FrameUnits
{
    UnitRow[] _rows = new UnitRow[64];

    public int Count { get; private set; }
    public ReadOnlySpan<UnitRow> Rows => _rows.AsSpan(0, Count);

    public void Clear() => Count = 0;

    /// <param name="model">A number of <see cref="MeshPool"/>.</param>
    /// <param name="turn">Of the turret, from the front of the body, counted as headings are.</param>
    public ref UnitRow Add(int model, int army, Vector3 position, Quaternion rotation, float turn = 0, float scale = 1)
    {
        if (Count == _rows.Length) Array.Resize(ref _rows, Count * 2);
        ref UnitRow row = ref _rows[Count++];
        row = new UnitRow
        {
            Position = position, Rotation = rotation, TurretYaw = YawOf(rotation, turn), Scale = scale, Built = 1, ModelAndArmy = (uint)model & 0xFFFF | (uint)army << 16, Flags = UnitRow.NoPreviousPose,
        };
        return ref row;
    }

    /// <summary>The yaw on the map of a turret that is turned from the front of its body, however that lies, on its back too: the level direction that the
    /// shader (<c>Axes</c> of units.glsl) lays onto the turret's own.</summary>
    static float YawOf(Quaternion body, float turn)
    {
        Vector3 ahead = Vector3.Transform(new Vector3(-MathF.Sin(turn), 0, MathF.Cos(turn)), body), up = Vector3.Transform(Vector3.UnitY, body);
        Vector3 level = ahead - up * (ahead.Y / MathF.CopySign(MathF.Max(MathF.Abs(up.Y), 1e-3f), up.Y));
        return MathF.Atan2(level.Z, level.X);
    }

    /// <summary><see cref="UnitRow.Tint"/>.</summary>
    /// <param name="amount">0 = the unit's own color, 1 = this one alone.</param>
    public static uint Tint(Vector3 color, float amount)
    {
        return Byte(color.X) | Byte(color.Y) << 8 | Byte(color.Z) << 16 | Byte(amount) << 24;
        static uint Byte(float part) => (uint)MathF.Round(Math.Clamp(part, 0, 1) * 255);
    }
}
