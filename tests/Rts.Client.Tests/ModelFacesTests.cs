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

    /// <summary>No model has a hole or a plate of one side that shows its back: each looks the same with both sides drawn and with the fronts alone, but for
    /// a few pixels at its edges.</summary>
    [Fact]
    public void NoModelShowsABack() => UnitGpu.Run(device =>
    {
        const int side = 1024, across = 6;
        TextureHandle picture = device.CreateTexture("test", "picture", side, side, GpuFormat.Rgba8, GpuTextureUse.ColorTarget), depth = device.CreateTexture("test", "depth", side, side, GpuFormat.Depth32, GpuTextureUse.DepthTarget);
        BufferHandle blocks = device.CreateBuffer("test", "frame", Unsafe.SizeOf<ScenePasses.FrameBlock>()), lights = device.CreateBuffer("test", "lights", Unsafe.SizeOf<Vector4>());
        device.Upload<Vector4>(lights, 0, [Vector4.Zero]);
        using var skins = new UnitSkins(device);
        using UnitPipelines both = new(device, GpuFormat.Rgba8, bothSides: true), fronts = new(device, GpuFormat.Rgba8);
        using UnitPass withBacks = new(device, both, Db, null, skins), without = new(device, fronts, Db, null, skins);
        using var poses = new PoseTable(Db, null, 0);
        var sun = new Sun { Direction = new(Vector3.Normalize(new(1, 2, 1)), 0), Color = Vector4.One, Sky = SkyBands.Hemisphere(new(0.4f), new(0.3f)) };
        View view = View.Of(Vector3.Zero, new Vector3(0, 700, 500), Vector3.UnitY, 0.1f, 1, 1, 1);
        device.Upload<Sun>(blocks, Unsafe.SizeOf<View>(), [sun]);
        device.Upload<Fog>(blocks, Unsafe.SizeOf<View>() + Unsafe.SizeOf<Sun>(), [new Fog { HazeFrom = 1e6f, HazeTo = 2e6f }]);
        device.Upload<View>(blocks, 0, [view]);
        device.Upload<Sky>(blocks, Unsafe.SizeOf<View>() + Unsafe.SizeOf<Sun>() + Unsafe.SizeOf<Fog>(), [new Sky { Horizon = new(0.6f, 0.7f, 0.8f), Top = new(0.25f, 0.4f, 0.7f) }]); // for what mirrors
        var wrong = new List<string>();
        for (int first = 0; first < Db.Count; first += across * across)
        {
            // Each in a square of its own, made as large as the square by its scale.
            int count = Math.Min(across * across, Db.Count - first);
            SimSnapshot scene = UnitSelectionTests.Few([.. Enumerable.Range(0, count).Select(k => (first + k, new Vector3((k % across - 2.5f) * 13, 0, (k / across - 2.5f) * 16)))]);
            scene.Tick = first + 1;
            for (int k = 0; k < count; k++) scene.Units[k].Heading = 0.7f;
            poses.Build(scene, null);
            uint[][] made = [.. new[] { withBacks, without }.Select(units =>
            {
                units.Update(poses, scene);
                units.Choose(view, null, 100000); // the near level of all
                GpuCommands commands = device.BeginFrame();
                units.Declare(commands.Pass("models").Color(picture, Vector4.Zero).Depth(depth).Reads(blocks).Reads(lights), fromSun: false).Begin();
                units.Draw(commands, new(commands.AddressOf(blocks), commands.AddressOf(lights)), fromSun: false, 1, default, 0);
                commands.EndPass();
                device.EndFrame();
                byte[] pixels = device.Read(picture);
                if (Environment.GetEnvironmentVariable("RTS_PICTURES") is { } folder) File.WriteAllBytes(Path.Combine(folder, $"faces-{first}-{units == without}.rgba"), pixels);
                return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(pixels).ToArray();
            })];
            for (int k = 0; k < count; k++)
            {
                int left = k % across * side / across, top = k / across * side / across, solid = 0, other = 0;
                for (int y = top; y < top + side / across; y++)
                    for (int x = left; x < left + side / across; x++)
                    {
                        uint a = made[0][y * side + x], b = made[1][y * side + x];
                        if (a != 0) solid++;
                        if (Enumerable.Range(0, 3).Any(c => Math.Abs((int)(a >> c * 8 & 255) - (int)(b >> c * 8 & 255)) > 16)) other++;
                    }
                if (solid < 20 || other > Math.Max(6, solid / 100)) wrong.Add($"{Db[first + k].Id} {other} of {solid}");
            }
        }
        device.Destroy(picture);
        device.Destroy(depth);
        device.Destroy(blocks);
        device.Destroy(lights);
        Assert.True(wrong.Count == 0, $"{wrong.Count} models:\n" + string.Join("\n", wrong));
    });
}
