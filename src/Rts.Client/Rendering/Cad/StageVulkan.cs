using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client.Rendering.Cad;

/// <summary>(VK7) A model of the stage on the card: one list of corners and indices for all its chunks, each corner with the number of its node, and
/// the matrices of the nodes, written again for each picture.</summary>
public sealed class StageOnCard : IDisposable
{
    private readonly GpuDevice _device;
    public readonly BufferHandle Corners, Indices, Places;
    public readonly int Nodes;
    /// <summary>(S3) The levels of the model, each a run of <see cref="Indices"/>; one when it has no table. The rows are the game's, so that the
    /// stage chooses by the game's rule (<see cref="UnitSelection.LevelAt"/>).</summary>
    public readonly ModelRow Levels;
    /// <summary>(TX1) The materials and images of a textured model.</summary>
    public readonly CadMaterialPool Materials;

    public StageOnCard(GpuDevice device, StageModel m)
    {
        _device = device;
        Materials = new CadMaterialPool(device);
        var coarse = m.Mesh.Coarse.Take(ModelRow.MaxLevels - 1).ToArray();
        var corners = new List<StageVulkan.StageCorner>(m.Mesh.Vertices);
        var indices = new List<uint>(m.Mesh.Triangles * 3);
        var levels = new ModelRow();
        void Level(List<CadChunkData> chunks, float error)
        {
            int start = indices.Count;
            foreach (var chunk in chunks)
            {
                var d = chunk.Builder.Build();
                int first = corners.Count;
                for (int i = 0; i < d.Positions.Length; i++)
                {
                    CadSurface? surface = chunk.Surfaces?[i];
                    corners.Add(new StageVulkan.StageCorner
                    {
                        Place = d.Positions[i], Colour = d.Colours![i], Normal = d.Normals![i], Node = (uint)chunk.Node,
                        Uv = surface == null ? default : chunk.Uvs![i], Material = surface == null ? 0 : (uint)Materials.NumberOf(surface),
                    });
                }
                foreach (ushort i in d.Indices!) indices.Add((uint)(first + i));
            }
            levels.Levels[(int)levels.LevelCount++] = new LevelRow { FirstIndex = (uint)start, IndexCount = (uint)(indices.Count - start), Error = error };
        }
        Level(m.Mesh.Kept, 0);
        foreach (var l in coarse) Level(l.Chunks, l.Error);
        Levels = levels;
        (m.Mesh.Kept, m.Mesh.Coarse) = ([], []); // a heavy model has them by the hundred megabytes
        Nodes = m.Mesh.Asset.Nodes.Length;
        Corners = device.CreateBuffer("stage", "corners", Math.Max(1, (long)corners.Count) * Unsafe.SizeOf<StageVulkan.StageCorner>());
        Indices = device.CreateBuffer("stage", "indices", Math.Max(1, (long)indices.Count) * sizeof(uint));
        Places = device.CreateBuffer("stage", "places", Math.Max(1, Nodes) * (long)Unsafe.SizeOf<Matrix4x4>());
        device.Upload<StageVulkan.StageCorner>(Corners, 0, CollectionsMarshal.AsSpan(corners));
        device.Upload<uint>(Indices, 0, CollectionsMarshal.AsSpan(indices));
    }

    public void Dispose()
    {
        _device.Destroy(Corners);
        _device.Destroy(Indices);
        _device.Destroy(Places);
        Materials.Dispose();
    }
}

/// <summary>
/// (VK7) The stage on Vulkan: one pass of 4 samples straight into <see cref="VulkanFrame.Target"/>, the text over it as in every frame. A picture for a
/// file has the size of its tile because the window has it (a <see cref="SizeOnlyWindow"/>). Look and parts are those of <see cref="StageShader"/>.
/// </summary>
public sealed class StageVulkan : IStagePicture
{
    [StructLayout(LayoutKind.Sequential)]
    public struct StageScene
    {
        public Matrix4x4 ToScreen;
        public Vector3 Eye; public float Size;
        public Vector3 Focus; public float Grid;
        public Vector3 Sun; public float Health;
        public Vector3 Back; public float BoxHealth;
        public Matrix4x4 Box;
        public Vector4 BoxTint;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StageCorner { public Vector3 Place; public Colour Colour; public Vector3 Normal; public uint Node; public Vector2 Uv; public uint Material, Unused; }

    [StructLayout(LayoutKind.Sequential)]
    public struct StageMarkData { public Matrix4x4 Place; public Vector4 Colour; }

    [StructLayout(LayoutKind.Sequential)]
    public struct StageParameters { public ulong Scene, Corners, Places, Marks; public uint Part, FirstStreak; public ulong CadMaterials; }

    private const uint Model = 0, Ground = 1, Shadow = 2, Flash = 3, Box = 4, BoxShadow = 5, Streak = 6;
    private readonly VulkanFrame _frame;
    private readonly PipelineHandle _pipeline;
    private readonly BufferHandle _scene;
    private readonly TextureHandle _samples, _depth;
    private BufferHandle _marks;
    private int _marksCap = 64;

    public int Super => 1;

