using System.Runtime.CompilerServices;
using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary><c>Rgba16F</c> and, with half its bytes, no alpha and nothing below zero, <c>R11G11B10F</c>: light before the tone map. <c>R8</c>: one value, as the fog of war.</summary>
public enum GpuFormat { Rgba8, Rgba8Srgb, Bgra8, Bgra8Srgb, Rgba16F, Depth32, R11G11B10F, R8 }

[Flags]
public enum GpuTextureUse { Sampled = 1, ColorTarget = 2, DepthTarget = 4 }

/// <summary>Bytes of card and system memory taken by one owner.</summary>
public readonly record struct GpuOwnerMemory(string Owner, long Bytes, int Allocations);

internal sealed class BufferRecord : UsedRecord
{
    public VkBuffer Buffer;
    public VmaAllocation Allocation;
    public long Size, AllocatedBytes;
    public ulong Address;
    public nint Mapped;
    public ulong LastUpload;
}

internal sealed class TextureRecord : UsedRecord
{
    public VkImage Image;
    public VkImageView View;
    public VmaAllocation Allocation;
    public GpuFormat Format;
    public GpuTextureUse Use;

    /// <summary>In the table of textures; 0 without <see cref="GpuTextureUse.Sampled"/>.</summary>
    public uint Number;
    public int Width, Height, Mips, Samples = 1;
    public long AllocatedBytes;
    public bool OfSwapchain;

    /// <summary>Remade by <see cref="GpuDevice.ResizeTargets"/>.</summary>
    public bool FollowsSize;
    public int Divisor = 1;

    /// <summary>Its content ended where it was resolved; <see cref="UsedRecord.Last"/> still says what to wait for.</summary>
    public bool Ended;
}

internal sealed class SamplerRecord
{
    public required string Name;
    public VkSampler Sampler;
    public uint Number;
}

/// <summary>Buffers, textures, samplers and who owns their memory. Every allocation has a name and an owner.</summary>
public sealed unsafe partial class GpuDevice
{
    readonly HandlePool<BufferRecord> _buffers = new("buffer");
    readonly HandlePool<TextureRecord> _textures = new("texture");
    readonly HandlePool<SamplerRecord> _samplers = new("sampler");
    readonly SortedDictionary<string, (long Bytes, int Count)> _memory = new(StringComparer.Ordinal);

    public int LiveResourceCount => _buffers.Count + _textures.Live.Count(t => !t.OfSwapchain) + _samplers.Count + _pipelines.Count;

    /// <summary>Memory by owner. What was destroyed counts until no frame uses it.</summary>
    public IReadOnlyList<GpuOwnerMemory> MemoryByOwner() => _memory.Select(m => new GpuOwnerMemory(m.Key, m.Value.Bytes, m.Value.Count)).ToList();

    /// <summary>What <see cref="LiveResourceCount"/> counts, by name, and the pictures of the swapchain.</summary>
    public IEnumerable<string> LiveResources() =>
        _buffers.Live.Select(b => $"buffer '{b.Name}' of {b.Owner}")
            .Concat(_textures.Live.Select(t => $"texture '{t.Name}' of {t.Owner}"))
            .Concat(_samplers.Live.Select(s => $"sampler '{s.Name}'"))
            .Concat(_pipelines.Live.Select(p => $"pipeline '{p.Name}'"));

    /// <summary>
    /// A buffer on the card, filled with <see cref="Upload{T}"/>, read and written by shaders through its address, and copied.
    /// Its <paramref name="owner"/> is the part of the program the memory is counted to ("terrain", "units").
    /// </summary>
    public BufferHandle CreateBuffer(string owner, string name, long size)
    {
        var (index, generation) = _buffers.Add(MakeBuffer(owner, name, size, host: 0));
        return new BufferHandle(index, generation);
    }

