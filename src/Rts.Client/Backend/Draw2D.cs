using System.Numerics;
using Rts.Platform;

namespace Rts.Client;

/// <summary>How a colour meets what is under it. The numbers are raylib's.</summary>
public enum Blend
{
    Alpha = 0, Additive = 1, Multiplied = 2, AddColors = 3, SubtractColors = 4, AlphaPremultiply = 5, Custom = 6, CustomSeparate = 7,
}

/// <summary>(VK1) What draws for <see cref="Draw2D"/>: raylib today, Vulkan from VK4.</summary>
public interface IDraw2D
{
    void Clear(Colour colour);
    void Line(int x1, int y1, int x2, int y2, Colour colour);
    void LineV(Vector2 from, Vector2 to, Colour colour);
    void LineEx(Vector2 from, Vector2 to, float thick, Colour colour);
    void Rectangle(int x, int y, int width, int height, Colour colour);
    void RectangleV(Vector2 position, Vector2 size, Colour colour);
    void RectangleRec(RectF rect, Colour colour);
    void RectangleLinesEx(RectF rect, float thick, Colour colour);
    void RectangleGradientV(int x, int y, int width, int height, Colour top, Colour bottom);
    void RectangleGradientH(int x, int y, int width, int height, Colour left, Colour right);
    /// <summary>Corners counter-clockwise on the screen; the other way nothing is drawn.</summary>
    void Triangle(Vector2 a, Vector2 b, Vector2 c, Colour colour);
    void TriangleFan(Vector2[] points, int count, Colour colour);
    /// <summary>Degrees, clockwise from the right.</summary>
    void Poly(Vector2 centre, int sides, float radius, float rotation, Colour colour);
    void CircleV(Vector2 centre, float radius, Colour colour);
    void CircleLinesV(Vector2 centre, float radius, Colour colour);
    void Ring(Vector2 centre, float inner, float outer, float startAngle, float endAngle, int segments, Colour colour);
    /// <summary>Only inside this rectangle until <see cref="EndScissor"/>; not nested.</summary>
    void BeginScissor(int x, int y, int width, int height);
    void EndScissor();
    void BeginBlend(Blend blend);
    void EndBlend();
}

/// <summary>
/// (VK1) The flat shapes of the interface and of the overlays, in pixels of the window, in the order they are drawn. Shapes, parameters and
/// their order are raylib's, only those the game uses: a new one goes in <see cref="IDraw2D"/> together with its first caller.
/// </summary>
public static class Draw2D
{
    /// <summary>What draws.</summary>
    public static IDraw2D Backend = new RaylibDraw2D();

    public static void Clear(Colour colour) => Backend.Clear(colour);
    public static void Line(int x1, int y1, int x2, int y2, Colour colour) => Backend.Line(x1, y1, x2, y2, colour);
    public static void LineV(Vector2 from, Vector2 to, Colour colour) => Backend.LineV(from, to, colour);
    public static void LineEx(Vector2 from, Vector2 to, float thick, Colour colour) => Backend.LineEx(from, to, thick, colour);
    public static void Rectangle(int x, int y, int width, int height, Colour colour) => Backend.Rectangle(x, y, width, height, colour);
    public static void RectangleV(Vector2 position, Vector2 size, Colour colour) => Backend.RectangleV(position, size, colour);
    public static void RectangleRec(RectF rect, Colour colour) => Backend.RectangleRec(rect, colour);
    public static void RectangleLinesEx(RectF rect, float thick, Colour colour) => Backend.RectangleLinesEx(rect, thick, colour);
    public static void RectangleGradientV(int x, int y, int width, int height, Colour top, Colour bottom) => Backend.RectangleGradientV(x, y, width, height, top, bottom);
    public static void RectangleGradientH(int x, int y, int width, int height, Colour left, Colour right) => Backend.RectangleGradientH(x, y, width, height, left, right);
    public static void Triangle(Vector2 a, Vector2 b, Vector2 c, Colour colour) => Backend.Triangle(a, b, c, colour);
    public static void TriangleFan(Vector2[] points, int count, Colour colour) => Backend.TriangleFan(points, count, colour);
    public static void Poly(Vector2 centre, int sides, float radius, float rotation, Colour colour) => Backend.Poly(centre, sides, radius, rotation, colour);
    public static void CircleV(Vector2 centre, float radius, Colour colour) => Backend.CircleV(centre, radius, colour);
    public static void CircleLinesV(Vector2 centre, float radius, Colour colour) => Backend.CircleLinesV(centre, radius, colour);
    public static void Ring(Vector2 centre, float inner, float outer, float startAngle, float endAngle, int segments, Colour colour) => Backend.Ring(centre, inner, outer, startAngle, endAngle, segments, colour);
    public static void BeginScissor(int x, int y, int width, int height) => Backend.BeginScissor(x, y, width, height);
    public static void EndScissor() => Backend.EndScissor();
    public static void BeginBlend(Blend blend) => Backend.BeginBlend(blend);
    public static void EndBlend() => Backend.EndBlend();
}
