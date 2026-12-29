using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Platform;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary>The pipelines of <see cref="UnitPass"/>: they live as long as the device, a game only borrows them (made before <c>EndLoading</c>).</summary>
public sealed class UnitPipelines : IDisposable
{
    readonly GpuDevice _device;
    internal readonly PipelineHandle FromSun, FromSunBurning;

    /// <summary>Those of the picture, by samples, size and whether units fade out.</summary>
    readonly PipelineHandle[] _seen = new PipelineHandle[8];

    /// <summary>Of what is there in part, by samples; and the two looks over the finished picture.</summary>
    readonly PipelineHandle[] _partial = new PipelineHandle[2];
    internal readonly PipelineHandle Hologram, Cloaked;
    internal PipelineHandle Partial(int samples) => _partial[samples > 1 ? 1 : 0];

    /// <param name="small">For the units that are small in the picture (<see cref="UnitSelection.SmallPixel"/>).</param>
    internal PipelineHandle Seen(int samples, bool small, bool fading) => _seen[(samples > 1 ? 4 : 0) + (small ? 2 : 0) + (fading ? 1 : 0)];

    /// <param name="color">The format of the picture; its depth is that of the layer.</param>
    /// <param name="bothSides">Draws the triangles seen from behind too: only a test asks for it (<c>ModelFacesTests</c>, no model shows one).</param>
    public UnitPipelines(GpuDevice device, GpuFormat color, bool bothSides = false)
    {
        _device = device;
        var seen = new GpuPipeline("units 1") { Vertex = VulkanFrame.Shader("units.vert"), Fragment = VulkanFrame.Shader("units.frag"), Color = color, Depth = true, FrontOnly = !bothSides };
        FromSun = device.CreatePipeline(new GpuPipeline("unit shadows") { Vertex = VulkanFrame.Shader("units-shadow.vert"), Depth = true, FrontOnly = !bothSides });
        FromSunBurning = device.CreatePipeline(new GpuPipeline("unit shadows with holes") { Vertex = VulkanFrame.Shader("units-shadow-burning.vert"), Fragment = VulkanFrame.Shader("units-shadow-burning.frag"), Depth = true });
        for (int i = 0; i < _seen.Length; i++)
        {
            var (samples, name) = (i >= 4 ? 4 : 1, ((i & 2) != 0 ? "units-small" : "units") + ((i & 1) != 0 ? "-fading" : ""));
            _seen[i] = device.CreatePipeline(seen with
            {
                Name = $"{name} {samples}", Samples = samples, Vertex = VulkanFrame.Shader((i & 2) != 0 ? "units-small.vert" : "units.vert"), Fragment = VulkanFrame.Shader(name + ".frag"),
            });
        }
        for (int i = 0; i < _partial.Length; i++) // both sides: the inside shows through the cut
        {
            int samples = i > 0 ? 4 : 1;
            _partial[i] = device.CreatePipeline(seen with
            {
                Name = $"units-partial {samples}", Samples = samples, Vertex = VulkanFrame.Shader("units-partial.vert"), Fragment = VulkanFrame.Shader("units-partial.frag"), FrontOnly = false,
            });
        }
        Hologram = Over("units-hologram");
        Cloaked = Over("units-cloaked");

        PipelineHandle Over(string name) => device.CreatePipeline(new GpuPipeline(name)
        {
            Vertex = VulkanFrame.Shader("units-over.vert"), Fragment = VulkanFrame.Shader(name + ".frag"), Color = color, Depth = true, DepthKept = true, Blend = GpuBlend.Premultiplied, FrontOnly = true,
        });
    }

    public void Dispose()
    {
        foreach (PipelineHandle pipeline in (PipelineHandle[])[FromSun, FromSunBurning, .. _seen, .. _partial, Hologram, Cloaked]) _device.Destroy(pipeline);
    }
}

/// <summary>Where the blocks of a frame are on the card: asked for in the pass that declares to read them.</summary>
/// <param name="Frame"><see cref="View"/>, <see cref="Sun"/>, <see cref="Fog"/> and <see cref="Sky"/>, in this order and without a gap (units-pass.glsl).</param>
/// <param name="Lights">Only read in the picture, not for the sun's shadow.</param>
public readonly record struct FrameAddresses(ulong Frame, ulong Lights);

