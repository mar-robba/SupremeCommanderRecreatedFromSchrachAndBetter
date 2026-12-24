using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.Rendering.Materials;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Map;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK5) The world on Vulkan, the half that belongs to one map: made and freed with the session. The ground has no meshes: one row per
/// corner of the map, one list of corner numbers per level that all pieces of 64 x 64 cells share (ground.vert), and a row per visible piece.
/// Levels and skirts by the rules of TerrainRenderer.Lod.cs, layers and masks from <see cref="TerrainStrataRules"/>.
/// </summary>
public sealed class SceneMap : IDisposable
{
    private const int Side = TerrainRenderer.ChunkSize, Across = Side + 1, Levels = 4;

    [StructLayout(LayoutKind.Sequential)]
    private record struct GroundCorner(float Height, uint Normal, uint Lit, float Open);

    [StructLayout(LayoutKind.Sequential)]
    private record struct GroundPiece(int X, int Z, int Level, float Drop);

    [InlineArray(16)]
    private struct LayerNumbers { private uint _first; }

    /// <summary>ground.glsl.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 144)]
    private struct Ground
    {
        public Vector2 MapSize;
        public float WaterLevel, Near;
        public Vector4 ShoreGlow;
        public LayerNumbers Layers;
        public uint Weights1, Weights2, Macro, Far, Smoothing, Repeating;
        public float Cliffs, OwnShadow, Time;
    }

    [StructLayout(LayoutKind.Sequential)]
    private record struct Deposit(Vector2 Place, uint Kind, uint Unused);

    private readonly record struct Piece(int X, int Z, float Drop, Vector3 Low, Vector3 High);

    private readonly GpuDevice _device;
    private readonly Terrain _terrain;
    private readonly BufferHandle _corners, _indices, _ground, _pieces, _deposits;
    private readonly List<TextureHandle> _textures = [];
    private readonly (int First, int Count)[] _levels = new (int, int)[Levels];
    private readonly Piece[] _all;
    private readonly GroundPiece[] _seen;
    private readonly (float Distance, int Piece, int Level)[] _order;
    private readonly int[] _drawn = new int[Levels];
    private Ground _now;

    public Terrain Terrain => _terrain;
    public Biome Biome { get; }
    /// <summary>(VK7) Trees and rocks, null = none (the menus' map). Freed with the map.</summary>
    public SceneProps? Props { get; init; }
    /// <summary>(VK7) The wrecks, null = none: they need the models of a game (<see cref="ScenePasses.LoadUnits"/>). Freed with the map.</summary>
    public SceneWrecks? Wrecks { get; set; }
    public float WaterLevel => _now.WaterLevel;
    /// <summary>What the biome's sky sends down, by direction.</summary>
    public SkyBands SkyLight { get; }
    /// <summary>Null on a dry map.</summary>
    public WaterMap? Water { get; }

    public SceneMap(GpuDevice device, Terrain terrain, Biome biome, SamplerHandle smooth, SamplerHandle repeating, bool deposits = true)
    {
        long start = Stopwatch.GetTimestamp();
        (_device, _terrain, Biome) = (device, terrain, biome);
        TerrainRenderer.ApplyBiome(biome);
        SkyLight = SceneSky.Light();
        _corners = Filled<GroundCorner>("ground corners", Corners(terrain));
        _indices = Filled<uint>("ground indices", Indices());
        _all = Pieces(terrain);
        DepositCount = deposits ? terrain.Deposits.Length : 0;
        _deposits = Filled<Deposit>("deposits", [.. terrain.Deposits.Select(d => new Deposit(d.Pos, d.Type == DepositType.Mass ? 0u : 1, 0)).DefaultIfEmpty()]);
        (_seen, _order) = (new GroundPiece[_all.Length], new (float, int, int)[_all.Length]);
        _pieces = device.CreateBuffer("map", "ground pieces", _all.Length * Unsafe.SizeOf<GroundPiece>());
        _ground = device.CreateBuffer("map", "ground", Unsafe.SizeOf<Ground>());
        _now = new Ground
        {
            MapSize = new Vector2(terrain.Width, terrain.Height), WaterLevel = TerrainRenderer.DebugWaterLevel ?? terrain.WaterLevel,
            ShoreGlow = new Vector4(BiomePalettes.For(biome).ShoreGlow, 0), Smoothing = device.NumberOf(smooth), Repeating = device.NumberOf(repeating),
        };
        Textures();
        Water = WaterMap.Of(device, terrain, biome, _now.WaterLevel, smooth);
        Console.WriteLine($"ground: {_all.Length} pieces, {_textures.Count} textures in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms");
    }

