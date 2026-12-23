using Rts.Gpu;
using Rts.GpuLab.Samples;
using Rts.GpuLab.Window;
using Rts.Platform.Media;

namespace Rts.GpuLab;

/// <summary>The laboratory's command line (docs/COMMANDS.md "GPU laboratory").</summary>
public static class Program
{
    const string Usage = """
        Rts.GpuLab list                              the graphics cards, and what each lacks
        Rts.GpuLab triangle|instances|compute|textures        draw one picture without a window
            [--out FILE.png] [--size WxH] [--frame N] [--like FILE.png: compares, fails when it differs]
        Rts.GpuLab proof                             the proof scene without a window, with its times (docs/roadmap2, DV1)
            [--out FILE.png] [--size WxH] [--frames N] [--row table|matrix] [--tank 300|60] [--like FILE.png]
        Rts.GpuLab window [SAMPLE] [--seconds N]      the same in a small window
        Rts.GpuLab resize [--events N]               200 window events in a row; takes the whole screen for a moment
            both: [--system x11|wayland]
        Rts.GpuLab lost                              simulate a lost device and print its report
        every command: [--gpu N] [--no-validation]
        """;

    public static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception e) when (e is GpuException or Rts.Platform.WindowException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    static int Run(string[] args)
    {
        string command = args.FirstOrDefault() ?? "";
        string? Value(string flag) => Array.IndexOf(args, flag) is var i and > 0 && i + 1 < args.Length ? args[i + 1] : null;
        int faults = 0;
        bool validated = !args.Contains("--no-validation");
        var options = new GpuOptions
        {
            Adapter = Value("--gpu") is { } n ? int.Parse(n) : null,
            Validation = args.Contains("--no-validation") ? GpuValidation.Off : GpuValidation.IfPresent,
            PipelineFolder = Path.Combine(AppContext.BaseDirectory, "pipelines"),
            OnMessage = m =>
            {
                if (m.Text.StartsWith("validation is off")) validated = false;
                if (m.Validation || m.Severity == GpuSeverity.Error) Interlocked.Increment(ref faults);
                Console.WriteLine($"[{m.Severity}] {m.Text}");
            },
        };
        int[] size = (Value("--size") ?? (command == "proof" ? "1920x1080" : "640x360")).Split('x').Select(int.Parse).ToArray();
        switch (command)
        {
            case "list":
                foreach (GpuAdapterInfo card in GpuDevice.ListAdapters()) Console.WriteLine(card);
                return 0;
            case "proof":
                using (var device = new GpuDevice(options))
                {
                    var proof = new ProofSample { Matrices = Value("--row") == "matrix", Detailed = Value("--tank") != "60" };
                    byte[] pixels = ProofRun.Run(device, proof, size[0], size[1], int.Parse(Value("--frames") ?? "660"));
                    if (!Keep(pixels)) faults++;
                }
                break;
            case var name when Sample.Names.Contains(name):
                using (var device = new GpuDevice(options))
                {
                    byte[] pixels = Sample.Render(device, command, size[0], size[1], int.Parse(Value("--frame") ?? "0"));
                    if (!Keep(pixels)) faults++;
                    device.BeginFrame();
                    device.EndFrame();
                    device.BeginFrame(); // its slot is the one of the picture: its times are read here
                    foreach (GpuPassTime time in device.PassTimes) Console.WriteLine($"pass {time.Pass}: {time.Milliseconds:0.000} ms (not a measurement)");
                    device.EndFrame();
                }
                break;
            case "window" or "resize":
                string drawn = args.Length > 1 && Sample.Names.Contains(args[1]) ? args[1] : "instances";
                WindowLoop.Run(options, drawn, Value("--system"), command == "window" ? 0 : int.Parse(Value("--events") ?? "200"), double.Parse(Value("--seconds") ?? "3"));
                break;
            case "lost":
                LostDemo(options);
                break;
            default:
                Console.WriteLine(Usage);
                return command == "" ? 0 : 1;
        }
        Console.WriteLine((faults == 0 ? "no faults" : $"{faults} faults") + (validated ? "" : " seen WITHOUT the validation layer, which finds most of them"));
        return faults == 0 ? 0 : 1;

        bool Keep(byte[] pixels)
        {
            if (Value("--out") is { } file) Png.Save(new Picture(size[0], size[1], pixels), file);
            return Value("--like") is not { } other || Like(pixels, size[0], size[1], other);
        }
    }

    /// <summary>
    /// Two cards may round the edge of a triangle otherwise: at most one pixel in a hundred differs by more than 8 of 255.
    /// </summary>
    static bool Like(byte[] pixels, int width, int height, string file)
    {
        var picture = Png.Load(file);
        byte[] other = picture.Rgba;
        if ((width, height) != (picture.Width, picture.Height)) throw new GpuException($"{file} is {picture.Width}x{picture.Height}, this picture {width}x{height}");
        int far = 0, any = 0, most = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int off = 0;
            for (int c = i; c < i + 4; c++) off = Math.Max(off, Math.Abs(pixels[c] - other[c]));
            if (off > 0) any++;
            if (off > 8) far++;
            most = Math.Max(most, off);
        }
        bool like = far * 100L <= width * height;
        Console.WriteLine($"{(like ? "like" : "NOT like")} {file}: {any * 100.0 / (width * height):0.000} % of the pixels differ, {far * 100.0 / (width * height):0.000} % by more than 8, at most by {most}");
        return like;
    }

    /// <summary>Only simulated: a real hang would take the desktop with it.</summary>
    static void LostDemo(GpuOptions options)
    {
        using var device = new GpuDevice(options with { OnMessage = null });
        device.Lost += report => Console.WriteLine(report.ToText());
        TextureHandle target = device.CreateTexture("lab", "picture", 256, 256, GpuFormat.Rgba8Srgb, GpuTextureUse.ColorTarget);
        using Sample sample = Sample.Create("compute", device, GpuFormat.Rgba8Srgb);
        for (int frame = 0; frame < 3; frame++)
        {
            if (frame == 2) device.SimulateLoss();
            sample.Draw(device.BeginFrame(), target, frame);
            try { device.EndFrame(); }
            catch (GpuDeviceLostException e) { Console.WriteLine("the game would save and close here: " + e.Message); }
        }
    }
}
