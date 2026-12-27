using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Tests;

/// <summary>
/// The solid units drawn from the tables on the processor-only driver: the camera and the sun from the same rows, two ticks and what is between them.
/// With RTS_PICTURES = a folder each picture is also written there (raw, 4 bytes a pixel, <see cref="Width"/> wide).
/// </summary>
public class UnitPassTests
{
    const int Width = 480, Height = 270, ShadowSide = 1024;
    static readonly BlueprintDb Db = PoseTableTests.Db;
    static readonly int Tank = Db.IndexOf("uef_t1_tank"), Tower = Db.IndexOf("uef_t1_land_factory");
    static readonly Vector3 ToSun = Vector3.Normalize(new(-5, 1, 0));
    static readonly Vector4[] Armies = [new(0.1f, 0.3f, 0.9f, 1), new(0.9f, 0.2f, 0.1f, 1)];

    /// <summary>The shaders reach the sun, the fog and the sky from the address of the view alone.</summary>
    [Fact]
    public void TheBlocksOfAFrameBeginWhereTheShadersLook()
    {
        string shader = File.ReadAllText(Path.Combine(DataPaths.FindDataRoot(), "..", "src/Rts.Client/Shaders/units-pass.glsl"));
        int At(string block) => (int)Marshal.OffsetOf<ScenePasses.FrameBlock>(block);
        Assert.Equal(0, At("View"));
        Assert.Contains($"SunAt = {At("Sun")}, FogAt = {At("Fog")}, SkyAt = {At("Sky")};", shader);
        Assert.InRange(Unsafe.SizeOf<UnitPass.UnitsParameters>(), 1, 128); // what every card has; the bones (R5) took the address that was kept free
    }

    /// <summary>A small scene with the two passes of the game: the sun's shadow map, then the picture.</summary>
    internal sealed class Stage : IDisposable
    {
        readonly GpuDevice _device;
        readonly TextureHandle _picture, _depth, _shadowMap, _picture4, _depth4, _noise;
        readonly SamplerHandle _comparing, _repeating;
        readonly BufferHandle _frame, _lights;
        readonly UnitPipelines _pipelines;
        readonly UnitSkins? _skins;
        public readonly PoseTable Poses = new(Db, null, 0);
        public readonly UnitPass Units;

