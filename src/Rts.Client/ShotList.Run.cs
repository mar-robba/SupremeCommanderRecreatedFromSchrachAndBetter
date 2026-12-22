using System.Diagnostics;
using System.Globalization;
using Raylib_cs;

namespace Rts.Client;

/// <summary>
/// (V13) The <c>--shotlist [FILE] [--shot-size WxH] [--out DIR] [--only a,b] [--tile W]</c> driver: runs this same
/// client once per scene of the shot list (a fresh process = exactly the command a human re-runs, no static state
/// carried between scenes) with the scene's arguments plus <c>--screenshot OUT/scene.png --size WxH --nosound
/// --novsync --shot-tick T --shot-views ...</c> (ShotCapture.cs captures each view), reads the <c>SHOT</c> lines, then writes
/// <c>OUT/sheet.png</c> (one row per scene, one column per view, a label with name, zoom and GPU ms under each tile)
/// and <c>OUT/shots.txt</c> (the result and GPU stage lines). Exit 1 = a view gave no image.
/// (A6) <c>--compare [DIR]</c> / <c>--bless [DIR]</c>: the thumbnail check of every view (ShotList.Thumbs.cs) before the
/// sheet; failing tiles get a red frame and their verdict on the sheet; exit 1 = a failed check.
/// </summary>
public static partial class ShotList
{
    private const int ChildTimeoutMs = 240_000;

    public static bool TryRun(string[] args, out int exit)
    {
        exit = 0;
        int at = Array.IndexOf(args, "--shotlist");
        if (at < 0) return false;
        string file = at + 1 < args.Length && !args[at + 1].StartsWith("--") ? args[at + 1] : DefaultFile;
        string outDir = Value(args, "--out") ?? "screenshots/shotlist";
        var (w, h) = ParseSize(Value(args, "--shot-size") ?? "1920x1080");
        int tileW = int.Parse(Value(args, "--tile") ?? "640", CultureInfo.InvariantCulture);
        var only = Value(args, "--only")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool bless = args.Contains("--bless"), compare = bless || args.Contains("--compare");
        string thumbDir = OptionalValue(args, bless ? "--bless" : "--compare") ?? DefaultThumbDir;

        var scenes = Parse(File.ReadAllText(file));
        if (only != null) scenes = scenes.Where(s => only.Contains(s.Name)).ToList();
        Directory.CreateDirectory(outDir);
        var results = new List<ShotResult>();
        var log = new List<string>();
        var clock = Stopwatch.StartNew();
        foreach (var scene in scenes)
        {
            var t0 = clock.Elapsed.TotalSeconds;
            var lines = RunChild(scene, outDir, w, h, out _);
            foreach (var l in lines)
            {
                if (TryParseResult(l, out var r)) { results.Add(r); log.Add(l); }
                else if (l.StartsWith("STAGES ", StringComparison.Ordinal) || l.Contains("scene")) log.Add(l);
            }
            int got = results.Count(r => r.Scene == scene.Name);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"shotlist: {scene.Name}: {got}/{scene.Views.Length} views in {clock.Elapsed.TotalSeconds - t0:F0} s"));
            if (got < scene.Views.Length)
            {
                exit = 1;
                foreach (var l in lines.TakeLast(12)) Console.WriteLine("  | " + l);
            }
        }
        File.WriteAllLines(Path.Combine(outDir, "shots.txt"), log);
        Dictionary<(string Scene, string Zoom), ThumbCompare>? verdicts = null;
        if (compare)
        {
            Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
            verdicts = CompareThumbsOfRun(scenes, results, thumbDir, outDir, bless, out bool thumbsFailed);
            if (thumbsFailed) exit = 1;
        }
        string sheet = Path.Combine(outDir, "sheet.png");
        WriteSheet(sheet, scenes, results, w, h, tileW, verdicts);
        foreach (var r in results) Console.WriteLine(ResultLine(r));
        Console.WriteLine($"shotlist: {results.Count} shots, sheet {sheet}");
        return true;
    }

    private static string? Value(string[] args, string flag)
    {
        int i = Array.IndexOf(args, flag);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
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
        foreach (var a in scene.Args) psi.ArgumentList.Add(a);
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

    /// <summary>Tiles every view's PNG into the sheet with its label (a hidden window gives raylib its default font).</summary>
    private static void WriteSheet(string path, List<ShotScene> scenes, List<ShotResult> results, int shotW, int shotH, int tileW,
        Dictionary<(string Scene, string Zoom), ThumbCompare>? verdicts = null)
    {
        int cols = scenes.Count == 0 ? 1 : scenes.Max(s => s.Views.Length);
        var (sw, sh, tw, th) = SheetSize(scenes.Count, cols, shotW, shotH, tileW);
        Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
        Raylib.SetConfigFlags(ConfigFlags.HiddenWindow);
        Raylib.InitWindow(320, 200, "shotlist");
        var sheet = Raylib.GenImageColor(sw, sh, new Color(24, 26, 30, 255));
        for (int row = 0; row < scenes.Count; row++)
            for (int col = 0; col < scenes[row].Views.Length; col++)
            {
                var (x, y) = TileAt(row, col, tw, th);
                string zoom = scenes[row].Views[col].Zoom;
                int k = results.FindIndex(r => r.Scene == scenes[row].Name && r.Zoom == zoom);
                bool ok = k >= 0 && File.Exists(results[k].Path);
                if (ok)
                {
                    var tile = Raylib.LoadImage(results[k].Path);
                    Raylib.ImageResize(ref tile, tw, th);
                    Raylib.ImageDraw(ref sheet, tile, new Rectangle(0, 0, tw, th), new Rectangle(x, y, tw, th), Color.White);
                    Raylib.UnloadImage(tile);
                }
                string label = Label(scenes[row].Name, zoom, ok ? results[k].GpuMs : null);
                bool failed = false;
                if (verdicts != null && verdicts.TryGetValue((scenes[row].Name, zoom), out var c))
                {
                    label += "  " + ThumbTag(c);
                    failed = c.Failed;
                    if (failed) // the A6 mark: a red frame and the verdict over the tile
                    {
                        var red = new Color(240, 60, 50, 255);
                        Raylib.ImageDrawRectangleLines(ref sheet, new Rectangle(x + 2, y + 2, tw - 4, th - 4), 6, red);
                        Raylib.ImageDrawText(ref sheet, ThumbTag(c), x + 16, y + 14, 40, red);
                    }
                }
                Raylib.ImageDrawText(ref sheet, label, x + 6, y + th + 3, 18, ok && !failed ? new Color(225, 228, 232, 255) : new Color(240, 90, 80, 255));
            }
        Raylib.ExportImage(sheet, path);
        Raylib.UnloadImage(sheet);
        Raylib.CloseWindow();
    }
}
