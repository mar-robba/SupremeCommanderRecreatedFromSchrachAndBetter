using Raylib_cs;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK1) Pictures between the game and raylib: textures, the screen, the window's icon.</summary>
public static unsafe class MediaPicture
{
    /// <summary>Copies a raylib image, any format. The image stays the caller's.</summary>
    public static Picture FromImage(Image image) => Taken(Raylib.ImageCopy(image));

    /// <summary>A file's bytes (<paramref name="fileType"/> ".png", ".jpg") as a picture; null = the decoder refuses them.
    /// No window needed.</summary>
    public static Picture? Decode(byte[] bytes, string fileType)
    {
        Image image = Raylib.LoadImageFromMemory(fileType, bytes);
        return image.Data == null ? null : Taken(image);
    }

    /// <summary>What a texture holds; that of a render target comes upside down.</summary>
    public static Picture FromTexture(Texture2D texture) => Taken(Raylib.LoadImageFromTexture(texture));

    /// <summary>The window as it is now, without its alpha. The flush: 2D that still waits in raylib's batch belongs to the
    /// picture. Its one caller is <see cref="ShotCapture.ReadScreen"/>, which says when it may be read.</summary>
    public static Picture FromScreen()
    {
        Rlgl.DrawRenderBatchActive();
        return Taken(Raylib.LoadImageFromScreen());
    }

    private static Picture Taken(Image image)
    {
        try
        {
            Raylib.ImageFormat(ref image, PixelFormat.UncompressedR8G8B8A8);
            return new Picture(image.Width, image.Height, new ReadOnlySpan<byte>(image.Data, 4 * image.Width * image.Height).ToArray());
        }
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