    /// <summary>With <paramref name="host"/> flags: in system memory and mapped, for this layer's own use.</summary>
    BufferRecord MakeBuffer(string owner, string name, long size, VmaAllocationCreateFlags host)
    {
        Enter();
        if (size <= 0) throw new GpuException($"buffer '{name}' of {owner}: size {size}");
        var info = new VkBufferCreateInfo
        {
            size = (ulong)size, sharingMode = VkSharingMode.Exclusive,
            usage = VkBufferUsageFlags.StorageBuffer | VkBufferUsageFlags.ShaderDeviceAddress | VkBufferUsageFlags.IndexBuffer | VkBufferUsageFlags.IndirectBuffer
                | VkBufferUsageFlags.TransferSrc | VkBufferUsageFlags.TransferDst,
        };
        var allocation = new VmaAllocationCreateInfo { usage = VmaMemoryUsage.Auto, flags = host == 0 ? 0 : host | VmaAllocationCreateFlags.Mapped };
        var record = new BufferRecord { Name = name, Owner = owner, Size = size };
        VmaAllocationInfo got;
        Check(Vma.vmaCreateBuffer(_allocator, &info, &allocation, out record.Buffer, out record.Allocation, out got), $"buffer '{name}' of {owner}, {size} bytes");
        record.Mapped = (nint)got.pMappedData;
        Account(owner, record.AllocatedBytes = (long)got.size, 1);
        var address = new VkBufferDeviceAddressInfo { buffer = record.Buffer };
        record.Address = Api.vkGetBufferDeviceAddress(&address);
        Name(VkObjectType.Buffer, record.Buffer.Handle, $"{owner}/{name}");
        Vma.vmaSetAllocationName(_allocator, record.Allocation, $"{owner}/{name}");
        return record;
    }

    public TextureHandle CreateTexture(string owner, string name, int width, int height, GpuFormat format, GpuTextureUse use, int mips = 1) =>
        ToHandle(MakeTexture(new TextureRecord { Name = name, Owner = owner, Width = width, Height = height, Mips = mips, Format = format, Use = use }));

    /// <summary>
    /// A target as large as the picture: <see cref="ResizeTargets"/> gives it its size, until then it has one pixel. With 4
    /// <paramref name="samples"/> it cannot be read by a shader: a pass resolves it (<see cref="GpuPass.Color"/>).
    /// </summary>
    /// <param name="divisor">2 = half as wide and as high as the picture, rounded up, and so on: the levels of a bloom.</param>
    public TextureHandle CreateTarget(string owner, string name, GpuFormat format, GpuTextureUse use, int samples = 1, int divisor = 1)
    {
        if (divisor < 1) throw new GpuException($"target '{name}' of {owner}: divisor {divisor}");
        if (samples is not (1 or 4) || samples == 4 && (use & GpuTextureUse.Sampled) != 0) throw new GpuException($"target '{name}' of {owner}: 1 sample, or 4 and not Sampled");
        return ToHandle(MakeTexture(new TextureRecord
        {
            Name = name, Owner = owner, Width = Part(_targetSize.Width, divisor), Height = Part(_targetSize.Height, divisor), Mips = 1, Format = format, Use = use,
            Samples = samples, FollowsSize = true, Divisor = divisor,
        }));
    }

    static int Part(int size, int divisor) => (size + divisor - 1) / divisor;

    (int Width, int Height) _targetSize = (1, 1);

    /// <summary>
    /// The picture's size, told before the passes of a frame; nothing happens while it stays the same. Otherwise every target
    /// of <see cref="CreateTarget"/> is a new image under its old handle, with another number and nothing written into it;
    /// the old image waits for its frames.
    /// </summary>
    public void ResizeTargets(int width, int height)
    {
        Enter();
        if ((width, height) == _targetSize || width <= 0 || height <= 0) return; // 0: a window out of sight, the pictures keep their size
        if (_frameList != null) _commands.BetweenPasses("ResizeTargets");
        foreach (TextureRecord old in _textures.Live.Where(t => t.FollowsSize).ToList())
        {
            _textures.Replace(old, MakeTexture(new TextureRecord
            {
                Name = old.Name, Owner = old.Owner, Width = Part(width, old.Divisor), Height = Part(height, old.Divisor), Mips = 1, Format = old.Format, Use = old.Use,
                Samples = old.Samples, FollowsSize = true, Divisor = old.Divisor,
            }));
            _dying.Add(old);
        }
        _targetSize = (width, height);
    }

