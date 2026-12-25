using System.Globalization;
using System.Numerics;

namespace Rts.Client.Rendering.Fx;

/// <summary>A sheet, a book or the bindings that break their contract. The message reads <c>file: where: what</c>.</summary>
public sealed class FxFormatException(string message) : IOException(message);

/// <summary>
/// Reads a sheet of the effects laboratory (<c>NAME.effetto.txt</c>, docs/architecture/rendering.md "Effects of the laboratory"): tab-separated lines,
/// <c>#</c> = comment. Every key of a layer is there, always: the game has no defaults of its own, so the two sides cannot drift apart. Refused: an
/// unknown, missing or repeated line or key, a number that does not parse or is not finite, a word that is not in the list, a layer the role does not allow.
/// </summary>
public static class FxSheet
{
    public const string Format = "1", Extension = ".effetto.txt";

    private static readonly string[] Roles = ["bocca", "proiettile", "impatto", "esplosione", "raggio"];
    private static readonly (string Word, float Shape)[] Shapes =
    [
        ("bagliore", PShape.Glow), ("fumo", PShape.Smoke), ("anello", PShape.Ring), ("scia", PShape.Streak), ("disco", PShape.Disk),
        ("bruciatura", PShape.Scorch), ("fuoco", PShape.Fire), ("scheggia", PShape.Chunk),
    ];
    private const string BookPrefix = "libro:";

    public static FxEffect Load(string path) => Parse(File.ReadAllText(path), Path.GetFileName(path));

    public static FxEffect Parse(string text, string file)
    {
        string? title = null, name = null;
        FxRole role = default;
        float[]? sizes = null;
        var layers = new List<Layer>();
        int number = 0;
        foreach (string raw in text.Split('\n'))
        {
            number++;
            string line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            if (line[0] == '#') { title ??= line[1..].Trim(); continue; }
            string[] f = line.Split('\t');
            string where = $"{file}: line {number}";
            switch (f[0])
            {
                case "effetto" when f.Length == 4 && name == null:
                    if (f[2] != Format) throw new FxFormatException($"{where}: format {f[2]}, {Format} expected");
                    int r = Array.IndexOf(Roles, f[3]);
                    if (r < 0) throw new FxFormatException($"{where}: unknown role {f[3]}");
                    (name, role) = (f[1], (FxRole)r);
                    break;
                case "taglie" when f.Length == 4 && sizes == null:
                    sizes = [Number(f[1], where), Number(f[2], where), Number(f[3], where)];
                    if (!(sizes[1] > 0 && sizes[1] <= sizes[0] && sizes[0] <= sizes[2])) throw new FxFormatException($"{where}: the sizes are not in order");
                    break;
                case "strato" when f.Length == 3 && layers.All(l => l.Name != f[1]):
                    layers.Add(new Layer(file, f[1], f[2]));
                    break;
                case "voce" when f.Length >= 4 && layers.Find(l => l.Name == f[1]) is { } layer && layer.Values.TryAdd(f[2], f[3..]):
                    break;
                default: throw new FxFormatException($"{where}: not understood: {line.Replace('\t', ' ')}");
            }
        }
        if (name == null || sizes == null) throw new FxFormatException($"{file}: the lines effetto and taglie are missing");
        if (layers.Count == 0) throw new FxFormatException($"{file}: no layer");

        List<FxParticles> particles = [];
        List<FxBody> bodies = [];
        List<FxStrip> strips = [];
        List<FxLight> lights = [];
        bool lasting = role is FxRole.Shot or FxRole.Beam;
        foreach (Layer l in layers)
        {
            switch (l.Kind)
            {
                case "particelle":
                    FxParticles p = Particles(l);
                    if (p.Spacing > 0 != (role == FxRole.Shot)) throw l.Bad("passo", "belongs to the trail of a shot, and every trail has it");
                    if (p.Rate > 0 != (role == FxRole.Beam)) throw l.Bad("ritmo", "belongs to the end of a beam, and every one there has it");
                    particles.Add(p);
                    break;
                case "corpo" when lasting: bodies.Add(Body(l)); break;
                case "fascio" when role == FxRole.Beam: strips.Add(Strip(l)); break;
                case "luce":
                    FxLight light = Light(l);
                    if (light.Life == 0 != lasting) throw l.Bad("durata", "is 0 for shots and beams, and only for them");
                    lights.Add(light);
                    break;
                default: throw new FxFormatException($"{file}: {l.Name}: a layer {l.Kind} is not for the role {Roles[(int)role]}");
            }
            l.AllRead();
        }
        return new FxEffect
        {
            Name = name, Title = title ?? name, Role = role, ShownSize = sizes[0], MinSize = sizes[1], MaxSize = sizes[2],
            Particles = [.. particles], Bodies = [.. bodies], Strips = [.. strips], Lights = [.. lights],
        };
    }

