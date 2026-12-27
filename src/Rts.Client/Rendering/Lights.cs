using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>
/// (V7) Dynamic point lights of explosions, muzzle flashes, glowing projectiles, burning wrecks / trees / damaged units
/// and nukes. Effects add <b>timed</b> lights (<see cref="Add"/>: they fade with <see cref="LightGrid.Fade"/>, in game
/// time) or <b>frame</b> lights (<see cref="AddFrame"/>: valid for one frame, re-added each frame by their source). The
/// first <see cref="Atmosphere.Apply"/> of a frame (stamp = <see cref="ShadowMap.Frame"/>, bumped by the terrain draw)
/// selects the <see cref="LightGrid.MaxLights"/> strongest touching the view, bins them into the grid (<see cref="LightGrid.Bin"/>) and
/// uploads two float textures (raw GL like <see cref="Materials.SkyLightGpu"/>): <c>lightData</c> 256 × 2 RGBA32F
/// (row 0 = position + radius, row 1 = colour) on slot 16 and <c>lightIndex</c> RGBA32F (<see cref="LightGrid.PerCell"/> light indices per
/// cell, one row of cells per texture row, -1 = none) on slot 17, read by the <c>lights</c> chunk (<see cref="Shaders.LightsFs"/>). The slots must be free
/// in every shader that has the chunk: until R1 they were 12 and 13, which the ground's strata bind afterwards, so the
/// ground was never lit (<c>LightSlotTests</c>). Lights added while
/// effects draw (after the terrain) light the next frame: one frame late, invisible at these lifetimes.
/// Switch: <see cref="On"/> = CLI <c>--lights on|off</c> or the preset (Medium and up); off = <c>lightsOn</c> 0, the
/// shaders add nothing (Low draws as before V7).
/// </summary>
public static unsafe class Lights
{
    public const int DataSlot = 16, IndexSlot = 17;
    public const int MaxTimed = 2048, MaxFrame = 2048;
    /// <summary>The graphics preset's value (<see cref="Menus.GraphicsSettings"/>); the CLI wins.</summary>
    public static bool Preset = true;
    public static bool? Cli;
    public static bool On => Cli ?? Preset;
    /// <summary>Test/perf option <c>--light-stress N</c>: N extra flickering lights over the view every frame.</summary>
    public static int Stress;

    /// <summary>Preset rule: on from Medium (the frame pipeline's; <c>--postfx off</c> = off).</summary>
    public static bool PresetOn(int quality, string? postFxSpec = null) =>
        Materials.TerrainStrataRules.PresetLevel(quality, postFxSpec) >= 1;

    private struct Timed { public PointLight L; public float Age, Life; }
    private static readonly Timed[] _timed = new Timed[MaxTimed];
    private static int _timedCount;
    private static readonly PointLight[] _frame = new PointLight[MaxFrame];
    private static int _frameCount;
    private static readonly PointLight[] _cand = new PointLight[MaxTimed + MaxFrame];
    private static readonly float[] _keys = new float[MaxTimed + MaxFrame];
    private static readonly int[] _order = new int[MaxTimed + MaxFrame];
    private static readonly PointLight[] _sel = new PointLight[LightGrid.MaxLights];
    private static readonly float[] _data = new float[LightGrid.MaxLights * 2 * 4];
    private static readonly float[] _index = new float[LightGrid.Cells * LightGrid.Cells * LightGrid.PerCell];
    private static readonly float[] _scores = new float[LightGrid.Cells * LightGrid.Cells * LightGrid.PerCell];
    private static readonly byte[] _counts = new byte[LightGrid.Cells * LightGrid.Cells];
    private static int _builtFrame = -1, _selCount;
    private static Vector4 _grid;
    private static uint _stressSeed = 12345;

