using System.Diagnostics;
using System.Numerics;
using Rts.Platform;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, C2) One chunk of a CAD model before upload: the pieces of one pose node, in the model frame at
/// rest, at most <see cref="CadMesh.MaxChunkVertices"/> vertices (the 16-bit indices of <see cref="MeshBuilder"/>).</summary>
public sealed record CadChunkData(int Node, MeshBuilder Builder, int[] Pieces)
{
    /// <summary>(TX1) By corner: the glTF material the Vulkan unit shaders read there (null = the corner's own colour) and its place
    /// on the images. Both null when no corner of the chunk has a material.</summary>
    public CadSurface?[]? Surfaces { get; init; }
    public Vector2[]? Uvs { get; init; }
}

/// <summary>(Track C, C2) A chunk on the GPU: its pose node and its instanced mesh (the unit shader's layout; null = the chunk stands in <see cref="CadMesh.Kept"/>).</summary>
public sealed record CadChunk(int Node, InstancedMesh Mesh, int Vertices, int Triangles);

/// <summary>(Track C, S3) One level of detail of a CAD model before upload, after the first: its chunks and how far it can be from the
/// original, game units (what it is chosen by against the size of a pixel).</summary>
public sealed record CadMeshLevel(int Number, List<CadChunkData> Chunks, float Error, int Triangles);

/// <summary>
/// (Track C, C2) The GPU side of a CAD model at one scale (rendering.md "CAD models"): per pose node of
/// <see cref="CadAsset.Nodes"/> its pieces packed greedily, whole pieces in piece order (a piece too big for one
/// chunk by its faces), into chunks of at most 65,535 vertices, each an <see cref="InstancedMesh"/> with the vertex
/// layout of <see cref="MeshBuilder.Build"/> (positions, smooth normals from the glb, colour = palette entry + material
/// tag, no skin, no AO). <see cref="World"/> = each node's matrix in the model frame (identity = rest), scratch the
/// renderer fills with the pose of the unit it is adding (C3: <see cref="Pose"/>, <see cref="CadAnimator"/>) before it adds
/// one instance per node, <c>World[node] · unit matrix</c>. Shared by every blueprint drawn with the same asset at the same scale.
/// </summary>
public sealed class CadMesh : IDisposable
{
    public const int MaxChunkVertices = 65535;

    public CadAsset Asset = null!;
    /// <summary>Game units per metre (the blueprint's fit scale).</summary>
    public float Scale;
    public CadChunk[] Chunks = [];
    /// <summary>(VK7) The chunks before upload, when they were built for another than OpenGL; who uploads them empties it.</summary>
    public List<CadChunkData> Kept = [];
    /// <summary>(S3) Levels 2.., only with kept chunks (Vulkan); empty = the model has none. Emptied with <see cref="Kept"/>.</summary>
    public CadMeshLevel[] Coarse = [];
    /// <summary>The bones on the card, as <see cref="CadSkeleton"/>'s: node → bone (−1 = none) and bone → node. With levels, also the nodes that only a
    /// coarse level has pieces on (a frozen joint's pieces join its parent), after the skeleton's own.</summary>
    public int[] BoneOfNode = [], NodeOfBone = [];
    /// <summary>Node index → its chunks' indices in <see cref="Chunks"/>.</summary>
    public int[][] ChunksOfNode = [];
    /// <summary>Node index → the node's matrix in the model frame (row vectors) for the unit being added; identity = rest.</summary>
    public Matrix4x4[] World = [];
    /// <summary>(C3) The pose maths at this mesh's scale.</summary>
    public CadPose Pose = null!;
    /// <summary>(C4) The barrel tips of its weapons.</summary>
    public CadMuzzles Muzzles = null!;
    public CadJetSet Jets = null!;
    public int Vertices, Triangles;
    /// <summary>Wall times of the CPU build and of the GPU upload (printed, never gated).</summary>
    public double BuildMs, UploadMs;
    /// <summary>Renderer bookkeeping: the frame this mesh's instance lists were last cleared and used.</summary>
    public int Frame;

