using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Orders;

/// <summary>
/// (E6) Formation slots of a group order (Move / AttackMove / Patrol with more than one unit; transports spread their
/// drop points with it). A box centred on the target, facing from the group centroid to the target: rows by role
/// (<see cref="RoleRank"/>: direct fire in front, support in the middle, artillery behind), each row spaced by its own
/// largest radius, units placed so they do not cross (front-most to the front rows, left to right in a row). The
/// moving formation (virtual leader, column fold) is MovementSystem.Formation.cs; it reuses these slots.
/// Pure and deterministic: ties end on the unit index, no hash order, no trig.
/// </summary>
public static class Formations
{
    /// <summary>Free space between two units of neighbouring slots (world units).</summary>
    public const float Gap = 1.2f;

    /// <summary>Row of a role: 0 = front (direct-fire combat units), 1 = middle (anti-air only, shields, engineers,
    /// commanders, intel, unarmed), 2 = back (artillery and other indirect fire). From categories and weapons only.</summary>
    public static int RoleRank(UnitBlueprint bp)
    {
        if (bp.Has(UnitCategory.Artillery) || bp.Has(UnitCategory.IndirectFire)) return 2;
        if (bp.Has(UnitCategory.Engineer) || bp.Has(UnitCategory.Commander) || bp.Has(UnitCategory.Shield)) return 1;
        bool ground = false, artillery = false;
        foreach (var wpn in bp.Weapons)
        {
            if (wpn.Ballistic && wpn.MuzzleVelocity > 0) artillery = true;
            else if ((wpn.TargetMask & ~LayerMask.Air) != 0) ground = true;
        }
        if (ground) return 0;
        return artillery ? 2 : 1;
    }

    /// <summary>The facing of a group order: unit vector from the group centroid to the target ((1, 0) when they coincide).</summary>
    public static Vector2 Facing(SimWorld w, List<int> units, Vector2 target)
    {
        var centroid = Vector2.Zero;
        foreach (int i in units) centroid += w.Units.Pos[i];
        centroid /= Math.Max(1, units.Count);
        var fwd = target - centroid;
        return DMath.LengthSquared(fwd) > 1e-4f ? DMath.Normalize(fwd) : new Vector2(1, 0);
    }

    /// <summary>Slot offsets from the target, one per unit (same order as <paramref name="units"/>), and the facing.</summary>
    public static Vector2[] BoxOffsets(SimWorld w, List<int> units, Vector2 target, out Vector2 fwd)
    {
        int n = units.Count;
        fwd = Facing(w, units, target);
        var pos = new Vector2[n];
        var radius = new float[n];
        var rank = new int[n];
        for (int k = 0; k < n; k++)
        {
            int i = units[k];
            var bp = w.BpOf(i);
            pos[k] = w.Units.Pos[i];
            radius[k] = bp.Radius;
            rank[k] = RoleRank(bp);
        }
        return Layout(pos, radius, rank, units, fwd);
    }

    /// <summary>
    /// The box layout (pure). Columns = ceil(sqrt(2 n)); rows filled front to back by (role rank, position along
    /// <paramref name="fwd"/> rounded to a slot, lateral position, id); inside a row the units take the columns left to
    /// right by their lateral position. Lateral spacing per row = 2 x the row's largest radius + <see cref="Gap"/>; the
    /// distance between two rows = the sum of their largest radii + <see cref="Gap"/>. The box is centred on the target.
    /// </summary>
    public static Vector2[] Layout(ReadOnlySpan<Vector2> pos, ReadOnlySpan<float> radius, ReadOnlySpan<int> rank, List<int> ids, Vector2 fwd)
    {
        int n = pos.Length;
        var result = new Vector2[n];
        if (n == 0) return result;
        var right = new Vector2(-fwd.Y, fwd.X);
        float maxR = 0.5f;
        for (int k = 0; k < n; k++) maxR = MathF.Max(maxR, radius[k]);
        float spacing = maxR * 2f + Gap;
        int cols = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(n * 2f)), 1, n);
        int rows = (n + cols - 1) / cols;

        // Row assignment: role first, then front-most, then left to right, then id.
        var keys = new (int rank, float front, float lat, int id, int k)[n];
        for (int k = 0; k < n; k++)
            keys[k] = (rank[k], -MathF.Round(DMath.Dot(pos[k], fwd) / spacing), DMath.Dot(pos[k], right), ids[k], k);
        Array.Sort(keys, (a, b) =>
        {
            int c = a.rank.CompareTo(b.rank);
            if (c == 0) c = a.front.CompareTo(b.front);
            if (c == 0) c = a.lat.CompareTo(b.lat);
            return c != 0 ? c : a.id.CompareTo(b.id);
        });

        // Per-row largest radius (rows are full except the last).
        var rowR = new float[rows];
        for (int s = 0; s < n; s++) rowR[s / cols] = MathF.Max(MathF.Max(rowR[s / cols], 0.5f), radius[keys[s].k]);
        var rowZ = new float[rows];
        for (int r = 1; r < rows; r++) rowZ[r] = rowZ[r - 1] - (rowR[r - 1] + rowR[r] + Gap);
        float zMid = (rowZ[0] + rowZ[rows - 1]) * 0.5f;

        var row = new (float lat, int id, int k)[cols];
        for (int r = 0; r < rows; r++)
        {
            int first = r * cols, inRow = Math.Min(cols, n - first);
            for (int c = 0; c < inRow; c++) row[c] = (keys[first + c].lat, keys[first + c].id, keys[first + c].k);
            Array.Sort(row, 0, inRow, Comparer<(float lat, int id, int k)>.Create((a, b) =>
            {
                int c = a.lat.CompareTo(b.lat);
                return c != 0 ? c : a.id.CompareTo(b.id);
            }));
            float lat = rowR[r] * 2f + Gap;
            for (int c = 0; c < inRow; c++)
            {
                float x = (c - (inRow - 1) * 0.5f) * lat;
                result[row[c].k] = right * x + fwd * (rowZ[r] - zMid);
            }
        }
        return result;
    }

    /// <summary>True when a box-formation order of this type makes this unit face the order direction on arrival
    /// (order Aux = the facing, QueueEditSystem.StillTurning): Move, and AttackMove of units that do not build (an
    /// engineer's attack-move keeps its job in the order State, M6).</summary>
    public static bool FacesOnArrival(OrderType type, UnitBlueprint bp) =>
        type == OrderType.Move || type == OrderType.AttackMove && bp.Economy.BuildRate <= 0 && !bp.Has(UnitCategory.Engineer);
}
