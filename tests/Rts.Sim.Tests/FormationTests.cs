using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(E6) Formation slots (Orders/Formations.cs): roles, per-row spacing, no crossing, arrival facing.</summary>
public class FormationTests
{
    private static UnitBlueprint Bp(string id) => TestUtil.Db[id];

    [Fact]
    public void RoleRankPutsDirectFireFrontSupportMiddleArtilleryBack()
    {
        Assert.Equal(0, Formations.RoleRank(Bp("uef_t1_tank")));
        Assert.Equal(1, Formations.RoleRank(Bp("uef_t1_engineer")));
        Assert.Equal(1, Formations.RoleRank(Bp("uef_t1_mobile_aa")));
        Assert.Equal(2, Formations.RoleRank(Bp("uef_t1_artillery")));
    }

    [Fact]
    public void LayoutPutsRolesInRowsFrontToBack()
    {
        // 6 artillery in front of 6 tanks (by position): the tanks still take the front rows.
        int n = 12;
        var pos = new Vector2[n];
        var rad = new float[n];
        var rank = new int[n];
        var ids = new List<int>();
        for (int k = 0; k < n; k++)
        {
            pos[k] = new Vector2(k < 6 ? 10 : 0, k % 6 * 2f);
            rad[k] = 0.6f;
            rank[k] = k < 6 ? 2 : 0;
            ids.Add(k);
        }
        var fwd = new Vector2(1, 0);
        var off = Formations.Layout(pos, rad, rank, ids, fwd);
        // 5 columns: row 0 = 5 tanks, row 1 = the 6th tank and 4 artillery, row 2 = 2 artillery.
        float minTank = off.Skip(6).Min(o => o.X), maxArt = off.Take(6).Max(o => o.X);
        Assert.True(minTank >= maxArt - 1e-3f, $"a tank ({minTank}) is behind the artillery ({maxArt})");
        Assert.True(off.Skip(6).Average(o => o.X) > off.Take(6).Average(o => o.X) + 2f, "the tanks are not in front");
        // Centred on the target.
        var mean = off.Aggregate(Vector2.Zero, (a, b) => a + b) / n;
        Assert.True(MathF.Abs(mean.X) < 1.5f && MathF.Abs(mean.Y) < 1.5f, $"box not centred: {mean}");
        // No two slots closer than two radii + the gap.
        for (int a = 0; a < n; a++)
            for (int b = a + 1; b < n; b++)
                Assert.True(Vector2.Distance(off[a], off[b]) >= 2 * 0.6f + Formations.Gap - 1e-3f);
    }

    [Fact]
    public void RowSpacingFollowsEachRowsOwnRadius()
    {
        // 8 small units (rank 0) and 8 big ones (rank 1): the small row is narrower than the big one.
        int n = 16;
        var pos = new Vector2[n];
        var rad = new float[n];
        var rank = new int[n];
        var ids = new List<int>();
        for (int k = 0; k < n; k++)
        {
            pos[k] = new Vector2(0, k);
            rad[k] = k < 8 ? 0.5f : 2f;
            rank[k] = k < 8 ? 0 : 1;
            ids.Add(k);
        }
        var off = Formations.Layout(pos, rad, rank, ids, new Vector2(1, 0));
        // cols = ceil(sqrt(32)) = 6: row 0 = 6 small units, lateral spacing 2 x 0.5 + 1.2 = 2.2.
        var row0 = off.Take(8).Where(o => MathF.Abs(o.X - off[0].X) < 0.01f).Select(o => o.Y).OrderBy(y => y).ToArray();
        Assert.True(row0.Length >= 2);
        Assert.Equal(2.2f, row0[1] - row0[0], 3);
        // Units keep their lateral order in a row (no crossing): ids by y ascending = slots by y ascending.
        var small = Enumerable.Range(0, 6).Select(k => off[k].Y).ToArray();
        Assert.Equal(small.OrderBy(y => y), small);
    }

    [Fact]
    public void BoxMoveFacesTheOrderDirectionOnArrival()
    {
        var sim = PathTestUtil.World(128, (_, _) => 5f);
        var w = sim.World;
        var units = new List<UnitHandle>();
        for (int k = 0; k < 4; k++) units.Add(PathTestUtil.Spawn(sim, "uef_t1_tank", 0, new Vector2(30 + k * 3, 30), heading: 1.5f));
        sim.Step([new IssueOrderCommand(0, units.ToArray(), Order.MoveTo(new Vector2(30, 70)), false)]);
        // Units move along +z, then face the order direction (centroid -> target, about +z).
        Assert.All(units, h => Assert.NotEqual(Vector2.Zero, w.Units.Orders[h.Index].Current.Aux));
        for (int t = 0; t < 600 && units.Any(h => !w.Units.Orders[h.Index].IsEmpty); t++) sim.Step();
        Assert.All(units, h => Assert.True(w.Units.Orders[h.Index].IsEmpty, "a unit never finished its move"));
        var fwd = Vector2.Normalize(new Vector2(30, 70) - new Vector2(34.5f, 30));
        foreach (var h in units)
            Assert.True(MathF.Abs(DMath.AngleDiff(w.Units.Heading[h.Index], DMath.HeadingOf(fwd))) < 0.1f, $"unit {h.Index} faces {w.Units.Heading[h.Index]}");
    }

