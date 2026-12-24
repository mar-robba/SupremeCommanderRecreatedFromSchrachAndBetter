using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Map;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK6) The water of one map: which squares hold any, how far the shore is, and the foam that ships leave (wake.glsl). Made only for a map
/// that has water, or lava, which has no foam. Part of <see cref="SceneMap"/>.
/// </summary>
public sealed class WaterMap : IDisposable
{
    /// <summary>A square of the ground with water in it, and the part of it that is wet.</summary>
    public readonly record struct Tile(Vector2 Corner, Vector2 Size, Vector2 WetLow, Vector2 WetHigh);

    /// <summary>water.glsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public record struct WaterTile(Vector2 Corner, Vector2 Size);

    /// <summary>water.glsl.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 112)]
    private struct Water
    {
        public Vector3 Shallow;
        public float Level;
        public Vector3 Deep;
        public float Glow;
        public Vector3 Foam;
        public float Plain;
        public Vector2 MapSize, ShorePerUnit, ShoreFrom;
        public float ShoreRange;
        public uint Shore, Smoothing;
        public float Time;
        public WakeGrid Wakes;
    }

    private const int Side = TerrainRenderer.ChunkSize, MostCells = 2048;

    private readonly GpuDevice _device;
    private readonly Tile[] _tiles;
    private readonly BufferHandle _tileRows, _cells, _stamps, _block;
    private readonly TextureHandle _shore;
    private readonly float _level;

    public float Level => _level;

    /// <summary>How far above the water the highest thing stands that shows in it: a hill, or an aircraft (they fly at 18 to 24; only one kind at 38 is left out).</summary>
    public float Highest { get; }
    private WakeGrid _wakes;
    private double _time;
    private Water _now;

    public int TileCount => _tiles.Length;
    /// <summary><c>--wake x,z,radius</c>: foam laid there at each frame, to look at it without a ship.</summary>
    public static Vector3? ByHand;

    /// <summary>The foam's grid, with the time of this frame.</summary>
    public WakeGrid Wakes => _wakes;

    /// <summary>What lava and the plain water of Low do not: <c>simple</c> in water.frag.</summary>
    public bool Mirrors => _now is { Glow: <= 0, Plain: <= 0 };

    /// <summary>Null when no square of the map is wet.</summary>
    public static WaterMap? Of(GpuDevice device, Terrain terrain, Biome biome, float level, SamplerHandle smooth)
    {
        Tile[] tiles = level > 0 ? Wet(terrain.Heights, terrain.Width, terrain.Height, level) : [];
        return tiles.Length > 0 ? new WaterMap(device, terrain, BiomePalettes.For(biome), level, tiles, smooth) : null;
    }

