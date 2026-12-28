using System.Globalization;
using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.ShaderData;
using Rts.Platform;
using Rts.Sim.Snapshot;
using Rts.Sim.World;
using Rts.Sim.Data;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, S2) The game's skeleton of a CAD model: models made here, the tank of the game and, when <c>cadlab/</c> is there, its ten.</summary>
public sealed partial class CadSkeletonTests(ITestOutputHelper output)
{
    static readonly string Lab = Path.GetFullPath(Path.Combine(DataPaths.FindDataRoot(), "..", "cadlab"));

    static string[] LabNames => Directory.Exists(Lab) ? Directory.GetDirectories(Lab).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToArray() : [];

    // ------------------------------------------------------------------ models made here

    /// <summary>A joint of a model made here: in the model frame (metres), on the hull unless it names a parent node.</summary>
    static CadNode Joint(string name, int parent, Vector3 pivot, Vector3 axis, params int[] pieces) => new()
    {
        Name = name, Parent = parent, Kind = CadJointKind.Rotation, PivotMm = CadFrame.ToCad(pivot) * 1000, Axis = CadFrame.ToCad(axis),
        Rest = 0, Min = -180, Max = 180, Pieces = pieces,
    };

    static CadAsset Made(GlbPiece[] pieces, params CadNode[] joints)
    {
        var nodes = new List<CadNode> { new() { Name = "", Parent = -1, Pieces = Enumerable.Range(0, pieces.Length).Except(joints.SelectMany(j => j.Pieces)).ToArray() } };
        nodes.AddRange(joints);
        var nodeOfPiece = new int[pieces.Length];
        for (int n = 0; n < nodes.Count; n++)
            foreach (int i in nodes[n].Pieces) nodeOfPiece[i] = n;
        for (int i = 0; i < pieces.Length; i++) pieces[i].Index = i;
        return new CadAsset { Name = "made", Sheet = new KinematicSheet(), Glb = new GlbModel { File = "made.glb", Pieces = pieces }, Nodes = [.. nodes], NodeOfPiece = nodeOfPiece, TeamPiece = new bool[pieces.Length] };
    }

    /// <summary>A piece from triangles given in the model frame at rest (metres), one normal a triangle.</summary>
    static GlbPiece Piece(string material, IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> triangles)
    {
        var (positions, normals) = (new List<Vector3>(), new List<Vector3>());
        Assert.True(Matrix4x4.Invert(CadFrame.PieceToModel(Matrix4x4.Identity, 1), out Matrix4x4 back));
        foreach (var (a, b, c) in triangles)
        {
            Vector3 n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            foreach (Vector3 v in (Vector3[])[a, b, c])
            {
                positions.Add(Vector3.Transform(v, back));
                normals.Add(Vector3.Normalize(Vector3.TransformNormal(n, back)));
            }
        }
        return new GlbPiece { Material = material, Positions = [.. positions], Normals = [.. normals], Indices = [.. Enumerable.Range(0, positions.Count)], Path = material, NodeName = material };
    }

    static GlbPiece Box(string material, Vector3 low, Vector3 high)
    {
        Vector3 At(int i) => new((i & 1) == 0 ? low.X : high.X, (i & 2) == 0 ? low.Y : high.Y, (i & 4) == 0 ? low.Z : high.Z);
        int[][] faces = [[0, 4, 6, 2], [1, 3, 7, 5], [0, 1, 5, 4], [2, 6, 7, 3], [0, 2, 3, 1], [4, 5, 7, 6]];
        return Piece(material, faces.SelectMany(f => new[] { (At(f[0]), At(f[1]), At(f[2])), (At(f[0]), At(f[2]), At(f[3])) }));
    }

    static CadSkeleton Skeleton(CadAsset a) => CadSkeleton.Of(a);

    [Fact]
    public void AJointWithoutPiecesGetsNoBone()
    {
        var a = Made([Box("hull", new(-1), new(1)), Box("top", new(0, 1, 0), new(1, 2, 3))],
            Joint("cross/inner", 0, default, Vector3.UnitY), Joint("cross/outer", 1, default, Vector3.UnitX, 1));
        CadSkeleton s = Skeleton(a);
        Assert.Equal([0, 2], s.NodeOfBone);
        Assert.Equal([0, -1, 1], s.BoneOfNode);
        Assert.Equal([CadJointFate.Kept, CadJointFate.Merged, CadJointFate.Kept], s.Fate);
    }

