using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(R4) The tables of poses on the card, tick after tick: half way between two ticks a shader reads each unit where it is, and what has no place
/// before (new, teleported, in the slot of a dead one) never on a way from there.</summary>
public class UnitTableOnCardTests
{
    static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
    static readonly int Tank = Db.IndexOf("uef_t1_tank");

    static SimSnapshot Tick(int tick, int slots, params (int Slot, int Gen, float X)[] units)
    {
        var s = new SimSnapshot { Tick = tick, SlotToView = new int[slots], Units = new UnitView[units.Length], Weapons = new WeaponView[units.Length * UnitStore.MaxWeapons], UnitCount = units.Length };
        Array.Fill(s.SlotToView, -1);
        for (int k = 0; k < units.Length; k++)
        {
            var (slot, gen, x) = units[k];
            s.Units[k] = new UnitView { Index = slot, Gen = gen, Bp = Tank, Pos = new Vector3(x, 0, slot), HealthFrac = 1, BuildFrac = 1 };
            s.SlotToView[slot] = k;
        }
        return s;
    }

    [Fact]
    public void NothingGlidesFromWhereItWasNot() => UnitGpu.Run(device =>
    {
        PipelineHandle pipeline = device.CreatePipeline(new GpuPipeline("check units") { Compute = UnitGpu.Shader("check-units.comp") });
        using var table = new UnitTable(device);
        using var poses = new PoseTable(Db, null, 0);
        long sent = 0;

        // Each unit's X half way through the tick.
        void Expect(string when, PoseTable from, SimSnapshot cur, SimSnapshot? prev, int tables, params (int Slot, float X)[] places)
        {
            from.Build(cur, prev);
            table.Update(from);
            table.Update(from); // a second frame of the same tick
            Assert.True((table.BytesSent - sent) == (long)tables * from.Now.Length * 64, $"{when}: {table.BytesSent - sent} bytes sent, not {tables} tables");
            sent = table.BytesSent;
            Vector4[] seen = Places(device, pipeline, table, from.Now.Length);
            foreach (var (slot, x) in places)
            {
                Assert.True(MathF.Abs(seen[slot].X - x) < 1e-3f && MathF.Abs(seen[slot].Z - slot) < 1e-3f, $"{when}, slot {slot}: {seen[slot]}, not {x}");
                Assert.Equal(Tank, (int)seen[slot].W);
            }
        }

        SimSnapshot t0 = Tick(0, 8, (1, 1, 10), (2, 1, 20), (3, 1, 30)), t1 = Tick(1, 8, (1, 1, 11), (2, 1, 90), (3, 2, 32), (6, 1, 60));
        Expect("first tick", poses, t0, null, 2, (1, 10), (2, 20), (3, 30));
        Expect("second tick", poses, t1, t0, 1, (1, 10.5f), (2, 90), (3, 32), (6, 60)); // moved, teleported, slot used again, new
        SimSnapshot t2 = Tick(2, 8, (1, 1, 12), (2, 1, 91), (3, 2, 33), (6, 1, 61));
        Expect("third tick", poses, t2, t1, 1, (1, 11.5f), (2, 90.5f), (3, 32.5f), (6, 60.5f));
        SimSnapshot t5 = Tick(5, 8, (1, 1, 15), (6, 1, 64)), t6 = Tick(6, 8, (1, 1, 16), (6, 1, 65));
        Expect("ticks were skipped", poses, t6, t5, 2, (1, 15.5f), (6, 64.5f));
        SimSnapshot t7 = Tick(7, 40, (1, 1, 17), (6, 1, 66), (33, 1, 5));
        Expect("more slots", poses, t7, t6, 2, (1, 16.5f), (6, 65.5f), (33, 5));
        Expect("and on", poses, Tick(8, 40, (1, 1, 18), (33, 1, 6)), t7, 1, (1, 17.5f), (33, 5.5f));

        // A loaded game: its own table, as long, which has written as often as it takes to look like the next tick.
        using var loaded = new PoseTable(Db, null, 0);
        SimSnapshot[] other = [.. Enumerable.Range(0, poses.Writes + 1).Select(t => Tick(t, 40, (1, 1, 100 + t)))];
        for (int t = 0; t < other.Length - 1; t++) loaded.Build(other[t], t == 0 ? null : other[t - 1]);
        Expect("a loaded game", loaded, other[^1], other[^2], 2, (1, 100 + other.Length - 1.5f));
        Assert.Equal(poses.Writes + 1, loaded.Writes);
        device.Destroy(pipeline);
    });

    [StructLayout(LayoutKind.Sequential)]
    record struct Corner(Vector4 Place, Vector4 Normal, Vector4 OnBone, Vector4 Skin);

    /// <summary>The place on the map of every slot at the middle of the tick, as a vertex shader gets it, and the model in W.</summary>
    static Vector4[] Places(GpuDevice device, PipelineHandle pipeline, UnitTable table, int slots)
    {
        Vector3 focus = new(40, 0, 4), camera = new(4, 30, 25);
        View view = View.Of(focus, camera, Vector3.UnitY, 0.9f, 1.6f, 0.2f, 0.5f);
        var models = new ModelRow[Db.Count]; // every kind 0: ground
        BufferHandle[] own = [UnitGpu.Filled<View>(device, "view", [view]), UnitGpu.Filled<ModelRow>(device, "models", models), UnitGpu.Filled<UnitVertex>(device, "vertices", new UnitVertex[slots]),
            UnitGpu.Filled<SkinVertex>(device, "skins", new SkinVertex[slots]), UnitGpu.Filled<BoneRow>(device, "bones", new BoneRow[slots]), UnitGpu.Filled<uint>(device, "entries", [.. Enumerable.Range(0, slots).Select(i => (uint)i)])];
        BufferHandle made = device.CreateBuffer("test", "made", slots * Marshal.SizeOf<Corner>());
        GpuCommands commands = device.BeginFrame();
        GpuPass pass = commands.Pass("places").Writes(made).Reads(table.Before).Reads(table.Now);
        foreach (BufferHandle buffer in own) pass = pass.Reads(buffer);
        pass.Begin();
        commands.SetPipeline(pipeline);
        ulong At(BufferHandle buffer) => commands.AddressOf(buffer);
        commands.Push(new UnitTableTests.CheckUnitsParameters(At(own[0]), At(table.Before), At(table.Now), At(table.Now), At(own[1]), At(own[2]), At(own[3]), At(own[4]), At(own[5]), At(made), 0));
        commands.Dispatch(slots);
        commands.EndPass();
        device.EndFrame();
        Vector4[] places = [.. MemoryMarshal.Cast<byte, Corner>(device.Read(made)).ToArray().Select(c => c.Place + new Vector4(focus + camera, 0))];
        foreach (BufferHandle buffer in own.Append(made)) device.Destroy(buffer);
        return places;
    }
}
