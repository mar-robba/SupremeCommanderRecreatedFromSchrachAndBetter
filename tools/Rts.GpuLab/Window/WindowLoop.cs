using System.Diagnostics;
using Rts.Gpu;
using Rts.GpuLab.Samples;
using Rts.Platform;

namespace Rts.GpuLab.Window;

/// <summary>
/// A sample in a window, alone or while the window's events come one after the other (track R section 4.3 point 6).
/// The loop TAKES THE WHOLE SCREEN for a moment, once per run: never several runs in a row on a desktop someone is using.
/// </summary>
public static class WindowLoop
{
    /// <summary>
    /// <paramref name="events"/> 0: draws for <paramref name="seconds"/>. Otherwise that many changes, two frames after each: sizes
    /// and vsync, and once each minimised, full screen and the next screen.
    /// </summary>
    public static void Run(GpuOptions options, string sample, string? system, int events, double seconds)
    {
        using var window = new SdlWindow { System = system, TakesKeyboard = false };
        window.SetFlagsBeforeOpen(WindowFlags.ResizableWindow);
        window.Open(320, 200, "Rts.GpuLab");
        Console.WriteLine($"window: {SdlWindow.Describe()}");
        var surface = new Client.WindowSurface(window);
        using var device = new GpuDevice(options with { Surface = surface });
        using GpuSwapchain chain = device.CreateSwapchain(surface);
        using Sample drawing = Sample.Create(sample, device, chain.Format);
        drawing.Background = new(0.05f, 0.06f, 0.08f, 1);
        device.EndLoading();
#if DEBUG
        using var reload = new ShaderReload(device, Console.WriteLine);
#endif
        var modes = new SortedSet<string>();
        var screens = new SortedSet<int>();
        int shown = 0, skipped = 0, late = 0;
        var unseen = new SortedDictionary<string, int>();
        var lateAfter = new SortedDictionary<string, int>();
        double slowest = 0;
        string slowestAfter = "";

        void Frame(string after)
        {
            long start = Stopwatch.GetTimestamp();
            window.Pump();
#if DEBUG
            reload.Check();
#endif
            GpuCommands commands = device.BeginFrame();
            if (chain.Acquire() is { } image)
            {
                drawing.Draw(commands, image, (int)device.FrameNumber);
                modes.Add(chain.PresentMode);
                screens.Add(window.Monitor());
                shown++;
            }
            else if (!window.Unseen) // the system held the images for longer than a frame waits (seen going to full screen)
            {
                late++;
                lateAfter[after] = lateAfter.GetValueOrDefault(after) + 1;
            }
            else
            {
                skipped++;
                unseen[after] = unseen.GetValueOrDefault(after) + 1;
            }
            device.EndFrame(chain);
            double took = Stopwatch.GetElapsedTime(start).TotalSeconds;
            if (took > slowest) (slowest, slowestAfter) = (took, after);
        }

        var clock = Stopwatch.StartNew();
        if (events == 0)
            while (clock.Elapsed.TotalSeconds < seconds && !window.ShouldClose()) Frame("nothing");
        for (int i = 0; i < events; i++)
        {
            string name;
            // Once per run each, whatever the number of events: they take the screen from who is working.
            int minimise = events / 4, full = events / 2, next = events * 3 / 4;
            switch (i)
            {
                case var n when n == minimise && SdlWindow.CanRestore: name = "minimise"; window.Minimise(); break;
                case var n when n == minimise + 1 && SdlWindow.CanRestore: name = "restore"; window.Restore(); break;
                case var n when n == full: name = "full screen"; window.ToggleBorderless(); break;
                case var n when n == full + 1: name = "back from full screen"; window.ToggleBorderless(); break;
                case var n when n == next: name = window.ToNextScreen() ? "next screen" : "next screen (there is one)"; break;
                case var n when n % 5 == 4: name = "vsync"; chain.Vsync = !chain.Vsync; break;
                default: name = "size"; window.SetSize(200 + i * 37 % 200, 120 + i * 53 % 160); break;
            }
            Frame(name);
            Frame(name);
            if (name is "minimise" or "restore" or "full screen" or "back from full screen" or "next screen")
                for (int wait = 0; wait < 15; wait++) { Frame(name); Thread.Sleep(10); } // the system takes its time over these
        }
        int before = chain.Generation;
        for (int i = 0; i < 30; i++) { Frame("rest"); Thread.Sleep(5); } // late answers of the system
        int settled = chain.Generation;
        for (int i = 0; i < 10; i++) Frame("rest");
        if (events > 0 && !SdlWindow.CanRestore)
        {
            window.Minimise(); // last, where it does not come back
            for (int i = 0; i < 20; i++) { Frame("minimise"); Thread.Sleep(10); }
        }
        Console.WriteLine($"events: {events}, pictures shown: {shown}, out of sight: {skipped}, image late: {late}, swapchains made: {before}, then {settled - before}, at rest {chain.Generation - settled}");
        if (skipped > 0) Console.WriteLine($"out of sight, by event: {string.Join(", ", unseen.Select(u => $"{u.Key} {u.Value}"))}; the window is {(window.Unseen ? "out of sight" : "in sight")} now");
        if (late > 0) Console.WriteLine($"image late, by event: {string.Join(", ", lateAfter.Select(u => $"{u.Key} {u.Value}"))}; vsync {chain.Vsync}");
        Console.WriteLine($"screens drawn on: {screens.Count}; modes: {string.Join(", ", modes)}; last size {chain.Width}x{chain.Height}; slowest frame {slowest * 1000:0} ms after '{slowestAfter}'; {clock.Elapsed.TotalSeconds:0.0} s in all (not a measurement)");
        // A loop whose window went out of sight proves nothing about the events after that.
        if (unseen.Keys.FirstOrDefault(k => k != "minimise") is { } blind) throw new GpuException($"{unseen[blind]} frames drew nothing after '{blind}'");
        if (late > 20) throw new GpuException($"{late} frames got no image from a window in sight");
        if (events > 0 && !unseen.ContainsKey("minimise")) throw new GpuException("the window was never minimised");
        if (chain.Generation != settled) throw new GpuException("the swapchain is made again and again with nothing changing");
    }
}
