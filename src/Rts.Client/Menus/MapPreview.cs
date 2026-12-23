using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Client.UI;
using Rts.Sim.Map;

namespace Rts.Client.Menus;

/// <summary>
/// Live map thumbnail for the skirmish setup: the map is generated on a worker thread whenever the settings
/// change (latest request wins), baked into a shaded color image there, and uploaded as a texture on the main
/// thread. Draws start positions (numbered, in player colors) and deposits on top.
/// </summary>
public sealed class MapPreview : IDisposable
{
    private Task<(Terrain t, Colour[] px, int res)>? _task;
    private string _taskKey = "";
    private MapGenSettings? _pending;
    private string _pendingKey = "";
    private string _shownKey = "";
    private Texture2D _tex;
    private bool _hasTex;
    private double _taskStart;

    public Terrain? Terrain { get; private set; }
    public double LastGenMs { get; private set; }
    public bool Busy => _task != null || _pending != null || _pendingFile != null;

    private static string Key(MapGenSettings s, Biome biome) => $"{s.Size}|{s.Players}|{s.Seed}|{s.Preset}|{s.WaterAmount:F3}|{biome}";

    /// <summary>Asks for a preview of these settings (no-op if already shown or being generated), in the colours of
    /// <paramref name="biome"/> (8b-3, the in-game minimap palette).</summary>
    public void Request(MapGenSettings s, Biome biome = Biome.Temperate)
    {
        string k = Key(s, biome);
        if (k == _shownKey && _task == null) return;
        if (k == _taskKey || k == _pendingKey) return;
        _pending = s;
        _pendingFile = null;
        _pendingKey = k;
        _pendingBiome = biome;
    }

    private string? _pendingFile;
    private int _pendingPlayers;
    private Biome _pendingBiome;

    /// <summary>(8b-2) Asks for a preview of a map file (data/maps id), loaded on a worker like a generated map.</summary>
    public void RequestFile(string id, int players, Biome biome = Biome.Temperate)
    {
        string k = "file:" + id + "|" + players + "|" + biome;
        _pendingPlayers = players;
        if (k == _shownKey && _task == null) return;
        if (k == _taskKey || k == _pendingKey) return;
        _pending = null;
        _pendingFile = id;
        _pendingKey = k;
        _pendingBiome = biome;
    }

    /// <summary>Call once per frame on the main thread.</summary>
    public void Update()
    {
        FrameClock.Await(_task);
        if (_task is { IsCompleted: true })
        {
            if (_task.IsCompletedSuccessfully)
            {
                var (t, px, res) = _task.Result;
                Upload(px, res);
                Terrain = t;
                _shownKey = _taskKey;
                LastGenMs = (FrameClock.Time - _taskStart) * 1000;
            }
            else Console.Error.WriteLine("Map preview failed: " + _task.Exception?.GetBaseException().Message);
            _task = null;
            _taskKey = "";
        }
        if (_task == null && (_pending != null || _pendingFile != null))
        {
            var s = _pending;
            var file = _pendingFile;
            int players = _pendingPlayers;
            var biome = _pendingBiome;
            _pendingFile = null;
            _taskKey = _pendingKey;
            _pending = null;
            _pendingKey = "";
            _taskStart = FrameClock.Time;
            _task = Task.Run(() =>
            {
                var t = file != null ? GameStarts(MapFileCache.Get(file), players) : MapGenerator.Generate(s!);
                int res = Math.Min(t.Width, 512);
                return (t, Bake(t, res, biome), res);
            });
        }
    }

    /// <summary>The file's terrain with the starts a game of <paramref name="players"/> uses first (army order, as
    /// <see cref="MapFile.TerrainFor"/>), then the unused ones (drawn as empty slots).</summary>
    private static Terrain GameStarts(MapFile f, int players)
    {
        var all = f.Terrain.StartPositions;
        if (players >= all.Length || players < 1) return f.Terrain;
        var used = MapFile.SpreadStarts(all, players);
        var order = used.Concat(Enumerable.Range(0, all.Length).Except(used)).Select(i => all[i]).ToArray();
        return new Terrain(f.Terrain.Width, f.Terrain.Height, f.Terrain.Heights, f.Terrain.WaterLevel, f.Terrain.Deposits, order, f.Terrain.Seed);
    }

    private void Upload(Colour[] px, int res)
    {
        if (_hasTex && _tex.Width != res)
        {
            Raylib.UnloadTexture(_tex);
            _hasTex = false;
        }
        if (!_hasTex)
        {
            var img = RaylibTypes.GenImageColor(res, res, Colour.Black);
            _tex = Raylib.LoadTextureFromImage(img);
            Raylib.UnloadImage(img);
            Raylib.SetTextureFilter(_tex, TextureFilter.Bilinear);
            _hasTex = true;
        }
        Raylib.UpdateTexture(_tex, px);
    }

