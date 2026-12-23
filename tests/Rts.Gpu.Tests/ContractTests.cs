using System.Reflection;
using Rts.Gpu;

namespace Rts.Gpu.Tests;

/// <summary>Two contracts of docs/architecture/gpu.md: Vulkan's binding stays inside src/Rts.Gpu, and out of its public face.</summary>
public class ContractTests
{
    const string Binding = "Vortice";

    /// <summary>The compiler of the build: a sister package, about shaders and not about Vulkan. No program of ours refers to it.</summary>
    const string ShaderCompiler = "Vortice.ShaderCompiler";

    /// <summary>The tests that stand where a window system or a driver stands, and this file.</summary>
    static readonly string[] MayNameIt = ["SwapchainTests.cs", "NoWindow.cs", "StandIn.cs", "DriverFailureTests.cs", "BarrierTests.cs", "ContractTests.cs"];

    [Fact]
    public void NoPublicMemberShowsATypeOfTheBinding()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var shown = new List<string>();
        int members = 0;
        foreach (Type type in typeof(GpuDevice).Assembly.GetExportedTypes())
        {
            Look(type.FullName!, type.GetInterfaces().Append(type.BaseType));
            foreach (FieldInfo f in type.GetFields(all).Where(f => f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly)) Look($"{type.Name}.{f.Name}", [f.FieldType]);
            // Properties and events are seen through their accessors.
            foreach (MethodBase m in type.GetMethods(all).Concat<MethodBase>(type.GetConstructors(all)).Where(m => m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly))
                Look($"{type.Name}.{m.Name}", m.GetParameters().Select(p => p.ParameterType).Append((m as MethodInfo)?.ReturnType)
                    .Concat(m.IsGenericMethod ? m.GetGenericArguments().SelectMany(g => g.GetGenericParameterConstraints()) : []));
        }
        Assert.True(members > 50, $"only {members} public members seen");
        Assert.True(shown.Count == 0, "public, with a type of the binding: " + string.Join(", ", shown));

        void Look(string member, IEnumerable<Type?> types)
        {
            members++;
            if (types.Any(OfTheBinding)) shown.Add(member);
        }
    }

    static bool OfTheBinding(Type? type) => type != null && (type.Assembly.GetName().Name!.StartsWith(Binding, StringComparison.Ordinal)
        || OfTheBinding(type.GetElementType()) || type.GetGenericArguments().Where(a => !a.IsGenericParameter).Any(OfTheBinding));

    [Fact]
    public void OnlyTheLayerNamesTheBinding()
    {
        string root = CpuDevice.Root;
        string layer = Path.Combine(root, "src", "Rts.Gpu") + Path.DirectorySeparatorChar, own = Path.Combine(root, "tests", "Rts.Gpu.Tests") + Path.DirectorySeparatorChar;
        var naming = new List<string>();
        int inside = 0;
        foreach (string folder in (string[])["src", "tools", "tests"])
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs*", SearchOption.AllDirectories))
            {
                string path = Path.GetRelativePath(root, file);
                if (path.Split(Path.DirectorySeparatorChar) is var parts && (parts.Contains("obj") || parts.Contains("bin"))) continue;
                string text = File.ReadAllText(file);
                if (parts.Contains("Rts.ShaderBuild")) text = text.Replace(ShaderCompiler, "");
                if (!text.Contains(Binding, StringComparison.Ordinal)) continue;
                if (file.StartsWith(layer, StringComparison.Ordinal)) inside++;
                else if (!file.StartsWith(own, StringComparison.Ordinal) || !MayNameIt.Contains(parts[^1])) naming.Add(path);
            }
        Assert.True(inside > 5, "the layer itself was not found");
        Assert.True(naming.Count == 0, "outside src/Rts.Gpu, naming the binding: " + string.Join(", ", naming));
    }
}