    /// <summary>A tube of 96 sides about model X: rings of radius 0.5 from x0 to x1, one material, sides from..to.</summary>
    static GlbPiece Tube(string material, float x0, float x1, int from = 0, int to = 96, float r = 0.5f)
    {
        Vector3 At(float x, int i) => new(x, r * MathF.Cos(i * MathF.Tau / 96), r * MathF.Sin(i * MathF.Tau / 96));
        var p = Piece(material, Enumerable.Range(from, to - from).SelectMany(i => new[]
        {
            (At(x0, i), At(x0, i + 1), At(x1, i + 1)), (At(x0, i), At(x1, i + 1), At(x1, i)),
            (new Vector3(x0, 0, 0), At(x0, i + 1), At(x0, i)), (new Vector3(x1, 0, 0), At(x1, i), At(x1, i + 1)),
        }));
        for (int k = 0; k < p.Positions.Length; k++) // the side smooth, as the export's
        {
            Vector3 m = Vector3.Transform(p.Positions[k], CadFrame.PieceToModel(Matrix4x4.Identity, 1));
            if (k % 12 >= 6) continue;
            Assert.True(Matrix4x4.Invert(CadFrame.PieceToModel(Matrix4x4.Identity, 1), out Matrix4x4 back));
            p.Normals[k] = Vector3.Normalize(Vector3.TransformNormal(new Vector3(0, m.Y, m.Z), back));
        }
        return p;
    }

    static CadJointFate Fate(params GlbPiece[] wheel)
    {
        var a = Made([Box("hull", new(-1, -2, -1), new(1, -1, 1)), .. wheel], Joint("wheel", 0, default, Vector3.UnitX, [.. Enumerable.Range(1, wheel.Length)]));
        return Skeleton(a).Fate[1];
    }

    [Fact]
    public void OnlyWhatLooksTheSameTurnedIsWelded()
    {
        Assert.Equal(CadJointFate.Welded, Fate(Tube("tyre", 0, 0.2f)));
        Assert.Equal(CadJointFate.Kept, Fate(Tube("tyre", 0, 0.2f), Box("tyre", new(0.2f, 0.3f, -0.01f), new(0.22f, 0.32f, 0.01f)))); // one bolt off axis
        Assert.Equal(CadJointFate.Welded, Fate(Tube("tyre", 0, 0.1f), Tube("rim", 0.1f, 0.2f))); // two materials, split along the axis
        Assert.Equal(CadJointFate.Kept, Fate(Tube("tyre", 0, 0.2f, 0, 48), Tube("rim", 0, 0.2f, 48, 96))); // and by sector
    }

    [Fact]
    public void AWeldedWheelLeavesTheSkeleton()
    {
        var a = Made([Box("hull", new(-1, -2, -1), new(1, -1, 1)), Tube("tyre", 0, 0.2f)], Joint("wheel", 0, default, Vector3.UnitX, 1));
        CadSkeleton s = Skeleton(a);
        Assert.Equal([0], s.NodeOfBone);
        Assert.Equal([0, 0], s.BoneOfNode);
    }

