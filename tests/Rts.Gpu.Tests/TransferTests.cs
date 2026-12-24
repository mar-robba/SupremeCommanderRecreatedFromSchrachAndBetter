using Rts.Gpu;

namespace Rts.Gpu.Tests;

/// <summary>Uploads through a ring of memory smaller than what passes through it, and reads back.</summary>
public class TransferTests
{
    static byte[] Bytes(int count, int seed) => Enumerable.Range(0, count).Select(i => (byte)(i * 31 + i / 251 + seed)).ToArray();

    [Fact]
    public void ABufferLargerThanTheRingArrivesWhole() => CpuDevice.Run(device =>
    {
        BufferHandle buffer = device.CreateBuffer("test", "large", 100_000);
        byte[] data = Bytes(99_000, 1);
        device.Upload<byte>(buffer, 0, new byte[100_000]);
        device.Upload<byte>(buffer, 1000, data);
        Assert.Equal([.. new byte[1000], .. data], device.Read(buffer));
        Assert.Contains("upload of 2 bytes at 99999", Assert.Throws<GpuException>(() => device.Upload<byte>(buffer, 99_999, [1, 2])).Message);
        device.Destroy(buffer);
    }, ringBytes: 4096);

    [Fact]
    public void OfTwoUploadsToOnePlaceTheLastWins() => CpuDevice.Run(device =>
    {
        // Both in one list: without an order between them validation reports it.
        BufferHandle buffer = device.CreateBuffer("test", "twice", 256);
        device.Upload<byte>(buffer, 0, Bytes(256, 1));
        device.Upload<byte>(buffer, 0, Bytes(256, 2));
        Assert.Equal(Bytes(256, 2), device.Read(buffer));
        device.Destroy(buffer);
    });

    /// <summary>All in one list: without the order between them validation reports it.</summary>
    [Fact]
    public void ACopyTakesWhatWasUploadedBeforeIt() => CpuDevice.Run(device =>
    {
        BufferHandle small = device.CreateBuffer("test", "small", 256), large = device.CreateBuffer("test", "large", 512);
        device.Upload<byte>(large, 0, Bytes(512, 9));
        device.Upload<byte>(small, 0, Bytes(256, 1));
        device.Copy(small, large, 200);
        device.Upload<byte>(small, 0, Bytes(256, 2));
        device.Upload<byte>(large, 100, Bytes(50, 3));
        Assert.Equal([.. Bytes(256, 1)[..100], .. Bytes(50, 3), .. Bytes(256, 1)[150..200], .. Bytes(512, 9)[200..]], device.Read(large));
        Assert.Equal(Bytes(256, 2), device.Read(small));

        // Into a new buffer, and the old one goes at once: it lives until the card has copied.
        BufferHandle grown = device.CreateBuffer("test", "grown", 1024), empty = device.CreateBuffer("test", "empty", 256);
        device.Copy(small, grown, 256);
        device.Destroy(small);
        Assert.Equal(Bytes(256, 2), device.Read(grown)[..256]);

        Assert.Equal("buffer 'large' copied into itself", Assert.Throws<GpuException>(() => device.Copy(large, large, 8)).Message);
        Assert.Equal("copy of 600 bytes from buffer 'large' of 512 into 'grown' of 1024", Assert.Throws<GpuException>(() => device.Copy(large, grown, 600)).Message);
        Assert.Equal("copy of 300 bytes from buffer 'large' of 512 into 'empty' of 256", Assert.Throws<GpuException>(() => device.Copy(large, empty, 300)).Message);
        Assert.Contains("nothing was written into it", Assert.Throws<GpuException>(() => device.Copy(empty, large, 8)).Message);
        foreach (BufferHandle buffer in (BufferHandle[])[large, grown, empty]) device.Destroy(buffer);
    });

    [Fact]
    public void TheRingWrapsManyTimes() => CpuDevice.Run(device =>
    {
        var buffers = new BufferHandle[7];
        for (int i = 0; i < buffers.Length; i++) buffers[i] = device.CreateBuffer("test", "b" + i, 1000);
        for (int frame = 0; frame < 40; frame++)
        {
            device.BeginFrame();
            // Up to 7,000 bytes a frame: some frames fit in the ring, some fill it before they are sent.
            for (int i = 0; i <= frame % 7; i++) device.Upload<byte>(buffers[i], 0, Bytes(1000, frame + i));
            device.EndFrame();
        }
        // Frame 39 filled buffers 0 to 4; frame 34 was the last to fill 5 and 6.
        for (int i = 0; i < 7; i++) Assert.Equal(Bytes(1000, (i <= 4 ? 39 : 34) + i), device.Read(buffers[i]));
        foreach (BufferHandle buffer in buffers) device.Destroy(buffer);
    }, ringBytes: 4096);

    [Fact]
    public void APartOfATextureIsFilledAndTheRestStays() => CpuDevice.Run(device =>
    {
        TextureHandle texture = device.CreateTexture("test", "parts", 21, 9, GpuFormat.R8, GpuTextureUse.Sampled);
        Assert.Throws<GpuException>(() => device.UploadTexture(texture, new byte[6], 1, 1, 3, 2)); // not filled whole yet
        byte[] all = Enumerable.Range(0, 21 * 9).Select(i => (byte)i).ToArray();
        device.UploadTexture(texture, all);
        foreach (var (x, y, w, h) in ((int, int, int, int)[])[(5, 2, 7, 3), (18, 8, 3, 1), (6, 3, 2, 6)])
        {
            byte[] part = Enumerable.Range(0, w * h).Select(i => (byte)(200 + i + x)).ToArray();
            device.UploadTexture(texture, part, x, y, w, h);
            for (int i = 0; i < part.Length; i++) all[(y + i / w) * 21 + x + i % w] = part[i];
        }
        Assert.Equal(all, device.Read(texture));
        Assert.Throws<GpuException>(() => device.UploadTexture(texture, new byte[6], 19, 1, 3, 2));
        Assert.Throws<GpuException>(() => device.UploadTexture(texture, new byte[5], 1, 1, 3, 2));
        device.Destroy(texture);
    });

    [Fact]
    public void EveryLevelOfATextureKeepsItsPixels() => CpuDevice.Run(device =>
    {
        TextureHandle texture = device.CreateTexture("test", "levels", 64, 16, GpuFormat.Rgba8, GpuTextureUse.Sampled, mips: 7);
        for (int mip = 0; mip < 7; mip++) device.UploadTexture(texture, Bytes((64 >> mip) * Math.Max(1, 16 >> mip) * 4, mip), mip);
        for (int mip = 6; mip >= 0; mip--) Assert.Equal(Bytes((64 >> mip) * Math.Max(1, 16 >> mip) * 4, mip), device.Read(texture, mip));
        Assert.Throws<GpuException>(() => device.UploadTexture(texture, new byte[4], 7));
        device.Destroy(texture);
    }, ringBytes: 1024); // the first level alone takes 4,096 bytes
}
