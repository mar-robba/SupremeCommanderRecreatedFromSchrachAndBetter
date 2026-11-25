using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Persistence;

/// <summary>
/// (E12) <c>Rts.Bench -- desync a.rtssave b.rtssave [maxLines] [perArray]</c>: loads two state dumps of one tick (the
/// files every peer writes after a multiplayer desync, or any two saves) and prints the sub-hashes that differ
/// (<see cref="StateHashParts"/>) and the first differing field paths (<see cref="StateDiff"/>: the saved fields, no
/// <c>[NoSave]</c> cache). Exit 0 = identical, 1 = different, 2 = a file cannot be read.
/// </summary>
public static class DesyncDiff
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("usage: Rts.Bench desync <a.rtssave> <b.rtssave> [maxLines=30] [perArray=3]");
            return 2;
        }
        int maxLines = args.Length > 2 ? int.Parse(args[2]) : 30, perArray = args.Length > 3 ? int.Parse(args[3]) : 3;
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        Simulation a, b;
        try
        {
            a = SaveGame.Load(args[0], db).Sim;
            b = SaveGame.Load(args[1], db).Sim;
        }
        catch (Exception e) when (e is SaveFormatException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"cannot load: {e.Message}");
            return 2;
        }
        Console.WriteLine($"a: {Path.GetFileName(args[0])} tick {a.World.Tick}, StateHash {a.StateHash():X16}");
        Console.WriteLine($"b: {Path.GetFileName(args[1])} tick {b.World.Tick}, StateHash {b.StateHash():X16}");
        if (a.World.Tick != b.World.Tick) Console.WriteLine("WARNING: different ticks: every system will differ");
        string parts = StateHashParts.Differing(StateHashParts.Compute(a), StateHashParts.Compute(b));
        Console.WriteLine($"systems: {(parts.Length > 0 ? parts : "none differ")}");
        var r = StateDiff.Compare(a, b, maxLines, perArray);
        if (r.Identical)
        {
            Console.WriteLine("identical");
            return 0;
        }
        foreach (string line in r.Lines) Console.WriteLine("  " + line);
        Console.WriteLine($"{r.Differences} differing values");
        return 1;
    }
}