        /// <param name="skins">With the materials of the game; else plain colors.</param>
        public Stage(GpuDevice device, bool skins = false)
        {
            _device = device;
            _picture = device.CreateTexture("test", "picture", Width, Height, GpuFormat.Rgba8, GpuTextureUse.ColorTarget);
            _depth = device.CreateTexture("test", "depth", Width, Height, GpuFormat.Depth32, GpuTextureUse.DepthTarget);
            _shadowMap = device.CreateTexture("test", "shadow map", ShadowSide, ShadowSide, GpuFormat.Depth32, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
            device.ResizeTargets(Width, Height);
            _picture4 = device.CreateTarget("test", "picture of 4 samples", GpuFormat.Rgba8, GpuTextureUse.ColorTarget, samples: 4);
            _depth4 = device.CreateTarget("test", "depth of 4 samples", GpuFormat.Depth32, GpuTextureUse.DepthTarget, samples: 4);
            _comparing = device.CreateSampler("shadow", linear: false, repeat: false, compare: true);
            _frame = device.CreateBuffer("test", "frame", Unsafe.SizeOf<ScenePasses.FrameBlock>());
            _lights = device.CreateBuffer("test", "lights", Unsafe.SizeOf<ShaderData.Lights>());
            _noise = device.CreateTexture("test", "noise", 256, 256, GpuFormat.Rgba8, GpuTextureUse.Sampled);
            _repeating = device.CreateSampler("repeating", linear: true, repeat: true);
            var grains = new byte[256 * 256 * 4];
            new Random(1).NextBytes(grains);
            device.UploadTexture(_noise, grains);
            device.Upload<Vector4>(_lights, 0, [Vector4.Zero]);
            device.Upload<Fog>(_frame, Unsafe.SizeOf<View>() + Unsafe.SizeOf<Sun>(), [new Fog { HazeFrom = 1e6f, HazeTo = 2e6f }]); // clear, and no fog of war
            device.Upload<Sky>(_frame, (int)Marshal.OffsetOf<ScenePasses.FrameBlock>("Sky"), [new Sky { Horizon = new(0.6f, 0.7f, 0.8f), Top = new(0.25f, 0.4f, 0.7f), Noise = device.NumberOf(_noise), Repeating = device.NumberOf(_repeating) }]); // no clouds
            _pipelines = new UnitPipelines(device, GpuFormat.Rgba8);
            _skins = skins ? new UnitSkins(device) : null;
            Units = new UnitPass(device, _pipelines, Db, null, _skins);
            Units.SetArmies(Armies);
            device.EndLoading();
        }

        /// <summary>One point light, in every cell of the grid; it stays on.</summary>
        public void Light(Vector3 place, float radius, Vector3 color)
        {
            var block = new ShaderData.Lights[1];
            (block[0].Corner, block[0].CellsPerUnit) = (new(place.X - 64, place.Z - 64), new(ShaderData.Lights.CellsPerSide / 128f));
            block[0].Rows[0] = new LightRow(new(place, radius), new(color, 0));
            for (int i = 0; i < ShaderData.Lights.CellsPerSide * ShaderData.Lights.CellsPerSide * ShaderData.Lights.PerCell; i++) block[0].Cells[i] = i % ShaderData.Lights.PerCell == 0 ? 0 : -1;
            _device.Upload<ShaderData.Lights>(_lights, 0, block);
        }

        FrameAddresses Blocks(GpuCommands commands, bool fromSun) => new(commands.AddressOf(_frame), fromSun ? 0 : commands.AddressOf(_lights));

        /// <summary>Looks at the middle of the map from the south, from above.</summary>
        public static View Camera(float part, float away = 1) => View.Of(new(1000, 0, 1000), new Vector3(0, 14, 16) * away, Vector3.UnitY, 0.8f, (float)Width / Height, 0.1f, part);

        /// <summary>What the shaders take for a texel of the shadow map, in map units, and what the choice of the levels takes for it when that is another.</summary>
        public float Texel { get; set; }
        public float? Grain { get; set; }
        const float SunNear = 1, SunFar = 200;
        public Vector3 Sun { get; set; } = ToSun;

        /// <returns>What the calls of <see cref="UnitPass"/> allocated.</returns>
        public long Frame(SimSnapshot cur, SimSnapshot? prev, in View view, bool shadows, float time = 0, int samples = 1)
        {
            Poses.Build(cur, prev);
            var sun = new Sun { ToShadow = FromSun(view), Direction = new(Sun, Texel), Color = new(1.1f, 1.05f, 0.95f, 1 / (SunFar - SunNear)), Sky = SkyBands.Hemisphere(new(0.35f, 0.4f, 0.5f), new(0.2f, 0.18f, 0.15f)) };
            long before = GC.GetAllocatedBytesForCurrentThread();
            Units.Update(Poses, cur);
            Units.Choose(view, shadows ? sun with { Direction = new(Sun, Grain ?? Texel) } : null, Height);
            long made = GC.GetAllocatedBytesForCurrentThread() - before;
            _device.Upload<View>(_frame, 0, [view]);
            _device.Upload<Sun>(_frame, Unsafe.SizeOf<View>(), [sun]);
            GpuCommands commands = _device.BeginFrame();
            if (shadows)
            {
                GpuPass casters = commands.Pass("sun shadow").Depth(_shadowMap).Reads(_frame);
                before = GC.GetAllocatedBytesForCurrentThread();
                Units.Declare(casters, fromSun: true);
                made += GC.GetAllocatedBytesForCurrentThread() - before;
                casters.Begin();
                before = GC.GetAllocatedBytesForCurrentThread();
                Units.Draw(commands, Blocks(commands, true), fromSun: true, 1, default, time);
                made += GC.GetAllocatedBytesForCurrentThread() - before;
                commands.EndPass();
            }
            GpuPass world = commands.Pass("world").Reads(_frame).Reads(_lights);
            world = samples > 1 ? world.Color(_picture4, Vector4.Zero, _picture).Depth(_depth4) : world.Color(_picture, Vector4.Zero).Depth(_depth);
            if (shadows) world.Reads(_shadowMap);
            before = GC.GetAllocatedBytesForCurrentThread();
            Units.Declare(world, fromSun: false);
            made += GC.GetAllocatedBytesForCurrentThread() - before;
            world.Begin();
            before = GC.GetAllocatedBytesForCurrentThread();
            Units.Draw(commands, Blocks(commands, false), fromSun: false, samples,
                shadows ? (commands.NumberOf(_shadowMap), _device.NumberOf(_comparing)) : default, time);
            made += GC.GetAllocatedBytesForCurrentThread() - before;
            commands.EndPass();
            _device.EndFrame();
            return made;
        }

        public uint[] Picture(string name, SimSnapshot cur, SimSnapshot? prev, in View view, bool shadows = true, float time = 0, int samples = 1)
        {
            Frame(cur, prev, view, shadows, time, samples);
            byte[] pixels = _device.Read(_picture);
            if (Environment.GetEnvironmentVariable("RTS_PICTURES") is { } folder) File.WriteAllBytes(Path.Combine(folder, name + ".rgba"), pixels);
            return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(pixels).ToArray();
        }

        /// <summary>From the camera's place to the shadow map, 80 map units wide around the focus: near the sun 1, far 0.</summary>
        Matrix4x4 FromSun(in View view)
        {
            const float half = 40, near = SunNear, far = SunFar;
            var flat = new Matrix4x4(1 / half, 0, 0, 0, 0, -1 / half, 0, 0, 0, 0, 1 / (far - near), 0, 0, 0, far / (far - near), 1);
            return Matrix4x4.CreateLookAt(-view.Offset + Sun * 100, -view.Offset, Vector3.UnitY) * flat;
        }

        public void Dispose()
        {
            Units.Dispose();
            Poses.Dispose();
            _pipelines.Dispose();
            foreach (TextureHandle texture in (TextureHandle[])[_picture, _depth, _shadowMap, _picture4, _depth4, _noise]) _device.Destroy(texture);
            _device.Destroy(_comparing);
            _device.Destroy(_repeating);
            _device.Destroy(_frame);
            _device.Destroy(_lights);
            _skins?.Dispose();
        }
    }

