using System.Numerics;
using System.Runtime.CompilerServices;
using Raylib_cs;
using Rts.Platform;

namespace Rts.Client;

/// <summary>
/// (VK1) Between the game's types and raylib's: the same memory (PlatformTypesTests), so nothing is computed. Also the raylib calls that take a
/// colour or a rectangle together with raylib's own textures and pictures: only for the files that still name raylib.
/// </summary>
public static unsafe class RaylibTypes
{
    public static Color Rl(this Colour c) => Unsafe.BitCast<Colour, Color>(c);
    public static Rectangle Rl(this RectF r) => Unsafe.BitCast<RectF, Rectangle>(r);
    public static Camera3D Rl(this Camera3 c) => Unsafe.BitCast<Camera3, Camera3D>(c);
    public static KeyboardKey Rl(this Key k) => (KeyboardKey)k;
    public static MouseButton Rl(this MouseKey b) => (MouseButton)b;
    public static BlendMode Rl(this Blend b) => (BlendMode)b;
    public static ConfigFlags Rl(this WindowFlags f) => (ConfigFlags)f;

    public static Colour Ours(this Color c) => Unsafe.BitCast<Color, Colour>(c);
    public static Rectangle* Rl(RectF* r) => (Rectangle*)r;
    public static Rectangle** Rl(RectF** r) => (Rectangle**)r;
    public static Ray3 Ours(this Ray r) => Unsafe.BitCast<Ray, Ray3>(r);

    public static void DrawTexturePro(Texture2D texture, RectF source, RectF dest, Vector2 origin, float rotation, Colour tint) => Raylib.DrawTexturePro(texture, source.Rl(), dest.Rl(), origin, rotation, tint.Rl());
    public static Image GenImageColor(int width, int height, Colour colour) => Raylib.GenImageColor(width, height, colour.Rl());
    public static void ImageDraw(ref Image dst, Image src, RectF srcRect, RectF dstRect, Colour tint) => Raylib.ImageDraw(ref dst, src, srcRect.Rl(), dstRect.Rl(), tint.Rl());
}