    private WaterMap(GpuDevice device, Terrain terrain, BiomePalette colors, float level, Tile[] tiles, SamplerHandle smooth)
    {
        (_device, _tiles, _level) = (device, tiles, level);
        Highest = MathF.Max(terrain.Heights.Max() - level, 25);
        _tileRows = device.CreateBuffer("map", "water tiles", tiles.Length * Unsafe.SizeOf<WaterTile>());
        device.Upload<WaterTile>(_tileRows, 0, [.. tiles.Select(t => new WaterTile(t.Corner, t.Size))]);

        int stride = WaterSkyMath.ShoreStride(terrain.Width, terrain.Height);
        byte[] shore = WaterSkyMath.ShoreBytes(WaterSkyMath.ShoreDistance(terrain.Heights, terrain.Width, terrain.Height, level, stride));
        _shore = device.CreateTexture("map", "shore", terrain.Width / stride + 1, terrain.Height / stride + 1, GpuFormat.R8, GpuTextureUse.Sampled);
        device.UploadTexture(_shore, shore);

        float cells = MathF.Min(2, (float)MostCells / Math.Max(terrain.Width, terrain.Height));
        var (across, down) = colors.WaterGlow <= 0 ? ((int)MathF.Ceiling(terrain.Width * cells), (int)MathF.Ceiling(terrain.Height * cells)) : (1, 1);
        _wakes = new WakeGrid { CellsPerUnit = cells, Across = across, Down = down, Life = WaterSkyMath.WakeLife, LogFloor = MathF.Log(WaterSkyMath.WakeFloor) };
        _cells = device.CreateBuffer("map", "wake cells", (long)across * down * sizeof(uint));
        device.Upload<uint>(_cells, 0, new uint[across * down]);
        _stamps = device.CreateBuffer("map", "wake stamps", WaterSky.MaxStamps * Unsafe.SizeOf<WaterSky.WakeStamp>());
        WaterSky.ResetQueue();

        _block = device.CreateBuffer("map", "water", Unsafe.SizeOf<Water>());
        Vector2 texels = new(terrain.Width / stride + 1, terrain.Height / stride + 1);
        _now = new Water
        {
            Shallow = colors.Shallow, Deep = colors.Deep, Foam = colors.Foam, Glow = colors.WaterGlow, Level = level, MapSize = new Vector2(terrain.Width, terrain.Height),
            ShorePerUnit = Vector2.One / (texels * stride), ShoreFrom = new Vector2(0.5f) / texels, ShoreRange = WaterSkyMath.ShoreRange,
            Shore = device.NumberOf(_shore), Smoothing = device.NumberOf(smooth),
        };
    }

    /// <summary>The squares of 64 x 64 cells that hold water. The wet part goes a little over the shore, as the water does (water.frag).</summary>
    public static Tile[] Wet(float[] heights, int width, int height, float level)
    {
        var tiles = new List<Tile>();
        for (int z = 0; z < height; z += Side)
        for (int x = 0; x < width; x += Side)
        {
            int w = Math.Min(Side, width - x), h = Math.Min(Side, height - z);
            int left = int.MaxValue, right = -1, top = int.MaxValue, bottom = -1;
            for (int j = 0; j <= h; j++)
            {
                ReadOnlySpan<float> row = heights.AsSpan((z + j) * (width + 1) + x, w + 1);
                for (int i = 0; i <= w; i++)
                    if (row[i] < level + 0.02f)
                        (left, right, top, bottom) = (Math.Min(left, i), Math.Max(right, i), Math.Min(top, j), Math.Max(bottom, j));
            }
            if (right < 0) continue;
            // A wet corner wets the cells round it.
            var low = new Vector2(x + Math.Max(left - 1, 0), z + Math.Max(top - 1, 0));
            var high = new Vector2(x + Math.Min(right + 1, w), z + Math.Min(bottom + 1, h));
            if (high.X > low.X && high.Y > low.Y) tiles.Add(new Tile(new Vector2(x, z), new Vector2(w, h), low, high));
        }
        return [.. tiles];
    }

    /// <summary>The part of the screen in which water can show: from 0,0 at the top left to 1,1. Null when there is none, so nothing of the
    /// water has to be drawn. A hill in front of it is not noticed.</summary>
    public (Vector2 From, Vector2 To)? OnScreen(FrameView view)
    {
        Vector2 from = Vector2.One, to = Vector2.Zero;
        foreach (ref readonly Tile tile in _tiles.AsSpan())
        {
            Vector2 half = (tile.WetHigh - tile.WetLow) / 2, middle = tile.WetLow + half;
            if (!view.SphereVisible(new Vector3(middle.X, _level, middle.Y), half.Length())) continue;
            if (Cover(view.ViewProj, tile.WetLow, tile.WetHigh, _level) is not { } part) continue;
            (from, to) = (Vector2.Min(from, part.From), Vector2.Max(to, part.To));
            if (from == Vector2.Zero && to == Vector2.One) break;
        }
        return to.X > from.X && to.Y > from.Y ? (from, to) : null;
    }

