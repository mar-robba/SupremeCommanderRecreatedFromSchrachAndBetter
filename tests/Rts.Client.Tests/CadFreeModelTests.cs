using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Rts.Client.Rendering.Cad;

namespace Rts.Client.Tests;

/// <summary>(TX1) A hand-made glb in the general form (free names, a hierarchy, glTF Y-up), bound by <c>oggetto</c>, with and
/// without its sheet and manifest. The files are written by the test.</summary>
public sealed class CadFreeModelTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cadfree").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private const string Sheet = "# test\ngiunto\tgiro\t-\trotazione\t0 0 2000\t0 0 1\t0\t-180\t180\noggetto\tTorretta grande\tgiro\n";

    private CadAsset Load(TestGlb glb, string? sheet = Sheet)
    {
        string dir = Directory.CreateDirectory(Path.Combine(_dir, "prova")).FullName;
        File.WriteAllBytes(Path.Combine(dir, "prova.glb"), glb.Build());
        if (sheet != null) File.WriteAllText(Path.Combine(dir, "prova.cinematica.txt"), sheet);
        return CadAsset.Load("prova", dir);
    }

    /// <summary>A base, above it an empty 2 m up with a gun below it that is mirrored or not. Corners of every mesh: 0, +X, +Y (glTF).</summary>
    internal static TestGlb Turret(Vector3? gunScale = null)
    {
        var g = new TestGlb();
        int iron = g.Material("Ferro vecchio");
        g.Node("Base piatta", mesh: g.Mesh(iron));
        int top = g.Node("Torretta grande", t: new Vector3(0, 2, 0));
        g.Node("Canna", parent: top, t: new Vector3(1, 0, 0), s: gunScale, mesh: g.Mesh(iron));
        return g;
    }

    private static void Near(Vector3 expected, Vector3 got) => Assert.True(Vector3.Distance(expected, got) < 1e-4f, $"{expected} expected, {got}");

    [Fact]
    public void FreeObjectsAreBoundByNameAndTurnOnTheJoint()
    {
        var a = Load(Turret());
        Assert.True(a.Glb.General);
        Assert.Equal(new[] { "Base piatta", "Canna" }, a.Glb.Pieces.Select(p => p.Path));
        Assert.Equal("Ferro vecchio", a.Glb.Pieces[0].Material);
        var gun = a.Glb.Pieces[1];
        // glTF (2, 2, 0) is CAD (2, 0, 2): Y up became Z up, +X stays the front
        Near(new Vector3(2, 0, 2), Vector3.Transform(gun.Positions[1], gun.Local));
        Near(new Vector3(1, 0, 3), Vector3.Transform(gun.Positions[2], gun.Local));
        Near(new Vector3(0, -1, 0), gun.Normals[0]); // glTF +Z (towards Blender −Y)
        Assert.Equal(a.NodeIndex("giro"), a.NodeOfPiece[1]); // the child follows the bound empty
        Assert.Equal(0, a.NodeOfPiece[0]);

        var pose = new CadPose(a, 1f);
        var values = new float[a.Nodes.Length];
        var world = new Matrix4x4[a.Nodes.Length];
        values[a.NodeIndex("giro")] = 90;
        pose.Compute(values, world);
        var tip = Vector3.Transform(gun.Positions[1], gun.Local) * 1000;
        Near(CadFrame.PointMm(new Vector3(0, 2000, 2000), 1f), pose.Point(tip, a.NodeOfPiece[1], world));
    }

    [Fact]
    public void AnObjectBoundItselfDoesNotFollowItsParent()
    {
        var a = Load(Turret(), Sheet + "giunto\tculatta\tgiro\ttraslazione\t0 0 0\t1 0 0\t0\t0\t100\noggetto\tCanna\tculatta\n");
        Assert.Equal(a.NodeIndex("culatta"), a.NodeOfPiece[1]);
    }

    [Fact]
    public void AMirroredObjectKeepsItsWindingOutwards()
    {
        var a = Load(Turret(new Vector3(-1, 1, 1)));
        foreach (var p in a.Glb.Pieces)
        {
            var (i, j, k) = (p.Positions[p.Indices[0]], p.Positions[p.Indices[1]], p.Positions[p.Indices[2]]);
            Assert.True(Vector3.Dot(Vector3.Cross(j - i, k - i), p.Normals[0]) > 0, p.Path);
        }
    }

    [Fact]
    public void WithoutSheetAndManifestItIsAStillModel()
    {
        var a = Load(Turret(), sheet: null);
        Assert.Single(a.Nodes);
        Assert.All(a.NodeOfPiece, n => Assert.Equal(0, n));
        Assert.True(CadAsset.IsModelFolder(a.Folder));
    }

    [Fact]
    public void TheBoxReadingGivesTheSameBoxes()
    {
        Load(Turret(new Vector3(-1, 2, 1)));
        string path = Path.Combine(_dir, "prova", "prova.glb");
        var full = GlbReader.Read(path);
        var boxes = GlbReader.ReadBoxes(path);
        Assert.Equal(full.BoundsCad(), boxes.BoundsCad());
        Assert.Equal(full.ObjectNames.Order(), boxes.ObjectNames.Order());
    }

    public static TheoryData<string, string, string> Refusals => new()
    {
        { "duplicate", "Canna", "names must be unique" },
        { "noname", "node 0", "has no name" },
        { "flat", "Base piatta", "scale is zero" },
        { "unknownobject", "line 3", "'Torretta' is not in prova.glb" },
        { "unknownjoint", "line 3", "unknown joint" },
        { "twice", "line 4", "listed twice" },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Refused(string kind, string where, string message)
    {
        var g = Turret();
        string sheet = Sheet;
        switch (kind)
        {
            case "duplicate": g.Node("Canna"); break;
            case "noname": g.Json["nodes"]![0]!.AsObject().Remove("name"); break;
            case "flat": g.Json["nodes"]![0]!["scale"] = new JsonArray(1, 0, 1); break;
            case "unknownobject": sheet = sheet.Replace("Torretta grande", "Torretta"); break;
            case "unknownjoint": sheet = sheet.Replace("grande\tgiro", "grande\tnulla"); break;
            case "twice": sheet += "oggetto\tTorretta grande\tgiro\n"; break;
        }
        var e = Assert.Throws<CadFormatException>(() => Load(g, sheet));
        Assert.StartsWith("prova.", e.Message);
        Assert.Contains(where, e.Message);
        Assert.Contains(message, e.Message);
    }
}