    private BufferHandle Filled<T>(string name, T[] rows) where T : unmanaged
    {
        BufferHandle buffer = _device.CreateBuffer("map", name, (long)rows.Length * Unsafe.SizeOf<T>());
        _device.Upload<T>(buffer, 0, rows);
        return buffer;
    }

    /// <summary>The ground of a corner is shaded by the mean over the cells of its level, so that a coarse level does not flicker.</summary>
    private static GroundCorner[] Corners(Terrain terrain)
    {
        int width = terrain.Width + 1, height = terrain.Height + 1;
        var open = TerrainRenderer.ComputeAo(terrain);
        var line = TerrainShadowBake.Bake(terrain.Heights, width, height, TerrainRenderer.SunDir);
        TerrainShadowBake.Blur(line, width, height);
        var lit = TerrainShadowBake.GroundLit(terrain.Heights, line);
        var rows = new GroundCorner[width * height];
        for (int z = 0; z < height; z++)
        for (int x = 0; x < width; x++)
        {
            Vector3 n = terrain.GetNormal(x, z);
            uint levels = 0;
            for (int level = 0; level < Levels; level++)
                levels |= (uint)Math.Clamp(TerrainShadowBake.BoxMean(lit, width, height, x, z, (1 << level) / 2) * 255 + 0.5f, 0, 255) << 8 * level;
            rows[z * width + x] = new(terrain.VertexHeight(x, z), Signed(n.X) | Signed(n.Z) << 16, levels, open[z * width + x] / 1.06f);
        }
        return rows;
    }

    private static uint Signed(float v) => (ushort)(short)MathF.Round(Math.Clamp(v, -1, 1) * 32767);

    /// <summary>Per level the cells, then four strips that hang from the edges.</summary>
    private uint[] Indices()
    {
        var list = new List<uint>();
        for (int level = 0; level < Levels; level++)
        {
            int first = list.Count, step = 1 << level;
            uint At(int x, int z, bool hanging = false) => (uint)(z * Across + x + (hanging ? Across * Across : 0));
            for (int z = 0; z < Side; z += step)
            for (int x = 0; x < Side; x += step)
                list.AddRange([At(x, z), At(x, z + step), At(x + step, z), At(x + step, z), At(x, z + step), At(x + step, z + step)]);
            for (int i = 0; i < Side; i += step)
                foreach (var (x0, z0, x1, z1) in ((int, int, int, int)[])[(0, i, 0, i + step), (Side, i, Side, i + step), (i, 0, i + step, 0), (i, Side, i + step, Side)])
                    list.AddRange([At(x0, z0), At(x0, z0, true), At(x1, z1), At(x1, z1), At(x0, z0, true), At(x1, z1, true)]);
            _levels[level] = (first, list.Count - first);
        }
        return [.. list];
    }

