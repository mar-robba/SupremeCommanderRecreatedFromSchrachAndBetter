using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Experimental;
using Rts.Sim.Persistence;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>
/// (M3) Death weapons from data (Combat/DeathWeapons): a complete unit with a DeathWeapon block blasts at its death
/// point at least one tick after it dies, so a row of power generators goes up link by link (one per tick), and a
/// chain survives save / load. T3 power generator: 5500 within 10 (FAF 3810 UEB1301 DeathWeapon); our area damage
/// falls off to 50 % at the edge, so the neighbours are pre-damaged to make the chain certain.
/// </summary>
public class DeathWeaponTests
{
    private const string Pgen = "uef_t3_power_generator";
    private const float Spacing = 8f;

    private static Simulation NewGame()
    {
        var sim = TestUtil.NewSkirmish(seed: 42, mapSize: 256);
        TestUtil.ClearMapProps(sim.World);
        return sim;
    }

    /// <summary>A row of <paramref name="n"/> T3 power generators of army 1 at the map centre (far from both start
    /// commanders); all but the first pre-damaged to <paramref name="hp"/>.</summary>
    private static UnitHandle[] Row(Simulation sim, int n, float hp)
    {
        var w = sim.World;
        var c = new Vector2(w.Terrain.Width, w.Terrain.Height) * 0.5f;
        foreach (var a in w.Armies)
            Assert.True(Vector2.Distance(w.Units.Pos[a.Commander.Index], c) > 60, "start commander too close to the test area");
        var row = new UnitHandle[n];
        for (int k = 0; k < n; k++)
        {
            row[k] = TestUtil.Spawn(sim, Pgen, 1, c + new Vector2((k - n / 2) * Spacing, 0));
            if (k > 0) w.Units.Health[row[k].Index] = hp;
        }
        return row;
    }

    [Fact]
    public void BlueprintsCarryDeathWeapons()
    {
        var db = TestUtil.Db;
        var t3 = db[db.IndexOf(Pgen)].DeathWeapon;
        Assert.NotNull(t3);
        Assert.Equal(5500f, t3!.Damage);
        Assert.Equal(10f, t3.Radius);
        // the old Experimental.DeathDamage block reads into the same DeathWeapon
        foreach (var bp in db.All)
            if (bp.Experimental is { DeathDamage: > 0 } x && bp.DeathWeapon is { } dw)
                Assert.True(dw.Damage > 0 && dw.Radius > 0, bp.Id);
    }

    [Fact]
    public void PowerGeneratorRowChainsOneLinkPerTick()
    {
        var sim = NewGame();
        var w = sim.World;
        var row = Row(sim, 4, hp: 2500);
        w.KillUnit(row[0].Index, UnitHandle.None);
        var diedAt = new int[row.Length];
        diedAt[0] = w.Tick;
        for (int step = 0; step < 20; step++)
        {
            sim.Step();
            for (int k = 1; k < row.Length; k++)
                if (diedAt[k] == 0 && !w.Units.IsActive(row[k])) diedAt[k] = w.Tick;
        }
        for (int k = 1; k < row.Length; k++)
        {
            Assert.True(diedAt[k] > 0, $"generator {k} survived the chain");
            Assert.True(diedAt[k] > diedAt[k - 1], $"generator {k} died on tick {diedAt[k]}, not after {k - 1} ({diedAt[k - 1]})");
        }
        Assert.Equal(diedAt[1] + 2, diedAt[3]); // one link per tick (Delay 0 = the next tick)
        Assert.Empty(ExperimentalState.Of(w).Blasts);
    }

    [Fact]
    public void BlastNeverHitsOnTheDeathTick()
    {
        var sim = NewGame();
        var w = sim.World;
        var row = Row(sim, 2, hp: 100);
        // dies inside DamageSystem of the next step
        w.Events.Damage.Add(new DamageEvent { Target = row[0], Source = UnitHandle.None, SourceArmy = 0, Amount = 1e6f });
        sim.Step();
        Assert.False(w.Units.IsActive(row[0]));
        Assert.True(w.Units.IsActive(row[1]), "the blast landed on the death tick");
        Assert.Equal(100f, w.Units.Health[row[1].Index]);
        Assert.Single(ExperimentalState.Of(w).Blasts);
        Assert.Equal(w.Tick + 1, ExperimentalState.Of(w).Blasts[0].DueTick);
        sim.Step();
        Assert.False(w.Units.IsActive(row[1]));
    }

    [Fact]
    public void ChainSurvivesSaveLoad()
    {
        var sim = NewGame();
        var w = sim.World;
        var row = Row(sim, 5, hp: 2500);
        w.KillUnit(row[0].Index, UnitHandle.None);
        sim.Step(); // link 1 dies, its blast is queued
        Assert.NotEmpty(ExperimentalState.Of(w).Blasts);
        var copy = SaveGame.Decode(SaveGame.Encode(SaveGame.Capture(sim, new GameInfo(), null, "chain")), TestUtil.Db).Sim;
        Assert.Equal(sim.StateHash(), copy.StateHash());
        for (int t = 0; t < 10; t++) { sim.Step(); copy.Step(); }
        Assert.Equal(sim.StateHash(), copy.StateHash());
        for (int k = 0; k < row.Length; k++)
            Assert.Equal(w.Units.IsActive(row[k]), copy.World.Units.IsActive(row[k]));
        Assert.False(copy.World.Units.IsActive(row[^1]), "the chain stopped after the load");
    }
}
