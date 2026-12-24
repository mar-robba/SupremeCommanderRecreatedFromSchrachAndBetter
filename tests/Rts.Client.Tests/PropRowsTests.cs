using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Gpu.Tests;
using Rts.Platform;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(VK7) The rows of trees and rocks, without the card: what they hold, what changes, what a camera sees.</summary>
[Collection("HotkeyTable")] // FrameView.Current is of the whole process
public class PropRowsTests
{
    private const int Side = 256;
    private readonly Random _random = new(7);
    private readonly SnapshotMirror _mirror = new();
    private readonly Dictionary<int, PropView> _world = new();
    private long _seq;
    private int _next = 1;

    private PropView New(PropKind kind) => new()
    {
        Id = _next++, Bp = -1, Kind = kind, Variant = (byte)_random.Next(4), Pos = new Vector3(_random.NextSingle() * Side, _random.NextSingle() * 20, _random.NextSingle() * Side),
        Heading = _random.NextSingle() * 6, Radius = 0.3f + _random.NextSingle(), Mass = 10, MassMax = 10,
    };

    private void Send(IEnumerable<PropView>? changed = null, IEnumerable<int>? removed = null)
    {
        PropView[] props = [.. changed ?? _world.Values];
        int[] gone = [.. removed ?? []];
        var s = new SimSnapshot { PropsFull = changed == null, FogFull = true, PropBaseSeq = _seq, StreamSeq = ++_seq, Props = props, PropCount = props.Length, PropRemoved = gone, PropRemovedCount = gone.Length };
        Assert.True(_mirror.Apply(s));
    }

    private void Fill(int count)
    {
        for (int i = 0; i < count; i++)
        {
            PropView p = New(i % 10 == 0 ? PropKind.Wreck : i % 3 == 0 ? PropKind.Rock : PropKind.Tree);
            _world[p.Id] = p;
        }
        Send();
    }

    /// <summary>What the card holds: written only with the runs that the rows report.</summary>
    private static int Copy(PropRows rows, ref PropRow[] card)
    {
        if (card.Length < rows.Room) Array.Resize(ref card, rows.Room);
        foreach (var (first, count) in rows.Changed) rows.Rows.Slice(first, count).CopyTo(card.AsSpan(first));
        return rows.Changed.Sum(run => run.Count);
    }

    private static List<(int Cell, int Mesh, int Id, PropRow Row)> Held(PropRows rows, PropRow[] card)
    {
        var all = new List<(int, int, int, PropRow)>();
        for (int cell = 0; cell < rows.Cells; cell++)
        for (int mesh = 0; mesh < PropRows.Meshes; mesh++)
            foreach (uint row in rows.Held(cell, mesh)) all.Add((cell, mesh, rows.IdOf((int)row), card[row]));
        return [.. all.OrderBy(p => p.Item3)];
    }

    private void SameAsNew(PropRows rows, PropRow[] card)
    {
        var made = new PropRows(Side, Side);
        PropRow[] fresh = [];
        made.Follow(_mirror);
        Copy(made, ref fresh);
        Assert.Equal(_world.Values.Count(p => p.Kind != PropKind.Wreck), rows.Count);
        Assert.Equal(Held(made, fresh), Held(rows, card));
    }

    [Fact]
    public void AfterRandomChangesTheRowsAreThoseMadeAnew()
    {
        var rows = new PropRows(Side, Side);
        PropRow[] card = [];
        Fill(700); // more than the first room
        rows.Follow(_mirror);
        Copy(rows, ref card);
        SameAsNew(rows, card);
        for (int round = 0; round < 200; round++)
        {
            var changed = new Dictionary<int, PropView>();
            int[] ids = [.. _world.Keys];
            for (int k = _random.Next(6); k > 0; k--)
            {
                PropView p = _world[ids[_random.Next(ids.Length)]];
                if (_random.Next(2) == 0) p.Mass *= 0.7f;
                else (p.Flags, p.FallTick, p.BurnEnd) = ((PropFlags)_random.Next(8), _random.Next(3) * round, _random.Next(3) * round);
                changed[p.Id] = p;
            }
            for (int k = _random.Next(4); k > 0; k--) { PropView p = New((PropKind)_random.Next(3)); changed[p.Id] = p; }
            int[] removed = [.. Enumerable.Range(0, _random.Next(4)).Select(_ => ids[_random.Next(ids.Length)]).Distinct().Where(id => !changed.ContainsKey(id))];
            foreach (var (id, p) in changed) _world[id] = p;
            foreach (int id in removed) _world.Remove(id);
            if (round % 50 == 49) Send(); // a full snapshot in the middle
            else Send(changed.Values, removed);
            if (round % 20 == 19) { var (id, p) = _world.First(); p.Mass *= 0.5f; _world[id] = p; Send([p]); } // two at once: the first is missed
            if (round % 7 == 6) Send([]); // two at once, the second without a prop: the first still counts, also a full one
            rows.Follow(_mirror);
            Copy(rows, ref card);
            SameAsNew(rows, card);
        }
    }

