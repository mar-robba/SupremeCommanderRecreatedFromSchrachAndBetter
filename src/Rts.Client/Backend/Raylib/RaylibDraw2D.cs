using System.Numerics;
using Raylib_cs;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK1) <see cref="Draw2D"/> on raylib.</summary>
public sealed unsafe class RaylibDraw2D : IDraw2D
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

    // (I3) A quad batch and one DrawMesh (raylib's default shader, white texel x vertex colour): one native call instead of one DrawRectangle
    // (or four rlgl vertex calls) per rectangle; 500 selected units = 4000 bracket arms and 1500 bar pieces.
    private QuadBatch? _rects;
    private static readonly Vector4 WhiteUv = new(0, 0, 1, 1);

    public void Rectangles(ReadOnlySpan<FlatRect> rects)
    {
        if (rects.IsEmpty) return;
        _rects ??= new QuadBatch(new Shader { Id = Rlgl.GetShaderIdDefault(), Locs = Rlgl.GetShaderLocsDefault() });
        _rects.Begin();
        foreach (ref readonly var r in rects)
            _rects.Add(new Vector3(r.X, r.Y, 0), new Vector3(r.X + r.Width, r.Y, 0), new Vector3(r.X + r.Width, r.Y + r.Height, 0), new Vector3(r.X, r.Y + r.Height, 0), r.Colour, 0, 0, WhiteUv);
        Rlgl.DrawRenderBatchActive(); // earlier rlgl 2D draws stay underneath
        Rlgl.DisableBackfaceCulling();
        _rects.Draw();
        Rlgl.EnableBackfaceCulling();
    }

    public FlatTexture MakeTexture(Picture picture, Smoothing smoothing)
    {
        var texture = MediaPicture.ToTexture(picture);
        if (smoothing == Smoothing.Mipmaps)
        {
            Raylib.GenTextureMipmaps(ref texture);
            Raylib.SetTextureFilter(texture, TextureFilter.Trilinear);
            Raylib.SetTextureWrap(texture, TextureWrap.Clamp);
        }
        else Raylib.SetTextureFilter(texture, smoothing == Smoothing.Linear ? TextureFilter.Bilinear : TextureFilter.Point);
        return new FlatTexture(texture.Id, texture.Width, texture.Height);
    }

    public void WriteTexture(FlatTexture texture, ReadOnlySpan<Colour> pixels)
    {
        if (pixels.Length != texture.Width * texture.Height) throw new ArgumentException($"{pixels.Length} pixels for a texture of {texture.Width}x{texture.Height}");
        fixed (Colour* p = pixels) Raylib.UpdateTexture(texture.Rl(), p);
    }

    public void Free(FlatTexture texture) => Raylib.UnloadTexture(texture.Rl());
    public void Texture(FlatTexture texture, RectF source, RectF dest, Colour tint) => RaylibTypes.DrawTexturePro(texture.Rl(), source, dest, Vector2.Zero, 0, tint);

    // The letters by number, 0 = none. Those of distances are drawn with Shaders.UiTextFs, which stays bound for the rest of the 2D pass (it draws
    // every other texture like raylib's own shader) and knows them by the size of their texture (UiFont.SdfCanvas).
    private readonly List<(Font Font, bool Distance)> _letters = [default];
    private readonly Stack<int> _unused = new();
    private Shader _distance;

    public FlatLetters MakeLetters(FontAtlas atlas) => Keep(MediaFont.Load(atlas), false);

    public (FlatLetters Regular, FlatLetters Bold)? MakeDistanceLetters(FontAtlas regular, FontAtlas bold)
    {
        var (w, h) = UiFont.SdfCanvas(regular.Width, regular.Height, bold.Width, bold.Height);
        _distance = Raylib.LoadShaderFromMemory(null, Shaders.UiTextFs);
        if (_distance.Id == Rlgl.GetShaderIdDefault()) return null;
        Raylib.SetShaderValue(_distance, Raylib.GetShaderLocation(_distance, "sdfAtlas"), new Vector2(w, h), ShaderUniformDataType.Vec2);
        return (Keep(MediaFont.Load(regular, (w, h)), true), Keep(MediaFont.Load(bold, (w, h)), true));
    }

    private FlatLetters Keep(Font font, bool distance)
    {
        if (!_unused.TryPop(out int number)) { number = _letters.Count; _letters.Add(default); }
        _letters[number] = (font, distance);
        return new FlatLetters(number);
    }

    public void Free(FlatLetters letters)
    {
        Raylib.UnloadFont(_letters[letters.Number].Font);
        _letters[letters.Number] = default;
        _unused.Push(letters.Number);
    }

    public void Text(FlatLetters letters, string text, Vector2 position, int size, Colour colour)
    {
        var (font, distance) = _letters[letters.Number];
        if (distance) Raylib.BeginShaderMode(_distance); // no flush when already bound; never ended inside the 2D pass
        Raylib.DrawTextEx(font, text, position, size, 0, colour.Rl());
    }

    public void BeginScissor(int x, int y, int width, int height) => Raylib.BeginScissorMode(x, y, width, height);
    public void EndScissor() => Raylib.EndScissorMode();
    public void BeginBlend(Blend blend) => Raylib.BeginBlendMode(blend.Rl());
    public void EndBlend() => Raylib.EndBlendMode();
}
