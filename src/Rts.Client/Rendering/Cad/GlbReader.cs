using System.Buffers.Binary;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C) A CAD asset file that breaks its contract (rendering.md "CAD models"): the message names the
/// file and the place (a node, a line of the sheet, a key of the manifest).</summary>
public sealed class CadFormatException : IOException
{
    public string FileName { get; }
    public string Where { get; }

    public CadFormatException(string file, string where, string message)
        : base($"{file}: {where}: {message}")
    {
        FileName = file;
        Where = where;
    }
}

/// <summary>(Track C, C1) One rigid piece of a CAD glb: a node named <c>&lt;material&gt;__&lt;NNNN&gt;__&lt;path&gt;</c>
/// with one mesh. Vertices are in the piece's own frame (CAD axes, metres); <see cref="Local"/> takes them to the
/// model's CAD frame (the root's own rotation excluded). Faces = the glTF primitives (one per B-rep face).</summary>
public sealed class GlbPiece
{
    public int Index;
    public string Material = "";
    public string Path = "";
    public string NodeName = "";
    public int Node;
    /// <summary>The names of the piece's node and of the nodes above it, the piece's own first (unnamed nodes left out):
    /// what an <c>oggetto</c> line of the sheet binds.</summary>
    public string[] Chain = [];
    /// <summary>The glTF material of each face, into <see cref="GlbModel.Materials"/>; −1 = none.</summary>
    public int[] FaceMaterial = [];
    /// <summary>Piece frame → CAD frame of the model (metres, row vectors: <c>v' = v · Local</c>).</summary>
    public Matrix4x4 Local = Matrix4x4.Identity;
    public Vector3[] Positions = [];
    public Vector3[] Normals = [];
    /// <summary>TEXCOORD_0 by vertex (glTF's: origin top left, any tiling); empty when no material of the piece has images.</summary>
    public Vector2[] Uvs = [];
    /// <summary>Triangles (3 per triangle), into <see cref="Positions"/>, in the file's winding.</summary>
    public int[] Indices = [];
    /// <summary>First vertex of each face, plus the vertex count at the end (length = faces + 1).</summary>
    public int[] FaceVertexStart = [0];
    /// <summary>First index of each face, plus the index count at the end (length = faces + 1).</summary>
    public int[] FaceIndexStart = [0];

    public int Faces => FaceVertexStart.Length - 1;
    public int VertexCount => Positions.Length;
    public int TriangleCount => Indices.Length / 3;

    /// <summary>Bounds of the piece in the model's CAD frame (metres).</summary>
    public (Vector3 Min, Vector3 Max) BoundsCad()
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var p in Positions)
        {
            var w = Vector3.Transform(p, Local);
            min = Vector3.Min(min, w);
            max = Vector3.Max(max, w);
        }
        return (min, max);
    }
}

/// <summary>(Track C, C1) The pieces of a CAD glb, by piece index (0..N−1).</summary>
public sealed class GlbModel
{
    public string File = "";
    public string Generator = "";
    public Matrix4x4 Root = Matrix4x4.Identity;
    /// <summary>Read in the general form: free object names and material names, not the CAD exporter's.</summary>
    public bool General;
    /// <summary>The names of every node: what the sheet's <c>oggetto</c> may name.</summary>
    public HashSet<string> ObjectNames = new(StringComparer.Ordinal);
    /// <summary>The glTF material names, by material index.</summary>
    public string[] Materials = [];
    /// <summary>The materials with their numbers and images, by material index; empty in the box reading.</summary>
    public CadSurface[] Surfaces = [];
    public GlbPiece[] Pieces = [];
    public int Vertices;
    public int Triangles;
    public int Primitives;
    public long Bytes;
    /// <summary>Wall time of <see cref="GlbReader.Read(string)"/>, file read included (printed, never gated).</summary>
    public double ReadMs;

    /// <summary>Bounds in the model's CAD frame (metres) of the pieces <paramref name="filter"/> keeps (all if null).</summary>
    public (Vector3 Min, Vector3 Max) BoundsCad(Func<GlbPiece, bool>? filter = null)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var p in Pieces)
        {
            if (filter != null && !filter(p)) continue;
            var (a, b) = p.BoundsCad();
            min = Vector3.Min(min, a);
            max = Vector3.Max(max, b);
        }
        return (min, max);
    }
}

/// <summary>
/// (Track C) Reads a glTF 2.0 binary model, rendering.md "CAD models": one JSON chunk and one BIN chunk; triangle
/// primitives with POSITION + NORMAL (float VEC3), indices UNSIGNED_BYTE / SHORT / INT or none, any byteStride; nodes with
/// TRS or <c>matrix</c>. Two forms. The <b>exporter's</b> (the owner's CAD library, OCCT): one root with the −90° X
/// rotation (checked then ignored), a mesh node per piece named <c>material__NNNN__path</c>. The <b>general</b> one (every
/// other file, e.g. Blender's): any hierarchy, unique free names, pieces numbered in file order, node transforms baked into
/// the vertices and glTF's Y-up brought to the CAD's Z-up, so the model faces Blender +X. Everything else is refused with a
/// <see cref="CadFormatException"/>. Pure C#, no raylib, headless.
/// </summary>
public static class GlbReader
{
    private const uint Magic = 0x46546C67;     // "glTF"
    private const uint ChunkJson = 0x4E4F534A; // "JSON"
    private const uint ChunkBin = 0x004E4942;  // "BIN\0"
    private const int Float = 5126, UByte = 5121, UShort = 5123, UInt = 5125;

