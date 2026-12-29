using System.Numerics;
using Rts.Platform.Media;

namespace Rts.Client.Rendering.Cad;

/// <summary>(TX1) An image as it sits in the glb (PNG bytes), its side checked from its header.</summary>
public sealed record GlbImage(string Name, byte[] Bytes, int Size);

/// <summary>(TX1) A decoded image with its smaller sizes, as the card takes it: RGBA8 rows from the top (glTF's UV origin),
/// <c>Mips[0]</c> of <see cref="Size"/>² texels, each next one half the side, down to 1². <see cref="Srgb"/> = a colour
/// (colour and own light; their sizes are averaged in linear light), else plain numbers.</summary>
public sealed class CadImage
{
    public int Size;
    public bool Srgb;
    public byte[][] Mips = [];
}

/// <summary>
/// (TX1) One glTF material of a model, by the index <see cref="GlbPiece.FaceMaterial"/> holds: the numbers, and the images
/// (null = none, the number alone). The shader's values are factor × image: colour = <see cref="BaseColour"/> (linear) ×
/// <see cref="Base"/>; roughness = <see cref="Roughness"/> × Orm green; metal = <see cref="Metallic"/> × Orm blue; shade =
/// Orm red; own light = <see cref="Emissive"/> × <see cref="Glow"/>.
/// </summary>
public sealed class CadSurface
{
    public string Name = "";
    public Vector4 BaseColour = Vector4.One;
    public float Metallic = 1, Roughness = 1, NormalScale = 1, OcclusionStrength = 1;
    /// <summary>Linear, the emissive strength included (may pass 1).</summary>
    public Vector3 Emissive;
    public GlbImage? BaseSource, NormalSource, FinishSource, OcclusionSource, GlowSource;
    /// <summary>Filled by <see cref="Decode"/>. <see cref="Orm"/>: red = occlusion (255 = none, strength applied), green =
    /// roughness, blue = metal (255 without that image), made of the finish and occlusion images, or null without both.</summary>
    public CadImage? Base, Normal, Orm, Glow;

    /// <summary>A linear colour of glTF as the game's colours are: gamma encoded (the picture has no conversion at its end).</summary>
    public static Vector4 Shown(Vector4 linear) => new(Encode(linear.X), Encode(linear.Y), Encode(linear.Z), linear.W);

    public static float Encode(float l) => l <= 0.0031308f ? MathF.Max(l, 0) * 12.92f : 1.055f * MathF.Pow(l, 1 / 2.4f) - 0.055f;

    public bool Textured => BaseSource != null || NormalSource != null || FinishSource != null || OcclusionSource != null || GlowSource != null;

