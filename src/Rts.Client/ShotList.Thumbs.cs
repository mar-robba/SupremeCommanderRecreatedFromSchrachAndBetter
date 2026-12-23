using Raylib_cs;

namespace Rts.Client;

/// <summary>
/// (A6) The thumbnail pass of <c>--shotlist --compare [DIR]</c> / <c>--bless [DIR]</c> (raylib CPU image functions
/// only, no window): each view's PNG becomes a quantized RGB thumbnail (ShotList.Compare.cs, pure), is compared with
/// the stored <c>DIR/scene_zoom.png</c> (default <see cref="DefaultThumbDir"/>) and printed as one <c>THUMB</c> line.
/// Compare writes the new thumbnails to <c>OUT/thumbs/</c> and fails on a blank frame, a missing image or a large
/// change; bless overwrites the stored ones (never with a blank or missing view).
/// </summary>
public static partial class ShotList
{
    public const string DefaultThumbDir = "tests/Rts.Client.Tests/Fixtures/shots";

    /// <summary>Any PNG (a full shot or a stored thumbnail) as the quantized RGB8 thumbnail; null = no readable file.</summary>
    public static unsafe byte[]? LoadThumb(string path)
    {
        if (!File.Exists(path)) return null;
        var img = Raylib.LoadImage(path);
        if (img.Width <= 0 || img.Height <= 0 || img.Data == null) { Raylib.UnloadImage(img); return null; }
        Raylib.ImageFormat(ref img, PixelFormat.UncompressedR8G8B8A8);
        var thumb = Quantize(Downscale(new ReadOnlySpan<byte>(img.Data, img.Width * img.Height * 4), img.Width, img.Height));
        Raylib.UnloadImage(img);
        return thumb;
    }

    /// <summary>Writes a <see cref="ThumbW"/> x <see cref="ThumbH"/> RGB8 thumbnail as a PNG (<see cref="EncodePng"/>).</summary>
    public static bool SaveThumb(string path, byte[] rgb)
    {
        try { File.WriteAllBytes(path, EncodePng(rgb, ThumbW, ThumbH)); return true; }
        catch (IOException) { return false; }
    }

    /// <summary>Compares (or blesses) every checked view; prints a <c>THUMB scene zoom verdict</c> line per view.
    /// <paramref name="failed"/> = a check failure (compare) or a blank / missing view that was not blessed (bless).</summary>
    private static Dictionary<(string Scene, string Zoom), ThumbCompare> CompareThumbsOfRun(
        List<ShotScene> scenes, List<ShotResult> results, string thumbDir, string outDir, bool bless, out bool failed)
    {
        var verdicts = new Dictionary<(string, string), ThumbCompare>();
        string newDir = bless ? thumbDir : Path.Combine(outDir, "thumbs");
        Directory.CreateDirectory(newDir);
        failed = false;
        int written = 0;
        foreach (var s in scenes)
            foreach (var v in s.Views)
            {
                if (!ThumbChecked(v.Zoom)) continue;
                int k = results.FindIndex(r => r.Scene == s.Name && r.Zoom == v.Zoom);
                var now = k >= 0 ? LoadThumb(results[k].Path) : null;
                string name = ThumbName(s.Name, v.Zoom);
                var c = CompareThumbs(LoadThumb(Path.Combine(thumbDir, name)), now, v.Loose);
                verdicts[(s.Name, v.Zoom)] = c;
                bool bad = bless ? c.Verdict is ThumbVerdict.Blank or ThumbVerdict.Missing : c.Failed;
                failed |= bad;
                string note = "";
                if (now != null && !(bless && bad))
                {
                    if (SaveThumb(Path.Combine(newDir, name), now)) written++;
                    if (bless) note = "  -> blessed";
                }
                Console.WriteLine($"THUMB {s.Name} {v.Zoom} {c.Describe()}{note}");
            }
        if (!bless && verdicts.Values.All(c => c.Verdict == ThumbVerdict.New)) // a wrong DIR: nothing was compared
        {
            Console.WriteLine($"shotlist compare: no stored thumbnail of these views in {thumbDir}");
            failed = true;
        }
        var stored = Directory.Exists(thumbDir) ? Directory.GetFiles(thumbDir, "*.png") : [];
        long bytes = stored.Sum(f => new FileInfo(f).Length);
        int nBad = verdicts.Values.Count(c => bless ? c.Verdict is ThumbVerdict.Blank or ThumbVerdict.Missing : c.Failed);
        Console.WriteLine($"shotlist {(bless ? "bless" : "compare")}: {verdicts.Count} views, {nBad} failed, {written} thumbnails written to {newDir}; stored {stored.Length} files, {bytes / 1024} KB in {thumbDir}");
        return verdicts;
    }
}
