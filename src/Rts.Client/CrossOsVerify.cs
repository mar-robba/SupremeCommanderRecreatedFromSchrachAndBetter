using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Testing;

namespace Rts.Client;

/// <summary>
/// (E12) Headless cross-OS checks from the packaged game, no window and no raylib call (so they run on a machine or
/// under Wine without a GPU): <c>--verify-golden</c> runs the golden game (<see cref="CrossOsCheck.RunGolden"/>),
/// <c>--verify-replay FILE</c> re-simulates a replay against its recorded hashes (FILE = a path or a name in replays/),
/// <c>--threads N</c> optional. Both together run both. Exit 0 = in sync, 1 = differs, 2 = cannot run.
/// The owner's Windows commands: docs/DEV_GUIDE.md "Multiplayer checks".
/// </summary>
public static class CrossOsVerify
{
    public static bool TryRun(string[] args, out int exitCode)
    {
        exitCode = 0;
        bool golden = args.Contains("--verify-golden");
        int ri = Array.IndexOf(args, "--verify-replay");
        if (!golden && ri < 0) return false;
        int ti = Array.IndexOf(args, "--threads");
        if (ti >= 0 && ti + 1 < args.Length && int.TryParse(args[ti + 1], out int threads) && threads > 0) Par.MaxThreads = threads;
        BlueprintDb db;
        try { db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir); }
        catch (Exception e)
        {
            Console.WriteLine($"VERIFY: cannot load the blueprints from {DataPaths.UnitBlueprintDir}: {e.Message}");
            exitCode = 2;
            return true;
        }
        if (golden) exitCode = CrossOsCheck.RunGolden(db, Console.Out);
        if (ri >= 0)
        {
            if (ri + 1 >= args.Length) { Console.WriteLine("usage: --verify-replay FILE"); exitCode = 2; return true; }
            int r = CrossOsCheck.VerifyReplay(args[ri + 1], db, Console.Out);
            exitCode = Math.Max(exitCode, r);
        }
        Console.WriteLine(exitCode == 0 ? "VERIFY: in sync" : exitCode == 1 ? "VERIFY: DIFFERS" : "VERIFY: could not run");
        return true;
    }
}
