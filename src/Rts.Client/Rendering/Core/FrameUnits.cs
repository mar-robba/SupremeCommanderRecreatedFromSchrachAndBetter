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
    /// <param name="yaw">Of the turret, on the map.</param>
    public ref UnitRow Add(int model, int army, Vector3 position, Quaternion rotation, float yaw, float scale = 1)
    {
        if (Count == _rows.Length) Array.Resize(ref _rows, Count * 2);
        ref UnitRow row = ref _rows[Count++];
        row = new UnitRow
        {
            Position = position, Rotation = rotation, TurretYaw = yaw, Scale = scale, Built = 1, ModelAndArmy = (uint)model & 0xFFFF | (uint)army << 16, Flags = UnitRow.NoPreviousPose,
        };
        return ref row;
    }

    /// <summary><see cref="UnitRow.Tint"/>.</summary>
    /// <param name="amount">0 = the unit's own color, 1 = this one alone.</param>
    public static uint Tint(Vector3 color, float amount)
    {
        return Byte(color.X) | Byte(color.Y) << 8 | Byte(color.Z) << 16 | Byte(amount) << 24;
        static uint Byte(float part) => (uint)MathF.Round(Math.Clamp(part, 0, 1) * 255);
    }
}