/// <summary>A small glb writer for hand-made models: nodes with TRS, one triangle (0, +X, +Y) per primitive.</summary>
internal sealed class TestGlb
{
    public readonly JsonObject Json = new()
    {
        ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "hand" },
        ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray() }),
        ["nodes"] = new JsonArray(), ["meshes"] = new JsonArray(), ["accessors"] = new JsonArray(), ["bufferViews"] = new JsonArray(),
        ["materials"] = new JsonArray(), ["textures"] = new JsonArray(), ["images"] = new JsonArray(),
    };
    private readonly MemoryStream _bin = new();

    private JsonArray A(string key) => Json[key]!.AsArray();

    private int Add(string key, JsonNode item)
    {
        A(key).Add(item);
        return A(key).Count - 1;
    }

    private int View(byte[] data)
    {
        while (_bin.Length % 4 != 0) _bin.WriteByte(0);
        long at = _bin.Length;
        _bin.Write(data);
        return Add("bufferViews", new JsonObject { ["buffer"] = 0, ["byteOffset"] = at, ["byteLength"] = data.Length });
    }

    private int Floats(string type, int count, params float[] f)
    {
        var b = new byte[f.Length * 4];
        for (int i = 0; i < f.Length; i++) BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(i * 4), f[i]);
        return Add("accessors", new JsonObject { ["bufferView"] = View(b), ["componentType"] = 5126, ["count"] = count, ["type"] = type });
    }

    public int Material(string name) => Add("materials", new JsonObject { ["name"] = name });

    /// <summary>A PNG or JPEG inside the BIN chunk, with the texture that names it: the texture's index.</summary>
    public int Image(byte[] bytes, string mime = "image/png")
    {
        int image = Add("images", new JsonObject { ["bufferView"] = View(bytes), ["mimeType"] = mime });
        return Add("textures", new JsonObject { ["source"] = image });
    }

    public int Mesh(int material, bool uv = false)
    {
        var at = new JsonObject
        {
            ["POSITION"] = Floats("VEC3", 3, 0, 0, 0, 1, 0, 0, 0, 1, 0),
            ["NORMAL"] = Floats("VEC3", 3, 0, 0, 1, 0, 0, 1, 0, 0, 1),
        };
        if (uv) at["TEXCOORD_0"] = Floats("VEC2", 3, 0, 0, 1, 0, 0, 1);
        return Add("meshes", new JsonObject { ["primitives"] = new JsonArray(new JsonObject { ["attributes"] = at, ["material"] = material }) });
    }

    public int Node(string name, int parent = -1, Vector3 t = default, Vector3? s = null, int mesh = -1)
    {
        var n = new JsonObject { ["name"] = name, ["translation"] = new JsonArray(t.X, t.Y, t.Z) };
        if (s is { } k) n["scale"] = new JsonArray(k.X, k.Y, k.Z);
        if (mesh >= 0) n["mesh"] = mesh;
        int i = Add("nodes", n);
        if (parent < 0) A("scenes")[0]!["nodes"]!.AsArray().Add(i);
        else
        {
            var p = A("nodes")[parent]!;
            if (p["children"] == null) p["children"] = new JsonArray();
            p["children"]!.AsArray().Add(i);
        }
        return i;
    }

    public byte[] Build()
    {
        while (_bin.Length % 4 != 0) _bin.WriteByte(0);
        Json["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _bin.Length });
        var json = Encoding.UTF8.GetBytes(Json.ToJsonString()).ToList();
        while (json.Count % 4 != 0) json.Add((byte)' ');
        var o = new MemoryStream();
        var w = new BinaryWriter(o);
        w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(28 + json.Count + _bin.Length));
        w.Write((uint)json.Count); w.Write(0x4E4F534Au); w.Write(json.ToArray());
        w.Write((uint)_bin.Length); w.Write(0x004E4942u); w.Write(_bin.ToArray());
        return o.ToArray();
    }
}
