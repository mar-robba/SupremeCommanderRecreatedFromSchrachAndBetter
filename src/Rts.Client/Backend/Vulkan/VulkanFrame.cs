using System.Numerics;
using Rts.Gpu;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>
/// (VK4) The game's frame on Vulkan: the device, one picture as large as the window (<see cref="Target"/>), and its copy to the window.
/// <para>
/// <b>How to add to it.</b> Order of a frame: (1) the scene records its passes at the marked place of
/// <c>GameSession.FrameVulkan</c>, through <see cref="Commands"/>, the last of them into <see cref="Target"/>; (2) <see cref="End"/> records what
/// <see cref="Draw2D"/> collected since the frame began, on top; (3) the picture goes to the window. A pass that draws into <see cref="Target"/>
/// declares <c>Color(frame.Target, frame.Background())</c>: the colour of <see cref="Draw2D.Clear"/> for the first pass of the frame,
/// null (keep what is there) for those after it. Pipelines are made in the constructor, before <c>EndLoading</c>.
/// </para>
/// </summary>
public sealed class VulkanFrame : IDisposable
{
    /// <summary>Colours as the screen wants them (display-encoded), like the window of OpenGL: nothing is converted on the way.</summary>
    public const GpuFormat TargetFormat = GpuFormat.Rgba8;

    private struct PresentParameters { public uint Picture, Smoothing, Encoded; }

    public readonly GpuDevice Device;
    public readonly TextureHandle Target;
    /// <summary>(VK5) The world's passes.</summary>
    public readonly Rendering.ScenePasses Scene;
    /// <summary>(VK5) What <see cref="Draw3D"/> collects for the world of this frame.</summary>
    public readonly VulkanDraw3D Solid = Draw3D.Backend as VulkanDraw3D ?? new VulkanDraw3D();
    private readonly VulkanDraw2D _flat;
    private readonly GpuSwapchain? _chain;
    private readonly PipelineHandle _present;
    private readonly SamplerHandle _smoothing;
    private GpuCommands? _commands;
    private Vector4? _background;

    /// <summary>Size of <see cref="Target"/> in pixels of the card.</summary>
    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <param name="options">With a <c>Surface</c> the picture goes to that window, else it stays in <see cref="Target"/>.</param>
    public VulkanFrame(GpuOptions options, VulkanDraw2D flat, bool vsync = true)
    {
        _flat = flat;
        Device = new GpuDevice(options);
        Console.WriteLine($"vulkan: {Device.Adapter.Name}, driver {Device.Adapter.Driver}, validation {(Device.Validating ? "on" : "off")}");
        Target = Device.CreateTarget("frame", "picture", TargetFormat, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
        if (options.Surface is { } window)
        {
            _chain = Device.CreateSwapchain(window, vsync);
            _smoothing = Device.CreateSampler("frame", linear: true, repeat: false);
            _present = Device.CreatePipeline(new GpuPipeline("present") { Vertex = Shader("present.vert"), Fragment = Shader("present.frag"), Color = _chain.Format });
        }
        flat.Load(this);
        Scene = new Rendering.ScenePasses(Device); // (VK5)
        Device.EndLoading();
    }

    /// <summary>A shader of <c>src/Rts.Client/Shaders</c> by its file's name, compiled by the build.</summary>
    public static GpuShader Shader(string name)
    {
        using Stream stream = typeof(VulkanFrame).Assembly.GetManifestResourceStream(name + ".spv") ?? throw new FileNotFoundException("no shader " + name);
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return new GpuShader(name, bytes);
    }

    /// <summary>The window shows each picture with the screen's refresh; can change at any frame.</summary>
    internal bool Vsync { set { if (_chain != null) _chain.Vsync = value; } }

    /// <summary>For tests: the desktop takes the window's surface away and gives no other.</summary>
    internal void SimulateLostWindow() => (_chain ?? throw new GpuException("--lose-window needs a window")).SimulateLoss();

    /// <summary>Records the passes of the frame that is open.</summary>
    public GpuCommands Commands => _commands ?? throw new GpuException("drawing outside GameWindow.BeginFrame / EndFrame");

    /// <summary>What the next pass into <see cref="Target"/> starts from; see the class.</summary>
    public Vector4? Background()
    {
        var first = _background;
        _background = null;
        return first;
    }

    internal void Begin(int width, int height)
    {
        // A window out of sight keeps the size it had (SdlWindow), and Acquire gives no image: the frame is drawn into Target and not shown.
        (Width, Height) = (width, height);
        Device.ResizeTargets(Width, Height);
        _commands = Device.BeginFrame();
        Clear(Colour.Black);
        Solid.Clear();
    }

    /// <summary><see cref="Draw2D.Clear"/>: what was drawn before it in this frame is gone.</summary>
    internal void Clear(Colour c) => _background = new Vector4(c.R, c.G, c.B, c.A) / 255f;

    internal void End()
    {
        Finish();
        if (_chain?.Acquire() is { } image)
        {
            Commands.Pass("present").Color(image, Vector4.Zero).Reads(Target).Begin();
            Commands.SetPipeline(_present);
            bool encoded = _chain.Format is GpuFormat.Rgba8Srgb or GpuFormat.Bgra8Srgb;
            Commands.Push(new PresentParameters { Picture = Commands.NumberOf(Target), Smoothing = Device.NumberOf(_smoothing), Encoded = encoded ? 1u : 0 });
            Commands.Draw(3);
            Commands.EndPass();
        }
        _commands = null;
        Device.EndFrame(_chain);
    }

    private void Finish()
    {
        _flat.Record(this);
        if (Background() is not { } nothing) return;
        Commands.Pass("background").Color(Target, nothing).Begin();
        Commands.EndPass();
    }

    /// <summary>The picture as drawn so far. What the frame draws after it goes on top of the same picture.</summary>
    public Picture ReadScreen()
    {
        Finish();
        Device.EndFrame();
        var picture = LastScreen();
        _commands = Device.BeginFrame();
        return picture;
    }

    /// <summary>(VK8) Between two frames: the picture the player sees.</summary>
    public Picture LastScreen()
    {
        byte[] pixels = Device.Read(Target);
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255; // a screen is not transparent
        return new Picture(Width, Height, pixels);
    }

    public void Dispose()
    {
        _flat.Dispose();
        Scene.Dispose();
        if (_chain != null)
        {
            Device.Destroy(_present);
            Device.Destroy(_smoothing);
            _chain.Dispose();
        }
        Device.Destroy(Target);
        Device.Dispose();
    }
}