    private static FxParticles Particles(Layer l)
    {
        string shape = l.Word("forma");
        bool book = shape.StartsWith(BookPrefix, StringComparison.Ordinal);
        float[] grow = l.Numbers("esponenti", 4), place = l.Numbers("posto", 3);
        Vector2 stretch = l.Pair("stira", ordered: false), heat = l.Pair("calore", ordered: false);
        var p = new FxParticles
        {
            Name = l.Name,
            Shape = book ? PShape.Book : ShapeOf(l, shape),
            Book = book ? shape[BookPrefix.Length..] : null,
            Mode = l.Word("modo") switch { "cartellone" => PMode.Billboard, "piatto" => PMode.Flat, "allungato" => PMode.Streak, var w => throw l.Bad("modo", w) },
            Blend = l.Word("miscela") switch { "luce" => PBlend.Additive, "copre" => PBlend.Alpha, "suolo" => PBlend.Decal, var w => throw l.Bad("miscela", w) },
            Count = l.Pair("quanti"), Spacing = l.Number("passo"), Rate = l.Number("ritmo"),
            GrowSize = grow[0], GrowSpeed = grow[1], GrowLife = grow[2], GrowCount = grow[3],
            Delay = l.Pair("ritardo"), Life = l.Pair("durata"), Radius = place[0], Lift = place[1], Ahead = place[2],
            Axis = l.Word("asse") switch { "su" => FxAxis.Up, "verso" => FxAxis.Along, "fuori" => FxAxis.Outward, "piano" => FxAxis.Level, var w => throw l.Bad("asse", w) },
            Spread = l.Number("apertura") * Degree, Speed = l.Pair("velocita"), Size = l.Pair("misura"),
            Army = l.Number("esercito"), Tone = l.Pair("tono"), Drag = l.Number("attrito"), Gravity = l.Number("gravita"),
            Turn = l.Pair("giro") * Degree, TurnRate = l.Pair("rotazione") * Degree, Long = stretch.X, Stretch = stretch.Y,
            Collide = l.Flag("urta"), Detail = l.Flag("dettaglio"), Pages = l.Pair("fotogrammi"), Heat = heat.X, HeatOfArmy = l.FlagOf("calore", heat.Y),
        };
        if (p.Count.X < 1 || p.Life.X <= 0 || p.Size.X <= 0 || p.Delay.X < 0 || p.Spacing < 0 || p.Rate < 0) throw l.Bad("quanti, durata, misura, ritardo, passo, ritmo", "too small");
        if (book && (p.Mode == PMode.Flat || p.Blend != PBlend.Alpha)) throw l.Bad("forma", "a book stands upright and covers");
        if (p.HeatOfArmy && !(book && p.Mode == PMode.Billboard)) throw l.Bad("calore", "the army's colour is for a book that faces the camera");
        if (p.Blend == PBlend.Decal && p.Mode != PMode.Flat) throw l.Bad("miscela", "only what is flat lies on the ground");
        if (p.Pages.X < 0 || p.Pages.Y > 1) throw l.Bad("fotogrammi", "outside 0..1");
        var sizes = l.Curve("crescita", 1);
        var colors = l.Curve("colore", 4);
        for (int i = 0; i < FxParticles.Samples; i++)
        {
            float t = i / (float)(FxParticles.Samples - 1);
            p.SizeCurve[i] = Along(sizes, t).X;
            p.ColorCurve[i] = Along(colors, t);
        }
        return p;
    }

    private const float Degree = MathF.PI / 180;

    private static Vector4 Along((float T, Vector4 Value)[] keys, float t)
    {
        for (int i = 1; i < keys.Length; i++)
            if (t < keys[i].T) return Vector4.Lerp(keys[i - 1].Value, keys[i].Value, (t - keys[i - 1].T) / (keys[i].T - keys[i - 1].T));
        return keys[^1].Value;
    }

