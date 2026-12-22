using System.Numerics;
using Raylib_cs;
using Rts.Client.Menus;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Map;

namespace Rts.Client;

/// <summary>
/// (Owner session 2026-11-17) <c>--scene studio:ID</c>: a photo studio for one unit model. The unit (any blueprint
/// id, enhancement variants with '+') stands on the flattest dry spot near the map centre, facing +X, with the props
/// cleared around it; no fog, no HUD, no shield bubble, no perf overlay. The camera goes round it through a list of
/// views and each one is saved next to the <c>--screenshot</c> path (default <c>screenshots/studio.png</c>):
/// <c>OUT_1.png .. OUT_N.png</c> and <c>OUT_sheet.png</c> (all views tiled); <c>OUT.png</c> itself is the last view.
/// Views: <c>--studio-views yaw:pitch:dist[:fwd:up][,...]</c> (degrees; yaw 0 = in front of the unit, 90 = its left
/// side, 180 = behind; dist in world units, 0 = twice the unit's longest side; fwd / up move the aim point along the
/// unit's forward axis and up, for close-ups). The unit faces 30 degrees left of the sun's azimuth, so the front-left
/// hero view gets a three-quarter key light. Client only, nothing in the sim changes.
/// </summary>
public sealed class ModelStudio
{
    public const string Name = "studio";
    /// <summary>Frames before the first view (snapshot interpolation, shadow fit), then frames per view.</summary>
    private const int Warmup = 40, Step = 3;

    /// <summary><c>--studio-views</c> (null = <see cref="DefaultViews"/>).</summary>
    public static string? ViewsCli;
    /// <summary>(Track C, C3) <c>--studio-clip NAME@T[,T...]</c> or <c>NAME@FROM-TO:FPS</c>: a CAD model held at each time of
    /// a clip, one shot per view and time (the times of the first view first); more than <see cref="SheetShots"/> shots
    /// are saved without the sheet.</summary>
    public static string? ClipCli;
    private const int SheetShots = 24;
    /// <summary><c>--studio-build ID</c>: a factory unit starts building this (infinite resources), e.g. to see the
    /// Fatboy's assembly well at work.</summary>
    public static string? BuildCli;

    public readonly record struct View(float YawDeg, float PitchDeg, float Dist, float Fwd = 0, float Up = 0);

    /// <summary>Front-left hero shot, the four quarters, the left profile and the gameplay distance.</summary>
    public static readonly View[] DefaultViews =
    [
        new(30, 20, 0), new(145, 30, 0), new(215, 30, 0), new(325, 30, 0), new(90, 8, 0), new(40, 55, 45),
    ];

    public static bool Matches(string? scene) => scene == Name || scene?.StartsWith(Name + ":") == true;

    private static string BlueprintId(string scene) => scene.Contains(':') ? scene[(scene.IndexOf(':') + 1)..] : "";

