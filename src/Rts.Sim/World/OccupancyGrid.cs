using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Core;

namespace Rts.Sim.World;

/// <summary>
/// Which structure occupies each terrain cell (-1 = free). Updated sequentially when structures are
/// placed/destroyed; read by placement validation and pathfinding. <see cref="Version"/> increments on every
/// change so path caches can be invalidated.
/// </summary>
public sealed class OccupancyGrid
{
    public readonly int Width;
    public readonly int Height;
    public readonly int[] Cells;
    public int Version { get; private set; }

    public OccupancyGrid(int width, int height)
    {
        Width = width;
        Height = height;
        Cells = new int[width * height];
        Array.Fill(Cells, -1);
    }

    public bool IsBlocked(int cx, int cz) =>
        cx < 0 || cz < 0 || cx >= Width || cz >= Height || Cells[cz * Width + cx] >= 0;

    public int At(int cx, int cz) =>
        cx < 0 || cz < 0 || cx >= Width || cz >= Height ? -1 : Cells[cz * Width + cx];

    /// <summary>Footprint rectangle (in cells) of a structure centered at pos.</summary>
    public static (int x0, int z0, int x1, int z1) Footprint(UnitBlueprint bp, Vector2 pos)
    {
        int x0 = (int)MathF.Round(pos.X - bp.FootprintX * 0.5f);
        int z0 = (int)MathF.Round(pos.Y - bp.FootprintZ * 0.5f);
        return (x0, z0, x0 + bp.FootprintX - 1, z0 + bp.FootprintZ - 1);
    }

    /// <summary>Snaps a structure center so its footprint aligns to cell boundaries.</summary>
    public static Vector2 SnapStructure(UnitBlueprint bp, Vector2 pos)
    {
        var (x0, z0, _, _) = Footprint(bp, pos);
        return new Vector2(x0 + bp.FootprintX * 0.5f, z0 + bp.FootprintZ * 0.5f);
    }

    /// <summary>(E2) True once the nav data reads changes from the log (PathService.EnsureGrids turns it on).</summary>
    public bool TrackChanges;
    /// <summary>(E2) Dirty-rectangle log since the nav data last read it: per Stamp/Clear the clipped footprint
    /// (x0, z0, x1, z1) in <see cref="ChangeRects"/> and the cell values before the write, row-major, in
    /// <see cref="ChangeOld"/>. Saved (a tick's worth at most); null in saves from before E2.</summary>
    public List<int>? ChangeRects;
    public List<int>? ChangeOld;
    public bool HasPendingChanges => ChangeRects is { Count: > 0 };

    private void LogRect(int x0, int z0, int x1, int z1)
    {
        if (!TrackChanges) return;
        x0 = Math.Max(0, x0); z0 = Math.Max(0, z0); x1 = Math.Min(Width - 1, x1); z1 = Math.Min(Height - 1, z1);
        if (x0 > x1 || z0 > z1) return;
        (ChangeRects ??= new()).Add(x0); ChangeRects.Add(z0); ChangeRects.Add(x1); ChangeRects.Add(z1);
        ChangeOld ??= new();
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
            ChangeOld.Add(Cells[z * Width + x]);
    }

    /// <summary>(E2) Starts a fresh log (the nav data was just built from <see cref="Cells"/>).</summary>
    public void StartTracking()
    {
        TrackChanges = true;
        ChangeRects?.Clear();
        ChangeOld?.Clear();
    }

    /// <summary>(E2) Writes the logged old values back, newest first: <see cref="Cells"/> as the nav data last saw
    /// it. The log is kept (the caller restores the current cells after building from these).</summary>
    public void UndoPendingChanges()
    {
        if (ChangeRects == null || ChangeOld == null) return;
        int o = ChangeOld.Count;
        for (int r = ChangeRects.Count - 4; r >= 0; r -= 4)
        {
            int x0 = ChangeRects[r], z0 = ChangeRects[r + 1], x1 = ChangeRects[r + 2], z1 = ChangeRects[r + 3];
            o -= (x1 - x0 + 1) * (z1 - z0 + 1);
            int k = o;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                Cells[z * Width + x] = ChangeOld[k++];
        }
    }

    public void Stamp(UnitBlueprint bp, Vector2 pos, int unitIndex)
    {
        var (x0, z0, x1, z1) = Footprint(bp, pos);
        LogRect(x0, z0, x1, z1);
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
            if (x >= 0 && z >= 0 && x < Width && z < Height) Cells[z * Width + x] = unitIndex;
        Version++;
    }

    public void Clear(UnitBlueprint bp, Vector2 pos, int unitIndex)
    {
        var (x0, z0, x1, z1) = Footprint(bp, pos);
        LogRect(x0, z0, x1, z1);
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
            if (x >= 0 && z >= 0 && x < Width && z < Height && Cells[z * Width + x] == unitIndex) Cells[z * Width + x] = -1;
        Version++;
    }

    /// <summary>True if the footprint is inside the map, unoccupied and on suitable terrain for the structure.</summary>
    public bool CanPlace(UnitBlueprint bp, Vector2 pos, Terrain terrain)
    {
        var (x0, z0, x1, z1) = Footprint(bp, pos);
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            if (IsBlocked(x, z)) return false;
            if (!Naval.NavalRules.CellBuildable(terrain, bp, x, z)) return false; // land, or deep enough water
        }
        if (bp.Economy.RequiresMassDeposit || bp.Economy.RequiresHydroDeposit)
        {
            var type = bp.Economy.RequiresMassDeposit ? DepositType.Mass : DepositType.Hydrocarbon;
            bool found = false;
            foreach (var d in terrain.Deposits)
                if (d.Type == type && DMath.DistanceSquared(d.Pos, pos) < 1.0f) { found = true; break; }
            if (!found) return false;
        }
        return true;
    }
}
