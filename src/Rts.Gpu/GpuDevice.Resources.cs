using System.Runtime.CompilerServices;
using Vortice.Vulkan;

namespace Rts.Gpu;

public enum GpuFormat { Rgba8, Rgba8Srgb, Bgra8, Bgra8Srgb, Depth32 }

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
    public int Width, Height, Mips;
    public long AllocatedBytes;
    public bool OfSwapchain;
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

    IEnumerable<string> LiveResources() =>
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

    public TextureHandle CreateTexture(string owner, string name, int width, int height, GpuFormat format, GpuTextureUse use, int mips = 1)
    {
        Enter();
        if (width <= 0 || height <= 0) throw new GpuException($"texture '{name}' of {owner}: size {width}x{height}");
        var usage = VkImageUsageFlags.TransferSrc | VkImageUsageFlags.TransferDst;
        if ((use & GpuTextureUse.Sampled) != 0) usage |= VkImageUsageFlags.Sampled;
        if ((use & GpuTextureUse.ColorTarget) != 0) usage |= VkImageUsageFlags.ColorAttachment;
        if ((use & GpuTextureUse.DepthTarget) != 0) usage |= VkImageUsageFlags.DepthStencilAttachment;
        var info = new VkImageCreateInfo
        {
            imageType = VkImageType.Image2D, format = Native(format), extent = new VkExtent3D(width, height, 1), mipLevels = (uint)mips, arrayLayers = 1,
            samples = VkSampleCountFlags.Count1, tiling = VkImageTiling.Optimal, usage = usage, sharingMode = VkSharingMode.Exclusive,
        };
        var allocation = new VmaAllocationCreateInfo { usage = VmaMemoryUsage.Auto };
        var record = new TextureRecord { Name = name, Owner = owner, Width = width, Height = height, Mips = mips, Format = format, Use = use };
        VmaAllocationInfo got;
        Check(Vma.vmaCreateImage(_allocator, &info, &allocation, out record.Image, out record.Allocation, out got), $"texture '{name}' of {owner}, {width}x{height}");
        Account(owner, record.AllocatedBytes = (long)got.size, 1);
        Vma.vmaSetAllocationName(_allocator, record.Allocation, $"{owner}/{name}");
        try { return AddTexture(record); }
        catch
        {
            Free(record);
            throw;
        }
    }

    /// <summary>The common end of a texture of ours and of a swapchain image: view, names, number.</summary>
    internal TextureHandle AddTexture(TextureRecord record)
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
        var (index, generation) = _textures.Add(record);
        return new TextureHandle(index, generation);
    }

    /// <summary>How a texture is read: smooth or by pixel, repeated or held at the edge.</summary>
    public SamplerHandle CreateSampler(string name, bool linear, bool repeat)
    {
        Enter();
        var filter = linear ? VkFilter.Linear : VkFilter.Nearest;
        var address = repeat ? VkSamplerAddressMode.Repeat : VkSamplerAddressMode.ClampToEdge;
        var info = new VkSamplerCreateInfo
        {
            magFilter = filter, minFilter = filter, mipmapMode = linear ? VkSamplerMipmapMode.Linear : VkSamplerMipmapMode.Nearest,
            addressModeU = address, addressModeV = address, addressModeW = address, maxLod = 16,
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
        GpuFormat.Depth32 => VkFormat.D32Sfloat,
        _ => throw new GpuException("unknown format " + format),
    };

    internal static VkImageAspectFlags Aspect(GpuFormat format) => format == GpuFormat.Depth32 ? VkImageAspectFlags.Depth : VkImageAspectFlags.Color;

    /// <summary>Every format of <see cref="GpuFormat"/> takes four bytes a pixel.</summary>
    internal const int PixelBytes = 4;
}
