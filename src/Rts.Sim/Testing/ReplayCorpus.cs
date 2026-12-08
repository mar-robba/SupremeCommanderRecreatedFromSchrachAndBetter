using System.Diagnostics;
using System.Text;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Scenario;
using Rts.Sim.Systems;

namespace Rts.Sim.Testing;

/// <summary>
/// (A6) The golden replay corpus (docs/architecture/testing.md "Replay corpus"): a dozen short recorded scenario runs,
/// one per mechanic group, each a command log (<c>NAME.corpus</c>) plus its facts (<c>NAME.facts.txt</c>: final hash,
/// the E12 per-system sub-hashes, named numbers per army, the coverage event counts). Re-simulating an entry with the
/// current build and comparing the facts says WHICH behaviours a sim change moved. Read-only over the sim: it drives
/// it with the recorded commands like a replay player and reads the end state.
/// <para>The log keeps no initial state: the world is rebuilt from the entry's scenario file (settings, sandbox,
/// victory), so a changed save layout or blueprint table moves the facts instead of refusing the file. A file of
/// another math version, a log that no longer decodes or a facts file of another format is a "rebless" verdict, never
/// a crash.</para>
/// </summary>
public static partial class ReplayCorpus
{
    /// <summary>The command shown in every "rebless" message.</summary>
    public const string ReblessCommand = "python3 -I tools/test/rebless.py";
    public const string ListFile = "corpus.txt";
    public const string LogExt = ".corpus", FactsExt = ".facts.txt";

    /// <summary>One line of <c>corpus.txt</c>: <c>name | group | max ticks (0 = the scenario's length)</c>; the name is
    /// the scenario of <c>data/scenarios</c>.</summary>
    public sealed record Entry(string Name, string Group, int MaxTicks);

    /// <summary>The folder of the corpus in the repository (<c>tests/Rts.Sim.Tests/Fixtures/replays</c>).</summary>
    public static string DefaultDir => Path.GetFullPath(Path.Combine(DataPaths.FindDataRoot(), "..", "tests", "Rts.Sim.Tests", "Fixtures", "replays"));

    public static List<Entry> ReadList(string dir)
    {
        var list = new List<Entry>();
        foreach (var raw in File.ReadAllLines(Path.Combine(dir, ListFile)))
        {
            var line = (raw.IndexOf('#') is int h and >= 0 ? raw[..h] : raw).Trim();
            if (line.Length == 0) continue;
            var p = line.Split('|', StringSplitOptions.TrimEntries);
            list.Add(new Entry(p[0], p.Length > 1 ? p[1] : "", p.Length > 2 && p[2].Length > 0 ? int.Parse(p[2]) : 0));
        }
        return list;
    }

    /// <summary>Records <paramref name="e"/>: plays its scenario (to <see cref="Entry.MaxTicks"/>), keeps the command
    /// log without the initial state, then re-simulates that log for the facts (the same path the check takes).
    /// <paramref name="warnings"/> = the scenario's failed expectations (recorded anyway: they are ScenarioTests' job).</summary>
    public static (byte[] Log, Facts Facts) Record(Entry e, BlueprintDb db, List<string> warnings)
    {
        var f = ScenarioFile.Load(e.Name, db);
        var res = ScenarioRunner.Run(f, db, e.MaxTicks > 0 ? e.MaxTicks : -1, checkReplay: false);
        warnings.AddRange(res.Failures);
        var log = res.Log;
        var stripped = new ReplayLog
        {
            InitialTick = log.InitialTick, LastTick = log.LastTick, Chunks = log.Chunks, HashTicks = log.HashTicks, Hashes = log.Hashes,
        };
        var info = res.Info.Clone();
        info.CreatedUtc = default; // stable bytes: an unmoved entry rewrites the same file
        info.SimBuild = info.GameVersion = "";
        info.Name = "corpus " + e.Name;
        var bytes = SaveGame.EncodeReplay(info, stripped);
        var r = Resim(e, bytes, db, f);
        if (r.Error != null) throw new InvalidOperationException($"{e.Name}: the fresh recording does not re-simulate: {r.Error}");
        if (r.Facts!.Hash != res.Hash) warnings.Add($"{e.Name}: re-simulation hash {r.Facts.Hash:X16} differs from the recording run {res.Hash:X16}");
        return (bytes, r.Facts);
    }