    /// <summary>The CPU chunks of <paramref name="a"/> at <paramref name="scale"/> game units per metre, each vertex
    /// coloured by <paramref name="pieceColors"/> (headless: tests check them without a GPU).</summary>
    public static List<CadChunkData> BuildChunks(CadAsset a, float scale, Colour[] pieceColors)
    {
        var chunks = new List<CadChunkData>();
        for (int n = 0; n < a.Nodes.Length; n++)
        {
            MeshBuilder? cur = null;
            var curPieces = new List<int>();
            var surfaces = new List<CadSurface?>();
            var uvs = new List<Vector2>();
            bool any = false;
            void Materials(GlbPiece p, int firstFace, int faces)
            {
                for (int f = firstFace; f < firstFace + faces; f++)
                {
                    int m = f < p.FaceMaterial.Length ? p.FaceMaterial[f] : -1;
                    CadSurface? s = m >= 0 && Drawn(a, m) ? a.Glb.Surfaces[m] : null;
                    any |= s != null;
                    for (int v = p.FaceVertexStart[f]; v < p.FaceVertexStart[f + 1]; v++) Corner(p, s, v);
                }
            }
            void Corner(GlbPiece p, CadSurface? s, int v)
            {
                surfaces.Add(s);
                uvs.Add(s != null && v < p.Uvs.Length ? p.Uvs[v] : default);
            }
            // a face with more vertices than a chunk holds (a hand-made glb: one face = one material of an object) goes in by
            // triangles, each chunk with its own copy of the vertices its triangles use
            void ByTriangles(GlbPiece p, int pi, int f, Colour colour, in Matrix4x4 xf)
            {
                int v0 = p.FaceVertexStart[f], i1 = p.FaceIndexStart[f + 1];
                int m = f < p.FaceMaterial.Length ? p.FaceMaterial[f] : -1;
                CadSurface? s = m >= 0 && Drawn(a, m) ? a.Glb.Surfaces[m] : null;
                var at = new int[p.FaceVertexStart[f + 1] - v0];
                Array.Fill(at, -1);
                var used = new List<int>();
                var local = new List<int>();
                for (int t = p.FaceIndexStart[f]; t < i1; t += 3)
                {
                    int fresh = 0;
                    for (int k = 0; k < 3; k++)
                    {
                        int v = p.Indices[t + k];
                        if (at[v - v0] < 0 && (k < 1 || v != p.Indices[t]) && (k < 2 || v != p.Indices[t + 1])) fresh++;
                    }
                    if ((cur?.VertexCount ?? 0) + used.Count + fresh > MaxChunkVertices) { Emit(colour, xf); Flush(); }
                    for (int k = 0; k < 3; k++)
                    {
                        int v = p.Indices[t + k];
                        if (at[v - v0] < 0) { at[v - v0] = used.Count; used.Add(v); }
                        local.Add(at[v - v0]);
                    }
                }
                Emit(colour, xf);

                void Emit(Colour col, in Matrix4x4 to)
                {
                    if (used.Count == 0) return;
                    cur ??= MeshBuilder.Unskinned();
                    cur.AddIndexed(used.Select(v => p.Positions[v]).ToArray(), used.Select(v => p.Normals[v]).ToArray(), local.ToArray(), col, to);
                    if (!curPieces.Contains(pi)) curPieces.Add(pi);
                    any |= s != null;
                    foreach (int v in used) { Corner(p, s, v); at[v - v0] = -1; }
                    used.Clear();
                    local.Clear();
                }
            }
            void Flush()
            {
                if (cur != null && cur.VertexCount > 0)
                    chunks.Add(new CadChunkData(n, cur, curPieces.ToArray()) { Surfaces = any ? surfaces.ToArray() : null, Uvs = any ? uvs.ToArray() : null });
                surfaces.Clear();
                uvs.Clear();
                any = false;
                cur = null;
                curPieces = new List<int>();
            }
            foreach (int pi in a.Nodes[n].Pieces)
            {
                var p = a.Glb.Pieces[pi];
                var xf = CadFrame.PieceToModel(p.Local, scale);
                if (p.VertexCount <= MaxChunkVertices)
                {
                    if (cur != null && cur.VertexCount + p.VertexCount > MaxChunkVertices) Flush();
                    cur ??= MeshBuilder.Unskinned();
                    cur.AddIndexed(p.Positions, p.Normals, p.Indices, pieceColors[pi], xf);
                    curPieces.Add(pi);
                    Materials(p, 0, p.Faces);
                    continue;
                }
                // a piece past the limit goes in by its faces (each face of the glb has its own vertices)
                for (int f = 0; f < p.Faces; f++)
                {
                    int v0 = p.FaceVertexStart[f], v1 = p.FaceVertexStart[f + 1];
                    int i0 = p.FaceIndexStart[f], i1 = p.FaceIndexStart[f + 1];
                    if (v1 - v0 > MaxChunkVertices) { ByTriangles(p, pi, f, pieceColors[pi], xf); continue; }
                    if (cur != null && cur.VertexCount + (v1 - v0) > MaxChunkVertices) Flush();
                    cur ??= MeshBuilder.Unskinned();
                    var local = new int[i1 - i0];
                    for (int k = 0; k < local.Length; k++) local[k] = p.Indices[i0 + k] - v0;
                    cur.AddIndexed(p.Positions.AsSpan(v0, v1 - v0), p.Normals.AsSpan(v0, v1 - v0), local, pieceColors[pi], xf);
                    if (!curPieces.Contains(pi)) curPieces.Add(pi);
                    Materials(p, f, 1);
                }
            }
            Flush();
        }
        return chunks;
    }