    /// <param name="part">0 = where the units stand at the first tick, 1 = at the second. They move on lines and turn, body and turret apart.</param>
    static SimSnapshot At(int tick, float part)
    {
        SimSnapshot s = UnitSelectionTests.Few((Tank, new(996 + part * 1.5f, 0, 1003)), (Tank, new(1004, 0, 1004 - part)), (Tower, new(1000, 0, 996)), (Tank, new(1008, part * 0.4f, 1000)));
        s.Tick = tick;
        for (int k = 0; k < s.UnitCount; k++)
        {
            ref UnitView unit = ref s.Units[k];
            unit.Army = k % 2;
            if (unit.Bp == Tower) continue;
            unit.Heading = 0.3f + k + part * 0.5f;
            unit.TurretHeading = 3 + k * 0.1f + part * 0.6f; // over half a turn for some
        }
        return s;
    }

    static int Different(uint[] a, uint[] b, int by = 8) =>
        a.Zip(b).Count(p => Enumerable.Range(0, 3).Any(c => Math.Abs((int)(p.First >> c * 8 & 255) - (int)(p.Second >> c * 8 & 255)) > by));

    /// <summary>The picture at a part of the tick is that of units that stand there and do not move.</summary>
    [Fact]
    public void AFrameBetweenTwoTicksIsBetweenThem() => UnitGpu.Run(device =>
    {
        using var stage = new Stage(device);
        SimSnapshot first = At(1, 0), second = At(2, 1);
        uint[][] moving = [.. new[] { 0, 0.5f, 1 }.Select(part => stage.Picture($"moving-{part}", second, first, Stage.Camera(part)))];
        for (int i = 0; i < 3; i++)
        {
            SimSnapshot still = At(10 + i * 2, i / 2f), same = At(11 + i * 2, i / 2f);
            stage.Frame(still, null, Stage.Camera(1), shadows: false);
            int off = Different(moving[i], stage.Picture($"still-{i}", same, still, Stage.Camera(0.3f)));
            Assert.True(off < 40, $"part {i / 2f}: {off} pixels are not where units that stand there have them");
        }
        Assert.True(Different(moving[0], moving[1]) > 500 && Different(moving[1], moving[2]) > 500, "nothing moves: the test sees nothing");
        Assert.InRange(moving[0].Count(p => p != 0), Width * Height / 40, Width * Height);
    });

