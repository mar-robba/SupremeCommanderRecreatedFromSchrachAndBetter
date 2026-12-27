using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Gpu;
using Rts.Platform;

namespace Rts.Client;

/// <summary>
/// (VK4) One shape of the interface, as <c>ui-flat.vert</c> reads it. Kinds: Box (a = two corners, b = the same in the picture; First above, Second
/// below), BoxAcross (First left, Second right), Fan and Triangle (a, b = three corners; Fan with hard edges, for triangles that touch), Poly (a = centre,
/// radius, sides; b.x = angle of a corner), Ring (a = centre, inner and outer radius; b = middle and half of its angle), Line (a = ends, b.x = thickness), and
/// the pictures, which are boxes: Letter reads distances, FogOfMinimap visibility. Angles in radians, clockwise from the right.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct FlatShape
{
    public enum Kinds : uint { Box, BoxAcross, Fan, Triangle, Poly, Ring, Line, Picture, PictureNearest, Letter, FogOfMinimap }

    public Vector4 A, B;
    public Colour First, Second;
    public Kinds Kind;
    public uint Picture;
}

[StructLayout(LayoutKind.Sequential)]
public struct FlatParameters
{
    public ulong Stream;
    public Vector2 Size;
    public float Scale;
    public uint Nearest, Smoothing;
}

/// <summary>(R6) Something else that draws in the interface's pass, at a place in the list of <see cref="VulkanDraw2D.Insert"/>. It sets its own pipeline.</summary>
public interface IDrawInInterface
{
    void Declare(GpuPass pass);
    void Draw(GpuCommands commands, VulkanFrame frame, int what);
}

/// <summary>
/// (VK4) <see cref="Draw2D"/> on Vulkan: the shapes of a frame are collected in window pixels, in the order they come, and
/// <see cref="Record"/> draws them with one pipeline and one draw per scissor. Circles, rings, polygons and slanted lines get soft edges from the
/// shader; what is parallel to the screen stays sharp. Textures and letters: <c>VulkanDraw2D.Pictures.cs</c>.
/// </summary>
public sealed partial class VulkanDraw2D : IDraw2D, IDisposable
{
    private readonly record struct Piece(int First, bool Cut, int X, int Y, int Width, int Height, IDrawInInterface? Before = null, int What = 0);

    private FlatShape[] _shapes = new FlatShape[4096];
    private int _count;
    private readonly List<Piece> _pieces = [default];
    private VulkanFrame? _frame;
    private PipelineHandle _pipeline;
    private BufferHandle _stream;
    private int _room;
    private SamplerHandle _nearest, _smoothing;
    private long _recorded = -1;

    /// <summary>Pipelines, buffers, samplers: before the frames begin.</summary>
    internal void Load(VulkanFrame frame)
    {
        _frame = frame;
        var device = frame.Device;
        _pipeline = device.CreatePipeline(new GpuPipeline("interface")
        {
            Vertex = VulkanFrame.Shader("ui-flat.vert"), Fragment = VulkanFrame.Shader("ui-flat.frag"), Color = VulkanFrame.TargetFormat, Blend = GpuBlend.ByAlpha,
        });
        (_nearest, _smoothing) = (device.CreateSampler("interface, by pixel", linear: false, repeat: false), device.CreateSampler("interface", linear: true, repeat: false));
        MakeRoom(_shapes.Length);
    }

    private unsafe void MakeRoom(int shapes)
    {
        if (_room > 0) _frame!.Device.Destroy(_stream);
        (_stream, _room) = (_frame!.Device.CreateBuffer("interface", "shapes", (long)shapes * sizeof(FlatShape)), shapes);
    }

