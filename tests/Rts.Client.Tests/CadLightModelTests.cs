using System.Numerics;
using System.Text.Json.Nodes;
using Rts.Client.Rendering.Cad;
using Xunit;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>
/// (Track C, S1) What a light model of <c>tools/models/simplify_cad.py</c> asks of the reader: the marker form
/// <c>at:X Y Z:JOINT</c>, and the same motion as the model it came from. The light models are not in git:
/// <see cref="EveryLightModelMovesLikeItsOriginal"/> compares those it finds (RTS_CAD_LIGHT, default <c>cadlight/</c>)
/// with their originals in <c>data/models/cad</c> or <c>cadlab/</c> and says how many it saw. No Python here.
/// </summary>
public class CadLightModelTests(ITestOutputHelper output)
{
    private static CadPoint Marker(string s) => CadManifest.Point(s, "m.json", "p", allowLiteral: false);

    [Theory]
    [InlineData("at:8601.5 -600 3400.25:torretta/cannone_sx/rinculo", "torretta/cannone_sx/rinculo")]
    [InlineData("at:8601.5 -600 3400.25:-", "")]
    public void AMeasuredMarkerNamesItsJoint(string text, string joint)
    {
        var p = Marker(text);
        Assert.Equal((CadPointKind.At, new Vector3(8601.5f, -600, 3400.25f), joint), (p.Kind, p.LiteralMm, p.Piece));
        Assert.Equal(text, p.ToString());
        Assert.Equal(p, Marker(p.ToString()));
    }

    [Theory]
    [InlineData("at:1 2 3", "at:X Y Z:JOINT expected")]
    [InlineData("at:1 2 3:", "at:X Y Z:JOINT expected")]
    [InlineData("at:", "at:X Y Z:JOINT expected")]
    [InlineData("at:1 2:a", "point")]
    [InlineData("a", "or at:X Y Z:JOINT")]
    public void ABrokenMeasuredMarkerIsRefused(string text, string message) =>
        Assert.Contains(message, Assert.Throws<CadFormatException>(() => Marker(text)).Message);

    [Fact]
    public void AMeasuredMarkerIsNoPivot() =>
        Assert.Throws<CadFormatException>(() => CadManifest.Point("at:1 2 3:a", "m.json", "p", allowLiteral: true));

    /// <summary>The shipped tank with its markers measured beforehand: same points, same joints (virtual ones too), same places in every pose.</summary>
    [Fact]
    public void MeasuredMarkersMoveLikeThePiecesTheyWereMeasuredOn()
    {
        var a = CadAsset.Load("carro_hover");
        var b = Copy(a, m => m["markers"] = new JsonObject(a.Manifest.Markers.Select(w => KeyValuePair.Create($"w{w.Key}", (JsonNode?)new JsonArray(
            CadMarkers.OfWeapon(a, w.Key).SelectMany(k => k.PointsMm.Select(p => (JsonNode?)new CadPoint(CadPointKind.At, p, 0, 0, a.Nodes[k.Node].Name).ToString())).ToArray())))));
        Assert.Contains(b.Manifest.Markers.Values.SelectMany(p => p), p => b.Nodes[b.NodeIndex(p.Piece)].Virtual);
        SameMotion(a, b);

        var hull = Copy(a, m => m["markers"] = new JsonObject { ["w0"] = new JsonArray("at:1 2 3:-") });
        Assert.Equal(0, Assert.Single(CadMarkers.OfWeapon(hull, 0)).Node);
        var e = Assert.Throws<CadFormatException>(() => Copy(a, m => m["markers"] = new JsonObject { ["w0"] = new JsonArray("at:1 2 3:torretta/cofano") }));
        Assert.Contains("unknown joint 'torretta/cofano'", e.Message);
    }

    [Fact]
    public void EveryLightModelMovesLikeItsOriginal()
    {
        string root = Path.GetFullPath(Path.Combine(Rts.Sim.Data.DataPaths.FindDataRoot(), ".."));
        string light = Path.GetFullPath(Environment.GetEnvironmentVariable("RTS_CAD_LIGHT") ?? "cadlight", root);
        int seen = 0;
        foreach (var dir in Directory.Exists(light) ? Directory.GetDirectories(light).Order(StringComparer.Ordinal) : Enumerable.Empty<string>())
        {
            string name = Path.GetFileName(dir);
            string? source = new[] { CadAsset.Dir(name), Path.Combine(root, "cadlab", name) }.FirstOrDefault(d => File.Exists(Path.Combine(d, name + ".glb")));
            if (source == null || !File.Exists(Path.Combine(dir, name + ".glb"))) continue;
            var (a, b) = (CadAsset.Load(name, source), CadAsset.Load(name, dir));
            float far = SameMotion(a, b);
            output.WriteLine($"{name}: {a.Glb.Triangles:N0} -> {b.Glb.Triangles:N0} triangles, {a.Nodes.Length - 1} joints, {a.Sheet.Clips.Length} clips, {a.Sheet.Belts.Sum(t => t.Pads.Length)} pads, "
                + $"{a.Manifest.Markers.Sum(w => CadMarkers.OfWeapon(a, w.Key).Sum(k => k.PointsMm.Length))} muzzles at most {far:0.00000} mm apart; read in {a.LoadMs:0} -> {b.LoadMs:0} ms");
            seen++;
        }
        output.WriteLine($"{seen} light models in {light}");
    }

