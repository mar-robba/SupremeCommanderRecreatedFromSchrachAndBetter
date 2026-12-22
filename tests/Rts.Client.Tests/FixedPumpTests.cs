using Rts.Client.Menus;
using Rts.Sim;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>(R1) The fixed clock steps the sim by frames: 6 frames a tick, never a thread.</summary>
public class FixedPumpTests
{
    private static SimRunner Runner() => new(GameSession.CreateSimulation(
        BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir), new GameConfig { MapSize = 128, Seed = 3 }, out _));

    [Fact]
    public void ATickEverySixFramesAndAlphaBetween()
    {
        var r = Runner();
        var pump = new FixedPump(r);
        int t0 = r.Tick;
        for (int f = 1; f <= 18; f++)
        {
            pump.Frame();
            Assert.Equal(t0 + f / 6, r.Tick);
            Assert.Equal(f % 6 / 6f, pump.Alpha, 5);
        }
        Assert.False(r.IsRunning);
    }

    [Fact]
    public void PauseHoldsTheTicksAndRunsJobs()
    {
        var r = Runner();
        var pump = new FixedPump(r);
        int t0 = r.Tick, jobs = 0;
        r.Paused = true;
        r.Post(_ => jobs++);
        for (int f = 0; f < 20; f++) pump.Frame();
        Assert.Equal(t0, r.Tick);
        Assert.Equal(1, jobs);
        r.Paused = false;
        r.Speed = 8f;
        for (int f = 0; f < 6; f++) pump.Frame();
        Assert.Equal(t0 + 8, r.Tick);
    }

    /// <summary>A tick that pauses the runner (the shot list's freeze) is the last one, also at high speed.</summary>
    [Fact]
    public void ATickThatPausesIsTheLast()
    {
        var r = Runner();
        var pump = new FixedPump(r);
        int stop = r.Tick + 10;
        r.Speed = 16f;
        r.BeforeTick = s => { if (s.World.Tick + 1 >= stop) r.Paused = true; };
        for (int f = 0; f < 30; f++) pump.Frame();
        Assert.Equal(stop, r.Tick);
    }
}