    /// <summary>One pass over <see cref="VulkanFrame.Target"/> with what was collected, then nothing is collected any more; a scissor that is open
    /// stays open. Once in a frame of the device: every upload into the one buffer runs before that frame's passes, so a second one would change what
    /// the first pass draws. A screenshot in the middle of the game's frame ends the device's frame between the two (<see cref="VulkanFrame.ReadScreen"/>).</summary>
    internal unsafe void Record(VulkanFrame frame)
    {
        if (_count == 0 && !_pieces.Exists(static p => p.Before != null)) return;
        if (_recorded == frame.Device.FrameNumber) throw new GpuException("the interface is recorded twice in one frame of the device");
        _recorded = frame.Device.FrameNumber;
        if (_count > _room) MakeRoom(_shapes.Length);
        var commands = frame.Commands;
        GpuPass pass = commands.Pass("interface").Color(frame.Target, frame.Background());
        if (_count > 0) // none: only marks of Insert
        {
            frame.Device.Upload<FlatShape>(_stream, 0, _shapes.AsSpan(0, _count));
            pass.Reads(_stream);
        }
        IDrawInInterface? declared = null;
        foreach (var p in _pieces)
            if (p.Before is { } other && other != declared) (declared = other).Declare(pass);
        pass.Begin();
        commands.SetPipeline(_pipeline);
        var window = new Vector2(Math.Max(1, GameWindow.Width()), Math.Max(1, GameWindow.Height()));
        float across = frame.Width / window.X, down = frame.Height / window.Y;
        var parameters = new FlatParameters
        {
            Size = window, Scale = across,
            Nearest = frame.Device.NumberOf(_nearest), Smoothing = frame.Device.NumberOf(_smoothing),
        };
        ulong stream = _count > 0 ? commands.AddressOf(_stream) : 0;
        for (int i = 0; i < _pieces.Count; i++)
        {
            var p = _pieces[i];
            int shapes = (i + 1 < _pieces.Count ? _pieces[i + 1].First : _count) - p.First;
            if (shapes == 0 && p.Before == null) continue;
            if (!p.Cut) commands.Scissor(0, 0, frame.Width, frame.Height);
            else
            {
                int x = (int)(p.X * across), y = (int)(p.Y * down);
                commands.Scissor(x, y, (int)MathF.Ceiling((p.X + p.Width) * across) - x, (int)MathF.Ceiling((p.Y + p.Height) * down) - y);
            }
            if (p.Before != null)
            {
                p.Before.Draw(commands, frame, p.What);
                commands.SetPipeline(_pipeline);
                if (shapes == 0) continue;
            }
            parameters.Stream = stream + (ulong)p.First * (ulong)sizeof(FlatShape);
            commands.Push(parameters);
            commands.Draw(6, shapes);
        }
        commands.EndPass();
        Forget();
    }

    private void Forget()
    {
        var open = _pieces[^1];
        _pieces.Clear();
        _pieces.Add(open with { First = 0, Before = null });
        _count = 0;
    }

    public void Dispose()
    {
        if (_frame is not { Device: var device }) return;
        FreeAll();
        device.Destroy(_stream);
        device.Destroy(_pipeline);
        device.Destroy(_nearest);
        device.Destroy(_smoothing);
        (_frame, _room, _recorded) = (null, 0, -1);
    }

    private void Add(FlatShape.Kinds kind, Vector4 a, Vector4 b, Colour first, Colour second, uint picture = 0)
    {
        if (_count == _shapes.Length) Array.Resize(ref _shapes, 2 * _count);
        _shapes[_count++] = new FlatShape { A = a, B = b, First = first, Second = second, Kind = kind, Picture = picture };
    }

    private void Box(float x, float y, float width, float height, Colour colour) => Box(FlatShape.Kinds.Box, x, y, width, height, colour, colour);
    /// <summary>Nothing for a side below 0: a panel too low for what it holds asks for such boxes.</summary>
    private void Box(FlatShape.Kinds kind, float x, float y, float width, float height, Colour first, Colour second)
    {
        if (width > 0 && height > 0) Add(kind, new Vector4(x, y, x + width, y + height), default, first, second);
    }

    /// <summary>What was drawn before it in this frame is gone.</summary>
    public void Clear(Colour colour)
    {
        Forget();
        Gfx.Frame.Clear(colour);
    }

    public void Line(int x1, int y1, int x2, int y2, Colour colour) => LineV(new Vector2(x1, y1), new Vector2(x2, y2), colour);

    /// <summary>One pixel thick, through the middle of the pixels it names.</summary>
    public void LineV(Vector2 from, Vector2 to, Colour colour)
    {
        if (from.Y == to.Y) Box(MathF.Min(from.X, to.X), MathF.Floor(from.Y), MathF.Abs(to.X - from.X), 1, colour);
        else if (from.X == to.X) Box(MathF.Floor(from.X), MathF.Min(from.Y, to.Y), 1, MathF.Abs(to.Y - from.Y), colour);
        else LineEx(from + new Vector2(0.5f), to + new Vector2(0.5f), 1, colour);
    }

    public void LineEx(Vector2 from, Vector2 to, float thick, Colour colour)
    {
        if (from == to || thick <= 0) return;
        if (from.Y == to.Y) Box(MathF.Min(from.X, to.X), from.Y - thick * 0.5f, MathF.Abs(to.X - from.X), thick, colour);
        else if (from.X == to.X) Box(from.X - thick * 0.5f, MathF.Min(from.Y, to.Y), thick, MathF.Abs(to.Y - from.Y), colour);
        else Add(FlatShape.Kinds.Line, new Vector4(from, to.X, to.Y), new Vector4(thick, 0, 0, 0), colour, colour);
    }

