using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Gpu;

namespace Rts.Client.Rendering;

/// <summary>(VK7) Draws the trees and rocks of a map (<see cref="SceneProps"/>) in the pass "world", among what is solid.</summary>
public sealed class PropPass : IDisposable
{
    /// <summary>props-draw.glsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct PropParameters
    {
        public ulong View, Sun, Fog, Sky, Lights, Rows, List, Corners;
        public int Tick;
        public float Part;
        public uint ShadowMap, ShadowSampler;
        public Vector3 Moss;
        public float MossAmount;
        public Vector3 RockGlow;
        public float Fade;
    }

    private readonly GpuDevice _device;
    private readonly PipelineHandle _one, _four;

    public PropPass(GpuDevice device)
    {
        _device = device;
        var made = new GpuPipeline("props 1") { Vertex = VulkanFrame.Shader("props.vert"), Fragment = VulkanFrame.Shader("props.frag"), Color = ScenePasses.WorldFormat, Depth = true, FrontOnly = true };
        (_one, _four) = (device.CreatePipeline(made), device.CreatePipeline(made with { Name = "props 4", Samples = 4 }));
    }

    /// <summary>The pass must have declared the props (<see cref="SceneProps.Declare"/>); the addresses are those of this frame's block.</summary>
    public void Draw(GpuCommands commands, SceneProps? props, (ulong View, ulong Sun, ulong Fog, ulong Sky) frame, ulong lights, (uint Map, uint Sampler) shadow, int samples)
    {
        float fade = UnitRenderer.MeshFade(Atmosphere.CameraDistance);
        if (props is not { Count: > 0 } || fade <= 0.001f) return;
        var (rows, list, corners) = props.Addresses(commands);
        commands.SetPipeline(samples > 1 ? _four : _one);
        commands.Push(new PropParameters
        {
            View = frame.View, Sun = frame.Sun, Fog = frame.Fog, Sky = frame.Sky, Lights = lights, Rows = rows, List = list, Corners = corners,
            Tick = props.Tick, Part = props.Part, ShadowMap = shadow.Map, ShadowSampler = shadow.Sampler,
            Moss = props.Look.Moss, MossAmount = props.Look.MossAmount, RockGlow = props.Look.RockGlow, Fade = fade,
        });
        props.Draw(commands);
    }

    public void Dispose()
    {
        _device.Destroy(_one);
        _device.Destroy(_four);
    }
}