    /// <summary>The box on the screen round a level rectangle of the map, cut at the edges of the view.</summary>
    public static (Vector2 From, Vector2 To)? Cover(in Matrix4x4 toScreen, Vector2 low, Vector2 high, float y)
    {
        Span<Vector4> shape = stackalloc Vector4[12], cut = stackalloc Vector4[12];
        int count = 4;
        for (int i = 0; i < 4; i++)
            shape[i] = Vector4.Transform(new Vector4(i is 1 or 2 ? high.X : low.X, y, i >= 2 ? high.Y : low.Y, 1), toScreen);
        ReadOnlySpan<Vector4> sides = [new(1, 0, 0, 1), new(-1, 0, 0, 1), new(0, 1, 0, 1), new(0, -1, 0, 1)]; // inside all four is before the camera too
        foreach (Vector4 side in sides)
        {
            int kept = 0;
            for (int i = 0; i < count; i++)
            {
                Vector4 a = shape[i], b = shape[(i + 1) % count];
                float da = Vector4.Dot(a, side), db = Vector4.Dot(b, side);
                if (da >= 0) cut[kept++] = a;
                if (da >= 0 != db >= 0) cut[kept++] = Vector4.Lerp(a, b, da / (da - db));
            }
            if (kept < 3) return null;
            cut[..kept].CopyTo(shape);
            count = kept;
        }
        Vector2 from = Vector2.One, to = Vector2.Zero;
        foreach (Vector4 p in shape[..count])
        {
            float w = Math.Max(p.W, 1e-6f);
            var at = Vector2.Clamp(new Vector2(0.5f + p.X / w * 0.5f, 0.5f - p.Y / w * 0.5f), Vector2.Zero, Vector2.One);
            (from, to) = (Vector2.Min(from, at), Vector2.Max(to, at));
        }
        return (from, to);
    }

    /// <summary>Moves the foam's clock by the game time that passed and gives the stamps of this frame to the card: how many.</summary>
    internal int TakeStamps()
    {
        _time += WaterSky.PendingDt;
        _wakes.Time = (float)_time;
        if (ByHand is { } foam) WaterSky.Stamp(new Vector3(foam.X, _level, foam.Y), foam.Z, 1);
        int count = _wakes.Across > 1 ? WaterSky.Stamps.Count : 0;
        if (count > 0) _device.Upload<WaterSky.WakeStamp>(_stamps, 0, CollectionsMarshal.AsSpan(WaterSky.Stamps));
        WaterSky.ResetQueue();
        return count;
    }

    /// <summary>What water.glsl reads of this frame; after <see cref="TakeStamps"/>.</summary>
    public void Update()
    {
        (_now.Wakes, _now.Time, _now.Plain) = (_wakes, WaterSky.CloudTime, WaterSky.On ? 0 : 1);
        _device.Upload<Water>(_block, 0, [_now]);
    }

    /// <summary>Declares what the surface reads, beside the ground's corners.</summary>
    public GpuPass Declare(GpuPass pass) => pass.Reads(_block).Reads(_tileRows).Reads(_cells);
    public (ulong Water, ulong Tiles, ulong Cells) Addresses(GpuCommands commands) => (commands.AddressOf(_block), commands.AddressOf(_tileRows), commands.AddressOf(_cells));

    internal GpuPass DeclareStamps(GpuPass pass) => pass.Reads(_stamps).Writes(_cells);
    internal (ulong Cells, ulong Stamps) StampAddresses(GpuCommands commands) => (commands.AddressOf(_cells), commands.AddressOf(_stamps));

    /// <summary>The moments at which the foam of each cell is gone, for the tests.</summary>
    public byte[] ReadCells() => _device.Read(_cells);

    public void Dispose()
    {
        _device.Destroy(_shore);
        foreach (BufferHandle buffer in (BufferHandle[])[_tileRows, _cells, _stamps, _block]) _device.Destroy(buffer);
    }
}
