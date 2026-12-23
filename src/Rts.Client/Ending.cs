using Rts.Gpu;
using Rts.Platform;
using Rts.Sim.Persistence;

namespace Rts.Client;

/// <summary>
/// (VK4) The ends of the game that are no fault of its code: no window, no card that can draw it, a card that was lost while playing. The
/// player reads one message, on the console and in a window of the system's (most start the game without a console); exit code 1, nothing in
/// the crash log. A lost card also leaves a report (<see cref="ReportPath"/>); the game is saved before, by <c>GameApp.Run</c>.
/// </summary>
public static class Ending
{
    public static bool Is(Exception e) => e is WindowException or GpuUnavailableException or GpuDeviceLostException;

    /// <summary>False: an automatic run, or a test. A window that waits for an answer would wait forever.</summary>
    public static bool PlayerIsThere { get; private set; }

    /// <summary>The one place that says which runs are automatic. Called once, by Program.cs.</summary>
    public static void Start(string[] args) => PlayerIsThere = IsForAPlayer(args);

    public static bool IsForAPlayer(string[] args) => !args.Any(a => a is "--screenshot" or "--hidden" or "--frames");

    /// <summary>Beside the crash log; the newest report is the last one.</summary>
    public static string ReportPath => Path.Combine(UserDirs.Current.UserDataDir, "graphics-lost.log");

    /// <param name="save">The file the game was saved to before a lost card ended it; null: none.</param>
    public static void Tell(Exception e, string? save = null)
    {
        string text = e is GpuDeviceLostException lost ? LostText(save, WriteReport(lost.Report)) : e.Message;
        Console.Error.WriteLine(text);
        Environment.ExitCode = 1;
        if (PlayerIsThere) SdlMessage.Show("RTS", text); // also after SDL's end, on X11 and Wayland
    }

    public static string LostText(string? save, string? report) =>
        "The graphics card stopped answering, and the game had to end.\n\n" +
        (save == null ? "No game was saved.\n" : $"The game was saved (Load Game shows it as an autosave):\n{Path.GetFullPath(save)}\n") +
        (report == null ? "" : $"\nWhat the card was doing is written in:\n{report}\n") +
        "\nIf it happens again, update the graphics driver.";

    /// <summary>Null: the file cannot be written; the console has the report in any case (Gfx.Say).</summary>
    private static string? WriteReport(GpuLostReport report)
    {
        try
        {
            CrashLog.Append(ReportPath, $"{CrashLog.EntryHeader}{DateTime.Now:yyyy-MM-dd HH:mm:ss} {AppVersion.Label} =====\n{report.ToText()}\n", CrashLog.MaxChars);
            return ReportPath;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Could not write the report: " + e.Message);
            return null;
        }
    }
}