    /// <summary>Where a unit stands on the screen, and how large, from the angles of the camera.</summary>
    static bool Near(in View view, Vector3 place, float radius, int pixel)
    {
        Vector4 clip = Vector4.Transform(new Vector4(view.FromCamera(place), 1), view.ToScreen);
        var middle = new Vector2((clip.X / clip.W + 1) / 2 * Width, (clip.Y / clip.W + 1) / 2 * Height);
        return Vector2.Distance(middle, new(pixel % Width + 0.5f, pixel / Width + 0.5f)) < radius * Height / 2 / MathF.Tan(0.4f) / clip.W * 1.3f;
    }

    [Fact]
    public void AnArmysColorIsOnItsUnitsOnly() => UnitGpu.Run(device =>
    {
        using var stage = new Stage(device);
        SimSnapshot scene = At(1, 0);
        View view = Stage.Camera(1);
        uint[] before = stage.Picture("army-red", scene, null, view, shadows: false);
        stage.Units.SetArmies([Armies[0], new(0.1f, 0.9f, 0.1f, 1)]);
        uint[] after = stage.Picture("army-green", scene, null, view, shadows: false);
        int[] changed = [.. Enumerable.Range(0, before.Length).Where(i => before[i] != after[i])];
        foreach (int k in (int[])[1, 3])
            Assert.True(changed.Count(i => Near(view, scene.Units[k].Pos, 1.5f, i)) > 20, $"unit {k} of army 1 keeps its color");
        Assert.All(changed, i => Assert.True(Near(view, scene.Units[1].Pos, 1.5f, i) || Near(view, scene.Units[3].Pos, 1.5f, i), $"pixel {i % Width}, {i / Width} is not of army 1"));
        stage.Units.SetArmies(Armies);
        Assert.Equal(before, stage.Picture("army-red-again", scene, null, view, shadows: false));
    });

