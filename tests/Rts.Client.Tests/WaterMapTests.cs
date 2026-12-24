using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Platform;
using Rts.Sim.Map;

namespace Rts.Client.Tests;

/// <summary>(VK6) The tables of a map's water, and the foam that ships leave, on the processor-only driver.</summary>
[Collection("HotkeyTable")] // WaterSky and FrameView.Current are of the whole process
public class WaterMapTests
{
    private const int Width = 160, Height = 128; // 3 x 2 squares, the last column half as wide
    private const float Level = 5;

    /// <summary>Land at 8 with one lake: wet corners from 70,10 to 90,30.</summary>
    private static Terrain Lake(int width = Width, int height = Height)
    {
        var heights = new float[(width + 1) * (height + 1)];
        for (int z = 0; z <= height; z++)
        for (int x = 0; x <= width; x++) heights[z * (width + 1) + x] = x is >= 70 and <= 90 && z is >= 10 and <= 30 ? 2 : 8;
        return new Terrain(width, height, heights, Level, [], [], 1);
    }

    [Fact]
    public void OnlySquaresWithWaterAreKeptAndTheirWetPartIsTight()
    {
        var tile = Assert.Single(WaterMap.Wet(Lake().Heights, Width, Height, Level));
        Assert.Equal((new Vector2(64, 0), new Vector2(64, 64)), (tile.Corner, tile.Size));
        Assert.Equal((new Vector2(69, 9), new Vector2(91, 31)), (tile.WetLow, tile.WetHigh)); // the cells round a wet corner are wet in part
        Assert.Empty(WaterMap.Wet(Lake().Heights, Width, Height, 1));
        var all = WaterMap.Wet(new float[(Width + 1) * (Height + 1)], Width, Height, Level);
        Assert.Equal(6, all.Length);
        Assert.Equal((new Vector2(128, 64), new Vector2(32, 64)), (all[5].Corner, all[5].Size));
        Assert.Equal(new Vector2(Width, Height), all[5].WetHigh);
    }

    /// <summary>The box on the screen against 100 x 100 points of the rectangle, for cameras that see all of it, a part, or have it round them.</summary>
    [Fact]
    public void TheBoxOnTheScreenHoldsAllWaterInSightAndNoMore()
    {
        var random = new Random(7);
        int seen = 0, cut = 0, none = 0;
        for (int n = 0; n < 400; n++)
        {
            float Next(float from, float to) => from + (to - from) * random.NextSingle();
            var target = new Vector3(Next(0, 160), Level, Next(0, 128));
            float distance = Next(6, 200), tilt = Next(0.3f, 1.4f), turn = Next(0, 6.28f);
            var from = target + distance * new Vector3(MathF.Cos(tilt) * MathF.Cos(turn), MathF.Sin(tilt), MathF.Cos(tilt) * MathF.Sin(turn));
            var view = FrameView.Of(new Camera3(from, target, Vector3.UnitY, 45, Projection.Perspective), 0.5f, 5000, 1920, 1080);
            Vector2 low = new(69, 9), high = new(91, 31), least = Vector2.One, most = Vector2.Zero;
            for (int i = 0; i <= 100; i++)
            for (int j = 0; j <= 100; j++)
            {
                if (!view.WorldToScreen(new Vector3(low.X + (high.X - low.X) * i / 100, Level, low.Y + (high.Y - low.Y) * j / 100), out Vector2 at)) continue;
                at /= new Vector2(1920, 1080);
                if (at.X is < 0 or > 1 || at.Y is < 0 or > 1) continue;
                (least, most) = (Vector2.Min(least, at), Vector2.Max(most, at));
            }
            var box = WaterMap.Cover(view.ViewProj, low, high, Level);
            if (most.X < least.X) { none++; if (box is { } thin) Assert.True((thin.To - thin.From) is { X: < 0.1f } or { Y: < 0.1f }, "a box where nothing is seen"); continue; }
            Assert.NotNull(box);
            seen++;
            if (least.X < 0.01f || most.X > 0.99f || least.Y < 0.01f || most.Y > 0.99f) cut++;
            float slack = 0.1f; // of the points: 1/100 of a side, wide on the screen when the camera is close
            Assert.True(box.Value.From.X <= least.X + 1e-4f && box.Value.From.Y <= least.Y + 1e-4f && box.Value.To.X >= most.X - 1e-4f && box.Value.To.Y >= most.Y - 1e-4f, $"camera {n}: water outside the box");
            Assert.True(box.Value.From.X > least.X - slack && box.Value.From.Y > least.Y - slack && box.Value.To.X < most.X + slack && box.Value.To.Y < most.Y + slack, $"camera {n}: the box is too wide");
        }
        Assert.True(seen > 100 && cut > 50 && none > 50, $"{seen} seen, {cut} cut, {none} not in sight");
    }

