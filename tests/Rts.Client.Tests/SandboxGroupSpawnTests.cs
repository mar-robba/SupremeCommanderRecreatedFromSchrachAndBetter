using System.Numerics;
using Rts.Client.Sandbox;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.World;
using Xunit;
using Rts.Sim.Scenario;

namespace Rts.Client.Tests;

/// <summary>12c-1 end to end: every sandbox group, for every faction it is offered for, spawned in a headless sandbox
/// world through the same commands the panel and the console send (<see cref="GroupLayout.Commands"/>): all its units
/// exist a few ticks later. Navy groups are placed on open water.</summary>
public class SandboxGroupSpawnTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir, DataPaths.FactionDir);
    private static readonly SandboxGroupFile Groups = SandboxGroupFile.Parse(File.ReadAllText(SandboxGroupFile.DefaultPath));

    [Fact]
    public void EveryGroupSpawnsAllItsUnitsForEveryOfferedFaction()
    {
        var sim = GameSetup.CreateSkirmish(Db, new SkirmishSettings
        {
            Seed = 7, MapSize = 512, Players = 2, AiPlayers = new bool[2], MapPreset = MapPreset.Archipelago,
        });
        var w = sim.World;
        SandboxSystem.Enable(w);
        sim.Step();
        var land = FindSpot(w, water: false);
        var sea = FindSpot(w, water: true);
        Assert.True(land.HasValue, "no dry spot on the test map");
        Assert.True(sea.HasValue, "no open water on the test map");
        var centre = new Vector2(w.Terrain.Width * 0.5f, w.Terrain.Height * 0.5f);
        var failures = new List<string>();
        int pairs = 0, units = 0;
        foreach (var f in Db.Factions.All)
            foreach (var g in Groups.Groups.Where(g => g.OfferedFor(f.Id)))
            {
                var entries = g.Resolve(Db, f.Id);
                bool naval = entries.Any(e => Db[e.Blueprint].Has(UnitCategory.Naval) && !Db[e.Blueprint].IsStructure);
                var at = naval ? sea!.Value : land!.Value;
                var place = GroupLayout.Place(g, Db, f.Id, at, centre - at);
                Assert.Equal(g.UnitCount(Db, f.Id), place.Count);
                pairs++;
                units += place.Count;
                var expected = entries.GroupBy(e => e.Blueprint).ToDictionary(x => x.Key, x => x.Sum(e => e.Count));
                var before = expected.Keys.ToDictionary(b => b, b => CountOf(w, 0, b));
                sim.Step(GroupLayout.Commands(place, 0, 0));
                for (int t = 0; t < 4; t++) sim.Step();
                foreach (var (b, n) in expected)
                {
                    int got = CountOf(w, 0, b) - before[b];
                    if (got != n) failures.Add($"{g.Id}/{f.Id}: {Db[b].Id} {got} of {n}");
                }
                sim.Step([new SandboxClearAreaCommand(0, at, 90f)]);
                for (int t = 0; t < 30; t++) sim.Step();
            }
        Assert.True(pairs > Groups.Groups.Count && units > 500, $"{pairs} pairs, {units} units");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static int CountOf(SimWorld w, int army, int bp)
    {
        int n = 0;
        for (int i = 0; i < w.Units.Capacity; i++)
            if (w.Units.IsActive(i) && w.Units.Alive[i] && w.Units.Army[i] == army && w.Units.Bp[i] == bp) n++;
        return n;
    }

    /// <summary>A point whose 32-unit disc is all dry land (or all water at least 1.5 deep), far from the starts.</summary>
    private static Vector2? FindSpot(SimWorld w, bool water)
    {
        var tr = w.Terrain;
        var starts = w.Armies.Where(a => a.Commander != Rts.Sim.Core.UnitHandle.None)
            .Select(a => w.Units.Pos[a.Commander.Index]).ToList();
        for (float z = 40; z < tr.Height - 40; z += 8)
            for (float x = 40; x < tr.Width - 40; x += 8)
            {
                var p = new Vector2(x, z);
                if (starts.Any(s => Vector2.Distance(s, p) < 100)) continue;
                bool ok = true;
                for (int i = 0; i < 32 && ok; i++)
                {
                    float a = i * MathF.Tau / 32;
                    for (float d = 0; d <= 32 && ok; d += 8)
                    {
                        var q = p + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d;
                        ok = water ? tr.GetHeight(q.X, q.Y) < tr.WaterLevel - 1.5f : !tr.IsUnderwater(q);
                    }
                }
                if (ok) return p;
            }
        return null;
    }
}