    /// <summary>The sun has a list of its own: what stands outside the picture throws its shadow into it.</summary>
    [Fact]
    public void AShadowComesFromWhatIsNotInThePicture() => UnitGpu.Run(device =>
    {
        using var stage = new Stage(device);
        View view = View.Of(new(1000, 0, 1000), new(0, 3, 4), Vector3.UnitY, 0.2f, (float)Width / Height, 0.1f, 1);
        int Light(int tick, float towerX, int casters)
        {
            // The first of the table is in neither list, the shadow of the first tower goes through the picture beside the tank: a list that is not read, or only its
            // first entries, shows. A tower behind the tank as the sun sees it is not in the list.
            SimSnapshot s = UnitSelectionTests.Few((Tank, new(1900, 0, 1000)), (Tank, new(1000, 0, 1000)), (Tower, new(980, 0, 1006)), (Tower, new(towerX, 0, 1000)));
            s.Tick = tick;
            uint[] picture = stage.Picture($"shade-{towerX}-{casters}", s, null, view, casters > 0);
            Assert.Equal((1, casters > 0 ? casters : stage.Units.Shading.Units), (stage.Units.Seen.Units, stage.Units.Shading.Units));
            return picture.Sum(p => (int)(p & 255) + (int)(p >> 8 & 255) + (int)(p >> 16 & 255)) / picture.Count(p => p != 0);
        }
        int free = Light(1, 993.5f, 0), away = Light(2, 1008, 2), under = Light(3, 993.5f, 3);
        Assert.True(under < free * 0.9f, $"in the shade {under}, without shadows {free}");
        Assert.True(away > under * 1.05f && away <= free, $"beside the shade {away}, in it {under}, without shadows {free}");
    });

    /// <summary>Where the shadow is that of the far model and the unit on the screen is the near one: the shadow lies where it lay, and no dark specks or
    /// light lines come on the unit itself.</summary>
    [Fact]
    public void AShadowOfAnotherLevelLiesWhereItLay() => UnitGpu.Run(device =>
    {
        using var stage = new Stage(device);
        ref readonly ModelRow tank = ref stage.Units.Pool[Tank];
        Assert.Equal(2u, tank.LevelCount);
        stage.Texel = tank.Levels[1].Error * 1.01f;
        SimSnapshot scene = UnitSelectionTests.Few([.. Enumerable.Range(0, 12).Select(i => (Tank, new Vector3(997 + i % 4 * 2.2f, 0, 997 + i / 4 * 1.6f)))]); // each in the shade of the one before it
        View view = Stage.Camera(1, 0.5f);
        stage.Sun = Vector3.Normalize(new(-0.5f, 0.45f, 1));
        uint[] Picture(float grain, bool shadows = true)
        {
            stage.Grain = grain;
            uint[] picture = stage.Picture($"levels-{grain:0.00}-{shadows}", scene, null, view, shadows);
            Assert.Equal(!shadows || grain == 0, !shadows || stage.Units.Shading.Draws.ToArray().All(d => d.FirstIndex != stage.Units.Pool[Tank].Levels[1].FirstIndex));
            Assert.Contains(stage.Units.Seen.Draws.ToArray(), d => d.FirstIndex == stage.Units.Pool[Tank].Levels[0].FirstIndex);
            return picture;
        }
        uint[] near = Picture(0), far = Picture(stage.Texel), none = Picture(0, shadows: false);
        int shaded = Different(near, none, 12), other = Different(near, far, 12);
        Assert.True(shaded > 400, $"{shaded} pixels in the shade: the scene tries nothing");
        Assert.True(other < shaded / 10, $"{other} pixels are lit otherwise, of {shaded} in the shade");
    });

    /// <summary>4 samples a pixel smooth the edges and move nothing.</summary>
    [Fact]
    public void WithFourSamplesOnlyTheEdgesAreSofter() => UnitGpu.Run(device =>
    {
        using var stage = new Stage(device);
        SimSnapshot scene = At(1, 0);
        uint[] one = stage.Picture("samples-1", scene, null, Stage.Camera(1)), four = stage.Picture("samples-4", scene, null, Stage.Camera(1), samples: 4);
        int solid = one.Count(p => p != 0), other = Different(one, four, 40);
        Assert.InRange(other, 100, solid / 4);
        Assert.InRange(four.Count(p => p != 0), solid, solid * 1.1); // an edge covers a part of more pixels
    });

