using System.Numerics;
using System.Reflection;
using Raylib_cs;
using Rts.Client.Rendering;

namespace Rts.Client.Tests;

/// <summary>(R1) A model's meshes are listed in one place (<see cref="UnitModel.MeshAt"/>). The fields are found by reflection, so a new
/// kind of mesh that is not in the list fails here: the near meshes of V5 were forgotten in two of the three places that cleared them,
/// and every model with moving parts vanished once a submerged or cloaked unit was on the screen.</summary>
public class UnitModelMeshTests
{
    private static InstancedMesh NewMesh()
    {
        var m = new InstancedMesh(new Mesh());
        m.Add(Matrix4x4.Identity, default);
        return m;
    }

    /// <summary>Puts a mesh with one instance in every field of type <see cref="InstancedMesh"/>.</summary>
    private static int Fill(object o, List<InstancedMesh> all)
    {
        int n = 0;
        foreach (var f in o.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (f.FieldType != typeof(InstancedMesh)) continue;
            var m = NewMesh();
            f.SetValue(o, m);
            all.Add(m);
            n++;
        }
        return n;
    }

    [Fact]
    public void EveryMeshOfAModelIsListedAndCleared()
    {
        var all = new List<InstancedMesh>();
        var model = new UnitModel { Body = NewMesh(), Parts = [new() { Name = "a", Mesh = NewMesh() }, new() { Name = "b", Mesh = NewMesh() }] };
        Assert.True(Fill(model, all) >= 6);
        foreach (var p in model.Parts) Assert.True(Fill(p, all) >= 2);

        var listed = new List<InstancedMesh>();
        for (int i = 0; i < model.MeshSlots; i++) listed.Add(model.MeshAt(i)!);
        Assert.Equal(all.ToHashSet(), listed.ToHashSet());
        Assert.Equal(all.Count, listed.Count); // a mesh listed twice would be freed twice

        model.ClearInstances();
        Assert.All(all, m => Assert.Equal(0, m.Count));
    }

    [Fact]
    public void AModelWithoutPartsHasEmptySlots()
    {
        var model = new UnitModel { Body = NewMesh() };
        Assert.Equal(6, model.MeshSlots);
        for (int i = 1; i < model.MeshSlots; i++) Assert.Null(model.MeshAt(i));
        model.ClearInstances();
        Assert.Equal(0, model.Body.Count);
    }

    /// <summary>The list above only helps when every pass goes through it: the active models are emptied in one place.</summary>
    [Fact]
    public void TheActiveModelsAreEmptiedInOnePlace()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Rts.slnx"))) root = Path.GetDirectoryName(root)!;
        var clears = new List<string>();
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src/Rts.Client/Rendering"), "UnitRenderer*.cs"))
        {
            string code = File.ReadAllText(file);
            for (int at = code.IndexOf("_active.Clear(", StringComparison.Ordinal); at >= 0; at = code.IndexOf("_active.Clear(", at + 1, StringComparison.Ordinal))
                clears.Add(Path.GetFileName(file) + ": " + (code.LastIndexOf("private void ClearActive()", at, StringComparison.Ordinal) is var m and >= 0 && at - m < 200 ? "ClearActive" : "by hand"));
        }
        Assert.Equal(["UnitRenderer.cs: ClearActive"], clears);
    }
}
