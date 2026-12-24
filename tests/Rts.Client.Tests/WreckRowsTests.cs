using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Gpu.Tests;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(VK7) The rows of the wrecks, without the card: what they hold, what is sent, who is seen; and the shader's rule of how a wreck lies.</summary>
[Collection("HotkeyTable")] // CpuDevice, like PropRowsTests
public class WreckRowsTests
{
    private const int Side = 256;
    private const float Water = 8;
    private static readonly BlueprintDb Db = ShieldsDrawTests.Db;
    private static readonly ModelRow[] Models = MadeModels();
    private readonly Random _random = new(11);
    private readonly SnapshotMirror _mirror = new();
    private readonly Dictionary<int, PropView> _world = new();
    private long _seq;
    private int _next = 1;

    private static ModelRow[] MadeModels()
    {
        var models = new ModelRow[MeshPool.CountOf(Db)];
        for (int m = 0; m < models.Length; m++)
        {
            models[m] = new ModelRow { Middle = new(0, 1, 0), Radius = 1.5f + m % 4, MinY = 0, MaxY = 1 + m % 5, LevelCount = 1 };
            for (int p = 0; p < ModelRow.MaxPivots; p++) models[m].Pivots[p] = new Vector4(p * 0.4f - 1, 0.6f + p * 0.1f, m % 3 * 0.5f, 0);
        }
        return models;
    }

    private static WreckRows Made() => new(Db, model => ref Models[model], Side, Side, Water);

    private PropView New(PropKind kind = PropKind.Wreck) => new()
    {
        Id = _next++, Bp = kind != PropKind.Wreck || _random.Next(8) == 0 ? -1 : _random.Next(Db.Count), Kind = kind, Heading = _random.NextSingle() * 6, Radius = 0.4f + _random.NextSingle() * 2,
        Pos = new Vector3(_random.NextSingle() * Side, _random.NextSingle() * 16, _random.NextSingle() * Side), Mass = 10, MassMax = 10,
    };

    private void Send(IEnumerable<PropView>? changed = null, IEnumerable<int>? removed = null, int view = 0)
    {
        PropView[] props = [.. changed ?? _world.Values];
        int[] gone = [.. removed ?? []];
        Assert.True(_mirror.Apply(new SimSnapshot { PropsFull = changed == null, FogFull = true, ViewArmy = view, PropBaseSeq = _seq, StreamSeq = ++_seq, Props = props, PropCount = props.Length, PropRemoved = gone, PropRemovedCount = gone.Length }));
    }

    private void Fill(int count)
    {
        for (int i = 0; i < count; i++) { PropView p = New(i % 4 == 0 ? PropKind.Tree : PropKind.Wreck); _world[p.Id] = p; }
        Send();
    }

    private static int Copy(WreckRows rows, ref WreckRow[] card)
    {
        if (card.Length < rows.Room) Array.Resize(ref card, rows.Room);
        foreach (int row in rows.Changed) card[row] = rows.Rows[row];
        return rows.Changed.Count;
    }

    private static uint[] Listed(WreckRows rows, params Vector4[] planes)
    {
        var into = new UnitDraws();
        rows.Choose(default(View), planes, 1000, 0, far: false, into);
        return into.Found.ToArray();
    }

