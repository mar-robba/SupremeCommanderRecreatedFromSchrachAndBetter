using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Gpu;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK4) The textures of <see cref="Draw2D"/> by our own number (0 = none), and the letters. One made in the middle of a frame stops nothing: its
/// upload goes before the frame; one freed lives until no frame reads it (<c>Rts.Gpu</c>). What is still there at the end is freed with the window.</summary>
public sealed partial class VulkanDraw2D
{
    private readonly record struct Sheet(TextureHandle Handle, uint Number, FlatShape.Kinds Kind, FontAtlas? Letters);

    private readonly List<Sheet> _sheets = [default];
    private readonly Stack<int> _unused = new();

    public FlatTexture MakeTexture(Picture picture, Smoothing smoothing)
    {
        int mips = smoothing == Smoothing.Mipmaps ? 1 + BitOperations.Log2((uint)Math.Max(picture.Width, picture.Height)) : 1;
        var kind = smoothing switch { Smoothing.None => FlatShape.Kinds.PictureNearest, Smoothing.Linear => FlatShape.Kinds.Picture, _ => FlatShape.Kinds.PictureClamped };
        return new FlatTexture((uint)Keep(picture, mips, kind, null), picture.Width, picture.Height);
    }

    private int Keep(Picture picture, int mips, FlatShape.Kinds kind, FontAtlas? letters)
    {
        var device = Gfx.Frame.Device;
        var handle = device.CreateTexture("interface", letters == null ? "picture" : $"letters {letters.Size}", picture.Width, picture.Height, GpuFormat.Rgba8, GpuTextureUse.Sampled, mips);
        for (int mip = 0; mip < mips; mip++)
        {
            device.UploadTexture(handle, picture.Rgba, mip);
            if (mip + 1 < mips) picture = Half(picture);
        }
        if (!_unused.TryPop(out int number)) { number = _sheets.Count; _sheets.Add(default); }
        _sheets[number] = new Sheet(handle, device.NumberOf(handle), kind, letters);
        return number;
    }

    /// <summary>Each pixel the mean of four, as a card makes its levels.</summary>
    private static Picture Half(Picture p)
    {
        var half = new Picture(Math.Max(1, p.Width / 2), Math.Max(1, p.Height / 2));
        for (int y = 0; y < half.Height; y++)
            for (int x = 0; x < half.Width; x++)
            {
                int right = Math.Min(2 * x + 1, p.Width - 1), below = Math.Min(2 * y + 1, p.Height - 1);
                Colour a = p[2 * x, 2 * y], b = p[right, 2 * y], c = p[2 * x, below], d = p[right, below];
                half[x, y] = new Colour((byte)((a.R + b.R + c.R + d.R + 2) / 4), (byte)((a.G + b.G + c.G + d.G + 2) / 4), (byte)((a.B + b.B + c.B + d.B + 2) / 4), (byte)((a.A + b.A + c.A + d.A + 2) / 4));
            }
        return half;
    }

    public void WriteTexture(FlatTexture texture, ReadOnlySpan<Colour> pixels) => Gfx.Frame.Device.UploadTexture(_sheets[(int)texture.Number].Handle, MemoryMarshal.AsBytes(pixels));

    public void Free(FlatTexture texture) => Free((int)texture.Number);
    public void Free(FlatLetters letters) => Free(letters.Number);

    private void Free(int number)
    {
        if (_frame == null || number == 0) return; // the window is closed: freed with it
        _frame.Device.Destroy(_sheets[number].Handle);
        _sheets[number] = default;
        _unused.Push(number);
    }

    private void FreeAll()
    {
        foreach (var sheet in _sheets)
            if (sheet.Number != 0) _frame!.Device.Destroy(sheet.Handle);
        _sheets.RemoveRange(1, _sheets.Count - 1);
        _unused.Clear();
    }

    public void Texture(FlatTexture texture, RectF source, RectF dest, Colour tint)
    {
        var sheet = _sheets[(int)texture.Number];
        if (sheet.Number != 0) Part(sheet, new Vector2(texture.Width, texture.Height), source, dest, tint);
    }

    private void Part(in Sheet sheet, Vector2 size, RectF source, RectF dest, Colour tint) => Add(sheet.Kind,
        new Vector4(dest.X, dest.Y, dest.X + dest.Width, dest.Y + dest.Height),
        new Vector4(source.X / size.X, source.Y / size.Y, (source.X + source.Width) / size.X, (source.Y + source.Height) / size.Y), tint, tint, sheet.Number);

    /// <summary>The fog of war over the picture of the minimap, from a texture of the device by its number in the table: red 0 = never seen, 0.5 =
    /// seen once, 1 = in sight. Number 0 = nothing.</summary>
    public void FogOfMinimap(uint number, RectF dest)
    {
        if (number != 0) Part(new Sheet(default, number, FlatShape.Kinds.FogOfMinimap, null), Vector2.One, new RectF(0, 0, 1, 1), dest, Colour.White);
    }

    public FlatLetters MakeLetters(FontAtlas atlas) => Letters(atlas, atlas.Pixelated ? FlatShape.Kinds.PictureNearest : FlatShape.Kinds.Picture);

    public (FlatLetters Regular, FlatLetters Bold)? MakeDistanceLetters(FontAtlas regular, FontAtlas bold) =>
        (Letters(regular, FlatShape.Kinds.Letter), Letters(bold, FlatShape.Kinds.Letter));

    private FlatLetters Letters(FontAtlas atlas, FlatShape.Kinds kind)
    {
        var picture = new Picture(atlas.Width, atlas.Height, Colour.White);
        for (int i = 0; i < atlas.Alpha.Length; i++) picture.Rgba[4 * i + 3] = atlas.Alpha[i];
        return new FlatLetters(Keep(picture, 1, kind, atlas));
    }

    /// <summary>The places of the letters are those of raylib's DrawTextEx, which <see cref="FontAtlas.Measure"/> measures.</summary>
    public void Text(FlatLetters letters, string text, Vector2 position, int size, Colour colour)
    {
        var sheet = _sheets[letters.Number];
        if (sheet.Letters is not { } atlas) return;
        float scale = size / (float)atlas.Size, x = 0, y = 0;
        int pad = atlas.DrawnPadding;
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value == 0) break;
            if (rune.Value == '\n') { x = 0; y += size + FontAtlas.LineSpacing; continue; }
            ref readonly var g = ref atlas.Glyphs[atlas.IndexOf(rune.Value)];
            if (rune.Value is not (' ' or '\t') && g.Rect.Width > 0)
                Part(sheet, new Vector2(atlas.Width, atlas.Height), new RectF(g.Rect.X - pad, g.Rect.Y - pad, g.Rect.Width + 2 * pad, g.Rect.Height + 2 * pad),
                    new RectF(position.X + x + (g.OffsetX - pad) * scale, position.Y + y + (g.OffsetY - pad) * scale, (g.Rect.Width + 2 * pad) * scale, (g.Rect.Height + 2 * pad) * scale), colour);
            x += (g.Advance == 0 ? g.Rect.Width : g.Advance) * scale;
        }
    }
}
