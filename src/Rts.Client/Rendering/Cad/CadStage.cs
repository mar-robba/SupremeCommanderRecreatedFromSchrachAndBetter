using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Raylib_cs;
using Rts.Client.UI;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, G1) <c>--stage NAME|FOLDER|all</c>: any model folder shown moving, alone, outside a game: no sim, no map, no HUD
/// (rendering.md "CAD models", COMMANDS.md). <c>--screenshot</c> writes a contact sheet (one model: a tile per step of its
/// <see cref="StageProgram"/>; several: a tile per model), <c>--stage-video</c> a video, neither = a window. Pictures are made at
/// fixed time steps and twice the size, so a run repeats to the pixel.
/// </summary>
public sealed class CadStage : IDisposable
{
    private const int SheetWidth = 1920, Super = 2;
    private static readonly Color Back = new(188, 193, 199, 255);
    private static readonly Vector3 Sun = Vector3.Normalize(new Vector3(0.55f, 1f, 0.25f));

    private readonly ShaderProgram _shader = new(StageShader.Vertex, StageShader.Fragment);
    private readonly InstancedMesh _ground = new(Raylib.GenMeshPlane(2, 2, 1, 1)), _flash = new(Raylib.GenMeshSphere(1, 10, 14));
    private readonly List<CadTip> _tips = [];
    private RenderTexture2D _big, _small;

