using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Gpu;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// Client side of the fog of war (sim: <c>Rts.Sim/Intel</c>). The sim filters snapshots for the local army
/// (<see cref="Rts.Sim.SimRunner.ViewArmy"/>): unseen enemies, their shots and effects are simply absent, radar contacts
/// come as <see cref="SimSnapshot.Blips"/> and last-seen structures as <see cref="SimSnapshot.Ghosts"/>.
/// This class:
/// <list type="bullet">
/// <item>uploads the explored/vision grid (E4: the fog copy of the client's <see cref="SnapshotMirror"/>, changed
/// strips only) into two R8 textures (previous and current
/// tick, bilinear) that world shaders sample through <see cref="Shaders.FogOfWarFs"/> (blended by the interpolation
/// alpha, so fog edges move smoothly): unexplored = dark, explored = dim/desaturated, in vision = normal;</item>
/// <item>draws radar blips as generic army-colored contacts (screen space, every zoom level);</item>
/// <item>draws the fog, ghosts and blips on the minimap;</item>
/// <item>F7 / <c>--nofog</c>: reveal everything (the runner stops filtering, ViewArmy = -1).</item>
/// </list>
/// </summary>
public sealed class FogRenderer : IDisposable
{
    public const int TexSlotPrev = 5, TexSlotCur = 6;
    private const float TickSeconds = 1f / SimWorld.TicksPerSecond;

    private readonly GameContext _ctx;
    private Texture2D _prev, _cur;
    private TextureHandle _before, _now; // (VK5) the same two on Vulkan
    private int _cols, _rows;
    private float _cell = 1;
    private int _tick = int.MinValue, _fogVersion = int.MinValue;
    private FogDirtyRows _dirtyPrev = new(), _dirtyCur = new();
    private readonly List<(int X, int Y, int W, int H)> _rects = new();
    private byte[] _strip = [];
    private bool _hasFog;
    private float _alpha = 1;
    private ShaderProgram? _minimapShader;

    /// <summary>(E4) Fog cells uploaded as strips so far (diagnostics; a whole-grid upload is not counted).</summary>
    public long UploadedCells { get; private set; }
    /// <summary>Fog of war on (false = reveal all, debug key F7 / CLI --nofog).</summary>
    public bool Enabled { get; private set; }
    /// <summary>The current frame has fog data (enabled and the snapshot is filtered).</summary>
    public bool Active => Enabled && _hasFog;

    public static FogRenderer? Current { get; private set; }

    public FogRenderer(GameContext ctx, bool enabled)
    {
        _ctx = ctx;
        Current = this;
        SetEnabled(enabled);
    }

    /// <summary>Shows a game through the eyes of an army from its first snapshot on; before anyone has taken one. The runner's own first one is
    /// unfiltered, and what is remembered from it (the arriving commanders, <see cref="DeathAnimator"/>) told where the enemy stands.</summary>
    public static void FilterFromTheStart(Rts.Sim.SimRunner runner, Rts.Sim.Simulation sim, int army)
    {
        runner.ViewArmy = army;
        runner.ReplaceSimulation(sim);
    }

    public void SetEnabled(bool on)
    {
        Enabled = on;
        _ctx.Runner.ViewArmy = on ? _ctx.LocalArmy : -1;
        _tick = int.MinValue; // re-upload both textures when data comes back
    }

    /// <summary>Call once per frame after the interpolator update (keys = false while a menu overlay is open).
    /// (E4) Reads the fog copy of <see cref="SnapshotInterpolator.Mirror"/>; each texture tracks where it is stale
    /// (<see cref="FogDirtyRows"/>) and only those strips are uploaded.</summary>
    public void Update(SnapshotInterpolator interp, bool keys = true)
    {
        if (keys && Input.Hotkeys.Fog.Pressed()) SetEnabled(!Enabled);
        var cur = interp.Current;
        var m = interp.Mirror;
        _alpha = interp.Alpha;
        _hasFog = m.HasFog && m.FogCols > 0 && m.Fog.Length >= m.FogCols * m.FogRows;
        if (!_hasFog || !Enabled) return;

        if (m.FogCols != _cols || m.FogRows != _rows)
        {
            Unload();
            _cols = m.FogCols;
            _rows = m.FogRows;
            if (Gfx.Vulkan) (_before, _now) = (CreateVulkan("fog of war, one"), CreateVulkan("fog of war, other"));
            else (_prev, _cur) = (Create(_cols, _rows), Create(_cols, _rows));
            _tick = int.MinValue;
        }
        _cell = m.FogCellSize;
        _dirtyPrev.Resize(_cols, _rows);
        _dirtyCur.Resize(_cols, _rows);
        if (m.FogVersion != _fogVersion)
        {
            if (m.FogVersion == _fogVersion + 1 && !m.FogReplaced)
                foreach (var r in m.FogChanged) { _dirtyPrev.Mark(r); _dirtyCur.Mark(r); }
            else { _dirtyPrev.MarkAll(); _dirtyCur.MarkAll(); }
            _fogVersion = m.FogVersion;
        }
        if (_tick == int.MinValue) { _dirtyPrev.MarkAll(); _dirtyCur.MarkAll(); Upload(_prev, _before, _dirtyPrev, m); }
        else if (cur.Tick != _tick)
        {
            // The old current texture becomes the previous one (it keeps its stale strips for later).
            (_prev, _cur) = (_cur, _prev);
            (_before, _now) = (_now, _before);
            (_dirtyPrev, _dirtyCur) = (_dirtyCur, _dirtyPrev);
        }
        _tick = cur.Tick;
        if (_dirtyCur.Any) Upload(_cur, _now, _dirtyCur, m);
    }

