using System.Buffers.Binary;
using System.Diagnostics;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Rts.Client.Rendering.Cad;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, C1) The owner's hover tank, read once for every CAD test class (28 MB, ~0.3 s).</summary>
internal static class CadTestAsset
{
    public const string Name = "carro_hover";
    private static readonly Lazy<CadAsset> _asset = new(() => CadAsset.Load(Name));
    public static CadAsset Asset => _asset.Value;
    public static string Dir => CadAsset.Dir(Name);
}

/// <summary>
/// (Track C, C1) <see cref="GlbReader"/> and <see cref="CadFrame"/> (rendering.md "CAD models"): the real asset reads
/// with the numbers of the owner's library (148 pieces, 694,156 vertices, 739,500 triangles), a synthetic one-triangle
/// glb round-trips, every refusal of the contract has a case, and the CAD → model frame puts the tank's parts where the
/// game expects them (left = +X, forward = +Z, up = +Y).
/// </summary>
public class CadReaderTests
{
    private readonly ITestOutputHelper _out;
    public CadReaderTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void TheHoverTankReadsWithTheLibraryNumbers()
    {
        var sw = Stopwatch.StartNew();
        var m = GlbReader.Read(Path.Combine(CadTestAsset.Dir, CadTestAsset.Name + ".glb"));
        _out.WriteLine($"read {m.Bytes / 1e6:0.0} MB in {m.ReadMs:0} ms ({sw.ElapsedMilliseconds} ms with the call), generator '{m.Generator}'");
        _out.WriteLine($"pieces {m.Pieces.Length}, vertices {m.Vertices:N0}, triangles {m.Triangles:N0}, primitives {m.Primitives:N0}");

        Assert.Equal(148, m.Pieces.Length);
        Assert.Equal(694_156, m.Vertices);
        Assert.Equal(739_500, m.Triangles);
        Assert.Equal(11_727, m.Primitives);
        Assert.True(CadFrame.IsExpectedRoot(m.Root));
        for (int i = 0; i < m.Pieces.Length; i++)
        {
            var p = m.Pieces[i];
            Assert.Equal(i, p.Index);
            Assert.False(string.IsNullOrEmpty(p.Material));
            Assert.False(string.IsNullOrEmpty(p.Path));
            Assert.Equal(p.Positions.Length, p.Normals.Length);
            Assert.Equal(p.Faces + 1, p.FaceIndexStart.Length);
            Assert.Equal(p.Indices.Length, p.FaceIndexStart[^1]);
            Assert.Equal(p.VertexCount, p.FaceVertexStart[^1]);
            Assert.All(p.Indices, k => Assert.InRange(k, 0, p.VertexCount - 1));
            // an index never leaves its own face (primitive)
            for (int f = 0; f < p.Faces; f++)
                for (int k = p.FaceIndexStart[f]; k < p.FaceIndexStart[f + 1]; k++)
                    Assert.InRange(p.Indices[k], p.FaceVertexStart[f], p.FaceVertexStart[f + 1] - 1);
        }
        Assert.Equal(("corazza", "scafo/nucleo"), (m.Pieces[0].Material, m.Pieces[0].Path));
        Assert.Equal(("canna", "torretta/cannone_sx/rotaie"), (m.Pieces[33].Material, m.Pieces[33].Path));
        Assert.Equal(("canna", "remota_sinistra/arma/rotaie"), (m.Pieces[113].Material, m.Pieces[113].Path));
        Assert.Equal(new[] { "canna", "corazza", "corazza_secondaria", "energia", "luce", "metallo_lucido", "metallo_scuro", "sensore" },
            m.Pieces.Select(p => p.Material).Distinct().Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(m.Pieces.Length, m.Pieces.Select(p => p.Path).Distinct().Count());
    }

    [Fact]
    public void TheFramePutsTheTanksPartsWhereTheGameExpectsThem()
    {
        var a = CadTestAsset.Asset;
        var hull = a.Glb.BoundsCad(p => !a.Sheet.PieceJoint.ContainsKey(p.Index));
        var all = a.Glb.BoundsCad();
        var barrels = a.Glb.BoundsCad(p => p.Path is "torretta/cannone_sx/rotaie" or "torretta/cannone_dx/rotaie");
        float s = CadFrame.FitScale(1.8f, 2.7f, hull.Max.Y - hull.Min.Y, hull.Max.X - hull.Min.X);
        _out.WriteLine($"static hull CAD m {hull.Min} .. {hull.Max}; all {all.Min} .. {all.Max}; scale {s:0.0000} u/m");
        _out.WriteLine($"main barrels CAD m x {barrels.Min.X:0.000} .. {barrels.Max.X:0.000}");

        // the footprint fit of decision D9 for Visual.Size [1.8, 1.0, 2.7]: ~0.22 game units per metre
        Assert.InRange(s, 0.215f, 0.225f);

        // the left remote turret's pivot (sheet, mm) is on the unit's left = model +X; the right one at −X
        var left = a.Sheet.Joints[a.Sheet.JointIndex("remota_sinistra/brandeggio")];
        var right = a.Sheet.Joints[a.Sheet.JointIndex("remota_destra/brandeggio")];
        Assert.True(CadFrame.PointMm(left.PivotMm, s).X > 0.5f);
        Assert.True(CadFrame.PointMm(right.PivotMm, s).X < -0.5f);
        var leftPieces = a.Glb.BoundsCad(p => p.Path.StartsWith("remota_sinistra/", StringComparison.Ordinal));
        Assert.True(CadFrame.PointM((leftPieces.Min + leftPieces.Max) / 2, s).X > 0.5f);

        // the main barrels point forward (+Z) past the static hull's nose
        Assert.True(CadFrame.PointM(barrels.Max, s).Z > CadFrame.PointM(hull.Max, s).Z);
        // up is +Y: the hull's bottom (0.525 m above the CAD ground) lands at 0.525 m × s
        Assert.Equal(0.525f * s, CadFrame.PointM(all.Min, s).Y, 3);
        // a joint axis about CAD +Z (turret yaw) is the model's up
        var yaw = a.Sheet.Joints[a.Sheet.JointIndex("torretta/brandeggio")];
        Assert.Equal(Vector3.UnitY, CadFrame.Axis(yaw.Axis));

        // PieceToModel = node transform, then the frame, then the scale (the matrix C2 draws with)
        var piece = a.Glb.Pieces[33];
        var mtx = CadFrame.PieceToModel(piece.Local, s);
        foreach (var v in piece.Positions.Take(50))
        {
            var want = CadFrame.PointM(Vector3.Transform(v, piece.Local), s);
            var got = Vector3.Transform(v, mtx);
            Assert.True(Vector3.Distance(want, got) < 1e-5f, $"{want} vs {got}");
        }
        Assert.Equal(new Vector3(1, 2, 3), CadFrame.ToCad(CadFrame.ToModel(new Vector3(1, 2, 3))));
    }

    [Fact]
    public void AOneTriangleGlbRoundTrips()
    {
        var m = GlbReader.Read(SyntheticGlb.Build(), "one.glb");
        var p = Assert.Single(m.Pieces);
        Assert.Equal(("corazza", "scafo/prova", 0), (p.Material, p.Path, p.Index));
        Assert.Equal(SyntheticGlb.Positions, p.Positions);
        Assert.Equal(SyntheticGlb.Normals, p.Normals);
        Assert.Equal(new[] { 0, 1, 2 }, p.Indices);
        Assert.Equal(1, p.Faces);
        Assert.Equal(Matrix4x4.CreateTranslation(1, 2, 3), p.Local);
        Assert.Equal((3, 1, 1), (m.Vertices, m.Triangles, m.Primitives));
        Assert.Equal("Open CASCADE (synthetic)", m.Generator);

        // the same piece as a node matrix (column-major numbers), no indices (sequential), UNSIGNED_INT indices
        var mx = SyntheticGlb.Build(j =>
        {
            var n = j["nodes"]![1]!.AsObject();
            n.Remove("translation");
            n["matrix"] = new JsonArray(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 1, 2, 3, 1);
        });
        Assert.Equal(Matrix4x4.CreateTranslation(1, 2, 3), GlbReader.Read(mx, "m.glb").Pieces[0].Local);
        var seq = SyntheticGlb.Build(j => j["meshes"]![0]!["primitives"]![0]!.AsObject().Remove("indices"));
        Assert.Equal(new[] { 0, 1, 2 }, GlbReader.Read(seq, "s.glb").Pieces[0].Indices);
        var u32 = SyntheticGlb.Build(uintIndices: true);
        Assert.Equal(new[] { 0, 1, 2 }, GlbReader.Read(u32, "u.glb").Pieces[0].Indices);
    }

    public static TheoryData<string, string> Refusals => new()
    {
        { "magic", "bad magic" },
        { "version", "version 1" },
        { "length", "the length field" },
        { "sparse", "sparse" },
        { "lines", "only triangles" },
        { "nonormal", "no NORMAL" },
        { "badname", "<material>__<NNNN>__<path>" },
        { "badnumber", "not a piece number" },
        { "duplicate", "also used by" },
        { "gap", "must be 0..N" },
        { "root", "−90° rotation about X" },
        { "tworoots", "2 root nodes" },
        { "rootmesh", "carries a mesh" },
        { "indexpast", "past the primitive's 3 vertices" },
        { "notwhole", "not whole triangles" },
        { "short", "runs past bufferView" },
        { "uri", "external buffer" },
        { "extension", "required extensions" },
        { "cycle", "cycle" },
        { "nan", "not a finite number" },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void EveryBrokenContractIsRefused(string kind, string message)
    {
        byte[] data = kind switch
        {
            "magic" => Patch(SyntheticGlb.Build(), 0, 0x41),
            "version" => Patch(SyntheticGlb.Build(), 4, 1),
            "length" => Patch(SyntheticGlb.Build(), 8, 7),
            "sparse" => SyntheticGlb.Build(j => j["accessors"]![0]!["sparse"] = new JsonObject { ["count"] = 1 }),
            "lines" => SyntheticGlb.Build(j => j["meshes"]![0]!["primitives"]![0]!["mode"] = 1),
            "nonormal" => SyntheticGlb.Build(j => j["meshes"]![0]!["primitives"]![0]!["attributes"]!.AsObject().Remove("NORMAL")),
            "badname" => SyntheticGlb.Build(j => j["nodes"]![1]!["name"] = "corazza_0000_scafo/prova"),
            "badnumber" => SyntheticGlb.Build(j => j["nodes"]![1]!["name"] = "corazza__00x0__scafo/prova"),
            "duplicate" => SyntheticGlb.Build(j => AddPiece(j, "corazza__0000__scafo/altro")),
            "gap" => SyntheticGlb.Build(j => AddPiece(j, "corazza__0005__scafo/altro")),
            "root" => SyntheticGlb.Build(j => j["nodes"]![0]!["rotation"] = new JsonArray(0, 0, 0, 1)),
            "tworoots" => SyntheticGlb.Build(j =>
            {
                j.Remove("scenes");
                j.Remove("scene");
                j["nodes"]!.AsArray().Add(new JsonObject { ["name"] = "stray" });
            }),
            "rootmesh" => SyntheticGlb.Build(j => j["nodes"]![0]!["mesh"] = 0),
            "indexpast" => SyntheticGlb.Build(badIndex: true),
            "notwhole" => SyntheticGlb.Build(j => j["accessors"]![2]!["count"] = 2),
            "short" => SyntheticGlb.Build(j => j["accessors"]![0]!["count"] = 4),
            "uri" => SyntheticGlb.Build(j => j["buffers"]![0]!["uri"] = "data.bin"),
            "extension" => SyntheticGlb.Build(j => j["extensionsRequired"] = new JsonArray("KHR_draco_mesh_compression")),
            "cycle" => SyntheticGlb.Build(j => j["nodes"]![1]!["children"] = new JsonArray(1)),
            "nan" => SyntheticGlb.Build(nan: true),
            _ => throw new ArgumentException(kind),
        };
        var e = Assert.Throws<CadFormatException>(() => GlbReader.Read(data, "bad.glb"));
        _out.WriteLine(e.Message);
        Assert.Contains(message, e.Message);
        Assert.StartsWith("bad.glb: ", e.Message);
        Assert.Equal("bad.glb", e.FileName);
    }

    private static void AddPiece(JsonObject j, string name)
    {
        var nodes = j["nodes"]!.AsArray();
        nodes.Add(new JsonObject { ["name"] = name, ["mesh"] = 0 });
        j["nodes"]![0]!["children"]!.AsArray().Add(nodes.Count - 1);
    }

    private static byte[] Patch(byte[] d, int at, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(at, 4), value);
        return d;
    }
}

/// <summary>A minimal glb the way the owner's exporter writes one: a root with the −90° X rotation and one piece
/// node <c>corazza__0000__scafo/prova</c> carrying one triangle.</summary>
internal static class SyntheticGlb
{
    public static readonly Vector3[] Positions = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)];
    public static readonly Vector3[] Normals = [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ];

    public static byte[] Build(Action<JsonObject>? edit = null, bool uintIndices = false, bool badIndex = false, bool nan = false)
    {
        var bin = new List<byte>();
        void F(float f) { var b = new byte[4]; BinaryPrimitives.WriteSingleLittleEndian(b, f); bin.AddRange(b); }
        foreach (var v in Positions) { F(nan && v == Positions[1] ? float.NaN : v.X); F(v.Y); F(v.Z); }
        foreach (var v in Normals) { F(v.X); F(v.Y); F(v.Z); }
        int idxStart = bin.Count;
        foreach (int i in new[] { 0, 1, badIndex ? 3 : 2 })
        {
            if (uintIndices) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)i); bin.AddRange(b); }
            else { var b = new byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)i); bin.AddRange(b); }
        }
        int idxLen = bin.Count - idxStart;
        while (bin.Count % 4 != 0) bin.Add(0);

        float h = MathF.Sqrt(0.5f);
        var j = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "Open CASCADE (synthetic)" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0) }),
            ["nodes"] = new JsonArray(
                new JsonObject { ["name"] = "prova", ["rotation"] = new JsonArray(-h, 0, 0, h), ["children"] = new JsonArray(1) },
                new JsonObject { ["name"] = "corazza__0000__scafo/prova", ["mesh"] = 0, ["translation"] = new JsonArray(1, 2, 3) }),
            ["meshes"] = new JsonArray(new JsonObject
            {
                ["primitives"] = new JsonArray(new JsonObject
                {
                    ["attributes"] = new JsonObject { ["POSITION"] = 0, ["NORMAL"] = 1 },
                    ["indices"] = 2,
                    ["mode"] = 4,
                }),
            }),
            ["accessors"] = new JsonArray(
                new JsonObject { ["bufferView"] = 0, ["componentType"] = 5126, ["count"] = 3, ["type"] = "VEC3" },
                new JsonObject { ["bufferView"] = 1, ["componentType"] = 5126, ["count"] = 3, ["type"] = "VEC3" },
                new JsonObject { ["bufferView"] = 2, ["componentType"] = uintIndices ? 5125 : 5123, ["count"] = 3, ["type"] = "SCALAR" }),
            ["bufferViews"] = new JsonArray(
                new JsonObject { ["buffer"] = 0, ["byteOffset"] = 0, ["byteLength"] = 36 },
                new JsonObject { ["buffer"] = 0, ["byteOffset"] = 36, ["byteLength"] = 36 },
                new JsonObject { ["buffer"] = 0, ["byteOffset"] = idxStart, ["byteLength"] = idxLen }),
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bin.Count }),
        };
        edit?.Invoke(j);

        var json = Encoding.UTF8.GetBytes(j.ToJsonString()).ToList();
        while (json.Count % 4 != 0) json.Add((byte)' ');
        var o = new List<byte>();
        void U(uint u) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, u); o.AddRange(b); }
        U(0x46546C67); U(2); U((uint)(12 + 8 + json.Count + 8 + bin.Count));
        U((uint)json.Count); U(0x4E4F534A); o.AddRange(json);
        U((uint)bin.Count); U(0x004E4942); o.AddRange(bin);
        return o.ToArray();
    }
}
