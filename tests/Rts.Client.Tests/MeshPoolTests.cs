using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Platform.Media;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>(R4) All models in one pool of the card: what is read back is what the builders made, before and after the pool has grown.</summary>
public class MeshPoolTests
{
    static readonly BlueprintDb Blueprints = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    [Fact]
    public void EveryModelIsThereWithItsLevels() => UnitGpu.Run(device =>
    {
        using var pool = new MeshPool(device, Blueprints);
        BufferHandle start = pool.Vertices;
        pool.Fill(Enumerable.Range(0, Blueprints.Count));
        Assert.True(pool.UsedVertices > MeshPool.StartVertices && pool.Vertices != start, "all models no longer make the pool grow: this test then proves nothing about it");
        var card = new Read(device, pool);
        int far = 0;
        uint vertices = 0, indices = 0;
        for (int m = 0; m < Blueprints.Count; m++)
        {
            ModelRow row = card.Models[m];
            Assert.InRange(row.LevelCount, 1u, 2u);
            Assert.True(row.Radius > 0 && row.Levels[0].Error == 0, Blueprints[m].Id);
            for (int l = 0; l < row.LevelCount; l++)
            {
                LevelRow level = row.Levels[l];
                Assert.Equal((vertices, indices), (level.FirstVertex, level.FirstIndex)); // one after the other, no holes
                uint most = 0;
                foreach (uint i in card.Indices.AsSpan((int)indices, (int)level.IndexCount)) most = Math.Max(most, i);
                (vertices, indices) = (vertices + most + 1, indices + level.IndexCount);
            }
            if (row.LevelCount < 2) continue;
            far++;
            Assert.True(row.Levels[1].Error > 0 && row.Levels[1].IndexCount < row.Levels[0].IndexCount, Blueprints[m].Id);
        }
        Assert.Equal((pool.UsedVertices, pool.UsedIndices), (vertices, indices));
        Assert.True(far > Blueprints.Count * 3 / 4, $"only {far} models have a far level");

        // The first (from before the growth), the last, the largest, the one with the most turrets.
        int[] some = [0, Blueprints.Count - 1, Blueprints.IndexOf("uef_x_fatboy"), Enumerable.Range(0, Blueprints.Count).MaxBy(m => Pivots(card.Models[m]))];
        Assert.True(Pivots(card.Models[some[3]]) >= 4);
        foreach (int m in some) Compare(card, m);
    });

    /// <summary>Neither has a blueprint, both stand behind the last one.</summary>
    [Fact]
    public void DroneAndRubbleAreTwoModels() => UnitGpu.Run(device =>
    {
        using var pool = new MeshPool(device, Blueprints);
        ModelRow drone = pool[pool.Drone], rubble = pool[pool.Rubble], drones = ModelMesh.OfDrone().Row, heap = ModelMesh.Rubble().Row;
        Assert.NotEqual(drones.Radius, heap.Radius);
        Assert.Equal((drones.Radius, drones.MaxY, drones.Levels[0].IndexCount), (drone.Radius, drone.MaxY, drone.Levels[0].IndexCount));
        Assert.Equal((heap.Radius, heap.MaxY, heap.Levels[0].IndexCount), (rubble.Radius, rubble.MaxY, rubble.Levels[0].IndexCount));
        Assert.Equal((MeshPool.RubbleOf(Blueprints), MeshPool.CountOf(Blueprints)), (pool.Rubble, pool.Count));
        var card = new Read(device, pool);
        Assert.Equal((drone.Radius, rubble.Radius), (card.Models[pool.Drone].Radius, card.Models[pool.Rubble].Radius));
    });

    /// <summary>Against the builders, not against <see cref="ModelMesh"/>, which filled the pool.</summary>
    static void Compare(Read card, int model)
    {
        UnitBlueprint bp = Blueprints[model];
        ModelRow row = card.Models[model];
        var size = bp.Visual.Size;
        UnitModels.ModelBuilders made;
        MeshData body, plain;
        MeshData? turret;
        using (MeshBuilder.BeginAuto((Client.Rendering.Materials.MaterialStyle)row.Style, MathF.Max(size.X, MathF.Max(size.Y, size.Z))))
        {
            made = UnitModels.Builders(bp);
            (body, turret) = (made.Body.Build(toneFirst: true), made.Turret?.Build(toneFirst: true));
            plain = UnitModels.Builders(bp).Body.Build();
        }
        Assert.NotEqual(plain.Colours!, body.Colours!); // gl's order leaves the tone out
        LevelRow full = row.Levels[0];
        int corner = (int)full.FirstIndex;
        Same(body, 0, Vector3.Zero);
        for (int p = 0; turret != null && p < made.Pivots.Length; p++) Same(turret, UnitVertex.OnTurret(p), made.Pivots[p]);
        Assert.Equal(full.FirstIndex + full.IndexCount, (uint)corner);

        void Same(MeshData mesh, uint boneAndPivot, Vector3 pivot)
        {
            if (boneAndPivot != 0) Assert.Equal(new Vector4(pivot, 0), row.Pivots[(int)(boneAndPivot >> 16) - 1]);
            foreach (ushort i in mesh.Indices!)
            {
                int at = (int)(full.FirstVertex + card.Indices[corner++]);
                UnitVertex v = card.Vertices[at];
                SkinVertex s = card.Skins[at];
                var c = mesh.Colours![i];
                var (code, occlusion) = Client.Rendering.Materials.UnitAo.Unpack(mesh.Uv2![i].X);
                Assert.Equal((mesh.Positions[i], (uint)(c.R | c.G << 8 | c.B << 16) | (uint)c.A << 24, boneAndPivot), (v.Position, v.Color, v.Bone < UnitVertex.FirstMoving ? v.BoneAndPivot : v.BoneAndPivot & 0xFFFF0000 | boneAndPivot & 0xFFFF)); // which part it is: UnitBonesTests
                Assert.Equal((MathF.Abs(code), code < 0), (s.Skin & 0xFF, (s.Skin >> 15 & 1) == 1));
                Assert.Equal(occlusion, (s.Skin >> 8 & 127) / 127f, 0.005f);
                Assert.Equal((float)(Half)mesh.Tangents![i].W, (float)BitConverter.UInt16BitsToHalf((ushort)(s.Edges23 >> 16)));
            }
        }
    }