/// <summary>
/// The solid units of a frame from tables: one indirect call for the sun's shadow and one for each <see cref="UnitWay"/> in the picture, whatever their number and models. In this order:
/// <see cref="Update"/> when the poses are built, <see cref="Choose"/> once a frame, then in each of the two passes <see cref="Declare"/> before
/// <c>Begin</c> and <see cref="Draw"/> after it. It lives as long as a game, with the models in it (<see cref="Pool"/>). What is solid and has no slot
/// (<see cref="OfFrame"/>) goes into the same calls. What is not solid is drawn later, over the picture (<see cref="DrawOver"/>).
/// </summary>
public sealed class UnitPass : IDisposable
{
    /// <summary>What does not change between the units of a pass (units-pass.glsl).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct UnitsParameters
    {
        /// <summary><see cref="Looks"/>: the patterns of the detail atlas (<c>--detail</c>), surface classes and automatic skins (<c>--materials</c>).</summary>
        public const uint Patterns = 1, Surfaces = 2;

        public ulong Frame, Before, Now, OfFrame, Bones, Seen, Models, Vertices, Skins, Armies, Materials, Lights, CadMaterials;
        public uint ShadowMap, ShadowSampler;
        public float Time, Shown, Emissive;
        public uint Looks;
    }

    /// <summary>Colors of armies on the card; an army past them, or without a color, is gray.</summary>
    public const int MaxArmies = 32;

    /// <summary>A list on the card. Filled again every frame: the card keeps the order of uploads and frames.</summary>
    sealed class Listed
    {
        public readonly UnitDraws Of = new();
        public BufferHandle Entries, Draws;
        public int Room, DrawRoom;
    }

    readonly GpuDevice _device;
    readonly UnitPipelines _pipelines;
    readonly UnitSkins? _skins;
    readonly UnitTable _table;
    readonly BufferHandle _armies;
    readonly Vector4[] _colors = new Vector4[MaxArmies];
    readonly Listed _camera = new(), _sun = new();
    BufferHandle _ofFrame, _bones; // the rows of OfFrame, and of Bones
    int _ofFrameRoom, _bonesRoom;

    /// <param name="skins">Borrowed, as the pipelines; null: plain colors.</param>
    /// <param name="extra">Of <see cref="MeshPool"/>.</param>
    public UnitPass(GpuDevice device, UnitPipelines pipelines, BlueprintDb blueprints, Terrain? terrain, UnitSkins? skins = null, UnitBlueprint[]? extra = null)
    {
        (_device, _pipelines, _skins, _table, Pool) = (device, pipelines, skins, new UnitTable(device), new MeshPool(device, blueprints, extra: extra));
        Bones = new UnitBones(Pool, OfFrame, terrain);
        Selection = new UnitSelection(Pool, terrain) { Bones = Bones };
        Bones.LookOf = unit => Selection.LookOf(unit);
        _armies = device.CreateBuffer("units", "army colors", MaxArmies * Unsafe.SizeOf<Vector4>());
        Array.Fill(_colors, new Vector4(0.7f, 0.7f, 0.7f, 1));
        device.Upload<Vector4>(_armies, 0, _colors);
    }

    /// <summary>Empty at first: whoever loads a game fills it with the models of its factions.</summary>
    public MeshPool Pool { get; }
    public UnitSelection Selection { get; }

    /// <summary>Solid things without a slot: whoever writes them does it before <see cref="Choose"/>, every frame anew (<see cref="SpecialUnits"/>).</summary>
    public FrameUnits OfFrame { get; } = new();

    /// <summary>The parts that move near the camera, for the frame that began them (<see cref="UnitBones.Begin"/>).</summary>
    public UnitBones Bones { get; }

    /// <summary>What <see cref="Choose"/> found last.</summary>
    public UnitDraws Seen => _camera.Of;
    public UnitDraws Shading => _sun.Of;

    /// <summary>1, and less while the camera goes to where icons stand for the units (<see cref="UnitRenderer.UnitMeshFade"/>): that part of their pixels is
    /// drawn. Their shadows stay whole.</summary>
    public float Shown { get; set; } = 1;

    /// <summary>(R6) The poses on the card, also for who draws no model.</summary>
    public UnitTable Table => _table;

    /// <summary>What was sent since the start: the tables of the ticks, and the lists of the frames.</summary>
    public long TickBytes => _table.BytesSent;
    public long FrameBytes { get; private set; }

    /// <summary>Sends the colors when one is another.</summary>
    public void SetArmies(ReadOnlySpan<Colour> colors)
    {
        Span<Vector4> made = stackalloc Vector4[Math.Min(colors.Length, MaxArmies)];
        for (int i = 0; i < made.Length; i++) made[i] = new Vector4(colors[i].R, colors[i].G, colors[i].B, 255) / 255;
        SetArmies(made);
    }