    public static void Run(ClientOptions opt)
    {
        // the library copy is a folder of the stage alone: a game sees it only with --cad-dir
        string lab = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Rts.Sim.Data.DataPaths.FindDataRoot()))!, "cadlab");
        string? extra = CadAsset.ExtraRoot ?? (Directory.Exists(lab) ? lab : null);
        var models = Find(opt.Stage!, CadAsset.Root, extra);
        if (opt.StageVideo != null && models.Count != 1) throw new ArgumentException("--stage-video: one model at a time");
        if (opt.StageFps is < 1 or > 240) throw new ArgumentException("--stage-fps: 1 to 240");

        bool window = opt.ScreenshotPath == null && opt.StageVideo == null;
        Raylib.SetConfigFlags(window ? ConfigFlags.ResizableWindow | ConfigFlags.VSyncHint : ConfigFlags.HiddenWindow);
        Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
        Raylib.InitWindow(opt.Width, opt.Height, "RTS - stage");
        Raylib.SetExitKey(KeyboardKey.Null);
        try
        {
            using var stage = new CadStage();
            if (opt.ScreenshotPath != null) stage.Sheet(models, opt.ScreenshotPath, 1.0 / opt.StageFps);
            if (opt.StageVideo != null) stage.Video(models[0], opt.StageVideo, opt.StageFps, opt.Width & ~1, opt.Height & ~1);
            if (window) stage.Window(models);
        }
        finally { Raylib.CloseWindow(); }
    }

    /// <summary>The models an argument names: <c>all</c>, or a comma list of names (looked up in <paramref name="root"/>, then <paramref name="extra"/>) and folders.</summary>
    public static List<(string Name, string Dir)> Find(string arg, string root, string? extra)
    {
        if (arg == "all") return CadAsset.Names(root, extra).Select(n => (n, CadAsset.Dir(n, root, extra))).ToList();
        var found = new List<(string, string)>();
        foreach (string part in arg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string dir = part.Contains('/') || CadAsset.IsModelFolder(Path.GetFullPath(part)) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(part)) : CadAsset.Dir(part, root, extra);
            string name = Path.GetFileName(dir);
            if (!CadAsset.IsModelFolder(dir))
                throw new ArgumentException($"--stage: '{part}' is no model: {dir} needs {name}.glb and {name}.cinematica.txt (known: {string.Join(", ", CadAsset.Names(root, extra))})");
            found.Add((name, dir));
        }
        return found.Count > 0 ? found : throw new ArgumentException("--stage: no model named");
    }

    // ------------------------------------------------------------------ outputs

    private void Sheet(List<(string Name, string Dir)> models, string path, double dt)
    {
        var tiles = new List<Image>();
        bool one = models.Count == 1;
        int cols = 0, w = 0, h = 0;
        void Size(int count)
        {
            cols = Math.Clamp((int)Math.Ceiling(Math.Sqrt(count * 1.2)), 1, 5);
            w = SheetWidth / cols & ~1;
            h = w * 3 / 4 & ~1;
        }
        foreach (var (name, dir) in models)
        {
            try
            {
                using var m = new StageModel(name, dir);
                Size(one ? m.Program.Steps.Length : models.Count);
                var steps = one ? Enumerable.Range(0, m.Program.Steps.Length) : [m.Program.Best];
                var sw = new Stopwatch();
                int frame = 0, shown = 0;
                foreach (int k in steps)
                {
                    var step = m.Program.Steps[k];
                    for (; ; frame++) { m.Player.To(frame * dt); if (frame * dt >= step.Show - 1e-9) break; }
                    sw.Start();
                    Picture(m, w, h, StageCamera.Toward(), 1, running: false, one ? $"{k + 1}  {step.Label}" : name, one ? name : step.Label);
                    tiles.Add(Read());
                    sw.Stop();
                    shown++;
                }
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"stage: {name}: {sw.Elapsed.TotalMilliseconds / shown:F1} ms a picture ({w * Super}x{h * Super}, read back), process {Environment.WorkingSet >> 20} MB"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException && !one)
            {
                Console.WriteLine($"stage: WARNING {name} cannot load, no tile: {e.Message}");
            }
            GC.Collect(); // a heavy model goes before the next comes
        }
        if (tiles.Count == 0) throw new IOException("stage: no model could be drawn");
        int rows = (tiles.Count + cols - 1) / cols;
        var sheet = Raylib.GenImageColor(cols * w, rows * h, Back);
        for (int k = 0; k < tiles.Count; k++)
        {
            Raylib.ImageDraw(ref sheet, tiles[k], new Rectangle(0, 0, w, h), new Rectangle(k % cols * w, k / cols * h, w, h), Color.White);
            Raylib.UnloadImage(tiles[k]);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        bool saved = Raylib.ExportImage(sheet, path);
        Raylib.UnloadImage(sheet);
        Console.WriteLine(saved ? $"stage: sheet of {tiles.Count} tiles saved: {path}" : throw new IOException($"stage: cannot write {path}"));
    }

    private unsafe void Video((string Name, string Dir) model, string path, int fps, int w, int h)
    {
        using var m = new StageModel(model.Name, model.Dir);
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var psi = new ProcessStartInfo("ffmpeg") { RedirectStandardInput = true, UseShellExecute = false };
        foreach (string a in VideoArguments(path, fps, w, h)) psi.ArgumentList.Add(a);
        Process ffmpeg;
        try { ffmpeg = Process.Start(psi)!; }
        catch (System.ComponentModel.Win32Exception e) { throw new IOException($"--stage-video needs ffmpeg: {e.Message}"); }
        using (ffmpeg)
        {
            int frames = (int)Math.Ceiling(m.Program.Duration * fps);
            var sw = Stopwatch.StartNew();
            try
            {
                using var pipe = ffmpeg.StandardInput.BaseStream;
                for (int i = 0; i < frames; i++)
                {
                    m.Player.To(i / (double)fps);
                    Picture(m, w, h, StageCamera.Toward(), 1, running: true, m.Program.Steps[m.Program.StepAt(m.Player.Time)].Label, m.Name);
                    var image = Raylib.LoadImageFromTexture(_small.Texture);
                    pipe.Write(new ReadOnlySpan<byte>(image.Data, w * h * 4));
                    Raylib.UnloadImage(image);
                }
            }
            catch (IOException) { } // ffmpeg stopped: its exit code says so below
            ffmpeg.WaitForExit();
            if (ffmpeg.ExitCode != 0) throw new IOException($"ffmpeg failed ({ffmpeg.ExitCode}) writing {path}");
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"stage: video of {frames} frames ({frames / (double)fps:F1} s) in {sw.Elapsed.TotalSeconds:F1} s saved: {path}"));
        }
    }

    /// <summary>ffmpeg's arguments, a list (no shell): raw frames on its input, bottom row first as OpenGL gives them.</summary>
    public static string[] VideoArguments(string path, int fps, int w, int h) =>
    [
        "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgb0", "-s", $"{w}x{h}", "-r", fps.ToString(CultureInfo.InvariantCulture), "-i", "-",
        "-vf", "vflip", "-an", "-c:v", "libx264", "-crf", "20", "-pix_fmt", "yuv420p", "-movflags", "+faststart", path,
    ];

    /// <summary>The window: the program in a loop; drag = orbit, wheel = zoom, left / right = model, up / down = step, space = pause, Esc = close.</summary>
    private void Window(List<(string Name, string Dir)> models)
    {
        const double dt = 1 / 60.0;
        int at = 0;
        float turn = StageCamera.FrontDegrees, up = StageCamera.UpDegrees, zoom = 1;
        bool paused = false, quit = false;
        while (!quit)
        {
            using var m = new StageModel(models[at].Name, models[at].Dir);
            double owed = 0;
            int frame = 0, go = 0;
            while (go == 0 && !(quit = Raylib.WindowShouldClose() || Raylib.IsKeyPressed(KeyboardKey.Escape)))
            {
                if (Raylib.IsKeyPressed(KeyboardKey.Space)) paused = !paused;
                if (models.Count > 1) go = (Raylib.IsKeyPressed(KeyboardKey.Right) ? 1 : 0) - (Raylib.IsKeyPressed(KeyboardKey.Left) ? 1 : 0);
                int jump = (Raylib.IsKeyPressed(KeyboardKey.Down) ? 1 : 0) - (Raylib.IsKeyPressed(KeyboardKey.Up) ? 1 : 0);
                int step = m.Program.StepAt(m.Player.Time), count = m.Program.Steps.Length;
                if (jump != 0) // the pose depends on what came before it: played again from the start
                {
                    double to = m.Program.Steps[(step + jump + count) % count].Start;
                    m.Restart();
                    for (frame = 0; frame * dt < to; frame++) m.Player.To(frame * dt);
                    m.Player.To(frame * dt);
                }
                owed = paused ? 0 : Math.Min(owed + Raylib.GetFrameTime(), 0.25);
                for (; owed >= dt; owed -= dt)
                {
                    if (++frame * dt >= m.Program.Duration) { frame = 0; m.Restart(); }
                    m.Player.To(frame * dt);
                }
                if (Raylib.IsMouseButtonDown(MouseButton.Left) || Raylib.IsMouseButtonDown(MouseButton.Right))
                {
                    var d = Raylib.GetMouseDelta();
                    turn -= d.X * 0.35f;
                    up = Math.Clamp(up + d.Y * 0.35f, 2, 88);
                }
                zoom = Math.Clamp(zoom * MathF.Pow(0.9f, Raylib.GetMouseWheelMove()), 0.15f, 6);
                int w = Math.Max(64, Raylib.GetScreenWidth()), h = Math.Max(64, Raylib.GetScreenHeight());
                step = m.Program.StepAt(m.Player.Time);
                Picture(m, w, h, StageCamera.Toward(turn, up), zoom, running: true, $"{step + 1}/{count}  {m.Program.Steps[step].Label}{(paused ? "  (paused)" : "")}",
                    $"{m.Name}  -  drag, wheel: camera   left / right: model   up / down: step   space: pause");
                Raylib.BeginDrawing();
                Raylib.DrawTexturePro(_small.Texture, new Rectangle(0, 0, w, -h), new Rectangle(0, 0, w, h), Vector2.Zero, 0, Color.White);
                Raylib.EndDrawing();
            }
            at = (at + go + models.Count) % models.Count;
        }
    }

    // ------------------------------------------------------------------ one picture

    /// <summary>The model as its player has it now, into <see cref="_small"/>, with a title and a second line under the grid's scale.</summary>
    private void Picture(StageModel m, int w, int h, Vector3 toward, float zoom, bool running, string title, string under)
    {
        if (_small.Texture.Width != w || _small.Texture.Height != h)
        {
            Unload();
            _big = Raylib.LoadRenderTexture(w * Super, h * Super);
            _small = Raylib.LoadRenderTexture(w, h);
            Raylib.SetTextureFilter(_big.Texture, TextureFilter.Bilinear); // read between four pixels = their mean
        }
        var p = m.Player;
        var at = new Vector3(p.Signals.Unit.M41, 0, p.Signals.Unit.M43);
        var (lo, hi) = m.Framing(running);
        var camera = StageCamera.Fit(lo + at, hi + at, toward, w / (float)h, zoom);
        float grid = StageCamera.GridStep(m.Length);

        Raylib.BeginTextureMode(_big);
        Raylib.ClearBackground(Back);
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableDepthTest();
        _shader.SetMatrix("uViewProj", Matrix4x4.Transpose(camera.ViewProjection));
        _shader.Set("uSun", Sun);
        _shader.Set("uEye", camera.Eye);
        _shader.Set("uFocus", at);
        _shader.Set("uBack", new Vector3(Back.R, Back.G, Back.B) / 255);
        _shader.Set("uLength", m.Length);
        _shader.Set("uGrid", grid);
        _shader.Set("uHealth", p.Signals.Health);
        Pass(1, () =>
        {
            _ground.Clear();
            _ground.Add(Matrix4x4.CreateScale(m.Length * 12) * Matrix4x4.CreateTranslation(at), default);
            _ground.Draw();
        });
        foreach (var c in m.Mesh.Chunks)
        {
            c.Mesh.Clear();
            c.Mesh.Add(p.Node(c.Node), default);
        }
        Rlgl.DisableBackfaceCulling();
        Pass(2, () => { foreach (var c in m.Mesh.Chunks) c.Mesh.Draw(); });
        Rlgl.EnableBackfaceCulling();
        Pass(0, () =>
        {
            foreach (var c in m.Mesh.Chunks) c.Mesh.Draw();
            Flashes(m);
        });
        Rlgl.DisableShader();
        Rlgl.DisableDepthTest();
        Raylib.EndTextureMode();

        Raylib.BeginTextureMode(_small);
        Raylib.DrawTexturePro(_big.Texture, new Rectangle(0, 0, w * Super, -h * Super), new Rectangle(0, 0, w, h), Vector2.Zero, 0, Color.White);
        int size = Math.Clamp(h / 18, 13, 30), small = Math.Max(11, size * 3 / 4);
        var ink = new Color(24, 28, 34, 255);
        Ui.Text(title, size * 0.6f, size * 0.4f, Fit(title, size, w - size * 1.2f, bold: true), ink, bold: true);
        Ui.Text(under, size * 0.6f, size * 1.6f, Fit(under, small, w - size * 1.2f), ink);
        Ui.Text(string.Create(CultureInfo.InvariantCulture, $"grid {grid:0.###} m"), size * 0.6f, h - small * 1.6f, small, ink);
        Raylib.EndShaderMode(); // Ui.Text leaves its own bound
        Raylib.EndTextureMode();
    }

    /// <summary>The largest text size up to <paramref name="size"/> that keeps a line inside the picture: a joint's name is its whole path.</summary>
    private static int Fit(string line, int size, float width, bool bold = false)
    {
        while (size > 9 && Ui.Measure(line, size, bold) > width) size--;
        return size;
    }

    private void Pass(int pass, Action draw)
    {
        _shader.Set("uPass", pass);
        _shader.Use();
        draw();
    }

    /// <summary>A bright ball at the mouth of each barrel that has just fired.</summary>
    private void Flashes(StageModel m)
    {
        var p = m.Player;
        _tips.Clear();
        _flash.Clear();
        m.Mesh.Muzzles.Record(p.World, p.Signals.Unit * Matrix4x4.CreateTranslation(0, p.Lift, 0), _tips);
        int first = 0;
        for (int w = 0; w < p.Signals.Aims.Length; w++)
        {
            int barrels = m.Mesh.Muzzles.Barrels(w);
            var shot = p.Signals.Aims[w].Shot;
            if (barrels > 0 && shot.Count > 0 && p.Time * 10 - shot.Tick is >= 0 and < 1.2)
                _flash.Add(Matrix4x4.CreateScale(m.Length * 0.018f) * Matrix4x4.CreateTranslation(_tips[first + shot.First % barrels].Pos), new Vector4(1, 0.86f, 0.42f, 1));
            first += barrels;
        }
        _flash.Draw();
    }

    private Image Read()
    {
        var image = Raylib.LoadImageFromTexture(_small.Texture);
        Raylib.ImageFlipVertical(ref image);
        Raylib.ImageFormat(ref image, PixelFormat.UncompressedR8G8B8); // text leaves alpha under 1 behind
        return image;
    }

    private void Unload()
    {
        if (_small.Id == 0) return;
        Raylib.UnloadRenderTexture(_big);
        Raylib.UnloadRenderTexture(_small);
    }

    public void Dispose()
    {
        Unload();
        _ground.Dispose();
        _flash.Dispose();
        Raylib.UnloadShader(_shader.Shader);
    }
}
