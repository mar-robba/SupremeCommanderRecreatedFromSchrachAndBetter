using Rts.Platform;
using Rts.Client.Input;
using Rts.Client.Menus;

namespace Rts.Client.Tests;

/// <summary>(10b-1) Rebinding: ids, the override layer, clash refuse / swap, reset, the settings string, a fake keyboard.</summary>
[Collection("HotkeyTable")]
public class KeyBindingTests
{
    private sealed class FakeKeys : IKeyState
    {
        public readonly HashSet<Key> Held = [], Hit = [];
        public bool Down(Key k) => Held.Contains(k) || Hit.Contains(k);
        public bool Pressed(Key k) => Hit.Contains(k);
    }

    /// <summary>Runs <paramref name="body"/> and always restores the defaults and raylib input.</summary>
    private static void Clean(Action body)
    {
        try { body(); }
        finally
        {
            Hotkeys.ResetAll();
            Hotkeys.Input = RaylibKeyState.Instance;
        }
    }

    [Fact]
    public void EveryEntryHasAUniqueIdFoundById()
    {
        var ids = Hotkeys.All.Select(h => h.Id).ToList();
        Assert.DoesNotContain("", ids);
        Assert.Equal(ids.Count, ids.Distinct().Count());
        foreach (var h in Hotkeys.All) Assert.Same(h, Hotkeys.ById(h.Id));
        Assert.Equal("Stop", Hotkeys.Stop.Id);
        Assert.Null(Hotkeys.ById("NoSuchKey"));
        Assert.All(Hotkeys.All, h => Assert.True(h.IsDefault));
    }

    [Fact]
    public void ReboundKeyFiresAndTheOldKeyNoLonger() => Clean(() =>
    {
        var keys = new FakeKeys();
        Hotkeys.Input = keys;
        keys.Hit.Add(Key.S);
        Assert.True(Hotkeys.Stop.Pressed());
        Assert.Equal(BindResult.Ok, Hotkeys.TryBind(Hotkeys.Stop, [Key.F11], KeyMods.Shift, out _));
        Assert.False(Hotkeys.Stop.Pressed());
        Assert.Equal("Shift+F11", Hotkeys.Stop.Label);
        keys.Hit.Clear();
        keys.Hit.Add(Key.F11);
        Assert.False(Hotkeys.Stop.Pressed()); // Shift not held
        keys.Held.Add(Key.LeftShift);
        Assert.True(Hotkeys.Stop.Pressed());
        // A row rebinds as a whole: slot index follows the new keys.
        Assert.Equal(BindResult.Ok, Hotkeys.TryBind(Hotkeys.BuildSlots, [Key.Q, Key.W, Key.E, Key.R, Key.T, Key.Y], KeyMods.Alt, out _));
        keys.Held.Clear();
        keys.Hit.Clear();
        keys.Held.Add(Key.LeftAlt);
        keys.Hit.Add(Key.E);
        Assert.Equal(2, Hotkeys.BuildSlots.PressedIndex());
        Assert.Equal("Alt+Q W E R T Y", Hotkeys.BuildSlots.Label);
        Assert.False(Hotkeys.ValidBinding(Hotkeys.BuildSlots, [Key.Q])); // a row needs every slot
        Assert.False(Hotkeys.ValidBinding(Hotkeys.Stop, [Key.LeftShift]));
    });

    [Fact]
    public void ClashIsRefusedAndSwapExchangesTheKeys() => Clean(() =>
    {
        // A = attack-move (Units scope): binding Stop to A clashes.
        Assert.Equal(BindResult.Clash, Hotkeys.TryBind(Hotkeys.Stop, [Key.A], KeyMods.None, out var clashes));
        Assert.Contains(Hotkeys.AttackMove, clashes);
        Assert.True(Hotkeys.Stop.IsDefault);
        Assert.True(Hotkeys.TrySwap(Hotkeys.Stop, [Key.A], KeyMods.None, out _));
        Assert.Equal("A", Hotkeys.Stop.Label);
        Assert.Equal("S", Hotkeys.AttackMove.Label);
        Assert.Empty(Hotkeys.Clashes(Hotkeys.All));
        // Reset one refuses while the other entry holds its default; reset all always works.
        Assert.Equal(BindResult.Clash, Hotkeys.Reset(Hotkeys.Stop, out _));
        Assert.True(Hotkeys.TrySwap(Hotkeys.Stop, Hotkeys.Stop.DefaultKeys, Hotkeys.Stop.DefaultMods, out _));
        Assert.True(Hotkeys.Stop.IsDefault && Hotkeys.AttackMove.IsDefault);
        // A row cannot swap with a single key; fixed entries never rebind.
        Assert.False(Hotkeys.TrySwap(Hotkeys.Ferry, [Key.Z], KeyMods.None, out var why));
        Assert.NotNull(why);
        Assert.True(Hotkeys.Ferry.IsDefault && Hotkeys.BuildSlots.IsDefault);
        Assert.Equal(BindResult.Fixed, Hotkeys.TryBind(Hotkeys.Menu, [Key.F12], KeyMods.None, out _));
        // Shared keys: D stays shared by dive and dock (no clash) while both are on it.
        Assert.True(Hotkeys.SameBinding(Hotkeys.Dive, Hotkeys.Dock));
        Assert.Equal(BindResult.Ok, Hotkeys.TryBind(Hotkeys.Dive, [Key.F11], KeyMods.Alt, out _));
        Assert.False(Hotkeys.SameBinding(Hotkeys.Dive, Hotkeys.Dock));
        Assert.Equal(BindResult.Ok, Hotkeys.TryBind(Hotkeys.Dock, [Key.F11], KeyMods.Alt, out _));
    });

