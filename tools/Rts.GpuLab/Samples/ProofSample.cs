using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.ShaderData;
using Rts.Gpu;

namespace Rts.GpuLab.Samples;

/// <summary>
/// The proof scene of track R (decision DV1) and the example of docs/architecture/gpu.md "How to write a pass": a field of
/// tanks from unit rows, posed between two ticks by the vertex shader; the sun's shadow map; 4 samples a pixel in 16-bit
/// floats, resolved; the tone map; a line of text. The rows come from a formula of slot and tick: no simulation.
/// </summary>
public sealed class ProofSample : Sample
{
    public const int FramesPerTick = 6;
    const int Side = 128, ShadowSide = 2048;
    // The depth is hardly more than the lit field needs under this sun (205). The include's bias is a part of it: with 260 a gun lay just
    // that far above its hull, and its shadow there came and went in stripes.
    const float Spacing = 3.5f, ShadowReach = 130, ShadowDepth = 210;

    public int Tanks { get; init; } = Side * Side;

    /// <summary>Where a smaller field begins in the grid of the whole one: the camera looks at row 108 of its 128.</summary>
    public int FirstSlot { get; init; }

    /// <summary>300 triangles a tank; otherwise 60.</summary>
    public bool Detailed { get; init; } = true;

    /// <summary>Only to measure (DV1): the processor calculates each pose at each frame, the vertex shader reads one matrix.</summary>
    public bool Matrices { get; init; }

    /// <summary>What the last <see cref="Draw"/> spent on the rows of a new tick, on sending them (1 MB), and on the matrices.</summary>
    public TimeSpan Filling { get; private set; }
    public TimeSpan Sending { get; private set; }
    public TimeSpan Posing { get; private set; }

    /// <summary>What changes at each frame, in one buffer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    struct ProofFrame { public View View; public Sun Sun; public Fog Fog; }

    [StructLayout(LayoutKind.Sequential)]
    record struct ProofVertex(float X, float Y, float Z, uint Normal, uint Color, uint Bone);

    [StructLayout(LayoutKind.Sequential)]
    record struct ProofMatrix(Vector4 X, Vector4 Y, Vector4 Z, Vector4 Tint);

    [StructLayout(LayoutKind.Sequential)]
    record struct ProofParameters(ulong View, ulong Sun, ulong Fog, ulong Before, ulong Now, ulong Matrices, ulong Corners, uint ShadowMap, uint ShadowSampler);

    [StructLayout(LayoutKind.Sequential)]
    record struct ToneParameters(uint Picture, uint Smoothing, float Exposure);

    [StructLayout(LayoutKind.Sequential)]
    record struct TextParameters(ulong Glyphs, Vector2 PictureSize, float Scale, uint Atlas, uint Smoothing);

    PipelineHandle _shadowPipeline, _tankPipeline, _tonePipeline, _textPipeline;
    BufferHandle _frame, _corners, _indices, _before, _now, _matrices, _glyphs;
    TextureHandle _shadowMap, _samples, _depth, _picture, _atlas;
    SamplerHandle _comparing, _nearest;
    UnitRow[] _rowsBefore = [], _rowsNow = [];
    ProofMatrix[] _poses = [];
    int _tankIndices, _tick = int.MinValue, _letters;

