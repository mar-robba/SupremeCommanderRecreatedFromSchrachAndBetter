using System.Diagnostics;
using Rts.Gpu;
using Rts.GpuLab.Samples;

namespace Rts.Gpu.Tests;

/// <summary>GPU times, and the end of a device that is lost or silent. Both are simulated: never provoke a real one.</summary>
public class FrameTests
{
    internal static void DrawFrames(GpuDevice device, int count)
    {
        TextureHandle target = device.CreateTexture("test", "picture", 32, 32, GpuFormat.Rgba8Srgb, GpuTextureUse.ColorTarget);
        using Sample sample = Sample.Create("compute", device, GpuFormat.Rgba8Srgb);
        try
        {
            for (int i = 0; i < count; i++)
            {
                sample.Draw(device.BeginFrame(), target, i);
                device.EndFrame();
            }
        }
        finally { device.Destroy(target); }
    }

    [Fact]
    public void EveryPassHasATime() => CpuDevice.Run(device =>
    {
        DrawFrames(device, GpuDevice.FramesInFlight + 1);
        Assert.Equal(["fill cells", "show cells"], device.PassTimes.Select(t => t.Pass));
        Assert.All(device.PassTimes, t => Assert.InRange(t.Milliseconds, 0.0001, 10_000));
    });

    [Fact]
    public void ALostDeviceIsReportedOnceAndEndsEverything()
    {
        var reports = new List<GpuLostReport>();
        List<GpuMessage> faults = CpuDevice.Faults(device =>
        {
            device.Lost += reports.Add;
            DrawFrames(device, 3);
            device.Breadcrumb("map loaded", 7);
            device.SimulateLoss();
            Assert.Throws<GpuDeviceLostException>(() => DrawFrames(device, 1));
            Assert.Throws<GpuDeviceLostException>(() => device.BeginFrame());
            Assert.Throws<GpuDeviceLostException>(() => device.CreateBuffer("test", "late", 4));
            Assert.Throws<GpuDeviceLostException>(device.WaitIdle);
        });
        GpuLostReport report = Assert.Single(reports);
        Assert.Contains("vkQueueSubmit2", report.Reason);
        Assert.Equal(4, report.Frame);
        Assert.Contains(report.Passes, p => p is { Frame: 4, Pass: "show cells" });
        Assert.Contains(report.Breadcrumbs, b => b.EndsWith("map loaded 7"));
        Assert.Contains(report.Memory, m => m.Owner == "lab");
        Assert.Contains("GRAPHICS DEVICE LOST", Assert.Single(faults).Text); // and no resource counted as forgotten
    }

    [Fact]
    public void AHandlerOfTheLossThatFailsHidesNothing()
    {
        int told = 0;
        List<GpuMessage> faults = CpuDevice.Faults(device =>
        {
            device.Lost += _ => throw new IOException("the disk is full");
            device.Lost += _ => told++;
            device.SimulateLoss();
            Assert.Throws<GpuDeviceLostException>(() => DrawFrames(device, 1));
        });
        Assert.Equal(1, told);
        Assert.Equal(2, faults.Count);
        Assert.Contains("GRAPHICS DEVICE LOST", faults[0].Text);
        Assert.Contains("the disk is full", faults[1].Text);
    }

    [Fact]
    public void APassThatEndedIsNoSuspectOfALossOutsideAFrame() => CpuDevice.Faults(device =>
    {
        TextureHandle target = device.CreateTexture("test", "t", 8, 8, GpuFormat.Rgba8Srgb, GpuTextureUse.ColorTarget);
        GpuCommands commands = device.BeginFrame();
        commands.Pass("clear").Color(target, System.Numerics.Vector4.One).Begin();
        commands.EndPass();
        device.EndFrame();
        device.WaitIdle();
        device.SimulateLoss();
        Assert.Empty(Assert.Throws<GpuDeviceLostException>(() => device.Read(target)).Report.Passes);
        device.Destroy(target);
    });

    [Fact]
    public void APassThatEndedIsNoSuspectOfASilence() => CpuDevice.Faults(device =>
    {
        DrawFrames(device, 1);
        device.SimulateHang();
        device.HangSeconds = 2; // the picture of 32 pixels ends in it, and nothing asked the card since
        Assert.Empty(Assert.Throws<GpuDeviceLostException>(device.WaitIdle).Report.Passes);
    });

    [Fact]
    public void ASilentCardIsALossNotAFreeze()
    {
        var clock = Stopwatch.StartNew();
        List<GpuMessage> faults = CpuDevice.Faults(device =>
        {
            DrawFrames(device, 1);
            device.HangSeconds = 0.05;
            device.SimulateHang();
            GpuLostReport report = Assert.Throws<GpuDeviceLostException>(device.WaitIdle).Report;
            Assert.Contains("did not answer for 0", report.Reason);
            Assert.Throws<GpuDeviceLostException>(() => device.BeginFrame());
        });
        Assert.Contains("GRAPHICS DEVICE LOST", Assert.Single(faults).Text);
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 10);
    }

    [Fact]
    public void ASilentCardDoesNotFreezeTheEnd()
    {
        List<GpuMessage> faults = CpuDevice.Faults(device =>
        {
            DrawFrames(device, 1);
            device.HangSeconds = 0.05;
            device.SimulateHang();
        });
        Assert.Contains("GRAPHICS DEVICE LOST", Assert.Single(faults).Text);
    }

    [Theory]
    [InlineData(5, 4, GpuPassState.NotStarted)]
    [InlineData(7, 4, GpuPassState.Running)]
    [InlineData(7, 7, GpuPassState.Finished)]
    public void AMarkerTellsHowFarThePassGot(uint begun, uint ended, GpuPassState state) => Assert.Equal(state, GpuLostReport.StateOf(7, begun, ended));
}