    [Fact]
    public void BindingsRoundTripThroughTheSettingsFile() => Clean(() =>
    {
        Assert.Equal("", Hotkeys.ExportBindings());
        Hotkeys.TryBind(Hotkeys.Stop, [Key.F11], KeyMods.Ctrl, out _);
        Hotkeys.TrySwap(Hotkeys.Patrol, [Key.G], KeyMods.None, out _); // Patrol <-> Guard
        Hotkeys.TryBind(Hotkeys.FactorySlots, [Key.Q, Key.W, Key.E, Key.R, Key.T, Key.Y], KeyMods.Alt, out _);
        string saved = Hotkeys.ExportBindings();
        Assert.StartsWith("v2;", saved);
        string path = Path.Combine(Path.GetTempPath(), $"rts_keys_{Guid.NewGuid():N}.json");
        try
        {
            new AppSettings { KeyBindings = saved }.SaveTo(path);
            Hotkeys.ResetAll();
            Assert.Equal(4, Hotkeys.LoadBindings(AppSettings.LoadFrom(path).KeyBindings));
        }
        finally { File.Delete(path); }
        Assert.Equal("Ctrl+F11", Hotkeys.Stop.Label);
        Assert.Equal("G", Hotkeys.Patrol.Label);
        Assert.Equal("P", Hotkeys.Guard.Label); // swapped pair loads although each alone would clash
        Assert.Equal("Alt+Q W E R T Y", Hotkeys.FactorySlots.Label);
        Assert.Equal(saved, Hotkeys.ExportBindings());
    });

    [Fact]
    public void CorruptOrUnknownEntriesAreIgnored() => Clean(() =>
    {
        int n = Hotkeys.ApplyBindings("v9; NoSuchId=F11; Stop=NotAKey; Ferry=Ctrl+; Menu=F12; BuildSlots=Q; garbage; Pause=Hyper+X;"
            + " Fog=Alt+F11; Perf=Alt+F11; Guard=Ctrl+F12; Launch=65", out var skipped);
        Assert.Equal(2, n); // Fog=Alt+F11 and Guard=Ctrl+F12 (F11 is the A8 AI overlay, F12 the I4 unit database); Perf=Alt+F11 clashes with Fog and goes back to its default
        Assert.Equal("Alt+F11", Hotkeys.Fog.Label);
        Assert.Equal("Ctrl+F12", Hotkeys.Guard.Label);
        Assert.True(Hotkeys.Perf.IsDefault && Hotkeys.Stop.IsDefault && Hotkeys.Menu.IsDefault && Hotkeys.BuildSlots.IsDefault && Hotkeys.Launch.IsDefault);
        Assert.Contains("NoSuchId=F11", skipped);
        Assert.Empty(Hotkeys.Clashes(Hotkeys.All));
        Hotkeys.LoadBindings("not a binding string at all ;;; = = =");
        Assert.All(Hotkeys.All, h => Assert.True(h.IsDefault));
        Assert.Equal(0, Hotkeys.LoadBindings(null));
    });

    [Fact]
    public void SpecParsesNamesDigitsAndModifiers()
    {
        Assert.True(Hotkeys.TryParseSpec("ctrl+shift+z", out var k, out var m));
        Assert.Equal([Key.Z], k);
        Assert.Equal(KeyMods.Ctrl | KeyMods.Shift, m);
        Assert.True(Hotkeys.TryParseSpec("Alt+1 Two F3", out k, out m));
        Assert.Equal([Key.One, Key.Two, Key.F3], k);
        Assert.Equal(KeyMods.Alt, m);
        Assert.False(Hotkeys.TryParseSpec("Escape", out _, out _));
        Assert.False(Hotkeys.TryParseSpec("", out _, out _));
        Assert.Equal("Ctrl+Shift+Z", Hotkeys.Spec([Key.Z], KeyMods.Ctrl | KeyMods.Shift));
    }

    [Fact]
    public void AnOlderBindingOnAKeyTakenByANewerEntryWins()
    {
        try
        {
            // K was free before v2 added BuildGap on it: the player's binding stays, the new entry has no key.
            Hotkeys.LoadBindings("v1;Stop=K");
            Assert.Equal([Key.K], Hotkeys.Stop.Keys);
            Assert.Empty(Hotkeys.BuildGap.Keys);
            Assert.Equal(Key.Null, Hotkeys.BuildGap.Key);
            Assert.Empty(Hotkeys.Clashes(Hotkeys.All));

            var saved = Hotkeys.ExportBindings();
            Assert.Contains("BuildGap=None", saved);
            Assert.Equal(2, Hotkeys.LoadBindings(saved));
            Assert.Equal([Key.K], Hotkeys.Stop.Keys);
            Assert.Empty(Hotkeys.BuildGap.Keys);

            // An entry without a key has nothing to hand over in a swap; it takes a free key, or its default once free.
            Assert.False(Hotkeys.TrySwap(Hotkeys.BuildGap, [Key.K], Hotkeys.Stop.Mods, out _));
            Assert.Equal([Key.K], Hotkeys.Stop.Keys);
            Hotkeys.ResetAll();
            Assert.Equal([Key.K], Hotkeys.BuildGap.Keys);

            // A string of the current version knows the entry: the usual rule, the binding that clashes is dropped.
            Hotkeys.LoadBindings("v2;Stop=K");
            Assert.Equal([Key.K], Hotkeys.BuildGap.Keys);
            Assert.True(Hotkeys.Stop.IsDefault);
        }
        finally { Hotkeys.ResetAll(); }
    }
}
