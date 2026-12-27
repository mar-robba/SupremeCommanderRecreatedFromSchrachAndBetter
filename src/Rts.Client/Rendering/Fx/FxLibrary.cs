using System.Text.Json;
using System.Text.Json.Serialization;
using Rts.Platform.Media;
using Rts.Sim.Data;

namespace Rts.Client.Rendering.Fx;

/// <summary>The effects a weapon uses (indices into <see cref="FxLibrary.Effects"/>, -1 = the game's own recipe) and how much larger than the event they are.</summary>
public readonly record struct FxWeapon(int Muzzle, float MuzzleScale, int Shot, int Impact, float ImpactScale, int Burst, int Beam)
{
    public static readonly FxWeapon None = new(-1, 1, -1, -1, 1, -1, -1);
}

/// <summary>
/// The effects of the owner's laboratory that the game has taken in (<c>data/effects/</c>, brought there by <c>tools/effects/import_fx.py</c>): the sheets,
/// the books of pages as one picture (a book a row of <see cref="PageSide"/> x 8 pages), and <c>bindings.json</c>, written by hand, which says which weapon
/// uses which effect. A broken sheet leaves out that effect, with one warning; what it was bound to keeps the game's own recipe.
/// </summary>
public sealed class FxLibrary
{
    public const int PageSide = 128, PagesAcross = 8, BookSide = PageSide * PagesAcross, MaxBooks = 8;

    public readonly List<FxEffect> Effects = [];
    public readonly List<string> Books = [], Warnings = [];
    /// <summary>The layers of particles of all effects; <see cref="Particle.Lab"/> - 1 is an index here.</summary>
    public readonly List<FxParticles> Layers = [];
    /// <summary>Of each effect: where its layers begin in <see cref="Layers"/>.</summary>
    public readonly List<int> FirstLayer = [];
    private readonly string _root;
    private Bindings _bindings = new();

    private static FxLibrary? _current;
    /// <summary>The library of the running program, read at the first question.</summary>
    public static FxLibrary Current => _current ??= Report(Load(Path.Combine(DataPaths.FindDataRoot(), "effects")));

    // ------------------------------------------------------------------ switch

    /// <summary>Set by the graphics preset (Medium and up); <c>--labfx on|off</c> wins. Only on Vulkan: the books are drawn by its shader alone.</summary>
    public static bool Preset = true;
    public static bool? Cli;
    public static bool On => Gfx.Vulkan && (Cli ?? Preset);
    public static bool PresetOn(int quality, string? postFxSpec = null) => BuildFx.PresetOn(quality, postFxSpec);

    // ------------------------------------------------------------------ reading

    private FxLibrary(string root) => _root = root;

    public static FxLibrary Load(string root)
    {
        var library = new FxLibrary(root);
        string books = Path.Combine(root, "books"), sheets = Path.Combine(root, "sheets");
        if (Directory.Exists(books))
            foreach (string file in Directory.GetFiles(books, "*" + BookExtension).Order(StringComparer.Ordinal))
                library.Try(() => library.Books.Add(library.Books.Count < MaxBooks ? CheckBook(file) : throw new FxFormatException($"{Path.GetFileName(file)}: more than {MaxBooks} books")));
        if (Directory.Exists(sheets))
            foreach (string file in Directory.GetFiles(sheets, "*" + FxSheet.Extension).Order(StringComparer.Ordinal))
                library.Try(() => library.Add(FxSheet.Load(file), Path.GetFileName(file)));
        string bindings = Path.Combine(root, "bindings.json");
        if (File.Exists(bindings)) library.Try(() => library._bindings = library.Checked(ReadBindings(File.ReadAllText(bindings))));
        return library;
    }

    private static FxLibrary Report(FxLibrary library)
    {
        foreach (string w in library.Warnings) Console.WriteLine("effects: WARNING " + w);
        return library;
    }

