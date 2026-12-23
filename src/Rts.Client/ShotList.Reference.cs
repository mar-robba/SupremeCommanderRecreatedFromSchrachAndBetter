using System.Globalization;
using Raylib_cs;
using Rts.Client.Rendering;

namespace Rts.Client;

/// <summary>One line of the reference list for one window size and interface scale. <see cref="Files"/> = the pictures it
/// must give, in the output folder.</summary>
public sealed record RefShot(ShotScene Scene, int Width, int Height)
{
    public const string FrameView = "frame", StudioView = "studio";
    public bool ByFrames => Scene.Views[0].Zoom is FrameView or StudioView;
    public IEnumerable<string> Files => Scene.Views[0].Zoom switch
    {
        FrameView => [Scene.Name + ".png"],
        StudioView => Enumerable.Range(1, (int)Scene.Views[0].Dist).Select(i => $"{Scene.Name}_{i}.png"),
        _ => Scene.Views.Select(v => $"{Scene.Name}_{v.Zoom}.png"),
    };
}

/// <summary>
/// (R1) The drivers round <see cref="AbCompare"/>, with the shot list's child clients (<c>RunChild</c>: fixed clock, no
/// vsync, no sound). Flags and examples: docs/COMMANDS.md.
/// <list type="bullet">
/// <item><c>--ab A B</c>: two PNGs, or every PNG of two folders.</item>
/// <item><c>--reference [FILE]</c>: takes the pictures of the list into <c>--out</c>; <c>--against DIR</c> compares them
/// with the ones of an earlier run.</item>
/// <item><c>--reference ... --a "ARGS" --b "ARGS"</c>: takes each picture twice, with either set of extra arguments (""
/// = none: a run against itself), and compares the two.</item>
/// </list>
/// Exit 0 = all pictures there and inside the tolerance, 1 = one is not (or there was nothing to compare), 2 = wrong
/// arguments. A picture is deleted before its client starts: one left by an earlier run never stands in for a client
/// that crashed.
/// </summary>
public static partial class ShotList
{
    public const string ReferenceFile = "data/visual/reference.txt";

    public static bool TryRunReference(string[] args, out int exit)
    {
        exit = 0;
        bool ab = args.Contains("--ab"), reference = args.Contains("--reference");
        if (!ab && !reference) return false;
        Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
        exit = OrBadArguments("ab", () =>
        {
            var tol = new AbTolerance(int.Parse(Value(args, "--tolerance") ?? "0", CultureInfo.InvariantCulture),
                double.Parse(Value(args, "--share") ?? "0", CultureInfo.InvariantCulture));
            return (ab ? ComparePaths(args, tol) : RunReference(args, tol)) ? 0 : 1;
        });
        return true;
    }

    private static bool ComparePaths(string[] args, AbTolerance tol)
    {
        int at = Array.IndexOf(args, "--ab");
        if (at + 2 >= args.Length || args[at + 1].StartsWith("--") || args[at + 2].StartsWith("--"))
            throw new ArgumentException("--ab needs two pictures or two folders");
        string a = args[at + 1], b = args[at + 2], outDir = Value(args, "--out") ?? "screenshots/ab";
        var tally = new Tally(outDir, tol);
        if (Directory.Exists(a) && Directory.Exists(b))
            foreach (var name in AbCompare.Union(Pngs(a), Pngs(b))) tally.Add(name, Path.Combine(a, name), Path.Combine(b, name));
        else if (Directory.Exists(a) || Directory.Exists(b))
            throw new ArgumentException($"--ab: one of the two is not a folder ({a}, {b})");
        else tally.Add(Path.GetFileName(b), a, b);
        return tally.Finish();
    }

    private static IEnumerable<string> Pngs(string dir) => Directory.EnumerateFiles(dir, "*.png").Select(f => Path.GetFileName(f));

