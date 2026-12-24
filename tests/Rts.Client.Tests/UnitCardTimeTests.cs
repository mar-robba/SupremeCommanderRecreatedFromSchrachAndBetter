using System.Numerics;
using System.Runtime.CompilerServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Snapshot;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>
/// (R4) What 16,000 units cost a real card, in a picture of 1920x1080 with 4 samples and nothing else in it. Only said, never asserted, and only when asked:
/// <c>RTS_CARD=1 dotnet test tests/Rts.Client.Tests -c Release --filter UnitCardTimeTests --logger "console;verbosity=detailed"</c>.
/// <c>RTS_CARD=plain</c> without patterns and surface classes, <c>RTS_CARD=surfaces</c> without the patterns alone, <c>RTS_CARD=clear</c> as plain and without the shade of clouds: what each of them costs.
/// </summary>
public class UnitCardTimeTests(ITestOutputHelper output)
{
    const int Width = 1920, Height = 1080, ShadowSide = 2048, Warm = 60, Frames = 300;

    sealed class Back(Action action) : IDisposable { public void Dispose() => action(); }

    [Theory]
    [InlineData("near", 40)]
    [InlineData("middle", 200)]
    [InlineData("all", 900)]
    public void OfABattle(string name, float away)
    {
        if (Environment.GetEnvironmentVariable("RTS_CARD") is not { } looks) return;
        lock (UnitGpu.Alone)
        {
            var (patterns, surfaces) = (DetailTextures.Enabled, UnitRenderer.MaterialsCli);
            (DetailTextures.Enabled, UnitRenderer.MaterialsCli) = (looks is not ("plain" or "surfaces" or "clear"), looks is not ("plain" or "clear"));
            using var after = new Back(() => (DetailTextures.Enabled, UnitRenderer.MaterialsCli) = (patterns, surfaces));
            using var device = new GpuDevice(new GpuOptions { Kind = GpuKind.Integrated, Validation = GpuValidation.Off, UploadRingBytes = 16 << 20 });
            using var pipelines = new UnitPipelines(device, ScenePasses.WorldFormat);
            using var skins = new UnitSkins(device);
            using var units = new UnitPass(device, pipelines, PoseTableTests.Db, null, skins);
            units.Pool.Fill(Enumerable.Range(0, PoseTableTests.Db.Count));
            using var poses = new PoseTable(PoseTableTests.Db, null, 0);
            device.ResizeTargets(Width, Height);
            TextureHandle samples = device.CreateTarget("test", "samples", ScenePasses.WorldFormat, GpuTextureUse.ColorTarget, samples: 4);
            TextureHandle depth = device.CreateTarget("test", "depth", GpuFormat.Depth32, GpuTextureUse.DepthTarget, samples: 4);
            TextureHandle picture = device.CreateTexture("test", "picture", Width, Height, ScenePasses.WorldFormat, GpuTextureUse.ColorTarget);
            TextureHandle map = device.CreateTexture("test", "shadow map", ShadowSide, ShadowSide, GpuFormat.Depth32, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
            TextureHandle noise = device.CreateTexture("test", "noise", 256, 256, GpuFormat.Rgba8, GpuTextureUse.Sampled);
            var bytes = new byte[256 * 256 * 4];
            new Random(1).NextBytes(bytes);
            device.UploadTexture(noise, bytes);
            SamplerHandle comparing = device.CreateSampler("shadow", linear: false, repeat: false, compare: true), repeating = device.CreateSampler("repeating", linear: true, repeat: true);
            BufferHandle block = device.CreateBuffer("test", "frame", Unsafe.SizeOf<ScenePasses.FrameBlock>()), lights = device.CreateBuffer("test", "lights", Unsafe.SizeOf<ShaderData.Lights>());
            device.Upload<Vector4>(lights, 0, [Vector4.Zero]);
            device.EndLoading();
            SimSnapshot tick = UnitNumbersTests.Battle(1);
            poses.Build(tick, null);
            units.Update(poses, tick);

            Vector3 toSun = Vector3.Normalize(new(-1, 1.2f, 0.4f));
            double[] world = new double[Frames], shadow = new double[Frames];
            for (int frame = -Warm; frame < Frames; frame++)
            {
                View view = View.Of(new(500, 0, 500), Vector3.Normalize(new(frame * 0.0002f, 1, 0.7f)) * away, Vector3.UnitY, 0.9f, (float)Width / Height, 0.1f, 1);
                float half = Math.Min(away, 400);
                var flat = new Matrix4x4(1 / half, 0, 0, 0, 0, -1 / half, 0, 0, 0, 0, 1 / 1000f, 0, 0, 0, 1, 1);
                var sun = new Sun
                {
                    ToShadow = Matrix4x4.CreateLookAt(-view.Offset + toSun * 500, -view.Offset, Vector3.UnitY) * flat, Direction = new(toSun, 2 * half / ShadowSide),
                    Color = new(1.1f, 1.05f, 0.95f, 1 / 1000f), Sky = SkyBands.Hemisphere(new(0.35f, 0.4f, 0.5f), new(0.2f, 0.18f, 0.15f)),
                };
                units.Choose(view, sun.ToShadow, Height);
                device.Upload<ScenePasses.FrameBlock>(block, 0, [new ScenePasses.FrameBlock
                {
                    View = view, Sun = sun, Fog = new Fog { HazeFrom = 1e6f, HazeTo = 2e6f },
                    Sky = new Sky { CloudsFrom = 0.5f, Shade = looks == "clear" ? 0 : 0.4f, Noise = device.NumberOf(noise), Repeating = device.NumberOf(repeating), Horizon = new(0.6f, 0.7f, 0.8f), Top = new(0.2f, 0.4f, 0.8f) },
                }]);
                GpuCommands commands = device.BeginFrame();
                foreach (var (pass, milliseconds) in device.PassTimes)
                    if (frame >= 0) (pass == "world" ? world : shadow)[frame] = milliseconds;
                units.Declare(commands.Pass("sun shadow").Depth(map).Reads(block), fromSun: true).Begin();
                units.Draw(commands, new(commands.AddressOf(block), 0), fromSun: true, 1, default, frame * 0.01f);
                commands.EndPass();
                units.Declare(commands.Pass("world").Color(samples, Vector4.Zero, resolve: picture).Depth(depth).Reads(block).Reads(lights).Reads(map), fromSun: false).Begin();
                units.Draw(commands, new(commands.AddressOf(block), commands.AddressOf(lights)), fromSun: false, 4, (commands.NumberOf(map), device.NumberOf(comparing)), frame * 0.01f);
                commands.EndPass();
                device.EndFrame();
            }
            Array.Sort(world);
            Array.Sort(shadow);
            long whole = 0, far = 0; // triangles
            int farUnits = 0;
            foreach (IndexedDraw draw in units.Seen.Draws)
            {
                bool plain = FarLevel(units.Pool, draw);
                (plain ? ref far : ref whole) += (long)draw.Indices / 3 * draw.Instances;
                if (plain) farUnits += (int)draw.Instances;
            }
            output.WriteLine($"{name}: {units.Seen.Units} seen, {farUnits} of them in a far level; {(whole + far) / 1000}k triangles, {far / 1000}k of them in far levels");
            output.WriteLine($"{name}: {units.Seen.Units} seen, {units.Shading.Units} cast; world {world[Frames / 2]:0.000} ms (5 of 100 under {world[Frames / 20]:0.000}), sun shadow {shadow[Frames / 2]:0.000} ms (5 of 100 under {shadow[Frames / 20]:0.000})");
        }
    }

    static bool FarLevel(MeshPool pool, IndexedDraw draw)
    {
        for (int i = 0; i < pool.Blueprints.Count; i++)
            if (pool.Has(i))
                for (int level = 1; level < pool[i].LevelCount; level++)
                    if (pool[i].Levels[level].FirstIndex == draw.FirstIndex) return true;
        return false;
    }
}
