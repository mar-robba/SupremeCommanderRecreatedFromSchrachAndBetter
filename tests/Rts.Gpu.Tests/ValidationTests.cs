using Rts.Gpu;

namespace Rts.Gpu.Tests;

/// <summary>
/// "No message" proves something only if a mistake gives one: the mistakes are made here on purpose. One kind stays
/// unseen by the validation layer (1.4.341): a missing barrier on a buffer that shaders reach by its address.
/// </summary>
public class ValidationTests
{
    [Fact]
    public void AWrongUseIsReported()
    {
        List<GpuMessage> faults = CpuDevice.Faults(device =>
        {
            TextureHandle target = device.CreateTexture("test", "picture", 16, 16, GpuFormat.Rgba8, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
            device.UploadTexture(target, new byte[16 * 16 * 4]);
            device.Read(target, GpuUse.ColorTarget); // it is in use Sampled
            device.Destroy(target);
        });
        Assert.Contains(faults, f => f.Validation && f.Severity == GpuSeverity.Error && f.Text.Contains("VUID-"));
    }

    [Fact]
    public void TwoPassesOnOneTargetWithoutABarrierAreReported()
    {
        List<GpuMessage> faults = CpuDevice.Faults(device =>
        {
            TextureHandle target = device.CreateTexture("test", "picture", 16, 16, GpuFormat.Rgba8, GpuTextureUse.ColorTarget);
            GpuCommands commands = device.BeginFrame();
            commands.Barrier(target, GpuUse.Undefined, GpuUse.ColorTarget);
            for (int pass = 0; pass < 2; pass++)
            {
                commands.BeginPass("clear", target, System.Numerics.Vector4.One);
                commands.EndPass();
            }
            device.EndFrame();
            device.Destroy(target);
        });
        Assert.Contains(faults, f => f.Validation && f.Text.Contains("SYNC-HAZARD-WRITE-AFTER-WRITE"));
    }
}