    /// <summary>Joints, clips and tracks are equal, every node stands where it did and every muzzle is within 0.01 mm at rest, at both limits
    /// and in a mixed pose. Returns the largest distance, mm.</summary>
    private static float SameMotion(CadAsset a, CadAsset b)
    {
        Assert.Equal(a.Sheet.Joints.Select(Text), b.Sheet.Joints.Select(Text));
        Assert.Equal(a.Sheet.Clips.Select(Text), b.Sheet.Clips.Select(Text));
        Assert.Equal(a.Sheet.Belts.Select(Text), b.Sheet.Belts.Select(Text));
        Assert.Equal(a.Nodes.Select(n => (n.Name, n.Parent, n.Kind, n.Axis, n.Rest, n.Min, n.Max)), b.Nodes.Select(n => (n.Name, n.Parent, n.Kind, n.Axis, n.Rest, n.Min, n.Max)));
        Assert.All(a.Nodes.Zip(b.Nodes), n => Assert.InRange(Vector3.Distance(n.First.PivotMm, n.Second.PivotMm), 0, 0.01f));
        Assert.Equal(a.Manifest.Markers.Keys, b.Manifest.Markers.Keys);

        float far = 0;
        var (p, q) = (new CadPose(a, 1f), new CadPose(b, 1f));
        for (int pose = 0; pose < 4; pose++)
        {
            var v = new float[a.Nodes.Length];
            for (int i = 1; i < v.Length; i++)
                v[i] = pose switch { 0 => a.Nodes[i].Rest, 1 => a.Nodes[i].Min, 2 => a.Nodes[i].Max, _ => float.Lerp(a.Nodes[i].Min, a.Nodes[i].Max, i * 0.37f % 1) };
            var (w, x) = (new Matrix4x4[v.Length], new Matrix4x4[v.Length]);
            p.Compute(v, w);
            q.Compute(v, x);
            foreach (int weapon in a.Manifest.Markers.Keys)
            {
                var m = CadMarkers.OfWeapon(a, weapon).SelectMany(k => k.PointsMm.Select(t => p.Point(t, k.Node, w))).ToArray();
                var n = CadMarkers.OfWeapon(b, weapon).SelectMany(k => k.PointsMm.Select(t => q.Point(t, k.Node, x))).ToArray();
                Assert.Equal(m.Length, n.Length);
                for (int i = 0; i < m.Length; i++) far = MathF.Max(far, Vector3.Distance(m[i], n[i]) * 1000);
            }
        }
        Assert.InRange(far, 0, 0.01f);
        return far;
    }

    private static string Text(CadJoint j) => $"{j.Name} {j.Parent} {j.Kind} {j.PivotMm} {j.Axis} {j.Rest} {j.Min} {j.Max}";
    private static string Text(CadClipDef c) => $"{c.Name} {c.Duration} {c.Cyclic} " + string.Join(" ", c.Tracks.Concat(c.BeltTracks).Select(t => t.Item1 + ":" + string.Join(",", t.Item2)));
    private static string Text(CadBelt b) => $"{b.Name} {b.Parent} {b.OriginMm} {b.Ahead} {b.Up} {string.Join(",", b.Path)} " + string.Join(" ", b.Pads.Select(p => $"{p.S},{p.X0},{p.Z0},{p.Angle}"));

    /// <summary>The asset again with its manifest changed, through a temporary folder.</summary>
    private static CadAsset Copy(CadAsset a, Action<JsonObject> change)
    {
        var dir = Directory.CreateTempSubdirectory("rts-cad-light-").FullName;
        try
        {
            foreach (var f in new[] { a.Name + ".glb", a.Name + ".cinematica.txt" }) File.CreateSymbolicLink(Path.Combine(dir, f), Path.Combine(a.Folder, f));
            var m = JsonNode.Parse(File.ReadAllText(Path.Combine(a.Folder, "model.json")))!.AsObject();
            change(m);
            File.WriteAllText(Path.Combine(dir, "model.json"), m.ToJsonString());
            return CadAsset.Load(a.Name, dir);
        }
        finally { Directory.Delete(dir, true); }
    }
}
