using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>The bars near the camera (UnitMarks.Bars.cs).</summary>
public partial class UnitMarksTests
{
    /// <summary>Who has which bars follows <see cref="HealthBars"/>' rules, and only what is new is sent.</summary>
    [Fact]
    public void WhoHasABarFollowsTheZoomAndTheOption() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        SimSnapshot tick = Barred();
        game.Selected.Add(2);
        int[] Slots(HealthBars.Zoom zoom, bool always)
        {
            game.Frame(tick, null, 1, () => game.Marks.AddBars(game.Lists, tick, game.Selected, zoom, always));
            return Enumerable.Range(0, game.Marks.Pieces.Length / 2).Select(i => (int)game.Marks.Pieces[2 * i]).ToArray();
        }
        Assert.Equal([0, 2, 2, 2, 2, 3], Slots(HealthBars.Zoom.Close, false)); // hurt; selected with shield, rank and fuel; under construction
        Assert.Equal([0u, 0u, 1u, 3u, 2u], Enumerable.Range(0, 5).Select(i => game.Marks.Pieces[2 * i + 1] >> 24)); // the lines of the first five
        Assert.Equal([2, 2, 2, 2], Slots(HealthBars.Zoom.Mid, false));
        Assert.Equal([0, 1, 2, 2, 2, 2, 3], Slots(HealthBars.Zoom.Mid, true));
        long sent = game.Marks.BytesSent;
        Assert.Equal([0, 1, 2, 2, 2, 2, 3], Slots(HealthBars.Zoom.Mid, true));
        Assert.Equal(sent, game.Marks.BytesSent);
        game.Selected.Clear();
        Assert.Equal([0, 1, 2, 2, 2, 3], Slots(HealthBars.Zoom.Mid, true)); // at once: the fuel is of selected ones only
        Assert.Empty(Slots(HealthBars.Zoom.Icon, true));
    });

    /// <summary>Each bar as wide and as high above its unit as <see cref="HealthBars"/> says, filled as far as its value, the shield above it, rank to its right, fuel below.</summary>
    [Fact]
    public void ABarShowsHowMuchIsLeft() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        SimSnapshot tick = Barred();
        game.Selected.Add(2);
        Picture picture = game.Frame(tick, null, 1, () => game.Marks.AddBars(game.Lists, tick, game.Selected, HealthBars.Zoom.Close, false));
        float high = HealthBars.Height(Ui.S), thin = MathF.Max(2, MathF.Round(2 * Ui.S)), pip = MathF.Max(2, MathF.Round(3 * Ui.S));

        var (from, wide) = BarOf(0);
        Is(picture, Ui.Warn, from, wide * 0.4f, high);
        Assert.Equal(0, In(picture, Ui.Warn, from + new Vector2(MathF.Round(wide * 0.4f), 0), new(wide, high))); // empty from there on
        Assert.Equal(0, Count(picture, Ui.Good, tick.Units[1].Pos, 60)); // whole: none

        (from, wide) = BarOf(2);
        Is(picture, Ui.Good, from, wide, high);
        Is(picture, HealthBars.ShieldCol, from - new Vector2(0, thin + 2), wide * 0.5f, thin);
        Is(picture, new Colour(235, 70, 50, 255), from + new Vector2(0, high + 2), wide * 0.2f, thin);
        Assert.Equal(2 * pip * pip, In(picture, Ui.EnergyColor, from + new Vector2(wide + 1, -2), new(3 * (pip + 1), high + 4)));

        (from, wide) = BarOf(3);
        Is(picture, Ui.BuildBlue, from, wide * 0.7f, high);

        (Vector2 From, float Wide) BarOf(int slot)
        {
            var bp = Db[tick.Units[slot].Bp];
            Vector3 middle = tick.Units[slot].Pos + new Vector3(0, bp.Visual.Size.Y * 0.5f, 0);
            Assert.True(FrameView.Current.WorldToScreen(middle, out Vector2 at) & FrameView.Current.WorldToScreen(middle + Vector3.UnitX, out Vector2 beside));
            float radius = SelectionBrackets.Radius(bp) * (beside.X - at.X), width = HealthBars.Width(SelectionBrackets.Radius(bp), radius, Ui.S);
            return (HealthBars.BarOrigin(at, radius, width, Ui.S), width);
        }
    });

    /// <summary>Slot 0 hurt, 1 whole, 2 with shield, rank and fuel, 3 under construction.</summary>
    static SimSnapshot Barred()
    {
        SimSnapshot s = Tick(1, (Tank, 0, new(40, 10, 50)), (Tank, 0, new(88, 10, 50)), (Tank, 1, new(40, 10, 80)), (Storage, 0, new(88, 10, 80)));
        s.Units[0].HealthFrac = 0.4f;
        for (int i = 0; i < 4; i++) s.Units[i].Fuel = -1;
        (s.Units[2].VetLevel, s.Units[2].Fuel) = (2, 0.2f);
        s.Shields[0] = new ShieldView { Unit = 2, Up = true, HpFrac = 0.5f };
        s.ShieldCount = 1;
        s.Units[3].Flags |= UnitFlags.UnderConstruction;
        s.Units[3].BuildFrac = 0.7f;
        return s;
    }

    static int In(Picture picture, Colour wanted, Vector2 from, Vector2 sides)
    {
        int count = 0;
        for (int y = (int)from.Y; y < from.Y + sides.Y; y++)
            for (int x = (int)from.X; x < from.X + sides.X; x++)
            {
                Colour c = picture[x, y];
                if (Math.Abs(c.R - wanted.R) <= 2 && Math.Abs(c.G - wanted.G) <= 2 && Math.Abs(c.B - wanted.B) <= 2) count++;
            }
        return count;
    }

    /// <summary>A rectangle full of this colour, and the colour nowhere beside it.</summary>
    static void Is(Picture picture, Colour colour, Vector2 from, float wide, float high)
    {
        int all = (int)(MathF.Round(wide) * high);
        Assert.Equal(all, In(picture, colour, from, new(MathF.Round(wide), high)));
        Assert.Equal(all, In(picture, colour, from - new Vector2(3, 1), new(MathF.Round(wide) + 6, high + 2)));
    }
}