    /// <summary>Decodes the images of every material of <paramref name="glb"/> (an image shared by two is decoded once); a
    /// broken one is a <see cref="CadFormatException"/>.</summary>
    public static void Decode(GlbModel glb)
    {
        var pictures = new Dictionary<GlbImage, Picture>();
        var images = new Dictionary<(GlbImage, bool, bool), CadImage>();
        var orms = new Dictionary<(GlbImage?, GlbImage?, float), CadImage>();
        foreach (var s in glb.Surfaces)
        {
            s.Base = Image(s.BaseSource, srgb: true);
            s.Normal = Image(s.NormalSource, srgb: false, normal: true);
            s.Glow = Image(s.GlowSource, srgb: true);
            if (s.FinishSource == null && s.OcclusionSource == null) continue;
            var key = (s.FinishSource, s.OcclusionSource, s.OcclusionStrength);
            if (!orms.TryGetValue(key, out var orm)) orms[key] = orm = Finish(s);
            s.Orm = orm;
        }

        Picture PictureOf(GlbImage source)
        {
            if (pictures.TryGetValue(source, out var p)) return p;
            Picture read;
            try { read = Png.Read(source.Bytes); } // the game's own reader: raylib is not there while Vulkan draws
            catch (InvalidDataException e) { throw Broken(e.Message); }
            if (read.Width != source.Size || read.Height != source.Size) throw Broken("its size is not the one of its header");
            CadFormatException Broken(string why) => new(glb.File, $"image '{source.Name}'", $"the PNG is broken or of a kind the game does not read: {why}");
            return pictures[source] = read;
        }

        CadImage? Image(GlbImage? source, bool srgb, bool normal = false)
        {
            if (source == null) return null;
            if (!images.TryGetValue((source, srgb, normal), out var image))
                images[(source, srgb, normal)] = image = WithMips(PictureOf(source).Rgba, source.Size, srgb, normal);
            return image;
        }

        CadImage Finish(CadSurface s)
        {
            var finish = s.FinishSource is { } f ? PictureOf(f) : null;
            var shade = s.OcclusionSource is { } o ? PictureOf(o) : null;
            int size = Math.Max(finish?.Width ?? 0, shade?.Width ?? 0);
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int at = (y * size + x) * 4;
                    int occ = shade == null ? 255 : shade.Rgba[Nearest(shade.Width)];
                    rgba[at] = (byte)Math.Clamp(MathF.Round(255 + s.OcclusionStrength * (occ - 255)), 0, 255);
                    rgba[at + 1] = finish == null ? (byte)255 : finish.Rgba[Nearest(finish.Width) + 1];
                    rgba[at + 2] = finish == null ? (byte)255 : finish.Rgba[Nearest(finish.Width) + 2];
                    rgba[at + 3] = 255;
                    int Nearest(int side) => (y * side / size * side + x * side / size) * 4;
                }
            return WithMips(rgba, size, srgb: false, normal: false);
        }
    }

    private static readonly float[] Linear = Enumerable.Range(0, 256)
        .Select(i => i <= 10 ? i / 255f / 12.92f : MathF.Pow((i / 255f + 0.055f) / 1.055f, 2.4f)).ToArray();

    private static byte ToSrgb(float l) =>
        (byte)Math.Clamp(MathF.Round(255 * (l <= 0.0031308f ? l * 12.92f : 1.055f * MathF.Pow(l, 1 / 2.4f) - 0.055f)), 0, 255);

    /// <summary>Every smaller size, each texel the mean of the 2×2 above it (colours in linear light, alpha as it is; normals
    /// made unit again).</summary>
    public static CadImage WithMips(byte[] rgba, int size, bool srgb, bool normal)
    {
        var mips = new List<byte[]> { rgba };
        for (int side = size; side > 1; side /= 2)
        {
            var from = mips[^1];
            int half = side / 2;
            var to = new byte[half * half * 4];
            for (int y = 0; y < half; y++)
                for (int x = 0; x < half; x++)
                {
                    int a = (2 * y * side + 2 * x) * 4, b = a + 4, c = a + side * 4, d = c + 4, at = (y * half + x) * 4;
                    for (int k = 0; k < 4; k++)
                        to[at + k] = srgb && k < 3
                            ? ToSrgb((Linear[from[a + k]] + Linear[from[b + k]] + Linear[from[c + k]] + Linear[from[d + k]]) / 4)
                            : (byte)((from[a + k] + from[b + k] + from[c + k] + from[d + k] + 2) / 4);
                    if (!normal) continue;
                    var n = new Vector3(to[at], to[at + 1], to[at + 2]) / 127.5f - Vector3.One;
                    if (n.LengthSquared() < 1e-6f) continue;
                    n = (Vector3.Normalize(n) + Vector3.One) * 127.5f;
                    (to[at], to[at + 1], to[at + 2]) = ((byte)MathF.Round(n.X), (byte)MathF.Round(n.Y), (byte)MathF.Round(n.Z));
                }
            mips.Add(to);
        }
        return new CadImage { Size = size, Srgb = srgb, Mips = mips.ToArray() };
    }
}
