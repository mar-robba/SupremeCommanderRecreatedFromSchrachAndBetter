using System.Numerics;
using System.Runtime.CompilerServices;
using Rts.Client.Rendering.Materials;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Platform.Media;

namespace Rts.Client.Rendering;

/// <summary>
/// What the surfaces of units are made of, on the card: every layer of the detail atlas (<see cref="DetailLayers"/>) a texture of its own with all its smaller
/// levels, and a block with their numbers and rules and those of the surface classes (<see cref="MaterialBlock"/>). 25 MB; one for the program, no game changes it.
/// The atlas holds heights; here they become slopes, so a shader reads how the surface leans, right at every size, instead of comparing neighbouring pixels.
/// </summary>
public sealed class UnitSkins : IDisposable
{
    /// <summary>What a full red is (unit-materials.glsl), and the height between two neighbours but one, of 1, that is a full slope (2 in 100 are steeper).</summary>
    const float Lightest = 1.4f, FullSlope = 2 / 3f;

    readonly GpuDevice _device;
    readonly List<TextureHandle> _textures = [];
    readonly SamplerHandle _smooth;

    public UnitSkins(GpuDevice device)
    {
        _device = device;
        _smooth = device.CreateSampler("unit skins", linear: true, repeat: true, anisotropy: 8);
        Block = device.CreateBuffer("units", "materials", Unsafe.SizeOf<MaterialBlock>());
        ref MaterialBlock block = ref Made;
        block.Smoothing = device.NumberOf(_smooth);
        for (int i = 0; i < UnitMaterials.ClassCount; i++)
        {
            var (rough, metal) = UnitMaterials.Surface(i);
            block.Surfaces[i] = new Vector4(rough, metal, 0, 0);
        }
        // Without the file the units have their plain colors, as a layer whose texture is 0.
        if (Png.TryLoad(DetailLayers.AtlasPath) is { } atlas)
        {
            block.Steepest = atlas.Width * FullSlope / 2;
            foreach (var layer in DetailLayers.All)
                if ((uint)layer.Index < MaterialBlock.MaxLayers && (layer.Index + 1) * atlas.Width <= atlas.Height) block.Layers[layer.Index] = RowOf(layer, atlas);
        }
        foreach (var layer in DetailLayers.All)
        {
            if (layer.Class == "paint_wear" && block.Wear == 0) block.Wear = block.Layers[layer.Index].Texture;
            if (layer.Class == "grime_streaks" && block.Grime == 0) block.Grime = block.Layers[layer.Index].Texture;
        }
        device.Upload<MaterialBlock>(Block, 0, [block]);
    }

    /// <summary>What a pass declares to read; the textures never change, so nothing is declared for them.</summary>
    public BufferHandle Block { get; }

    /// <summary>What <see cref="Block"/> holds.</summary>
    public readonly MaterialBlock Made;

    SkinLayer RowOf(DetailLayers.Layer layer, Picture atlas)
    {
        int side = atlas.Width, levels = BitOperations.Log2((uint)side) + 1;
        TextureHandle texture = _device.CreateTexture("units", "skin " + layer.Name, side, side, GpuFormat.Rgba8, GpuTextureUse.Sampled, levels);
        _textures.Add(texture);
        ReadOnlySpan<byte> pixels = Worked(atlas.Rgba.AsSpan(layer.Index * side * side * 4, side * side * 4), side, dirt: layer.Class == "grime_streaks");
        for (int level = 0; level < levels; level++, side = Math.Max(1, side / 2))
        {
            _device.UploadTexture(texture, pixels, level);
            pixels = SceneMap.Halved(pixels, side, side);
        }
        return new SkinLayer { Texture = _device.NumberOf(texture), Mode = DetailLayers.Mode(layer), Bump = DetailLayers.BumpDepth(layer), Rivet = layer.Class == "panels_large" ? 1 : 0 };
    }

    /// <summary>A layer as the shader reads it (unit-materials.glsl) from the atlas: red how light, green the height, blue the hollows, alpha the mask.</summary>
    static byte[] Worked(ReadOnlySpan<byte> layer, int side, bool dirt)
    {
        var made = new byte[layer.Length];
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                int at = (y * side + x) * 4;
                // The layers keep red near the middle: twice the contrast. A hollow takes up to 0.42 of the light.
                float light = Math.Clamp(1 + (layer[at] / 255f - 0.5f) * 2, 0.62f, Lightest) * (1 - 0.42f * (1 - layer[at + 2] / 255f));
                made[at] = (byte)(light / Lightest * 255 + 0.5f);
                made[at + 1] = Slope(layer[(y * side + (x + 1) % side) * 4 + 1] - layer[(y * side + (x + side - 1) % side) * 4 + 1]);
                made[at + 2] = Slope(layer[((y + 1) % side * side + x) * 4 + 1] - layer[((y + side - 1) % side * side + x) * 4 + 1]);
                made[at + 3] = dirt ? layer[at] : layer[at + 3];
            }
        return made;

        static byte Slope(int higher) => (byte)(128 + MathF.Round(Math.Clamp(higher / (255 * FullSlope), -1, 1) * 127));
    }

    public void Dispose()
    {
        foreach (TextureHandle texture in _textures) _device.Destroy(texture);
        _device.Destroy(_smooth);
        _device.Destroy(Block);
    }
}
