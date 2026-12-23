using Raylib_cs;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK1) Pictures between the game and raylib: textures, the screen, the window's icon.</summary>
public static unsafe class MediaPicture
{
    /// <summary>Copies a raylib image, any format. The image stays the caller's.</summary>
    public static Picture FromImage(Image image)
    {
        var copy = Raylib.ImageCopy(image);
        Raylib.ImageFormat(ref copy, PixelFormat.UncompressedR8G8B8A8);
        try { return new Picture(copy.Width, copy.Height, new ReadOnlySpan<byte>(copy.Data, 4 * copy.Width * copy.Height).ToArray()); }
        finally { Raylib.UnloadImage(copy); }
    }

    /// <summary>What a texture holds; that of a render target comes upside down.</summary>
    public static Picture FromTexture(Texture2D texture) => Taken(Raylib.LoadImageFromTexture(texture));

    /// <summary>The window as it is now, without its alpha, with the 2D that still waits in raylib's batch. Only before
    /// <c>EndDrawing</c>: see <see cref="ShotCapture.ReadScreen"/>, the one door to the screen.</summary>
    public static Picture FromScreen() => Taken(ShotCapture.ReadScreen());

    private static Picture Taken(Image image)
    {
        try { return FromImage(image); }
        finally { Raylib.UnloadImage(image); }
    }

    /// <summary>A new RGBA texture; the caller unloads it.</summary>
    public static Texture2D ToTexture(Picture picture)
    {
        fixed (byte* p = picture.Rgba) return Raylib.LoadTextureFromImage(Borrow(picture, p));
    }

    /// <summary>A raylib image on the picture's own bytes, valid while they are pinned; never unload it.</summary>
    public static Image Borrow(Picture picture, byte* pinned) =>
        new() { Data = pinned, Width = picture.Width, Height = picture.Height, Mipmaps = 1, Format = PixelFormat.UncompressedR8G8B8A8 };
}