    /// <summary>(E6 step 5) 16 tanks from a loose block, 110 cells over open ground: the mean distance of the members to
    /// their slots once formed (after 5 s) is at most 1.5 cells, and they arrive within 2 s of each other.</summary>
    [Fact]
    public void ABoxHoldsItsShapeOnOpenGroundAndArrivesTogether()
    {
        var db = TestUtil.Db;
        int tank = db.Factions.RoleBlueprint("uef", FactionRoles.TankT1);
        var sim = Testing.MoveBench.World(db, 3, (_, _) => 10f, 0f, 16);
        var w = sim.World;
        var units = new List<UnitHandle>();
        for (int k = 0; k < 16; k++) units.Add(w.SpawnUnit(tank, 0, new Vector2(60 + (k / 4) * 3f, 122 + (k % 4) * 3f), 0f, complete: true));
        sim.Step();
        sim.Step([new IssueOrderCommand(0, units.ToArray(), Order.MoveTo(new Vector2(170, 128)), false)]);
        double errSum = 0;
        int errN = 0;
        var arrived = new int[units.Count];
        for (int t = 1; t <= 900; t++)
        {
            sim.Step();
            for (int k = 0; k < units.Count; k++)
            {
                int i = units[k].Index;
                if (arrived[k] == 0 && !w.Units.Move[i].HasGoal) arrived[k] = t;
                if (t >= 50 && Systems.MovementSystem.FormationSlot(w, i, out var slot)) { errSum += DMath.Distance(slot, w.Units.Pos[i]); errN++; }
            }
        }
        Assert.True(errN > 16 * 100, $"slot samples {errN}");
        Assert.True(errSum / errN <= 1.5, $"mean slot error {errSum / errN:0.00}");
        Assert.All(arrived, a => Assert.True(a > 0));
        Assert.True(arrived.Max() - arrived.Min() <= 20, $"arrival spread {(arrived.Max() - arrived.Min()) / 10f:0.0} s");
    }

    /// <summary>(E6 step 5) 50 tanks through a 6-cell gap (movebench gap6_50): the formation folds into a column, and
    /// within 10 s of unfolding the mean distance of the members to their slots is at most 1.5 cells again.</summary>
    [Fact]
    public void ABoxFoldsThroughASixCellGapAndReformsWithinTenSeconds()
    {
        var run = Testing.MoveBench.Build(TestUtil.Db, "gap6_50", false);
        var w = run.Sim.World;
        bool folded = false;
        int unfoldTick = -1, reformTick = -1;
        float lastErr = -1;
        for (int t = 1; t <= 900 && reformTick < 0; t++)
        {
            run.Sim.Step();
            var (count, nFolded) = Systems.MovementSystem.FormationStats(w);
            if (nFolded > 0) folded = true;
            if (folded && unfoldTick < 0 && count > 0 && nFolded == 0) unfoldTick = t;
            if (unfoldTick < 0) continue;
            double sum = 0;
            int n = 0;
            foreach (var h in run.Units)
                if (Systems.MovementSystem.FormationSlot(w, h.Index, out var slot)) { sum += DMath.Distance(slot, w.Units.Pos[h.Index]); n++; }
            lastErr = n > 0 ? (float)(sum / n) : -1;
            if (n > 0 && sum / n <= 1.5) reformTick = t;
        }
        Assert.True(folded, "never folded");
        Assert.True(unfoldTick > 0, "never unfolded");
        Assert.True(reformTick > 0 && reformTick - unfoldTick <= 100, $"unfolded at {unfoldTick}, re-formed at {reformTick}, last mean error {lastErr:0.00}");
    }

    /// <summary>(E6, rule 9) A save in the middle of a formation move (folded at the gap, then re-formed) loads into the
    /// same game: the leaders are plain saved fields and the slot arrays are rebuilt by the next step.</summary>
    [Fact]
    public void AFormationSavedMidMoveLoadsIntoTheSameGame()
    {
        foreach (int at in new[] { 40, 120 })
        {
            var run = Testing.MoveBench.Build(TestUtil.Db, "gap6_50", false);
            var sim = run.Sim;
            for (int t = 0; t < at; t++) sim.Step();
            Assert.True(Systems.MovementSystem.FormationStats(sim.World).Count > 0, $"no formation at tick {at}");
            var loaded = Persistence.WorldState.Restore(Persistence.WorldState.Capture(sim), sim.World.Blueprints, sim.World.Terrain, out _);
            for (int t = 0; t < 60; t++) { sim.Step(); loaded.Step(); }
            Assert.Equal(Systems.MovementSystem.FormationStats(sim.World), Systems.MovementSystem.FormationStats(loaded.World));
            Assert.Equal(Persistence.WorldState.FullHash(sim), Persistence.WorldState.FullHash(loaded));
        }
    }
}
