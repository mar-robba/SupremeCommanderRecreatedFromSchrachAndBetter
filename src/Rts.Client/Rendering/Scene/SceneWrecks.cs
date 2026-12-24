using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK7) The wrecks of one map on the card: the rows of <see cref="WreckRows"/> and a list for each view, drawn with the models of the units
/// (<see cref="MeshPool"/>). Sent are the rows that changed, and a list when it is another; else nothing. In this order: <see cref="Update"/> before the
/// effects are collected, <see cref="Choose"/> once a frame after it, then in each of the two passes <see cref="Declare"/> and <see cref="WreckPass.Draw"/>.
/// </summary>
public sealed class SceneWrecks : IDisposable
{
    /// <summary>Smoke, and the foam of a sinking ship: so many ticks apart, only when the camera is nearer than this.</summary>
    private const float SmokeEvery = 1.2f, SmokeDistance = 220;

    /// <summary>A list on the card, beside the one it holds: only another one is sent.</summary>
    private sealed class Listed
    {
        public UnitDraws Of = new(), OnCard = new();
        public BufferHandle Entries, Draws;
        public int Room;
    }

    private readonly GpuDevice _device;
    private readonly float _water;
    private readonly Listed _camera = new(), _sun = new();
    private BufferHandle _rows;
    private int _rowRoom;
    private double _puffed;
    private int _glowing;

    public MeshPool Pool { get; }
    public WreckRows Rows { get; }
    /// <summary>The time that is drawn: <see cref="SceneProps.Tick"/>.</summary>
    public int Tick { get; private set; }
    public float Part { get; private set; }
    /// <summary>How much of a young wreck the death sequence of its unit shows: <see cref="DeathAnimator.WreckVisibility"/>. Null: all.</summary>
    public Func<int, int, Vector3, float>? DeathShows { get; init; }
    /// <summary>Bytes that the last frame sent: rows, and the two lists.</summary>
    public (long Rows, long Lists) Sent { get; private set; }
    public UnitDraws Seen => _camera.Of;
    public UnitDraws Shading => _sun.Of;

    public SceneWrecks(GpuDevice device, MeshPool pool, Terrain terrain)
    {
        (_device, Pool, _water) = (device, pool, TerrainRenderer.DebugWaterLevel ?? terrain.WaterLevel);
        Rows = new WreckRows(pool.Blueprints, (int model) => ref pool[model], terrain.Width, terrain.Height, _water);
        foreach (Listed list in (Listed[])[_camera, _sun])
            list.Draws = device.CreateBuffer("scene", "wreck draws", 2L * (pool.Blueprints.Count + 1) * ModelRow.MaxLevels * Unsafe.SizeOf<IndexedDraw>());
    }

    /// <summary>Takes over the changes, and gives the fresh wrecks their light, smoke and foam.</summary>
    /// <param name="snapshot">The tick of the mirror; <paramref name="tick"/> and <paramref name="part"/>: the time that is drawn.</param>
    public void Update(SnapshotMirror mirror, int snapshot, int tick, float part, FrameView view, ParticleSystem? particles)
    {
        (Tick, Part) = (tick, part);
        Rows.Follow(mirror, snapshot);
        Sent = (SendRows(), 0);
        Smoulder(view, particles);
    }

    private long SendRows()
    {
        ReadOnlySpan<WreckRow> rows = Rows.Rows;
        IReadOnlyList<int> changed = Rows.Changed;
        if (_rowRoom < Rows.Room) // larger: all rows again
        {
            if (_rowRoom > 0) _device.Destroy(_rows);
            (_rows, _rowRoom) = (_device.CreateBuffer("scene", "wreck rows", (long)Rows.Room * Unsafe.SizeOf<WreckRow>()), Rows.Room);
            return Send(0, rows.Length);
        }
        if (changed.Count > WreckRows.MaxPieces) return Send(changed[0], changed[^1] - changed[0] + 1);
        long sent = 0;
        for (int i = 0; i < changed.Count; i++) sent += Send(changed[i], 1);
        return sent;

        long Send(int first, int count)
        {
            if (count > 0) _device.Upload(_rows, (long)first * Unsafe.SizeOf<WreckRow>(), Rows.Rows.Slice(first, count));
            return (long)count * Unsafe.SizeOf<WreckRow>();
        }
    }

    /// <summary>So many embers light the ground at once. A frame has room for <see cref="LightGrid.MaxLights"/> lights, of equal ones the first: a field of 1,000
    /// fresh wrecks was lit in patches.</summary>
    public const int MostLights = 96;