    /// <summary>The outcome of <see cref="Resim"/>: the facts, or <see cref="Error"/> = why the entry must be
    /// reblessed (math version, an undecodable log, a missing scenario); <see cref="FirstDiffTick"/> = the first
    /// recorded hash tick whose hash differs (-1 = all equal).</summary>
    public sealed record ResimResult(Facts? Facts, string? Error, int FirstDiffTick, long WallMs);

    /// <summary>Re-simulates a corpus log with the current build: the world from the scenario file, the recorded
    /// commands tick by tick, the recorded hashes compared on the way; then the facts of the end state.</summary>
    public static ResimResult Resim(Entry e, byte[] file, BlueprintDb db, ScenarioFile? f = null)
    {
        var watch = Stopwatch.StartNew();
        GameInfo info;
        ReplayLog log;
        Dictionary<int, Command[]> cmds;
        try
        {
            (info, var payload) = SaveContainer.Decode(file, SaveFileKind.Replay);
            if (!SaveGame.ReplayMathMatches(info))
                return new(null, $"recorded with math version {info.MathVersion}, this build uses {DMath.Version}: rebless ({ReblessCommand})", -1, 0);
            log = ReplayLog.Read(new ByteReader(payload));
            cmds = log.DecodeCommands();
        }
        catch (Exception x)
        {
            return new(null, $"the log no longer decodes ({x.GetType().Name}: {x.Message}): rebless ({ReblessCommand})", -1, 0);
        }
        try { f ??= ScenarioFile.Load(e.Name, db); }
        catch (Exception x) { return new(null, $"scenario '{e.Name}' cannot be loaded ({x.Message}): fix it or remove the entry, then rebless", -1, 0); }

        var sim = GameSetup.CreateSkirmish(db, f.Settings);
        var w = sim.World;
        SandboxSystem.Enable(w).Victory = f.Victory;
        int firstDiff = -1, h = 0;
        try
        {
            while (w.Tick < log.LastTick)
            {
                sim.Step(cmds.TryGetValue(w.Tick + 1, out var c) ? c : Array.Empty<Command>());
                w.Events.Effects.Clear(); // cosmetic, normally drained by the snapshot writer
                while (h < log.HashTicks.Count && log.HashTicks[h] < w.Tick) h++;
                if (firstDiff < 0 && h < log.HashTicks.Count && log.HashTicks[h] == w.Tick && log.Hashes[h] != sim.StateHash()) firstDiff = w.Tick;
            }
        }
        catch (Exception x)
        {
            return new(null, $"re-simulation crashed at tick {w.Tick}: {x.GetType().Name}: {x.Message}", firstDiff, watch.ElapsedMilliseconds);
        }
        var facts = Facts.Of(sim, e, ScenarioHash(f.Path));
        return new(facts, null, firstDiff, watch.ElapsedMilliseconds);
    }

    /// <summary>Checks one entry of <paramref name="dir"/> against its facts file: <see cref="Verdict"/>.</summary>
    public static Verdict Check(Entry e, string dir, BlueprintDb db)
    {
        string logPath = Path.Combine(dir, e.Name + LogExt), factsPath = Path.Combine(dir, e.Name + FactsExt);
        if (!File.Exists(logPath) || !File.Exists(factsPath))
            return new Verdict(e, null, null, -1, 0, $"missing {Path.GetFileName(logPath)} or its facts file: rebless ({ReblessCommand})");
        Facts old;
        try { old = Facts.Parse(File.ReadAllText(factsPath)); }
        catch (FormatException x) { return new Verdict(e, null, null, -1, 0, $"facts file: {x.Message}: rebless ({ReblessCommand})"); }
        var r = Resim(e, File.ReadAllBytes(logPath), db);
        return new Verdict(e, old, r.Facts, r.FirstDiffTick, r.WallMs, r.Error);
    }

    /// <summary>FNV-1a of a scenario file's text (line endings normalized): the facts note when the file changed.</summary>
    public static ulong ScenarioHash(string path)
    {
        ulong x = 14695981039346656037UL;
        foreach (byte b in Encoding.UTF8.GetBytes(File.ReadAllText(path).Replace("\r\n", "\n"))) { x ^= b; x *= 1099511628211UL; }
        return x;
    }
}