    protected override void Load(GpuFormat color)
    {
        string kind = Matrices ? "-matrix" : "";
        _shadowPipeline = Device.CreatePipeline(new GpuPipeline("proof shadow") { Vertex = Shader($"proof-shadow{kind}.vert"), Depth = true });
        _tankPipeline = Device.CreatePipeline(new GpuPipeline("proof tanks") { Vertex = Shader($"proof{kind}.vert"), Fragment = Shader("proof.frag"), Color = GpuFormat.Rgba16F, Depth = true, Samples = 4 });
        _tonePipeline = Device.CreatePipeline(new GpuPipeline("proof tone map") { Vertex = Shader("cells.vert"), Fragment = Shader("proof-tone.frag"), Color = color });
        _textPipeline = Device.CreatePipeline(new GpuPipeline("proof text") { Vertex = Shader("proof-text.vert"), Fragment = Shader("proof-text.frag"), Color = color, Blend = true });

        _shadowMap = Device.CreateTexture("lab", "sun shadow", ShadowSide, ShadowSide, GpuFormat.Depth32, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
        _samples = Device.CreateTarget("lab", "samples", GpuFormat.Rgba16F, GpuTextureUse.ColorTarget, samples: 4);
        _depth = Device.CreateTarget("lab", "depth", GpuFormat.Depth32, GpuTextureUse.DepthTarget, samples: 4);
        _picture = Device.CreateTarget("lab", "resolved", GpuFormat.Rgba16F, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
        _comparing = Device.CreateSampler("shadow", linear: false, repeat: false, compare: true);
        _nearest = Device.CreateSampler("nearest", linear: false, repeat: false);

        var (corners, indices) = Mesh();
        _corners = Filled<ProofVertex>("corners", corners);
        _indices = Filled<uint>("indices", indices);
        _tankIndices = indices.Length - 6;
        (_rowsBefore, _rowsNow) = (new UnitRow[Tanks + 1], new UnitRow[Tanks + 1]); // the last row is the ground
        _before = Device.CreateBuffer("lab", "rows, one", (Tanks + 1) * Unsafe.SizeOf<UnitRow>());
        _now = Device.CreateBuffer("lab", "rows, other", (Tanks + 1) * Unsafe.SizeOf<UnitRow>());
        _frame = Device.CreateBuffer("lab", "frame", Unsafe.SizeOf<ProofFrame>());
        if (Matrices)
        {
            _poses = new ProofMatrix[Tanks + 1];
            _matrices = Device.CreateBuffer("lab", "matrices", _poses.Length * Unsafe.SizeOf<ProofMatrix>());
        }
        var (pixels, width, rows) = ProofText.Line("VULKAN PROOF");
        _atlas = Device.CreateTexture("lab", "atlas", width, ProofText.CellHeight, GpuFormat.Rgba8, GpuTextureUse.Sampled);
        Device.UploadTexture(_atlas, pixels);
        _glyphs = Filled<GlyphRow>("glyphs", rows);
        _letters = rows.Length;
    }

    BufferHandle Filled<T>(string name, T[] content) where T : unmanaged
    {
        BufferHandle buffer = Device.CreateBuffer("lab", name, content.Length * Unsafe.SizeOf<T>());
        Device.Upload<T>(buffer, 0, content);
        return buffer;
    }

    public override void Draw(GpuCommands commands, TextureHandle target, int frame)
    {
        var (width, height, _) = Device.Describe(target);
        Device.ResizeTargets(width, height);
        ProofFrame now = Frame(width / (float)height, frame);
        Tick(frame / FramesPerTick);
        Device.Upload<ProofFrame>(_frame, 0, [now]);
        if (Matrices) Pose(now.View);

        Units(commands, commands.Pass("sun shadow").Depth(_shadowMap), _shadowPipeline, lit: false);
        Units(commands, commands.Pass("tanks").Color(_samples, new Vector4(now.Fog.HazeColor, 1), resolve: _picture).Depth(_depth).Reads(_shadowMap), _tankPipeline, lit: true);

        commands.Pass("tone map").Color(target, Vector4.Zero).Reads(_picture).Begin();
        commands.SetPipeline(_tonePipeline);
        commands.Push(new ToneParameters(commands.NumberOf(_picture), Device.NumberOf(_nearest), Exposure: 1));
        commands.Draw(3);
        commands.EndPass();

        commands.Pass("text").Color(target, null).Reads(_glyphs).Begin();
        commands.SetPipeline(_textPipeline);
        commands.Push(new TextParameters(commands.AddressOf(_glyphs), new Vector2(width, height), Math.Max(1, height / 200), Device.NumberOf(_atlas), Device.NumberOf(_nearest)));
        commands.Draw(6 * _letters);
        commands.EndPass();
    }

    /// <summary>Tanks and ground, seen from the sun or from the camera: the same draws.</summary>
    void Units(GpuCommands commands, GpuPass pass, PipelineHandle pipeline, bool lit)
    {
        pass.Reads(_frame).Reads(_corners).Indices(_indices);
        if (Matrices) pass.Reads(_matrices);
        else pass.Reads(_before).Reads(_now);
        pass.Begin();
        commands.SetPipeline(pipeline);
        commands.BindIndices(_indices);
        ulong frame = commands.AddressOf(_frame);
        commands.Push(new ProofParameters(
            View: frame, Sun: frame + (ulong)Unsafe.SizeOf<View>(), Fog: frame + (ulong)(Unsafe.SizeOf<View>() + Unsafe.SizeOf<Sun>()),
            Before: Matrices ? 0 : commands.AddressOf(_before), Now: Matrices ? 0 : commands.AddressOf(_now), Matrices: Matrices ? commands.AddressOf(_matrices) : 0,
            Corners: commands.AddressOf(_corners), ShadowMap: lit ? commands.NumberOf(_shadowMap) : 0, ShadowSampler: Device.NumberOf(_comparing)));
        commands.DrawIndexed(_tankIndices, Tanks);
        commands.DrawIndexed(6, 1, firstIndex: _tankIndices, firstInstance: Tanks);
        commands.EndPass();
    }

    /// <summary>
    /// Two buffers change places at each tick, and the older one is filled while the frame before may still read it: the
    /// card itself orders the copy after that frame (<see cref="GpuDevice.Upload{T}"/>), so no third buffer is needed.
    /// </summary>
    void Tick(int tick)
    {
        (Filling, Sending) = (default, default);
        if (tick == _tick) return;
        if (tick != _tick + 1) Write(tick - 1); // the first frame, or a jump
        Write(tick);
        _tick = tick;
    }

    void Write(int tick)
    {
        long start = Stopwatch.GetTimestamp();
        (_before, _now, _rowsBefore, _rowsNow) = (_now, _before, _rowsNow, _rowsBefore);
        for (int slot = 0; slot < Tanks; slot++) _rowsNow[slot] = Row(FirstSlot + slot, tick);
        _rowsNow[Tanks] = new UnitRow { Position = Focus, Scale = 1, Rotation = Quaternion.Identity, Built = 1, Tint = uint.MaxValue };
        Filling = Stopwatch.GetElapsedTime(start);
        start = Stopwatch.GetTimestamp();
        Device.Upload<UnitRow>(_now, 0, _rowsNow);
        Sending = Stopwatch.GetElapsedTime(start);
    }

    /// <summary>Each tank drives in a small circle. Its heading h looks along (cos h, sin h) and is never wrapped.</summary>
    static UnitRow Row(int slot, int tick)
    {
        float heading = slot * 0.7f + tick * 0.09f;
        var (sin, cos) = MathF.SinCos(heading);
        int army = (slot % Side / 16 + slot / Side / 16) % 4;
        return new UnitRow
        {
            Position = Focus + new Vector3((slot % Side - Side / 2) * Spacing + sin * 0.8f, 0, (slot / Side - Side + 20) * Spacing - cos * 0.8f),
            Scale = 1 + 0.15f * MathF.Sin(slot * 1.3f), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -heading),
            Built = 1, ModelAndArmy = (uint)army << 16, Tint = army switch { 0 => 0xFFE08850, 1 => 0xFF4858E0, 2 => 0xFF60C070, _ => 0xFF50C0E0 },
        };
    }

    void Pose(in View view)
    {
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < _poses.Length; i++)
        {
            UnitRow pose = UnitRow.Between(view, _rowsBefore[i], _rowsNow[i]);
            Matrix4x4 m = Matrix4x4.CreateFromQuaternion(pose.Rotation) * pose.Scale;
            _poses[i] = new ProofMatrix(new(m.M11, m.M21, m.M31, pose.Position.X), new(m.M12, m.M22, m.M32, pose.Position.Y), new(m.M13, m.M23, m.M33, pose.Position.Z), Unpacked(pose.Tint));
        }
        Device.Upload<ProofMatrix>(_matrices, 0, _poses);
        Posing = Stopwatch.GetElapsedTime(start);
    }

