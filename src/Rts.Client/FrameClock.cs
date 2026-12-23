using System.Numerics;
using Raylib_cs;
using Rts.Sim;

namespace Rts.Client;

/// <summary>
/// (R1) The one clock of everything drawn: <see cref="Time"/>, <see cref="Dt"/> and <see cref="Mouse"/> in place of
/// raylib's GetTime / GetFrameTime / GetMousePosition. Normally it is raylib's. With <c>--fixed-clock</c>
/// (<see cref="Fixed"/>, set once before the window opens) a frame lasts 1/60 s whatever the machine does, the sim has
/// no thread but is stepped by the frames (<see cref="FixedPump"/>), background loads are waited for
/// (<see cref="Await"/>) and the pointer stays where <c>--mouse</c> puts it (else off the window): the same command
/// draws the same pixels at every run. Not read by the profiler, the audio device thread and <c>--stage</c>, which
/// measure or play in real time.
/// </summary>
public static class FrameClock
{
    public const double Step = 1.0 / 60.0;
    public const int FramesPerTick = 6;
    /// <summary>Command line only: never set in a test (client tests run in parallel).</summary>
    public static bool Fixed;
    /// <summary>The pointer of a fixed-clock run (<c>--mouse</c>).</summary>
    public static Vector2 FixedMouse = new(-10000, -10000);
    private static long _frame;

    /// <summary>Seconds since the window opened.</summary>
    public static double Time => Fixed ? _frame * Step : Raylib.GetTime();
    /// <summary>Seconds of the last frame.</summary>
    public static float Dt => Fixed ? (float)Step : Raylib.GetFrameTime();
    public static Vector2 Mouse => Fixed ? FixedMouse : Raylib.GetMousePosition();

    /// <summary>Once per turn of the main loop.</summary>
    public static void NextFrame() => _frame++;

    /// <summary>Fixed clock: blocks until a background load ends (failed or not), so that its result always arrives at
    /// the same frame. Otherwise nothing.</summary>
    public static void Await(Task? work)
    {
        if (Fixed && work is { IsCompleted: false }) ((IAsyncResult)work).AsyncWaitHandle.WaitOne();
    }
}

/// <summary>
/// (R1) Steps a <see cref="SimRunner"/> that has no thread, one call per frame: at speed 1 a tick every
/// <see cref="FrameClock.FramesPerTick"/> frames, at speed S a tick is due S times as often. Pause, a hook's hold and
/// posted jobs act as in the runner's own loop. <see cref="Alpha"/> = the part of the next tick already passed, what
/// the interpolator uses in place of the time since the snapshot.
/// </summary>
public sealed class FixedPump(SimRunner runner)
{
    private float _owed;

    public float Alpha => Math.Clamp(_owed / FrameClock.FramesPerTick, 0f, 1f);

    public void Frame()
    {
        runner.RunJobs();
        if (Held) return;
        _owed += Math.Max(0.05f, runner.Speed);
        while (_owed >= FrameClock.FramesPerTick && !Held)
        {
            _owed -= FrameClock.FramesPerTick;
            runner.RunOneTick();
        }
    }

    private bool Held => runner.Paused || runner.Hooks?.Hold(runner.Simulation) == true;
}
