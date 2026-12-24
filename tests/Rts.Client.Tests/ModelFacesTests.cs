using System.Numerics;
using System.Runtime.CompilerServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Tests;

/// <summary><see cref="UnitPass"/> draws only the triangles seen from the front: all models must be made for it.</summary>
public class ModelFacesTests
{
    static readonly BlueprintDb Db = PoseTableTests.Db;

    static Vector3 Normal(uint packed)
    {
        float x = Math.Max((short)packed / 32767f, -1), y = Math.Max((short)(packed >> 16) / 32767f, -1), z = 1 - MathF.Abs(x) - MathF.Abs(y);
        if (z < 0) (x, y) = ((1 - MathF.Abs(y)) * (x < 0 ? -1 : 1), (1 - MathF.Abs(x)) * (y < 0 ? -1 : 1));
        return Vector3.Normalize(new(x, y, z));
    }

    /// <summary>Seen from where their normals point, the corners go round against the clock. The simplifier turns 446 of the 97,519 triangles of the far levels:
    /// a unit of a few pixels, not looked at here.</summary>
    [Fact]
    public void EveryTriangleOfANearModelTurnsTheSameWay()
    {
        var turned = Enumerable.Range(0, Db.Count).AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(i => (Db[i].Id, Turned: Turned(ModelMesh.Of(Db[i])))).Where(m => m.Turned > 0);
        Assert.Empty(turned);
    }

    static int Turned(ModelMesh mesh)
    {
        int turned = 0;
        for (int i = 0; i < mesh.Row.Levels[0].IndexCount; i += 3)
        {
            UnitVertex a = mesh.Vertices[(int)mesh.Indices[i]], b = mesh.Vertices[(int)mesh.Indices[i + 1]], c = mesh.Vertices[(int)mesh.Indices[i + 2]];
            Vector3 around = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            if (around.Length() > 1e-7f && Vector3.Dot(around, Normal(a.Normal) + Normal(b.Normal) + Normal(c.Normal)) < 0) turned++;
        }
        return turned;
    }

    /// <summary>No model has a hole or a plate of one side that shows its back: each, as large as its picture, looks the same with both sides drawn and with
    /// the fronts alone, but for a few pixels at its edges. RTS_PICTURES = a folder that gets all models on sheets of 8 x 8, by blueprint number.</summary>
    [Fact]
    public void NoModelShowsABack() => UnitGpu.Run(device =>
    {
        const int side = 240, across = 8;
        TextureHandle picture = device.CreateTexture("test", "picture", side, side, GpuFormat.Rgba8, GpuTextureUse.ColorTarget), depth = device.CreateTexture("test", "depth", side, side, GpuFormat.Depth32, GpuTextureUse.DepthTarget);
        BufferHandle blocks = device.CreateBuffer("test", "frame", Unsafe.SizeOf<ScenePasses.FrameBlock>()), lights = device.CreateBuffer("test", "lights", Unsafe.SizeOf<Vector4>());
        device.Upload<Vector4>(lights, 0, [Vector4.Zero]);
        using var skins = new UnitSkins(device);
        using UnitPipelines both = new(device, GpuFormat.Rgba8, bothSides: true), fronts = new(device, GpuFormat.Rgba8);
        using UnitPass withBacks = new(device, both, Db, null, skins), without = new(device, fronts, Db, null, skins);
        foreach (UnitPass units in new[] { withBacks, without }) units.SetArmies([new Vector4(0.1f, 0.3f, 0.9f, 1)]);
        using var poses = new PoseTable(Db, null, 0);
        var sun = new Sun { Direction = new(Vector3.Normalize(new(1, 2, 1)), 0), Color = new(1.6f, 1.5f, 1.4f, 1), Sky = SkyBands.Hemisphere(new(0.6f), new(0.4f)) };
        device.Upload<Sun>(blocks, Unsafe.SizeOf<View>(), [sun]);
        device.Upload<Fog>(blocks, Unsafe.SizeOf<View>() + Unsafe.SizeOf<Sun>(), [new Fog { HazeFrom = 1e6f, HazeTo = 2e6f }]);
        device.Upload<Sky>(blocks, Unsafe.SizeOf<View>() + Unsafe.SizeOf<Sun>() + Unsafe.SizeOf<Fog>(), [new Sky { Horizon = new(0.6f, 0.7f, 0.8f), Top = new(0.25f, 0.4f, 0.7f) }]); // for what mirrors
        string? folder = Environment.GetEnvironmentVariable("RTS_PICTURES");
        var sheet = new uint[side * across * side * across];
        var wrong = new List<string>();
        for (int i = 0; i < Db.Count; i++)
        {
            ModelRow row = ModelMesh.Of(Db[i]).Row;
            SimSnapshot scene = UnitSelectionTests.Few((i, Vector3.Zero));
            scene.Tick = i + 1;
            scene.Units[0].Heading = 0.7f;
            poses.Build(scene, null);
            float radius = row.Radius + new Vector2(row.Middle.X, row.Middle.Z).Length();
            View view = View.Of(new(0, row.Middle.Y, 0), Vector3.Normalize(new(0, 1, 1)) * radius * 3.2f, Vector3.UnitY, 0.62f, 1, radius * 0.2f, 1);
            device.Upload<View>(blocks, 0, [view]);
            uint[][] made = [.. new[] { withBacks, without }.Select(units =>
            {
                units.Update(poses, scene);
                units.Choose(view, null, 100000); // the near level
                GpuCommands commands = device.BeginFrame();
                units.Declare(commands.Pass("models").Color(picture, Vector4.Zero).Depth(depth).Reads(blocks).Reads(lights), fromSun: false).Begin();
                units.Draw(commands, new(commands.AddressOf(blocks), commands.AddressOf(lights)), fromSun: false, 1, default, 0);
                commands.EndPass();
                device.EndFrame();
                return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(device.Read(picture)).ToArray();
            })];
            int solid = made[0].Count(c => c != 0), other = made[0].Zip(made[1]).Count(p => Enumerable.Range(0, 3).Any(c => Math.Abs((int)(p.First >> c * 8 & 255) - (int)(p.Second >> c * 8 & 255)) > 16));
            if (solid < side * side / 50 || other > solid / 100) wrong.Add($"{Db[i].Id} {other} of {solid}");
            if (folder == null) continue;
            int k = i % (across * across);
            for (int y = 0; y < side; y++) made[1].AsSpan(y * side, side).CopyTo(sheet.AsSpan((k / across * side + y) * side * across + k % across * side));
            if (k < across * across - 1 && i < Db.Count - 1) continue;
            File.WriteAllBytes(Path.Combine(folder, $"models-{i - k}.rgba"), System.Runtime.InteropServices.MemoryMarshal.AsBytes(sheet.AsSpan()).ToArray());
            Array.Clear(sheet);
        }
        device.Destroy(picture);
        device.Destroy(depth);
        device.Destroy(blocks);
        device.Destroy(lights);
        Assert.True(wrong.Count == 0, $"{wrong.Count} models:\n" + string.Join("\n", wrong));
    });
}
