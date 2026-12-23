using System.Runtime.InteropServices;
using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// Data to the card and back. Uploads are copied into a ring of memory at once and recorded in their own list, which runs
/// before the next frame: what is uploaded while a frame is recorded is seen by that whole frame. A full ring sends its
/// list and waits for the oldest piece. Reads back wait for the card: tests, screenshots, never a normal frame.
/// </summary>
public sealed unsafe partial class GpuDevice
{
    BufferRecord? _ring;
    long _ringHead, _ringTail;
    readonly Queue<(ulong DoneAt, long Head)> _ringPieces = new();
    CommandList? _uploads;
    ulong _uploadSerial = 1;

    void StartTransfers(int ringBytes) => _ring = MakeBuffer("Rts.Gpu", "upload ring", ringBytes, VmaAllocationCreateFlags.HostAccessSequentialWrite);

    public void Upload<T>(BufferHandle buffer, long offset, ReadOnlySpan<T> data) where T : unmanaged
    {
        Enter();
        BufferRecord target = Get(buffer);
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(data);
        if (offset < 0 || offset + bytes.Length > target.Size)
            throw new GpuException($"upload of {bytes.Length} bytes at {offset} into buffer '{target.Name}' of {target.Size}");
        while (bytes.Length > 0)
        {
            int piece = (int)Math.Min(bytes.Length, _ring!.Size / 2);
            long at = Stage(bytes[..piece]);
            CommandList list = Uploads();
            if (target.LastUpload == _uploadSerial) Order(list.Buffer, GpuUse.CopyTarget, GpuUse.CopyTarget);
            target.LastUpload = _uploadSerial;
            if (target.Last == GpuUse.Undefined) target.Last = GpuUse.CopyTarget;
            var region = new VkBufferCopy { srcOffset = (ulong)at, dstOffset = (ulong)offset, size = (ulong)piece };
            Api.vkCmdCopyBuffer(list.Buffer, _ring.Buffer, target.Buffer, 1, &region);
            bytes = bytes[piece..];
            offset += piece;
        }
    }

    /// <summary>The first <paramref name="bytes"/> of a buffer into another, on the card: how a table grows. In the order of the uploads: with what was
    /// uploaded before it, and before the whole frame that is recorded.</summary>
    public void Copy(BufferHandle from, BufferHandle to, long bytes)
    {
        Enter();
        BufferRecord source = Written(Get(from)), target = Get(to);
        if (source == target) throw new GpuException($"buffer '{source.Name}' copied into itself");
        if (bytes <= 0 || bytes > source.Size || bytes > target.Size)
            throw new GpuException($"copy of {bytes} bytes from buffer '{source.Name}' of {source.Size} into '{target.Name}' of {target.Size}");
        CommandList list = Uploads();
        Order(list.Buffer, GpuUse.Undefined, GpuUse.CopySource); // whatever wrote it, the uploads of this list too
        Order(list.Buffer, GpuUse.Undefined, GpuUse.CopyTarget);
        var region = new VkBufferCopy { size = (ulong)bytes };
        Api.vkCmdCopyBuffer(list.Buffer, source.Buffer, target.Buffer, 1, &region);
        source.LastUpload = target.LastUpload = _uploadSerial; // an upload into either waits for this copy
        if (target.Last == GpuUse.Undefined) target.Last = GpuUse.CopyTarget;
    }

