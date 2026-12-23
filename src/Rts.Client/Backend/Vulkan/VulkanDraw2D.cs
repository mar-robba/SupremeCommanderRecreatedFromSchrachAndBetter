using System.Numerics;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>
/// (VK4) <see cref="Draw2D"/> on Vulkan. Today only <see cref="Clear"/>; the shapes, text and pictures are VK4 (b)'s: they are collected during
/// the frame, in window pixels, and <see cref="Record"/> draws them in one go, in the order they came.
/// </summary>
public sealed class VulkanDraw2D : IDraw2D, IDisposable
{
    /// <summary>Pipelines, buffers, samplers: before the frames begin.</summary>
    internal void Load(VulkanFrame frame) { }

    /// <summary>One pass over <see cref="VulkanFrame.Target"/> with what was collected, then nothing is collected any more. May come twice in
    /// a frame (a screenshot in the middle of it).</summary>
    internal void Record(VulkanFrame frame) { }

    public void Dispose() { }

    public void Clear(Colour colour) => Gfx.Frame.Clear(colour);
    public void Line(int x1, int y1, int x2, int y2, Colour colour) { }
    public void LineV(Vector2 from, Vector2 to, Colour colour) { }
    public void LineEx(Vector2 from, Vector2 to, float thick, Colour colour) { }
    public void Rectangle(int x, int y, int width, int height, Colour colour) { }
    public void RectangleV(Vector2 position, Vector2 size, Colour colour) { }
    public void RectangleRec(RectF rect, Colour colour) { }
    public void RectangleLinesEx(RectF rect, float thick, Colour colour) { }
    public void RectangleGradientV(int x, int y, int width, int height, Colour top, Colour bottom) { }
    public void RectangleGradientH(int x, int y, int width, int height, Colour left, Colour right) { }
    public void Triangle(Vector2 a, Vector2 b, Vector2 c, Colour colour) { }
    public void TriangleFan(Vector2[] points, int count, Colour colour) { }
    public void Poly(Vector2 centre, int sides, float radius, float rotation, Colour colour) { }
    public void CircleV(Vector2 centre, float radius, Colour colour) { }
    public void CircleLinesV(Vector2 centre, float radius, Colour colour) { }
    public void Ring(Vector2 centre, float inner, float outer, float startAngle, float endAngle, int segments, Colour colour) { }
    public void Rectangles(ReadOnlySpan<FlatRect> rects) { }
    public FlatTexture MakeTexture(Picture picture, Smoothing smoothing) => new(1, picture.Width, picture.Height);
    public void WriteTexture(FlatTexture texture, ReadOnlySpan<Colour> pixels) { }
    public void Free(FlatTexture texture) { }
    public void Texture(FlatTexture texture, RectF source, RectF dest, Colour tint) { }
    public FlatLetters MakeLetters(FontAtlas atlas) => default;
    public (FlatLetters Regular, FlatLetters Bold)? MakeDistanceLetters(FontAtlas regular, FontAtlas bold) => (default, default);
    public void Free(FlatLetters letters) { }
    public void Text(FlatLetters letters, string text, Vector2 position, int size, Colour colour) { }
    public void BeginScissor(int x, int y, int width, int height) { }
    public void EndScissor() { }
    public void BeginBlend(Blend blend) { }
    public void EndBlend() { }
}
