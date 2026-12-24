namespace Rts.Client;

public sealed partial class ClientOptions
{
    /// <summary>(A2) --scenario NAME: play a scenario file of <c>data/scenarios</c> (or a path) as a screenshot scene
    /// (ScenarioScene.cs); --at TICK: the tick it holds at (default the file's <c>shot</c>, else its end);
    /// --live TICKS: how many ticks before it are played live (motion, shots and effects under way at the hold).</summary>
    public string? Scenario;
    /// <summary>(R1) --fixed-clock: a frame is 1/60 s and steps the sim itself (<see cref="FrameClock"/>): same command, same pixels.</summary>
    public bool FixedClock;
    /// <summary>(R1) --hidden: no window on the desktop. Only with --screenshot (else nobody could close it): same pixels.</summary>
    public bool Hidden;
    public int ScenarioAt = -1, ScenarioLive = -1; // -1 = not given: ScenarioScene.LiveTicks

    /// <summary>The scenario flags; false = not one of them.</summary>
    private static bool ParseScenarioArg(string a, Func<string> next, ClientOptions o)
    {
        switch (a)
        {
            case "--scenario": o.Scenario = next(); return true;
            case "--fixed-clock": o.FixedClock = true; return true;
            case "--hidden": o.Hidden = true; return true;
            case "--bare": Rendering.BareScene.On = true; return true; // (VK5)
            case "--shadow-boxes": (Rendering.ShadowBoxes.On, Rendering.ShadowBoxes.Cast) = (true, Rendering.UnitLod.ParseOnOff(next(), a)); return true; // (VK5)
            case "--wake": Rendering.WaterMap.ByHand = next().Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray() is [var x, var z, var radius] ? new(x, z, radius) : throw new ArgumentException("--wake x,z,radius"); return true; // (VK6)
            case "--at": o.ScenarioAt = int.Parse(next()); return true;
            case "--live": o.ScenarioLive = Math.Max(0, int.Parse(next())); return true;
            default: return false;
        }
    }
}