    TextureRecord MakeTexture(TextureRecord record)
    {
        Enter();
        var (owner, name, width, height, use) = (record.Owner, record.Name, record.Width, record.Height, record.Use);
        if (width <= 0 || height <= 0) throw new GpuException($"texture '{name}' of {owner}: size {width}x{height}");
        if (record.Mips > 1 && (use & (GpuTextureUse.ColorTarget | GpuTextureUse.DepthTarget)) != 0)
            throw new GpuException($"target '{name}' of {owner} has {record.Mips} levels: a pass draws into one, make a target for each (CreateTarget with a divisor)");
        var usage = record.Samples > 1 ? 0 : VkImageUsageFlags.TransferSrc | VkImageUsageFlags.TransferDst;
        if ((use & GpuTextureUse.Sampled) != 0) usage |= VkImageUsageFlags.Sampled;
        if ((use & GpuTextureUse.ColorTarget) != 0) usage |= VkImageUsageFlags.ColorAttachment;
        if ((use & GpuTextureUse.DepthTarget) != 0) usage |= VkImageUsageFlags.DepthStencilAttachment;
        var info = new VkImageCreateInfo
        {
            imageType = VkImageType.Image2D, format = Native(record.Format), extent = new VkExtent3D(width, height, 1), mipLevels = (uint)record.Mips, arrayLayers = 1,
            samples = (VkSampleCountFlags)record.Samples, tiling = VkImageTiling.Optimal, usage = usage, sharingMode = VkSharingMode.Exclusive,
        };
        var allocation = new VmaAllocationCreateInfo { usage = VmaMemoryUsage.Auto };
        VmaAllocationInfo got;
        Check(Vma.vmaCreateImage(_allocator, &info, &allocation, out record.Image, out record.Allocation, out got), $"texture '{name}' of {owner}, {width}x{height}");
        Account(owner, record.AllocatedBytes = (long)got.size, 1);
        Vma.vmaSetAllocationName(_allocator, record.Allocation, $"{owner}/{name}");
        try { Complete(record); }
        catch
        {
            Free(record);
            throw;
        }
        return record;
    }

    TextureHandle ToHandle(TextureRecord record)
    {
        var (index, generation) = _textures.Add(record);
        return new TextureHandle(index, generation);
    }

    internal TextureHandle AddTexture(TextureRecord record)
    {
        Complete(record);
        return ToHandle(record);
    }

    /// <summary>The common end of a texture of ours and of a swapchain image: view, names, number.</summary>
    void Complete(TextureRecord record)
    {
        var view = new VkImageViewCreateInfo
        {
            image = record.Image, viewType = VkImageViewType.Image2D, format = Native(record.Format),
            subresourceRange = new VkImageSubresourceRange(Aspect(record.Format), 0, (uint)record.Mips, 0, 1),
        };
        Check(Api.vkCreateImageView(&view, out record.View), $"view of texture '{record.Name}'");
        Name(VkObjectType.Image, record.Image.Handle, $"{record.Owner}/{record.Name}");
        Name(VkObjectType.ImageView, record.View.Handle, $"{record.Owner}/{record.Name}");
        if ((record.Use & GpuTextureUse.Sampled) != 0) Enlist(record);
    }

    /// <summary>
    /// How a texture is read: smooth or by pixel, repeated or held at the edge. One that compares is for a shadow map
    /// (FromTableCompared in table.glsl): 1 where the depth given is the nearer (greater) one, or the same; else 0. Smooth, it is
    /// the mean of the four answers around the place, where the card can: Vulkan does not promise it, and without it the nearest texel answers.
    /// </summary>
    /// <param name="anisotropy">Up to this many readings along a surface seen at a flat angle, where the card can (all but the smallest do).</param>
    public SamplerHandle CreateSampler(string name, bool linear, bool repeat, bool compare = false, int anisotropy = 1)
    {
        Enter();
        linear &= !compare || _smoothDepth;
        var filter = linear ? VkFilter.Linear : VkFilter.Nearest;
        var address = repeat ? VkSamplerAddressMode.Repeat : VkSamplerAddressMode.ClampToEdge;
        var info = new VkSamplerCreateInfo
        {
            magFilter = filter, minFilter = filter, mipmapMode = linear ? VkSamplerMipmapMode.Linear : VkSamplerMipmapMode.Nearest,
            addressModeU = address, addressModeV = address, addressModeW = address, maxLod = 16,
            anisotropyEnable = anisotropy > 1 && _anisotropic, maxAnisotropy = anisotropy,
            compareEnable = compare, compareOp = compare ? VkCompareOp.GreaterOrEqual : VkCompareOp.Never,
        };
        var record = new SamplerRecord { Name = name };
        Check(Api.vkCreateSampler(&info, out record.Sampler), $"sampler '{name}'");
        Name(VkObjectType.Sampler, record.Sampler.Handle, name);
        try { Enlist(record); }
        catch
        {
            Free(record);
            throw;
        }
        var (index, generation) = _samplers.Add(record);
        return new SamplerHandle(index, generation);
    }