    /// <summary>Fills one level of a texture that no pass draws into. After the first level its number can be read.</summary>
    public void UploadTexture(TextureHandle texture, ReadOnlySpan<byte> pixels, int mip = 0)
    {
        Enter();
        TextureRecord target = Get(texture);
        if (target.Use != GpuTextureUse.Sampled) throw new GpuException($"upload into '{target.Name}': only a texture made as Sampled alone is filled by upload");
        int width = Math.Max(1, target.Width >> mip), height = Math.Max(1, target.Height >> mip), row = width * PixelBytes(target.Format);
        if (mip < 0 || mip >= target.Mips || pixels.Length != row * height)
            throw new GpuException($"upload of {pixels.Length} bytes into level {mip} of texture '{target.Name}', {width}x{height}");
        int rows = (int)Math.Min(height, _ring!.Size / 2 / row);
        if (rows == 0) throw new GpuException("the upload ring is smaller than two rows of the texture");
        // The first time every level: a shader reads a texture as a whole, and all its levels must be in one layout.
        var (from, levels) = target.Last == GpuUse.Undefined ? (0, target.Mips) : (mip, 1);
        ImageBarrier(Uploads().Buffer, target, GpuUse.Undefined, GpuUse.CopyTarget, from, levels);
        for (int y = 0; y < height; y += rows)
        {
            rows = Math.Min(rows, height - y);
            long at = Stage(pixels.Slice(y * row, rows * row));
            var region = new VkBufferImageCopy
            {
                bufferOffset = (ulong)at, imageSubresource = new VkImageSubresourceLayers(Aspect(target.Format), (uint)mip, 0, 1),
                imageOffset = new VkOffset3D(0, y, 0), imageExtent = new VkExtent3D(width, rows, 1),
            };
            Api.vkCmdCopyBufferToImage(Uploads().Buffer, _ring.Buffer, target.Image, VkImageLayout.TransferDstOptimal, 1, &region);
        }
        ImageBarrier(Uploads().Buffer, target, GpuUse.CopyTarget, GpuUse.Sampled, from, levels);
        if (target.Last == GpuUse.Undefined) target.Last = GpuUse.Sampled;
    }

    /// <summary>Fills a rectangle of a texture that was filled whole before; the rest of it stays. Only the first level: for a texture that has one.</summary>
    public void UploadTexture(TextureHandle texture, ReadOnlySpan<byte> pixels, int x, int y, int width, int height)
    {
        Enter();
        TextureRecord target = Get(texture);
        if (target.Last != GpuUse.Sampled || target.Mips > 1) throw new GpuException($"upload into a part of '{target.Name}': it must have one level, and be filled whole first");
        int row = width * PixelBytes(target.Format);
        if (x < 0 || y < 0 || width <= 0 || height <= 0 || x + width > target.Width || y + height > target.Height || pixels.Length != row * height || pixels.Length > _ring!.Size / 2)
            throw new GpuException($"upload of {pixels.Length} bytes into {width}x{height} at {x},{y} of texture '{target.Name}', {target.Width}x{target.Height}");
        long at = Stage(pixels);
        VkCommandBuffer list = Uploads().Buffer;
        ImageBarrier(list, target, GpuUse.Sampled, GpuUse.CopyTarget, 0, 1); // not from Undefined: that would lose the rest
        var region = new VkBufferImageCopy
        {
            bufferOffset = (ulong)at, imageSubresource = new VkImageSubresourceLayers(Aspect(target.Format), 0, 0, 1),
            imageOffset = new VkOffset3D(x, y, 0), imageExtent = new VkExtent3D(width, height, 1),
        };
        Api.vkCmdCopyBufferToImage(list, _ring.Buffer, target.Image, VkImageLayout.TransferDstOptimal, 1, &region);
        ImageBarrier(list, target, GpuUse.CopyTarget, GpuUse.Sampled, 0, 1);
    }

    /// <summary>Copies into the ring and returns the place. May send the open list: call it before <see cref="Uploads"/>.</summary>
    long Stage(ReadOnlySpan<byte> bytes)
    {
        long size = _ring!.Size;
        long start = (_ringHead + 15) & ~15L;
        if (start % size + bytes.Length > size) start += size - start % size;
        while (start + bytes.Length - _ringTail > size)
        {
            if (_ringPieces.Count == 0)
            {
                if (_uploads == null) { _ringTail = start; break; }
                Breadcrumb("upload ring full", bytes.Length);
                FlushUploads();
            }
            var (doneAt, head) = _ringPieces.Dequeue();
            WaitFor(doneAt);
            _ringTail = head;
        }
        _ringHead = start + bytes.Length;
        long at = start % size;
        bytes.CopyTo(new Span<byte>((byte*)_ring.Mapped + at, bytes.Length));
        Check(Vma.vmaFlushAllocation(_allocator, _ring.Allocation, (ulong)at, (ulong)bytes.Length), "vmaFlushAllocation");
        return at;
    }