    /// <summary>On the way to the icons a part of each unit's pixels is drawn, those that are look as before.</summary>
    [Theory]
    [InlineData(1), InlineData(4)]
    public void FarUnitsGoOutPixelByPixel(int samples) => UnitGpu.Run(device =>
    {
        using var stage = new Stage(device);
        SimSnapshot scene = At(1, 0);
        uint[] Shown(float part)
        {
            stage.Units.Shown = part;
            return stage.Picture($"shown-{part}-{samples}", scene, null, Stage.Camera(1), samples: samples);
        }
        uint[] whole = Shown(1);
        int solid = whole.Count(p => p != 0);
        foreach (float part in (float[])[0.75f, 0.25f])
        {
            uint[] picture = Shown(part);
            Assert.InRange(picture.Count(p => p != 0) / (float)solid, part - 0.08f, part + 0.08f);
            int other = Enumerable.Range(0, whole.Length).Count(i => picture[i] != 0 && Different([whole[i]], [picture[i]]) > 0);
            Assert.True(other < solid / 10, $"{other} of {solid} pixels that are drawn look otherwise"); // the edges, and what a gap lets see behind
        }
        Assert.DoesNotContain(Shown(0), p => p != 0);
        Assert.Equal(whole, Shown(1));
    });

    /// <summary>A game starts with the models of its factions (<c>ScenePasses.LoadUnits</c>); the sandbox, a capture or a saved game bring others.</summary>
    [Fact]
    public void AUnitOfAnotherFactionIsDrawnFromItsFirstTick()
    {
        int stranger = Db.IndexOf("cybran_t1_light_bot");
        uint[] Picture(params string[] factions)
        {
            uint[] picture = [];
            UnitGpu.Run(device => picture = On(device, factions)); // each with a device of its own, as each loads
            return picture;
        }
        uint[] On(GpuDevice device, string[] factions)
        {
            using var stage = new Stage(device);
            stage.Units.Pool.Fill(MeshPool.Of(Db, factions));
            Assert.Equal(factions.Contains(Db[stranger].Faction), stage.Units.Pool.Has(stranger));
            SimSnapshot before = At(1, 0), now = UnitSelectionTests.Few((Tank, new(996, 0, 1003)), (stranger, new(1000, 0, 1002)));
            stage.Picture("own", before, null, Stage.Camera(1));
            now.Tick = 2;
            uint[] picture = stage.Picture("stranger-" + factions.Length, now, before, Stage.Camera(1));
            Assert.InRange(picture.Where((p, i) => p != 0 && Near(Stage.Camera(1), new(1000, 0, 1002), 0.7f, i)).Count(), 30, 1000); // it stands there
            return picture;
        }
        string own = Db[Tank].Faction;
        Assert.Equal(Picture(own, Db[stranger].Faction), Picture(own));
    }

    [Fact]
    public void AFrameAllocatesNothing() => UnitGpu.Run(device =>
    {
        using var stage = new Stage(device);
        SimSnapshot[] ticks = [.. Enumerable.Range(0, 8).Select(i => At(i, i % 2))];
        (long OfTick, long Between) least = (long.MaxValue, long.MaxValue); // the counter is not exact beside other tests (Allocations)
        for (int i = 0; i < ticks.Length; i++)
        {
            long first = stage.Frame(ticks[i], i > 0 ? ticks[i - 1] : null, Stage.Camera(0.2f), shadows: true);
            long second = stage.Frame(ticks[i], i > 0 ? ticks[i - 1] : null, Stage.Camera(0.7f), shadows: true);
            if (i > 1) least = (Math.Min(least.OfTick, Math.Abs(first)), Math.Min(least.Between, Math.Abs(second)));
        }
        Assert.Equal((0, 0), least);
        long bytes = stage.Units.FrameBytes;
        stage.Frame(ticks[^1], ticks[^2], Stage.Camera(0.5f), shadows: true);
        Assert.Equal(2 * (4 * 4 + 2 * 20), stage.Units.FrameBytes - bytes); // four units, two models, two lists
        stage.Frame(UnitSelectionTests.Few(), null, Stage.Camera(0.5f), shadows: true); // nobody: no list, nothing to declare
    });
}