    /// <summary>Lights selected for the current frame (perf log, tests of the hookup).</summary>
    public static int ActiveCount => _selCount;
    private static int _dropped;
    private static Vector2 _min, _max;
    /// <summary>The line after an automated screenshot: how many lights the grid had to leave out of full cells, and how
    /// large a step of brightness that leaves on the ground between two cells (<see cref="LightGrid.BorderSteps"/>).</summary>
    public static string GridInfo()
    {
        if (!On || _selCount == 0) return "lights: none";
        var (largest, mean, full) = LightGrid.BorderSteps(_sel.AsSpan(0, _selCount), _min, _max, LightGrid.Cells, LightGrid.PerCell,
            _index, _counts, (x, z) => Terrain?.GetHeight(x, z) ?? 0f);
        return FormattableString.Invariant($"lights: {_selCount} in view, {full} full cells, {_dropped} left out, step across a cell border: largest {largest:F3}, mean {mean:F4}");
    }
    /// <summary>Map rectangle the grid is clamped to (set by the effects renderer from the terrain; on Vulkan by the scene).</summary>
    public static Vector2 MapSize = new(4096, 4096);

    /// <summary>Forgets every light (new session, replay seek).</summary>
    public static void Clear() { _timedCount = 0; _frameCount = 0; _selCount = 0; }

    /// <summary>A light that fades over <paramref name="life"/> seconds of game time.</summary>
    public static void Add(Vector3 pos, float radius, Vector3 color, float life)
    {
        if (!On || _timedCount >= MaxTimed || life <= 0) return;
        _timed[_timedCount++] = new Timed { L = new PointLight(pos, radius, color), Life = life };
    }

    /// <summary>A light for the next built frame only (its source re-adds it every frame).</summary>
    public static void AddFrame(Vector3 pos, float radius, Vector3 color)
    {
        if (!On || _frameCount >= MaxFrame) return;
        _frame[_frameCount++] = new PointLight(pos, radius, color);
    }

    /// <summary>Ages the timed lights (game time: frozen while paused).</summary>
    public static void Update(float dt)
    {
        if (dt <= 0) return;
        for (int i = 0; i < _timedCount;)
        {
            ref var t = ref _timed[i];
            t.Age += dt;
            if (t.Age >= t.Life) { _timed[i] = _timed[--_timedCount]; continue; }
            i++;
        }
    }

    /// <summary>Binds the light textures and uniforms of a shader with the <c>lights</c> chunk (no-op for others).</summary>
    public static void Apply(ShaderProgram p)
    {
        int loc = p.Loc("lightsOn");
        if (loc < 0) return;
        if (_builtFrame != ShadowMap.Frame) Build();
        bool on = On && _selCount > 0 && _glOk;
        p.Set("lightsOn", on ? 1f : 0f);
        if (!on) return;
        p.Set("lightGrid", _grid);
        p.Set("lightData", DataSlot);
        p.Set("lightIndex", IndexSlot);
        Rlgl.ActiveTextureSlot(DataSlot);
        _bindTex(Tex2D, _dataTex);
        Rlgl.ActiveTextureSlot(IndexSlot);
        _bindTex(Tex2D, _indexTex);
        Rlgl.ActiveTextureSlot(0);
    }

    public const int DepthSlot = 14;
    /// <summary>Soft particles (the scene depth copy, ~0.4 ms at 1080p with 4x MSAA): the preset's value (High and up,
    /// <see cref="SoftPresetOn"/>); <c>--soft on|off</c> wins. Needs <see cref="On"/>.</summary>
    public static bool SoftPreset = true;
    public static bool? SoftCli;
    public static bool Soft => SoftCli ?? SoftPreset;
    public static bool SoftPresetOn(int quality, string? postFxSpec = null) =>
        Materials.TerrainStrataRules.PresetLevel(quality, postFxSpec) >= 2;
    private static uint _depthTex;
    private static int _depthFrame = -1;

    /// <summary>(V7) Soft particles: copies the scene depth once a frame, after the opaque geometry and the water and
    /// before the particles (<see cref="PostFx.CopyDepth"/>; nothing when the lights are off or the pipeline is).</summary>
    public static void CaptureDepth()
    {
        _depthTex = On && Soft && EnsureGl() ? PostFx.CopyDepth() : 0;
        _depthFrame = ShadowMap.Frame;
    }