    private static Piece[] Pieces(Terrain t)
    {
        var all = new List<Piece>();
        for (int z = 0; z < t.Height; z += Side)
        for (int x = 0; x < t.Width; x += Side)
        {
            int w = Math.Min(Side, t.Width - x), h = Math.Min(Side, t.Height - z);
            float drop = Math.Max(Math.Max(TerrainRenderer.SkirtDepth(t, x, z, 0, 1, h), TerrainRenderer.SkirtDepth(t, x + w, z, 0, 1, h)),
                Math.Max(TerrainRenderer.SkirtDepth(t, x, z, 1, 0, w), TerrainRenderer.SkirtDepth(t, x, z + h, 1, 0, w)));
            float low = float.MaxValue, high = float.MinValue;
            for (int j = 0; j <= h; j++)
            for (int i = 0; i <= w; i++)
            {
                float y = t.VertexHeight(x + i, z + j);
                (low, high) = (Math.Min(low, y), Math.Max(high, y));
            }
            all.Add(new Piece(x, z, drop, new Vector3(x, low - drop, z), new Vector3(x + w, high, z + h)));
        }
        return [.. all];
    }

    private void Textures()
    {
        int width = _terrain.Width + 1, height = _terrain.Height + 1, perUnit = Math.Clamp(2048 / Math.Max(_terrain.Width, _terrain.Height), 1, 4);
        if (perUnit == 3) perUnit = 2; // the layers are halved, not cut in three
        uint seed = TerrainTextures.Seed(Biome, 99);
        var set = TerrainTextures.Generate(Biome, BiomePalettes.For(Biome));
        for (int layer = 0; layer < 8; layer++)
        {
            int bytes = set.Size * set.Size * 4;
            _now.Layers[layer * 2] = Texture($"layer {layer} color", set.AlbedoHeight.AsSpan(layer * bytes, bytes), set.Size, set.Size, mips: true);
            _now.Layers[layer * 2 + 1] = Texture($"layer {layer} relief", set.NormalRough.AsSpan(layer * bytes, bytes), set.Size, set.Size, mips: true);
        }
        var (a, b) = TerrainStrataRules.Weights(_terrain.Heights, width, height, _now.WaterLevel, seed);
        var macro = TerrainStrataRules.Macro(TerrainRenderer.MacroSize, _terrain.Width, _terrain.Height, seed);
        var far = TerrainStrataRules.FarBake(a, b, width, height, macro, TerrainRenderer.MacroSize, TerrainStrataRules.Downsample(set, 8 * perUnit), 8 * perUnit, perUnit, out int farWidth, out int farHeight);
        _now.Weights1 = Texture("weights 1", a, width, height, mips: false);
        _now.Weights2 = Texture("weights 2", b, width, height, mips: false);
        _now.Macro = Texture("macro", macro, TerrainRenderer.MacroSize, TerrainRenderer.MacroSize, mips: false);
        _now.Far = Texture("far color", far, farWidth, farHeight, mips: true);
    }

    private uint Texture(string name, ReadOnlySpan<byte> pixels, int width, int height, bool mips)
    {
        int levels = mips ? BitOperations.Log2((uint)Math.Max(width, height)) + 1 : 1;
        TextureHandle texture = _device.CreateTexture("map", name, width, height, GpuFormat.Rgba8, GpuTextureUse.Sampled, levels);
        _textures.Add(texture);
        _device.UploadTexture(texture, pixels);
        for (int level = 1; level < levels; level++)
        {
            byte[] half = Halved(pixels, width, height);
            (width, height) = (Math.Max(1, width / 2), Math.Max(1, height / 2));
            _device.UploadTexture(texture, half, level);
            pixels = half;
        }
        return _device.NumberOf(texture);
    }