    private void Upload(Texture2D tex, TextureHandle onVulkan, FogDirtyRows dirty, SnapshotMirror m)
    {
        dirty.Take(_rects);
        foreach (var (x, y, w, h) in _rects)
        {
            if (w == _cols && h == _rows) 
            {
                if (Gfx.Vulkan) Gfx.Frame.Device.UploadTexture(onVulkan, m.Fog.AsSpan(0, w * h)); else Raylib.UpdateTexture(tex, m.Fog);
                continue;
            }
            if (_strip.Length < w * h) _strip = new byte[Math.Max(w * h, _strip.Length * 2)];
            for (int r = 0; r < h; r++) m.Fog.AsSpan((y + r) * _cols + x, w).CopyTo(_strip.AsSpan(r * w, w));
            if (Gfx.Vulkan) Gfx.Frame.Device.UploadTexture(onVulkan, _strip.AsSpan(0, w * h), x, y, w, h);
            else Raylib.UpdateTextureRec(tex, new RectF(x, y, w, h).Rl(), _strip);
            UploadedCells += w * h;
        }
    }

    private TextureHandle CreateVulkan(string name) => Gfx.Frame.Device.CreateTexture("map", name, _cols, _rows, GpuFormat.R8, GpuTextureUse.Sampled);

    /// <summary>(VK5) The number of the current grid in the shaders' table; 0 = no fog of war.</summary>
    public static uint VulkanFogNumber => Current is { Active: true } f && f._now != default ? Gfx.Frame.Device.NumberOf(f._now) : 0;

    /// <summary>(VK5) <see cref="Bind"/> on Vulkan: what fog.glsl reads. Without fog of war <paramref name="fog"/> stays as it is.</summary>
    public static void Fill(ref ShaderData.Fog fog)
    {
        if (VulkanFogNumber is var now and not 0 && Current is { } f)
            (fog.Now, fog.Before, fog.Part, fog.GridsPerUnit) = (now, Gfx.Frame.Device.NumberOf(f._before), f._alpha, new Vector2(1f / (f._cols * f._cell), 1f / (f._rows * f._cell)));
    }

    private static unsafe Texture2D Create(int w, int h)
    {
        var data = new byte[w * h];
        Texture2D t;
        fixed (byte* p = data)
        {
            var img = new Image { Data = p, Width = w, Height = h, Mipmaps = 1, Format = PixelFormat.UncompressedGrayscale };
            t = Raylib.LoadTextureFromImage(img);
        }
        Raylib.SetTextureFilter(t, TextureFilter.Bilinear);
        Raylib.SetTextureWrap(t, TextureWrap.Clamp);
        return t;
    }

    /// <summary>Binds the fog textures and uniforms of <see cref="Shaders.FogOfWarFs"/> (fogOn = 0 without fog).</summary>
    public static void Bind(ShaderProgram p)
    {
        var f = Current;
        bool on = f != null && f.Active && f._cur.Id != 0;
        if (on)
        {
            Rlgl.ActiveTextureSlot(TexSlotPrev);
            Rlgl.EnableTexture(f!._prev.Id);
            Rlgl.ActiveTextureSlot(TexSlotCur);
            Rlgl.EnableTexture(f._cur.Id);
            Rlgl.ActiveTextureSlot(0);
            p.Set("fogPrev", TexSlotPrev);
            p.Set("fogCur", TexSlotCur);
            p.Set("fogAlpha", f._alpha);
            p.Set("fogScale", new Vector2(1f / (f._cols * f._cell), 1f / (f._rows * f._cell)));
            p.Set("fogTexel", new Vector2(1f / f._cols, 1f / f._rows));
        }
        p.Set("fogOn", on ? 1f : 0f);
    }