    public StageVulkan(VulkanFrame frame)
    {
        _frame = frame;
        var device = frame.Device;
        device.BeginLoading();
        _pipeline = device.CreatePipeline(new GpuPipeline("stage")
        {
            Vertex = VulkanFrame.Shader("stage.vert"), Fragment = VulkanFrame.Shader("stage.frag"), Color = VulkanFrame.TargetFormat, Depth = true, Samples = 4,
        });
        device.EndLoading();
        _scene = device.CreateBuffer("stage", "scene", Unsafe.SizeOf<StageScene>());
        _marks = device.CreateBuffer("stage", "marks", (long)_marksCap * Unsafe.SizeOf<StageMarkData>());
        _samples = device.CreateTarget("stage", "samples", VulkanFrame.TargetFormat, GpuTextureUse.ColorTarget, samples: 4);
        _depth = device.CreateTarget("stage", "depth", ScenePasses.DepthFormat, GpuTextureUse.DepthTarget, samples: 4);
    }

    public void Draw(StageModel m, StageView view, List<StageMark> marks, StageBox? box, Action text)
    {
        if ((GameWindow.Width(), GameWindow.Height()) != (view.Width, view.Height)) GameWindow.SetSize(view.Width, view.Height);
        GameWindow.BeginFrame();
        Draw2D.Clear(CadStage.Back);
        var background = _frame.Background()!.Value;
        var device = _frame.Device;
        var card = m.OnCard ??= new StageOnCard(device, m);

        var places = new Matrix4x4[card.Nodes];
        for (int n = 0; n < card.Nodes; n++) places[n] = m.Player.Node(n);
        device.Upload<Matrix4x4>(card.Places, 0, places);

        int balls = 0;
        foreach (var mark in marks) if (mark.Ball) balls++;
        int streaks = marks.Count - balls;
        if (marks.Count > _marksCap)
        {
            device.Destroy(_marks);
            _marksCap = Math.Max(marks.Count, _marksCap * 2);
            _marks = device.CreateBuffer("stage", "marks", (long)_marksCap * Unsafe.SizeOf<StageMarkData>());
        }
        if (marks.Count > 0)
        {
            var data = new StageMarkData[marks.Count];
            int bi = 0, si = balls;
            foreach (var mark in marks)
                data[mark.Ball ? bi++ : si++] = new StageMarkData { Place = mark.Place, Colour = mark.Colour };
            device.Upload<StageMarkData>(_marks, 0, data);
        }

        device.Upload<StageScene>(_scene, 0, [new StageScene
        {
            ToScreen = ToScreen(view.Camera), Eye = view.Camera.Eye, Size = m.Length, Focus = view.At, Grid = view.Grid,
            Sun = CadStage.Sun, Health = 1 - DamageRules.Damage(m.Player.Signals.Health), Back = background.AsVector3(),
            BoxHealth = box?.Health ?? 1f, Box = box?.Place ?? Matrix4x4.Identity, BoxTint = box?.Tint ?? Vector4.Zero,
        }]);

        // (S3) The level by the size of the model in the picture. No memory of the last one: a picture depends on its time alone.
        float pixels = UnitLod.PixelsAtUnitDistance(view.Height, 1 / MathF.Tan(view.Camera.Fov / 2));
        LevelRow level = card.Levels.Levels[UnitSelection.LevelAt(card.Levels, 0, Vector3.Distance(view.Camera.Eye, view.Camera.Target), pixels)];

        var commands = _frame.Commands;
        var pass = commands.Pass("stage").Color(_samples, background, resolve: _frame.Target).Depth(_depth).Reads(_scene).Reads(card.Corners).Reads(card.Places).Indices(card.Indices);
        if (card.Materials.Count > 0) pass.Reads(card.Materials.Rows);
        if (marks.Count > 0) pass.Reads(_marks);
        pass.Begin();
        commands.SetPipeline(_pipeline);
        commands.BindIndices(card.Indices);
        var parameters = new StageParameters
        {
            Scene = commands.AddressOf(_scene), Corners = commands.AddressOf(card.Corners), Places = commands.AddressOf(card.Places),
            Marks = marks.Count > 0 ? commands.AddressOf(_marks) : 0, FirstStreak = (uint)balls,
            CadMaterials = card.Materials.Count > 0 ? commands.AddressOf(card.Materials.Rows) : 0,
        };
        void Part(uint part)
        {
            parameters.Part = part;
            commands.Push(parameters);
        }
        Part(Ground);
        commands.Draw(6);
        Part(Shadow);
        commands.DrawIndexed((int)level.IndexCount, firstIndex: (int)level.FirstIndex);
        if (box != null)
        {
            Part(BoxShadow);
            commands.Draw(36);
        }
        Part(Model);
        commands.DrawIndexed((int)level.IndexCount, firstIndex: (int)level.FirstIndex);
        if (box != null)
        {
            Part(Box);
            commands.Draw(36);
        }
        if (balls > 0)
        {
            Part(Flash);
            commands.Draw(24 * 3, balls);
        }
        if (streaks > 0)
        {
            Part(Streak);
            commands.Draw(6, streaks);
        }
        commands.EndPass();
        text();
    }

    /// <summary>The camera's matrix is OpenGL's (y up, depth −1 near to 1 far); here y goes down and depth from 1 to 0.</summary>
    private static Matrix4x4 ToScreen(in StageCamera camera) =>
        camera.ViewProjection * new Matrix4x4(1, 0, 0, 0, 0, -1, 0, 0, 0, 0, -0.5f, 0, 0, 0, 0.5f, 1);

    public Picture Read()
    {
        var picture = _frame.ReadScreen();
        GameWindow.EndFrame();
        return picture;
    }

    public void Show() => GameWindow.EndFrame();

    public void Dispose()
    {
        var device = _frame.Device;
        device.Destroy(_pipeline);
        device.Destroy(_scene);
        device.Destroy(_marks);
        device.Destroy(_samples);
        device.Destroy(_depth);
    }
}
