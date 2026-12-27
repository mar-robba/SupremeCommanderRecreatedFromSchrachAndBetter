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
            var region = new VkBufferCopy { srcOffset = (ulong)at, dstOffset = (ulong)offset, size = (ulong)piece };
            Api.vkCmdCopyBuffer(list.Buffer, _ring.Buffer, target.Buffer, 1, &region);
            bytes = bytes[piece..];
            offset += piece;
        }
    }

    /// <summary>Fills one level of a texture. After it that level is in use <see cref="GpuUse.Sampled"/>.</summary>
    public void UploadTexture(TextureHandle texture, ReadOnlySpan<byte> pixels, int mip = 0)
    {
        Enter();
        TextureRecord target = Get(texture);
        int width = Math.Max(1, target.Width >> mip), height = Math.Max(1, target.Height >> mip), row = width * PixelBytes;
        if (mip < 0 || mip >= target.Mips || pixels.Length != row * height)
            throw new GpuException($"upload of {pixels.Length} bytes into level {mip} of texture '{target.Name}', {width}x{height}");
        int rows = (int)Math.Min(height, _ring!.Size / 2 / row);
        if (rows == 0) throw new GpuException("the upload ring is smaller than two rows of the texture");
        ImageBarrier(Uploads().Buffer, target, GpuUse.Undefined, GpuUse.CopyTarget, mip, 1);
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
        ImageBarrier(Uploads().Buffer, target, GpuUse.CopyTarget, GpuUse.Sampled, mip, 1);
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

    /// <summary>The bytes of a buffer. <paramref name="use"/>: its last use.</summary>
    public byte[] Read(BufferHandle buffer, GpuUse use)
    {
        BufferRecord source = Get(buffer);
        return ReadBack(source.Size, (list, target) =>
        {
            Order(list, use, GpuUse.CopySource);
            var region = new VkBufferCopy { size = (ulong)source.Size };
            Api.vkCmdCopyBuffer(list, source.Buffer, target, 1, &region);
        });
    }

    /// <summary>The pixels of one level of a texture, four bytes each, rows from the top. It stays in <paramref name="use"/>.</summary>
    public byte[] Read(TextureHandle texture, GpuUse use, int mip = 0)
    {
        TextureRecord source = Get(texture);
        if (mip < 0 || mip >= source.Mips) throw new GpuException($"texture '{source.Name}' has no level {mip}");
        int width = Math.Max(1, source.Width >> mip), height = Math.Max(1, source.Height >> mip);
        return ReadBack((long)width * height * PixelBytes, (list, target) =>
        {
            ImageBarrier(list, source, use, GpuUse.CopySource, mip, 1);
            var region = new VkBufferImageCopy
            {
                imageSubresource = new VkImageSubresourceLayers(Aspect(source.Format), (uint)mip, 0, 1), imageExtent = new VkExtent3D(width, height, 1),
            };
            Api.vkCmdCopyImageToBuffer(list, source.Image, VkImageLayout.TransferSrcOptimal, target, 1, &region);
            ImageBarrier(list, source, GpuUse.CopySource, use, mip, 1);
        });
    }

    byte[] ReadBack(long size, Action<VkCommandBuffer, VkBuffer> copy)
    {
        Enter();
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
