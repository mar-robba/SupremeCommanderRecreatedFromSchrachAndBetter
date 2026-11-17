using Rts.Sim.Testing;

/// <summary>
/// (A3) Fuzz tools of the bench (docs/architecture/tools.md):
///   <c>ai ... --invariants</c>: <see cref="SimInvariants"/> every <see cref="SimInvariants.DefaultInterval"/> ticks of an AI match.
/// </summary>
public static class Fuzz
{
    /// <summary>Removes <c>--invariants</c> from the arguments.</summary>
    public static string[] StripInvariants(string[] args, out SimInvariants? inv)
    {
        inv = args.Contains("--invariants") ? new SimInvariants(0) : null;
        return inv == null ? args : args.Where(a => a != "--invariants").ToArray();
    }

    public static int Checks, FailedChecks;
    public static readonly HashSet<string> FailedNames = new();
    public static readonly HashSet<string> ExpectedNames = new();

    /// <summary>Prints a failing report (the first time each invariant fails) and counts it.</summary>
    public static void Report(InvariantReport r)
    {
        Checks++;
        foreach (var e in r.Expected) ExpectedNames.Add(e.Name);
        if (r.Ok) return;
        FailedChecks++;
        foreach (var f in r.Failures)
            if (FailedNames.Add(f.Name)) Console.WriteLine($"  INVARIANT {f.Name} broken at tick {r.Tick} (x{f.Count}): {f.Detail}");
    }

    public static void PrintSummary() =>
        Console.WriteLine($"invariants: {Checks} checks, {FailedChecks} failed{(FailedNames.Count > 0 ? $" ({string.Join(", ", FailedNames)})" : "")}" +
                          $"{(ExpectedNames.Count > 0 ? $"; expected failures: {string.Join(", ", ExpectedNames)}" : "")}");
}
