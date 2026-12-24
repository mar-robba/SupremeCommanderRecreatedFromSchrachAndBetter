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
        Assert.Equal([.. new byte[1000], .. data], device.Read(buffer, GpuUse.CopyTarget));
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
        Assert.Equal(Bytes(256, 2), device.Read(buffer, GpuUse.CopyTarget));
        device.Destroy(buffer);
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
        for (int i = 0; i < 7; i++) Assert.Equal(Bytes(1000, (i <= 4 ? 39 : 34) + i), device.Read(buffers[i], GpuUse.CopyTarget));
        foreach (BufferHandle buffer in buffers) device.Destroy(buffer);
    }, ringBytes: 4096);

    [Fact]
    public void EveryLevelOfATextureKeepsItsPixels() => CpuDevice.Run(device =>
    {
        TextureHandle texture = device.CreateTexture("test", "levels", 64, 16, GpuFormat.Rgba8, GpuTextureUse.Sampled, mips: 7);
        for (int mip = 0; mip < 7; mip++) device.UploadTexture(texture, Bytes((64 >> mip) * Math.Max(1, 16 >> mip) * 4, mip), mip);
        for (int mip = 6; mip >= 0; mip--) Assert.Equal(Bytes((64 >> mip) * Math.Max(1, 16 >> mip) * 4, mip), device.Read(texture, GpuUse.Sampled, mip));
        Assert.Throws<GpuException>(() => device.UploadTexture(texture, new byte[4], 7));
        device.Destroy(texture);
    }, ringBytes: 1024); // the first level alone takes 4,096 bytes

    [Fact]
    public void APictureFileKeepsItsPixels()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "round-trip.png");
        byte[] pixels = Bytes(17 * 5 * 4, 3);
        PngFile.Write(file, 17, 5, pixels);
        var (width, height, read) = PngFile.Read(file);
        Assert.Equal((17, 5), (width, height));
        Assert.Equal(pixels, read);
    }
}
