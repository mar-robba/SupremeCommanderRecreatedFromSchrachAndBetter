using System.Diagnostics;
using System.Globalization;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>
/// (V13) The <c>--shotlist [FILE] [--shot-size WxH] [--out DIR] [--only a,b] [--tile W]</c> driver: runs this same
/// client once per scene of the shot list (a fresh process = exactly the command a human re-runs, no static state
/// carried between scenes) with the scene's arguments plus <c>--screenshot OUT/scene.png --size WxH --nosound
/// --novsync --shot-tick T --shot-views ...</c> (ShotCapture.cs captures each view), reads the <c>SHOT</c> lines, then writes
/// <c>OUT/sheet.png</c> (one row per scene, one column per view, a label with name, zoom and GPU ms under each tile)
/// and <c>OUT/shots.txt</c> (the result and GPU stage lines). Exit 1 = a view gave no image or its client failed (<see cref="Take"/>:
/// its pictures are then neither compared nor blessed), 2 = wrong arguments.
/// (A6) <c>--compare [DIR]</c> / <c>--bless [DIR]</c>: the thumbnail check of every view (ShotList.Thumbs.cs) before the
/// sheet; failing tiles get a red frame and their verdict on the sheet; exit 1 = a failed check.
/// </summary>
public static partial class ShotList
{
    private const int ChildTimeoutMs = 240_000;

    public static bool TryRun(string[] args, out int exit)
    {
        exit = 0;
        if (!args.Contains("--shotlist")) return false;
        exit = OrBadArguments("shotlist", () => RunShotList(args));
        return true;
    }

    private static int RunShotList(string[] args)
    {
        int exit = 0;
        _engine = EngineOf(args);
        string file = OptionalValue(args, "--shotlist") ?? DefaultFile;
        string outDir = Value(args, "--out") ?? "screenshots/shotlist";
        var (w, h) = ParseSize(Value(args, "--shot-size") ?? "1920x1080");
        int tileW = int.Parse(Value(args, "--tile") ?? "640", CultureInfo.InvariantCulture);
        bool bless = args.Contains("--bless"), compare = bless || args.Contains("--compare");
        string thumbDir = OptionalValue(args, bless ? "--bless" : "--compare") ?? DefaultThumbDir;

        var scenes = Pick(Parse(File.ReadAllText(file)), Value(args, "--only"), s => s.Name);
        Directory.CreateDirectory(outDir);
        var results = new List<ShotResult>();
        var log = new List<string>();
        var clock = Stopwatch.StartNew();
        foreach (var scene in scenes)
        {
            bool ok = Take(new RefShot(scene, w, h), outDir, [], clock, out var lines);
            foreach (var l in lines)
            {
                if (TryParseResult(l, out var r)) { if (ok) results.Add(r); log.Add(l); }
                else if (l.StartsWith("STAGES ", StringComparison.Ordinal) || l.Contains("scene")) log.Add(l);
            }
            if (results.Count(r => r.Scene == scene.Name) < scene.Views.Length) exit = 1;
        }
        File.WriteAllLines(Path.Combine(outDir, "shots.txt"), log);
        Dictionary<(string Scene, string Zoom), ThumbCompare>? verdicts = null;
        if (compare)
        {
            GameWindow.WarningsOnly();
            verdicts = CompareThumbsOfRun(scenes, results, thumbDir, outDir, bless, out bool thumbsFailed);
            if (thumbsFailed) exit = 1;
        }
        string sheet = Path.Combine(outDir, "sheet.png");
        WriteSheet(sheet, scenes, results, w, h, tileW, verdicts);
        foreach (var r in results) Console.WriteLine(ResultLine(r));
        Console.WriteLine($"shotlist: {results.Count} shots, sheet {sheet}");
        return exit;
    }

    /// <summary>The drivers' own flags: none of them is ever the value of another one.</summary>
    private static readonly string[] Flags = ["--shotlist", "--reference", "--ab", "--out", "--only", "--line", "--list", "--against", "--a", "--b",
        "--tolerance", "--share", "--shot-size", "--tile", "--compare", "--bless", "--gfx", "--gpu"];

    /// <summary>(VK7) <c>--gfx</c> and <c>--gpu</c> beside a driver's flag are its clients': <c>--shotlist --gfx vk</c> takes the pictures with Vulkan. They come
    /// before a line's own arguments and those of <c>--a</c> / <c>--b</c>, so that these win.</summary>
    public static string[] EngineOf(string[] args) =>
        [.. new[] { "--gfx", "--gpu" }.SelectMany(flag => Value(args, flag) is string v ? new[] { flag, v } : [])];

    private static string[] _engine = [];

    /// <summary>The word after <paramref name="flag"/>; null = the flag is not there. A flag without its value is an error:
    /// <c>--against</c> as the last word would only take pictures, compare nothing and pass. "" is a value.</summary>
    public static string? Value(string[] args, string flag)
    {
        int i = Array.IndexOf(args, flag);
        if (i < 0) return null;
        if (i + 1 >= args.Length || Flags.Contains(args[i + 1])) throw new ArgumentException($"{flag} needs a value");
        return args[i + 1];
    }

