namespace Rts.Client;

public sealed partial class ClientOptions
{
    /// <summary>(A2) --scenario NAME: play a scenario file of <c>data/scenarios</c> (or a path) as a screenshot scene
    /// (ScenarioScene.cs); --at TICK: the tick it holds at (default the file's <c>shot</c>, else its end).</summary>
    public string? Scenario;
    public int ScenarioAt = -1;

    /// <summary>The scenario flags; false = not one of them.</summary>
    private static bool ParseScenarioArg(string a, Func<string> next, ClientOptions o)
    {
        switch (a)
        {
            case "--scenario": o.Scenario = next(); return true;
            case "--at": o.ScenarioAt = int.Parse(next()); return true;
            default: return false;
        }
    }
}
