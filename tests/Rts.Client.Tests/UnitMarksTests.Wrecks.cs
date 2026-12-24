using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>The dots of the wrecks at the strategic zoom (UnitMarks.Wrecks.cs).</summary>
public partial class UnitMarksTests
{
    static readonly ModelRow OneModel = new() { Radius = 1, MaxY = 1, LevelCount = 1 };

    /// <summary>Wrecks as the player's mirror tells of them.</summary>
    sealed class Field
    {
        readonly SnapshotMirror _mirror = new();
        long _seq;
        public readonly WreckRows Rows = new(Db, (int _) => ref OneModel, 128, 128, 0);

        public void Tell(PropView[] props, params int[] gone)
        {
            Assert.True(_mirror.Apply(new SimSnapshot { PropsFull = _seq == 0, FogFull = true, PropBaseSeq = _seq, StreamSeq = ++_seq, Props = props, PropCount = props.Length, PropRemoved = gone, PropRemovedCount = gone.Length }));
            Rows.Follow(_mirror, (int)_seq);
        }
    }

    static PropView Lies(int id, Vector3 place, float radius, PropKind kind = PropKind.Wreck, float mass = 10) =>
        new() { Id = id, Bp = kind == PropKind.Wreck ? Tank : -1, Kind = kind, Radius = radius, Pos = place, Mass = mass, MassMax = 10 };

    /// <summary>Pixels that are not the same in the square around a place.</summary>
    static int Unlike(Picture a, Picture b, Vector3 place, int reach = 6)
    {
        Assert.True(FrameView.Current.WorldToScreen(place, out Vector2 at));
        int count = 0;
        for (int y = (int)at.Y - reach; y <= (int)at.Y + reach; y++)
            for (int x = (int)at.X - reach; x <= (int)at.X + reach; x++)
                if (Math.Abs(a[x, y].R - b[x, y].R) + Math.Abs(a[x, y].G - b[x, y].G) + Math.Abs(a[x, y].B - b[x, y].B) > 12) count++;
        return count;
    }

    [Fact]
    public void WrecksAreDotsAtTheStrategicZoom() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        var field = new Field();
        Vector3 small = new(40, 10, 50), large = new(80, 10, 50), tree = new(40, 10, 80), later = new(80, 10, 80);
        SimSnapshot nobody = Tick(1);
        Picture Seen(float shown = 1) => game.Frame(nobody, null, 1, () => game.Marks.AddWrecks(field.Rows, shown));

        Picture empty = Seen();
        field.Tell([Lies(1, small, 1.5f), Lies(2, large, 2.5f), Lies(3, tree, 2.5f, PropKind.Tree)]);
        Picture two = Seen(); // no unit in this game: a wreck alone is drawn
        Assert.Equal((25, 36, 0, 0), (Unlike(empty, two, small), Unlike(empty, two, large), Unlike(empty, two, tree), Unlike(empty, two, later))); // 3 and 4 pixels a side with an edge of one
        Assert.True(Same(empty, Seen(0)), "icons that are not shown have no wrecks under them");

        long sent = game.Marks.BytesSent;
        field.Tell([Lies(1, small, 1.5f, mass: 4)]); // reclaimed in part: the dot stays as it is
        Assert.True(Same(two, Seen()));
        Assert.Equal(sent, game.Marks.BytesSent);

        field.Tell([Lies(4, later, 2.5f)], gone: 1);
        Picture other = Seen();
        Assert.Equal((0, 36, 36), (Unlike(empty, other, small), Unlike(empty, other, large), Unlike(empty, other, later)));
        field.Tell([], 2, 4);
        Assert.True(Same(empty, Seen()), "the last wreck is gone and still has a dot");
    });

    [Fact]
    public void AnIconLiesOverTheWreckUnderIt() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        var field = new Field();
        Vector3 place = new(64, 10, 64), beside = new(90, 10, 64);
        SimSnapshot now = Tick(1, (Tank, 0, place));
        Picture Seen() => game.Frame(now, null, 1, () =>
        {
            game.Marks.AddWrecks(field.Rows, 1);
            game.Marks.Add(UnitMarks.Marks.Icons, 1);
        });

        Picture alone = Seen();
        int blue = Count(alone, Armies[0], place, 12);
        Assert.True(blue > 20, $"{blue} pixels of the icon");
        field.Tell([Lies(1, place, 2.5f), Lies(2, beside, 2.5f)]);
        Picture both = Seen();
        Assert.Equal(36, Unlike(alone, both, beside));
        Assert.Equal(blue, Count(both, Armies[0], place, 12));
    });
}
