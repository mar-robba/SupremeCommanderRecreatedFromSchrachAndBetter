using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.ShaderData;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>The jointed CAD models as models of the pool: pose nodes as bones. Over the models of the game; with <c>RTS_CAD_DIR</c> also over those of that folder.</summary>
public class JointedModelsTests
{
    static readonly BlueprintDb Blueprints = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    static IEnumerable<CadAsset> AtHand()
    {
        string? extra = Environment.GetEnvironmentVariable("RTS_CAD_DIR");
        string[] names = CadAsset.Names(CadAsset.Root, extra);
        Assert.NotEmpty(names);
        return names.Select(name => CadAsset.Load(name, CadAsset.Dir(name, CadAsset.Root, extra)));
    }

    [Fact]
    public void ARowOfBonesHoldsAllOfANodesMatrix()
    {
        const float scale = 1.7f;
        var random = new Random(7);
        foreach (CadAsset asset in AtHand())
        {
            var pose = new CadPose(asset, scale) { Root = Matrix4x4.CreateTranslation(0, 0.3f, 0) };
            var (values, world) = (new float[asset.Nodes.Length], new Matrix4x4[asset.Nodes.Length]);
            Assert.True(values.Length < 1 << 10, $"{asset.Name}: {values.Length} nodes, UnitRow.Bones has 10 bits for how many");
            var (low, high) = asset.Glb.BoundsCad();
            float size = (high - low).Length() * scale;
            for (int turn = 0; turn < 50; turn++)
            {
                for (int n = 0; n < values.Length; n++) values[n] = turn == 0 ? asset.Nodes[n].Rest : float.Lerp(asset.Nodes[n].Min, asset.Nodes[n].Max, random.NextSingle());
                pose.Compute(values, world);
                for (int n = 0; n < world.Length; n++)
                {
                    BoneRow bone = UnitBones.Bone(world[n]);
                    foreach (Vector3 corner in (Vector3[])[Vector3.Zero, new(size, 0, 0), new(0, size, 0), new(0, 0, size)])
                    {
                        float off = Vector3.Distance(Vector3.Transform(corner, world[n]), bone.Position + Vector3.Transform(corner * bone.Scale, bone.Rotation));
                        Assert.True(off < 1e-4f * size, $"{asset.Name}, node {asset.Nodes[n].Name}: a corner is {off} away, the model is {size} long");
                    }
                }
            }
        }
    }

    [Fact]
    public void EveryCornerNamesTheNodeOfItsPiece()
    {
        foreach (CadAsset asset in AtHand())
        {
            CadMesh cad = CadMesh.Build(asset, 1, UnitModels.CadColors(asset), keep: true);
            cad.Pose.Root = Matrix4x4.CreateTranslation(0, 0.5f, 0);
            var wanted = cad.Kept.Select(c => (c.Node, c.Builder.VertexCount, First: c.Builder.Positions[0], c.Builder.TriangleCount)).ToArray();
            ModelMesh mesh = ModelMesh.Jointed(Blueprints[0], cad);

            Assert.Empty(cad.Kept);
            Assert.Equal((1u, (uint)asset.Nodes.Length, (uint)cad.Triangles * 3), (mesh.Row.LevelCount, mesh.Row.BoneCount, mesh.Row.Levels[0].IndexCount));
            Assert.Equal(mesh.Vertices.Length, mesh.Skins.Length);
            int at = 0, index = 0;
            foreach (var (node, vertices, first, triangles) in wanted)
            {
                Assert.Equal(first, mesh.Vertices[at].Position);
                foreach (ref readonly UnitVertex v in mesh.Vertices.Slice(at, vertices)) Assert.Equal((UnitVertex.FirstMoving + (uint)node, -1), (v.Bone, v.Pivot));
                foreach (uint corner in mesh.Indices.Slice(index, triangles * 3)) Assert.InRange(corner, (uint)at, (uint)(at + vertices - 1));
                (at, index) = (at + vertices, index + triangles * 3);
            }
            Assert.Equal((mesh.Vertices.Length, mesh.Indices.Length), (at, index));

            // the lift of the root is in the sphere, not in the corners: the bones bring it
            Vector3 middle = mesh.Row.Middle;
            foreach (ref readonly UnitVertex v in mesh.Vertices) Assert.True(Vector3.Distance(v.Position + new Vector3(0, 0.5f, 0), middle) <= mesh.Row.Radius * 1.0001f);
        }
    }

    /// <summary>The picture and the shadow draw only triangles that go against the clock, seen from where their normals point.</summary>
    [Fact]
    public void TrianglesFaceWhereTheirNormalsPoint()
    {
        foreach (CadAsset asset in AtHand())
        {
            double away = 0, all = 0;
            foreach (CadChunkData chunk in CadMesh.BuildChunks(asset, 1, UnitModels.CadColors(asset)))
            {
                var part = chunk.Builder.Build();
                for (int i = 0; i < part.Indices!.Length; i += 3)
                {
                    var (a, b, c) = (part.Indices[i], part.Indices[i + 1], part.Indices[i + 2]);
                    Vector3 face = Vector3.Cross(part.Positions[b] - part.Positions[a], part.Positions[c] - part.Positions[a]);
                    double area = face.Length();
                    all += area;
                    if (Vector3.Dot(face, part.Normals![a] + part.Normals[b] + part.Normals[c]) < 0) away += area;
                }
            }
            Assert.True(away <= 1e-3 * all, $"{asset.Name}: {100 * away / all:0.00}% of the surface faces inwards");
        }
    }
}