    [Fact]
    public void AfterRandomChangesTheRowsAreThoseMadeAnew()
    {
        var rows = Made();
        var gl = new WreckFogMemory(); // what OpenGL draws: who the player knows, in the state last seen
        WreckRow[] card = [];
        var born = new Dictionary<int, int>();
        Fill(300);
        for (int round = 0; round < 200; round++)
        {
            int tick = 10 + round;
            if (round > 0)
            {
                var changed = new Dictionary<int, PropView>();
                int[] ids = [.. _world.Keys];
                for (int k = _random.Next(6); k > 0; k--) { PropView p = _world[ids[_random.Next(ids.Length)]]; p.Mass *= 0.7f; changed[p.Id] = p; }
                for (int k = _random.Next(5); k > 0; k--) { PropView p = New((PropKind)_random.Next(3)); changed[p.Id] = p; born[p.Id] = tick; }
                int[] removed = [.. Enumerable.Range(0, _random.Next(4)).Select(_ => ids[_random.Next(ids.Length)]).Distinct().Where(id => !changed.ContainsKey(id))];
                foreach (var (id, p) in changed) _world[id] = p;
                foreach (int id in removed) _world.Remove(id);
                if (round % 50 == 49) Send();
                else Send(changed.Values, removed);
                if (round % 20 == 19) { PropView p = New(); (_world[p.Id], born[p.Id]) = (p, tick); Send([p]); } // two at once: the first is missed
                if (round % 7 == 6) Send([]); // the second without a prop
            }
            rows.Follow(_mirror, tick);
            gl.Update(_mirror);
            Copy(rows, ref card);
            rows.Settle(tick, 0, null);

            var anew = Made();
            anew.Follow(_mirror, tick);
            anew.Settle(tick, 0, null);
            Assert.Equal((gl.Wrecks.Length, gl.Wrecks.Length), (rows.Count, anew.Count));
            foreach (PropView p in gl.Wrecks)
            {
                WreckRow row = card[rows.RowOf(p.Id)];
                Assert.Equal(born.GetValueOrDefault(p.Id, WreckRow.LongAgo), row.Born);
                Assert.Equal(anew.Rows[anew.RowOf(p.Id)], row with { Born = WreckRow.LongAgo });
            }
            // The cells hold each of them once; of those made anew the ships have long sunk.
            uint[] all = Listed(rows);
            Assert.Equal(gl.Wrecks.ToArray().Select(p => rows.RowOf(p.Id)).Where(row => !rows.IsHidden(row)).Order(), all.Select(entry => (int)(entry & 0xffffff)).Order());
            Assert.Equal(gl.Wrecks.ToArray().Count(p => !anew.Rows[anew.RowOf(p.Id)].Is(WreckRow.Deep)), Listed(anew).Length);
        }
    }

    [Fact]
    public void OnlyWhatChangedIsSent()
    {
        var rows = Made();
        WreckRow[] card = [];
        Fill(1000);
        rows.Follow(_mirror, 5);
        Assert.Equal(750, Copy(rows, ref card));
        rows.Follow(_mirror, 6);
        Assert.Empty(rows.Changed);
        Send(); // all again, nothing new
        rows.Follow(_mirror, 7);
        Assert.Empty(rows.Changed);
        PropView half = _world.Values.First(p => p.Kind == PropKind.Wreck) with { Mass = 5 }, tree = _world.Values.First(p => p.Kind == PropKind.Tree) with { Mass = 5 };
        Send([half, tree]);
        rows.Follow(_mirror, 8);
        int row = Assert.Single(rows.Changed);
        Assert.Equal((rows.RowOf(half.Id), 0.5f, WreckRow.LongAgo), (row, rows.Rows[row].Left, rows.Rows[row].Born));
        Send([], [half.Id]);
        rows.Follow(_mirror, 9);
        Assert.Empty(rows.Changed); // no cell names it any more
        PropView next = New();
        Send([next]);
        rows.Follow(_mirror, 10);
        Assert.Equal((row, 10), (Assert.Single(rows.Changed), rows.Rows[rows.RowOf(next.Id)].Born)); // in the free place
    }