    private static bool RunReference(string[] args, AbTolerance tol)
    {
        string file = OptionalValue(args, "--reference") ?? ReferenceFile, outDir = Value(args, "--out") ?? "screenshots/reference";
        string? a = Value(args, "--a"), b = Value(args, "--b"), against = Value(args, "--against"), line = Value(args, "--line");
        bool two = a != null || b != null;
        if (two && against != null) throw new ArgumentException("--against compares with an earlier run, --a / --b two new ones: not both");
        if (against != null && !Directory.Exists(against)) throw new ArgumentException($"--against: no folder {against}");
        if (against != null && Path.GetFullPath(against) == Path.GetFullPath(outDir)) throw new ArgumentException("--against and --out are the same folder");
        string text = line == null ? File.ReadAllText(file) : $"[{Value(args, "--shot-size") ?? "1280x720"}]\n{line}";
        var shots = Pick(ParseReference(text, name => File.ReadAllText(Path.Combine(Path.GetDirectoryName(file) ?? "", name))), Value(args, "--only"), s => s.Scene.Name);
        if (args.Contains("--list"))
        {
            foreach (var s in shots) Console.WriteLine($"{s.Width}x{s.Height} {string.Join(' ', s.Files)}  {string.Join(' ', s.Scene.Args)}");
            Console.WriteLine($"reference: {shots.Count} runs, {shots.Sum(s => s.Files.Count())} pictures");
            return true;
        }
        var tally = new Tally(outDir, tol);
        bool ok = true;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var s in shots)
        {
            if (two)
            {
                string da = Path.Combine(outDir, "a"), db = Path.Combine(outDir, "b");
                ok &= Take(s, da, SplitArgs(a ?? ""), clock, out _);
                ok &= Take(s, db, SplitArgs(b ?? ""), clock, out _);
                foreach (var f in s.Files) tally.Add(f, Path.Combine(da, f), Path.Combine(db, f));
            }
            else
            {
                ok &= Take(s, outDir, [], clock, out _);
                if (against != null) foreach (var f in s.Files) tally.Add(f, Path.Combine(against, f), Path.Combine(outDir, f));
            }
        }
        string first = two ? Path.Combine(outDir, "a") : outDir;
        foreach (var same in SamePictures(shots.SelectMany(s => s.Files).Where(f => File.Exists(Path.Combine(first, f))).Select(f => (f, File.ReadAllBytes(Path.Combine(first, f))))))
            Console.WriteLine($"same picture: {same} (a line of the list whose hook does nothing?)");
        if (two || against != null) return tally.Finish() && ok;
        Console.WriteLine($"reference: {shots.Sum(s => s.Files.Count())} pictures{(ok ? "" : ", SOME MISSING")} in {outDir}, {clock.Elapsed.TotalSeconds:F0} s");
        return ok;
    }

    /// <summary>Lines that draw one and the same picture, "a = b = c": two hooks that do nothing give the plain screen twice, and
    /// every comparison of them passes. A warning, not a failure: two switches may be equal on purpose.</summary>
    public static List<string> SamePictures(IEnumerable<(string Name, byte[] File)> pictures) =>
        [.. pictures.GroupBy(p => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(p.File)), p => p.Name)
            .Where(g => g.Count() > 1).Select(g => string.Join(" = ", g))];

    /// <summary>What is wrong with a client that has ended; null = nothing. All its pictures there is not enough: one that crashed
    /// after its last picture, or whose sim thread stopped, drew something else than it was asked for.</summary>
    public static string? ClientFault(int got, int want, int code, IEnumerable<string> lines) =>
        code != 0 ? $"exit {code}" : lines.Any(l => l.Contains("SIM FAULT")) ? "SIM FAULT" : got < want ? "SOME MISSING" : null;

    /// <summary>Runs one line's client, of either list; its own old pictures go first. False (and its last lines printed) = <see cref="ClientFault"/>.</summary>
    private static bool Take(RefShot s, string dir, string[] extra, System.Diagnostics.Stopwatch clock, out List<string> lines)
    {
        Directory.CreateDirectory(dir);
        foreach (var f in s.Files.Append(s.Scene.Name + ".png")) File.Delete(Path.Combine(dir, f));
        double t0 = clock.Elapsed.TotalSeconds;
        lines = RunChild(s.Scene with { Args = [.. s.Scene.Args, .. extra] }, dir, s.Width, s.Height, out int code);
        int got = s.Files.Count(f => File.Exists(Path.Combine(dir, f)));
        string? fault = ClientFault(got, s.Files.Count(), code, lines);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"take {s.Scene.Name}: {got}/{s.Files.Count()} pictures in {clock.Elapsed.TotalSeconds - t0:F0} s{(fault == null ? "" : ", " + fault)}"));
        if (fault != null) foreach (var l in lines.TakeLast(12)) Console.WriteLine("  | " + l);
        return fault == null;
    }

    /// <summary>The reference list: the shot list's lines plus three things. <c>[1280x720 1920x1080@1.5]</c> = the lines
    /// below are taken once per size (@ interface scale, default 1), which is added to their name; <c>+FILE</c> = the
    /// lines of another list, here (without the size in the name when there is one size only); a view <c>frame=N</c> = one
    /// picture of the whole window after N frames (menus, panels), <c>studio=N</c> = the N pictures of a <c>--scene
    /// studio:ID</c> run.</summary>
    public static List<RefShot> ParseReference(string text, Func<string, string> include)
    {
        var list = new List<RefShot>();
        var sizes = new List<(string Tag, int W, int H, string? Scale)> { ("", 1920, 1080, null) };
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.Split('#')[0].Trim();
            if (line.Length == 0) continue;
            if (line[0] == '[')
            {
                sizes.Clear();
                var tags = line.Trim('[', ']').Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (tags.Length == 0) throw new FormatException("reference list: [] names no size");
                foreach (var tag in tags)
                {
                    var p = tag.Split('@');
                    var (w, h) = ParseSize(p[0]);
                    sizes.Add((tags.Length == 1 ? "" : "_" + tag, w, h, p.Length > 1 ? p[1] : null));
                }
                continue;
            }
            foreach (var scene in Parse(line[0] == '+' ? include(line[1..].Trim()) : line))
            {
                if (scene.Views.Length > 1 && scene.Views.Any(v => v.Zoom is RefShot.FrameView or RefShot.StudioView))
                    throw new FormatException($"reference list: {scene.Name}: a frame= or studio= view stands alone");
                foreach (var (tag, w, h, scale) in sizes)
                {
                    string name = scene.Name + tag;
                    if (list.Any(s => s.Scene.Name == name)) throw new FormatException($"reference list: duplicate name {name}");
                    list.Add(new RefShot(scene with { Name = name, Args = WithScale(scene.Args, scale) }, w, h));
                }
            }
        }
        return list;
    }

    /// <summary>The interface scale goes through <c>--hud</c>, which counts once: a line's own HUD items are kept.</summary>
    private static string[] WithScale(string[] args, string? scale)
    {
        if (scale == null) return args;
        int at = Array.IndexOf(args, "--hud");
        if (at < 0) return [.. args, "--hud", "scale=" + scale];
        var copy = (string[])args.Clone();
        copy[at + 1] += ",scale=" + scale;
        return copy;
    }

    /// <summary>Any PNG as RGBA; null = missing or unreadable.</summary>
    private static unsafe AbImage? LoadAb(string path)
    {
        if (!File.Exists(path)) return null;
        var img = Raylib.LoadImage(path);
        if (img.Width <= 0 || img.Height <= 0 || img.Data == null) { Raylib.UnloadImage(img); return null; }
        Raylib.ImageFormat(ref img, PixelFormat.UncompressedR8G8B8A8);
        var res = new AbImage(img.Width, img.Height, new ReadOnlySpan<byte>(img.Data, img.Width * img.Height * 4).ToArray());
        Raylib.UnloadImage(img);
        return res;
    }

    /// <summary>The comparisons of one run: a line each, a picture of the differences in <c>OUT/diff</c>, the count.</summary>
    private sealed class Tally(string outDir, AbTolerance tol)
    {
        private int _count, _failed;

        public void Add(string name, string pathA, string pathB)
        {
            var a = LoadAb(pathA);
            var b = LoadAb(pathB);
            var r = AbCompare.Compare(a, b, tol);
            _count++;
            if (r.Failed) _failed++;
            string diff = Path.Combine(outDir, "diff", name), note = "";
            if (File.Exists(diff)) File.Delete(diff); // one of an earlier run
            if (r.Different > 0 && AbCompare.DiffImage(a, b, tol) is { } rgb)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(diff)!);
                File.WriteAllBytes(diff, EncodePng(rgb, a!.Width, a.Height));
                note = "  -> " + diff;
            }
            Console.WriteLine($"AB {name}: {r.Describe()}{note}");
        }

        public bool Finish()
        {
            Console.WriteLine($"ab: {_count} pictures compared, {_failed} failed (tolerance {tol.PerChannel}, share {tol.Share.ToString(CultureInfo.InvariantCulture)})");
            return _count > 0 && _failed == 0;
        }
    }
}