    CommandList Uploads()
    {
        if (_uploads != null) return _uploads;
        _uploads = RentList("uploads");
        // Earlier frames may still read or write what is about to be filled.
        Order(_uploads.Buffer, GpuUse.Undefined, GpuUse.CopyTarget);
        return _uploads;
    }

    CommandList? TakeUploads()
    {
        CommandList? list = _uploads;
        if (list == null) return null;
        Order(list.Buffer, GpuUse.CopyTarget, GpuUse.Undefined);
        _uploads = null;
        _uploadSerial++;
        _ringPieces.Enqueue((_submitted + 1, _ringHead));
        return list;
    }

    void FlushUploads()
    {
        if (TakeUploads() is { } list) Submit(list, null);
    }

    public byte[] Read(BufferHandle buffer)
    {
        Enter();
        BufferRecord source = Written(Get(buffer));
        return ReadBack(source.Size, (list, target) =>
        {
            Order(list, source.Last, GpuUse.CopySource);
            var region = new VkBufferCopy { size = (ulong)source.Size };
            Api.vkCmdCopyBuffer(list, source.Buffer, target, 1, &region);
        });
    }

    /// <summary>The pixels of one level of a texture as its format has them (four bytes, Rgba16F eight), rows from the top.</summary>
    public byte[] Read(TextureHandle texture, int mip = 0)
    {
        Enter();
        TextureRecord source = Written(Get(texture));
        if (source.Samples > 1) throw new GpuException($"read back of '{source.Name}', which has {source.Samples} samples: read what it is resolved into");
        if (mip < 0 || mip >= source.Mips) throw new GpuException($"texture '{source.Name}' has no level {mip}");
        int width = Math.Max(1, source.Width >> mip), height = Math.Max(1, source.Height >> mip);
        return ReadBack((long)width * height * PixelBytes(source.Format), (list, target) =>
        {
            ImageBarrier(list, source, source.Last, GpuUse.CopySource, mip, 1);
            var region = new VkBufferImageCopy
            {
                imageSubresource = new VkImageSubresourceLayers(Aspect(source.Format), (uint)mip, 0, 1), imageExtent = new VkExtent3D(width, height, 1),
            };
            Api.vkCmdCopyImageToBuffer(list, source.Image, VkImageLayout.TransferSrcOptimal, target, 1, &region);
            ImageBarrier(list, source, GpuUse.CopySource, source.Last, mip, 1);
        });
    }

    static T Written<T>(T record) where T : UsedRecord =>
        record.Last != GpuUse.Undefined ? record : throw new GpuException($"read back of '{record.Name}', and nothing was written into it");

    byte[] ReadBack(long size, Action<VkCommandBuffer, VkBuffer> copy)
    {
        if (_frameList != null) throw new GpuException("a read back waits for the card: not inside a frame");
        BufferRecord target = MakeBuffer("Rts.Gpu", "read back", size, VmaAllocationCreateFlags.HostAccessRandom);
        try
        {
            FlushUploads();
            CommandList list = RentList("read back");
            copy(list.Buffer, target.Buffer);
            Order(list.Buffer, GpuUse.CopyTarget, GpuUse.HostRead);
            Submit(list, null);
            WaitFor(_submitted);
            Check(Vma.vmaInvalidateAllocation(_allocator, target.Allocation, 0, (ulong)size), "vmaInvalidateAllocation");
            return new ReadOnlySpan<byte>((void*)target.Mapped, (int)size).ToArray();
        }
        finally
        {
            // Also after a loss: it must not be reported as a resource somebody forgot.
            _dying.Add(target);
            MarkDead();
            Collect();
        }
    }

    void EndTransfers()
    {
        if (_ring != null) Free(_ring);
        if (_markers != null) Free(_markers);
    }
}
