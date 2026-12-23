using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Gpu;

namespace Rts.GpuLab.Samples;

/// <summary>A field of cubes in one draw: rows by address, a texture with a sampler, reversed depth.</summary>
public sealed class InstancesSample : Sample
{
    const int Side = 12;

    [StructLayout(LayoutKind.Sequential)]
    record struct CubeRow(Vector4 PlaceAndSize, Vector4 Color);

    [StructLayout(LayoutKind.Sequential)]
    record struct CubesParameters(Matrix4x4 Camera, ulong Table);

    PipelineHandle _pipeline;
    BufferHandle _rows;
    TextureHandle _pattern, _depth;
    SamplerHandle _sampler;

    protected override void Load(GpuFormat color)
    {
        _pipeline = Device.CreatePipeline("instances", Shader("instances.vert"), Shader("instances.frag"), color, depth: true);
        var rows = new CubeRow[Side * Side];
        for (int i = 0; i < rows.Length; i++)
        {
            int x = i % Side, z = i / Side;
            rows[i] = new CubeRow(new Vector4(x - Side / 2, (x * 7 + z * 3) % 5 * 0.3f, z - Side / 2, 0.75f), new Vector4(x / (float)Side, 0.6f, z / (float)Side, 1));
        }
        _rows = Device.CreateBuffer("lab", "cube rows", Marshal.SizeOf<CubeRow>() * rows.Length);
        Device.Upload<CubeRow>(_rows, 0, rows);

        _pattern = Device.CreateTexture("lab", "pattern", 2, 2, GpuFormat.Rgba8, GpuTextureUse.Sampled);
        Device.UploadTexture(_pattern, [255, 255, 255, 255, 128, 128, 128, 255, 128, 128, 128, 255, 255, 255, 255, 255]);
        _sampler = Device.CreateSampler("pattern", linear: false, repeat: true);
    }

    public override void Draw(GpuCommands commands, TextureHandle target, int frame)
    {
        var (width, height, _) = Device.Describe(target);
        if (!_depth.IsValid || Device.Describe(_depth) is var d && (d.Width != width || d.Height != height))
        {
            if (_depth.IsValid) Device.Destroy(_depth);
            _depth = Device.CreateTexture("lab", "depth", width, height, GpuFormat.Depth32, GpuTextureUse.DepthTarget);
        }
        commands.Barrier(target, GpuUse.Undefined, GpuUse.ColorTarget);
        commands.Barrier(_depth, GpuUse.Undefined, GpuUse.DepthTarget);
        commands.BeginPass("cubes", target, Background, _depth);
        commands.SetPipeline(_pipeline);
        commands.BindTexture(_pattern, _sampler);
        commands.Push(new CubesParameters(Camera(width / (float)height, frame * 0.01f), Device.AddressOf(_rows)));
        commands.Draw(36, Side * Side);
        commands.EndPass();
    }

    /// <summary>System.Numerics as it is, then Vulkan's two habits: y down, and depth reversed (1 near, 0 far).</summary>
    static Matrix4x4 Camera(float aspect, float angle)
    {
        var eye = new Vector3(9 * MathF.Sin(angle), 8, 9 * MathF.Cos(angle));
        var toVulkan = new Matrix4x4(1, 0, 0, 0, 0, -1, 0, 0, 0, 0, -1, 0, 0, 0, 1, 1);
        return Matrix4x4.CreateLookAt(eye, Vector3.Zero, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(1, aspect, 0.5f, 100) * toVulkan;
    }

    public override void Dispose()
    {
        Device.Destroy(_pipeline);
        Device.Destroy(_rows);
        Device.Destroy(_pattern);
        Device.Destroy(_sampler);
        if (_depth.IsValid) Device.Destroy(_depth);
    }
}
