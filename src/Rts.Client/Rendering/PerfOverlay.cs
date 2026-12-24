using System.Diagnostics;
using Rts.Platform;

namespace Rts.Client.Rendering;

/// <summary>
/// Developer numbers under the HUD top bar, right-aligned (F8 toggles it, hidden by default since I1): fps, sim tick,
/// sim ms and unit count (they left the top bar in I1), frame time incl. vsync wait, CPU time spent building the frame,
/// render counters. Not drawn while the help overlay or the diplomacy panel covers that corner.
/// <see cref="Summary"/> is printed in screenshot mode.
/// </summary>
public sealed class PerfOverlay
{
    private readonly float[] _frame = new float[120];
    private readonly float[] _cpu = new float[120];
    private int _n, _i;
    private long _start;
    private double _sumFrame, _sumCpu;
    private int _measured, _skipped;
    private float _maxFrame;
    public bool Visible;

    /// <summary>(I1) Height the two lines take under the top bar when visible (the players strip starts below).</summary>
    /// <summary>(I1) Height the overlay took under the top bar last frame (0 = hidden); <see cref="UI.Hud.HudInput"/> reads it.</summary>
    public static float ShownHeight { get; private set; }

    public static float LinesHeight => 2 * (UI.Ui.F(11) + UI.Ui.P(6)) + UI.Ui.P(4);

    public void BeginFrame()
    {
        // Record the previous frame (raylib measures the full frame time, including the vsync wait).
        if (_start != 0)
        {
            float frame = GameWindow.FrameTime() * 1000f;
            _frame[_i] = frame;
            _i = (_i + 1) % _frame.Length;
            _n = Math.Min(_n + 1, _frame.Length);
            if (_skipped < 30) _skipped++;
            else { _sumFrame += frame; _measured++; _maxFrame = MathF.Max(_maxFrame, frame); }
        }
        _start = Stopwatch.GetTimestamp();
        if (Input.Hotkeys.Perf.Pressed()) Visible = !Visible;
    }

    private void MarkCpu()
    {
        float cpu = (float)((Stopwatch.GetTimestamp() - _start) * 1000.0 / Stopwatch.Frequency);
        _cpu[(_i + _frame.Length - 1) % _frame.Length] = cpu;
        if (_measured > 0) _sumCpu += cpu;
    }

    /// <param name="y">Top of the first line (the top bar's bottom); <paramref name="covered"/> = help / diplomacy open.</param>
    /// <param name="units">How many units are in the picture, and in how many draws.</param>
    /// <param name="parts">How many parts of units moved near the camera (<see cref="UnitBones.Count"/>); null: not counted, as on gl, where they show in the draws.</param>
    public void Draw((int Drawn, int Draws) units, EffectsRenderer fx, Rts.Sim.Snapshot.SimSnapshot snap, float y, bool covered, int? parts = null)
    {
        MarkCpu();
        if (_measured > 0) { _sumDraws += units.Draws; _sumDrawn += units.Drawn; _drawFrames++; if (parts is { } moved) _sumParts = (_sumParts ?? 0) + moved; } // (V5) --perf-log summary
        ShownHeight = !Visible || covered || _n == 0 ? 0 : LinesHeight; // (I1) the players strip goes below it
        if (ShownHeight <= 0) return;
        float avg = 0, max = 0, cpu = 0;
        for (int k = 0; k < _n; k++) { avg += _frame[k]; max = MathF.Max(max, _frame[k]); cpu += _cpu[k]; }
        avg /= _n;
        cpu /= _n;
        string s = $"frame {avg:F1} ms ({1000f / MathF.Max(0.01f, avg):F0} fps, max {max:F1})  cpu {cpu:F1} ms  |  units drawn {units.Drawn}  draws {units.Draws}  |  particles {fx.ParticleCount}  proj {fx.ProjectileCount}  terrain {TerrainRenderer.TrianglesDrawn / 1000}k tris";
        string g = $"{GameWindow.Fps()} fps  ·  tick {snap.Tick}  ·  sim {snap.TickDurationMs:F1} ms  ·  units {snap.UnitCount}";
        int fs = UI.Ui.F(11);
        float sw = GameWindow.Width(), rowH = fs + UI.Ui.P(6), pad = UI.Ui.P(6);
        y += UI.Ui.P(4);
        foreach (var (text, col) in new[] { (g, new Colour(200, 215, 230, 255)), (s, avg > 20f ? new Colour(255, 170, 90, 255) : new Colour(170, 230, 170, 255)) })
        {
            float w = MathF.Ceiling(UI.Ui.Measure(text, fs));
            Draw2D.RectangleRec(new RectF(sw - w - 2 * pad - UI.Ui.P(4), y, w + 2 * pad, rowH), new Colour(15, 20, 28, 170));
            UI.Ui.Text(text, sw - w - pad - UI.Ui.P(4), y + UI.Ui.P(3), fs, col);
            y += rowH;
        }
    }

    private long _sumDraws, _sumDrawn;
    private long? _sumParts;
    private int _drawFrames;

    public string Summary() =>
        _measured == 0 ? "perf: not enough frames"
            : $"perf: avg frame {_sumFrame / _measured:F2} ms ({1000.0 / (_sumFrame / _measured):F1} fps), max {_maxFrame:F1} ms, avg cpu {_sumCpu / _measured:F2} ms over {_measured} frames" +
              (_drawFrames > 0 ? $", units drawn {(double)_sumDrawn / _drawFrames:F0}, unit draw calls {(double)_sumDraws / _drawFrames:F0}" : "") +
              (_sumParts is { } sum ? $", moving parts {(double)sum / _drawFrames:F0}" : "");
}