    /// <summary>The next level of a texture: each texel the mean of four, rounded.</summary>
    public static byte[] Halved(ReadOnlySpan<byte> pixels, int width, int height)
    {
        int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2), right = width > 1 ? 4 : 0, down = height > 1 ? width * 4 : 0;
        var half = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            var row = pixels.Slice(y * 2 * width * 4);
            for (int i = 0; i < w * 4; i++)
            {
                int at = i / 4 * 8 + i % 4;
                half[y * w * 4 + i] = (byte)(row[at] + row[at + right] + row[at + down] + row[at + down + right] + 2 >> 2);
            }
        }
        return half;
    }

    /// <summary>Before the passes of a frame: which pieces are seen, at which level, the nearer first.</summary>
    public void Update(FrameView view)
    {
        int level = TerrainRenderer.StrataActiveLevel, count = 0;
        // Low has the layers too, but only close by: cheaper than the noises that OpenGL calculates for it at each pixel.
        _now.Near = level == 0 ? 90 : TerrainRenderer.StrataNearDistance(level);
        _now.Cliffs = level >= 2 ? 1 : 0;
        _now.OwnShadow = TerrainRenderer.SelfShadowsActive ? 1 : 0;
        _now.Time = Atmosphere.Time;
        _device.Upload<Ground>(_ground, 0, [_now]);

        Array.Clear(_drawn);
        for (int i = 0; i < _all.Length; i++)
        {
            ref readonly Piece piece = ref _all[i];
            if (!view.SphereVisible((piece.Low + piece.High) / 2, Vector3.Distance(piece.Low, piece.High) / 2)) continue;
            float distance = Vector3.Distance(view.CamPos, Vector3.Clamp(view.CamPos, piece.Low, piece.High));
            int stride = LevelAt(distance, view.ScreenH * view.Proj.M22 / 2);
            _order[count++] = (distance, i, stride);
            _drawn[stride]++;
        }
        _order.AsSpan(0, count).Sort((a, b) => a.Level != b.Level ? a.Level.CompareTo(b.Level) : a.Distance.CompareTo(b.Distance));
        for (int i = 0; i < count; i++)
        {
            ref readonly Piece piece = ref _all[_order[i].Piece];
            _seen[i] = new GroundPiece(piece.X, piece.Z, _order[i].Level, piece.Drop);
        }
        if (count > 0) _device.Upload<GroundPiece>(_pieces, 0, _seen.AsSpan(0, count));
    }

    /// <summary>The coarsest level whose cells still cover at most <see cref="TerrainRenderer.LodCellPixels"/>.</summary>
    public static int LevelAt(float distance, float pixelsAtOne)
    {
        if (TerrainRenderer.ForceLod >= 0) return Math.Min(TerrainRenderer.ForceLod, Levels - 1);
        int level = 0;
        while (level + 1 < Levels && (2 << level) * pixelsAtOne / Math.Max(1, distance) <= TerrainRenderer.LodCellPixels) level++;
        return level;
    }

    /// <summary>Declares what <see cref="DrawGround"/> reads.</summary>
    public GpuPass Declare(GpuPass pass) => pass.Reads(_corners).Reads(_ground).Reads(_pieces).Reads(_deposits).Indices(_indices);

    /// <summary>The addresses of ground, corners and pieces, in the pass that declared them.</summary>
    public (ulong Ground, ulong Corners, ulong Pieces) Addresses(GpuCommands commands) => (commands.AddressOf(_ground), commands.AddressOf(_corners), commands.AddressOf(_pieces));

    /// <summary>All deposits of the map, 0 = none to draw: the shader leaves out what was never explored.</summary>
    public int DepositCount { get; }
    public ulong Deposits(GpuCommands commands) => commands.AddressOf(_deposits);

    public void DrawGround(GpuCommands commands)
    {
        commands.BindIndices(_indices);
        for (int level = 0, first = 0; level < Levels; first += _drawn[level++])
            if (_drawn[level] > 0) commands.DrawIndexed(_levels[level].Count, _drawn[level], _levels[level].First, first);
    }

    public void Dispose()
    {
        Props?.Dispose();
        Wrecks?.Dispose();
        Water?.Dispose();
        foreach (TextureHandle texture in _textures) _device.Destroy(texture);
        foreach (BufferHandle buffer in (BufferHandle[])[_corners, _indices, _ground, _pieces, _deposits]) _device.Destroy(buffer);
    }
}