    /// <summary>How much of its light one of so many glowing wrecks gives: all, but where there are too many most give none. Those that do lie evenly, and none jumps when the number changes.</summary>
    public static float LightShare(int glowing, float random) =>
        Math.Clamp(5 - 4 * random * glowing / MostLights, 0, 1);

    /// <summary>A light lives one frame, so it is given at every frame; smoke and foam live longer.</summary>
    private void Smoulder(FrameView view, ParticleSystem? particles)
    {
        double time = Tick + (double)Part;
        bool puffs = particles != null && Math.Abs(time - _puffed) >= SmokeEvery && Atmosphere.CameraDistance < SmokeDistance;
        if (puffs) _puffed = time;
        int glowing = 0;
        for (int i = 0; i < Rows.Young.Count; i++)
        {
            int at = Rows.Young[i];
            if (Rows.IsHidden(at)) continue;
            ref readonly WreckRow row = ref Rows.Rows[at];
            var (ember, sunk, _) = row.At(Tick, Part);
            float size = Math.Clamp(row.Radius, 0.5f, 3f);
            var top = row.Place + new Vector3((row.Random1 - 0.5f) * row.Radius, row.Height * 0.5f, (row.Random2 - 0.5f) * row.Radius);
            if (row.Is(WreckRow.Deep)) top.Y = _water + row.Height * 0.4f; // it still floats while it glows
            if (!view.SphereVisible(top, 2 + 2.5f * size)) continue;
            if (ember > 0.05f)
            {
                glowing++;
                float share = LightShare(_glowing, row.Random1); // of the last frame
                if (share > 0) Lights.AddFrame(top, 2 + 2.5f * size, new Vector3(1.1f, 0.45f, 0.12f) * (ember * share));
                if (puffs) particles!.Smoke(top, 0.35f * size, 2.2f + 1.5f * ember, new Vector4(0.16f, 0.15f, 0.14f, 0.35f * ember + 0.08f), new Vector3(0.25f, 0.9f, 0.1f), 2.6f);
            }
            if (puffs && row.Is(WreckRow.Deep) && sunk < 0.85f) Foam(particles!, row, sunk);
        }
        _glowing = glowing;
    }

    private void Foam(ParticleSystem particles, in WreckRow row, float sunk)
    {
        float reach = MathF.Max(0.8f, row.Radius);
        for (int i = 0; i < 2; i++)
        {
            var (sin, cos) = MathF.SinCos(particles.Rand() * MathF.Tau);
            float far = particles.Rand() * reach * 0.8f;
            ref var foam = ref particles.Emit();
            foam.Pos = new Vector3(row.Place.X + cos * far, _water + 0.06f, row.Place.Z + sin * far);
            foam.Vel = new Vector3(cos, 0, sin) * 0.4f;
            (foam.Drag, foam.Life, foam.Size0, foam.Size1, foam.RotVel) = (0.7f, particles.Range(1.8f, 3f), reach * 0.45f, reach * 1.3f, particles.Range(-0.3f, 0.3f));
            (foam.C0, foam.C1) = (new Vector4(0.9f, 0.95f, 1f, 0.5f * (1 - sunk)), new Vector4(0.9f, 0.95f, 1f, 0));
            (foam.Shape, foam.Mode, foam.Blend) = (PShape.Smoke, PMode.Flat, PBlend.Alpha);
        }
    }

    /// <summary>Who is drawn, before the first of the two passes is declared, and after the death sequences moved on (<c>EffectsRenderer.Collect</c>).</summary>
    /// <param name="sun">As it is sent to the shaders; null: no shadows this frame.</param>
    /// <param name="height">Of the picture, in pixels.</param>
    public void Choose(in View view, Sun? sun, int height)
    {
        Rows.Settle(Tick, Part, DeathShows);
        float pixels = UnitLod.PixelsAtUnitDistance(height, new Vector3(view.ToScreen.M12, view.ToScreen.M22, view.ToScreen.M32).Length());
        long sent = One(_camera, view, view.ToScreen, pixels, 0);
        if (sun is { } caster) sent += One(_sun, view, caster.ToShadow, pixels, caster.Direction.W);
        Sent = (Sent.Rows, sent);
    }

