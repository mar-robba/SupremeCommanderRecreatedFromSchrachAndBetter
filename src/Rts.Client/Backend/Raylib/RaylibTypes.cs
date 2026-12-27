using System.Numerics;
using System.Runtime.CompilerServices;
using Raylib_cs;
using Rts.Platform;

namespace Rts.Client;

/// <summary>
/// (VK1) Between the game's types and raylib's: the same memory (PlatformTypesTests), so nothing is computed. Also the raylib call that takes a
/// colour and rectangles together with raylib's own texture: only for the files that still name raylib.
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

    /// <summary>The number is raylib's own; always RGBA.</summary>
    public static Texture2D Rl(this FlatTexture t) => new() { Id = t.Number, Width = t.Width, Height = t.Height, Mipmaps = 1, Format = PixelFormat.UncompressedR8G8B8A8 };

    public static Colour Ours(this Color c) => Unsafe.BitCast<Color, Colour>(c);
    public static Rectangle* Rl(RectF* r) => (Rectangle*)r;
    public static Rectangle** Rl(RectF** r) => (Rectangle**)r;
    public static Ray3 Ours(this Ray r) => Unsafe.BitCast<Ray, Ray3>(r);

    /// <summary>(VK4) From now on the first call of raylib throws, with the caller in its stack, instead of ending the process.</summary>
    public static void Refuse() => System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(Raylib).Assembly,
        (library, _, _) => throw new InvalidOperationException($"a call of raylib ({library}) while Vulkan draws: it needs a guard, or its Vulkan side"));

    public static void DrawTexturePro(Texture2D texture, RectF source, RectF dest, Vector2 origin, float rotation, Colour tint) => Raylib.DrawTexturePro(texture, source.Rl(), dest.Rl(), origin, rotation, tint.Rl());
}