    public void SetArmies(ReadOnlySpan<Vector4> colors)
    {
        colors = colors[..Math.Min(colors.Length, MaxArmies)];
        if (colors.SequenceEqual(_colors.AsSpan(0, colors.Length))) return;
        colors.CopyTo(_colors);
        _device.Upload<Vector4>(_armies, 0, _colors);
    }

    /// <summary>After <see cref="PoseTable.Build"/> for this snapshot. Cheap when the tick is the same.</summary>
    public void Update(PoseTable poses, SimSnapshot cur)
    {
        _table.Update(poses);
        Selection.Update(poses, cur);
    }

    /// <summary>Who is drawn this frame, before the first of the two passes is declared.</summary>
    /// <param name="sun">As it is sent to the shaders; null: no shadows this frame.</param>
    /// <param name="height">Of the picture, in pixels.</param>
    public void Choose(in View view, Sun? sun, int height)
    {
        // The second column of the matrix is as long as the projection's scale: the turn before it changes no length.
        float scale = new Vector3(view.ToScreen.M12, view.ToScreen.M22, view.ToScreen.M32).Length();
        Selection.Take(OfFrame);
        Selection.SetLevels(view, UnitLod.PixelsAtUnitDistance(height, scale), UnitRenderer.LodActive);
        Selection.Select(view, _camera.Of);
        Send(_camera);
        if (sun is { } caster)
        {
            Selection.SelectCasters(view, caster, _sun.Of, UnitRenderer.LodActive);
            Send(_sun);
        }
        // Last: the lists ask for the rows of the units whose parts move.
        Send(ref _ofFrame, ref _ofFrameRoom, OfFrame.Rows, 64, "units of the frame");
        Send(ref _bones, ref _bonesRoom, On(Bones), 1024, "bones of the frame");
        Bones.End();

        static ReadOnlySpan<BoneRow> On(UnitBones bones) => bones.Begun ? bones.Rows : [];
    }

    void Send<T>(ref BufferHandle buffer, ref int room, ReadOnlySpan<T> rows, int least, string name) where T : unmanaged
    {
        if (rows.Length == 0) return;
        Room(ref buffer, ref room, rows.Length, least, Unsafe.SizeOf<T>(), name);
        _device.Upload(buffer, 0, rows);
        FrameBytes += (long)rows.Length * Unsafe.SizeOf<T>();
    }

    void Send(Listed list)
    {
        if (list.Of.Units == 0) return;
        Room(ref list.Entries, ref list.Room, list.Of.Units, 4096, sizeof(uint), "units in view");
        Room(ref list.Draws, ref list.DrawRoom, list.Of.Groups, UnitDraws.Ways * Pool.Count * ModelRow.MaxLevels, Unsafe.SizeOf<IndexedDraw>(), "draws");
        _device.Upload(list.Entries, 0, list.Of.Entries);
        _device.Upload(list.Draws, 0, list.Of.Draws);
        FrameBytes += (long)list.Of.Units * sizeof(uint) + (long)list.Of.Groups * Unsafe.SizeOf<IndexedDraw>();
    }

    /// <summary>A buffer that is filled again every frame, made larger when it must be.</summary>
    void Room(ref BufferHandle buffer, ref int room, int count, int least, int size, string name)
    {
        if (room >= count) return;
        if (room > 0) _device.Destroy(buffer);
        room = Math.Max(least, (int)BitOperations.RoundUpToPowerOf2((uint)count));
        buffer = _device.CreateBuffer("units", name, (long)room * size);
    }

    /// <summary>What <see cref="Draw"/> reads, for the pass that will call it.</summary>
    public GpuPass Declare(GpuPass pass, bool fromSun)
    {
        Listed list = fromSun ? _sun : _camera;
        if (list.Of.Units == 0) return pass;
        pass.Reads(_table.Before).Reads(_table.Now).Reads(list.Entries).Draws(list.Draws).Reads(Pool.Models).Reads(Pool.Vertices).Indices(Pool.Indices);
        if (OfFrame.Count > 0) pass.Reads(_ofFrame);
        if (_bonesRoom > 0) pass.Reads(_bones);
        if (fromSun) return pass;
        if (_skins != null) pass.Reads(_skins.Block);
        if (Pool.Materials.Count > 0) pass.Reads(Pool.Materials.Rows);
        return pass.Reads(_armies).Reads(Pool.Skins);
    }

