using System.Diagnostics;

namespace Rts.Client.Rendering;

/// <summary>
/// (R3) The machine's state beside every measured number (owner, 2026-12-23): mains or battery, and the power profile the
/// desktop has set. Numbers of two different states are not compared. What a system does not say (Windows, a desktop PC,
/// no <c>powerprofilesctl</c>) is "n/a", never an error. tools/test/perf.py has the same rule for its own header.
/// </summary>
public readonly record struct MachineState(bool? Mains, int Battery, string Profile)
{
    public const string Unknown = "n/a";

    public static MachineState Read()
    {
        var s = Supply(Supplies("/sys/class/power_supply"));
        return new(s.Mains, s.Battery, ReadProfile());
    }

    /// <summary>The same as far as numbers go: a battery that lost one percent is the same state.</summary>
    public bool SameAs(MachineState o) => Mains == o.Mains && Profile == o.Profile;

    public override string ToString() => $"{(Mains switch { true => "mains", false => $"battery {Battery} %", _ => Unknown })}, profile {Profile}";

    /// <summary>The line of the summary. A change between the two ends of a run is said: such a run is taken again.</summary>
    public static string Line(MachineState start, MachineState end) =>
        $"power: {start}" + (start.SameAs(end) ? "" : $" | CHANGED during the run to {end}: not comparable");

    /// <summary>From the files of every supply (type, scope, online, capacity). Mains = something outside gives power; battery =
    /// this machine has one and nothing does. The battery of a mouse has scope "Device" and says nothing about the machine.</summary>
    public static (bool? Mains, int Battery) Supply(IEnumerable<(string Type, string Scope, string Online, string Capacity)> supplies)
    {
        bool mains = false, offline = false;
        int battery = -1;
        foreach (var s in supplies.Where(s => s.Scope != "Device"))
            if (s.Type == "Battery") battery = int.TryParse(s.Capacity, out int c) ? c : 0;
            else if (s.Online == "1") mains = true;
            else offline |= s.Type == "Mains";
        return mains ? (true, battery) : battery >= 0 || offline ? (false, Math.Max(0, battery)) : (null, battery);
    }

    private static IEnumerable<(string, string, string, string)> Supplies(string root)
    {
        if (!Directory.Exists(root)) yield break;
        foreach (var d in Directory.GetDirectories(root).Order()) yield return (Text(d + "/type"), Text(d + "/scope"), Text(d + "/online"), Text(d + "/capacity"));
    }

    private static string ReadProfile()
    {
        if (!OperatingSystem.IsLinux()) return Unknown;
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powerprofilesctl", "get") { RedirectStandardOutput = true, RedirectStandardError = true });
            if (p == null) return Unknown;
            if (!p.WaitForExit(2000)) { p.Kill(); return Unknown; }
            return p.ExitCode == 0 ? ParseProfile(p.StandardOutput.ReadToEnd()) : Unknown;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { return Unknown; } // no such program
    }

    /// <summary>One word (power-saver, balanced, performance); anything else is not understood.</summary>
    public static string ParseProfile(string text) => text.Trim() is { Length: > 0 and < 32 } t && t.All(c => char.IsAsciiLetterLower(c) || c == '-') ? t : Unknown;

    /// <summary>The core a thread last ran on: field 39 of <c>/proc/self/task/ID/stat</c>. The name of the thread, in brackets, may hold spaces and brackets.</summary>
    public static int ParseCore(string stat)
    {
        int end = stat.LastIndexOf(')');
        var f = end < 0 ? [] : stat[(end + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return f.Length > 36 && int.TryParse(f[36], out int core) ? core : -1;
    }

    /// <summary>The file with the processor's temperature (thousandths of a degree): AMD's or Intel's own sensor, null = none.</summary>
    public static string? TemperatureFile()
    {
        const string root = "/sys/class/hwmon";
        if (!Directory.Exists(root)) return null;
        return Directory.GetDirectories(root).Order().FirstOrDefault(d => Text(d + "/name") is "k10temp" or "zenpower" or "coretemp") is { } h && File.Exists(h + "/temp1_input") ? h + "/temp1_input" : null;
    }

    /// <summary>A small file of /sys or /proc, without its line end; "" when it is not there or not ours to read.</summary>
    public static string Text(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : ""; }
        catch (Exception e) when (MachineProbe.Unreadable(e)) { return ""; }
    }
}