    public static GlbModel Read(string path)
    {
        var sw = Stopwatch.StartNew();
        var m = Read(File.ReadAllBytes(path), System.IO.Path.GetFileName(path));
        m.ReadMs = sw.Elapsed.TotalMilliseconds;
        return m;
    }

    /// <summary>(G1b) The pieces with their boxes only: names, node transforms and, as <see cref="GlbPiece.Positions"/>, the few
    /// points that give each piece's box; no normals, no triangles. The boxes are those of <see cref="Read(string)"/> to the bit.
    /// A straight piece takes the box glTF asks its POSITION accessor to declare, from the JSON chunk; the box of a TURNED box
    /// is larger than the box of the turned piece (9 % in the width of the hover tank), so a turned piece's positions
    /// are read from the file, one primitive in memory at a time.</summary>
    public static GlbModel ReadBoxes(string path)
    {
        string file = System.IO.Path.GetFileName(path);
        byte[] head = new byte[20], bin = new byte[8], json;
        using var f = File.OpenRead(path);
        if (f.Length < 20) throw Fail(file, "header", "too short for a binary glTF");
        f.ReadExactly(head);
        long jsonLen = U32(head, 12), binStart = 28 + jsonLen;
        if (U32(head, 0) != Magic || U32(head, 4) != 2 || U32(head, 8) != f.Length || U32(head, 16) != ChunkJson || binStart > f.Length)
            return Read(path); // the whole reader names what is wrong
        json = new byte[jsonLen];
        f.ReadExactly(json);
        f.ReadExactly(bin);
        if (U32(bin, 4) != ChunkBin || binStart + U32(bin, 0) != f.Length) return Read(path);
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException e) { throw new CadFormatException(file, "JSON chunk", e.Message); }
        using (doc)
            try { return new Ctx(file, [], (int)binStart, (int)U32(bin, 0), doc.RootElement) { BoxesFrom = f }.Build(); }
            catch (InvalidOperationException e) { throw WrongType(file, e); }
    }

    public static GlbModel Read(byte[] data, string file)
    {
        if (data.Length < 20) throw Fail(file, "header", "too short for a binary glTF");
        if (U32(data, 0) != Magic) throw Fail(file, "header", "bad magic: not a binary glTF (.glb)");
        uint version = U32(data, 4);
        if (version != 2) throw Fail(file, "header", $"glTF version {version}, 2 expected");
        uint length = U32(data, 8);
        if (length != data.Length) throw Fail(file, "header", $"the length field says {length} bytes, the file has {data.Length}");
        long jsonLen = U32(data, 12);
        if (U32(data, 16) != ChunkJson) throw Fail(file, "chunk 0", "the first chunk is not JSON");
        if (20 + jsonLen > data.Length) throw Fail(file, "chunk 0", "the JSON chunk runs past the end of the file");
        long o = 20 + jsonLen;
        int binStart = 0, binLen = 0;
        if (o < data.Length)
        {
            if (o + 8 > data.Length) throw Fail(file, "chunk 1", "truncated chunk header");
            long bl = U32(data, (int)o);
            if (U32(data, (int)o + 4) != ChunkBin) throw Fail(file, "chunk 1", "the second chunk is not BIN");
            if (o + 8 + bl > data.Length) throw Fail(file, "chunk 1", "the BIN chunk runs past the end of the file");
            binStart = (int)o + 8;
            binLen = (int)bl;
            o = binStart + bl;
            if (o != data.Length) throw Fail(file, "chunk 2", "more than one JSON and one BIN chunk");
        }

        JsonDocument doc;
        try { doc = JsonDocument.Parse(new ReadOnlyMemory<byte>(data, 20, (int)jsonLen)); }
        catch (JsonException e) { throw new CadFormatException(file, "JSON chunk", e.Message); }
        using (doc)
        {
            try { return new Ctx(file, data, binStart, binLen, doc.RootElement).Build(); }
            catch (InvalidOperationException e) { throw WrongType(file, e); }
        }
    }

    private sealed class Ctx
    {
        private readonly string _file;
        private readonly byte[] _data;
        private readonly int _binStart, _binLen;
        private readonly JsonElement _root;
        private JsonElement[] _nodes = [], _meshes = [], _accessors = [], _views = [], _materials = [];
        private string[] _materialNames = [];
        private CadSurface[] _surfaces = [];
        private JsonElement[] _textures = [], _images = [];
        private readonly Dictionary<int, GlbImage> _imageCache = new();
        private const int MaxImageSide = 2048;
        /// <summary>glTF Y-up → CAD Z-up (Blender's axes): (x, y, z) → (x, −z, y), exact.</summary>
        private static readonly Matrix4x4 ZUp = new(1, 0, 0, 0, 0, 0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1);
        private readonly Dictionary<int, MeshData> _meshCache = new();
        public FileStream? BoxesFrom; // (G1b) ReadBoxes

        public Ctx(string file, byte[] data, int binStart, int binLen, JsonElement root)
        {
            _file = file;
            _data = data;
            _binStart = binStart;
            _binLen = binLen;
            _root = root;
        }

        public GlbModel Build()
        {
            if (_root.ValueKind != JsonValueKind.Object) throw Fail(_file, "JSON chunk", "not a JSON object");
            if (!_root.TryGetProperty("asset", out var asset) || !asset.TryGetProperty("version", out var ver)
                || ver.ValueKind != JsonValueKind.String || !(ver.GetString() ?? "").StartsWith("2."))
                throw Fail(_file, "asset", "asset.version 2.x expected");
            string generator = asset.TryGetProperty("generator", out var gen) && gen.ValueKind == JsonValueKind.String ? gen.GetString() ?? "" : "";
            if (_root.TryGetProperty("extensionsRequired", out var req) && req.ValueKind == JsonValueKind.Array && req.GetArrayLength() > 0)
                throw Fail(_file, "extensionsRequired", "required extensions are not supported: " + string.Join(", ", req.EnumerateArray().Select(e => e.ToString())));
            _nodes = Array(_root, "nodes");
            _meshes = Array(_root, "meshes");
            _accessors = Array(_root, "accessors");
            _views = Array(_root, "bufferViews");
            var buffers = Array(_root, "buffers");
            if (buffers.Length > 1) throw Fail(_file, "buffers", "more than one buffer");
            if (buffers.Length == 1)
            {
                if (buffers[0].TryGetProperty("uri", out _)) throw Fail(_file, "buffers[0]", "an external buffer (uri): only the BIN chunk is read");
                long bl = Int(buffers[0], "byteLength", "buffers[0]");
                if (bl > _binLen) throw Fail(_file, "buffers[0]", $"byteLength {bl} is larger than the BIN chunk ({_binLen})");
            }

            _materials = Array(_root, "materials");
            _materialNames = _materials.Select((m, i) => NameOf(m) is { Length: > 0 } nm ? nm : $"material_{i}").ToArray();

            if (BoxesFrom == null)
            {
                _textures = Array(_root, "textures");
                _images = Array(_root, "images");
                _surfaces = _materials.Select((m, i) => Surface(m, _materialNames[i])).ToArray();
            }

            var roots = Roots();
            bool general = !IsExporterForm(roots, generator);
            var rootM = Matrix4x4.Identity;
            var pieces = new List<GlbPiece>();
            var visited = new bool[_nodes.Length];
            var names = new Dictionary<string, int>(StringComparer.Ordinal);
            var stack = new Stack<(int Node, Matrix4x4 Parent, string[] Above)>();
            if (general)
                foreach (int r in roots.Reverse()) stack.Push((r, Matrix4x4.Identity, []));
            else
            {
                if (roots.Length != 1) throw Fail(_file, "scene", $"{roots.Length} root nodes, one expected (the model's root, its pieces below it)");
                int rootNode = roots[0];
                var rootEl = _nodes[rootNode];
                if (rootEl.TryGetProperty("mesh", out _)) throw Fail(_file, $"node {rootNode}", "the root node carries a mesh (pieces are its children)");
                rootM = NodeMatrix(rootEl, $"node {rootNode}");
                if (!CadFrame.IsExpectedRoot(rootM))
                    throw Fail(_file, $"node {rootNode} '{NameOf(rootEl)}'", "the root transform is not the exporter's −90° rotation about X (CAD Z-up → glTF Y-up)");
                visited[rootNode] = true;
                string rootName = NameOf(rootEl);
                if (rootName.Length > 0) names[rootName] = rootNode;
                string[] above = rootName.Length > 0 ? [rootName] : [];
                foreach (int c in Children(rootEl, rootNode).Reverse()) stack.Push((c, Matrix4x4.Identity, above));
            }
            while (stack.Count > 0)
            {
                var (n, parent, above) = stack.Pop();
                if (visited[n]) throw Fail(_file, $"node {n}", "the node tree has a cycle or a node with two parents");
                visited[n] = true;
                var el = _nodes[n];
                var local = NodeMatrix(el, $"node {n}") * parent;
                string name = NameOf(el);
                if (name.Length > 0 && !names.TryAdd(name, n) && general)
                    throw Fail(_file, $"object '{name}'", $"two objects have this name (nodes {names[name]} and {n}): names must be unique");
                string[] chain = name.Length > 0 ? [name, .. above] : above;
                if (el.TryGetProperty("mesh", out var meshIdx))
                {
                    int mesh = IndexOf(meshIdx, _meshes.Length, $"node {n} mesh");
                    var p = general ? FreePiece(n, el, local * ZUp, mesh, pieces.Count) : Piece(n, el, local, mesh);
                    p.Chain = chain;
                    pieces.Add(p);
                }
                foreach (int c in Children(el, n).Reverse()) stack.Push((c, local, chain));
            }
            if (general && pieces.Count == 0) throw Fail(_file, "scene", "no object with a mesh");

            var byIndex = new GlbPiece?[pieces.Count];
            foreach (var p in pieces)
            {
                if (p.Index >= pieces.Count)
                    throw Fail(_file, $"node {p.Node} '{p.NodeName}'", $"piece index {p.Index} outside 0..{pieces.Count - 1}: piece indices must be 0..N−1 once each");
                if (byIndex[p.Index] != null)
                    throw Fail(_file, $"node {p.Node} '{p.NodeName}'", $"piece index {p.Index} also used by '{byIndex[p.Index]!.NodeName}'");
                byIndex[p.Index] = p;
            }
            var m = new GlbModel
            {
                File = _file, Generator = generator, Root = rootM, General = general, Pieces = byIndex.Select(p => p!).ToArray(),
                Materials = _materialNames, Surfaces = _surfaces, Bytes = _data.LongLength,
            };
            m.ObjectNames.UnionWith(names.Keys);
            foreach (var p in m.Pieces)
            {
                m.Vertices += p.VertexCount;
                m.Triangles += p.TriangleCount;
                m.Primitives += p.Faces;
            }
            return m;
        }

        private int[] Roots()
        {
            var scenes = Array(_root, "scenes");
            if (scenes.Length > 0)
            {
                int s = _root.TryGetProperty("scene", out var si) ? IndexOf(si, scenes.Length, "scene") : 0;
                return scenes[s].TryGetProperty("nodes", out var sn) && sn.ValueKind == JsonValueKind.Array
                    ? sn.EnumerateArray().Select(e => IndexOf(e, _nodes.Length, $"scenes[{s}].nodes")).ToArray()
                    : [];
            }
            var child = new bool[_nodes.Length];
            for (int i = 0; i < _nodes.Length; i++) foreach (int c in Children(_nodes[i], i)) child[c] = true;
            return Enumerable.Range(0, _nodes.Length).Where(i => !child[i]).ToArray();
        }

        /// <summary>A file of the CAD exporter (it says so: then a broken name is refused, not read as a free one), or one of
        /// its shape: one mesh-less root with the −90° X, the meshes named <c>material__NNNN__path</c> numbered 0..N−1.</summary>
        private bool IsExporterForm(int[] roots, string generator)
        {
            if (generator.StartsWith("Open CASCADE", StringComparison.Ordinal)) return true;
            if (roots.Length != 1 || _nodes[roots[0]].TryGetProperty("mesh", out _)) return false;
            if (!CadFrame.IsExpectedRoot(NodeMatrix(_nodes[roots[0]], $"node {roots[0]}"))) return false;
            var numbers = _nodes.Where(n => n.TryGetProperty("mesh", out _))
                .Select(n => ExporterName(NameOf(n), out _, out int i, out _) ? i : -1).Order().ToArray();
            return numbers.Length > 0 && numbers.Select((n, i) => n == i).All(same => same);
        }

        private static bool ExporterName(string name, out string material, out int index, out string path)
        {
            (material, index, path) = ("", -1, "");
            int a = name.IndexOf("__", StringComparison.Ordinal);
            int b = a < 0 ? -1 : name.IndexOf("__", a + 2, StringComparison.Ordinal);
            if (a <= 0 || b < 0 || b == a + 2 || b + 2 >= name.Length) return false;
            string digits = name.Substring(a + 2, b - a - 2);
            if (!digits.All(char.IsAsciiDigit) || !int.TryParse(digits, out index)) { index = -1; return false; }
            (material, path) = (name[..a], name[(b + 2)..]);
            return true;
        }

        private IEnumerable<int> Children(JsonElement node, int n)
        {
            if (!node.TryGetProperty("children", out var ch)) return [];
            if (ch.ValueKind != JsonValueKind.Array) throw Fail(_file, $"node {n}", "children is not an array");
            return ch.EnumerateArray().Select(e => IndexOf(e, _nodes.Length, $"node {n} children")).ToArray();
        }

        private static string NameOf(JsonElement node) =>
            node.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String ? nm.GetString() ?? "" : "";

        private GlbPiece Piece(int n, JsonElement el, Matrix4x4 local, int mesh)
        {
            string name = NameOf(el);
            string where = $"node {n} '{name}'";
            if (!ExporterName(name, out string material, out int index, out string path))
            {
                int a = name.IndexOf("__", StringComparison.Ordinal);
                int b = a < 0 ? -1 : name.IndexOf("__", a + 2, StringComparison.Ordinal);
                if (a <= 0 || b < 0 || b == a + 2 || b + 2 >= name.Length)
                    throw Fail(_file, where, "a piece node name must read <material>__<NNNN>__<path>");
                throw Fail(_file, where, $"'{name.Substring(a + 2, b - a - 2)}' is not a piece number (<material>__<NNNN>__<path>)");
            }
            var md = BoxesFrom == null ? MeshOf(mesh, where) : new MeshData { Pos = BoxPoints(mesh, local, $"{where} mesh {mesh}") };
            return new GlbPiece
            {
                Index = index, Material = material, Path = path, NodeName = name, Node = n, Local = local,
                Positions = md.Pos, Normals = md.Nrm, Indices = md.Idx, FaceVertexStart = md.FaceV, FaceIndexStart = md.FaceI,
                FaceMaterial = md.FaceMat, Uvs = md.Uv,
            };
        }

        /// <summary>A piece of the general form. <paramref name="world"/> (node transforms, then <see cref="ZUp"/>) is baked into
        /// the vertices; a mirroring one (negative determinant) turns the triangles' winding back. The box reading keeps the
        /// matrix on the piece instead, so both give the same boxes.</summary>
        private GlbPiece FreePiece(int n, JsonElement el, Matrix4x4 world, int mesh, int index)
        {
            string name = NameOf(el);
            string where = $"object '{name}' (node {n})";
            if (name.Length == 0) throw Fail(_file, $"node {n}", "an object with a mesh has no name: the sheet and model.json find it by name");
            if (el.TryGetProperty("skin", out _)) throw Fail(_file, where, "a skinned mesh: every object must be a rigid piece");
            if (!(MathF.Abs(world.GetDeterminant()) > 1e-18f) || !Matrix4x4.Invert(world, out var inverse))
                throw Fail(_file, where, "its scale is zero");
            var p = new GlbPiece { Index = index, Path = name, NodeName = name, Node = n };
            if (BoxesFrom != null)
            {
                p.Local = world;
                p.Positions = BoxPoints(mesh, world, $"{where} mesh {mesh}");
                p.Material = FirstMaterial(mesh, where);
                return p;
            }
            var md = MeshOf(mesh, where);
            var normalM = Matrix4x4.Transpose(inverse);
            p.Positions = md.Pos.Select(v => Vector3.Transform(v, world)).ToArray();
            p.Normals = md.Nrm.Select(v =>
            {
                var w = Vector3.TransformNormal(v, normalM);
                return w.LengthSquared() > 0 ? Vector3.Normalize(w) : w;
            }).ToArray();
            p.Indices = (int[])md.Idx.Clone();
            if (world.GetDeterminant() < 0)
                for (int k = 0; k < p.Indices.Length; k += 3) (p.Indices[k + 1], p.Indices[k + 2]) = (p.Indices[k + 2], p.Indices[k + 1]);
            (p.FaceVertexStart, p.FaceIndexStart, p.FaceMaterial) = (md.FaceV, md.FaceI, md.FaceMat);
            p.Uvs = md.Uv;
            p.Material = md.FaceMat.Length > 0 && md.FaceMat[0] >= 0 ? _materialNames[md.FaceMat[0]] : "";
            return p;
        }

        private int MaterialOf(JsonElement primitive, string where) =>
            primitive.TryGetProperty("material", out var mi) ? IndexOf(mi, _materials.Length, where + " material") : -1;

        private string FirstMaterial(int mesh, string where)
        {
            var prims = Array(_meshes[mesh], "primitives");
            int m = prims.Length > 0 ? MaterialOf(prims[0], where) : -1;
            return m >= 0 ? _materialNames[m] : "";
        }

        private sealed class MeshData
        {
            public Vector3[] Pos = [], Nrm = [];
            public int[] Idx = [], FaceV = [0], FaceI = [0], FaceMat = [];
            public Vector2[] Uv = [];
        }

        /// <summary>(G1b) Points of a mesh whose box, once turned by <paramref name="local"/>, is the box of the whole mesh: per
        /// primitive two corners of its declared box when the piece is straight, else the vertices furthest out along the CAD axes.</summary>
        private Vector3[] BoxPoints(int mesh, Matrix4x4 local, string where)
        {
            var prims = Array(_meshes[mesh], "primitives");
            if (prims.Length == 0) throw Fail(_file, where, "a mesh without primitives");
            var points = new List<Vector3>();
            for (int i = 0; i < prims.Length; i++)
            {
                string w = $"{where} primitive {i} POSITION";
                if (!prims[i].TryGetProperty("attributes", out var at) || !at.TryGetProperty("POSITION", out var pa)) throw Fail(_file, w, "missing");
                int index = IndexOf(pa, _accessors.Length, w);
                var acc = Accessor(index, "VEC3", [Float], w);
                if (Straight(local) && Triple(_accessors[index], "min", out var lo) && Triple(_accessors[index], "max", out var hi)) points.AddRange([lo, hi]);
                else if (acc.Count > 0) AddExtremes(acc, local, points, w);
            }
            return points.ToArray();

            // exactly one factor per row and column: the box of the turned corners is then the box of the turned vertices
            static bool Straight(Matrix4x4 m)
            {
                static int N(float a, float b, float c) => (a != 0 ? 1 : 0) + (b != 0 ? 1 : 0) + (c != 0 ? 1 : 0);
                return N(m.M11, m.M12, m.M13) == 1 && N(m.M21, m.M22, m.M23) == 1 && N(m.M31, m.M32, m.M33) == 1
                       && N(m.M11, m.M21, m.M31) == 1 && N(m.M12, m.M22, m.M32) == 1;
            }

            static bool Triple(JsonElement acc, string key, out Vector3 v)
            {
                v = default;
                if (!acc.TryGetProperty(key, out var a) || a.ValueKind != JsonValueKind.Array || a.GetArrayLength() != 3) return false;
                foreach (var e in a.EnumerateArray()) if (e.ValueKind != JsonValueKind.Number) return false;
                v = new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
                return float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
            }
        }

        private void AddExtremes(Acc a, Matrix4x4 local, List<Vector3> points, string where)
        {
            var raw = new byte[(long)(a.Count - 1) * a.Stride + 12];
            BoxesFrom!.Position = a.Offset;
            BoxesFrom.ReadExactly(raw);
            Vector3 min = new(float.MaxValue), max = new(float.MinValue);
            Span<Vector3> at = stackalloc Vector3[6];
            for (int k = 0; k < a.Count; k++)
            {
                var v = MemoryMarshal.Read<Vector3>(raw.AsSpan(k * a.Stride));
                var w = Vector3.Transform(v, local);
                if (!float.IsFinite(w.X + w.Y + w.Z)) throw Fail(_file, where, $"element {k} is not a finite number");
                if (w.X < min.X) { min.X = w.X; at[0] = v; }
                if (w.Y < min.Y) { min.Y = w.Y; at[1] = v; }
                if (w.Z < min.Z) { min.Z = w.Z; at[2] = v; }
                if (w.X > max.X) { max.X = w.X; at[3] = v; }
                if (w.Y > max.Y) { max.Y = w.Y; at[4] = v; }
                if (w.Z > max.Z) { max.Z = w.Z; at[5] = v; }
            }
            points.AddRange(at);
        }

        private MeshData MeshOf(int mesh, string where)
        {
            if (_meshCache.TryGetValue(mesh, out var hit)) return hit;
            where = $"{where} mesh {mesh}";
            var prims = Array(_meshes[mesh], "primitives");
            if (prims.Length == 0) throw Fail(_file, where, "a mesh without primitives");
            var pos = new Acc[prims.Length];
            var nrm = new Acc[prims.Length];
            var idx = new Acc?[prims.Length];
            var uv = new Acc?[prims.Length];
            int verts = 0, indices = 0;
            for (int i = 0; i < prims.Length; i++)
            {
                string w = $"{where} primitive {i}";
                var p = prims[i];
                int mode = p.TryGetProperty("mode", out var me) ? (int)Num(me, w + " mode") : 4;
                if (mode != 4) throw Fail(_file, w, $"primitive mode {mode}: only triangles (4) are read");
                if (!p.TryGetProperty("attributes", out var attrs) || attrs.ValueKind != JsonValueKind.Object) throw Fail(_file, w, "no attributes");
                if (!attrs.TryGetProperty("POSITION", out var pa)) throw Fail(_file, w, "no POSITION");
                if (!attrs.TryGetProperty("NORMAL", out var na)) throw Fail(_file, w, "no NORMAL (smooth normals are part of the contract)");
                pos[i] = Accessor(IndexOf(pa, _accessors.Length, w + " POSITION"), "VEC3", [Float], w + " POSITION");
                nrm[i] = Accessor(IndexOf(na, _accessors.Length, w + " NORMAL"), "VEC3", [Float], w + " NORMAL");
                if (nrm[i].Count != pos[i].Count) throw Fail(_file, w, $"{nrm[i].Count} normals for {pos[i].Count} positions");
                int material = MaterialOf(p, w);
                if (material >= 0 && _surfaces[material].Textured)
                {
                    string named = $"material '{_materialNames[material]}' has images";
                    if (!attrs.TryGetProperty("TEXCOORD_0", out var ta)) throw Fail(_file, w, named + " and the primitive has no TEXCOORD_0");
                    uv[i] = Accessor(IndexOf(ta, _accessors.Length, w + " TEXCOORD_0"), "VEC2", [Float], w + " TEXCOORD_0");
                    if (uv[i]!.Value.Count != pos[i].Count) throw Fail(_file, w, $"{uv[i]!.Value.Count} texture coordinates for {pos[i].Count} positions");
                }
                if (p.TryGetProperty("indices", out var ia))
                    idx[i] = Accessor(IndexOf(ia, _accessors.Length, w + " indices"), "SCALAR", [UByte, UShort, UInt], w + " indices");
                int ic = idx[i]?.Count ?? pos[i].Count;
                if (ic % 3 != 0) throw Fail(_file, w, $"{ic} indices: not whole triangles");
                verts += pos[i].Count;
                indices += ic;
            }
            var md = new MeshData
            {
                Pos = new Vector3[verts], Nrm = new Vector3[verts], Idx = new int[indices],
                FaceV = new int[prims.Length + 1], FaceI = new int[prims.Length + 1],
                FaceMat = prims.Select((p, i) => MaterialOf(p, $"{where} primitive {i}")).ToArray(),
            };
            if (uv.Any(a => a != null)) md.Uv = new Vector2[verts];
            int v0 = 0, i0 = 0;
            for (int i = 0; i < prims.Length; i++)
            {
                string w = $"{where} primitive {i}";
                md.FaceV[i] = v0;
                md.FaceI[i] = i0;
                ReadVec3(pos[i], md.Pos, v0, w + " POSITION");
                ReadVec3(nrm[i], md.Nrm, v0, w + " NORMAL");
                int n = pos[i].Count;
                if (uv[i] is { } t) ReadVec2(t, md.Uv, v0, w + " TEXCOORD_0");
                if (idx[i] is { } ix)
                {
                    var d = _data.AsSpan();
                    for (int k = 0; k < ix.Count; k++)
                    {
                        int at = ix.Offset + k * ix.Stride;
                        uint v = ix.CompType switch
                        {
                            UByte => d[at],
                            UShort => BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(at, 2)),
                            _ => BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(at, 4)),
                        };
                        if (v >= n) throw Fail(_file, w, $"index {v} past the primitive's {n} vertices");
                        md.Idx[i0 + k] = v0 + (int)v;
                    }
                    i0 += ix.Count;
                }
                else
                {
                    for (int k = 0; k < n; k++) md.Idx[i0 + k] = v0 + k;
                    i0 += n;
                }
                v0 += n;
            }
            md.FaceV[prims.Length] = v0;
            md.FaceI[prims.Length] = i0;
            _meshCache[mesh] = md;
            return md;
        }

        private readonly record struct Acc(int Offset, int Stride, int Count, int CompType);

        private Acc Accessor(int index, string type, int[] compTypes, string where)
        {
            var a = _accessors[index];
            where = $"{where} (accessor {index})";
            if (a.TryGetProperty("sparse", out _)) throw Fail(_file, where, "sparse accessors are not supported");
            if (!a.TryGetProperty("type", out var t) || t.GetString() != type) throw Fail(_file, where, $"type {(a.TryGetProperty("type", out var t2) ? t2.ToString() : "none")}, {type} expected");
            int ct = (int)Int(a, "componentType", where);
            if (!compTypes.Contains(ct)) throw Fail(_file, where, $"component type {ct} is not supported here");
            int count = (int)Int(a, "count", where);
            if (count < 0) throw Fail(_file, where, "negative count");
            if (!a.TryGetProperty("bufferView", out var bvi)) throw Fail(_file, where, "an accessor without a bufferView");
            int vi = IndexOf(bvi, _views.Length, where + " bufferView");
            var v = _views[vi];
            if (v.TryGetProperty("buffer", out var bu) && (int)Num(bu, where) != 0) throw Fail(_file, where, "a bufferView of a buffer other than the BIN chunk");
            long vOff = v.TryGetProperty("byteOffset", out var vo) ? (long)Num(vo, where) : 0;
            long vLen = Int(v, "byteLength", $"bufferViews[{vi}]");
            long aOff = a.TryGetProperty("byteOffset", out var ao) ? (long)Num(ao, where) : 0;
            int comps = type == "VEC3" ? 3 : type == "VEC2" ? 2 : 1;
            int compSize = ct switch { UByte => 1, UShort => 2, _ => 4 };
            int elem = comps * compSize;
            long stride = v.TryGetProperty("byteStride", out var bs) ? (long)Num(bs, where) : elem;
            if (stride < elem) throw Fail(_file, where, $"byteStride {stride} smaller than the element ({elem} bytes)");
            if (vOff < 0 || aOff < 0 || vOff + vLen > _binLen) throw Fail(_file, where, $"bufferView {vi} outside the BIN chunk");
            if (count > 0 && aOff + (count - 1) * stride + elem > vLen) throw Fail(_file, where, $"the accessor runs past bufferView {vi}");
            return new Acc((int)(_binStart + vOff + aOff), (int)stride, count, ct);
        }

        private void ReadVec3(Acc a, Vector3[] dst, int at, string where)
        {
            var d = _data.AsSpan();
            for (int k = 0; k < a.Count; k++)
            {
                int o = a.Offset + k * a.Stride;
                var v = new Vector3(
                    BinaryPrimitives.ReadSingleLittleEndian(d.Slice(o, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(d.Slice(o + 4, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(d.Slice(o + 8, 4)));
                if (!float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z)) throw Fail(_file, where, $"element {k} is not a finite number");
                dst[at + k] = v;
            }
        }

        private void ReadVec2(Acc a, Vector2[] dst, int at, string where)
        {
            var d = _data.AsSpan();
            for (int k = 0; k < a.Count; k++)
            {
                int o = a.Offset + k * a.Stride;
                var v = new Vector2(BinaryPrimitives.ReadSingleLittleEndian(d.Slice(o, 4)), BinaryPrimitives.ReadSingleLittleEndian(d.Slice(o + 4, 4)));
                if (!float.IsFinite(v.X) || !float.IsFinite(v.Y)) throw Fail(_file, where, $"element {k} is not a finite number");
                dst[at + k] = v;
            }
        }

        private CadSurface Surface(JsonElement m, string name)
        {
            string where = $"material '{name}'";
            var s = new CadSurface { Name = name };
            float One(JsonElement o, string key, float otherwise) => o.TryGetProperty(key, out var e) ? (float)Num(e, $"{where} {key}") : otherwise;
            if (m.TryGetProperty("pbrMetallicRoughness", out var pbr))
            {
                if (pbr.TryGetProperty("baseColorFactor", out var bc))
                {
                    var f = Floats(bc, 4, where + " baseColorFactor");
                    s.BaseColour = new Vector4(f[0], f[1], f[2], f[3]);
                }
                (s.Metallic, s.Roughness) = (One(pbr, "metallicFactor", 1), One(pbr, "roughnessFactor", 1));
                s.BaseSource = ImageOf(pbr, "baseColorTexture", where);
                s.FinishSource = ImageOf(pbr, "metallicRoughnessTexture", where);
            }
            s.NormalSource = ImageOf(m, "normalTexture", where);
            if (s.NormalSource != null) s.NormalScale = One(m.GetProperty("normalTexture"), "scale", 1);
            s.OcclusionSource = ImageOf(m, "occlusionTexture", where);
            if (s.OcclusionSource != null) s.OcclusionStrength = One(m.GetProperty("occlusionTexture"), "strength", 1);
            s.GlowSource = ImageOf(m, "emissiveTexture", where);
            if (m.TryGetProperty("emissiveFactor", out var ef))
            {
                var f = Floats(ef, 3, where + " emissiveFactor");
                s.Emissive = new Vector3(f[0], f[1], f[2]);
                if (m.TryGetProperty("extensions", out var ext) && ext.TryGetProperty("KHR_materials_emissive_strength", out var es))
                    s.Emissive *= One(es, "emissiveStrength", 1);
            }
            return s;
        }

        private GlbImage? ImageOf(JsonElement owner, string key, string where)
        {
            if (!owner.TryGetProperty(key, out var info)) return null;
            where = $"{where} {key}";
            if (info.TryGetProperty("texCoord", out var tc) && Num(tc, where) != 0) throw Fail(_file, where, "only TEXCOORD_0 is read");
            if (info.TryGetProperty("extensions", out var ext) && ext.TryGetProperty("KHR_texture_transform", out _))
                throw Fail(_file, where, "a texture transform is not read: apply it to the UVs before exporting");
            int t = (int)Int(info, "index", where);
            if (t < 0 || t >= _textures.Length) throw Fail(_file, where, $"texture {t} is not in the file");
            if (!_textures[t].TryGetProperty("source", out var src)) throw Fail(_file, where, $"texture {t} has no PNG source");
            int n = IndexOf(src, _images.Length, where + " source");
            if (_imageCache.TryGetValue(n, out var hit)) return hit;

            var image = _images[n];
            string name = NameOf(image) is { Length: > 0 } nm ? nm : $"image_{n}";
            where = $"image '{name}' ({where})";
            if (!image.TryGetProperty("bufferView", out var bvi)) throw Fail(_file, where, "the image is not inside the glb (no bufferView)");
            var view = _views[IndexOf(bvi, _views.Length, where + " bufferView")];
            long off = view.TryGetProperty("byteOffset", out var vo) ? (long)Num(vo, where) : 0, len = Int(view, "byteLength", where);
            if (off < 0 || len < 0 || off + len > _binLen) throw Fail(_file, where, "it lies outside the BIN chunk");
            var bytes = _data.AsSpan((int)(_binStart + off), (int)len).ToArray();
            // the game has no JPEG decoder of its own (Png is its only one)
            if (bytes.Length > 2 && bytes[0] == 0xFF && bytes[1] == 0xD8)
                throw Fail(_file, where, "a JPEG: this build of the game reads PNG only, save the image as PNG and export again");
            if (bytes.Length <= 24 || !bytes.AsSpan(0, 8).SequenceEqual<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
                throw Fail(_file, where, "not a PNG (broken, or another format)");
            long w = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16)), h = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20));
            if (w <= 0 || h <= 0) throw Fail(_file, where, "broken: its size cannot be read");
            if (w != h) throw Fail(_file, where, $"{w}×{h} is not square");
            if (w > MaxImageSide) throw Fail(_file, where, $"{w}×{h} is larger than {MaxImageSide}");
            return _imageCache[n] = new GlbImage(name, bytes, (int)w);
        }

        private Matrix4x4 NodeMatrix(JsonElement node, string where)
        {
            if (node.TryGetProperty("matrix", out var mx))
            {
                var f = Floats(mx, 16, where + " matrix");
                // glTF stores column-major for column vectors; the same 16 numbers in order are the row-vector matrix.
                return new Matrix4x4(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13], f[14], f[15]);
            }
            var s = Vector3.One;
            var r = Quaternion.Identity;
            var t = Vector3.Zero;
            if (node.TryGetProperty("scale", out var se)) { var f = Floats(se, 3, where + " scale"); s = new Vector3(f[0], f[1], f[2]); }
            if (node.TryGetProperty("rotation", out var re))
            {
                var f = Floats(re, 4, where + " rotation");
                r = new Quaternion(f[0], f[1], f[2], f[3]);
                if (r.Length() < 1e-6f) throw Fail(_file, where, "a zero rotation quaternion");
                r = Quaternion.Normalize(r);
            }
            if (node.TryGetProperty("translation", out var te)) { var f = Floats(te, 3, where + " translation"); t = new Vector3(f[0], f[1], f[2]); }
            return Matrix4x4.CreateScale(s) * Matrix4x4.CreateFromQuaternion(r) * Matrix4x4.CreateTranslation(t);
        }

        private float[] Floats(JsonElement e, int n, string where)
        {
            if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() != n) throw Fail(_file, where, $"{n} numbers expected");
            var f = new float[n];
            int i = 0;
            foreach (var x in e.EnumerateArray()) f[i++] = (float)Num(x, where);
            return f;
        }

        private double Num(JsonElement e, string where)
        {
            if (e.ValueKind != JsonValueKind.Number || !e.TryGetDouble(out double d) || !double.IsFinite(d)) throw Fail(_file, where, $"'{e}' is not a number");
            return d;
        }

        private long Int(JsonElement obj, string key, string where)
        {
            if (!obj.TryGetProperty(key, out var e) || e.ValueKind != JsonValueKind.Number || !e.TryGetInt64(out long v))
                throw Fail(_file, where, $"{key} missing or not an integer");
            return v;
        }

        private int IndexOf(JsonElement e, int length, string where)
        {
            if (e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out int i) || i < 0 || i >= length)
                throw Fail(_file, where, $"index '{e}' outside 0..{length - 1}");
            return i;
        }

        private JsonElement[] Array(JsonElement obj, string key)
        {
            if (!obj.TryGetProperty(key, out var e)) return [];
            if (e.ValueKind != JsonValueKind.Array) throw Fail(_file, key, "not an array");
            // materialised once: indexing a JsonElement array of objects walks it from the start
            return e.EnumerateArray().ToArray();
        }
    }

    private static uint U32(byte[] d, int at) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at, 4));

    /// <summary>What <see cref="JsonElement"/> throws when the file has a value where an object, a list or a text belongs.</summary>
    private static CadFormatException WrongType(string file, InvalidOperationException e) => new(file, "JSON chunk", $"a value of the wrong type ({e.Message})");

    private static CadFormatException Fail(string file, string where, string message) => new(file, where, message);
}
