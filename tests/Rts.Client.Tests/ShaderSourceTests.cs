using System.Reflection;
using Rts.Client.Rendering;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(V1) The shader file assembly (<see cref="ShaderSource"/>): compiling needs GL, assembling does not.</summary>
public class ShaderSourceTests
{
    [Fact]
    public void VersionComesFirstAndIncludesAreResolvedOnce()
    {
        string s = ShaderSource.Assemble("#version 330\n#include common\n#include fogofwar\n#include common\nvoid main() {}\n");
        Assert.StartsWith(ShaderSource.Version + "\n", s);
        Assert.Equal(1, Count(s, "#version"));
        Assert.DoesNotContain("#include", s);
        Assert.Equal(1, Count(s, "vec3 applyFog(vec3 c, vec3 wpos)"));
        Assert.Equal(1, Count(s, "float fogVisibility(vec2 xz)"));
        Assert.True(s.IndexOf("applyFog(", StringComparison.Ordinal) < s.IndexOf("void main()", StringComparison.Ordinal));
    }

    [Fact]
    public void UnknownIncludeThrows() => Assert.Throws<ArgumentException>(() => ShaderSource.Assemble("#include nope\n"));

    [Fact]
    public void ChunksHaveNoVersionOrMainAndEveryShaderIsAssembled()
    {
        foreach (var name in ShaderSource.ChunkNames)
        {
            Assert.DoesNotContain("#version", ShaderSource.Chunk(name));
            Assert.DoesNotContain("void main()", ShaderSource.Chunk(name));
        }
        // Every GLSL source of the Shaders partials: #version first, exactly once, no include left, one main.
        int n = 0;
        foreach (var f in typeof(Shaders).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (f.FieldType != typeof(string) || f.GetValue(null) is not string src || !src.Contains("void main()")) continue;
            n++;
            Assert.True(src.StartsWith(ShaderSource.Version + "\n"), f.Name + " must start with #version");
            Assert.Equal(1, Count(src, "#version"));
            Assert.DoesNotContain("#include", src);
            Assert.Equal(1, Count(src, "void main()"));
        }
        Assert.True(n >= 14, "found " + n + " shader sources");
    }

    private static int Count(string s, string what)
    {
        int c = 0;
        for (int i = s.IndexOf(what, StringComparison.Ordinal); i >= 0; i = s.IndexOf(what, i + what.Length, StringComparison.Ordinal)) c++;
        return c;
    }
}
