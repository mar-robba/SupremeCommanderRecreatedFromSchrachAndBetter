using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.Rendering.Cad;
using Rts.Client.ShaderData;
using Rts.Gpu;

namespace Rts.Client.ShaderData
{
    /// <summary>(TX1) One glTF material as the shaders read it (cad-material.glsl). Colours are gamma encoded, as the game's are.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct CadMaterialRow
    {
        /// <summary>A map that the material does not have: its number alone counts.</summary>
        public const uint NoMap = uint.MaxValue;

        public Vector4 Base;
        /// <summary>w = the strength of the normal map.</summary>
        public Vector4 Emissive;
        public uint BaseMap, NormalMap, OrmMap, GlowMap;
        public float Rough, Metal;
        public uint Smoothing, Unused;

        /// <param name="map">The number of an image in the table of textures, <see cref="NoMap"/> for null.</param>
        public static CadMaterialRow Of(CadSurface s, Func<CadImage?, uint> map, uint sampler) => new()
        {
            Base = CadSurface.Shown(s.BaseColour),
            Emissive = new Vector4(CadSurface.Encode(s.Emissive.X), CadSurface.Encode(s.Emissive.Y), CadSurface.Encode(s.Emissive.Z), s.NormalScale),
            BaseMap = map(s.Base), NormalMap = map(s.Normal), OrmMap = map(s.Orm), GlowMap = map(s.Glow),
            Rough = s.Roughness, Metal = s.Metallic, Smoothing = sampler,
        };
    }
}

namespace Rts.Client.Rendering
{
    /// <summary>
    /// (TX1) The materials and images of the textured CAD models of a game on the card: one table of <see cref="CadMaterialRow"/>
    /// (row 0 stays empty), one texture per decoded image, both kept until the pool of models goes. An image or material that
    /// two models share (the same object) is here once.
    /// </summary>
    public sealed class CadMaterialPool(GpuDevice device) : IDisposable
    {
        readonly Dictionary<CadImage, TextureHandle> _textures = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<CadSurface, int> _numbers = new(ReferenceEqualityComparer.Instance);
        readonly List<CadMaterialRow> _rows = [default];
        SamplerHandle _sampler;
        int _room;

        public BufferHandle Rows { get; private set; }
        public int Count => _numbers.Count;
        /// <summary>Card memory of the images, every level.</summary>
        public long TextureBytes { get; private set; }

        /// <summary>The skins of <paramref name="mesh"/> with the materials' numbers of this pool; brings the materials in.</summary>
        public ReadOnlySpan<SkinVertex> Numbered(ModelMesh mesh)
        {
            int[] numbers = [.. mesh.Surfaces.Select(NumberOf)];
            SkinVertex[] skins = mesh.Skins.ToArray();
            Renumber(skins, numbers);
            return skins;
        }

        public static void Renumber(Span<SkinVertex> skins, ReadOnlySpan<int> numbers)
        {
            foreach (ref SkinVertex v in skins)
                if (v.Place == SkinVertex.TexturedPlace) v.Skin = (uint)numbers[(int)(v.Skin >> 16) - 1] << 16;
        }

        /// <summary>The row of a material, which comes in at its first use.</summary>
        public int NumberOf(CadSurface surface)
        {
            if (_numbers.TryGetValue(surface, out int number)) return number;
            if (_numbers.Count == 0) _sampler = device.CreateSampler("CAD images", linear: true, repeat: true, anisotropy: 8);
            number = _rows.Count;
            _rows.Add(CadMaterialRow.Of(surface, Map, device.NumberOf(_sampler)));
            if (_rows.Count > _room)
            {
                if (_room > 0) device.Destroy(Rows);
                _room = Math.Max(16, _room * 2);
                Rows = device.CreateBuffer("units", "CAD materials", _room * Marshal.SizeOf<CadMaterialRow>());
                device.Upload<CadMaterialRow>(Rows, 0, CollectionsMarshal.AsSpan(_rows));
            }
            else device.Upload<CadMaterialRow>(Rows, (long)number * Marshal.SizeOf<CadMaterialRow>(), [_rows[number]]);
            return _numbers[surface] = number;
        }

        uint Map(CadImage? image)
        {
            if (image == null) return CadMaterialRow.NoMap;
            if (!_textures.TryGetValue(image, out TextureHandle texture))
            {
                // Plain Rgba8 also for colours: they stay gamma encoded, as every colour of the game.
                texture = device.CreateTexture("units", "CAD image", image.Size, image.Size, GpuFormat.Rgba8, GpuTextureUse.Sampled, image.Mips.Length);
                for (int i = 0; i < image.Mips.Length; i++)
                {
                    device.UploadTexture(texture, image.Mips[i], i);
                    TextureBytes += image.Mips[i].Length;
                }
                _textures[image] = texture;
            }
            return device.NumberOf(texture);
        }

        public void Dispose()
        {
            foreach (TextureHandle texture in _textures.Values) device.Destroy(texture);
            if (_numbers.Count > 0)
            {
                device.Destroy(_sampler);
                device.Destroy(Rows);
            }
        }
    }
}