    /// <summary>Two stamps that overlap, one at the edge of the map, one outside, one smaller than a cell: a cell keeps the foam that lasts longest, whatever the order,
    /// and foam laid later lasts longer. A map over 1024 has wider cells.</summary>
    [Theory]
    [InlineData(Width, 2)]
    [InlineData(2048, 1)]
    public void AStampLeavesFoamThatLastsByItsStrength(int width, int cells)
    {
        (Vector2 At, float Radius, float Strength)[] first = [(new(80, 20), 6, 0.8f), (new(84, 20), 3, 1.5f), (new(0, 64), 4, 1), (new(-50, 20), 5, 1), (new(30.2f, 100.1f), 0.05f, 1)], later = [(new(82, 22), 5, 0.5f)];
        uint[] forward = Cells(width, first, later), backward = Cells(width, [.. first.Reverse()], later);
        Assert.Equal(forward, backward);
        int foamy = 0;
        for (int z = 0; z < Height * cells; z++)
        for (int x = 0; x < width * cells; x++)
        {
            float gone = Math.Max(Gone(first, 10), Gone(later, 13)), found = forward[z * width * cells + x] / 4096f, most = Math.Max(gone, found);
            if (gone > 0) foamy++;
            // The card and the processor round differently: foam that is gone the moment it is laid counts as none on one of them.
            bool atOnce = Math.Min(gone, found) == 0 && (MathF.Abs(most - 10) < 0.05f || MathF.Abs(most - 13) < 0.05f);
            Assert.True(MathF.Abs(gone - found) < 0.05f || atOnce, $"cell {x}, {z}: foam until {found}, expected {gone}");

            float Gone((Vector2 At, float Radius, float Strength)[] stamps, float time)
            {
                float longest = 0;
                foreach (var (at, radius, strength) in stamps)
                {
                    float r = Math.Clamp((Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f) / cells, at) / Math.Max(radius, 1f / cells) - 0.35f) / 0.65f, 0, 1);
                    float foam = Math.Min(strength, 1) * (1 - r * r * (3 - 2 * r));
                    if (foam > WaterSkyMath.WakeFloor) longest = Math.Max(longest, time + WaterSkyMath.WakeLife * (1 - MathF.Log(foam) / MathF.Log(WaterSkyMath.WakeFloor)));
                }
                return longest;
            }
        }
        Assert.InRange(foamy, 113 * cells * cells, 163 * cells * cells); // a disc of radius 6 is 113 square units
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WakeReadParameters { public ulong Cells, Points, Foam; public WakeGrid Grid; }

    /// <summary>What the surface reads: full in the middle, half way at the rim, between two cells the mean of them, gone after its life, none beside it.</summary>
    [Fact]
    public void TheFoamIsReadWithItsStrengthAndFadesInItsLife()
    {
        using var device = new GpuDevice(new GpuOptions { Kind = GpuKind.Cpu });
        using var passes = new WaterPasses(device);
        SamplerHandle smooth = device.CreateSampler("smooth", linear: true, repeat: false);
        WaterSky.SyncClock(1, 0);
        using WaterMap map = WaterMap.Of(device, Lake(), Biome.Temperate, Level, smooth)!;
        using Stream code = typeof(WaterMapTests).Assembly.GetManifestResourceStream("wake-read.comp.spv")!;
        var bytes = new byte[code.Length];
        code.ReadExactly(bytes);
        PipelineHandle read = device.CreatePipeline(new GpuPipeline("wake read") { Compute = new GpuShader("wake-read.comp", bytes) });
        // A disc of radius 10 round 80.25, 20.25, the middle of a cell: whole up to 3.5, 0 at 10. Then: its middle, the middle of a cell in the fading part, the
        // line between that and the next, beside it, far beyond the map.
        Vector2[] points = [new(80.25f, 20.25f), new(86.75f, 20.25f), new(87, 20.25f), new(87.25f, 20.25f), new(91, 20.25f), new(-900, 4000)];
        BufferHandle places = device.CreateBuffer("test", "points", points.Length * 8), found = device.CreateBuffer("test", "foam", points.Length * 4);
        device.Upload<Vector2>(places, 0, points);

        float[] At(float seconds, bool stamp)
        {
            WaterSky.SyncClock(1 + (int)MathF.Round(seconds * 10), 0);
            if (stamp) WaterSky.Stamp(new Vector3(80.25f, Level, 20.25f), 10, 1);
            GpuCommands commands = device.BeginFrame();
            passes.Wakes(commands, map);
            map.Update();
            map.Declare(commands.Pass("read").Reads(places)).Writes(found).Begin();
            commands.SetPipeline(read);
            commands.Push(new WakeReadParameters { Cells = map.Addresses(commands).Cells, Points = commands.AddressOf(places), Foam = commands.AddressOf(found), Grid = map.Wakes });
            commands.Dispatch(points.Length);
            commands.EndPass();
            device.EndFrame();
            return MemoryMarshal.Cast<byte, float>(device.Read(found)).ToArray();
        }
        static float Disc(float distance) { float r = Math.Clamp((distance / 10 - 0.35f) / 0.65f, 0, 1); return 1 - r * r * (3 - 2 * r); }
        float[] whole = [1, Disc(6.5f), (Disc(6.5f) + Disc(7)) / 2, Disc(7), 0, 0];
        for (int step = 0; step < 5; step++)
        {
            float age = step * 5, left = step < 4 ? WaterSkyMath.WakeDecay(age) : 0;
            float[] foam = At(3 + age, stamp: step == 0);
            for (int i = 0; i < points.Length; i++)
            {
                // A weak stamp is gone sooner: what has sunk below the floor counts as none.
                float expected = whole[i] * left;
                if (expected < WaterSkyMath.WakeFloor * 1.02f) Assert.InRange(foam[i], 0, WaterSkyMath.WakeFloor * 1.02f);
                else Assert.True(MathF.Abs(foam[i] - expected) < 0.004f, $"point {i}, {age} s old: {foam[i]}, expected {expected}");
            }
        }
    }

    /// <summary>The cells after stamps at 10 s and at 13 s of game time, and a frame without any between them.</summary>
    private static uint[] Cells(int width, params (Vector2 At, float Radius, float Strength)[][] stamps)
    {
        var faults = new List<string>();
        using var device = new GpuDevice(new GpuOptions
        {
            Kind = GpuKind.Cpu, Validation = GpuValidation.Required, OnMessage = m => { if (m.Validation || m.Severity == GpuSeverity.Error) lock (faults) faults.Add(m.Text); },
        });
        WaterSky.SyncClock(1, 0); // game time 0
        using var passes = new WaterPasses(device);
        SamplerHandle smooth = device.CreateSampler("smooth", linear: true, repeat: false);
        using WaterMap map = WaterMap.Of(device, Lake(width), Biome.Temperate, Level, smooth)!;
        for (int i = 0; i < stamps.Length; i++)
        {
            WaterSky.SyncClock(i == 0 ? 101 : 131, 0);
            foreach (var (at, radius, strength) in stamps[i]) WaterSky.Stamp(new Vector3(at.X, Level, at.Y), radius, strength);
            for (int frame = 0; frame < 2; frame++) // the second has nothing to add
            {
                GpuCommands commands = device.BeginFrame();
                passes.Wakes(commands, map);
                device.EndFrame();
            }
        }
        uint[] cells = MemoryMarshal.Cast<byte, uint>(map.ReadCells()).ToArray();
        Assert.True(faults.Count == 0, string.Join("\n", faults));
        return cells;
    }
}