    static Vector4 Unpacked(uint color) => new Vector4(color & 255, color >> 8 & 255, color >> 16 & 255, color >> 24) / 255;

    /// <summary>Far from the map's corner on purpose: the shaders subtract the camera first.</summary>
    static readonly Vector3 Focus = new(3000, 0, 2500);

    /// <summary>The camera goes slowly round the focus. The sun, the sky and the haze of today's game (Shaders/Atmosphere.cs).</summary>
    static ProofFrame Frame(float aspect, int frame)
    {
        Vector3 offset = Vector3.Transform(new Vector3(0, 22, 30), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.25f + frame * 0.001f));
        float far = offset.Length();
        Vector3 toSun = Vector3.Normalize(new Vector3(-0.5f, 0.75f, 0.3f)), middle = new(0, 0, -ShadowReach * 0.7f);
        // From the camera to the middle of the lit field, then turned to the sun: depth 1 at its side, 0 at the other.
        Matrix4x4 toShadow = Matrix4x4.CreateTranslation(offset - middle) * Matrix4x4.CreateLookAt(toSun * ShadowDepth / 2, Vector3.Zero, Vector3.UnitY)
            * new Matrix4x4(1 / ShadowReach, 0, 0, 0, 0, 1 / ShadowReach, 0, 0, 0, 0, 1 / ShadowDepth, 0, 0, 0, 1, 1);
        return new ProofFrame
        {
            View = View.Of(Focus, offset, Vector3.UnitY, fovY: 0.9f, aspect, near: 0.5f, part: frame % FramesPerTick / (float)FramesPerTick),
            Sun = new Sun { ToShadow = toShadow, Direction = new Vector4(toSun, 0), Color = new Vector4(1.05f, 0.98f, 0.88f, 0), Sky = SkyBands.Hemisphere(new(0.40f, 0.46f, 0.56f), new(0.26f, 0.24f, 0.21f)) },
            Fog = new Fog { HazeColor = new(0.63f, 0.71f, 0.79f), HazeFrom = far * 1.25f + 30, HazeTo = far * 4.5f + 260 },
        };
    }

    /// <summary>The tank looks along x. The first five boxes are the one of 60 triangles.</summary>
    static readonly (Vector3 Middle, Vector3 Size, uint Color)[] Boxes =
    [
        (new(0, 0.55f, 0), new(2.4f, 0.5f, 1.1f), 0xFFD8D8D8), (new(0, 0.32f, 0.72f), new(2.5f, 0.6f, 0.34f), 0xFF484848), (new(0, 0.32f, -0.72f), new(2.5f, 0.6f, 0.34f), 0xFF484848),
        (new(-0.15f, 1, 0), new(1.1f, 0.4f, 0.9f), 0xFFFFFFFF), (new(1.05f, 1.05f, 0), new(1.4f, 0.14f, 0.14f), 0xFF909090),
        .. Enumerable.Range(0, 12).Select(i => (new Vector3(-1 + i / 2 * 0.4f, 0.26f, i % 2 == 0 ? 0.92f : -0.92f), new Vector3(0.3f, 0.3f, 0.08f), 0xFF707070)),
        (new(0, 0.66f, 0.74f), new(2.56f, 0.06f, 0.42f), 0xFFC0C0C0), (new(0, 0.66f, -0.74f), new(2.56f, 0.06f, 0.42f), 0xFFC0C0C0), (new(1.1f, 0.72f, 0), new(0.4f, 0.2f, 1), 0xFFB0B0B0),
        (new(1.8f, 1.05f, 0), new(0.2f, 0.22f, 0.22f), 0xFF606060), (new(-0.3f, 1.25f, 0.15f), new(0.35f, 0.12f, 0.35f), 0xFFB0B0B0), (new(-0.55f, 1.6f, -0.3f), new(0.05f, 0.8f, 0.05f), 0xFF303030),
        (new(-1.25f, 0.68f, 0.3f), new(0.3f, 0.14f, 0.14f), 0xFF585858), (new(-1.25f, 0.68f, -0.3f), new(0.3f, 0.14f, 0.14f), 0xFF585858),
    ];

    /// <summary>Boxes with four corners a side, then the ground: one side of its own, six indices.</summary>
    (ProofVertex[] Corners, uint[] Indices) Mesh()
    {
        var corners = new List<ProofVertex>();
        var indices = new List<uint>();
        void Face(Vector3 middle, Vector3 half, int axis, int side, uint color)
        {
            uint first = (uint)corners.Count, normal = (uint)(byte)(sbyte)(127 * side) << 8 * axis;
            foreach (var (u, v) in ((int, int)[])[(-1, -1), (1, -1), (1, 1), (-1, 1)])
            {
                Vector3 at = middle;
                at[axis] += half[axis] * side;
                at[(axis + 1) % 3] += half[(axis + 1) % 3] * u;
                at[(axis + 2) % 3] += half[(axis + 2) % 3] * v;
                corners.Add(new ProofVertex(at.X, at.Y, at.Z, normal, color, 0));
            }
            indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        foreach (var (middle, size, color) in Boxes[..(Detailed ? 25 : 5)])
            for (int face = 0; face < 6; face++) Face(middle, size / 2, face / 2, face % 2 * 2 - 1, color);
        Face(Vector3.Zero, new Vector3(1500, 0, 1500), 1, 1, 0xFF5C7A72);
        return ([.. corners], [.. indices]);
    }

    public override void Dispose()
    {
        foreach (PipelineHandle pipeline in (PipelineHandle[])[_shadowPipeline, _tankPipeline, _tonePipeline, _textPipeline]) Device.Destroy(pipeline);
        foreach (BufferHandle buffer in (BufferHandle[])[_frame, _corners, _indices, _before, _now, _glyphs]) Device.Destroy(buffer);
        foreach (TextureHandle texture in (TextureHandle[])[_shadowMap, _samples, _depth, _picture, _atlas]) Device.Destroy(texture);
        Device.Destroy(_comparing);
        Device.Destroy(_nearest);
        if (Matrices) Device.Destroy(_matrices);
    }
}