    /// <summary>In a model with a welded and an empty node a bone is not a node: the rows of a unit's bones are the skeleton's, and every corner finds in them the matrix of its node.</summary>
    [Fact]
    public void ACornerFindsTheMatrixOfItsNodeAmongTheBonesOfAUnit() => UnitGpu.Run(device =>
    {
        // every joint rests outside its limits, so it stands turned and no two matrices are the same
        static CadNode Turned(CadNode n) => new() { Name = n.Name, Parent = n.Parent, Kind = n.Kind, PivotMm = n.PivotMm, Axis = n.Axis, Rest = 0, Min = 30, Max = 60, Pieces = n.Pieces };
        CadAsset made = Made([Box("hull", new(-1, -2, -1), new(1, -1, 1)), Tube("tyre", 0, 0.2f), Box("arm", new(0, 1, 0), new(1, 2, 3))],
            Joint("wheel", 0, default, Vector3.UnitX, 1), Joint("cross/inner", 0, default, Vector3.UnitY), Joint("cross/outer", 2, default, Vector3.UnitX, 2));
        for (int n = 1; n < made.Nodes.Length; n++) made.Nodes[n] = Turned(made.Nodes[n]);
        Assert.Equal([0, 3], made.Skeleton.NodeOfBone);

        var blueprints = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        int blueprint = blueprints.IndexOf("uef_t3_heavy_bot"); // no test swaps its shape
        var colors = new Colour[made.Glb.Pieces.Length];
        CadMesh cad = CadMesh.Build(made, 1, colors, keep: true);
        (int Node, int Corners)[] chunks = [.. cad.Kept.Select(c => (c.Node, c.Builder.VertexCount))];
        Assert.Equal([0, 1, 3], chunks.Select(c => c.Node));

        var hills = PoseTableTests.Hills;
        using var pool = new MeshPool(device, blueprints);
        SimSnapshot now = PoseTableTests.Crowd(5, 12, hills);
        for (int k = 0; k < 12; k++) now.Units[k].Bp = blueprint;
        using var poses = new PoseTable(blueprints, hills, 0);
        poses.Build(now, null);
        var frame = new FrameUnits();
        var bones = new UnitBones(pool, frame, hills);
        ModelMesh mesh = bones.Joints.Give(blueprint, cad);
        var selection = new UnitSelection(pool, hills) { Bones = bones };
        bones.LookOf = unit => selection.LookOf(unit);
        frame.Clear();
        bones.Begin(poses, null, now, 1, 0);
        selection.Update(poses, now);
        selection.Take(frame);
        selection.SetLevels(View.Of(new(60, 0, 60), new(0, 400, 0.1f), Vector3.UnitY, 0.8f, 1.6f, 0.1f, 1), 1000);
        selection.Select(View.Of(new(60, 0, 60), new(0, 400, 0.1f), Vector3.UnitY, 0.8f, 1.6f, 0.1f, 1), new UnitDraws());
        Assert.NotEqual(0, frame.Count);

        var world = new Matrix4x4[made.Nodes.Length]; // no driver and no clip: the joints are at their rest, limited
        cad.Pose.Compute(new float[made.Nodes.Length], world);
        Assert.NotEqual(world[0], world[1]);
        Assert.NotEqual(world[1], world[3]);
        foreach (ref readonly UnitRow row in frame.Rows)
        {
            Assert.Equal(2u, row.Bones >> 22);
            ReadOnlySpan<BoneRow> rows = bones.Rows.Slice((int)(row.Bones & 0x3FFFFF), 2);
            int at = 0;
            foreach (var (node, corners) in chunks)
            {
                Matrix4x4 wanted = world[node == 3 ? 3 : 0]; // the welded tyre stands with the hull
                foreach (ref readonly UnitVertex v in mesh.Vertices.Slice(at, corners))
                {
                    BoneRow bone = rows[(int)(v.Bone - UnitVertex.FirstMoving)];
                    Assert.True(Vector3.Distance(Vector3.Transform(v.Position, wanted), bone.Position + Vector3.Transform(v.Position * bone.Scale, bone.Rotation)) < 1e-4f, $"node {node}");
                }
                at += corners;
            }
            Assert.Equal(mesh.Vertices.Length, at);
        }
    });

    // ------------------------------------------------------------------ the real models stand where they stood

    const float PointTolMm = 0.005f;

    /// <summary>The poses a model is judged in: every clip at nine times, and as many of joint values taken at random inside their limits.</summary>
    static IEnumerable<(string Name, float[] Values)> Poses(CadAsset a, CadPose pose)
    {
        foreach (CadClipDef def in a.Sheet.Clips)
        {
            CadClip clip = CadClip.Of(a, def.Name)!;
            for (int t = 0; t <= 8; t++)
            {
                var v = new float[a.Nodes.Length];
                pose.Rest(v);
                for (int i = 0; i < clip.Nodes.Length; i++) v[clip.Nodes[i]] = clip.Value(i, def.Duration * t / 8.0);
                yield return ($"{def.Name} {t}/8", v);
            }
        }
        var random = new Random(11);
        for (int turn = 0; turn < 6; turn++)
        {
            var v = new float[a.Nodes.Length];
            for (int n = 0; n < v.Length; n++) v[n] = float.Lerp(a.Nodes[n].Min, a.Nodes[n].Max, random.NextSingle());
            yield return ($"random {turn}", v);
        }
    }

    /// <summary>The largest distances (mm) of the vertices from where one bone a node puts them: of all but the welded joints, and on those the
    /// distance of the moved vertex from its own surface.</summary>
    static (float Kept, float Welded, int Points) Off(CadAsset a, CadSkeleton s, IEnumerable<(string Name, float[] Values)> poses, int weldedSamples = 60)
    {
        var pose = new CadPose(a, 1);
        var world = new Matrix4x4[a.Nodes.Length];
        float kept = 0, welded = 0;
        int points = 0;
        var local = a.Glb.Pieces.Select(p => p.Positions.Select(v => Vector3.Transform(v, CadFrame.PieceToModel(p.Local, 1))).ToArray()).ToArray();
        foreach (var (_, values) in poses)
        {
            pose.Compute(values, world);
            for (int n = 0; n < a.Nodes.Length; n++)
            {
                if (a.Nodes[n].Pieces.Length == 0) continue;
                int owner = s.NodeOfBone[s.BoneOfNode[n]];
                if (owner == n || world[n] == world[owner])
                {
                    points += a.Nodes[n].Pieces.Sum(i => local[i].Length);
                    continue; // the same matrix
                }
                Assert.True(Matrix4x4.Invert(world[owner], out Matrix4x4 back));
                Matrix4x4 aside = world[n] * back;
                foreach (int i in a.Nodes[n].Pieces)
                {
                    bool round = s.Fate[n] == CadJointFate.Welded;
                    int step = round ? Math.Max(1, local[i].Length / weldedSamples) : 1;
                    for (int k = 0; k < local[i].Length; k += step, points++)
                    {
                        Vector3 moved = Vector3.Transform(local[i][k], aside);
                        if (round) welded = MathF.Max(welded, 1000 * FromSurface(moved, a.Nodes[n].Pieces.Where(j => SameDrawing(a, i, j)).Select(j => (local[j], a.Glb.Pieces[j].Indices))));
                        else kept = MathF.Max(kept, 1000 * Vector3.Distance(moved, local[i][k]));
                    }
                }
            }
        }
        return (kept, welded, points);
    }