    /// <summary>(TX1) A material that is read per pixel: one with images, or any of a hand-made glb that model.json gives no
    /// palette name (its own numbers count). The CAD exporter's plain materials stay corner colours.</summary>
    static bool Drawn(CadAsset a, int material) => material < a.Glb.Surfaces.Length &&
        (a.Glb.Surfaces[material].Textured || a.Glb.General && a.Manifest.PaletteOf(a.Glb.Surfaces[material].Name) == null);

    /// <summary>Builds and uploads the chunks (needs the GL context); with <paramref name="keep"/> they stay in <see cref="Kept"/> instead.</summary>
    public static CadMesh Build(CadAsset a, float scale, Colour[] pieceColors, bool keep = false,
        (CadLevel Level, CadAsset Asset)[]? levels = null)
    {
        var sw = Stopwatch.StartNew();
        var data = BuildChunks(a, scale, pieceColors);
        double build = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        var m = new CadMesh { Asset = a, Scale = scale, BuildMs = build, Pose = new CadPose(a, scale) };
        m.Muzzles = new CadMuzzles(m.Pose);
        m.Jets = new CadJetSet(m.Pose);
        if (keep) m.Kept = data;
        var chunks = new List<CadChunk>();
        var ofNode = new List<int>[a.Nodes.Length];
        for (int n = 0; n < ofNode.Length; n++) ofNode[n] = new List<int>();
        foreach (var c in data)
        {
            ofNode[c.Node].Add(chunks.Count);
            chunks.Add(new CadChunk(c.Node, keep ? null! : new InstancedMesh(c.Builder.Build()), c.Builder.VertexCount, c.Builder.TriangleCount));
            m.Vertices += c.Builder.VertexCount;
            m.Triangles += c.Builder.TriangleCount;
        }
        m.Chunks = chunks.ToArray();
        m.ChunksOfNode = ofNode.Select(l => l.ToArray()).ToArray();
        m.World = Enumerable.Repeat(Matrix4x4.Identity, a.Nodes.Length).ToArray();
        if (keep && levels != null)
            m.Coarse = levels.Select(l =>
            {
                var chunks = BuildChunks(l.Asset, scale, UnitModels.CadColors(l.Asset));
                return new CadMeshLevel(l.Level.Number, chunks, l.Level.ErrorMm * CadFrame.MmToM * scale, chunks.Sum(c => c.Builder.TriangleCount));
            }).ToArray();
        m.SetBones();
        m.UploadMs = sw.Elapsed.TotalMilliseconds;
        return m;
    }

    void SetBones()
    {
        CadSkeleton skeleton = Asset.Skeleton;
        var bone = skeleton.BoneOfNode.ToArray();
        var nodes = skeleton.NodeOfBone.ToList();
        foreach (int n in Coarse.SelectMany(l => l.Chunks).Select(c => c.Node).Distinct().Order())
        {
            if (bone[n] >= 0) continue;
            int own = nodes.IndexOf(n); // a bone that only carries welded pieces
            bone[n] = own >= 0 ? own : nodes.Count;
            if (own < 0) nodes.Add(n);
        }
        (BoneOfNode, NodeOfBone) = (bone, [.. nodes]);
    }

    public void Dispose()
    {
        foreach (var c in Chunks) c.Mesh?.Dispose();
        Chunks = [];
    }
}