    // ------------------------------------------------------------------ radar blips (3D view)

    /// <summary>Blip position interpolated like projectiles (one tick behind, along the velocity).</summary>
    public static Vector3 BlipPos(in BlipView b, float alpha) =>
        b.Pos - new Vector3(b.Vel.X, 0, b.Vel.Y) * (TickSeconds * (1f - alpha));

    private FlatTexture _blipTex;

    /// <summary>64x64 blip sprite: white ring + center dot on a soft dark halo (tinted with the army color).</summary>
    private FlatTexture BlipTexture()
    {
        if (_blipTex.Exists) return _blipTex;
        const int n = 64;
        var picture = new Picture(n, n);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = MathF.Sqrt((x - 31.5f) * (x - 31.5f) + (y - 31.5f) * (y - 31.5f));
            float ring = Math.Clamp(1f - MathF.Abs(d - 21f) / 3.2f, 0, 1);
            float dot = Math.Clamp(7.5f - d, 0, 1);
            float w = MathF.Max(ring, dot);
            float halo = Math.Clamp((30f - d) / 6f, 0, 1) * 0.45f;
            float a = w + halo * (1 - w);
            byte c = (byte)(a > 0 ? 255 * w / a : 0);
            picture[x, y] = new Colour(c, c, c, (byte)(255 * a));
        }
        return _blipTex = Draw2D.MakeTexture(picture);
    }

    private void DrawBlipSprite(Vector2 s, float size, Colour col)
    {
        var tex = BlipTexture();
        Draw2D.Texture(tex, tex.Whole, new RectF(s.X - size * 0.5f, s.Y - size * 0.5f, size, size), col);
    }

    /// <summary>Radar contacts: army-colored pulsing rings with a dot (no type information), constant screen size.
    /// One batched textured quad per blip (thousands are cheap).</summary>
    public void DrawBlips(SimSnapshot cur, float alpha)
    {
        if (cur.BlipCount == 0) return;
        var fv = FrameView.Current;
        float t = (float)FrameClock.Time;
        for (int k = 0; k < cur.BlipCount; k++)
        {
            ref var b = ref cur.Blips[k];
            if (!fv.WorldToScreen(BlipPos(b, alpha) + new Vector3(0, 0.6f, 0), out var s)) continue;
            if (s.X < -20 || s.Y < -20 || s.X > fv.ScreenW + 20 || s.Y > fv.ScreenH + 20) continue;
            var col = (uint)b.Army < (uint)_ctx.ArmyColors.Length ? _ctx.ArmyColors[b.Army] : Colour.Red;
            col = ColorUtil.Lerp(col, Colour.White, 0.2f);
            float pulse = 0.5f + 0.5f * MathF.Sin(t * 4f + b.Id * 1.7f);
            if ((uint)b.Bp < (uint)_ctx.Db.Count) { DrawIdentified(s, _ctx.Db[b.Bp], col, pulse); continue; } // (M7)
            DrawBlipSprite(s, 20f + pulse * 3f, ColorUtil.WithAlpha(col, 240));
            DrawBlipSprite(s, 28f + pulse * 12f, ColorUtil.WithAlpha(col, (byte)(90 * (1 - pulse))));
        }
    }

    /// <summary>(M7) An identified contact: the unit's role glyph and tech pips in the army colour inside a faint
    /// radar ring (still a blip: no health, no selection).</summary>
    private void DrawIdentified(Vector2 s, Rts.Sim.Data.UnitBlueprint bp, Colour col, float pulse)
    {
        DrawBlipSprite(s, 30f + pulse * 6f, ColorUtil.WithAlpha(col, (byte)(70 + 50 * pulse)));
        UI.UnitIcons.DrawGlyph(s, 13f, bp, ColorUtil.WithAlpha(col, 235), new Colour(8, 10, 14, 220));
        for (int k = 0; k < bp.Tech && k < 4; k++)
            Draw2D.RectangleV(new Vector2(s.X - 1.5f + (k - (bp.Tech - 1) * 0.5f) * 5f, s.Y + 15f), new Vector2(3, 3), ColorUtil.WithAlpha(col, 235)); // under the glyph disc
    }

    // ------------------------------------------------------------------ minimap

    private const string MinimapVs = """
        #version 330
        in vec3 vertexPosition;
        in vec2 vertexTexCoord;
        in vec4 vertexColor;
        uniform mat4 mvp;
        out vec2 fragTexCoord;
        out vec4 fragColor;
        void main() {
            fragTexCoord = vertexTexCoord;
            fragColor = vertexColor;
            gl_Position = mvp * vec4(vertexPosition, 1.0);
        }
        """;

    private const string MinimapFs = """
        #version 330
        in vec2 fragTexCoord;
        in vec4 fragColor;
        uniform sampler2D texture0;
        out vec4 finalColor;
        void main() {
            float v = texture(texture0, fragTexCoord).r;
            float explored = smoothstep(0.0, 0.5, v);
            float vis = smoothstep(0.5, 1.0, v);
            float a = mix(mix(0.86, 0.5, explored), 0.0, vis);
            finalColor = vec4(0.015, 0.02, 0.035, a);
        }
        """;

    /// <summary>Darkens the minimap terrain: unexplored almost black, explored dimmed. Call after the terrain image.</summary>
    public void DrawMinimapFog(RectF m)
    {
        if (Gfx.Vulkan) { ((VulkanDraw2D)Draw2D.Backend).FogOfMinimap(VulkanFogNumber, m); return; }
        if (!Active || _cur.Id == 0) return;
        _minimapShader ??= new ShaderProgram(MinimapVs, MinimapFs);
        Raylib.BeginShaderMode(_minimapShader.Shader);
        RaylibTypes.DrawTexturePro(_cur, new RectF(0, 0, _cols, _rows), m, Vector2.Zero, 0, Colour.White);
        Raylib.EndShaderMode();
    }

    /// <summary>Ghost structures (dim outlined squares) and radar blips (rings) on the minimap.</summary>
    public void DrawMinimapContacts(RectF m, SimSnapshot snap, float dot)
    {
        var t = _ctx.Terrain;
        float k = m.Width / t.Width;
        for (int i = 0; i < snap.GhostCount; i++)
        {
            ref var g = ref snap.Ghosts[i];
            var bp = _ctx.Db[g.Bp];
            var p = new Vector2(m.X + g.Pos.X / t.Width * m.Width, m.Y + g.Pos.Z / t.Height * m.Height);
            float s = MathF.Max(dot + 1, MathF.Max(bp.FootprintX, bp.FootprintZ) * k);
            var col = ColorUtil.Scale(_ctx.ArmyColors[g.Army], 0.6f);
            Draw2D.RectangleV(p - new Vector2(s * 0.5f, s * 0.5f), new Vector2(s, s), ColorUtil.WithAlpha(col, 150));
            Draw2D.RectangleLinesEx(new RectF(p.X - s * 0.5f - 1, p.Y - s * 0.5f - 1, s + 2, s + 2), 1, new Colour(0, 0, 0, 160));
        }
        for (int i = 0; i < snap.BlipCount; i++)
        {
            ref var b = ref snap.Blips[i];
            var p = new Vector2(m.X + b.Pos.X / t.Width * m.Width, m.Y + b.Pos.Z / t.Height * m.Height);
            var col = (uint)b.Army < (uint)_ctx.ArmyColors.Length ? _ctx.ArmyColors[b.Army] : Colour.Red;
            DrawBlipSprite(p, dot * 2.6f + 4f, col);
        }
    }

    /// <summary>Demo: a powered T1 radar (+ power generator) in front of each army's start, so radar blips show up.</summary>
    public static void SpawnDemoRadars(Rts.Sim.Simulation sim)
    {
        var w = sim.World;
        int radar = w.Blueprints.IndexOf("uef_t1_radar"), pgen = w.Blueprints.IndexOf("uef_t1_power_generator");
        if (radar < 0 || pgen < 0) return;
        var center = new Vector2(w.Terrain.Width * 0.5f, w.Terrain.Height * 0.5f);
        for (int a = 0; a < w.Armies.Length; a++)
        {
            var sp = w.Terrain.StartPositions[a % w.Terrain.StartPositions.Length];
            var away = Vector2.Normalize(sp - center);
            var side = new Vector2(-away.Y, away.X);
            w.SpawnUnit(radar, a, w.Terrain.Clamp(sp - away * 55f + side * 14f, 4f), 0);
            w.SpawnUnit(pgen, a, w.Terrain.Clamp(sp - away * 55f + side * 18f, 4f), 0);
        }
    }

    private void Unload()
    {
        foreach (TextureHandle texture in (TextureHandle[])[_before, _now]) if (texture != default) Gfx.Frame.Device.Destroy(texture);
        (_before, _now) = (default, default);
        if (_prev.Id != 0) Raylib.UnloadTexture(_prev);
        if (_cur.Id != 0) Raylib.UnloadTexture(_cur);
        _prev = default;
        _cur = default;
    }

    public void Dispose()
    {
        Unload();
        if (_blipTex.Exists) Draw2D.Free(_blipTex);
        if (_minimapShader != null) Raylib.UnloadShader(_minimapShader.Shader);
        if (Current == this) Current = null;
    }
}
