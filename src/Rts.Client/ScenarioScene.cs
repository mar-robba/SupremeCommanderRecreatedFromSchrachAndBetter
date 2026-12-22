using Rts.Client.Menus;
using Rts.Client.Persistence;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Persistence;
using Rts.Sim.Scenario;

namespace Rts.Client;

/// <summary>
/// (A2) <c>--scenario NAME [--at TICK]</c> (docs/architecture/scenario.md "Client scene"): plays a scenario file
/// headless up to <see cref="LiveTicks"/> (or <c>--live N</c>) before TICK, then hands the world to a normal sandbox session that keeps
/// playing the file live (<see cref="ScenarioHooks"/> on the sim thread) and holds at TICK, so a screenshot shows the
/// scenario's state at that tick with its effects. The camera frames the file's <c>camera</c> unless --camera is given;
/// no fog, the sandbox panel starts hidden (F9).
/// </summary>
public static class ScenarioScene
{
    /// <summary>Ticks played live in the client before the hold (effects in flight at the screenshot), unless --live is
    /// given: shots, barrel recoil, dust and sway need some seconds and enough <c>--frames</c> to play them (10 ticks = 60 frames).</summary>
    public const int LiveTicks = 10;

    public static Simulation Start(BlueprintDb db, ClientOptions opt, out GameConfig cfg, out GameRecording recording,
        out Func<ITickHooks, ITickHooks> wrapHooks)
    {
        var f = ScenarioFile.Load(opt.Scenario!, db);
        int at = Math.Clamp(opt.ScenarioAt >= 0 ? opt.ScenarioAt : f.Shot >= 0 ? f.Shot : f.Ticks, 0, f.Ticks);
        int live = opt.ScenarioLive >= 0 ? opt.ScenarioLive : LiveTicks;
        var r = ScenarioRunner.Run(f, db, stopAt: Math.Max(0, at - live), checkReplay: false);
        foreach (var x in r.Failures) Console.Error.WriteLine("scenario: " + x);
        cfg = ClientGameData.ConfigFor(r.Info);
        cfg.Sandbox = true;
        recording = new GameRecording(r.Info, r.Log);
        var state = r.State;
        wrapHooks = h => new ScenarioHooks(state, h, at);
        if (opt.CameraXZD == null && f.Camera != null) opt.CameraXZD = f.Camera;
        opt.NoFog = true; // the scene shows every army's units
        Console.WriteLine($"scenario '{f.Name}': {f.Description} - played to tick {r.Ticks}, live to {at} (of {f.Ticks})" +
                          (f.Camera is { } c ? $", camera {c.X:0},{c.Y:0},{c.Z:0}" : ""));
        return r.Sim;
    }
}
