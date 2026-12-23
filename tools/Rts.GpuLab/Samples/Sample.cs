using Rts.Gpu;

namespace Rts.GpuLab.Samples;

/// <summary>A small thing to draw. The tests, the window and the picture files all draw these same classes.</summary>
public abstract class Sample : IDisposable
{
    protected GpuDevice Device { get; private set; } = null!;

    /// <summary>Behind the cubes. The reference pictures have this one; a window takes a dark one, it stands on someone's desktop.</summary>
    public System.Numerics.Vector4 Background { get; set; } = new(0.3f, 0.5f, 0.8f, 1);

    public static readonly string[] Names = ["triangle", "instances", "compute", "textures"];

    public static Sample Create(string name, GpuDevice device, GpuFormat color)
    {
        Sample sample = name switch
        {
            "triangle" => new TriangleSample(), "instances" => new InstancesSample(), "compute" => new ComputeSample(), "textures" => new TexturesSample(),
            _ => throw new ArgumentException($"no sample '{name}': {string.Join(", ", Names)}"),
        };
        sample.Device = device;
        sample.Load(color);
        return sample;
    }

    protected abstract void Load(GpuFormat color);

    /// <summary>Draws into a target whose content may be lost.</summary>
    public abstract void Draw(GpuCommands commands, TextureHandle target, int frame);

    public abstract void Dispose();

    public static GpuShader Shader(string name)
    {
        using Stream stream = typeof(Sample).Assembly.GetManifestResourceStream(name + ".spv") ?? throw new FileNotFoundException("no shader " + name);
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return new GpuShader(name, bytes);
    }

    /// <summary>Draws one frame without a window and returns its pixels, RGBA from the top row.</summary>
    public static byte[] Render(GpuDevice device, string name, int width, int height, int frame = 0)
    {
        TextureHandle target = device.CreateTexture("lab", "picture", width, height, GpuFormat.Rgba8Srgb, GpuTextureUse.ColorTarget);
        using Sample sample = Create(name, device, GpuFormat.Rgba8Srgb);
        device.EndLoading();
        sample.Draw(device.BeginFrame(), target, frame);
        device.EndFrame();
        byte[] pixels = device.Read(target);
        device.Destroy(target);
        return pixels;
    }
}
