using System.Numerics;
using System.Text.RegularExpressions;
using Rts.Sim.Core;

namespace Rts.Sim.Tests;

/// <summary>(E12) The written-out vector helpers (<c>DMath.Vector.cs</c>): bit-identical to System.Numerics on this
/// machine (so replacing them moved no hash), and the only form the sim uses.</summary>
public class VectorMathTests
{
    private static float F(Random r) => r.Next(4) switch
    {
        0 => (float)(r.NextDouble() * 2 - 1),
        1 => (float)((r.NextDouble() * 2 - 1) * 1024),
        2 => (float)((r.NextDouble() * 2 - 1) * 1e-3),
        _ => BitConverter.Int32BitsToSingle(r.Next()) * (r.Next(2) == 0 ? 1 : -1) is var x && float.IsFinite(x) ? x : 1f,
    };

    private static void Same(float a, float b, string what) =>
        Assert.True(BitConverter.SingleToUInt32Bits(a) == BitConverter.SingleToUInt32Bits(b) || float.IsNaN(a) && float.IsNaN(b), $"{what}: {a:R} vs {b:R}");

    [Fact]
    [Trait("Category", "slow")] // (A7) >= 1 s: not in check.py fast
    public void VectorHelpersMatchSystemNumericsBitForBit()
    {
        var r = new Random(1234);
        for (int i = 0; i < 200_000; i++)
        {
            var a = new Vector2(F(r), F(r));
            var b = new Vector2(F(r), F(r));
            Same(DMath.Dot(a, b), Vector2.Dot(a, b), $"Dot {a} {b}");
            Same(DMath.LengthSquared(a), a.LengthSquared(), $"LengthSquared {a}");
            Same(DMath.Length(a), a.Length(), $"Length {a}");
            Same(DMath.DistanceSquared(a, b), Vector2.DistanceSquared(a, b), $"DistanceSquared {a} {b}");
            Same(DMath.Distance(a, b), Vector2.Distance(a, b), $"Distance {a} {b}");
            var n = DMath.Normalize(a); var m = Vector2.Normalize(a);
            Same(n.X, m.X, $"Normalize.X {a}"); Same(n.Y, m.Y, $"Normalize.Y {a}");

            var c = new Vector3(F(r), F(r), F(r));
            var d = new Vector3(F(r), F(r), F(r));
            Same(DMath.Dot(c, d), Vector3.Dot(c, d), $"Dot3 {c} {d}");
            Same(DMath.LengthSquared(c), c.LengthSquared(), $"LengthSquared3 {c}");
            Same(DMath.Length(c), c.Length(), $"Length3 {c}");
            Same(DMath.DistanceSquared(c, d), Vector3.DistanceSquared(c, d), $"DistanceSquared3 {c} {d}");
            Same(DMath.Distance(c, d), Vector3.Distance(c, d), $"Distance3 {c} {d}");
            var n3 = DMath.Normalize(c); var m3 = Vector3.Normalize(c);
            Same(n3.X, m3.X, $"Normalize3.X {c}"); Same(n3.Y, m3.Y, $"Normalize3.Y {c}"); Same(n3.Z, m3.Z, $"Normalize3.Z {c}");
        }
        Assert.True(float.IsNaN(DMath.Normalize(Vector2.Zero).X)); // as System.Numerics: callers guard zero vectors
    }

    /// <summary>Golden bits of the helpers (the same on every machine: plain IEEE float maths).</summary>
    [Fact]
    public void VectorHelpersGoldenBits()
    {
        var a = new Vector2(1.1f, -2.7f); var b = new Vector2(-0.3f, 5.9f);
        Assert.Equal(0xC182147Bu, BitConverter.SingleToUInt32Bits(DMath.Dot(a, b)));
        Assert.Equal(0x410B694Eu, BitConverter.SingleToUInt32Bits(DMath.Length(b - a)));
        Assert.Equal(BitConverter.SingleToUInt32Bits(DMath.Distance(a, b)), BitConverter.SingleToUInt32Bits(DMath.Length(b - a)));
    }

    /// <summary>The sim uses the written-out forms only (System.Numerics may pick SIMD / FMA paths per CPU).</summary>
    [Fact]
    public void SimSourceUsesNoNumericsVectorMaths()
    {
        string dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "src", "Rts.Sim"))) dir = Path.GetDirectoryName(dir)!;
        Assert.NotNull(dir);
        var rx = new Regex(@"\bVector[234]\.(Dot|Distance|DistanceSquared|Normalize)\s*\(|\.Length(Squared)?\(\)");
        var hits = new List<string>();
        foreach (var f in Directory.EnumerateFiles(Path.Combine(dir!, "src", "Rts.Sim"), "*.cs", SearchOption.AllDirectories))
        {
            if (f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
            var lines = File.ReadAllLines(f);
            for (int i = 0; i < lines.Length; i++)
                if (rx.IsMatch(lines[i]) && !lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
                    hits.Add($"{Path.GetRelativePath(dir!, f)}:{i + 1}: {lines[i].Trim()}");
        }
        Assert.True(hits.Count == 0, "Use DMath.Dot/Length/LengthSquared/Distance/DistanceSquared/Normalize in Rts.Sim:\n" + string.Join("\n", hits));
    }
}