    public static View[] ParseViews(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) return DefaultViews;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var list = new List<View>();
        foreach (var item in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = item.Split(':');
            float F(int k, float def) => k < p.Length && p[k].Length > 0 ? float.Parse(p[k], inv) : def;
            list.Add(new View(F(0, 30), F(1, 30), F(2, 0), F(3, 0), F(4, 0)));
        }
        return list.Count > 0 ? list.ToArray() : DefaultViews;
    }

    /// <summary>Scene defaults (after parsing): small plains map, no fog, a screenshot path, frames for every view.</summary>
    public static void ApplyDefaults(ClientOptions o)
    {
        if (BlueprintId(o.Scene!) == "") throw new ArgumentException("--scene studio:ID needs a blueprint id, e.g. studio:uef_x_fatboy");
        if (!o.MapSizeGiven) o.MapSize = 256;
        if (!o.PresetGiven) o.Preset = MapPreset.Plains;
        o.Players = 2;
        o.NoFog = true;
        o.ScreenshotPath ??= Path.GetFullPath("screenshots/studio.png");
        var (clip, times) = Times();
        o.Frames = Warmup + ParseViews(ViewsCli).Length * times.Length * Step;
        if (clip.Length > 0) Rendering.Cad.CadDebug.Clip = new(clip, times[0]); // set before the model loads: an unknown clip is reported there
    }

    /// <summary>Spawns the unit for army 0 on the flattest dry spot near the centre, facing +X, props cleared around it;
    /// <see cref="GameConfig.SceneCamera"/> = its position.</summary>
    public static void Setup(Simulation sim, GameConfig cfg)
    {
        var w = sim.World;
        foreach (var a in w.Armies) a.IsAI = false;
        string id = BlueprintId(cfg.Scene!);
        int bp = w.Blueprints.IndexOf(id);
        if (bp < 0) throw new ArgumentException($"studio: unknown blueprint '{id}'");
        var size = w.Blueprints[bp].Visual.Size;
        float reach = 0.6f * MathF.Max(size.X, size.Z) + 2f;
        var at = FlattestSpot(w.Terrain, reach);
        var near = new List<int>();
        w.Props.QueryRadius(at, 3f * reach + 12f, near);
        foreach (int p in near) w.Props.Free(p);
        var unit = w.SpawnUnit(bp, 0, at, UnitHeading());
        var cmds = new List<Rts.Sim.Orders.Command>();
        if (BuildCli != null && !unit.IsNone && w.Blueprints.IndexOf(BuildCli) is int build and >= 0)
        {
            Rts.Sim.Systems.SandboxSystem.Enable(w).InfiniteResources[0] = true;
            cmds.Add(new Rts.Sim.Orders.FactoryEnqueueCommand(0, [unit], build, 5));
        }
        sim.Step(cmds);
        for (int k = 0; k < 12; k++) sim.Step();
        cfg.SceneCamera = new Vector3(at.X, at.Y, 2f * MathF.Max(size.X, size.Z));
        Console.WriteLine($"studio: {id} at {at.X:0.0},{at.Y:0.0}, {near.Count} props cleared");
    }

    /// <summary>Heading of the studio unit: 30 degrees left of the sun's azimuth (three-quarter key light on the
    /// front-left).</summary>
    private static float UnitHeading()
    {
        var sun = Rendering.TerrainRenderer.SunDir;
        return MathF.Atan2(sun.Z, sun.X) + 30f * MathF.PI / 180f;
    }

    /// <summary>The dry spot near the map centre whose height varies least within <paramref name="reach"/> (grid search).</summary>
    private static Vector2 FlattestSpot(Terrain t, float reach)
    {
        var mid = new Vector2(t.Width * 0.5f, t.Height * 0.5f);
        Vector2 best = mid;
        float bestScore = float.MaxValue;
        for (float dz = -48; dz <= 48; dz += 8)
        for (float dx = -48; dx <= 48; dx += 8)
        {
            var c = mid + new Vector2(dx, dz);
            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < 17; k++)
            {
                var p = k == 0 ? c : c + reach * new Vector2(MathF.Cos(k * MathF.Tau / 16), MathF.Sin(k * MathF.Tau / 16));
                float h = t.GetHeight(p.X, p.Y);
                lo = MathF.Min(lo, h);
                hi = MathF.Max(hi, h);
            }
            if (lo < t.WaterLevel + 0.5f) continue;
            bool deposit = false;
            foreach (var d in t.Deposits) deposit |= Vector2.Distance(d.Pos, c) < reach + 3f;
            if (deposit) continue;
            float score = hi - lo + 0.002f * (dx * dx + dz * dz) / 64f;
            if (score < bestScore) { bestScore = score; best = c; }
        }
        return best;
    }

    // ------------------------------------------------------------------ per session

    /// <summary>The clip times to shoot; without <c>--studio-clip</c> one shot per view and no clip.</summary>
    private static (string Clip, float[] Times) Times() => ClipCli == null ? ("", [0]) : Rendering.Cad.CadDebug.ParseTimes(ClipCli);

    private readonly View[] _views;
    private readonly (string Clip, float[] Times) _clip = Times();
    private int _saved;
    private int Shots => _views.Length * _clip.Times.Length;
    private readonly Vector3 _focus;
    private readonly float _defaultDist, _heading;
    private readonly string _out;
    private readonly List<Image> _shots = new();
    private int _frame;
    private bool _done;

    public ModelStudio(BlueprintDb db, GameConfig cfg, Terrain terrain, string outPath)
    {
        var bp = db[db.IndexOf(BlueprintId(cfg.Scene!))];
        var c = cfg.SceneCamera ?? new Vector3(terrain.Width * 0.5f, terrain.Height * 0.5f, 20f);
        _focus = new Vector3(c.X, terrain.GetHeight(c.X, c.Y) + 0.4f * bp.Visual.Size.Y, c.Y);
        _defaultDist = c.Z;
        _heading = UnitHeading();
        _views = ParseViews(ViewsCli);
        _out = outPath;
    }

    /// <summary>Start of a frame: aims the camera at this frame's view. Returns false: no input, no HUD.</summary>
    public bool Frame(RtsCamera cam)
    {
        _frame++;
        int shot = Math.Clamp((_frame - Warmup - 1) / Step, 0, Shots - 1);
        var v = _views[shot / _clip.Times.Length];
        if (_clip.Clip.Length > 0) Rendering.Cad.CadDebug.Clip = new(_clip.Clip, _clip.Times[shot % _clip.Times.Length]);
        cam.PitchOverride = v.PitchDeg * MathF.PI / 180f;
        var aim = _focus + new Vector3(MathF.Cos(_heading) * v.Fwd, v.Up, MathF.Sin(_heading) * v.Fwd);
        cam.LookAtPoint(aim, v.Dist > 0 ? v.Dist : _defaultDist, _heading - v.YawDeg * MathF.PI / 180f);
        return false;
    }

    /// <summary>End of a frame (the back buffer is complete): saves the view of this frame when it is due.</summary>
    public void AfterFrame()
    {
        int rel = _frame - Warmup;
        if (rel <= 0 || rel % Step != 0) return;
        int k = rel / Step - 1;
        if (_done || k != _saved || k >= Shots) return;
        Rlgl.DrawRenderBatchActive(); // 2D drawn over the scene (--cad-joints) still waits in raylib's batch: a read of the pixels does not flush it
        var img = Raylib.LoadImageFromScreen();
        Raylib.ExportImage(img, Numbered((k + 1).ToString()));
        _saved++;
        if (Shots > SheetShots) Raylib.UnloadImage(img); // a frame sequence: too many images for one sheet
        else _shots.Add(img);
        if (_shots.Count == Shots) WriteSheet();
    }

    private string Numbered(string suffix)
    {
        string dir = Path.GetDirectoryName(_out) ?? ".", name = Path.GetFileNameWithoutExtension(_out);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, $"{name}_{suffix}.png");
    }

    private void WriteSheet()
    {
        int n = _shots.Count, cols = Math.Min(3, n), rows = (n + cols - 1) / cols;
        int tw = _shots[0].Width / (n > 1 ? 2 : 1), th = _shots[0].Height / (n > 1 ? 2 : 1);
        var sheet = Raylib.GenImageColor(cols * tw, rows * th, new Color(24, 26, 30, 255));
        for (int k = 0; k < n; k++)
        {
            var tile = Raylib.ImageCopy(_shots[k]);
            Raylib.ImageResize(ref tile, tw, th);
            Raylib.ImageDraw(ref sheet, tile, new Rectangle(0, 0, tw, th), new Rectangle((k % cols) * tw, (k / cols) * th, tw, th), Color.White);
            Raylib.UnloadImage(tile);
        }
        string path = Numbered("sheet");
        Raylib.ExportImage(sheet, path);
        Raylib.UnloadImage(sheet);
        foreach (var s in _shots) Raylib.UnloadImage(s);
        _shots.Clear();
        _done = true;
        Console.WriteLine($"studio: {n} shots + sheet saved: {path}");
    }
}
