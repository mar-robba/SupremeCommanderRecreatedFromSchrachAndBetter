using Rts.Sim.Data;
using Rts.Sim.Testing;

/// <summary>
/// (A6) The golden replay corpus in the bench (docs/architecture/tools.md "Replay corpus"; tools/test/rebless.py runs it):
///   <c>corpus check [NAME,NAME|all] [--dir D]</c>: re-simulates each entry with this build and compares its facts;
///   one row per entry (moved, game seconds, KB, re-sim ms) and, for a moved one, the moved systems and named facts.
///   Exit 1 = an entry moved or needs a rebless.
///   <c>corpus record [NAME,NAME|all] [--dir D]</c>: the same report, then records every named entry again from its
///   scenario and rewrites its log and facts (a file is written only when its bytes change). Exit 0 unless a
///   recording failed.
/// </summary>
public static class ReplayCorpusBench
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || (args[0] != "check" && args[0] != "record"))
        {
            Console.WriteLine("usage: corpus check|record [NAME,NAME|all] [--dir D]");
            return 2;
        }
        bool record = args[0] == "record";
        int di = Array.IndexOf(args, "--dir");
        string dir = di >= 0 && di + 1 < args.Length ? Path.GetFullPath(args[di + 1]) : ReplayCorpus.DefaultDir;
        var rest = new List<string>();
        for (int i = 1; i < args.Length; i++)
            if (args[i] == "--dir") i++; else rest.Add(args[i]);
        var list = ReplayCorpus.ReadList(dir);
        if (rest.Count > 0 && rest[0] != "all")
        {
            var names = rest[0].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var unknown = names.Where(n => list.All(e => e.Name != n)).ToList();
            if (unknown.Count > 0) { Console.WriteLine($"not in {ReplayCorpus.ListFile}: {string.Join(", ", unknown)}"); return 2; }
            list = list.Where(e => names.Contains(e.Name)).ToList();
        }
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        Console.WriteLine($"replay corpus {dir}: {list.Count} entries, {(record ? "record" : "check")}");
        Console.WriteLine($"{"ENTRY",-24} {"GROUP",-18} {"MOVED",-8} {"GAME s",6} {"KB",6} {"RESIM ms",8}");
        int moved = 0, failed = 0;
        var details = new List<string>();
        foreach (var e in list)
        {
            var v = ReplayCorpus.Check(e, dir, db);
            string logPath = Path.Combine(dir, e.Name + ReplayCorpus.LogExt);
            string state = v.Error != null ? "REBLESS" : v.Moved ? "yes" : "no";
            if (v.Moved) { moved++; details.Add(v.Report()); }
            if (record)
            {
                var warnings = new List<string>();
                try
                {
                    var (bytes, facts) = ReplayCorpus.Record(e, db, warnings);
                    WriteIfChanged(logPath, bytes);
                    WriteIfChanged(Path.Combine(dir, e.Name + ReplayCorpus.FactsExt), System.Text.Encoding.UTF8.GetBytes(facts.ToText()));
                    if (v.New != null && facts.Hash != v.New.Hash)
                        details.Add($"{e.Name}: re-recorded with other commands (the scenario's lines or selections changed): hash {v.New.Hash:X16} -> {facts.Hash:X16}");
                }
                catch (Exception x) { failed++; details.Add($"{e.Name}: RECORD FAILED: {x.GetType().Name}: {x.Message}"); }
                foreach (var w in warnings) details.Add($"{e.Name}: warning: {w}");
            }
            int ticks = int.TryParse((v.New ?? v.Old)?.Get("ticks"), out int t) ? t : 0;
            long kb = File.Exists(logPath) ? (new FileInfo(logPath).Length + 1023) / 1024 : 0;
            Console.WriteLine($"{e.Name,-24} {e.Group,-18} {state,-8} {ticks / 10.0,6:0.0} {kb,6} {v.WallMs,8}");
        }
        foreach (var d in details) Console.WriteLine(d);
        Console.WriteLine($"CORPUS: {list.Count - moved}/{list.Count} unchanged{(moved > 0 ? $", {moved} moved" : "")}{(record ? $", recorded{(failed > 0 ? $" ({failed} failed)" : "")}" : "")}");
        return record ? (failed > 0 ? 1 : 0) : (moved > 0 ? 1 : 0);
    }

    private static void WriteIfChanged(string path, byte[] bytes)
    {
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return;
        File.WriteAllBytes(path, bytes);
    }
}
