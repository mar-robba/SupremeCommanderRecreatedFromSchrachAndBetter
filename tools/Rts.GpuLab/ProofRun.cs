using System.Diagnostics;
using Rts.Gpu;
using Rts.GpuLab.Samples;

namespace Rts.GpuLab;

/// <summary>
/// Draws the proof scene without a window and measures it (decision DV1). The processor's time is that of a whole frame, from
/// BeginFrame to the end of EndFrame, less the waits for the card and less the scene's own work at a tick, told apart below it.
/// </summary>
static class ProofRun
{
    /// <summary>Returns the picture of the last frame. The first tenth of the frames is not measured.</summary>
    public static byte[] Run(GpuDevice device, ProofSample proof, int width, int height, int frames)
    {
        TextureHandle target = device.CreateTexture("lab", "picture", width, height, GpuFormat.Rgba8Srgb, GpuTextureUse.ColorTarget);
        using Sample sample = Sample.Start(proof, device, GpuFormat.Rgba8Srgb);
        device.EndLoading();
        List<double> whole = [], begin = [], record = [], send = [], waits = [], drawWaits = [], sendWaits = [], filling = [], sending = [], posing = [];
        var passes = new List<(string Name, List<double> Times)>();
        for (int frame = 0; frame < frames; frame++)
        {
            TimeSpan waited = device.Waited;
            long start = Stopwatch.GetTimestamp();
            GpuCommands commands = device.BeginFrame();
            long begun = Stopwatch.GetTimestamp();
            TimeSpan waitedBegin = device.Waited;
            sample.Draw(commands, target, frame);
            long recorded = Stopwatch.GetTimestamp();
            TimeSpan waitedDraw = device.Waited;
            device.EndFrame();
            long sent = Stopwatch.GetTimestamp();
            if (frame < frames / 10) continue;

            TimeSpan own = proof.Filling + proof.Sending + proof.Posing;
            begin.Add((Stopwatch.GetElapsedTime(start, begun) - (waitedBegin - waited)).TotalMilliseconds);
            record.Add((Stopwatch.GetElapsedTime(begun, recorded) - own).TotalMilliseconds);
            send.Add(Stopwatch.GetElapsedTime(recorded, sent).TotalMilliseconds);
            whole.Add(begin[^1] + record[^1] + send[^1]);
            // Only BeginFrame waits: the other two are zero on the card (2026-12-23), so nothing is taken off there; the line printed below would show a change.
            waits.Add((waitedBegin - waited).TotalMilliseconds);
            drawWaits.Add((waitedDraw - waitedBegin).TotalMilliseconds);
            sendWaits.Add((device.Waited - waitedDraw).TotalMilliseconds);
            if (proof.Filling > TimeSpan.Zero) (filling, sending) = ([.. filling, proof.Filling.TotalMilliseconds], [.. sending, proof.Sending.TotalMilliseconds]);
            if (proof.Matrices) posing.Add(proof.Posing.TotalMilliseconds);
            for (int i = 0; i < device.PassTimes.Count; i++)
            {
                if (passes.Count == i) passes.Add((device.PassTimes[i].Pass, []));
                passes[i].Times.Add(device.PassTimes[i].Milliseconds);
            }
        }
        Console.WriteLine($"{device.Adapter.Name}, {device.Adapter.Driver}; {width}x{height}, {proof.Tanks} tanks of {(proof.Detailed ? 300 : 60)} triangles, {(proof.Matrices ? "a matrix from the processor" : "rows of two ticks")}, {whole.Count} frames measured, validation {(device.Validating ? "ON" : "off")}");
        Say("processor, a frame", whole);
        Console.WriteLine($"    of it, medians: begin {At(begin, 0.5):0.000}, record {At(record, 0.5):0.000}, send {At(send, 0.5):0.000}");
        Say("waits for the card in BeginFrame", waits);
        Console.WriteLine($"    the longest while recording {drawWaits.Max():0.000} ms, in EndFrame {sendWaits.Max():0.000} ms");
        Say("a tick: rows by formula", filling);
        Say("a tick: Upload of the rows", sending);
        Say("each frame: matrices and their Upload", posing);
        foreach (var (name, times) in passes) Say($"card, {name}", times);
        byte[] pixels = device.Read(target);
        device.Destroy(target);
        return pixels;
    }

    static void Say(string what, List<double> times)
    {
        if (times.Count > 0) Console.WriteLine($"{what}: median {At(times, 0.5):0.000} ms, 99 % {At(times, 0.99):0.000} ms");
    }

    static double At(List<double> times, double part) => times.Order().ElementAt((int)(part * (times.Count - 1)));
}