    [Fact]
    public void OnlyWhatChangedIsSentAlsoAfterAFullSnapshot()
    {
        var rows = new PropRows(Side, Side);
        PropRow[] card = [];
        Fill(1000);
        rows.Follow(_mirror);
        Assert.Equal(900, Copy(rows, ref card));
        rows.Follow(_mirror);
        Assert.Empty(rows.Changed);
        Send(); // all again, nothing new
        rows.Follow(_mirror);
        Assert.Empty(rows.Changed);
        PropView burning = _world.Values.First(p => p.Kind == PropKind.Tree) with { Flags = PropFlags.Burning, BurnEnd = 200 }, wreck = _world.Values.First(p => p.Kind == PropKind.Wreck) with { Mass = 1 };
        Send([burning, wreck]);
        rows.Follow(_mirror);
        Assert.Equal(1, Copy(rows, ref card));
        int gone = _world.Values.First(p => p.Kind == PropKind.Rock).Id, row = rows.RowOf(gone);
        Send([], [gone]);
        rows.Follow(_mirror);
        Assert.Empty(rows.Changed); // no cell names it any more
        PropView next = New(PropKind.Tree);
        Send([next]);
        rows.Follow(_mirror);
        Assert.Equal((row, (row, 1)), (rows.RowOf(next.Id), Assert.Single(rows.Changed)));
    }

    [Fact]
    public void AReplayThatJumpsBackBurnsAgain()
    {
        var rows = new PropRows(Side, Side);
        PropView tree = New(PropKind.Tree) with { Flags = PropFlags.Burning, BurnEnd = 250 };
        _world[tree.Id] = tree;
        Send();
        rows.Follow(_mirror);
        Assert.Single(rows.Burning(120));
        Assert.Single(rows.Burning(300)); // embers
        Assert.Empty(rows.Burning(500));
        Send();
        rows.Follow(_mirror);
        Assert.Empty(rows.Changed);
        Assert.Single(rows.Burning(120));
        Send([], [tree.Id]);
        rows.Follow(_mirror);
        Assert.Empty(rows.Burning(120));
    }

    [Fact]
    public void ATreeFallsBurnsAndStaysLying()
    {
        PropView tree = New(PropKind.Tree) with { Flags = PropFlags.Fallen, FallTick = 100, StateTick = 100, FallHeading = 1 };
        Vector3 Top(PropView p, int tick, float part) => Vector3.Transform(new Vector3(0, 2, 0), PropRow.Of(p).At(tick, part).Model) - p.Pos;
        Assert.Equal(1, PropRow.Of(tree).At(99, 0.9f).Upright);
        Assert.InRange(PropRow.Of(tree).At(106, 0.5f).Upright, 0.49f, 0.51f);
        Vector3 lying = Top(tree, 200, 0);
        Assert.InRange(MathF.Atan2(lying.Z, lying.X), 0.99f, 1.01f); // towards FallHeading
        Assert.True(lying.Y < 0.2f * new Vector2(lying.X, lying.Z).Length());
        PropView later = tree with { Flags = PropFlags.Fallen | PropFlags.Burning, StateTick = 300, BurnEnd = 450 };
        Assert.Equal(lying, Top(later, 301, 0));
        Assert.Equal((0f, 0f), (PropRow.Of(later).At(299, 0).Glow, PropRow.Of(later).At(299, 0).Charred));
        Assert.True(PropRow.Of(later).At(340, 0).Glow > 0.9f);
        var burnt = PropRow.Of(later with { Flags = PropFlags.Fallen | PropFlags.Burnt, StateTick = 450 });
        Assert.Equal(PropRow.Of(later), burnt); // a function of the time: nothing to send when the fire ends
        Assert.InRange(burnt.At(450, 0).Glow, 0.21f, 0.23f);
        Assert.Equal((0f, 1f), (burnt.At(700, 0).Glow, burnt.At(700, 0).Charred));
        var old = PropRow.Of(tree with { FallTick = 0, Flags = PropFlags.Fallen | PropFlags.Burnt, BurnEnd = 0 }).At(5, 0);
        Assert.Equal((0f, 0f, 1f), (old.Upright, old.Glow, old.Charred));
    }