    private long One(Listed list, in View view, in Matrix4x4 shows, float pixels, float texel)
    {
        Span<Vector4> planes = stackalloc Vector4[6];
        (list.Of, list.OnCard) = (list.OnCard, list.Of);
        Rows.Choose(view, planes[..UnitSelection.Planes(shows, planes)], pixels, texel, UnitRenderer.LodActive, list.Of);
        list.Of.End(Pool);
        if (list.Of.Units == 0) return 0;
        ReadOnlySpan<byte> draws = MemoryMarshal.AsBytes(list.Of.Draws);
        if (list.Of.Entries.SequenceEqual(list.OnCard.Entries) && draws.SequenceEqual(MemoryMarshal.AsBytes(list.OnCard.Draws))) return 0;
        if (list.Room < list.Of.Units)
        {
            if (list.Room > 0) _device.Destroy(list.Entries);
            list.Room = Math.Max(256, (int)BitOperations.RoundUpToPowerOf2((uint)list.Of.Units));
            list.Entries = _device.CreateBuffer("scene", "wrecks in view", (long)list.Room * sizeof(uint));
        }
        _device.Upload(list.Entries, 0, list.Of.Entries);
        _device.Upload(list.Draws, 0, list.Of.Draws);
        return (long)list.Of.Units * sizeof(uint) + draws.Length;
    }

    /// <summary>What <see cref="WreckPass.Draw"/> reads, for the pass that will call it.</summary>
    public GpuPass Declare(GpuPass pass, bool fromSun)
    {
        Listed list = fromSun ? _sun : _camera;
        return list.Of.Units == 0 ? pass : pass.Reads(_rows).Reads(list.Entries).Draws(list.Draws).Reads(Pool.Models).Reads(Pool.Vertices).Indices(Pool.Indices);
    }

    internal (ulong Rows, ulong List, BufferHandle Draws, int Groups) On(GpuCommands commands, bool fromSun)
    {
        Listed list = fromSun ? _sun : _camera;
        return list.Of.Units == 0 ? default : (commands.AddressOf(_rows), commands.AddressOf(list.Entries), list.Draws, list.Of.Groups);
    }

    internal float Water => _water;

    public void Dispose()
    {
        foreach (Listed list in (Listed[])[_camera, _sun])
        {
            _device.Destroy(list.Draws);
            if (list.Room > 0) _device.Destroy(list.Entries);
        }
        if (_rowRoom > 0) _device.Destroy(_rows);
    }
}

/// <summary>(VK7) Draws the wrecks of a map (<see cref="SceneWrecks"/>): in the pass "world" among what is solid, and in the sun's shadow. One indirect call each.</summary>
public sealed class WreckPass : IDisposable
{
    /// <summary>wrecks.glsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WreckParameters
    {
        public ulong View, Sun, Fog, Sky, Lights, Rows, List, Models, Vertices;
        public int Tick;
        public float Part;
        public uint ShadowMap, ShadowSampler;
        public float Water, Shown;
    }

    private readonly GpuDevice _device;
    private readonly PipelineHandle _one, _four, _fromSun;

    public WreckPass(GpuDevice device)
    {
        _device = device;
        var made = new GpuPipeline("wrecks 1") { Vertex = VulkanFrame.Shader("wrecks.vert"), Fragment = VulkanFrame.Shader("wrecks.frag"), Color = ScenePasses.WorldFormat, Depth = true, FrontOnly = true };
        (_one, _four) = (device.CreatePipeline(made), device.CreatePipeline(made with { Name = "wrecks 4", Samples = 4 }));
        _fromSun = device.CreatePipeline(new GpuPipeline("wreck shadows") { Vertex = VulkanFrame.Shader("wrecks-shadow.vert"), Depth = true, FrontOnly = true });
    }

    public void Draw(GpuCommands commands, SceneWrecks? wrecks, (ulong View, ulong Sun, ulong Fog, ulong Sky) frame, ulong lights, bool fromSun, (uint Map, uint Sampler) shadow, int samples)
    {
        float shown = UnitRenderer.MeshFade(Atmosphere.CameraDistance);
        if (wrecks?.On(commands, fromSun) is not { Groups: > 0 } list || shown <= 0.001f) return;
        commands.SetPipeline(fromSun ? _fromSun : samples > 1 ? _four : _one);
        commands.BindIndices(wrecks.Pool.Indices);
        commands.Push(new WreckParameters
        {
            View = frame.View, Sun = frame.Sun, Fog = frame.Fog, Sky = frame.Sky, Lights = lights, Rows = list.Rows, List = list.List,
            Models = commands.AddressOf(wrecks.Pool.Models), Vertices = commands.AddressOf(wrecks.Pool.Vertices),
            Tick = wrecks.Tick, Part = wrecks.Part, ShadowMap = shadow.Map, ShadowSampler = shadow.Sampler, Water = wrecks.Water, Shown = shown,
        });
        commands.DrawIndexedIndirect(list.Draws, 0, list.Groups);
    }

    public void Dispose()
    {
        foreach (PipelineHandle pipeline in (PipelineHandle[])[_one, _four, _fromSun]) _device.Destroy(pipeline);
    }
}
