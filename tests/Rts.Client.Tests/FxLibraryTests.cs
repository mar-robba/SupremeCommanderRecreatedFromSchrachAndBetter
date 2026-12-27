using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Fx;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>What the game has taken in from the owner's effects laboratory, and what its reader refuses (rendering.md "Effects of the laboratory").</summary>
public sealed class FxLibraryTests : IDisposable
{
    private static readonly string Shipped = Path.Combine(DataPaths.FindDataRoot(), "effects");
    private readonly string _dir = Directory.CreateTempSubdirectory("rts-fx-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private static string Sheet(string name) => File.ReadAllText(Path.Combine(Shipped, "sheets", name + FxSheet.Extension));

    // ------------------------------------------------------------------ what ships

    [Fact]
    public void WhatShipsIsReadWithoutAWarning()
    {
        FxLibrary library = FxLibrary.Load(Shipped);
        Assert.Empty(library.Warnings);
        Assert.Equal(Directory.GetFiles(Path.Combine(Shipped, "sheets")).Length, library.Effects.Count);
        Assert.Equal(Directory.GetFiles(Path.Combine(Shipped, "books"), "*.png").Length, library.Books.Count);
        Assert.Equal((FxLibrary.BookSide, library.Books.Count * FxLibrary.BookSide), library.Atlas() is { } a ? (a.Width, a.Height) : default);
        for (int e = 0; e < library.Effects.Count; e++)
            for (int l = 0; l < library.Effects[e].Particles.Length; l++)
            {
                FxParticles layer = library.Effects[e].Particles[l];
                Assert.Same(layer, library.Layers[library.FirstLayer[e] + l]);
                if (layer.Book != null) Assert.Equal(layer.Book, library.Books[layer.BookRow]);
            }
    }

    /// <summary>A visual that no weapon has is a slip of the pen, and nothing in a game would show it.</summary>
    [Fact]
    public void TheBindingsSpeakOfWeaponsThereAre()
    {
        BlueprintDb db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        string[] visuals = [.. Enumerable.Range(0, db.Count).SelectMany(i => db[i].Weapons).Select(w => w.ProjectileVisual).Distinct()];
        FxLibrary.Bindings bindings = FxLibrary.ReadBindings(File.ReadAllText(Path.Combine(Shipped, "bindings.json")));
        Assert.NotEmpty(bindings.Weapons);
        Assert.Empty(bindings.Weapons.Keys.Except(visuals));
    }

    /// <summary>The rim of a page is empty: the smaller levels of the atlas mix a page with its neighbours there (EffectsDraw.LoadBooks).</summary>
    [Fact]
    public void ThePagesOfABookDoNotTouch()
    {
        FxLibrary library = FxLibrary.Load(Shipped);
        var atlas = library.Atlas()!;
        int side = FxLibrary.PageSide, worst = 0;
        for (int y = 0; y < atlas.Height; y++)
            for (int x = 0; x < atlas.Width; x++)
                if (x % side is 0 or 127 || y % side is 0 or 127) worst = Math.Max(worst, atlas.Rgba[(y * atlas.Width + x) * 4 + 3]);
        Assert.True(worst <= 8, $"a page covers {worst} of 255 at its rim");
    }

    // ------------------------------------------------------------------ refusals

    [Theory]
    [InlineData("effetto\tlaser_impatto\t1\t", "effetto\tlaser_impatto\t2\t", "format 2")]
    [InlineData("\t1\timpatto", "\t1\tcolpo", "unknown role colpo")]
    [InlineData("taglie\t0.6\t0.3\t3", "taglie\t0.1\t0.3\t3", "sizes are not in order")]
    [InlineData("taglie\t0.6\t0.3\t3\n", "", "effetto and taglie")]
    [InlineData("voce\tfilo\tmodo\tcartellone\n", "", "filo/modo: missing")]
    [InlineData("voce\tfilo\tmodo\tcartellone\n", "voce\tfilo\tmodo\tcartellone\nvoce\tfilo\tmodo\tcartellone\n", "not understood")]
    [InlineData("voce\tfilo\turta\t0", "voce\tfilo\turta\t0\nvoce\tfilo\tnuova\t0", "filo/nuova: unknown")]
    [InlineData("voce\tfilo\turta\t0", "voce\tfilo\turta\t2", "0 or 1")]
    [InlineData("voce\tfilo\tattrito\t0.8", "voce\tfilo\tattrito\t0,8", "not a number")]
    [InlineData("voce\tfilo\tattrito\t0.8", "voce\tfilo\tattrito\tNaN", "not a number")]
    [InlineData("voce\tfilo\tdurata\t0.7\t1", "voce\tfilo\tdurata\t1\t0.7", "turned round")]
    [InlineData("voce\tfilo\tdurata\t0.7\t1", "voce\tfilo\tdurata\t0.7", "1 values, 2 expected")]
    [InlineData("voce\tfilo\tmiscela\tcopre", "voce\tfilo\tmiscela\tluce", "stands upright and covers")]
    [InlineData("voce\tfilo\tpasso\t0", "voce\tfilo\tpasso\t1", "trail of a shot")]
    [InlineData("voce\tfilo\tritmo\t0", "voce\tfilo\tritmo\t1", "end of a beam")]
    [InlineData("voce\tfilo\tcrescita\t0:0.6\t1:1.5", "voce\tfilo\tcrescita\t0.1:0.6\t1:1.5", "times start at 0")]
    [InlineData("voce\tfilo\tcrescita\t0:0.6\t1:1.5", "voce\tfilo\tcrescita\t0:0.6\t0:1.5", "times start at 0")]
    [InlineData("voce\tlampo\tforma\tbagliore", "voce\tlampo\tforma\tstella", "unknown: stella")]
    [InlineData("voce\tlampo\tcalore\t1\t0", "voce\tlampo\tcalore\t1\t1", "faces the camera")]
    [InlineData("voce\tluce\tdurata\t0.18", "voce\tluce\tdurata\t0", "only for them")]
    [InlineData("strato\tluce\tluce", "strato\tluce\tfascio", "not for the role")]
    [InlineData("strato\tlampo\t", "strato\tfilo\t", "not understood")]
    public void ASheetThatBreaksTheContractIsRefused(string right, string wrong, string why)
    {
        string text = Sheet("laser_impatto");
        Assert.Contains(right, text);
        int at = text.IndexOf(right, StringComparison.Ordinal);
        var refused = Assert.Throws<FxFormatException>(() => FxSheet.Parse(text[..at] + wrong + text[(at + right.Length)..], "x"));
        Assert.Contains(why, refused.Message);
        Assert.StartsWith("x: ", refused.Message);
        Assert.Equal("laser_impatto", FxSheet.Parse(text.Replace("\n", "\r\n"), "x").Name);
    }

    /// <summary>A library of two sound effects, and the files of the test.</summary>
    private FxLibrary With(string? bindings, params (string File, string Text)[] files)
    {
        foreach (string d in new[] { "sheets", "books" }) Directory.CreateDirectory(Path.Combine(_dir, d));
        foreach (string s in new[] { "laser_impatto", "laser_bocca" }) File.Copy(Path.Combine(Shipped, "sheets", s + FxSheet.Extension), Path.Combine(_dir, "sheets", s + FxSheet.Extension));
        foreach (string b in Directory.GetFiles(Path.Combine(Shipped, "books"), "*")) File.Copy(b, Path.Combine(_dir, "books", Path.GetFileName(b)));
        if (bindings != null) File.WriteAllText(Path.Combine(_dir, "bindings.json"), bindings);
        foreach (var (file, text) in files) File.WriteAllText(Path.Combine(_dir, file), text);
        return FxLibrary.Load(_dir);
    }

    [Fact]
    public void ABrokenSheetIsLeftOutAndTheOthersStay()
    {
        FxLibrary library = With("""{ "weapons": { "laser": [ { "muzzle": "laser_bocca", "impact": "rotto" } ] } }""",
            ("sheets/rotto.effetto.txt", "effetto\trotto\t1\timpatto\n"), ("sheets/altro.effetto.txt", Sheet("laser_impatto")));
        Assert.Equal(["laser_bocca", "laser_impatto"], library.Effects.Select(e => e.Name));
        Assert.Equal(3, library.Warnings.Count); // the sheet, the sheet with another's name, the binding
        FxWeapon laser = library.Of("laser", 10);
        Assert.Equal((library.IndexOf("laser_bocca"), -1), (laser.Muzzle, laser.Impact)); // the hit keeps the game's own recipe
    }

    [Fact]
    public void ASheetWithoutItsBookIsLeftOut()
    {
        FxLibrary library = With(null, ("books/fumo.libro.txt", "libro\tfumo\t1\ngriglia\t4\t4\t256\ncanali\tluce_alta\tcalore\tluce_lati\topacita\n"));
        Assert.DoesNotContain("fumo", library.Books);
        Assert.Equal(-1, library.IndexOf("laser_impatto"));
        Assert.Contains(library.Warnings, w => w.Contains("no book fumo"));
    }

    [Fact]
    public void WithoutTheFolderNothingIsBound()
    {
        FxLibrary library = FxLibrary.Load(Path.Combine(_dir, "none"));
        Assert.True(library.Effects.Count == 0 && library.Warnings.Count == 0 && library.Atlas() == null);
        Assert.Equal(FxWeapon.None, library.Of("laser", 10));
        Assert.Equal((-1, -1), (library.Explosion(1), library.Death(1, air: true)));
    }

    [Theory]
    [InlineData("""{ "format": 2 }""", "format 2")]
    [InlineData("""{ "wepons": {} }""", "wepons")]
    [InlineData("""{ "weapons": { "laser": [ { "muzzle": "laser_impatto" } ] } }""", "has the role Impact")]
    [InlineData("""{ "weapons": { "laser": [ { "impact": "laser_bocca" } ] } }""", "has the role Muzzle")]
    [InlineData("""{ "weapons": { "laser": [ { "maxDamage": 5 } ] } }""", "only the last rule")]
    [InlineData("""{ "weapons": { "laser": [ {}, {} ] } }""", "only the last rule")]
    [InlineData("""{ "weapons": { "laser": [ { "maxDamage": 5 }, { "maxDamage": 5 }, {} ] } }""", "the limits rise")]
    [InlineData("""{ "weapons": { "laser": [ { "impactScale": 0 } ] } }""", "a scale is not above 0")]
    [InlineData("""{ "deaths": [ { "maxSize": 2, "effect": "laser_impatto" } ] }""", "only the last rule")]
    public void BindingsThatBreakTheContractBindNothing(string json, string why)
    {
        FxLibrary library = With(json);
        Assert.Contains(why, Assert.Single(library.Warnings));
        Assert.Equal(FxWeapon.None, library.Of("laser", 10));
        Assert.Equal(-1, library.Death(1, air: false));
    }

    [Fact]
    public void TheFirstRuleThatHoldsCounts()
    {
        FxLibrary library = With("""
            { "weapons": { "laser": [ { "maxDamage": 100, "impact": "laser_impatto", "impactScale": 2 }, { "muzzle": "laser_bocca" } ] },
              "explosions": [ { "maxSize": 2.5, "effect": "laser_impatto" }, {} ], "airDeaths": [ { "effect": "laser_impatto" } ] }
            """);
        Assert.Empty(library.Warnings);
        int hit = library.IndexOf("laser_impatto");
        Assert.Equal(new FxWeapon(-1, 1, -1, hit, 2, -1, -1), library.Of("laser", 100));
        Assert.Equal(new FxWeapon(library.IndexOf("laser_bocca"), 1, -1, -1, 1, -1, -1), library.Of("laser", 100.5f));
        Assert.Equal(FxWeapon.None, library.Of("torpedo", 1));
        Assert.Equal((hit, -1, hit, -1), (library.Explosion(2.5f), library.Explosion(2.6f), library.Death(9, air: true), library.Death(9, air: false)));
    }

    // ------------------------------------------------------------------ trails, the test scene

    /// <summary>A trail is as dense at 20 frames a second as at 200: the same marks, each once.</summary>
    [Theory]
    [InlineData(0.05f)]
    [InlineData(0.31f)]
    [InlineData(1.7f)]
    [InlineData(4f)]
    public void ATrailIsAsDenseAtAnyFrameRate(float step)
    {
        const float Spacing = 0.4f, Whole = 40;
        var marks = new List<float>();
        float flown = 0;
        while (flown < Whole)
        {
            var (first, count) = EffectsRenderer.AlongTheWay(flown, step, Spacing);
            for (int k = 0; k < count; k++)
            {
                Assert.InRange(first + k * Spacing, -1e-3f, step + 1e-3f);
                marks.Add(flown + first + k * Spacing);
            }
            flown += step;
        }
        Assert.InRange(marks.Count, (int)(flown / Spacing + 0.01f) - 1, (int)(flown / Spacing + 0.01f));
        for (int i = 1; i < marks.Count; i++) Assert.InRange(marks[i] - marks[i - 1], Spacing - 0.01f, Spacing + 0.01f);
    }

    [Fact]
    public void AJumpOfAShotDoesNotFloodThePool() => Assert.Equal(24, EffectsRenderer.AlongTheWay(0, 1000, 0.1f).Count);

    [Fact]
    public void TheSceneShowsEveryEffectOnceOrOneInItsSizes()
    {
        FxLibrary library = FxLibrary.Load(Shipped);
        var middle = new Vector2(100, 120);
        FxScene.Stand[] all = FxScene.StandsOf(library, "", middle);
        Assert.Equal(Enumerable.Range(0, library.Effects.Count), all.Select(s => s.Effect).Order());
        foreach (FxScene.Stand s in all)
        {
            Assert.Equal(library.Effects[s.Effect].ShownSize, s.Size);
            Assert.True(Vector2.Distance(s.At, middle) < 60);
            Assert.All(all, o => Assert.True(o == s || Vector2.Distance(o.At, s.At) > 13.9f));
        }
        int one = library.IndexOf("scoppio");
        FxEffect e = library.Effects[one];
        Assert.Equal([e.MinSize, e.ShownSize, e.MaxSize], FxScene.StandsOf(library, "scoppio", middle).Select(s => s.Size));
        Assert.All(FxScene.StandsOf(library, "scoppio", middle), s => Assert.Equal(one, s.Effect));
    }
}