    /// <summary>(V7) Lit smoke: the particle shaders' camera basis, sun direction, the switch <c>smokeLit</c>
    /// (= <see cref="On"/>; 0 = smoke drawn as before), the soft-edge depth copy and the light textures.</summary>
    public static void ApplyParticles(ShaderProgram sp, FrameView fv)
    {
        sp.Set("smokeLit", On ? 1f : 0f);
        bool soft = On && _depthTex != 0 && _depthFrame == ShadowMap.Frame;
        sp.Set("softOn", soft ? 1f : 0f);
        if (soft)
        {
            var (w, h) = PostFx.SceneSize;
            sp.Set("softParams", new Vector4(1f / w, 1f / h, (float)Rlgl.GetCullDistanceNear(), (float)Rlgl.GetCullDistanceFar()));
            sp.Set("sceneDepth", DepthSlot);
            Rlgl.ActiveTextureSlot(DepthSlot);
            _bindTex(Tex2D, _depthTex);
            Rlgl.ActiveTextureSlot(0);
        }
        if (!On) { sp.Set("lightsOn", 0f); return; }
        sp.Set("camRight", fv.CamRight);
        sp.Set("camUp", fv.CamUp);
        sp.Set("camPos", fv.CamPos);
        sp.Set("sunDir", Atmosphere.SunDir);
        Apply(sp);
    }

    private static void Build() { if (Choose()) Upload(); }

    /// <summary>(VK5) The lights of this frame for Vulkan's shaders (lights.glsl), after <see cref="FrameView"/> and <see cref="Atmosphere"/>
    /// of the same frame. False = none: then only the head of the block counts.</summary>
    public static bool Fill(ref ShaderData.Lights block)
    {
        block.CellsPerUnit = default;
        if (!Choose()) return false;
        (block.Corner, block.CellsPerUnit) = (_min, new Vector2(LightGrid.Cells) / (_max - _min));
        for (int i = 0; i < _selCount; i++) block.Rows[i] = new(new Vector4(_sel[i].Pos, _sel[i].Radius), new Vector4(_sel[i].Color, 0));
        _index.CopyTo(block.Cells);
        return true;
    }

    /// <summary>The strongest lights of the view in <c>_sel</c>, their grid in <c>_index</c>; false = no light.</summary>
    private static bool Choose()
    {
        _builtFrame = ShadowMap.Frame;
        _selCount = 0;
        if (!On) { _timedCount = 0; _frameCount = 0; return false; }
        var fv = FrameView.Current;
        float dist = Atmosphere.CameraDistance;
        var target = fv.CamPos + fv.CamForward * dist;
        var (min, max) = LightGrid.ViewBounds(fv.CamPos, fv.CornerRays(stackalloc Vector3[4]), target.Y - 12f, target.Y + 24f, dist * 3f + 150f,
            new Vector2(-40f), MapSize + new Vector2(40f));
        if (Stress > 0) AddStress(min, max);
        int frameLights = _frameCount;
        _frameCount = 0;
        int n = 0;
        for (int i = 0; i < _timedCount; i++)
        {
            ref var t = ref _timed[i];
            float f = LightGrid.Fade(t.Age, t.Life);
            if (f <= 0.01f) continue;
            _cand[n++] = t.L with { Color = t.L.Color * f, Radius = t.L.Radius * (0.6f + 0.4f * f) };
        }
        for (int i = 0; i < frameLights; i++) _cand[n++] = _frame[i];
        _selCount = LightGrid.Select(_cand.AsSpan(0, n), min, max, _sel, _keys, _order);
        if (_selCount == 0) return false;
        (_min, _max) = (min, max);
        _dropped = LightGrid.Bin(_sel.AsSpan(0, _selCount), min, max, LightGrid.Cells, LightGrid.PerCell, _index, _counts, _scores);
        return true;
    }

    private static void Upload()
    {
        for (int i = 0; i < _selCount; i++)
        {
            ref var l = ref _sel[i];
            int o = i * 4, o2 = (LightGrid.MaxLights + i) * 4;
            _data[o] = l.Pos.X; _data[o + 1] = l.Pos.Y; _data[o + 2] = l.Pos.Z; _data[o + 3] = l.Radius;
            _data[o2] = l.Color.X; _data[o2 + 1] = l.Color.Y; _data[o2 + 2] = l.Color.Z; _data[o2 + 3] = 0f;
        }
        var size = _max - _min;
        _grid = new Vector4(_min.X, _min.Y, LightGrid.Cells / size.X, LightGrid.Cells / size.Y);
        if (!EnsureGl()) return;
        fixed (float* d = _data) Tex(ref _dataTex, DataSlot, LightGrid.MaxLights, 2, d);
        fixed (float* d = _index) Tex(ref _indexTex, IndexSlot, LightGrid.Cells * LightGrid.PerCell / 4, LightGrid.Cells, d);
    }