    /// <summary>Fresh only is what appears while one looks: not what a loaded game or a jump of a replay brings, nor the next game's.</summary>
    [Fact]
    public void AWreckIsFreshOnlyWhenItAppears()
    {
        var rows = Made();
        PropView ship = New() with { Bp = 0, Pos = new(50, 0, 50) }, old = New() with { Pos = new(20, 12, 20) };
        _world[old.Id] = old;
        Send();
        rows.Follow(_mirror, 1000); // a loaded game
        rows.Settle(1000, 0, null);
        Assert.Empty(rows.Young);
        Assert.Equal(0, rows.Rows[rows.RowOf(old.Id)].At(1000, 0).Ember);
        _world[ship.Id] = ship;
        Send([ship]);
        rows.Follow(_mirror, 1001);
        rows.Settle(1001, 0.5f, null);
        int row = Assert.Single(rows.Young);
        Assert.True(rows.Rows[row].Is(WreckRow.Deep) && rows.Rows[row].At(1001, 0.5f) is { Ember: > 0.9f, Sunk: < 0.02f, Visible: 1 });
        Assert.Equal(2, Listed(rows).Length);
        rows.Follow(_mirror, 1145);
        rows.Settle(1145, 0, null);
        Assert.True(rows.IsHidden(row)); // sunk
        Assert.Equal(rows.RowOf(old.Id), (int)Assert.Single(Listed(rows)));
        rows.Settle(1400, 0, null);
        Assert.Empty(rows.Young);
        Send([ship with { Mass = 3 }]); // reclaimed on the ground of the sea: it does not come up again
        rows.Follow(_mirror, 1401);
        rows.Settle(1401, 0, null);
        Assert.True(rows.IsHidden(row) && rows.Young.Count == 0);

        Send([], [ship.Id]);
        Send(); // a replay jumps back to before the ship was lost, and it is lost again
        _world.Remove(ship.Id);
        Send();
        rows.Follow(_mirror, 900);
        Assert.Equal(-1, rows.RowOf(ship.Id));
        Send([ship]);
        rows.Follow(_mirror, 1001 - 90);
        rows.Settle(1001 - 90, 0, null);
        Assert.Equal(911, rows.Rows[Assert.Single(rows.Young)].Born);
        _world[ship.Id] = ship;
        Send();
        rows.Follow(_mirror, 905); // back again, to where it already lies
        rows.Settle(905, 0, null);
        Assert.Empty(rows.Young);

        var second = new SnapshotMirror(); // the next game
        PropView other = New() with { Pos = new(100, 12, 100) };
        Assert.True(second.Apply(new SimSnapshot { PropsFull = true, FogFull = true, StreamSeq = 1, Props = [other], PropCount = 1, PropRemoved = [] }));
        rows.Follow(second, 906);
        rows.Settle(906, 0, null);
        Assert.Equal((1, -1, 0), (rows.Count, rows.RowOf(old.Id), rows.Young.Count));
        Assert.Equal(rows.RowOf(other.Id), (int)Assert.Single(Listed(rows)));
    }

    /// <summary>The player shown changes, or everything is revealed: what the new eyes know already lay there. What comes after is fresh again.</summary>
    [Theory, InlineData(1), InlineData(-1)]
    public void OtherEyesMakeNoOldWreckNew(int view)
    {
        var rows = Made();
        PropView mine = New() with { Bp = 0, Pos = new(50, 0, 50) }, theirs = New() with { Bp = 0, Pos = new(90, 0, 90) }, next = New() with { Pos = new(20, 12, 20) };
        _world[mine.Id] = mine;
        Send();
        rows.Follow(_mirror, 1000);
        rows.Settle(1000, 0, null);
        _world[theirs.Id] = theirs;
        Send(view: view);
        rows.Follow(_mirror, 1001);
        rows.Settle(1001, 0, null);
        Assert.Empty(rows.Young);
        Assert.True(rows.IsHidden(rows.RowOf(theirs.Id)), "it sinks again");
        Assert.Equal(0, rows.Rows[rows.RowOf(theirs.Id)].At(1001, 0).Ember);
        Send([next], view: view);
        rows.Follow(_mirror, 1002);
        rows.Settle(1002, 0, null);
        Assert.Equal(rows.RowOf(next.Id), Assert.Single(rows.Young));
    }

