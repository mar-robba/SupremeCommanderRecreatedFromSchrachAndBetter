using System.Reflection;
using System.Runtime.InteropServices;
using Rts.GpuLab.Samples;

namespace Rts.Gpu.Tests;

/// <summary>
/// C# and shader agree on every structure they share (docs/architecture/gpu.md "Shaders"): the twin of a shader's structure
/// or parameter block is the C# struct of the same name, compared with what the compiler really wrote.
/// </summary>
public class SharedStructTests
{
    /// <summary>
    /// Every structure the shaders of the laboratory share. A shader that goes away takes the comparison of its structures with
    /// it, unnoticed: so the names are written here, and a new one is added.
    /// </summary>
    static readonly string[] Compared =
    [
        "BoardParameters", "CellsParameters", "CheckBehindParameters", "CheckLightParameters", "CheckRowsParameters", "CheckSkyParameters", "CubeRow", "CubesParameters", "Fog", "GlyphRow", "LightRow", "Lights",
        "LitPoint", "LitResult", "ProofMatrix", "ProofParameters", "ProofVertex", "Sky", "SkyPoint", "SkyResult", "Sun", "TextParameters", "ToneParameters", "UnitRow", "View",
    ];

    [Fact]
    public void EveryStructureOfAShaderIsItsTwinInCSharp()
    {
        Assembly lab = typeof(Sample).Assembly;
        ILookup<string, Type> twins = lab.GetTypes().Concat(typeof(SharedStructTests).Assembly.GetTypes()).Where(t => t.IsValueType).ToLookup(t => t.Name);
        var wrong = new List<string>();
        var seen = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (shader, structure) in SpirvStructs.Shared(lab))
        {
            seen.Add(structure.Name);
            if (twins[structure.Name].ToList() is not [var twin]) wrong.Add($"{shader}: '{structure.Name}' has {twins[structure.Name].Count()} C# structs of its name");
            else wrong.AddRange(SpirvStructs.Differences(structure, twin).Select(d => $"{shader}: {d}"));
        }
        string gone = string.Join(" ", Compared.Except(seen)), added = string.Join(" ", seen.Except(Compared));
        Assert.True(gone + added == "", $"in no shader any more, so not compared: '{gone}'; to add to the list: '{added}'");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [StructLayout(LayoutKind.Sequential)]
    record struct Shifted(System.Numerics.Vector3 PlaceAndSize, System.Numerics.Vector4 Color);

    [Fact]
    public void AWrongOffsetIsNamed()
    {
        SpirvStruct row = SpirvStructs.Shared(typeof(Sample).Assembly).First(s => s.Struct.Name == "CubeRow").Struct;
        Assert.Equal(32, row.Stride);
        Assert.Equal(["Shifted.placeAndSize: 12 bytes at 0, in the shader 16 at 0", "Shifted.color: 16 bytes at 12, in the shader 16 at 16",
            "Shifted takes 28 bytes, a row in the shader 32"], SpirvStructs.Differences(row, typeof(Shifted)));
    }
}