    /// <summary>More than 64 runs are sent as one, from the first changed row to the last.</summary>
    [Theory]
    [InlineData(64, 64)]
    [InlineData(65, 1)]
    public void AFireOverScatteredTreesIsSentInOnePiece(int trees, int runs)
    {
        for (int i = 0; i < 400; i++) { PropView p = New(PropKind.Tree); _world[p.Id] = p; }
        var rows = new PropRows(Side, Side);
        PropRow[] card = [];
        Send();
        rows.Follow(_mirror);
        Copy(rows, ref card);
        Send(_world.Values.OrderBy(p => p.Id).Where((_, i) => i % 3 == 1).Take(trees).Select(p => p with { Flags = PropFlags.Burning, BurnEnd = 200 }).ToArray());
        rows.Follow(_mirror);
        Assert.Equal(runs, rows.Changed.Count);
        Assert.Equal(runs == 1 ? 3 * (trees - 1) + 1 : trees, Copy(rows, ref card));
        SameAsNew(rows, card);
    }

    /// <summary>What a camera gets = every prop whose cell it sees, near or far by the middle of the cell, also after a cell lost all it had.</summary>
    [Fact]
    public void TheListIsThatOfASlowLoopOverEveryProp()
    {
        const float cell = PropRows.Cell;
        Fill(3000);
        var rows = new PropRows(Side, Side);
        Send();
        rows.Follow(_mirror);
        static int CellOf(PropView p) => (int)(p.Pos.Z / cell) * (int)(Side / cell) + (int)(p.Pos.X / cell);
        int emptied = CellOf(_world.Values.First(p => p.Pos is { X: > 100 and < 150, Z: > 100 and < 150 }));
        int[] gone = [.. _world.Values.Where(p => CellOf(p) == emptied).Select(p => p.Id)];
        var before = _world.Values.ToArray(); // the bounds of a cell never shrink
        foreach (int id in gone) _world.Remove(id);
        Send([], gone);
        rows.Follow(_mirror);
        uint[] list = [];
        var groups = new (int First, int Count)[16];
        int near = 0, far = 0, hidden = 0;
        foreach (var (from, to) in new[] { (new Vector3(128, 60, 170), new Vector3(128, 0, 110)), (new Vector3(20, 40, 20), new Vector3(200, 0, 200)), (new Vector3(128, 400, 129), new Vector3(128, 0, 128)), (new Vector3(-50, 30, -50), new Vector3(-90, 0, -90)) })
        {
            FrameView view = FrameView.Of(new Camera3 { Position = from, Target = to, Up = Vector3.UnitY, FovY = 45 }, 0.5f, 5000, 1280, 720);
            var expected = new List<(int Group, int Id)>();
            foreach (var held in before.Where(p => p.Kind != PropKind.Wreck).GroupBy(CellOf))
            {
                float low = held.Min(p => PropRow.Of(p).Place.Y), top = held.Max(p => PropRow.Of(p).Place.Y + 3.2f * PropRow.Of(p).Scale), half = (top - low) / 2;
                var middle = new Vector3((held.Key % (int)(Side / cell) + 0.5f) * cell, low + half, (held.Key / (int)(Side / cell) + 0.5f) * cell);
                if (!view.SphereVisible(middle, MathF.Sqrt(cell * cell / 2 + half * half) + 2)) { hidden++; continue; }
                bool distant = Vector3.Distance(from, middle) > PropRenderer.NatureFarDistance;
                expected.AddRange(held.Where(p => _world.ContainsKey(p.Id)).Select(p => ((int)PropRow.Of(p).Mesh + (distant ? 8 : 0), p.Id)));
            }
            int count = rows.Choose(view, ref list, groups);
            var got = new List<(int, int)>();
            for (int g = 0; g < 16; g++)
                foreach (uint row in list.AsSpan(groups[g].First, groups[g].Count)) got.Add((g, rows.IdOf((int)row)));
            Assert.Equal(count, got.Count);
            Assert.Equal(expected.Order(), got.Order());
            (near, far) = (near + got.Count(x => x.Item1 < 8), far + got.Count(x => x.Item1 >= 8));
        }
        Assert.True(near > 0 && far > 0 && hidden > 0, $"{near} near, {far} far, {hidden} cells hidden: the cameras prove nothing");
    }

