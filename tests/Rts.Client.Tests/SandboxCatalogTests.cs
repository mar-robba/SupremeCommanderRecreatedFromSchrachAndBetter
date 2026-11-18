using System.Numerics;
using Rts.Client.Sandbox;
using Rts.Sim.Data;
using Xunit;
using Rts.Sim.Scenario;

namespace Rts.Client.Tests;

/// <summary>12c-1: the sandbox catalog (Units tab), the groups file and the group layout (all pure).</summary>
public class SandboxCatalogTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir, DataPaths.FactionDir);
    private static readonly SandboxCatalog Catalog = new(Db);
    private static readonly SandboxGroupFile Groups = SandboxGroupFile.Parse(File.ReadAllText(SandboxGroupFile.DefaultPath));

    [Fact]
    public void EveryNonVariantBlueprintIsInExactlyOneKind()
    {
        var expected = Db.All.Where(b => !b.IsVariant).Select(b => b.Id).OrderBy(s => s, StringComparer.Ordinal).ToList();
        Assert.Equal(expected, Catalog.All.Select(b => b.Id).OrderBy(s => s, StringComparer.Ordinal).ToList());
        int total = SandboxCatalog.Kinds.Sum(k => Catalog.Query(null, k, 0, null).Count);
        Assert.Equal(expected.Count, total);
        foreach (var k in SandboxCatalog.Kinds) Assert.NotEmpty(Catalog.Query(null, k, 0, null));
    }

    [Fact]
    public void KindsComeFromTheData()
    {
        Assert.Equal(CatalogKind.Land, SandboxCatalog.KindOf(Db["uef_t1_tank"]));
        Assert.Equal(CatalogKind.Commanders, SandboxCatalog.KindOf(Db["uef_commander"]));
        Assert.Equal(CatalogKind.Commanders, SandboxCatalog.KindOf(Db[Db.Factions.RoleBlueprint("cybran", FactionRoles.EngineerT2)]));
        Assert.Equal(CatalogKind.Experimental, SandboxCatalog.KindOf(Db[Db.Factions.RoleBlueprint("uef", FactionRoles.ExpLand)]));
        Assert.Equal(CatalogKind.Economy, SandboxCatalog.KindOf(Db[Db.Factions.RoleBlueprint("uef", FactionRoles.PgenT2)]));
        Assert.Equal(CatalogKind.Factories, SandboxCatalog.KindOf(Db[Db.Factions.RoleBlueprint("uef", FactionRoles.AirFactoryT1)]));
        Assert.Equal(CatalogKind.Strategic, SandboxCatalog.KindOf(Db[Db.Factions.RoleBlueprint("uef", FactionRoles.NukeSilo)]));
        Assert.Equal(CatalogKind.Defense, SandboxCatalog.KindOf(Db[Db.Factions.RoleBlueprint("uef", FactionRoles.PdT1)]));
        Assert.Equal(CatalogKind.Air, SandboxCatalog.KindOf(Db[Db.Factions.RoleBlueprint("cybran", FactionRoles.GunshipT2)]));
        Assert.Equal(CatalogKind.Naval, SandboxCatalog.KindOf(Db[Db.Factions.RoleBlueprint("cybran", FactionRoles.DestroyerT2)]));
    }

    [Fact]
    public void FiltersCombine()
    {
        var uefLandT2 = Catalog.Query("uef", CatalogKind.Land, 2, null);
        Assert.NotEmpty(uefLandT2);
        Assert.All(uefLandT2, b => Assert.True(b.Faction == "uef" && SandboxCatalog.TierOf(b) == 2 && SandboxCatalog.KindOf(b) == CatalogKind.Land));
        Assert.Contains(Catalog.Query(null, null, 0, "uef_t1_tank"), b => b.Id == "uef_t1_tank");
        var tank = Db["uef_t1_tank"];
        Assert.Contains(Catalog.Query("uef", null, 1, tank.Name.ToUpperInvariant()), b => b.Id == tank.Id);
        Assert.Empty(Catalog.Query("cybran", null, 0, "uef_t1_tank"));
        Assert.All(Catalog.Query(null, null, 4, null), b => Assert.Equal(4, SandboxCatalog.TierOf(b)));
        Assert.Contains(Catalog.Query(null, null, 0, "t1 tank"), b => b.Id == "uef_t1_tank"); // every word must match
    }

    [Fact]
    public void GroupsFileIsValid()
    {
        Assert.True(Groups.Groups.Count >= 20);
        Assert.Equal(Groups.Groups.Count, Groups.Groups.Select(g => g.Id.ToLowerInvariant()).Distinct().Count());
        var factions = Db.Factions.All.Select(f => f.Id).ToList();
        foreach (var g in Groups.Groups)
        {
            Assert.False(string.IsNullOrWhiteSpace(g.Name), g.Id);
            Assert.False(string.IsNullOrWhiteSpace(g.Section), g.Id);
            foreach (var e in g.Entries)
            {
                Assert.True((e.Role != null) != (e.Unit != null), $"{g.Id}: an entry needs Role or Unit");
                if (e.Role != null) Assert.Contains(e.Role, FactionRoles.All);
                if (e.Unit != null) Assert.True(Db.IndexOf(e.Unit) >= 0, $"{g.Id}: unknown unit {e.Unit}");
                Assert.True(e.Count > 0, g.Id);
            }
            foreach (var f in factions.Where(g.OfferedFor))
                Assert.True(g.UnitCount(Db, f) > 0, $"{g.Id} gives no unit for {f}");
        }
        foreach (var id in new[] { "t2_army", "exp_assault_army", "eco_t1", "eco_t2", "eco_t3", "target_tanks" })
            Assert.NotNull(Groups.Find(id));
    }

    [Fact]
    public void LayoutIsDeterministicWithRowsInOrder()
    {
        var g = Groups.Find("t2_army")!;
        var facing = Vector2.Normalize(new Vector2(1, 2));
        var a = GroupLayout.Place(g, Db, "uef", new Vector2(100, 120), facing);
        var b = GroupLayout.Place(g, Db, "uef", new Vector2(100, 120), facing);
        Assert.Equal(a, b);
        Assert.Equal(g.UnitCount(Db, "uef"), a.Count);
        // Row 0 (front) is ahead of row 2 along the facing.
        int tank = Db.Factions.RoleBlueprint("uef", FactionRoles.HeavyTankT2), mml = Db.Factions.RoleBlueprint("uef", FactionRoles.MmlT2);
        float front = a.Where(p => p.Blueprint == tank).Min(p => Vector2.Dot(p.Pos, facing));
        float back = a.Where(p => p.Blueprint == mml).Max(p => Vector2.Dot(p.Pos, facing));
        Assert.True(front > back, $"front {front} back {back}");
        // No two mobile units on the same spot.
        for (int i = 0; i < a.Count; i++)
            for (int j = i + 1; j < a.Count; j++)
                Assert.True(Vector2.Distance(a[i].Pos, a[j].Pos) > 1f);
    }

    [Theory]
    [InlineData("uef")]
    [InlineData("cybran")]
    public void StructuresNeverOverlap(string faction)
    {
        foreach (var g in Groups.Groups.Where(g => g.OfferedFor(faction)))
        {
            var placed = GroupLayout.Place(g, Db, faction, new Vector2(128.3f, 140.7f), new Vector2(-0.3f, 1f));
            var rects = placed.Where(p => Db[p.Blueprint].IsStructure).Select(p =>
            {
                var bp = Db[p.Blueprint];
                return (x0: p.Pos.X - bp.FootprintX * 0.5f, z0: p.Pos.Y - bp.FootprintZ * 0.5f, x1: p.Pos.X + bp.FootprintX * 0.5f, z1: p.Pos.Y + bp.FootprintZ * 0.5f);
            }).ToList();
            foreach (var r in rects)
            {
                Assert.Equal(MathF.Round(r.x0), r.x0, 3); // on whole cells
                Assert.Equal(MathF.Round(r.z0), r.z0, 3);
            }
            for (int i = 0; i < rects.Count; i++)
                for (int j = i + 1; j < rects.Count; j++)
                {
                    var (p, q) = (rects[i], rects[j]);
                    bool overlap = p.x0 < q.x1 - 0.01f && q.x0 < p.x1 - 0.01f && p.z0 < q.z1 - 0.01f && q.z0 < p.z1 - 0.01f;
                    Assert.False(overlap, $"{g.Id}/{faction}: structures {i} and {j} overlap");
                }
        }
    }

    [Fact]
    public void PackedEconomyBlockTouches()
    {
        var placed = GroupLayout.Place(Groups.Find("eco_t1")!, Db, "uef", new Vector2(100, 100), new Vector2(0, 1));
        int pgen = Db.Factions.RoleBlueprint("uef", FactionRoles.PgenT1);
        var p = placed.Where(x => x.Blueprint == pgen).Select(x => x.Pos).ToList();
        Assert.Equal(6, p.Count);
        // Neighbours in the line are exactly one footprint apart (no lane): adjacency applies.
        var xs = p.Select(v => v.X).OrderBy(v => v).ToList();
        Assert.Equal(Db[pgen].FootprintX, xs[1] - xs[0], 3);
    }
}
