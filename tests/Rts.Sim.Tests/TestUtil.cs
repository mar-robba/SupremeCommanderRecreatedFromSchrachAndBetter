using System.Numerics;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Rts.Sim.Tests;

/// <summary>The first test helpers (125+ call sites), now thin forwards to <see cref="TestWorld"/> (A7): new tests use
/// TestWorld directly.</summary>
public static class TestUtil
{
    /// <summary>Blueprints from the repository data folder (loaded once).</summary>
    public static BlueprintDb Db => TestWorld.Db;

    /// <summary>Skirmish without AI players (tests drive every army themselves; AI tests opt in explicitly).</summary>
    public static Simulation NewSkirmish(int seed = 42, int mapSize = 256, int players = 2) =>
        TestWorld.Skirmish(seed, mapSize, players).Sim;

    public static UnitHandle Spawn(Simulation sim, string bp, int army, Vector2 pos, float heading = 0) =>
        sim.World.SpawnUnit(Db.IndexOf(bp), army, pos, heading, complete: true);

    /// <summary>Removes the generator's trees and rocks (tests that count wrecks).</summary>
    public static void ClearMapProps(Rts.Sim.World.SimWorld w) => TestWorld.ClearMapProps(w);

    public static void Run(Simulation sim, int ticks, params Command[] firstTickCommands)
    {
        sim.Step(firstTickCommands);
        for (int t = 1; t < ticks; t++) sim.Step();
    }
}