    private void Try(Action read)
    {
        try { read(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { Warnings.Add(e.Message); }
    }

    private void Add(FxEffect effect, string file)
    {
        if (effect.Name + FxSheet.Extension != file) throw new FxFormatException($"{file}: holds the effect {effect.Name}");
        foreach (FxParticles p in effect.Particles)
            if (p.Book != null && (p.BookRow = Books.IndexOf(p.Book)) < 0) throw new FxFormatException($"{file}: {p.Name}: no book {p.Book}");
        Effects.Add(effect);
        FirstLayer.Add(Layers.Count);
        Layers.AddRange(effect.Particles);
    }

    public int IndexOf(string name) => Effects.FindIndex(e => e.Name == name);

    // ------------------------------------------------------------------ books

    public const string BookExtension = ".libro.txt";

    /// <summary>The card beside a book's picture: the one form there is (8 x 8 pages of 128, the four channels in their order).</summary>
    public static string CheckBook(string card)
    {
        string file = Path.GetFileName(card), name = file[..^BookExtension.Length];
        string[] lines = [.. File.ReadAllLines(card).Where(l => l.Length > 0 && l[0] != '#')];
        string[] expected = [$"libro\t{name}\t1", $"griglia\t{PagesAcross}\t{PagesAcross}\t{PageSide}", "canali\tluce_alta\tcalore\tluce_lati\topacita"];
        if (!lines.SequenceEqual(expected)) throw new FxFormatException($"{file}: not a book of this format");
        return File.Exists(Path.Combine(Path.GetDirectoryName(card)!, name + ".png")) ? name : throw new FxFormatException($"{file}: the picture {name}.png is missing");
    }

    /// <summary>All books one under the other, 1024 wide; null without books. Decoded at each call: only the card keeps it.</summary>
    public Picture? Atlas()
    {
        if (Books.Count == 0) return null;
        var all = new byte[Books.Count * BookSide * BookSide * 4];
        for (int i = 0; i < Books.Count; i++)
        {
            string file = Path.Combine(_root, "books", Books[i] + ".png");
            if (Png.TryLoad(file) is { Width: BookSide, Height: BookSide } page) page.Rgba.CopyTo(all, i * BookSide * BookSide * 4);
            else Console.WriteLine($"effects: WARNING {Books[i]}.png: not a picture of {BookSide} x {BookSide}: its pages stay empty");
        }
        return new Picture(BookSide, Books.Count * BookSide, all);
    }

    // ------------------------------------------------------------------ bindings

    public sealed class WeaponRule
    {
        /// <summary>The rule holds up to this damage a shot; the last rule of a list has none.</summary>
        public float? MaxDamage { get; set; }
        public string? Muzzle { get; set; }
        public float MuzzleScale { get; set; } = 1;
        public string? Shot { get; set; }
        public string? Impact { get; set; }
        public float ImpactScale { get; set; } = 1;
        /// <summary>The weapon's area hits, instead of the list <c>explosions</c>.</summary>
        public string? Burst { get; set; }
        public string? Beam { get; set; }
    }

    public sealed class SizeRule
    {
        public float? MaxSize { get; set; }
        public string? Effect { get; set; }
    }

    public sealed class Bindings
    {
        public int Format { get; set; } = 1;
        /// <summary>By the weapon's <c>ProjectileVisual</c>; the first rule that holds counts.</summary>
        public Dictionary<string, WeaponRule[]> Weapons { get; set; } = [];
        public SizeRule[] Explosions { get; set; } = [];
        public SizeRule[] Deaths { get; set; } = [];
        public SizeRule[] AirDeaths { get; set; } = [];
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static Bindings ReadBindings(string json)
    {
        try { return JsonSerializer.Deserialize<Bindings>(json, Json) ?? throw new FxFormatException("bindings.json: empty"); }
        catch (JsonException e) { throw new FxFormatException("bindings.json: " + e.Message); }
    }

    /// <summary>Refuses a role an effect does not have, limits that do not rise, a list whose last rule has a limit. An effect that is not there (its sheet may be the broken one) only warns.</summary>
    private Bindings Checked(Bindings b)
    {
        if (b.Format != 1) throw new FxFormatException($"bindings.json: format {b.Format}, 1 expected");
        foreach (var (visual, rules) in b.Weapons)
        {
            Rising($"weapons/{visual}", [.. rules.Select(r => r.MaxDamage)]);
            foreach (WeaponRule r in rules)
            {
                Role(r.Muzzle, FxRole.Muzzle, visual); Role(r.Shot, FxRole.Shot, visual); Role(r.Beam, FxRole.Beam, visual);
                Role(r.Impact, null, visual); Role(r.Burst, null, visual);
                if (r.MuzzleScale <= 0 || r.ImpactScale <= 0) throw new FxFormatException($"bindings.json: weapons/{visual}: a scale is not above 0");
            }
        }
        foreach (var (list, rules) in new[] { ("explosions", b.Explosions), ("deaths", b.Deaths), ("airDeaths", b.AirDeaths) })
        {
            Rising(list, [.. rules.Select(r => r.MaxSize)]);
            foreach (SizeRule r in rules) Role(r.Effect, null, list);
        }
        return b;

        void Rising(string where, float?[] limits)
        {
            for (int i = 0; i < limits.Length; i++)
                if (limits[i] == null != (i == limits.Length - 1) || (i > 0 && limits[i] <= limits[i - 1]))
                    throw new FxFormatException($"bindings.json: {where}: the limits rise, and only the last rule has none");
        }

        // null = something that happens at one place: an impact or an explosion
        void Role(string? name, FxRole? role, string where)
        {
            if (name == null) return;
            int i = IndexOf(name);
            if (i < 0) Warnings.Add($"bindings.json: {where}: no effect {name}");
            else if (role is { } wanted ? Effects[i].Role != wanted : Effects[i].Role is not (FxRole.Impact or FxRole.Explosion))
                throw new FxFormatException($"bindings.json: {where}: {name} has the role {Effects[i].Role}");
        }
    }

    public FxWeapon Of(string visual, float damage)
    {
        if (!_bindings.Weapons.TryGetValue(visual, out WeaponRule[]? rules)) return FxWeapon.None;
        foreach (WeaponRule r in rules)
            if (r.MaxDamage == null || damage <= r.MaxDamage)
                return new FxWeapon(Find(r.Muzzle), r.MuzzleScale, Find(r.Shot), Find(r.Impact), r.ImpactScale, Find(r.Burst), Find(r.Beam));
        return FxWeapon.None;
    }

    public int Explosion(float size) => Of(_bindings.Explosions, size);
    public int Death(float size, bool air) => Of(air ? _bindings.AirDeaths : _bindings.Deaths, size);

    private int Of(SizeRule[] rules, float size)
    {
        foreach (SizeRule r in rules) if (r.MaxSize == null || size <= r.MaxSize) return Find(r.Effect);
        return -1;
    }

    private int Find(string? name) => name == null ? -1 : IndexOf(name);
}
