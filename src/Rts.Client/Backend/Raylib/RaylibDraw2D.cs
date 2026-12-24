using System.Numerics;
using Raylib_cs;
using Rts.Platform;

namespace Rts.Client;

/// <summary>(VK1) <see cref="Draw2D"/> on raylib.</summary>
public sealed class RaylibDraw2D : IDraw2D
{
    public void Clear(Colour colour) => Raylib.ClearBackground(colour.Rl());
    public void Line(int x1, int y1, int x2, int y2, Colour colour) => Raylib.DrawLine(x1, y1, x2, y2, colour.Rl());
    public void LineV(Vector2 from, Vector2 to, Colour colour) => Raylib.DrawLineV(from, to, colour.Rl());
    public void LineEx(Vector2 from, Vector2 to, float thick, Colour colour) => Raylib.DrawLineEx(from, to, thick, colour.Rl());
    public void Rectangle(int x, int y, int width, int height, Colour colour) => Raylib.DrawRectangle(x, y, width, height, colour.Rl());
    public void RectangleV(Vector2 position, Vector2 size, Colour colour) => Raylib.DrawRectangleV(position, size, colour.Rl());
    public void RectangleRec(RectF rect, Colour colour) => Raylib.DrawRectangleRec(rect.Rl(), colour.Rl());
    public void RectangleLinesEx(RectF rect, float thick, Colour colour) => Raylib.DrawRectangleLinesEx(rect.Rl(), thick, colour.Rl());
    public void RectangleGradientV(int x, int y, int width, int height, Colour top, Colour bottom) => Raylib.DrawRectangleGradientV(x, y, width, height, top.Rl(), bottom.Rl());
    public void RectangleGradientH(int x, int y, int width, int height, Colour left, Colour right) => Raylib.DrawRectangleGradientH(x, y, width, height, left.Rl(), right.Rl());
    public void Triangle(Vector2 a, Vector2 b, Vector2 c, Colour colour) => Raylib.DrawTriangle(a, b, c, colour.Rl());
    public void TriangleFan(Vector2[] points, int count, Colour colour) => Raylib.DrawTriangleFan(points, count, colour.Rl());
    public void Poly(Vector2 centre, int sides, float radius, float rotation, Colour colour) => Raylib.DrawPoly(centre, sides, radius, rotation, colour.Rl());
    public void CircleV(Vector2 centre, float radius, Colour colour) => Raylib.DrawCircleV(centre, radius, colour.Rl());
    public void CircleLinesV(Vector2 centre, float radius, Colour colour) => Raylib.DrawCircleLinesV(centre, radius, colour.Rl());
    public void Ring(Vector2 centre, float inner, float outer, float startAngle, float endAngle, int segments, Colour colour) => Raylib.DrawRing(centre, inner, outer, startAngle, endAngle, segments, colour.Rl());
    public void BeginScissor(int x, int y, int width, int height) => Raylib.BeginScissorMode(x, y, width, height);
    public void EndScissor() => Raylib.EndScissorMode();
    public void BeginBlend(Blend blend) => Raylib.BeginBlendMode(blend.Rl());
    public void EndBlend() => Raylib.EndBlendMode();
}