    [Fact]
    public void AModelStaysTheSameWhenThePoolGrows() => UnitGpu.Run(device =>
    {
        int[] models = [Blueprints.IndexOf("uef_t1_tank"), 3, 90, 200, Blueprints.IndexOf("uef_t1_bomber")];
        using var pool = new MeshPool(device, Blueprints, vertices: 64, indices: 64);
        using var filled = new MeshPool(device, Blueprints);
        GpuCommands frame = device.BeginFrame(); // models come in while a frame is recorded
        foreach (int m in models) Assert.Equal(pool[m].Radius, pool[m].Radius);
        filled.Fill(models.Append(models[0]));
        device.EndFrame();
        var (one, other) = (new Read(device, pool), new Read(device, filled));
        Assert.Equal((filled.UsedVertices, filled.UsedIndices), (pool.UsedVertices, pool.UsedIndices));
        Assert.True(one.Vertices.AsSpan(0, (int)pool.UsedVertices).SequenceEqual(other.Vertices.AsSpan(0, (int)pool.UsedVertices)), "vertices");
        Assert.True(MemoryMarshal.AsBytes(one.Skins.AsSpan(0, (int)pool.UsedVertices)).SequenceEqual(MemoryMarshal.AsBytes(other.Skins.AsSpan(0, (int)pool.UsedVertices))), "skins");
        Assert.True(one.Indices.AsSpan(0, (int)pool.UsedIndices).SequenceEqual(other.Indices.AsSpan(0, (int)pool.UsedIndices)), "indices");
        foreach (int m in models) Assert.Equal(other.Models[m].Levels[0], one.Models[m].Levels[0]);
        Assert.False(pool.Has(4));
        Assert.Equal(0u, one.Models[4].LevelCount);
    });

    [Fact]
    public void TheSphereHoldsTheTurretAtAnyYaw()
    {
        int turrets = 0;
        for (int m = 0; m < Blueprints.Count; m += 5)
        {
            ModelMesh mesh = ModelMesh.Of(Blueprints[m]);
            float most = 0;
            foreach (UnitVertex v in mesh.Vertices)
            {
                if (v.Pivot < 0) { most = MathF.Max(most, (v.Position - mesh.Row.Middle).Length()); continue; }
                Vector4 pivot = mesh.Row.Pivots[v.Pivot];
                for (int step = 0; step < 16; step++)
                {
                    var (sin, cos) = MathF.SinCos(step * MathF.PI / 8);
                    var turned = new Vector3(v.X * cos + v.Z * sin, v.Y, v.Z * cos - v.X * sin) + new Vector3(pivot.X, pivot.Y, pivot.Z);
                    most = MathF.Max(most, (turned - mesh.Row.Middle).Length());
                }
                turrets++;
            }
            Assert.InRange(most, mesh.Row.Radius * 0.85f, mesh.Row.Radius * 1.0001f);
        }
        Assert.True(turrets > 1000);
    }

    static int Pivots(ModelRow row)
    {
        int count = 0;
        for (int p = 0; p < ModelRow.MaxPivots; p++) if (row.Pivots[p] != default) count = p + 1;
        return count;
    }

    sealed class Read(GpuDevice device, MeshPool pool)
    {
        public readonly UnitVertex[] Vertices = As<UnitVertex>(device, pool.Vertices);
        public readonly SkinVertex[] Skins = As<SkinVertex>(device, pool.Skins);
        public readonly uint[] Indices = As<uint>(device, pool.Indices);
        public readonly ModelRow[] Models = As<ModelRow>(device, pool.Models);

        static T[] As<T>(GpuDevice device, BufferHandle buffer) where T : unmanaged => MemoryMarshal.Cast<byte, T>(device.Read(buffer)).ToArray();
    }
}
