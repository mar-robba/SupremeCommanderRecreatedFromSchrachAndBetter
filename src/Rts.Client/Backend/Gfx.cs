using Rts.Gpu;
using Rts.Platform;

namespace Rts.Client;

/// <summary>
/// (VK4) Which library draws: raylib on OpenGL (<c>--gfx gl</c>, the default until VK8) or <c>Rts.Gpu</c> (<c>--gfx vk</c>).
/// The one place that knows; it puts the objects behind the doors before any door is used. There is no way back from
/// Vulkan to OpenGL when Vulkan fails: a message, and the end.
/// </summary>
public static class Gfx
{
    /// <summary>True: nothing may call raylib, because without raylib's window most calls end the process.</summary>
    public static bool Vulkan { get; private set; }

    private static VulkanFrame? _frame;

    /// <summary>The frame on Vulkan: from <see cref="GameWindow.Open"/> to <see cref="GameWindow.Close"/>, only with <see cref="Vulkan"/>.</summary>
    public static VulkanFrame Frame { get => _frame ?? throw new InvalidOperationException("no Vulkan window is open"); internal set => _frame = value; }

    internal static void Closed() => _frame = null;

    /// <summary>Called once, first thing of the program's run.</summary>
    public static void Choose(ClientOptions opt)
    {
        Vulkan = opt.Vulkan;
        ChooseSound(Vulkan);
        if (!Vulkan && (opt.LoseDevice >= 0 || opt.LoseWindow >= 0 || opt.Validation)) throw new ArgumentException("--lose-device, --lose-window and --validation need --gfx vk");
        if (!Vulkan) return;
        var flat = new VulkanDraw2D();
        var options = new GpuOptions
        {
            Validation = opt.Validation ? GpuValidation.Required : new GpuOptions().Validation,
            Adapter = int.TryParse(opt.Gpu, out int card) ? card : null, Kind = opt.Gpu == "cpu" ? GpuKind.Cpu : null, OnMessage = Say,
        };
        if ((opt.Hidden || opt.Stage != null) && (opt.ScreenshotPath ?? opt.UiGallery ?? opt.StageVideo) != null) // the stage shows a window only when it writes no file
        {
            GameWindow.Backend = new VulkanWindow(new SizeOnlyWindow(), options, flat);
            var none = new NoInput();
            (UserInput.Backend, UserInput.Cursor, UserInput.Clipboard) = (none, none, none);
        }
        else
        {
            var window = new SdlWindow();
            string kept = Path.Combine(Rts.Sim.Persistence.UserDirs.Current.ConfigDir, "pipelines"); // beside the settings
            GameWindow.Backend = new VulkanWindow(window, options with { Surface = new WindowSurface(window), PipelineFolder = kept }, flat);
            (UserInput.Backend, UserInput.Cursor, UserInput.Clipboard) = (window.Input, window.Input, window.Input);
        }
        Draw2D.Backend = flat;
        Draw3D.Backend = new VulkanDraw3D();
        RaylibTypes.Refuse();
    }

    /// <summary>(VK8) Alone for a run without a picture (<c>--voice-test</c>); no device is opened here.</summary>
    public static void ChooseSound(bool vulkan) => SoundOut.Backend = vulkan ? new SdlSoundOut() : new RaylibSoundOut();

    /// <summary>A message of the validation layer is a fault of ours: the program ends with exit code 1.</summary>
    private static void Say(GpuMessage message)
    {
        if (message.Severity == GpuSeverity.Info) return;
        Console.Error.WriteLine($"vulkan {(message.Validation ? "VALIDATION " : "")}{message.Severity}: {message.Text}");
        if (message.Validation) Environment.ExitCode = 1;
    }
}