    [StructLayout(LayoutKind.Sequential)] private record struct CheckPropsParameters(ulong View, ulong Rows, ulong Results, int Tick, float Part, Vector4 Point);
    [StructLayout(LayoutKind.Sequential)] private record struct PropResult(Vector4 Place, Vector4 Normal, Vector4 Pose);

    /// <summary>The rule of <see cref="PropRow.At"/> in props.glsl: trees that stand, fall, lie, burn, glow, burn after they fell, and rocks.</summary>
    [Fact]
    public void ATreeStandsFallsAndBurnsTheSameInTheShader() => CpuDevice.Run(device =>
    {
        const int now = 90_000;
        const float part = 0.375f;
        var made = new List<PropRow>();
        int[] falls = [PropRow.Never, PropRow.LongAgo, now, now - 5, now - 12, now - 13, now - 40], fires = [PropRow.Never, PropRow.LongAgo, now + 150, now + 130, now + 30, now + 3, now, now - 60, now - 149, now - 400];
        foreach (int fall in falls)
        foreach (int fire in fires)
            made.Add(PropRow.Of(New(PropKind.Tree)) with { FallTick = fall, BurnEnd = fire, FallHeading = _random.NextSingle() * 6 });
        for (int i = 0; i < 20; i++) made.Add(PropRow.Of(New(PropKind.Rock)));
        PropRow[] rows = [.. made];
        var point = new Vector3(0.4f, 1.7f, -0.3f);
        var camera = new Vector3(100, 40, 90);
        PropResult[] results = new PropResult[rows.Length];

        using Stream code = typeof(PropRowsTests).Assembly.GetManifestResourceStream("check-props.comp.spv")!;
        byte[] bytes = new byte[code.Length];
        code.ReadExactly(bytes);
        PipelineHandle pipeline = device.CreatePipeline(new GpuPipeline("check props") { Compute = new GpuShader("check-props.comp", bytes) });
        BufferHandle view = device.CreateBuffer("test", "view", Unsafe.SizeOf<View>()), input = device.CreateBuffer("test", "rows", rows.Length * Unsafe.SizeOf<PropRow>()),
            output = device.CreateBuffer("test", "results", rows.Length * Unsafe.SizeOf<PropResult>());
        device.Upload<View>(view, 0, [View.Of(Vector3.Zero, camera, Vector3.UnitY, 0.8f, 1.6f, 0.5f, 0)]);
        device.Upload<PropRow>(input, 0, rows);
        GpuCommands commands = device.BeginFrame();
        commands.Pass("check props").Reads(view).Reads(input).Writes(output).Begin();
        commands.SetPipeline(pipeline);
        commands.Push(new CheckPropsParameters(commands.AddressOf(view), commands.AddressOf(input), commands.AddressOf(output), now, part, new Vector4(point, 0)));
        commands.Dispatch(rows.Length);
        commands.EndPass();
        device.EndFrame();
        MemoryMarshal.Cast<byte, PropResult>(device.Read(output)).CopyTo(results);
        foreach (BufferHandle buffer in (BufferHandle[])[view, input, output]) device.Destroy(buffer);
        device.Destroy(pipeline);

        for (int i = 0; i < rows.Length; i++)
        {
            var (model, glow, charred, upright) = rows[i].At(now, part);
            Assert.True(Matrix4x4.Invert(model, out Matrix4x4 back));
            Vector3 place = Vector3.Transform(point, model) - camera, normal = Vector3.Normalize(Vector3.TransformNormal(Vector3.Normalize(point), Matrix4x4.Transpose(back)));
            Assert.True(Vector3.Distance(place, results[i].Place.AsVector3()) < 1e-3f, $"{rows[i]}: {place} by the rule, {results[i].Place} in the shader");
            Assert.True(Vector3.Distance(normal, results[i].Normal.AsVector3()) < 1e-3f, $"{rows[i]}: normal {normal} by the rule, {results[i].Normal} in the shader");
            Assert.True(Vector3.Distance(new Vector3(glow, charred, upright), results[i].Pose.AsVector3()) < 1e-4f, $"{rows[i]}: {glow} {charred} {upright} by the rule, {results[i].Pose} in the shader");
            // 0 = all leaves there, 1 = some gone, 2 = all gone: a burnt crown leaves nothing hanging in the air.
            Assert.Equal(charred <= 0.35f ? 0 : charred <= 0.975f ? 1 : 2, results[i].Pose.W);
        }
    });
}
