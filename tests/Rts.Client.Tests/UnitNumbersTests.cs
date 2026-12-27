using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>
/// (R4) What 16,000 units cost the processor. What can be counted is asserted; the times are only said, and mean something in Release alone:
/// <c>dotnet test tests/Rts.Client.Tests -c Release --filter UnitNumbersTests --logger "console;verbosity=detailed"</c>.
/// </summary>
public class UnitNumbersTests(ITestOutputHelper output)
{
    const int Count = 16_000, Frames = 400;

    /// <summary>Two armies of all models on 800 map units, a tenth not solid.</summary>
    internal static SimSnapshot Battle(int tick)
    {
        BlueprintDb db = PoseTableTests.Db;
        SimSnapshot s = UnitSelectionTests.Few([.. Enumerable.Range(0, Count).Select(k =>
        {
            var random = new Random(k); // a test of the client, not the sim
            return (k % db.Count, new Vector3(100 + random.NextSingle() * 800 + tick * 0.3f, 0, 100 + random.NextSingle() * 800));
        })]);
        s.Tick = tick;
        for (int k = 0; k < Count; k++)
            (s.Units[k].Army, s.Units[k].Heading, s.Units[k].Flags) = (k % 2, k * 0.1f + tick * 0.05f, k % 10 == 0 ? UnitFlags.UnderConstruction : 0);
        return s;
    }

    [Theory]
    [InlineData("near", 40)]
    [InlineData("middle", 200)]
    [InlineData("all", 900)]
    public void OfABattle(string name, float away) => UnitGpu.Run(device =>
    {
        using var pipelines = new UnitPipelines(device, GpuFormat.Rgba8);
        using var units = new UnitPass(device, pipelines, PoseTableTests.Db, null);
        units.Pool.Fill(Enumerable.Range(0, PoseTableTests.Db.Count));
        using var poses = new PoseTable(PoseTableTests.Db, null, 0);
        device.EndLoading();
        SimSnapshot[] ticks = [Battle(1), Battle(2), Battle(3)];
        View At(int frame) => View.Of(new(500, 0, 500), Vector3.Normalize(new(frame * 0.0002f, 1, 0.7f)) * away, Vector3.UnitY, 0.9f, 16 / 9f, 0.1f, frame % 60 / 60f);

        double tick = 0;
        for (int i = 0; i < ticks.Length; i++)
        {
            poses.Build(ticks[i], i > 0 ? ticks[i - 1] : null);
            long bytes = units.TickBytes, start = Stopwatch.GetTimestamp();
            units.Update(poses, ticks[i]);
            tick = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Assert.Equal((i == 0 ? 2 : 1) * Count * Unsafe.SizeOf<UnitRow>(), units.TickBytes - bytes); // the first tick fills both tables
        }

        var drawn = new UnitDraws();
        var shading = new UnitDraws();
        var times = new double[Frames];
        long allocated = Allocations.Of(() =>
        {
            for (int frame = 0; frame < Frames; frame++)
            {
                View view = At(frame);
                var sun = new Sun { ToShadow = view.ToScreen, Direction = new(0, 1, 0, 0.2f) }; // as many again as the camera sees
                long start = Stopwatch.GetTimestamp();
                units.Selection.SetLevels(view, 1200);
                units.Selection.Select(view, drawn);
                units.Selection.SelectCasters(view, sun, shading);
                times[frame] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
        });
        Array.Sort(times);

        long before = units.FrameBytes;
        units.Choose(At(0), new Sun { ToShadow = At(0).ToScreen, Direction = new(0, 1, 0, 0.2f) }, 1080);
        long sent = units.FrameBytes - before;
        output.WriteLine($"{name}: {units.Selection.Count} solid, {units.Seen.Units} seen in {units.Seen.Groups} groups; a frame's selection {times[Frames / 2]:0.000} ms (95 of 100 under {times[Frames * 95 / 100]:0.000}), {sent / 1024.0:0.0} KB; a tick {tick:0.00} ms, {Count * Unsafe.SizeOf<UnitRow>() / 1e6:0.00} MB");
        Assert.Equal(0, allocated);
        Assert.InRange(sent, 1, 2 * (Count * sizeof(uint) + 2 * PoseTableTests.Db.Count * Unsafe.SizeOf<IndexedDraw>()));
        device.BeginFrame();
        device.EndFrame();
    });
}