    private static FxBody Body(Layer l)
    {
        Vector2 size = l.Pair("misura", ordered: false);
        bool streak = l.Word("modo") switch { "allungato" => true, "cartellone" => false, var w => throw l.Bad("modo", w) };
        if (size.X <= 0 || streak != size.Y > 0) throw l.Bad("misura", "a long body has a length, another has none");
        return new FxBody(l.Name, ShapeOf(l, l.Word("forma")), streak, l.Word("dove") switch { "bocca" => true, "punta" => false, var w => throw l.Bad("dove", w) },
            size.X, size.Y, l.Color("colore"), l.Number("esercito"), l.Pair("palpito", ordered: false));
    }

    private static FxStrip Strip(Layer l) =>
        new(l.Name, l.Word("spessore") switch { "alone" => true, "nucleo" => false, var w => throw l.Bad("spessore", w) },
            l.Number("larghezza"), l.Color("colore"), l.Number("esercito"), l.Number("onda"), l.Pair("palpito", ordered: false));

    private static FxLight Light(Layer l)
    {
        Vector2 radius = l.Pair("raggio", ordered: false);
        float[] c = l.Numbers("colore", 3);
        if (radius.X <= 0) throw l.Bad("raggio", "too small");
        return new FxLight(l.Name, radius.X, radius.Y, new Vector3(c[0], c[1], c[2]), l.Number("esercito"), l.Number("durata"), l.Number("alzata"));
    }

    private static float ShapeOf(Layer l, string word)
    {
        foreach (var (w, shape) in Shapes) if (w == word) return shape;
        throw l.Bad("forma", "unknown: " + word);
    }

    private static float Number(string text, string where) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : throw new FxFormatException($"{where}: not a number: {text}");

    /// <summary>The keys of one layer; each is taken once, and none may be left.</summary>
    private sealed class Layer(string file, string name, string kind)
    {
        public readonly string Name = name, Kind = kind;
        public readonly Dictionary<string, string[]> Values = [];

        public FxFormatException Bad(string key, string what) => new($"{file}: {Name}/{key}: {what}");

        private string[] Take(string key, int count)
        {
            if (!Values.Remove(key, out string[]? v)) throw Bad(key, "missing");
            return count == 0 || v.Length == count ? v : throw Bad(key, $"{v.Length} values, {count} expected");
        }

        public string Word(string key) => Take(key, 1)[0];
        public float[] Numbers(string key, int count) => Array.ConvertAll(Take(key, count), t => FxSheet.Number(t, $"{file}: {Name}/{key}"));
        public float Number(string key) => Numbers(key, 1)[0];
        public bool Flag(string key) => FlagOf(key, Number(key));
        public bool FlagOf(string key, float v) => v is 0 or 1 ? v == 1 : throw Bad(key, "a flag is 0 or 1");

        public Vector2 Pair(string key, bool ordered = true)
        {
            float[] v = Numbers(key, 2);
            return !ordered || v[0] <= v[1] ? new Vector2(v[0], v[1]) : throw Bad(key, "the range is turned round");
        }

        public Vector4 Color(string key)
        {
            float[] v = Numbers(key, 4);
            return new Vector4(v[0], v[1], v[2], v[3]);
        }

        /// <summary>Keys "t:v" or "t:r,g,b,a", from t = 0 on, rising.</summary>
        public (float T, Vector4 Value)[] Curve(string key, int channels)
        {
            var keys = new List<(float, Vector4)>();
            float last = -1;
            foreach (string text in Take(key, 0))
            {
                string[] halves = text.Split(':');
                if (halves.Length != 2) throw Bad(key, "not a key of a curve: " + text);
                float t = FxSheet.Number(halves[0], $"{file}: {Name}/{key}");
                float[] v = Array.ConvertAll(halves[1].Split(','), x => FxSheet.Number(x, $"{file}: {Name}/{key}"));
                if (v.Length != channels) throw Bad(key, $"{v.Length} channels, {channels} expected");
                if (t <= last || t > 1 || (keys.Count == 0 && t != 0)) throw Bad(key, "the times start at 0 and rise to 1 at most");
                last = t;
                keys.Add((t, channels == 1 ? new Vector4(v[0]) : new Vector4(v[0], v[1], v[2], v[3])));
            }
            return [.. keys];
        }

        public void AllRead() { if (Values.Count > 0) throw Bad(string.Join(", ", Values.Keys.Order(StringComparer.Ordinal)), "unknown"); }
    }
}
