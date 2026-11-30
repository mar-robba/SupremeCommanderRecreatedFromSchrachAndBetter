using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.Tests;

/// <summary>Small hand-made worlds for pathfinding/movement tests: thin forwards to <see cref="TestWorld"/> (A7).</summary>
public static class PathTestUtil
{
    /// <summary>Repository blueprints plus a test frigate (naval, Water layer, radius 0.8 -> clearance 2).</summary>
    public static BlueprintDb NavalDb => TestWorld.NavalDb;

    /// <summary>A world of n x n cells whose vertex heights come from height(x, z) (TestWorld.Heights, armies A / B).</summary>
    public static Simulation World(int n, Func<int, int, float> height, float waterLevel = 2f, BlueprintDb? db = null, ulong seed = 1) =>
        TestWorld.Heights(n, height, waterLevel).With(db ?? TestUtil.Db).Seed(seed).Sim;

    public static UnitHandle Spawn(Simulation sim, string bp, int army, Vector2 pos, float heading = 0) =>
        sim.World.SpawnUnit(sim.World.Blueprints.IndexOf(bp), army, pos, heading, complete: true);

    public static int CellX(Vector2 p) => (int)MathF.Floor(p.X);
    public static int CellZ(Vector2 p) => (int)MathF.Floor(p.Y);
}
