using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.Rendering;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(VK7) The rows of trees and rocks, without the card: what they hold, what changes, what a camera sees.</summary>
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
}
