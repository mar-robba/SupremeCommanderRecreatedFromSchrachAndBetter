using Rts.Platform.Media;
using Rts.Sim;

namespace Rts.Client;

/// <summary>
/// (V13) The capture of one shot-list scene inside a child client (<c>--shot-views</c>, written by the
/// <c>--shotlist</c> driver, ShotList.Run.cs): the sim runs at 8x speed (1x with <c>--live</c>) to <c>--shot-tick</c> and freezes there exactly
/// (<see cref="SimRunner.BeforeTick"/> pauses before the tick that would pass it); then for each view the camera looks
/// at the view's point (or the scene's own target) from its distance, <see cref="Settle"/> frames pass, the GPU timer
/// window is reset and <see cref="Measure"/> frames are measured; the PNG is saved next to <c>--screenshot</c>
/// (<c>NAME_zoom.png</c>) and a <see cref="ShotList.ResultLine"/> printed. No HUD, no input. Client only.
/// </summary>
public sealed class ShotCapture
{
    public const int Settle = 20, Measure = 30, Warmup = 30;
    /// <summary>Set when every view is saved: GameApp's loop ends the run.</summary>
    public static bool Finished;

    private readonly ShotView[] _views;
    private readonly int _tick;
    private readonly float _speed; // 1 with --live: at 8x the client skips ticks, and with them flashes and shots
    private readonly string _dir, _name;
    private readonly System.Numerics.Vector2 _target;
    private int _frame, _view = -1, _viewFrame;
    private bool _armed;

    public ShotCapture(ClientOptions opt, System.Numerics.Vector2 sceneTarget)
    {
        _views = ShotList.ParseViewsArg(opt.ShotViews!);
        _tick = opt.ShotTick;
        _speed = opt.ScenarioLive >= 0 ? 1f : 8f;
        _dir = Path.GetDirectoryName(opt.ScreenshotPath!) ?? ".";
        _name = Path.GetFileNameWithoutExtension(opt.ScreenshotPath!);
        _target = sceneTarget;
        Directory.CreateDirectory(_dir);
    }

    /// <summary>Start of a frame: freezes the sim at the tick, aims the camera. Returns false: no input, no HUD.</summary>
    public bool Frame(SimRunner runner, RtsCamera cam, Rendering.FrameProfiler prof)
    {
        _frame++;
        if (!_armed)
        {
            _armed = true;
            if (_tick < 0 || runner.Tick >= _tick) runner.Paused = _tick >= 0;
            else
            {
                runner.Speed = _speed;
                var prev = runner.BeforeTick;
                runner.BeforeTick = s => { prev?.Invoke(s); if (s.World.Tick + 1 >= _tick) runner.Paused = true; };
            }
        }
        bool frozen = _tick < 0 ? _frame > Warmup : runner.Paused && _frame > Warmup;
        if (!frozen || Finished) return false;
        if (_view < 0 || _viewFrame >= Settle + Measure) { _view++; _viewFrame = 0; }
        if (_view >= _views.Length) return false;
        var v = _views[_view];
        var at = v.HasFocus ? new System.Numerics.Vector2(v.X, v.Z) : _target;
        cam.LookAt(at.X, at.Y, v.Dist);
        _viewFrame++;
        if (_viewFrame == Settle) prof.TakeWindow();
        return false;
    }

    /// <summary>(R1) The picture of the frame being drawn. Only before <c>GameWindow.EndFrame</c>: the buffer swap leaves the back
    /// buffer undefined, and a read after it gave the frame of one or two frames before, which one depending on the
    /// machine's load.</summary>
    public static Picture ReadScreen() => Gfx.Vulkan ? Gfx.Frame.ReadScreen() : MediaPicture.FromScreen();

    /// <summary><see cref="ReadScreen"/> to a file (<see cref="Export"/>).</summary>
    public static bool SaveScreen(string path) => Export(ReadScreen(), path);

    /// <summary>(R1) A picture somebody asked for that cannot be written (no such folder, disk full) ends the client with exit
    /// code 1: who compares pictures would else take the one of an earlier run.</summary>
    public static bool Export(Picture picture, string path)
    {
        if (Png.TrySave(picture, path)) return true;
        Console.WriteLine($"PICTURE NOT WRITTEN: {path}");
        Environment.ExitCode = 1;
        return false;
    }

    /// <summary>(VK8) F12: <c>screenshotNNN.png</c> in the current folder, as raylib names it, with the first number that is free (raylib counts
    /// from 0 in every run and writes over older ones). A folder that cannot be written is a line on the console, and the game goes on.</summary>
    public static void Keep(Picture picture)
    {
        int n = 0;
        while (File.Exists(KeptName(n))) n++;
        if (!Png.TrySave(picture, KeptName(n))) Console.Error.WriteLine($"Screenshot not written: {Path.GetFullPath(KeptName(n))}");
    }

    private static string KeptName(int n) => $"screenshot{n:000}.png";

    /// <summary>End of a frame (back buffer complete): saves the view after its measured frames.</summary>
    public void AfterFrame(Rendering.FrameProfiler prof)
    {
        if (Finished || _view < 0 || _view >= _views.Length || _viewFrame != Settle + Measure) return;
        var v = _views[_view];
        double ms = prof.GpuWindowMs;
        string stages = prof.TakeWindow().Split('\n').FirstOrDefault(l => l.StartsWith("gpu ms")) ?? "";
        string path = Path.Combine(_dir, $"{_name}_{v.Zoom}.png");
        bool saved = SaveScreen(path);
        Console.WriteLine($"STAGES {_name} {v.Zoom} {stages}");
        if (saved) Console.WriteLine(ShotList.ResultLine(new ShotResult(_name, v.Zoom, ms, path)));
        if (_view == _views.Length - 1) Finished = true;
    }
}
