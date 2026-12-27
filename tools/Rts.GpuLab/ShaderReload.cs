#if DEBUG
using System.Diagnostics;
using System.Reflection;
using Rts.Gpu;

namespace Rts.GpuLab;

/// <summary>
/// Shaders changed while the program runs. Looks at the files' times, runs the build's own compiler as a process, and gives
/// the device what came out; a broken shader keeps the old ones and says why. Only in Debug: the paths it needs are written
/// into the program by tools/gpu/Shaders.targets, and a Release build has none.
/// </summary>
public sealed class ShaderReload(GpuDevice device, IReadOnlyList<string> shaders, IReadOnlyList<string> folders, Action<string> say) : IDisposable
{
    readonly string _made = Directory.CreateTempSubdirectory("rts-reload-").FullName;
    string _seen = State(shaders, folders);
    Task<(int Code, string Text)>? _compiling;

    /// <summary>The shaders of this program, where its build found them.</summary>
    public ShaderReload(GpuDevice device, Action<string> say) : this(device, Built("Shaders"), Built("ShaderFolders"), say) { }

    static string[] Built(string key) =>
        typeof(ShaderReload).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == key).Value!.Split(';', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Every file with its time: also a file that comes back with an older one (git, a copy) is a change.</summary>
    internal static string State(IEnumerable<string> shaders, IEnumerable<string> folders)
    {
        IEnumerable<string> includes = folders.Concat(shaders.Select(s => Path.GetDirectoryName(s)!)).Distinct().Where(Directory.Exists).SelectMany(f => Directory.EnumerateFiles(f, "*.glsl"));
        return string.Join('\n', shaders.Concat(includes).Order(StringComparer.Ordinal).Select(f => $"{f} {File.GetLastWriteTimeUtc(f).Ticks}"));
    }

    /// <summary>Between two frames, as often as wanted: never waits. True when pipelines were made again.</summary>
    public bool Check()
    {
        if (_compiling == null)
        {
            string now = State(shaders, folders);
            if (now == _seen) return false;
            _seen = now;
            _compiling = Task.Run(Compile);
        }
        if (!_compiling.IsCompleted) return false;
        (int code, string text) = _compiling.Result;
        _compiling = null;
        if (code != 0)
        {
            say("the old shaders stay:\n" + text);
            return false;
        }
        try
        {
            int made = device.ReplaceShaders(shaders.Select(s => Path.GetFileName(s)).Select(n => new GpuShader(n, File.ReadAllBytes(Path.Combine(_made, n + ".spv")))).ToList());
            say($"shaders reloaded, pipelines made again: {made}");
            return made > 0;
        }
        catch (GpuException e) when (e is not GpuDeviceLostException)
        {
            say("the old shaders stay: " + e.Message);
            return false;
        }
    }

    (int, string) Compile()
    {
        string[] tool = Built("ShaderTool");
        string[] arguments = [tool[1], "--out", _made, .. folders.SelectMany(f => (string[])["--include", f]), .. shaders];
        try
        {
            using Process process = Process.Start(new ProcessStartInfo(tool[0], arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            Task<string> errors = process.StandardError.ReadToEndAsync();
            string text = process.StandardOutput.ReadToEnd() + errors.Result;
            process.WaitForExit();
            return (process.ExitCode, text);
        }
        catch (System.ComponentModel.Win32Exception e) { return (-1, e.Message); }
    }

    public void Dispose()
    {
        _compiling?.Wait();
        Directory.Delete(_made, recursive: true);
    }
}
#endif
