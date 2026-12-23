using Rts.Gpu;
using Rts.Platform;

namespace Rts.Client;

/// <summary>
/// (VK4) The ends of the game that are no fault of its code: no window, no card that can draw it. The player reads one message, on the
/// console and in a window of the system's (most start the game without a console); exit code 1, nothing in the crash log.
/// </summary>
public static class Ending
{
    public static bool Is(Exception e) => e is WindowException or GpuUnavailableException;

    /// <summary>False: an automatic run, or a test. A window that waits for an answer would wait forever.</summary>
    public static bool PlayerIsThere { get; private set; }

    /// <summary>The one place that says which runs are automatic. Called once, by Program.cs.</summary>
    public static void Start(string[] args) => PlayerIsThere = IsForAPlayer(args);

    public static bool IsForAPlayer(string[] args) => !args.Any(a => a is "--screenshot" or "--hidden" or "--frames");

    public static void Tell(Exception e)
    {
        Console.Error.WriteLine(e.Message);
        Environment.ExitCode = 1;
        if (PlayerIsThere) SdlMessage.Show("RTS", e.Message); // also after SDL's end, on X11 and Wayland
    }
}
