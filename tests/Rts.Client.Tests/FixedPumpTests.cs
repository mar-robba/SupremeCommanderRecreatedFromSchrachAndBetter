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

    /// <summary>What made two equal commands draw different pictures: a clock that is not the frame's, and a read of the screen
    /// after the buffer swap (the read has one door, <c>ShotCapture.ReadScreen</c>, called before <c>GameWindow.EndFrame</c>).</summary>
    [Fact]
    public void TheDrawingHasOneClockAndThePicturesOneDoor()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Rts.slnx"))) root = Path.GetDirectoryName(root)!;
        string[] realTime = ["FrameClock.cs", "PerfOverlay.cs", "AudioEngine.cs", "CadStage.cs"]; // measures, or plays, in real time
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src/Rts.Client"), "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(file), dir = file.Replace('\\', '/');
            if (dir.Contains("/obj/") || dir.Contains("/bin/")) continue;
            string code = File.ReadAllText(file);
            if (name != "MediaPicture.cs") Assert.False(code.Contains("LoadImageFromScreen("), $"{name}: read the screen with ShotCapture.ReadScreen");
            if (name != "ShotCapture.cs") Assert.False(code.Contains("MediaPicture.FromScreen("), $"{name}: read the screen with ShotCapture.ReadScreen");
            if (realTime.Contains(name)) continue;
            foreach (string call in new[] { "GameWindow.Time(", "GameWindow.FrameTime(", "UserInput.MousePosition(" })
                Assert.False(code.Contains(call), $"{name}: {call}) is not repeatable, use FrameClock");
        }
        string app = File.ReadAllText(Path.Combine(root, "src/Rts.Client/GameApp.cs"));
        int read = app.IndexOf("ShotCapture.SaveScreen(", StringComparison.Ordinal);
        Assert.InRange(read, 0, app.IndexOf("GameWindow.EndFrame()", StringComparison.Ordinal));
        Assert.Contains("PerfRun.Outside(() => saved = ShotCapture.SaveScreen(", app); // else writing the PNG is the worst frame of every measured run
        string log = File.ReadAllText(Path.Combine(root, "src/Rts.Client/Rendering/PerfLog.cs")); // and so the line --perf-log prints every second
        Assert.Matches(@"PerfRun\.Outside\(\(\) =>\s+Console\.WriteLine\(", log);
        Assert.Equal(1, log.Split("Console.Write").Length - 1);
    }
}