    /// <summary>Hill-shaded color image of the terrain (same palette as the in-game minimap, per biome).</summary>
    public static Colour[] Bake(Terrain t, int res, Biome biome = Biome.Temperate)
    {
        var pal = Rendering.BiomePalettes.Minimap(biome); // (8b-3)
        var px = new Colour[res * res];
        var sun = Vector3.Normalize(new Vector3(-0.5f, 0.75f, -0.45f));
        float maxH = 1;
        foreach (var v in t.Heights) maxH = MathF.Max(maxH, v - t.WaterLevel);
        float step = t.Width / (float)res;
        Parallel.For(0, res, z =>
        {
            for (int x = 0; x < res; x++)
            {
                float wx = (x + 0.5f) * step, wz = (z + 0.5f) * step;
                float y = t.GetHeight(wx, wz);
                var n = t.GetNormal(wx, wz);
                Vector3 c;
                float rel = y - t.WaterLevel;
                if (rel < 0)
                {
                    float depth = Math.Clamp(-rel / 8f, 0, 1);
                    c = Vector3.Lerp(pal.WaterShallow, pal.WaterDeep, depth);
                }
                else
                {
                    float k = Math.Clamp(rel / maxH, 0, 1);
                    c = rel < 1.0f ? pal.Shore : Vector3.Lerp(pal.Low, pal.High, k);
                    float slope = 1f - n.Y;
                    c = Vector3.Lerp(c, pal.Slope, Math.Clamp((slope - 0.12f) * 4f, 0, 1));
                    c *= 0.55f + 0.6f * MathF.Max(0, Vector3.Dot(n, sun));
                }
                px[z * res + x] = new Colour((byte)Math.Clamp(c.X * 255, 0, 255), (byte)Math.Clamp(c.Y * 255, 0, 255), (byte)Math.Clamp(c.Z * 255, 0, 255), (byte)255);
            }
        });
        return px;
    }

    /// <summary>Draws the thumbnail into r (square), with start markers in the given colors.</summary>
    public void Draw(RectF r, IReadOnlyList<Colour> startColors)
    {
        Draw2D.RectangleRec(Ui.Inset(r, -1), Colour.Black);
        if (_hasTex) RaylibTypes.DrawTexturePro(_tex, new RectF(0, 0, _tex.Width, _tex.Height), r, Vector2.Zero, 0, Colour.White);
        else Draw2D.RectangleRec(r, new Colour(20, 26, 34, 255));
        var t = Terrain;
        if (t != null && _hasTex)
        {
            float k = r.Width / t.Width;
            foreach (var d in t.Deposits)
            {
                var p = new Vector2(r.X + d.Pos.X * k, r.Y + d.Pos.Y * k);
                var c = d.Type == DepositType.Mass ? new Colour(140, 255, 120, 255) : new Colour(255, 205, 70, 255);
                float s = MathF.Max(2f, Ui.P(d.Type == DepositType.Mass ? 2f : 3f));
                Draw2D.RectangleRec(new RectF(p.X - s * 0.5f, p.Y - s * 0.5f, s, s), c);
            }
            for (int i = 0; i < t.StartPositions.Length; i++)
            {
                var sp = t.StartPositions[i];
                var p = new Vector2(r.X + sp.X * k, r.Y + sp.Y * k);
                float rad = Ui.P(9);
                var col = i < startColors.Count ? startColors[i] : Colour.White;
                Draw2D.CircleV(p, rad + 2, new Colour(0, 0, 0, 200));
                Draw2D.CircleV(p, rad, col);
                Draw2D.CircleLinesV(p, rad, Colour.White);
                string s = (i + 1).ToString();
                int fs = Ui.F(11);
                Ui.Text(s, p.X - Ui.Measure(s, fs, true) * 0.5f, p.Y - fs * 0.5f - 1, fs, Colour.White, true);
            }
        }
        if (Busy)
        {
            MenuUi.Spinner(new Vector2(r.X + r.Width - Ui.P(18), r.Y + Ui.P(18)), Ui.P(8), Colour.White);
        }
        Draw2D.RectangleLinesEx(Ui.Inset(r, -1), 1, Ui.PanelBorder);
    }

    public void Dispose()
    {
        if (_hasTex) Raylib.UnloadTexture(_tex);
        _hasTex = false;
    }
}
