using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Rts.Client.Rendering;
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

    private static TestGlb Painted(byte[] colour, bool uv = true, byte[]? finish = null, string mime = "image/png")
    {
        var g = new TestGlb();
        int m = g.Painted("Vernice", g.Image(colour, mime), finish == null ? null : g.Image(finish));
        g.Node("Scafo", mesh: g.Mesh(m, uv));
        return g;
    }

    [Fact]
    public void ImagesComeIntoTheModelWithTheirSmallerSizes()
    {
        var a = Load(Painted(TestImages.Png(4, 4), finish: TestImages.Png(4, 4, 100, 100)), sheet: null);
        var piece = a.Glb.Pieces[0];
        Assert.Equal(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1) }, piece.Uvs);
        Assert.Equal(0, piece.FaceMaterial[0]);
        var s = a.Glb.Surfaces[0];
        Assert.Equal((4, true, 3), (s.Base!.Size, s.Base.Srgb, s.Base.Mips.Length));
        Assert.Equal(new byte[] { 0, 0, 0, 255, 255, 255, 255, 255 }, s.Base.Mips[0].Take(8));
        // half black, half white in linear light = 188, not 128
        Assert.Equal(new byte[] { 188, 188, 188, 255 }, s.Base.Mips[2]);
        Assert.False(s.Orm!.Srgb);
        Assert.Equal(new byte[] { 255, 100, 100, 255 }, s.Orm.Mips[2]);
        Assert.Null(s.Normal);
        Assert.Null(s.Glow);
    }

    [Fact]
    public void JpegIsRefusedByName()
    {
        var jpeg = Convert.FromBase64String(TestImages.Jpeg8x8);
        var e = Assert.Throws<CadFormatException>(() => Load(Painted(jpeg, mime: "image/jpeg"), sheet: null));
        Assert.Contains("this build of the game reads PNG only", e.Message);
    }

    [Theory]
    [InlineData("pbr")]
    [InlineData("texture")]
    public void AValueOfTheWrongTypeIsRefusedNamingTheFile(string kind)
    {
        var g = Painted(TestImages.Png(4, 4));
        if (kind == "pbr") g.Json["materials"]![0]!["pbrMetallicRoughness"] = 3;
        else g.Json["textures"]![0] = "nothing";
        var e = Assert.Throws<CadFormatException>(() => Load(g, sheet: null));
        Assert.StartsWith("prova.glb: ", e.Message);
        Assert.Contains("wrong type", e.Message);
        Assert.False(CadAsset.TryGet("prova", out _, out _, Path.Combine(_dir, "prova")));
    }

    /// <summary>One material of one object with more vertices than a mesh's 16-bit indices reach: it is split, not refused.</summary>
    [Fact]
    public void AnObjectPast65535VerticesIsDrawnInSeveralChunks()
    {
        const int triangles = 30000;
        var g = new TestGlb();
        int m = g.Painted("Vernice", g.Image(TestImages.Png(4, 4)));
        g.Node("Scafo", mesh: g.Strip(m, triangles));
        var a = Load(g, sheet: null);
        Assert.True(a.Glb.Pieces[0].VertexCount > CadMesh.MaxChunkVertices);

        var chunks = CadMesh.BuildChunks(a, 1, UnitModels.CadColors(a));

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.InRange(c.Builder.VertexCount, 3, CadMesh.MaxChunkVertices));
        Assert.All(chunks, c => Assert.Equal((c.Builder.VertexCount, c.Builder.VertexCount), (c.Surfaces!.Length, c.Uvs!.Length)));
        Assert.Equal(triangles, chunks.Sum(c => c.Builder.TriangleCount));
        // every corner of every triangle is the one it was, with its place on the image
        var piece = a.Glb.Pieces[0];
        var xf = CadFrame.PieceToModel(piece.Local, 1);
        var expected = piece.Indices.Select(i => (Vector3.Transform(piece.Positions[i], xf), piece.Uvs[i]));
        var got = chunks.SelectMany(c => c.Builder.Indices.Select(i => (c.Builder.Positions[i], c.Uvs![i])));
        Assert.Equal(expected, got);
        CadMesh.Build(a, 1, UnitModels.CadColors(a), keep: true);
    }

    [Fact]
    public void ATexturedMaterialsStandInColourIsTheMeanOfItsImage()
    {
        var a = Load(Painted(TestImages.Png(4, 4)), sheet: null);
        var c = UnitModels.CadColors(a)[0];
        Assert.Equal((188, 188, 188), (c.R, c.G, c.B)); // half black, half white in linear light
    }

    [Fact]
    public void AHandMadeLevelIsBoundLikeTheModel()
    {
        var a = Load(Turret());
        var coarse = new TestGlb();
        int iron = coarse.Material("Ferro vecchio");
        coarse.Node("Base piatta", mesh: coarse.Mesh(iron));
        int top = coarse.Node("Torretta grande", t: new Vector3(0, 2, 0));
        coarse.Node("Canna", parent: top, t: new Vector3(1, 0, 0), mesh: coarse.Mesh(iron));
        coarse.Node("Sportello", parent: top, mesh: coarse.Mesh(iron)); // an object only the level has: it follows its parent

        var level = a.WithPieces(GlbReader.Read(coarse.Build(), "lod2.glb"));

        int turn = a.NodeIndex("giro");
        Assert.Equal(new[] { 0, turn, turn }, level.NodeOfPiece);
    }

    public static TheoryData<string, string> ImageRefusals => new()
    {
        { "large", "larger than 2048" },
        { "notsquare", "4×2 is not square" },
        { "nouv", "no TEXCOORD_0" },
        { "broken", "is broken" },
        { "deep", "16 bits" },
        { "other", "not a PNG" },
    };

    [Theory]
    [MemberData(nameof(ImageRefusals))]
    public void ImageRefused(string kind, string message)
    {
        var png = TestImages.Png(4, 4);
        var g = kind switch
        {
            "large" => Painted(TestImages.Png(2049, 2049)),
            "notsquare" => Painted(TestImages.Png(4, 2)),
            "nouv" => Painted(png, uv: false),
            "broken" => Painted(png.Take(40).ToArray()),
            "deep" => Painted(TestImages.Png(4, 4, depth: 16)),
            _ => Painted(new byte[64]),
        };
        var e = Assert.Throws<CadFormatException>(() => Load(g, sheet: null));
        Assert.StartsWith("prova.glb: ", e.Message);
        Assert.Contains(kind == "nouv" ? "Vernice" : "image_0", e.Message);
        Assert.Contains(message, e.Message);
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

/// <summary>A PNG made for the tests, and a JPEG.</summary>
internal static class TestImages
{
    /// <summary>An RGBA PNG of <paramref name="w"/>×<paramref name="h"/> whose columns alternate between the two colours.</summary>
    public static byte[] Png(int w, int h, byte a = 0, byte b = 255, byte depth = 8)
    {
        var raw = new MemoryStream();
        for (int y = 0; y < h; y++)
        {
            raw.WriteByte(0);
            for (int x = 0; x < w; x++) { byte c = x % 2 == 0 ? a : b; raw.Write([c, c, c, 255]); }
        }
        var z = new MemoryStream();
        using (var deflate = new ZLibStream(z, CompressionLevel.Fastest, leaveOpen: true)) deflate.Write(raw.ToArray());
        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, w);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), h);
        (head[8], head[9]) = (depth, 6);
        Chunk(png, "IHDR", head);
        Chunk(png, "IDAT", z.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream to, string type, byte[] data)
    {
        var named = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        uint crc = 0xFFFFFFFF;
        foreach (byte x in named)
        {
            crc ^= x;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        var four = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(four, data.Length);
        to.Write(four);
        to.Write(named);
        BinaryPrimitives.WriteUInt32BigEndian(four, ~crc);
        to.Write(four);
    }

    public const string Jpeg8x8 = "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAIAAgDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD7AooooA//2Q==";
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

    /// <summary>A material with its colour image (and, when given, a finish image).</summary>
    public int Painted(string name, int colour, int? finish = null)
    {
        var pbr = new JsonObject { ["baseColorTexture"] = new JsonObject { ["index"] = colour } };
        if (finish is { } f) pbr["metallicRoughnessTexture"] = new JsonObject { ["index"] = f };
        return Add("materials", new JsonObject { ["name"] = name, ["pbrMetallicRoughness"] = pbr });
    }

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

    /// <summary>A mesh of one primitive without indices: <paramref name="triangles"/> triangles of their own vertices in a row.</summary>
    public int Strip(int material, int triangles)
    {
        var pos = new float[triangles * 9];
        var nrm = new float[triangles * 9];
        var uv = new float[triangles * 6];
        for (int t = 0; t < triangles; t++)
            for (int k = 0; k < 3; k++)
            {
                int v = t * 3 + k;
                (pos[v * 3], pos[v * 3 + 1], nrm[v * 3 + 2]) = (t * 0.001f + (k == 1 ? 0.001f : 0), k == 2 ? 1 : 0, 1);
                (uv[v * 2], uv[v * 2 + 1]) = (t * 0.01f, k);
            }
        var at = new JsonObject
        {
            ["POSITION"] = Floats("VEC3", triangles * 3, pos), ["NORMAL"] = Floats("VEC3", triangles * 3, nrm),
            ["TEXCOORD_0"] = Floats("VEC2", triangles * 3, uv),
        };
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