    /// <param name="fromSun">In a pass with only depth, one sample; else in the picture.</param>
    /// <param name="shadow">Number of the shadow map and of the sampler that compares; 0 = no shadows.</param>
    /// <param name="time">Seconds, for what moves by itself.</param>
    public void Draw(GpuCommands commands, in FrameAddresses frame, bool fromSun, int samples, (uint Map, uint Sampler) shadow, float time)
    {
        Listed list = fromSun ? _sun : _camera;
        if (list.Of.Units == 0) return;
        commands.BindIndices(Pool.Indices);
        commands.Push(Given(commands, list, frame, fromSun, shadow, time));
        if (fromSun)
        {
            var (whole, all) = list.Of.Of(UnitWay.Burning);
            DrawGroups(commands, list, _pipelines.FromSun, (0, whole));
            DrawGroups(commands, list, _pipelines.FromSunBurning, (whole, all));
            return;
        }
        DrawGroups(commands, list, _pipelines.Seen(samples, small: false, Shown < 1), list.Of.Of(UnitWay.Near));
        DrawGroups(commands, list, _pipelines.Seen(samples, small: true, Shown < 1), list.Of.Of(UnitWay.Small));
        DrawGroups(commands, list, _pipelines.Partial(samples), (list.Of.Of(UnitWay.Burning).From, list.Of.Of(UnitWay.Rising).To));
    }

    /// <summary>Whether <see cref="DrawOver"/> has anything to draw.</summary>
    bool Over => _camera.Of.Groups > _camera.Of.Of(UnitWay.Burning).To;

    /// <summary>What <see cref="DrawOver"/> reads.</summary>
    public GpuPass DeclareOver(GpuPass pass) => Over ? Declare(pass, fromSun: false) : pass;

    /// <summary>What is not solid, over the finished picture and in its one sample: the part of a unit that is still to be built, and who is cloaked.</summary>
    public void DrawOver(GpuCommands commands, in FrameAddresses frame, float time)
    {
        if (!Over) return;
        commands.BindIndices(Pool.Indices);
        commands.Push(Given(commands, _camera, frame, fromSun: false, default, time));
        DrawGroups(commands, _camera, _pipelines.Hologram, _camera.Of.Of(UnitWay.Rising));
        DrawGroups(commands, _camera, _pipelines.Cloaked, _camera.Of.Of(UnitWay.Cloaked));
    }

    static void DrawGroups(GpuCommands commands, Listed list, PipelineHandle pipeline, (int From, int To) groups)
    {
        if (groups.From == groups.To) return;
        commands.SetPipeline(pipeline);
        commands.DrawIndexedIndirect(list.Draws, groups.From, groups.To - groups.From);
    }

    UnitsParameters Given(GpuCommands commands, Listed list, in FrameAddresses frame, bool fromSun, (uint Map, uint Sampler) shadow, float time)
    {
        var given = new UnitsParameters
        {
            Frame = frame.Frame, Before = commands.AddressOf(_table.Before), Now = commands.AddressOf(_table.Now), Seen = commands.AddressOf(list.Entries), Models = commands.AddressOf(Pool.Models),
            Vertices = commands.AddressOf(Pool.Vertices), Time = time, OfFrame = OfFrame.Count > 0 ? commands.AddressOf(_ofFrame) : 0, Bones = _bonesRoom > 0 ? commands.AddressOf(_bones) : 0,
        };
        if (!fromSun)
        {
            (given.Skins, given.Armies, given.Lights) = (commands.AddressOf(Pool.Skins), commands.AddressOf(_armies), frame.Lights);
            given.CadMaterials = Pool.Materials.Count > 0 ? commands.AddressOf(Pool.Materials.Rows) : 0;
            (given.ShadowMap, given.ShadowSampler, given.Shown, given.Emissive) = (shadow.Map, shadow.Sampler, Shown, PostFx.Enabled ? PostFx.Emissive : 1);
            if (_skins != null)
                (given.Materials, given.Looks) = (commands.AddressOf(_skins.Block), (DetailTextures.Enabled ? UnitsParameters.Patterns : 0) | (UnitRenderer.MaterialsOn ? UnitsParameters.Surfaces : 0));
        }
        return given;
    }

    public void Dispose()
    {
        foreach (Listed list in (Listed[])[_camera, _sun])
        {
            if (list.Room > 0) { _device.Destroy(list.Draws); _device.Destroy(list.Entries); }
        }
        if (_ofFrameRoom > 0) _device.Destroy(_ofFrame);
        if (_bonesRoom > 0) _device.Destroy(_bones);
        _device.Destroy(_armies);
        _table.Dispose();
        Pool.Dispose();
    }
}