    static bool SameDrawing(CadAsset a, int i, int j) => a.Glb.Pieces[i].Material == a.Glb.Pieces[j].Material && a.TeamPiece[i] == a.TeamPiece[j];

    static float FromSurface(Vector3 p, IEnumerable<(Vector3[] Points, int[] Indices)> surface)
    {
        float least = float.MaxValue;
        foreach (var (v, ix) in surface)
            for (int t = 0; t < ix.Length; t += 3)
                least = MathF.Min(least, Vector3.DistanceSquared(p, Nearest(p, v[ix[t]], v[ix[t + 1]], v[ix[t + 2]])));
        return MathF.Sqrt(least);
    }

    /// <summary>The point of a triangle nearest to <paramref name="p"/>: in its plane when the foot is inside, else on a side.</summary>
    static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() > 0)
        {
            Vector3 foot = p - n * (Vector3.Dot(p - a, n) / n.LengthSquared());
            if (Vector3.Dot(Vector3.Cross(b - a, foot - a), n) >= 0 && Vector3.Dot(Vector3.Cross(c - b, foot - b), n) >= 0 && Vector3.Dot(Vector3.Cross(a - c, foot - c), n) >= 0)
                return foot;
        }
        Vector3 OnSide(Vector3 s, Vector3 e) => s + (e - s) * Math.Clamp(Vector3.Dot(p - s, e - s) / MathF.Max((e - s).LengthSquared(), 1e-30f), 0, 1);
        Vector3 x = OnSide(a, b), y = OnSide(b, c), z = OnSide(c, a);
        float dx = Vector3.DistanceSquared(p, x), dy = Vector3.DistanceSquared(p, y), dz = Vector3.DistanceSquared(p, z);
        return dx <= dy && dx <= dz ? x : dy <= dz ? y : z;
    }

    [Fact]
    public void TheTankStandsWhereItStoodAlsoInTheGoldenPoses()
    {
        CadAsset a = CadAsset.Load("carro_hover");
        CadSkeleton s = Skeleton(a);
        string golden = Path.Combine(DataPaths.FindDataRoot(), "..", "tests", "Rts.Client.Tests", "Fixtures", "cad", "carro_hover.golden.txt");
        var poses = File.ReadAllLines(golden).Where(l => l.StartsWith("posa\t", StringComparison.Ordinal)).Select(l => l.Split('\t')).Select(f =>
        {
            var v = new float[a.Nodes.Length];
            new CadPose(a, 1).Rest(v);
            foreach (var p in f.Skip(2).Select(x => x.Split('='))) v[a.NodeIndex(p[0])] = float.Parse(p[1], CultureInfo.InvariantCulture);
            return (f[1], v);
        }).ToArray();
        var (kept, welded, points) = Off(a, s, poses.Concat(Poses(a, new CadPose(a, 1))));
        output.WriteLine($"carro_hover: {points} points, largest distance {kept:F4} mm, on welded joints {welded:F3} mm");
        Assert.InRange(kept, 0, PointTolMm);
        Assert.InRange(welded, 0, CadRoundness.ToleranceMm);
    }

    [Fact]
    public void TheModelsOfTheLabStandWhereTheyStood()
    {
        foreach (string name in LabNames) // skipped without cadlab/
        {
            CadAsset a = CadAsset.Load(name, Path.Combine(Lab, name));
            CadSkeleton s = Skeleton(a);
            var (kept, welded, points) = Off(a, s, Poses(a, new CadPose(a, 1)));
            output.WriteLine($"{name}: {a.Nodes.Length - 1} joints, {a.Nodes.Length} nodes -> {s.Bones} bones; {points} points, largest distance {kept:F4} mm, on welded joints {welded:F3} mm");
            Assert.InRange(kept, 0, PointTolMm);
            Assert.InRange(welded, 0, CadRoundness.ToleranceMm);
            output.WriteLine($"  welded {s.Fate.Count(f => f == CadJointFate.Welded)}, channels {CadChannels.Of(a).Length}");
        }
    }
}
