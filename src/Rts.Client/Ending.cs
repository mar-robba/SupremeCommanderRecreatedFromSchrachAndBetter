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

    /// <param name="interactive">False: a run without a player (<c>--screenshot</c>), where nobody would close the window.</param>
    public static void Tell(Exception e, bool interactive)
    {
        Console.Error.WriteLine(e.Message);
        Environment.ExitCode = 1;
        if (interactive) SdlMessage.Show("RTS", e.Message);
    }
}
