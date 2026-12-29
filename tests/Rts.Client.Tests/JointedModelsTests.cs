using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.ShaderData;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>The jointed CAD models as models of the pool: pose nodes as bones. Over the models of the game; with <c>RTS_CAD_DIR</c> also over those of that folder.</summary>
public class JointedModelsTests
{
    internal static readonly BlueprintDb Blueprints = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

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
            Assert.Equal((1u, (uint)asset.Skeleton.Bones, (uint)cad.Triangles * 3), (mesh.Row.LevelCount, mesh.Row.BoneCount, mesh.Row.Levels[0].IndexCount));
            Assert.Equal(mesh.Vertices.Length, mesh.Skins.Length);
            Assert.Equal(1u, mesh.Row.Clean); // gl puts no dirt on a CAD model
            int at = 0, index = 0;
            foreach (var (node, vertices, first, triangles) in wanted)
            {
                Assert.Equal(first, mesh.Vertices[at].Position);
                foreach (ref readonly UnitVertex v in mesh.Vertices.Slice(at, vertices)) Assert.Equal((UnitVertex.FirstMoving + (uint)asset.Skeleton.BoneOfNode[node], -1), (v.Bone, v.Pivot));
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

/// <summary>The tests of <see cref="JointedModelsTests"/> that set what a model is drawn from: they run alone (<see cref="ModelSwitches"/>).</summary>
[Collection(ModelSwitches.Name)]
public class JointedModelsSwapTests
{
    static BlueprintDb Blueprints => JointedModelsTests.Blueprints;

    /// <summary>A unit in the picture is a row of the frame with the animator's matrices of this frame as bones, whoever asks for its pose first; and a swap or the
    /// switch shows at once, in a pause too.</summary>
    [Fact]
    public void AUnitIsDrawnInThePoseOfItsAnimator() => UnitGpu.Run(device =>
    {
        var hills = PoseTableTests.Hills;
        const float part = 0.4f, time = 7.3f;
        int tank = Blueprints.IndexOf("cybran_t2_heavy_tank");
        using var pool = new MeshPool(device, Blueprints);
        SimSnapshot before = PoseTableTests.Crowd(4, 12, hills), now = PoseTableTests.Crowd(5, 12, hills); // 0 and 10 are building sites
        for (int k = 0; k < 12; k++)
        {
            before.Units[k].Bp = now.Units[k].Bp = tank;
            for (int w = 0; w < UnitStore.MaxWeapons; w++) before.Weapons[k * UnitStore.MaxWeapons + w] = now.Weapons[k * UnitStore.MaxWeapons + w] = new WeaponView { Yaw = k, Pitch = 0.1f * k, ShotTick = 3 };
        }
        using var poses = new PoseTable(Blueprints, hills, 0);
        poses.Build(before, null);
        poses.Build(now, before);
        var frame = new FrameUnits();
        var bones = new UnitBones(pool, frame, hills);
        var selection = new UnitSelection(pool, hills) { Bones = bones };
        bones.LookOf = unit => selection.LookOf(unit);
        View view = View.Of(new(60, 0, 60), new(0, 400, 0.1f), Vector3.UnitY, 0.8f, 1.6f, 0.1f, part); // far: only a jointed model has bones
        var seen = new UnitDraws();
        bool? cli = UnitRenderer.CadCli;
        try
        {
            UnitRenderer.CadCli = true;
            Assert.Equal(0, Jointed());
            UnitModels.SetSwap(Blueprints[tank].Id, UnitModels.CadPrefix + "carro_hover");
            Assert.Equal(10, Jointed());
            UnitRenderer.CadCli = false;
            Assert.Equal(0, Jointed());
            UnitRenderer.CadCli = true;
            int models = pool.Count;
            Assert.Equal((10, models), (Jointed(), pool.Count)); // the one that is there
        }
        finally
        {
            UnitRenderer.CadCli = cli;
            UnitModels.SetSwap(Blueprints[tank].Id, "");
        }

        int Jointed()
        {
            bones.End(); // as UnitPass.Draw: the frame before is over
            frame.Clear();
            bones.Begin(poses, before, now, part, time);
            Vector3? tip = bones.TryMuzzle(new UnitHandle(now.Units[1].Index, 1), 0, 0, default, out Vector3 mouth) ? mouth : null;
            selection.Update(poses, now);
            selection.Take(frame);
            selection.SetLevels(view, 1000);
            selection.Select(view, seen);
            Assert.Equal(12, seen.Units);
            foreach (ref readonly UnitRow row in frame.Rows)
            {
                Assert.True((row.ModelAndArmy & 0xFFFF) >= pool.FirstJointed);
                Quaternion turned = row.Rotation;
                int k = Enumerable.Range(0, 12).Single(k => poses.At(now.Units[k].Index, part).Rotation == turned);
                CadMesh mesh = bones.Joints.Of(tank)!.Mesh;
                Matrix4x4 stands = Matrix4x4.CreateFromQuaternion(row.Rotation) * Matrix4x4.CreateTranslation(row.Position);
                var world = new Matrix4x4[mesh.World.Length];
                var own = new CadAnimator();
                own.BeginFrame(before.Tick + part);
                own.Animate(mesh.Pose, 2 * k, 1, GameSignals.Of(before, now, k, before.Tick + part, Blueprints, stands, null), world);
                int[] nodes = mesh.Asset.Skeleton.NodeOfBone;
                Assert.Equal((uint)nodes.Length, row.Bones >> 22);
                ReadOnlySpan<BoneRow> rows = bones.Rows.Slice((int)(row.Bones & 0x3FFFFF), nodes.Length);
                var corner = new Vector3(1, 2, 3);
                for (int b = 0; b < nodes.Length; b++)
                    Assert.True(Vector3.Distance(Vector3.Transform(corner, world[nodes[b]]), rows[b].Position + Vector3.Transform(corner, rows[b].Rotation)) < 1e-4f, $"unit {k}, node {nodes[b]}");
                if (k != 1) continue;
                var tips = new List<CadTip>();
                mesh.Muzzles.Record(world, stands, tips);
                Assert.Equal(tip != null, mesh.Muzzles.Find(tips, 0, 0, 0, now.WeaponOf(1, 0).Yaw, UnitRenderer.MuzzleYawTolerance, out Vector3 wanted));
                if (tip is { } at) Assert.True(Vector3.Distance(wanted, at) < 1e-3f);
            }
            return frame.Count;
        }
    });
}
