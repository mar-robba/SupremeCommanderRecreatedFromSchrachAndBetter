using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Gpu;

namespace Rts.Client.Rendering.Scene;

/// <summary>
/// (VK6) The effects of one frame on the card: every list of <see cref="EffectRows"/> in one buffer and one pipeline, premultiplied, so that smoke
/// and glow stand in one draw. <see cref="Upload"/> before <see cref="ScenePasses.Record"/>; the frame that draws the rows also forgets them.
/// </summary>
public sealed class EffectsDraw : IDisposable
{
    /// <summary>effects.glsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct EffectParameters
    {
        public ulong View, Sun, Lights, Ground, Corners, Effects;
        public uint SolidDepth, Smoothing;
        public float Time, Hot;
        public uint LitSmoke;
        public uint Books;
    }

    private const int Quad = 6; // vertices

    private readonly GpuDevice _device;
    private readonly PipelineHandle _pipeline;
    private BufferHandle _rows;
    private int _room, _count;
    private TextureHandle? _books;
    private bool _booksAsked;
    private readonly List<(int First, int Count, int Vertices)> _draws = new(64);

    public EffectsDraw(GpuDevice device)
    {
        _device = device;
        _pipeline = device.CreatePipeline(new GpuPipeline("effects")
        {
            Vertex = VulkanFrame.Shader("effects.vert"), Fragment = VulkanFrame.Shader("effects.frag"), Color = ScenePasses.WorldFormat, Depth = true, DepthKept = true, Blend = GpuBlend.Premultiplied,
        });
        MakeRoom(8192);
    }

    private void MakeRoom(int rows)
    {
        if (_room > 0) _device.Destroy(_rows);
        (_rows, _room) = (_device.CreateBuffer("scene", "effects", (long)rows * Unsafe.SizeOf<EffectRow>()), rows);
    }

    /// <summary>The lists in the order in which they are drawn: first those that cover, then those that add light. What lies on the ground in a
    /// covering list goes under all the rest; where light is added any order is right.</summary>
    public void Upload(ReadOnlySpan<EffectRows> cover, ReadOnlySpan<EffectRows> light)
    {
        _count = 0;
        _draws.Clear();
        if (!_booksAsked && Fx.FxLibrary.On) LoadBooks();
        int all = 0;
        foreach (EffectRows list in cover) all += list.Count;
        foreach (EffectRows list in light) all += list.Count;
        if (all > _room) MakeRoom(all + all / 2);
        OnTheGround(cover);
        int first = _count;
        foreach (EffectRows list in cover) Copy(list.Rows);
        foreach (EffectRows list in light) Copy(list.Rows);
        Add(first, Quad);
        OnTheGround(light);
    }

    /// <summary>The books of the owner's laboratory (<see cref="Fx.FxLibrary"/>), with the first effects of the program: 1024 x 1024 a book, 4 smaller levels.
    /// More would mix the pages: at the last one a page is 8 texels wide, and the laboratory keeps its rim empty.</summary>
    private void LoadBooks()
    {
        const int Levels = 5;
        _booksAsked = true;
        if (Fx.FxLibrary.Current.Atlas() is not { } atlas) return;
        TextureHandle texture = _device.CreateTexture("scene", "effect books", atlas.Width, atlas.Height, GpuFormat.Rgba8, GpuTextureUse.Sampled, Levels);
        ReadOnlySpan<byte> pixels = atlas.Rgba;
        for (int level = 0, w = atlas.Width, h = atlas.Height; level < Levels; level++, w /= 2, h /= 2)
        {
            _device.UploadTexture(texture, pixels, level);
            pixels = SceneMap.Halved(pixels, w, h);
        }
        _books = texture;
    }

    private void Add(int first, int vertices) { if (_count > first) _draws.Add((first, _count - first, vertices)); }

    private void OnTheGround(ReadOnlySpan<EffectRows> lists)
    {
        int first = _count;
        foreach (EffectRows list in lists) Copy(list.Flats);
        Add(first, Quad * EffectRows.FlatCells * EffectRows.FlatCells);
        foreach (EffectRows list in lists)
        {
            for (int i = 0; i < list.Nets.Length; i++) _draws.Add((_count + i, 1, Quad * (int)list.Nets[i].Stretch * (int)list.Nets[i].Stretch));
            Copy(list.Nets);
        }
    }

    private void Copy(ReadOnlySpan<EffectRow> rows)
    {
        if (rows.Length > 0) _device.Upload(_rows, (long)_count * Unsafe.SizeOf<EffectRow>(), rows);
        _count += rows.Length;
    }

    public void Declare(GpuPass pass) { if (_count > 0) pass.Reads(_rows); }

    /// <summary>In a pass over the world's color. <paramref name="solidDepth"/> = the number of the depth of what is solid.</summary>
    public void Draw(GpuCommands commands, ulong view, ulong sun, ulong lights, ulong ground, ulong corners, uint solidDepth, uint smoothing)
    {
        if (_count == 0) return;
        commands.SetPipeline(_pipeline);
        var parameters = new EffectParameters
        {
            View = view, Sun = sun, Lights = lights, Ground = ground, Corners = corners, SolidDepth = Lights.On && Lights.Soft ? solidDepth : 0, Smoothing = smoothing,
            Time = Atmosphere.Time, Hot = PostFx.Emissive, LitSmoke = Lights.On ? 1u : 0,
            Books = _books is { } books ? _device.NumberOf(books) : 0,
        };
        ulong rows = commands.AddressOf(_rows);
        foreach (var (first, count, vertices) in _draws)
        {
            parameters.Effects = rows + (ulong)first * (ulong)Unsafe.SizeOf<EffectRow>();
            commands.Push(parameters);
            commands.Draw(vertices, count);
        }
        _count = 0;
    }

    public void Dispose()
    {
        _device.Destroy(_pipeline);
        _device.Destroy(_rows);
        if (_books is { } books) _device.Destroy(books);
    }
}