    /// <summary>The lines that <c>--only</c> names (a comma list; <c>name*</c> = every name that begins so; null = all). A word
    /// that matches no line is an error, and so is an empty result: neither would show in a run that passes.</summary>
    public static List<T> Pick<T>(List<T> lines, string? only, Func<T, string> name)
    {
        if (only != null)
        {
            var words = only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            bool Fits(string word, T l) => word.EndsWith('*') ? name(l).StartsWith(word[..^1], StringComparison.Ordinal) : name(l) == word;
            var unknown = words.Where(o => !lines.Any(l => Fits(o, l))).ToList();
            if (unknown.Count > 0) throw new ArgumentException($"--only: no line of the list is named {string.Join(", ", unknown)}");
            lines = lines.Where(l => words.Any(o => Fits(o, l))).ToList();
        }
        return lines.Count > 0 ? lines : throw new ArgumentException("no line to take");
    }

    /// <summary>Runs a driver; wrong arguments = their message and exit code 2.</summary>
    private static int OrBadArguments(string tag, Func<int> run)
    {
        try { return run(); }
        catch (Exception e) when (e is FormatException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"{tag}: {e.Message}");
            return 2;
        }
    }

    /// <summary>The value after <paramref name="flag"/> unless it is absent or another flag.</summary>
    private static string? OptionalValue(string[] args, string flag)
    {
        int i = Array.IndexOf(args, flag);
        return i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
    }

    private static (int, int) ParseSize(string s)
    {
        var p = s.Split('x');
        return (int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture));
    }

    /// <summary>Runs one scene in a child client and returns its stdout lines (<paramref name="code"/> = its exit code, -1 =
    /// timeout). A <c>frame=N</c> or <c>studio=N</c> view (reference list) is the client's own screenshot, the others are
    /// ShotCapture's.</summary>
    private static List<string> RunChild(ShotScene scene, string outDir, int w, int h, out int code)
    {
        string exe = Environment.ProcessPath ?? "dotnet";
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            psi.ArgumentList.Add(System.Reflection.Assembly.GetEntryAssembly()!.Location);
        foreach (var a in _engine.Concat(scene.Args)) psi.ArgumentList.Add(a);
        foreach (var a in new[] { "--size", $"{w}x{h}", "--nosound", "--novsync", "--fixed-clock", "--hidden", "--screenshot", Path.Combine(outDir, scene.Name + ".png") })
            psi.ArgumentList.Add(a);
        string[] when = scene.Views[0].Zoom switch
        {
            RefShot.FrameView => ["--frames", scene.Views[0].Dist.ToString(CultureInfo.InvariantCulture)],
            RefShot.StudioView => [],
            _ => ["--shot-tick", scene.Tick.ToString(CultureInfo.InvariantCulture), "--shot-views", ViewsArg(scene.Views)],
        };
        foreach (var a in when) psi.ArgumentList.Add(a);
        var lines = new List<string>();
        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (lines) lines.Add(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (lines) lines.Add("stderr: " + e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        bool ended = p.WaitForExit(ChildTimeoutMs);
        if (!ended) { try { p.Kill(true); } catch (InvalidOperationException) { } lock (lines) lines.Add("timeout"); }
        p.WaitForExit();
        code = ended ? p.ExitCode : -1;
        lock (lines) return lines.ToList();
    }

    /// <summary>Tiles every view's PNG into the sheet with its label; one that cannot be read leaves its place empty.</summary>
    private static void WriteSheet(string path, List<ShotScene> scenes, List<ShotResult> results, int shotW, int shotH, int tileW,
        Dictionary<(string Scene, string Zoom), ThumbCompare>? verdicts = null)
    {
        int cols = scenes.Count == 0 ? 1 : scenes.Max(s => s.Views.Length);
        var (sw, sh, tw, th) = SheetSize(scenes.Count, cols, shotW, shotH, tileW);
        var sheet = new Picture(sw, sh, new Colour(24, 26, 30, 255));
        for (int row = 0; row < scenes.Count; row++)
            for (int col = 0; col < scenes[row].Views.Length; col++)
            {
                var (x, y) = TileAt(row, col, tw, th);
                string zoom = scenes[row].Views[col].Zoom;
                int k = results.FindIndex(r => r.Scene == scenes[row].Name && r.Zoom == zoom);
                bool ok = k >= 0 && File.Exists(results[k].Path);
                if (ok && Png.TryLoad(results[k].Path) is { } shot) sheet.Draw(shot.Resized(tw, th), x, y);
                string label = Label(scenes[row].Name, zoom, ok ? results[k].GpuMs : null);
                bool failed = false;
                if (verdicts != null && verdicts.TryGetValue((scenes[row].Name, zoom), out var c))
                {
                    label += "  " + ThumbTag(c);
                    failed = c.Failed;
                    if (failed) // the A6 mark: a red frame and the verdict over the tile
                    {
                        var red = new Colour(240, 60, 50, 255);
                        sheet.Frame(x + 2, y + 2, tw - 4, th - 4, 6, red);
                        sheet.DrawText(ThumbTag(c), x + 16, y + 14, 40, red);
                    }
                }
                sheet.DrawText(label, x + 6, y + th + 3, 18, ok && !failed ? new Colour(225, 228, 232, 255) : new Colour(240, 90, 80, 255));
            }
        if (!Png.TrySave(sheet, path)) Console.WriteLine($"PICTURE NOT WRITTEN: {path}");
    }
}
