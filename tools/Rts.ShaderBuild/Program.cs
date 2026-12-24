using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Vortice.ShaderCompiler;

namespace Rts.ShaderBuild;

/// <summary>
/// GLSL to SPIR-V, for the build and for the laboratory's reload. Compiles only what changed: beside each FILE.spv stands
/// FILE.spv.key, a hash of the source, of every file it includes and of this tool's version. Errors are written as
/// MSBuild reads them: file(line): error.
/// </summary>
public static partial class Program
{
    /// <summary>Raise it when the options below change: everything is compiled again.</summary>
    const string Version = "1";

    const string Usage = "Rts.ShaderBuild --out DIR [--include DIR]... FILE.vert|.frag|.comp ...";

    public static int Main(string[] args)
    {
        string? output = null;
        var folders = new List<string>();
        var sources = new List<string>();
        for (int i = 0; i < args.Length; i++)
            if (args[i] is "--out" or "--include" && i + 1 < args.Length)
            {
                if (args[i] == "--out") output = args[++i];
                else folders.Add(Path.GetFullPath(args[++i]));
            }
            else sources.Add(Path.GetFullPath(args[i]));
        if (output == null || sources.Count == 0)
        {
            Console.WriteLine(Usage);
            return 2;
        }
        Directory.CreateDirectory(output);
        using var compiler = new Compiler();
        int compiled = 0, bad = 0;
        foreach (string source in sources)
        {
            string made = Path.Combine(output, Path.GetFileName(source) + ".spv"), keyFile = made + ".key";
            string key = Key(source, folders);
            if (File.Exists(made) && File.Exists(keyFile) && File.ReadAllText(keyFile) == key)
            {
                File.SetLastWriteTimeUtc(made, DateTime.UtcNow); // newer than its sources again: the build asks only for that
                continue;
            }
            compiled++;
            File.Delete(keyFile);
            if (Compile(compiler, source, folders, made)) File.WriteAllText(keyFile, key);
            else
            {
                File.Delete(made);
                bad++;
            }
        }
        Console.WriteLine($"shaders: {sources.Count}, compiled {compiled}, bad {bad}");
        return bad == 0 ? 0 : 1;
    }

    static bool Compile(Compiler compiler, string source, List<string> folders, string made)
    {
        var options = new CompilerOptions
        {
            ShaderStage = Path.GetExtension(source) switch
            {
                ".vert" => ShaderKind.VertexShader, ".frag" => ShaderKind.FragmentShader, ".comp" => ShaderKind.ComputeShader,
                var other => throw new ArgumentException($"{source}: no kind of shader ends in '{other}'"),
            },
            TargetEnv = TargetEnvironmentVersion.Vulkan_1_3,
            OptimizationLevel = OptimizationLevel.Performance,
            GeneratedDebug = true, // the names of structures and members: the test of offsets and RenderDoc read them
            WarningsAsErrors = true,
        };
        options.IncludeDirectories.Add(Path.GetDirectoryName(source)!);
        options.IncludeDirectories.AddRange(folders);
        CompileResult result = compiler.Compile(File.ReadAllText(source), source, options);
        if (result.Status != CompilationStatus.Success)
        {
            foreach (string line in (result.ErrorMessage ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)) Report(source, line);
            return false;
        }
        File.WriteAllBytes(made, result.Bytecode);
        return Validates(source, made);
    }

    /// <summary>"/a/b.frag(12): error: text" as "/a/b.frag(12): error SHADER: text"; what has no place gets the source's name.</summary>
    static void Report(string source, string line)
    {
        Match m = Place().Match(line);
        if (m.Success) Console.WriteLine($"{m.Groups[1].Value}({m.Groups[2].Value}): error SHADER: {m.Groups[3].Value}");
        else if (!line.EndsWith("generated.", StringComparison.Ordinal)) Console.WriteLine($"{source}(1): error SHADER: {line.Trim()}");
    }

    [GeneratedRegex(@"^(.+?)\((\d+)\): (?:error|warning): (.*)$")]
    private static partial Regex Place();

    /// <summary>spirv-val, where it is installed. Where it is not, the validation layer of every GPU test sees the same faults.</summary>
    static bool Validates(string source, string made)
    {
        Process? process;
        try
        {
            process = Process.Start(new ProcessStartInfo("spirv-val", ["--target-env", "vulkan1.3", made]) { RedirectStandardError = true, RedirectStandardOutput = true });
        }
        catch (System.ComponentModel.Win32Exception) { return true; }
        string text = process!.StandardError.ReadToEnd() + process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode == 0) return true;
        Console.WriteLine($"{source}(1): error SHADER: spirv-val: {text.Trim().ReplaceLineEndings(" ")}");
        return false;
    }

    static string Key(string source, List<string> folders)
    {
        var text = new StringBuilder(Version).Append(typeof(Compiler).Assembly.GetName().Version);
        var seen = new HashSet<string>();
        Add(source);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));

        void Add(string file)
        {
            if (!seen.Add(file)) return;
            string content = File.ReadAllText(file);
            text.Append('\n').Append(file).Append('\n').Append(content);
            foreach (Match include in Include().Matches(content))
                if (folders.Prepend(Path.GetDirectoryName(file)!).Select(f => Path.GetFullPath(Path.Combine(f, include.Groups[1].Value))).FirstOrDefault(File.Exists) is { } found)
                    Add(found);
        }
    }

    [GeneratedRegex(@"^\s*#\s*include\s*""([^""]+)""", RegexOptions.Multiline)]
    private static partial Regex Include();
}