    public (int Width, int Height, GpuFormat Format) Describe(TextureHandle texture) => Get(texture) is var t ? (t.Width, t.Height, t.Format) : default;

    // The handle ends here; the memory when no frame uses it (GpuDevice.Frames.cs).
    public void Destroy(BufferHandle handle) => Retire(_buffers, handle.Index, handle.Generation);
    public void Destroy(TextureHandle handle)
    {
        if (Get(handle).OfSwapchain) throw new GpuException("a swapchain image ends with its swapchain");
        Retire(_textures, handle.Index, handle.Generation);
    }
    public void Destroy(SamplerHandle handle) => Retire(_samplers, handle.Index, handle.Generation);
    public void Destroy(PipelineHandle handle) => Retire(_pipelines, handle.Index, handle.Generation);

    void Retire<T>(HandlePool<T> pool, uint index, uint generation) where T : class
    {
        OwnThread();
        _dying.Add(pool.Remove(index, generation));
    }

    internal BufferRecord Get(BufferHandle handle) => _buffers.Get(handle.Index, handle.Generation);
    internal TextureRecord Get(TextureHandle handle) => _textures.Get(handle.Index, handle.Generation);
    internal SamplerRecord Get(SamplerHandle handle) => _samplers.Get(handle.Index, handle.Generation);
    internal PipelineRecord Get(PipelineHandle handle) => _pipelines.Get(handle.Index, handle.Generation);

    /// <summary>Frees the driver's objects at once: only for records no frame uses.</summary>
    void Free(object record)
    {
        switch (record)
        {
            case BufferRecord b:
                Vma.vmaDestroyBuffer(_allocator, b.Buffer, b.Allocation);
                Account(b.Owner, -b.AllocatedBytes, -1);
                break;
            case TextureRecord t:
                Api.vkDestroyImageView(t.View);
                _textureNumbers.Back(t.Number);
                if (t.OfSwapchain) break;
                Vma.vmaDestroyImage(_allocator, t.Image, t.Allocation);
                Account(t.Owner, -t.AllocatedBytes, -1);
                break;
            case SamplerRecord s:
                Api.vkDestroySampler(s.Sampler);
                _samplerNumbers.Back(s.Number);
                break;
            case PipelineRecord p: Api.vkDestroyPipeline(p.Pipeline); break;
        }
    }

    /// <summary>Takes a swapchain's image out of the table; the caller has waited for the card.</summary>
    internal void ReleaseSwapchainImage(TextureHandle handle) => Free(_textures.Remove(handle.Index, handle.Generation));

    void EndResources()
    {
        foreach (object record in _buffers.Live.Concat<object>(_textures.Live).Concat(_samplers.Live).Concat(_pipelines.Live).ToList()) Free(record);
    }

    void Account(string owner, long bytes, int count)
    {
        _memory.TryGetValue(owner, out var sum);
        sum = (sum.Bytes + bytes, sum.Count + count);
        if (sum.Count == 0) _memory.Remove(owner);
        else _memory[owner] = sum;
    }

    internal static VkFormat Native(GpuFormat format) => format switch
    {
        GpuFormat.Rgba8 => VkFormat.R8G8B8A8Unorm,
        GpuFormat.Rgba8Srgb => VkFormat.R8G8B8A8Srgb,
        GpuFormat.Bgra8 => VkFormat.B8G8R8A8Unorm,
        GpuFormat.Bgra8Srgb => VkFormat.B8G8R8A8Srgb,
        GpuFormat.Rgba16F => VkFormat.R16G16B16A16Sfloat,
        GpuFormat.Depth32 => VkFormat.D32Sfloat,
        GpuFormat.R11G11B10F => VkFormat.B10G11R11UfloatPack32,
        GpuFormat.R8 => VkFormat.R8Unorm,
        _ => throw new GpuException("unknown format " + format),
    };

    internal static VkImageAspectFlags Aspect(GpuFormat format) => format == GpuFormat.Depth32 ? VkImageAspectFlags.Depth : VkImageAspectFlags.Color;

    static int PixelBytes(GpuFormat format) => format switch { GpuFormat.Rgba16F => 8, GpuFormat.R8 => 1, _ => 4 };
}
