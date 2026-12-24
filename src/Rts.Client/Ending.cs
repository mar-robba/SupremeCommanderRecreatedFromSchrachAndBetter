using System.Runtime.ExceptionServices;
using Rts.Gpu;
using Rts.Platform;
using Rts.Sim.Persistence;

namespace Rts.Client;

/// <summary>
/// (VK4) The ends of the game that are no fault of its code: no window, no card that can draw it, a card or a window that was lost while playing. The
/// player reads one message, on the console and in a window of the system's (most start the game without a console); exit code 1, nothing in
/// the crash log. In the last two cases the game is saved before, by <c>GameApp.Run</c>; a lost card also leaves a report (<see cref="ReportPath"/>).
/// </summary>
public static class Ending
{
    public static bool Is(Exception e) => e is WindowException or GpuUnavailableException or GpuSurfaceLostException or GpuDeviceLostException;

    /// <summary>False: an automatic run, or a test. A window that waits for an answer would wait forever.</summary>
    public static bool PlayerIsThere { get; private set; }

    /// <summary>The one place that says which runs are automatic. Called once, by Program.cs.</summary>
    public static void Start(string[] args) => PlayerIsThere = IsForAPlayer(args);

    public static bool IsForAPlayer(string[] args) => !args.Any(a => a is "--screenshot" or "--hidden" or "--frames");

    /// <summary>Beside the crash log; the newest report is the last one.</summary>
    public static string ReportPath => Path.Combine(UserDirs.Current.UserDataDir, "graphics-lost.log");

    /// <summary>Runs every part, also after a fault in one of them; then the first fault goes on to the caller.</summary>
    public static void RunAll(params Action[] parts)
    {
        ExceptionDispatchInfo? first = null;
        foreach (var part in parts)
        {
            try { part(); }
            catch (Exception e) { first ??= ExceptionDispatchInfo.Capture(e); }
        }
        first?.Throw();
    }

    /// <param name="save">The file the game was saved to before a lost card or window ended it; null: none.</param>
    /// <param name="notSaved">Why it was left out on purpose (<c>IScreen.SaveAtTheEnd</c>); null: no such reason.</param>
    public static void Tell(Exception e, string? save = null, string? notSaved = null)
    {
        string text = e switch
        {
            GpuDeviceLostException lost => LostText("The graphics card stopped answering", save, notSaved, WriteReport(lost.Report)),
            GpuSurfaceLostException => LostText("The desktop took the game's window away", save, notSaved, report: null) + $"\n\n({e.Message})",
            GpuUnavailableException => e.Message + OtherEngine,
            _ => e.Message,
        };
        Console.Error.WriteLine(text);
        Environment.ExitCode = 1;
        if (PlayerIsThere) SdlMessage.Show("RTS", text); // also after SDL's end, on X11 and Wayland
    }

    /// <summary>(VK8) The way back until OpenGL is deleted; the game never takes it by itself.</summary>
    public const string OtherEngine = "\n\nThe game needs Vulkan 1.3. On this computer it can still start with OpenGL: add --gfx gl to the command that starts it.";

    public static string LostText(string what, string? save, string? notSaved, string? report) =>
        what + ", and the game had to end.\n\n" +
        (save == null ? "No game was saved." + (notSaved == null ? "" : " " + notSaved) + "\n" : $"The game was saved (Load Game shows it as an autosave):\n{Path.GetFullPath(save)}\n") +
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
