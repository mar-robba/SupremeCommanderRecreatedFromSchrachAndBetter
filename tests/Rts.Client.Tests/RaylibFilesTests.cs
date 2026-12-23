using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>
/// (VK1) raylib leaves the project: the files that may still name it are in <c>tools/client/raylib_files.txt</c>, each with the module of
/// track R that ends it, and the list only gets shorter. New code speaks to the doors (<c>src/Rts.Client/Backend/</c>, architecture/platform.md).
/// </summary>
public class RaylibFilesTests
{
    private const string Name = "Raylib" + "_cs"; // in two pieces: this file does not name it
    private static readonly string[] Modules = ["join", "VK4", "VK5", "VK6", "VK7", "VK8", "R4", "R5", "R6", "raylib itself"];
    private static readonly string Root = Path.GetFullPath(Path.Combine(DataPaths.FindDataRoot(), ".."));

    private static List<string[]> Rows() => File.ReadLines(Path.Combine(Root, "tools", "client", "raylib_files.txt"))
        .Where(l => l.Trim() != "" && !l.StartsWith('#')).Select(l => l.Split('|', StringSplitOptions.TrimEntries)).ToList();

    private static List<string> FilesThatNameIt()
    {
        var found = new List<string>();
        int read = 0;
        foreach (string top in new[] { "src", "tests", "tools" })
            foreach (string path in Directory.EnumerateFiles(Path.Combine(Root, top), "*.cs*", SearchOption.AllDirectories)) // .cs and .csproj
            {
                string rel = Path.GetRelativePath(Root, path).Replace('\\', '/');
                if (rel.Split('/').Any(d => d is "bin" or "obj" or ".claude")) continue;
                read++;
                if (File.ReadAllText(path).Contains(Name)) found.Add(rel);
            }
        Assert.True(read > 500, $"only {read} files read: the search looks in the wrong place");
        return found;
    }

    [Fact]
    public void OnlyTheFilesOfTheListNameRaylib()
    {
        var listed = Rows().Select(r => r[0]).ToHashSet();
        var named = FilesThatNameIt();
        var extra = named.Where(f => !listed.Contains(f)).ToList();
        Assert.True(extra.Count == 0, "these files name raylib and are not in tools/client/raylib_files.txt: use GameWindow, UserInput, Draw2D, Draw3D " +
            "and the types of Rts.Platform (python3 -I tools/client/doors.py does it):\n" + string.Join("\n", extra));
        var done = listed.Except(named).Order().ToList();
        Assert.True(done.Count == 0, "these files do not name raylib any more (or are gone): take them off tools/client/raylib_files.txt:\n" + string.Join("\n", done));
    }

    [Fact]
    public void EveryRowHasTheModuleThatEndsIt()
    {
        var rows = Rows();
        Assert.All(rows, r => Assert.True(r.Length == 2 && Modules.Contains(r[1]), "not 'path | module': " + string.Join(" | ", r)));
        Assert.Equal(rows.Count, rows.Select(r => r[0]).Distinct().Count());
    }
}
