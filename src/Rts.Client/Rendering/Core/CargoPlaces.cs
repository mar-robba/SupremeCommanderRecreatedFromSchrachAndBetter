using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary>
/// (R5) Where the units a carrier holds are on it, in the space of its model: land units hang under a transport in up to three columns, front first, with the
/// belly's clamps a little over their tops; aircraft stand on the pads of a staging facility, on the marked places of a flight deck, or in a grid on any other carrier.
/// </summary>
public static class CargoPlaces
{
    public const int Most = 64;

    /// <summary>Of the models that hang, on a deck, on a pad: all smaller than they are, so that a full carrier has room.</summary>
    const float Hanging = 0.8f, OnDeck = 0.7f, OnPad = 0.9f;

    /// <param name="cargo">At most <see cref="Most"/>.</param>
    /// <returns>How many have a place: what is past the last pad is not seen.</returns>
    public static int Of(MeshPool pool, int carrier, bool land, ReadOnlySpan<CargoUnitView> cargo, Span<(Vector3 At, float Scale)> places)
    {
        if (land) { Hang(pool, carrier, cargo, places); return cargo.Length; }
        VisualBlueprint looks = pool.Blueprints[carrier].Visual;
        for (int k = 0; k < cargo.Length; k++)
        {
            float scale = OnDeck;
            Vector3 at;
            bool room = true;
            if (UnitModels.BaseShape(looks.Shape) == "air_staging") (room, scale) = (UnitModels.StagingPad(k, looks.Size, out at), OnPad);
            else if (looks.Shape == "atlantis") room = UnitModels.AtlantisSpot(k, looks.Size, out at);
            else if (looks.Shape == "cy_carrier") room = UnitModels.CyCarrierSpot(k, looks.Size, out at);
            else
            {
                int across = Math.Max(1, (int)(looks.Size.X / 2));
                at = new Vector3((k % across - (across - 1) * 0.5f) * 2, pool[carrier].MaxY, k / across * -2.2f + looks.Size.Z * 0.3f);
            }
            if (!room) return k;
            places[k] = (at + Vector3.UnitY * (0.02f - pool[cargo[k].Bp].MinY * scale), scale);
        }
        return cargo.Length;
    }

    static void Hang(MeshPool pool, int carrier, ReadOnlySpan<CargoUnitView> cargo, Span<(Vector3 At, float Scale)> places)
    {
        const float gap = 0.12f;
        BlueprintDb db = pool.Blueprints;
        Vector3 hull = db[carrier].Visual.Size;
        float widest = 0.1f, longest = 0;
        foreach (ref readonly CargoUnitView unit in cargo) widest = MathF.Max(widest, db[unit.Bp].Visual.Size.X);
        int columns = Math.Clamp((int)(0.9f * hull.X / (widest * Hanging + gap)), 1, 3);
        float apart = 0.9f * hull.X / columns, scale = MathF.Min(Hanging, MathF.Max(0.2f, (apart - gap) / widest));
        Span<float> filled = stackalloc float[columns];
        Span<int> columnOf = stackalloc int[cargo.Length];
        for (int k = 0; k < cargo.Length; k++) // each to the shortest column
        {
            int column = 0;
            for (int c = 1; c < columns; c++) if (filled[c] < filled[column] - 1e-4f) column = c;
            float length = db[cargo[k].Bp].Visual.Size.Z * scale;
            columnOf[k] = column;
            places[k].At.Z = -filled[column] - length / 2;
            filled[column] += length + gap;
            longest = MathF.Max(longest, filled[column] - gap);
        }
        float fit = MathF.Min(1, 0.92f * hull.Z / longest); // all of it shrinks to the length of the hull
        for (int k = 0; k < cargo.Length; k++)
        {
            int column = columnOf[k];
            float ahead = ((filled[column] - gap) / 2 + places[k].At.Z) * fit;
            places[k] = (new((column - (columns - 1) * 0.5f) * apart, pool[carrier].MinY + 0.03f - pool[cargo[k].Bp].MaxY * scale * fit, ahead), scale * fit);
        }
    }
}
