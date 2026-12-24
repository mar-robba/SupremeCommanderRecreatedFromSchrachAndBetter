using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Gpu;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client.Rendering.Cad;

/// <summary>(VK7) A model of the stage on the card: one list of corners and indices for all its chunks, each corner with the number of its node, and
/// the matrices of the nodes and of the flashes, written again for each picture.</summary>
public sealed class StageOnCard : IDisposable
{
    private readonly GpuDevice _device;
    public readonly BufferHandle Corners, Indices, Places;
    public readonly int IndexCount, Nodes;

    public StageOnCard(GpuDevice device, StageModel m)
    {
        _device = device;
        var corners = new StageVulkan.StageCorner[m.Mesh.Vertices];
        var indices = new uint[m.Mesh.Triangles * 3];
        int first = 0;
        foreach (var chunk in m.Mesh.Kept)
        {
            var d = chunk.Builder.Build();
            for (int i = 0; i < d.Positions.Length; i++)
                corners[first + i] = new StageVulkan.StageCorner { Place = d.Positions[i], Colour = d.Colours[i], Normal = d.Normals[i], Node = (uint)chunk.Node };
            foreach (ushort i in d.Indices!) indices[IndexCount++] = (uint)(first + i);
            first += d.Positions.Length;
        }
        m.Mesh.Kept = []; // a heavy model has them by the hundred megabytes
        Nodes = m.Mesh.Asset.Nodes.Length;
        Corners = device.CreateBuffer("stage", "corners", Math.Max(1, (long)corners.Length) * Unsafe.SizeOf<StageVulkan.StageCorner>());
        Indices = device.CreateBuffer("stage", "indices", Math.Max(1, (long)indices.Length) * sizeof(uint));
        Places = device.CreateBuffer("stage", "places", (Nodes + m.Player.Signals.Aims.Length) * (long)Unsafe.SizeOf<Matrix4x4>()); // a weapon has one flash at a time
        device.Upload<StageVulkan.StageCorner>(Corners, 0, corners);
        device.Upload<uint>(Indices, 0, indices);
    }

    public void Dispose()
    {
        _device.Destroy(Corners);
        _device.Destroy(Indices);
        _device.Destroy(Places);
    }
}

/// <summary>
/// (VK7) The stage on Vulkan: one pass of 4 samples straight into <see cref="VulkanFrame.Target"/>, the text over it as in every frame. A picture for a
/// file has the size of its tile because the window has it (a <see cref="SizeOnlyWindow"/>). Look and parts are those of <see cref="StageShader"/>.
/// </summary>
public sealed class StageVulkan : IStagePicture
{
    [StructLayout(LayoutKind.Sequential)]
    public struct StageScene { public Matrix4x4 ToScreen; public Vector3 Eye; public float Size; public Vector3 Focus; public float Grid; public Vector3 Sun; public float Health; public Vector3 Back; public float Unused; }

    [StructLayout(LayoutKind.Sequential)]
    public struct StageCorner { public Vector3 Place; public Colour Colour; public Vector3 Normal; public uint Node; }

    [StructLayout(LayoutKind.Sequential)]
    public struct StageParameters { public ulong Scene, Corners, Places; public uint Part, FirstFlash; }

    private const uint Model = 0, Ground = 1, Shadow = 2, Flash = 3;
    private readonly VulkanFrame _frame;
    private readonly PipelineHandle _pipeline;
    private readonly BufferHandle _scene;
    private readonly TextureHandle _samples, _depth;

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
        _samples = device.CreateTarget("stage", "samples", VulkanFrame.TargetFormat, GpuTextureUse.ColorTarget, samples: 4);
        _depth = device.CreateTarget("stage", "depth", ScenePasses.DepthFormat, GpuTextureUse.DepthTarget, samples: 4);
    }

    public void Draw(StageModel m, StageView view, List<Matrix4x4> flashes, Action text)
    {
        if ((GameWindow.Width(), GameWindow.Height()) != (view.Width, view.Height)) GameWindow.SetSize(view.Width, view.Height);
        GameWindow.BeginFrame();
        Draw2D.Clear(CadStage.Back);
        var background = _frame.Background()!.Value;
        var device = _frame.Device;
        var card = m.OnCard ??= new StageOnCard(device, m);

        var places = new Matrix4x4[card.Nodes + flashes.Count];
        for (int n = 0; n < card.Nodes; n++) places[n] = m.Player.Node(n);
        flashes.CopyTo(places, card.Nodes);
        device.Upload<Matrix4x4>(card.Places, 0, places);
        device.Upload<StageScene>(_scene, 0, [new StageScene
        {
            ToScreen = ToScreen(view.Camera), Eye = view.Camera.Eye, Size = m.Length, Focus = view.At, Grid = view.Grid,
            Sun = CadStage.Sun, Health = m.Player.Signals.Health, Back = background.AsVector3(),
        }]);

        var commands = _frame.Commands;
        commands.Pass("stage").Color(_samples, background, resolve: _frame.Target).Depth(_depth).Reads(_scene).Reads(card.Corners).Reads(card.Places).Indices(card.Indices).Begin();
        commands.SetPipeline(_pipeline);
        commands.BindIndices(card.Indices);
        var parameters = new StageParameters
        {
            Scene = commands.AddressOf(_scene), Corners = commands.AddressOf(card.Corners), Places = commands.AddressOf(card.Places), FirstFlash = (uint)card.Nodes,
        };
        void Part(uint part)
        {
            parameters.Part = part;
            commands.Push(parameters);
        }
        Part(Ground);
        commands.Draw(6);
        Part(Shadow);
        commands.DrawIndexed(card.IndexCount);
        Part(Model);
        commands.DrawIndexed(card.IndexCount);
        Part(Flash);
        if (flashes.Count > 0) commands.Draw(24 * 3, flashes.Count);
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
        device.Destroy(_samples);
        device.Destroy(_depth);
    }
}
