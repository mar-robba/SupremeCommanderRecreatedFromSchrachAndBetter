namespace Rts.Gpu.Tests;

/// <summary>The compiler the build calls: what it compiles again, and how it reports an error.</summary>
public class ShaderBuildTests
{
    /// <summary>Runs it on a folder with a shader and its include; returns the exit code and what it printed.</summary>
    static (int Code, string Text) Build(string folder)
    {
        TextWriter console = Console.Out;
        var text = new StringWriter();
        Console.SetOut(text);
        try { return (ShaderBuild.Program.Main(["--out", Path.Combine(folder, "made"), "--include", Path.Combine(folder, "common"), Path.Combine(folder, "a.frag"), Path.Combine(folder, "b.frag")]), text.ToString()); }
        finally { Console.SetOut(console); }
    }

    [Fact]
    public void OnlyWhatChangedIsCompiledAndAnErrorNamesFileAndLine()
    {
        string folder = Directory.CreateTempSubdirectory("rts-shaders").FullName;
        try
        {
            string common = Path.Combine(folder, "common", "color.glsl");
            Directory.CreateDirectory(Path.GetDirectoryName(common)!);
            File.WriteAllText(common, "vec4 Color() {\n  return vec4(1);\n}\n");
            File.WriteAllText(Path.Combine(folder, "a.frag"), "#version 460\n#include \"color.glsl\"\nlayout(location = 0) out vec4 result;\nvoid main() { result = Color(); }\n");
            File.WriteAllText(Path.Combine(folder, "b.frag"), "#version 460\nlayout(location = 0) out vec4 result;\nvoid main() { result = vec4(0); }\n");
            Assert.Contains("compiled 2, bad 0", Build(folder).Text);
            Assert.Contains("compiled 0, bad 0", Build(folder).Text);
            File.WriteAllText(common, "vec4 Color() {\n  return vec4(0.5);\n}\n");
            Assert.Contains("compiled 1, bad 0", Build(folder).Text);
            File.WriteAllText(common, "vec4 Color() {\n  return nothing;\n}\n");
            var (code, text) = Build(folder);
            Assert.Equal(1, code);
            Assert.Contains($"{common}(2): error SHADER: 'nothing' : undeclared identifier", text);
            Assert.False(File.Exists(Path.Combine(folder, "made", "a.frag.spv")));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