    public void Rectangle(int x, int y, int width, int height, Colour colour) => Box(x, y, width, height, colour);
    public void RectangleV(Vector2 position, Vector2 size, Colour colour) => Box(position.X, position.Y, size.X, size.Y, colour);
    public void RectangleRec(RectF rect, Colour colour) => Box(rect.X, rect.Y, rect.Width, rect.Height, colour);

    public void RectangleLinesEx(RectF rect, float thick, Colour colour)
    {
        if (thick > rect.Width || thick > rect.Height) thick = MathF.Min(rect.Width, rect.Height) / 2;
        Box(rect.X, rect.Y, rect.Width, thick, colour);
        Box(rect.X, rect.Y + rect.Height - thick, rect.Width, thick, colour);
        Box(rect.X, rect.Y + thick, thick, rect.Height - 2 * thick, colour);
        Box(rect.X + rect.Width - thick, rect.Y + thick, thick, rect.Height - 2 * thick, colour);
    }

    public void RectangleGradientV(int x, int y, int width, int height, Colour top, Colour bottom) =>
        Box(FlatShape.Kinds.Box, x, y, width, height, top, bottom);
    public void RectangleGradientH(int x, int y, int width, int height, Colour left, Colour right) =>
        Box(FlatShape.Kinds.BoxAcross, x, y, width, height, left, right);

    public void Triangle(Vector2 a, Vector2 b, Vector2 c, Colour colour) => Corners(FlatShape.Kinds.Triangle, a, b, c, colour);

    public void TriangleFan(Vector2[] points, int count, Colour colour)
    {
        for (int i = 1; i < count - 1; i++) Corners(FlatShape.Kinds.Fan, points[0], points[i], points[i + 1], colour);
    }

    private void Corners(FlatShape.Kinds kind, Vector2 a, Vector2 b, Vector2 c, Colour colour)
    {
        if ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X) < 0) Add(kind, new Vector4(a, b.X, b.Y), new Vector4(c, 0, 0), colour, colour);
    }

    public void Poly(Vector2 centre, int sides, float radius, float rotation, Colour colour)
    {
        if (radius > 0) Add(FlatShape.Kinds.Poly, new Vector4(centre, radius, Math.Max(3, sides)), new Vector4(rotation * MathF.PI / 180, 0, 0, 0), colour, colour);
    }

    public void CircleV(Vector2 centre, float radius, Colour colour) => Round(centre, 0, radius, 0, MathF.PI, colour);
    public void CircleLinesV(Vector2 centre, float radius, Colour colour) => Round(centre, radius - 0.5f, radius + 0.5f, 0, MathF.PI, colour);

    public void Ring(Vector2 centre, float inner, float outer, float startAngle, float endAngle, int segments, Colour colour)
    {
        float middle = (startAngle + endAngle) * 0.5f, half = MathF.Abs(endAngle - startAngle) * 0.5f;
        if (half > 0) Round(centre, MathF.Min(inner, outer), MathF.Max(inner, outer), middle * MathF.PI / 180, half * MathF.PI / 180, colour);
    }

    private void Round(Vector2 centre, float inner, float outer, float middle, float half, Colour colour)
    {
        if (outer > 0) Add(FlatShape.Kinds.Ring, new Vector4(centre, inner, outer), new Vector4(middle, half, 0, 0), colour, colour);
    }

    public void Rectangles(ReadOnlySpan<FlatRect> rects)
    {
        foreach (ref readonly var r in rects) Box(r.X, r.Y, r.Width, r.Height, r.Colour);
    }

    public void BeginScissor(int x, int y, int width, int height) => _pieces.Add(new Piece(_count, true, x, y, Math.Max(0, width), Math.Max(0, height)));
    /// <summary>(R6) <paramref name="what"/> of <paramref name="other"/> is drawn here in the order, under the open scissor. All of a frame are of one object.</summary>
    public void Insert(IDrawInInterface other, int what) => _pieces.Add(_pieces[^1] with { First = _count, Before = other, What = what });

    public void EndScissor() => _pieces.Add(new Piece(_count, false, 0, 0, 0, 0));

    /// <summary>The interface only lays its colours over what is there; the other modes are used by OpenGL's renderers in the world alone.</summary>
    public void BeginBlend(Blend blend)
    {
        if (blend != Blend.Alpha) throw new NotSupportedException($"Draw2D on Vulkan does not blend {blend}: a pass with a pipeline of its own does");
    }

    public void EndBlend() { }
}
