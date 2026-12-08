using System.Globalization;

namespace Rts.Client;

/// <summary>(V13) One camera of a shot: a zoom name (close / mid / far) and where it looks from. <see cref="HasFocus"/>
/// false = the scene's own camera target (<c>GameConfig.SceneCamera</c> or the start camera) at <see cref="Dist"/>.
/// (A6) <see cref="Loose"/> = a noisy view (fire, smoke, waves): its thumbnail check uses whole-frame numbers only.</summary>
public readonly record struct ShotView(string Zoom, float X, float Z, float Dist, bool HasFocus, bool Loose = false)
{
    /// <summary>"x,z,d" or "d".</summary>
    public string Spec => HasFocus
        ? string.Create(CultureInfo.InvariantCulture, $"{X},{Z},{Dist}")
        : Dist.ToString(CultureInfo.InvariantCulture);
}

/// <summary>(V13) One scene of the shot list: a name, the client arguments that set it up (scene, map, seed, biome),
/// the sim tick it freezes at (-1 = no freeze: the scene holds by itself, e.g. <c>--scenario --at</c>) and its views.</summary>
public sealed record ShotScene(string Name, string[] Args, int Tick, ShotView[] Views);

/// <summary>(V13) The result of one view: its PNG and the mean GPU ms of the frames measured on it.</summary>
public readonly record struct ShotResult(string Scene, string Zoom, double GpuMs, string Path);

/// <summary>
/// (V13) The shot list (pure, no raylib; tested in <c>ShotListTests</c>): the file format of
/// <c>data/visual/shotlist.txt</c>, the hidden child arguments, the result lines a child prints and the contact sheet
/// layout. File: one scene per line, <c>name | client args | tick | view | view | view</c>, a view = <c>zoom=x,z,d</c>
/// or <c>zoom=d</c> (the scene's own camera target), optionally followed by <c>loose</c> (A6: a noisy view for the
/// thumbnail check); '#' starts a comment. The driver is ShotList.Run.cs, the capture
/// in each child ShotCapture.cs.
/// </summary>
public static partial class ShotList
{
    public const string DefaultFile = "data/visual/shotlist.txt";
    /// <summary>Label strip under each tile of the sheet, in pixels.</summary>
    public const int LabelHeight = 22;

    public static List<ShotScene> Parse(string text)
    {
        var list = new List<ShotScene>();
        int lineNo = 0;
        foreach (var raw in text.Split('\n'))
        {
            lineNo++;
            string line = raw.Split('#')[0].Trim();
            if (line.Length == 0) continue;
            var cols = line.Split('|', StringSplitOptions.TrimEntries);
            if (cols.Length < 4) throw new FormatException($"shot list line {lineNo}: needs name | args | tick | view...");
            int tick = cols[2] is "-" or "" ? -1 : int.Parse(cols[2], CultureInfo.InvariantCulture);
            var views = cols.Skip(3).Select(v => ParseView(v, lineNo)).ToArray();
            if (list.Any(s => s.Name == cols[0])) throw new FormatException($"shot list line {lineNo}: duplicate name {cols[0]}");
            list.Add(new ShotScene(cols[0], SplitArgs(cols[1]), tick, views));
        }
        return list;
    }

    public static ShotView ParseView(string spec, int lineNo = 0)
    {
        int eq = spec.IndexOf('=');
        if (eq <= 0) throw new FormatException($"shot list line {lineNo}: view '{spec}' needs zoom=x,z,d or zoom=d");
        string body = spec[(eq + 1)..].Trim();
        bool loose = body.EndsWith(" loose", StringComparison.Ordinal);
        if (loose) body = body[..^6].TrimEnd();
        var p = body.Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        string zoom = spec[..eq].Trim();
        return p.Length switch
        {
            1 => new ShotView(zoom, 0, 0, p[0], false, loose),
            3 => new ShotView(zoom, p[0], p[1], p[2], true, loose),
            _ => throw new FormatException($"shot list line {lineNo}: view '{spec}' needs 1 or 3 numbers"),
        };
    }

    /// <summary>Splits client arguments on spaces; double quotes keep spaces inside one argument.</summary>
    public static string[] SplitArgs(string s)
    {
        var args = new List<string>();
        var cur = new System.Text.StringBuilder();
        bool quoted = false, any = false;
        foreach (char c in s)
        {
            if (c == '"') { quoted = !quoted; any = true; }
            else if (c == ' ' && !quoted) { if (any) args.Add(cur.ToString()); cur.Clear(); any = false; }
            else { cur.Append(c); any = true; }
        }
        if (any) args.Add(cur.ToString());
        return args.ToArray();
    }

    /// <summary>The hidden child argument <c>--shot-views</c>: "zoom=spec;zoom=spec".</summary>
    public static string ViewsArg(ShotView[] views) => string.Join(";", views.Select(v => v.Zoom + "=" + v.Spec));

    public static ShotView[] ParseViewsArg(string s) =>
        s.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(v => ParseView(v)).ToArray();

    /// <summary>The line a child prints per view (the driver reads it from stdout).</summary>
    public static string ResultLine(ShotResult r) =>
        string.Create(CultureInfo.InvariantCulture, $"SHOT {r.Scene} {r.Zoom} {r.GpuMs:F2} {r.Path}");

    public static bool TryParseResult(string line, out ShotResult r)
    {
        r = default;
        if (!line.StartsWith("SHOT ", StringComparison.Ordinal)) return false;
        var p = line.Split(' ', 5);
        if (p.Length < 5 || !double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double ms)) return false;
        r = new ShotResult(p[1], p[2], ms, p[4]);
        return true;
    }

    /// <summary>Sheet layout: one row per scene, one column per view (the most views of any scene); a tile is the shot
    /// scaled to <paramref name="tileW"/> wide, with a label strip under it. Returns the sheet size and the tile size.</summary>
    public static (int W, int H, int TileW, int TileH) SheetSize(int scenes, int cols, int shotW, int shotH, int tileW)
    {
        int tileH = Math.Max(1, (int)Math.Round((double)shotH * tileW / Math.Max(1, shotW)));
        return (Math.Max(1, cols) * tileW, Math.Max(1, scenes) * (tileH + LabelHeight), tileW, tileH);
    }

    /// <summary>Top-left corner of the tile of scene <paramref name="row"/>, view <paramref name="col"/>.</summary>
    public static (int X, int Y) TileAt(int row, int col, int tileW, int tileH) => (col * tileW, row * (tileH + LabelHeight));

    /// <summary>The label of a tile: scene, zoom, GPU ms (or "no image" when the child gave none).</summary>
    public static string Label(string scene, string zoom, double? gpuMs) =>
        gpuMs is double ms ? string.Create(CultureInfo.InvariantCulture, $"{scene}  {zoom}  GPU {ms:F2} ms") : $"{scene}  {zoom}  no image";
}