    /// <summary>A replay jumps back to a moment when the ship was already sinking: it sinks, from where it was.</summary>
    [Fact]
    public void AJumpBackShowsTheShipThatSinks()
    {
        var rows = Made();
        PropView ship = New() with { Bp = 0, Pos = new(50, 0, 50) };
        Send();
        rows.Follow(_mirror, 1000);
        Send([ship]);
        rows.Follow(_mirror, 1001);
        rows.Settle(1001, 0, null);
        rows.Follow(_mirror, 1400);
        rows.Settle(1400, 0, null);
        Assert.True(rows.IsHidden(rows.RowOf(ship.Id)) && rows.Young.Count == 0);
        _world[ship.Id] = ship;
        Send();
        rows.Follow(_mirror, 1010);
        rows.Settle(1010, 0, null);
        Assert.Equal(1001, rows.Rows[Assert.Single(rows.Young)].Born);
        Assert.False(rows.IsHidden(rows.RowOf(ship.Id)), "the ship is hidden");
    }

    /// <summary>A few wrecks all light the ground; of many the same number does, none of them jumps when one more burns, and the frame keeps room for other lights.</summary>
    [Fact]
    public void ManyEmbersShareTheLights()
    {
        for (int glowing = 1; glowing <= 2000; glowing++)
        {
            int lit = 0;
            for (int i = 0; i < glowing; i++)
            {
                float random = (i + 0.5f) / glowing, share = SceneWrecks.LightShare(glowing, random);
                if (share > 0) lit++;
                Assert.InRange(share - SceneWrecks.LightShare(glowing + 1, random), 0, 0.06f);
            }
            Assert.InRange(lit, Math.Min(glowing, SceneWrecks.MostLights), LightGrid.MaxLights / 2);
        }
    }

    [Fact]
    public void ADeathSequenceHidesTheWreckOfItsUnit()
    {
        var rows = Made();
        Send();
        rows.Follow(_mirror, 1);
        PropView wreck = New() with { Pos = new(30, 12, 30), Bp = 3 };
        Send([wreck]);
        rows.Follow(_mirror, 2);
        Assert.Empty(Listed(rows)); // nobody has been asked yet: the sequence begins after the snapshot is taken over
        var asked = new List<(int, int, Vector3)>();
        uint Entry(float shown, int tick)
        {
            rows.Settle(tick, 0, (id, bp, place) => { asked.Add((id, bp, place)); return shown; });
            return Listed(rows) is [var one] ? one >> 24 : 1000;
        }
        Assert.Equal((1000u, 191u, 0u), (Entry(0, 2), Entry(0.25f, 10), Entry(1, 20)));
        Assert.All(asked, a => Assert.Equal((wreck.Id, 3, wreck.Pos), a));
        Assert.Equal(3, asked.Count);
        Assert.Equal(0u, Entry(0, 2 + (int)(DeathAnim.MaxDuration * 10) + 1)); // no sequence lasts so long: nobody is asked
        Assert.Equal(3, asked.Count);
    }

    /// <summary>Beside a plane: each wreck by itself, not only its cell.</summary>
    [Fact]
    public void WhatLiesBesideTheViewIsNotInTheList()
    {
        var rows = Made();
        Fill(2000);
        rows.Follow(_mirror, 1);
        rows.Settle(1, 0, null);
        View view = default;
        var plane = new Vector4(Vector3.Normalize(new Vector3(1, 0, 0.4f)), 0);
        plane.W = -Vector3.Dot(plane.AsVector3(), new Vector3(128, 0, 128));
        var seen = Listed(rows, plane).Select(entry => (int)entry).ToHashSet();
        int inside = 0, outside = 0;
        foreach (PropView p in _world.Values)
        {
            if (p.Kind != PropKind.Wreck || rows.IsHidden(rows.RowOf(p.Id))) continue;
            float far = Vector4.Dot(plane, new Vector4(view.FromCamera(p.Pos), 1));
            if (far > 0) { inside++; Assert.Contains(rows.RowOf(p.Id), seen); }
            else if (far < -20) { outside++; Assert.DoesNotContain(rows.RowOf(p.Id), seen); } // the largest reaches 10
        }
        Assert.True(inside > 300 && outside > 300);
    }