    private static void AddStress(Vector2 min, Vector2 max)
    {
        // Lights spread over the view (perf check of the 256-light budget): positions fixed per run, flicker per frame.
        var size = max - min;
        for (int i = 0; i < Stress && _frameCount < MaxFrame; i++)
        {
            float hx = Hash((uint)i * 2 + 1), hz = Hash((uint)i * 2 + 2);
            float fl = 0.6f + 0.4f * Hash(_stressSeed++);
            var pos = new Vector3(min.X + hx * size.X, 0, min.Y + hz * size.Y);
            pos.Y = (Terrain?.GetHeight(pos.X, pos.Z) ?? 0f) + 2f;
            _frame[_frameCount++] = new PointLight(pos, 10f + 8f * Hash((uint)i + 777), new Vector3(1f, 0.6f, 0.3f) * (1.5f * fl));
        }
    }

    private static float Hash(uint x)
    {
        x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
        return (x & 0xFFFFFF) / 16777216f;
    }

    /// <summary>Terrain of the session (ground height of the stress lights).</summary>
    public static Rts.Sim.Map.Terrain? Terrain;

    // ------------------------------------------------------------------ raw GL (raylib's glad pointers)

    private const uint Tex2D = 0x0DE1;
    private static uint _dataTex, _indexTex;
    private static bool _glTried, _glOk;
    private static delegate* unmanaged<int, uint*, void> _genTex;
    private static delegate* unmanaged<uint, uint, void> _bindTex;
    private static delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> _texImage2D;
    private static delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> _texSubImage2D;
    private static delegate* unmanaged<uint, uint, int, void> _texParam;

    /// <summary>Loads the few GL entry points (raylib's glad table) once; false = unavailable (no lights drawn).</summary>
    private static bool EnsureGl()
    {
        if (!_glTried)
        {
            _glTried = true;
            if (NativeLibrary.TryLoad("raylib", typeof(Raylib).Assembly, null, out var lib))
            {
                nint Fn(string name) => NativeLibrary.TryGetExport(lib, "glad_" + name, out var v) ? *(nint*)v : 0;
                nint[] f = [Fn("glGenTextures"), Fn("glBindTexture"), Fn("glTexImage2D"), Fn("glTexSubImage2D"), Fn("glTexParameteri")];
                if (Array.IndexOf(f, (nint)0) < 0)
                {
                    _genTex = (delegate* unmanaged<int, uint*, void>)f[0];
                    _bindTex = (delegate* unmanaged<uint, uint, void>)f[1];
                    _texImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)f[2];
                    _texSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)f[3];
                    _texParam = (delegate* unmanaged<uint, uint, int, void>)f[4];
                    _glOk = true;
                }
            }
        }
        return _glOk;
    }

    private static void Tex(ref uint tex, int slot, int w, int h, float* data)
    {
        const uint Rgba = 0x1908, Float = 0x1406;
        Rlgl.ActiveTextureSlot(slot);
        if (tex == 0)
        {
            uint id;
            _genTex(1, &id);
            tex = id;
            _bindTex(Tex2D, tex);
            _texImage2D(Tex2D, 0, 0x8814 /* RGBA32F */, w, h, 0, Rgba, Float, data);
            _texParam(Tex2D, 0x2801, 0x2600); // MIN_FILTER = NEAREST
            _texParam(Tex2D, 0x2800, 0x2600); // MAG_FILTER = NEAREST
            _texParam(Tex2D, 0x2802, 0x812F); // WRAP_S = CLAMP_TO_EDGE
            _texParam(Tex2D, 0x2803, 0x812F);
        }
        else
        {
            _bindTex(Tex2D, tex);
            _texSubImage2D(Tex2D, 0, 0, 0, w, h, Rgba, Float, data);
        }
        _bindTex(Tex2D, 0);
        Rlgl.ActiveTextureSlot(0);
    }
}
