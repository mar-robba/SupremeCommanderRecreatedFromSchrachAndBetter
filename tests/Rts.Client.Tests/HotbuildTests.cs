using System.Numerics;
using Rts.Client.Input;
using Rts.Client.UI;
using Rts.Platform;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>(I6a) The Hotbuild scheme (families, cycling, scheme and the player's bindings) and the orders of a drag.</summary>
[Collection("HotkeyTable")]
public class HotbuildTests
{
    private static BlueprintDb Db => PoseTableTests.Db;

    private sealed class Keys : IKeyState
    {
        public readonly HashSet<Key> Held = [], Hit = [];
        public bool Down(Key k) => Held.Contains(k) || Hit.Contains(k);
        public bool Pressed(Key k) => Hit.Contains(k);
    }

    private static void Clean(Action body)
    {
        try { body(); }
        finally
        {
            Hotkeys.LoadBindings(null);
            Hotkeys.Input = RaylibKeyState.Instance;
        }
    }

    /// <summary>Everything an engineer or commander of the faction places.</summary>
    private static List<UnitBlueprint> Placeable(string faction)
    {
        var set = new SortedSet<int>();
        for (int i = 0; i < Db.Count; i++)
        {
            var bp = Db[i];
            if (bp.Faction == faction && bp.IsMobile && !bp.Has(UnitCategory.Factory))
                foreach (int b in bp.BuildIndices) set.Add(b);
        }
        return set.Select(i => Db[i]).ToList();
    }

    [Fact]
    public void EveryStructureOfBothFactionsHasAFamily()
    {
        var factions = Enumerable.Range(0, Db.Count).Select(i => Db[i].Faction).Where(f => f.Length > 0).Distinct().ToList();
        Assert.True(factions.Count >= 2);
        foreach (var f in factions)
        {
            var list = Placeable(f);
            Assert.NotEmpty(list);
            var none = list.Where(b => Hotbuild.FamilyOf(b) == null).Select(b => b.Id).ToList();
            Assert.True(none.Count == 0, f + " without a family: " + string.Join(", ", none));
        }
    }

    [Theory]
    [InlineData("uef_t1_mass_extractor", BuildFamily.Extractor)]
    [InlineData("uef_t1_power_generator", BuildFamily.Power)]
    [InlineData("uef_t1_land_factory", BuildFamily.Factory)]
    [InlineData("uef_t1_point_defense", BuildFamily.Turret)]
    public void FamiliesComeOutAsExpected(string id, BuildFamily family) =>
        Assert.Equal(family, Hotbuild.FamilyOf(Db[Index(id)]));

    private static int Index(string id)
    {
        for (int i = 0; i < Db.Count; i++) if (Db[i].Id == id) return i;
        throw new InvalidOperationException("no blueprint " + id);
    }

    [Fact]
    public void AKeyCyclesHighestTierFirstWithExperimentalsLast()
    {
        var all = Enumerable.Range(0, Db.Count).ToList();
        foreach (var family in Enum.GetValues<BuildFamily>())
        {
            var cycle = Hotbuild.Cycle(all, Db, family);
            var tiers = cycle.Select(b => Db[b].Tech >= 4 ? 0 : Db[b].Tech).ToList();
            Assert.Equal(tiers.OrderByDescending(t => t), tiers);
            Assert.All(cycle, b => Assert.Equal(family, Hotbuild.FamilyOf(Db[b])));
        }
        Assert.Equal(-1, Hotbuild.Next([], -1));
        Assert.Equal(7, Hotbuild.Next([7, 3, 5], -1));
        Assert.Equal(3, Hotbuild.Next([7, 3, 5], 7));
        Assert.Equal(7, Hotbuild.Next([7, 3, 5], 5));
        Assert.Equal(7, Hotbuild.Next([7, 3, 5], 99)); // placing something of another family
    }

    [Theory]
    [InlineData(KeyScheme.SupCom)]
    [InlineData(KeyScheme.Hotbuild)]
    public void NoClashAndEveryEntryHasAKeyInEitherScheme(KeyScheme scheme) => Clean(() =>
    {
        Hotkeys.SetScheme(scheme);
        var clashes = Hotkeys.Clashes(Hotkeys.All);
        Assert.True(clashes.Count == 0, string.Join("; ", clashes.Select(c => $"{c.Key}: {c.A.Id} / {c.B.Id}")));
        Assert.All(Hotkeys.All, h => Assert.NotEmpty(h.Keys));
        Assert.All(Hotkeys.All, h => Assert.True(h.IsDefault));
        Assert.All(Hotbuild.Keys, h => Assert.Equal(scheme == KeyScheme.Hotbuild, h.Active));
    });

    [Fact]
    public void SupComKeysAreAsBefore() => Clean(() =>
    {
        Assert.Equal(KeyScheme.SupCom, Hotkeys.Scheme);
        Assert.All(Hotkeys.All, h => Assert.True(h.Keys.SequenceEqual(h.DefaultKeys) && h.Mods == h.DefaultMods));
        Assert.Equal("", Hotkeys.ExportBindings());
    });

    [Fact]
    public void TheSchemeAndTheOwnBindingsSurviveSaveLoadAndSwitch() => Clean(() =>
    {
        // B is free for Guard in SupCom; in Hotbuild it is the storage family's key: the player's binding wins.
        Assert.Equal(BindResult.Clash, Hotkeys.TryBind(Hotkeys.Guard, [Key.B], KeyMods.None, out _)); // BuildSlots has B
        Assert.Equal(BindResult.Ok, Hotkeys.TryBind(Hotkeys.Guard, [Key.Insert], KeyMods.None, out _));
        Hotkeys.SetScheme(KeyScheme.Hotbuild);
        Assert.Equal([Key.Insert], Hotkeys.Guard.Keys);
        Assert.Equal(BindResult.Ok, Hotkeys.TryBind(Hotkeys.Stop, [Key.F11], KeyMods.Ctrl, out _));
        Assert.Equal(BindResult.Ok, Hotkeys.TryBind(Hotkeys.HotStorage, [Key.F9], KeyMods.Shift, out _));

        string saved = Hotkeys.ExportBindings();
        Assert.StartsWith("v3;scheme=Hotbuild;", saved);
        Hotkeys.LoadBindings(null);
        Assert.Equal(KeyScheme.SupCom, Hotkeys.Scheme);
        Assert.Equal(3, Hotkeys.LoadBindings(saved));
        Assert.Equal(KeyScheme.Hotbuild, Hotkeys.Scheme);
        Assert.Equal([Key.Insert], Hotkeys.Guard.Keys);
        Assert.Equal([Key.F9], Hotkeys.HotStorage.Keys);
        Assert.Equal(saved, Hotkeys.ExportBindings());

        Hotkeys.SetScheme(KeyScheme.SupCom);
        Assert.Equal("Ctrl+F11", Hotkeys.Stop.Label);
        Assert.Equal([Key.Insert], Hotkeys.Guard.Keys);
        Assert.Empty(Hotkeys.Clashes(Hotkeys.All));
        // Back in SupCom the string keeps the family binding for the next switch.
        Hotkeys.LoadBindings(Hotkeys.ExportBindings());
        Hotkeys.SetScheme(KeyScheme.Hotbuild);
        Assert.Equal([Key.F9], Hotkeys.HotStorage.Keys);
    });

    [Fact]
    public void AnOwnBindingOnAKeyTheOtherSchemeGivesAwayWins() => Clean(() =>
    {
        Assert.Equal(BindResult.Ok, Hotkeys.TryBind(Hotkeys.Guard, [Key.F], KeyMods.Alt, out _)); // free in SupCom
        Hotkeys.SetScheme(KeyScheme.Hotbuild); // Ferry moves to Alt+F
        Assert.Equal("Alt+F", Hotkeys.Guard.Label);
        Assert.Empty(Hotkeys.Ferry.Keys);
        var saved = Hotkeys.ExportBindings();
        Hotkeys.LoadBindings(saved);
        Assert.Equal("Alt+F", Hotkeys.Guard.Label);
        Assert.Empty(Hotkeys.Ferry.Keys);
        Hotkeys.SetScheme(KeyScheme.SupCom);
        Assert.Equal("F", Hotkeys.Ferry.Label);
        Assert.Equal("Alt+F", Hotkeys.Guard.Label);
    });

    [Fact]
    public void AnOwnBindingEqualToTheOtherSchemesBaseSurvivesALoad() => Clean(() =>
    {
        Assert.Equal(BindResult.Ok, Hotkeys.TryBind(Hotkeys.Patrol, [Key.P], KeyMods.Alt, out _));
        Key[] row = [.. Hotkeys.BuildSlots.DefaultKeys];
        Assert.Equal(BindResult.Ok, Hotkeys.TryBind(Hotkeys.BuildSlots, row, KeyMods.Alt, out _));
        Hotkeys.SetScheme(KeyScheme.Hotbuild);
        Hotkeys.LoadBindings(Hotkeys.ExportBindings());
        Hotkeys.SetScheme(KeyScheme.SupCom);
        Assert.Equal("Alt+P", Hotkeys.Patrol.Label);
        Assert.Equal("Alt+Z", Hotkeys.BuildSlots.SlotLabel(0));
    });

    [Fact]
    public void ABindFlagSwitchesTheScheme() => Clean(() =>
    {
        Hotkeys.ApplyBindings("scheme=Hotbuild", out var skipped);
        Assert.Empty(skipped);
        Assert.Equal(KeyScheme.Hotbuild, Hotkeys.Scheme);
        Hotkeys.ApplyBindings("scheme=Nothing", out skipped);
        Assert.Single(skipped);
        Assert.Equal(KeyScheme.Hotbuild, Hotkeys.Scheme);
    });

    [Fact]
    public void AltLetterIsTheMovedOrderNotTheFamily() => Clean(() =>
    {
        var keys = new Keys();
        Hotkeys.Input = keys;
        Hotkeys.SetScheme(KeyScheme.Hotbuild);
        keys.Hit.Add(Key.P);
        Assert.True(Hotkeys.HotPower.Pressed());
        Assert.False(Hotkeys.Patrol.Pressed());
        keys.Held.Add(Key.LeftAlt);
        Assert.False(Hotkeys.HotPower.Pressed());
        Assert.True(Hotkeys.Patrol.Pressed());
        Hotkeys.SetScheme(KeyScheme.SupCom);
        keys.Held.Clear();
        Assert.True(Hotkeys.Patrol.Pressed());
        Assert.False(Hotkeys.HotPower.Pressed());
    });

    [Fact]
    public void BadgesFollowTheBinding() => Clean(() =>
    {
        Assert.Equal("Z", Hotkeys.BuildSlots.SlotLabel(0));
        Assert.Equal("N", Hotkeys.FactorySlots.SlotLabel(5));
        Assert.Null(Hotkeys.BuildSlots.SlotLabel(6));
        Hotkeys.TryBind(Hotkeys.FactorySlots, [Key.Q, Key.W, Key.E, Key.R, Key.T, Key.Y], KeyMods.Alt, out _);
        Assert.Equal("Alt+Q", Hotkeys.FactorySlots.SlotLabel(0));
        Hotkeys.SetScheme(KeyScheme.Hotbuild);
        Assert.Equal("Alt+Z", Hotkeys.BuildSlots.SlotLabel(0));
    });

    [Fact]
    public void HelpListsTheFamilyKeysOnlyInHotbuild() => Clean(() =>
    {
        int Count() => HelpOverlay.Content(false, false).SelectMany(g => g.Lines).Count(l => l.Action.StartsWith("Hotbuild:", StringComparison.Ordinal));
        Assert.Equal(0, Count());
        Hotkeys.SetScheme(KeyScheme.Hotbuild);
        Assert.Equal(Hotbuild.Keys.Length, Count());
    });

    [Fact]
    public void ALineDragAppendsForEveryBuilderWithRoom()
    {
        var copies = new List<Vector2> { new(0, 0), new(1, 0), new(2, 0) };
        var res = BuildPlacement.LineOrders(DragShape.Line, false, [new(0, 0), new(9, 0)], copies, [5, 5]);
        Assert.Equal([0, 1, 2], res.Select(o => o.Copy));
        Assert.All(res, o => Assert.True(o.Queue));
        Assert.All(res, o => Assert.Equal([0, 1], o.Builders));
        res = BuildPlacement.LineOrders(DragShape.Line, false, [new(0, 0), new(9, 0)], copies, [0, 5]);
        Assert.All(res, o => Assert.Equal([1], o.Builders));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARectangleSplitsAndReplacesTheQueueOnceWithoutShift(bool shift)
    {
        var copies = new List<Vector2> { new(0, 0), new(1, 0), new(10, 0), new(11, 0) };
        var res = BuildPlacement.LineOrders(DragShape.Rectangle, shift, [new(0, 0), new(12, 0)], copies, [5, 5]);
        Assert.Equal([0, 1, 2, 3], res.Select(o => o.Copy).Order());
        for (int e = 0; e < 2; e++)
        {
            var mine = res.Where(o => o.Builders.Contains(e)).ToList();
            Assert.Equal(2, mine.Count);
            Assert.Equal(shift, mine[0].Queue);
            Assert.True(mine[1].Queue);
        }
    }
}