    [StructLayout(LayoutKind.Sequential)] private record struct CheckWrecksParameters(ulong View, ulong Rows, ulong Models, ulong Corners, ulong Results, int Tick, float Part, float Water);
    [StructLayout(LayoutKind.Sequential)] private record struct WreckResult(Vector4 Place, Vector4 Normal, Vector4 Pose);

    /// <summary>The matrices of OpenGL's wrecks (PropRenderer.cs), beside wrecks.glsl: units of all kinds and rubble, body and turret, whole and reclaimed, afloat, sinking and sunk.</summary>
    [Fact]
    public void AWreckLiesTheSameInTheShader() => CpuDevice.Run(device =>
    {
        const int now = 90_000;
        const float part = 0.375f;
        int[] ages = [0, 7, 30, 80, 139, 219, 230, 5000];
        var (rows, corners, normals) = (new WreckRow[640], new UnitVertex[640], new Vector3[640]);
        int blown = 0, twisted = 0, sinking = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            PropView p = New() with { Mass = i % 3 * 5 };
            UnitBlueprint? bp = p.Bp < 0 ? null : Db[p.Bp];
            ref ModelRow model = ref Models[bp == null ? MeshPool.RubbleOf(Db) : p.Bp];
            rows[i] = WreckRow.Of(p, bp, bp == null ? MeshPool.RubbleOf(Db) : p.Bp, model.MaxY - model.MinY, Water, i % 9 == 8 ? WreckRow.LongAgo : now - ages[i % 8]);
            normals[i] = Vector3.Normalize(new Vector3(_random.NextSingle() - 0.5f, _random.NextSingle() - 0.5f, _random.NextSingle() - 0.5f));
            corners[i] = new UnitVertex { Position = new(_random.NextSingle() * 3 - 1, _random.NextSingle() * 2, _random.NextSingle() * 3 - 1), Normal = UnitVertex.PackedNormal(normals[i]), BoneAndPivot = i % 2 == 0 ? 0 : UnitVertex.TurretBone | (uint)(i % 6) << 16 };
        }
        var camera = new Vector3(100, 40, 90);
        using Stream code = typeof(WreckRowsTests).Assembly.GetManifestResourceStream("check-wrecks.comp.spv")!;
        byte[] bytes = new byte[code.Length];
        code.ReadExactly(bytes);
        PipelineHandle pipeline = device.CreatePipeline(new GpuPipeline("check wrecks") { Compute = new GpuShader("check-wrecks.comp", bytes) });
        BufferHandle Buffer<T>(string name, params T[] from) where T : unmanaged
        {
            BufferHandle made = device.CreateBuffer("test", name, (long)from.Length * Unsafe.SizeOf<T>());
            device.Upload<T>(made, 0, from);
            return made;
        }
        BufferHandle view = Buffer("view", View.Of(Vector3.Zero, camera, Vector3.UnitY, 0.8f, 1.6f, 0.5f, 0)), input = Buffer("rows", rows), models = Buffer("models", Models), points = Buffer("corners", corners);
        BufferHandle output = device.CreateBuffer("test", "results", rows.Length * Unsafe.SizeOf<WreckResult>());
        GpuCommands commands = device.BeginFrame();
        commands.Pass("check wrecks").Reads(view).Reads(input).Reads(models).Reads(points).Writes(output).Begin();
        commands.SetPipeline(pipeline);
        commands.Push(new CheckWrecksParameters(commands.AddressOf(view), commands.AddressOf(input), commands.AddressOf(models), commands.AddressOf(points), commands.AddressOf(output), now, part, Water));
        commands.Dispatch(rows.Length);
        commands.EndPass();
        device.EndFrame();
        WreckResult[] results = MemoryMarshal.Cast<byte, WreckResult>(device.Read(output)).ToArray();
        foreach (BufferHandle buffer in (BufferHandle[])[view, input, models, points, output]) device.Destroy(buffer);
        device.Destroy(pipeline);

        for (int i = 0; i < rows.Length; i++)
        {
            WreckRow row = rows[i];
            var (ember, sunk, visible) = row.At(now, part);
            Assert.True(Vector3.Distance(new Vector3(ember, sunk, visible), results[i].Pose.AsVector3()) < 1e-4f, $"{row}: {ember} {sunk} {visible} by the rule, {results[i].Pose} in the shader");
            float r1 = row.Random1, r2 = row.Random2, r3 = (row.Random34 & 0xffff) / 65535f, r4 = (row.Random34 >> 16) / 65535f, h = row.Height;
            bool structure = row.Is(WreckRow.Structure), air = row.Is(WreckRow.Air), rubble = row.Is(WreckRow.Rubble);
            float lean = structure ? 0.05f : air ? 0.45f : 0.3f, pitch = (r1 - 0.5f) * lean, roll = (r2 - 0.5f) * lean * (air ? 1.6f : 1), scale = rubble ? MathF.Max(0.6f, row.Radius) : 1;
            float y = row.Place.Y - (structure ? 0.06f : air ? 0.22f : 0.12f) * h - (1 - row.Left) * 0.45f * h;
            if (row.Is(WreckRow.Deep))
            {
                float start = row.Is(WreckRow.Sub) ? Water - 1.5f : Water - h * 0.12f, gone = sunk * sunk * (3 - 2 * sunk);
                y = start + (MathF.Max(row.Place.Y - h * 0.2f, start - h - 2.5f) - start) * gone;
                pitch += (r3 < 0.5f ? -1 : 1) * (structure ? 0.1f : 0.5f) * gone;
                if (sunk is > 0 and < 1) sinking++;
            }
            Matrix4x4 place = Matrix4x4.CreateScale(scale, (structure ? 0.78f : air ? 0.85f : 0.92f) * scale, scale) * Matrix4x4.CreateRotationX(pitch) * Matrix4x4.CreateRotationZ(roll)
                * Matrix4x4.CreateRotationY(MathF.PI / 2 - row.Heading - (structure ? 0 : (r3 - 0.5f) * 0.4f)) * Matrix4x4.CreateTranslation(row.Place.X, y, row.Place.Z);
            if (i % 2 == 1)
            {
                Vector3 pivot = Models[row.Number].Pivots[i % 6].AsVector3();
                bool off = !structure && r4 < 0.3f;
                if (off) blown++; else twisted++;
                place = Matrix4x4.CreateRotationY((r3 * 2 - 1) * MathF.PI) * (off
                    ? Matrix4x4.CreateRotationZ(r1 < 0.5f ? 0.5f : -0.5f) * Matrix4x4.CreateTranslation(new Vector3(pivot.X, pivot.Y * 0.25f, pivot.Z) + new Vector3(r1 < 0.5f ? -1 : 1, 0, r2 - 0.5f) * (Models[row.Number].Radius * 0.55f))
                    : Matrix4x4.CreateRotationX((r2 - 0.5f) * 0.25f) * Matrix4x4.CreateTranslation(pivot)) * place;
            }
            Assert.True(Matrix4x4.Invert(place, out Matrix4x4 back));
            Vector3 at = Vector3.Transform(corners[i].Position, place) - camera, normal = Vector3.Normalize(Vector3.TransformNormal(normals[i], Matrix4x4.Transpose(back)));
            Assert.True(Vector3.Distance(at, results[i].Place.AsVector3()) < 2e-3f, $"{i} {row}: {at} by the matrices, {results[i].Place} in the shader");
            Assert.True(Vector3.Distance(normal, results[i].Normal.AsVector3()) < 5e-3f, $"{i} {row}: normal {normal} by the matrices, {results[i].Normal} in the shader");
        }
        Assert.True(blown > 30 && twisted > 100 && sinking > 50, $"{blown} blown off, {twisted} twisted, {sinking} sinking");
    });
}
