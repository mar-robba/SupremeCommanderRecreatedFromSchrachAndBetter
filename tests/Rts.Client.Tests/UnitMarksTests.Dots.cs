using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>The dots of the minimap and the radar contacts (UnitMarks.Dots.cs), on a map drawn at one pixel a map unit.</summary>
public partial class UnitMarksTests
{
    const float Side = 4;
    static readonly RectF Map = new(16, 16, 128, 128);
    static readonly Colour Ground = new(30, 60, 30, 255);
    static readonly int Commander = Enumerable.Range(0, Db.Count).First(i => Db[i].Has(UnitCategory.Commander));

    static Picture Dots(Game game, SimSnapshot now, SimSnapshot? before = null, float part = 1, bool units = true, bool teams = false) => game.Frame(now, before, part, () =>
    {
        Draw2D.RectangleRec(new RectF(0, 0, Width, Height), Ground);
        game.Marks.AddDots(Map, new Vector2(128, 128), Side, units, teams);
    });

    static Vector2 OnMinimap(Vector3 place) => new(Map.X + place.X, Map.Y + place.Z);

    /// <summary>Its colour fills this square around its place on the minimap and lies nowhere else.</summary>
    static void DotIs(Picture picture, Colour colour, Vector3 place, float side)
    {
        Vector2 from = OnMinimap(place) - new Vector2(side / 2);
        Assert.Equal((int)(side * side), In(picture, colour, new(MathF.Floor(from.X + 0.5f), MathF.Floor(from.Y + 0.5f)), new(side, side)));
        Assert.Equal((int)(side * side), In(picture, colour, default, new(Width, Height)));
    }

    /// <summary>A square of the army's colour where the unit is drawn, also between two ticks; a structure as large as its ground, with a dark edge; nothing but the list of the icons is sent.</summary>
    [Fact]
    public void ADotLiesWhereItsUnitIsOnTheMinimap() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        Vector3 own = new(50, 10, 60), enemy = new(90, 10, 100), way = new(8, 0, 4);
        SimSnapshot before = Tick(1, (Tank, 0, own), (Storage, 1, enemy)), now = Tick(2, (Tank, 0, own + way), (Storage, 1, enemy));
        Picture picture = Dots(game, now, before, 0.5f);
        long sent = game.Marks.BytesSent;
        Picture again = Dots(game, now, before, 0.5f);
        Assert.Equal(sent, game.Marks.BytesSent);
        Assert.True(Same(picture, again));
        DotIs(picture, Armies[0], own + way / 2, Side);
        float footprint = MathF.Max(MathF.Max(Db[Storage].FootprintX, Db[Storage].FootprintZ), Side + 1);
        DotIs(picture, Armies[1], enemy, footprint);
        Assert.Equal((int)((footprint + 2) * (footprint + 2) - footprint * footprint), In(picture, Colour.Black, default, new(Width, Height)));
        Assert.Equal(0, In(Dots(game, now, before, 0.5f, units: false), Armies[0], default, new(Width, Height)));
    });

    /// <summary>What must be found lies on top, wherever it stands in the list: mobile units over structures, the commander over them, the selected over all.</summary>
    [Fact]
    public void TheSelectedAndTheCommanderLieOnTop() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        Vector3 place = new(64, 10, 64);
        SimSnapshot tick = Tick(1, (Commander, 0, place), (Tank, 1, place), (Storage, 1, place), (Tank, 1, place + new Vector3(30, 0, 0)));
        Vector2 middle = OnMinimap(place) - Vector2.One;
        Assert.Equal(4, In(Dots(game, tick), Armies[0], middle, new(2, 2)));
        game.Selected.Add(2);
        Assert.Equal(4, In(Dots(game, tick), Colour.White, middle, new(2, 2)));
        game.Selected.Clear();
        game.Selected.Add(1);
        Picture picture = Dots(game, tick);
        DotIs(picture, Colour.White, place, Side);
        Assert.Equal((int)(Side * Side), In(picture, Armies[1], OnMinimap(tick.Units[3].Pos) - new Vector2(Side / 2), new(Side, Side)));
    });

    /// <summary>For the colour-blind each team has its shape, allies the same: circle, square, diamond, triangle, all with a dark edge that no fill lies under.</summary>
    [Fact]
    public void TheShapeOfADotSaysItsTeam() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        float radius = Side / 2 + MathF.Max(1, Ui.P(1.5f));
        for (int team = 1; team <= 4; team++)
        {
            SimSnapshot tick = Tick(team, (Tank, 0, new(40, 10, 60)), (Tank, 1, new(80, 10, 60)));
            tick.Armies = [new ArmyView { Team = team }, new ArmyView { Team = team }];
            Picture picture = Dots(game, tick, teams: true);
            bool[] first = Shape(0, 40), second = Shape(1, 80);
            Assert.Equal(first, second);
            float half = (DotMark)(team - 1) switch { DotMark.Square => MathF.Round(radius * 1.7f) / 2, DotMark.Diamond => radius * 1.2f, DotMark.Triangle => radius * 1.25f, _ => radius };
            float area = (DotMark)(team - 1) switch { DotMark.Square => 4 * half * half, DotMark.Diamond => 2 * half * half, DotMark.Triangle => 1.299f * half * half, _ => MathF.PI * half * half };
            Assert.InRange(first.Count(on => on), area * 0.6f, area * 1.25f);
            Assert.InRange(Enumerable.Range(0, 400).Count(i => picture[(int)(Map.X + 40) - 10 + i % 20, (int)(Map.Y + 60) - 10 + i / 20] is var c && c.R + c.G + c.B < 60), 8, 40); // the dark edge
            // Which shape: its widest row is in the middle, or the lowest one, or all are as wide.
            int[] rows = Enumerable.Range(0, 20).Select(y => Enumerable.Range(0, 20).Count(x => first[y * 20 + x])).Where(n => n > 0).ToArray();
            if (team == 2) Assert.Single(rows.Distinct());
            else if (team == 4) Assert.Equal(rows.Max(), rows[^1]);
            else Assert.True(rows[0] < rows.Max() && rows[^1] < rows.Max());

            bool[] Shape(int army, float x) => Enumerable.Range(0, 400).Select(i =>
            {
                Colour c = picture[(int)(Map.X + x) - 10 + i % 20, (int)(Map.Y + 60) - 10 + i / 20];
                return Math.Abs(c.R - Armies[army].R) + Math.Abs(c.G - Armies[army].G) + Math.Abs(c.B - Armies[army].B) < 130;
            }).ToArray();
        }
    });

    /// <summary>Who has lost the last unit and never saw a structure still has radar contacts: with nothing in the list of units they are drawn, in a game without units so far and after one with a unit.</summary>
    [Fact]
    public void AContactAloneIsDrawn() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        Vector3 place = new(80, 10, 50);
        foreach (int number in new[] { 3, 4, 5 })
        {
            SimSnapshot tick = number == 4 ? Tick(number, (Tank, 0, new(30, 10, 90))) : Tick(number);
            tick.Blips = [new BlipView { Id = 1, Army = -1, Bp = -1, Pos = place }];
            tick.BlipCount = 1;
            Assert.InRange(400 - In(Dots(game, tick), Ground, OnMinimap(place) - new Vector2(10), new(20, 20)), 20, 300);
            Picture world = game.Frame(tick, null, 1, () => game.Marks.AddBlips(1)), bare = game.Frame(tick, null, 1, () => { });
            int changed = 0;
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++) if (world[x, y] != bare[x, y]) changed++;
            Assert.InRange(changed, 150, 1500);
        }
    });

    /// <summary>A last-seen structure stays on the minimap, paler and also without units; a radar contact is a ring where it is drawn between two ticks, red when nobody knows whose it is.</summary>
    [Fact]
    public void ContactsAreOnTheMinimapAndInTheWorld() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        Vector3 known = new(30, 10, 40), nobodys = new(80, 10, 50), seen = new(60, 10, 90), ghost = new(100, 10, 100);
        SimSnapshot tick = Tick(3);
        tick.Armies = new ArmyView[2];
        tick.Ghosts = [new GhostView { Bp = Storage, Army = 1, Pos = ghost }];
        tick.Blips = [new BlipView { Id = 1, Army = 1, Bp = -1, Pos = known, Vel = new(40, 0) }, new BlipView { Id = 2, Army = -1, Bp = -1, Pos = nobodys }, new BlipView { Id = 3, Army = 0, Bp = Tank, Pos = seen }];
        (tick.GhostCount, tick.BlipCount) = (1, 3);
        foreach (bool units in new[] { true, false })
        {
            Picture picture = Dots(game, tick, part: 0.5f, units: units);
            foreach (var (place, colour) in new[] { (known - new Vector3(2, 0, 0), Armies[1]), (nobodys, Ui.Bad), (seen, Armies[0]) })
            {
                Vector2[] ring = Near(picture, colour, OnMinimap(place));
                Assert.InRange(ring.Length, 8, 80);
                Assert.InRange(Vector2.Distance(Middle(ring), OnMinimap(place)), 0, 0.7f);
            }
            Colour pale = ColorUtil.Lerp(Ground, ColorUtil.Scale(Armies[1], 0.6f), 150 / 255f);
            Assert.InRange(In(picture, pale, OnMinimap(ghost) - new Vector2(4), new(8, 8)), 9, 64);
        }

        // In the world: the middle of the ring on the contact; who was seen once has its icon, with the sign inside dark and not white.
        Picture world = game.Frame(tick, null, 0.5f, () => game.Marks.AddBlips(1)), bare = game.Frame(tick, null, 0.5f, () => { });
        foreach (var (place, army) in new[] { (known - new Vector3(2, 0, 0), 1), (seen, 0) })
        {
            Assert.True(FrameView.Current.WorldToScreen(place + new Vector3(0, 0.6f, 0), out Vector2 at));
            var changed = new List<Vector2>();
            for (int y = (int)at.Y - 22; y < at.Y + 22; y++)
                for (int x = (int)at.X - 22; x < at.X + 22; x++)
                    if (world[x, y] != bare[x, y]) changed.Add(new(x + 0.5f, y + 0.5f));
            Assert.InRange(changed.Count, 150, 1500);
            Assert.InRange(Vector2.Distance(Middle([.. changed]), at), 0, 1);
            Assert.Equal(0, In(world, Colour.White, at - new Vector2(15), new(30, 30)));
            Colour fill = ColorUtil.Lerp(Armies[army], Colour.White, 0.2f);
            int near = 0;
            for (int y = (int)at.Y - 12; y < at.Y + 12; y++)
                for (int x = (int)at.X - 12; x < at.X + 12; x++)
                    if (Math.Abs(world[x, y].R - fill.R) + Math.Abs(world[x, y].G - fill.G) + Math.Abs(world[x, y].B - fill.B) < 100) near++;
            Assert.InRange(near, 12, 300);
        }

        static Vector2[] Near(Picture picture, Colour colour, Vector2 middle)
        {
            var at = new List<Vector2>();
            for (int y = (int)middle.Y - 10; y < middle.Y + 10; y++)
                for (int x = (int)middle.X - 10; x < middle.X + 10; x++)
                {
                    Colour c = picture[x, y];
                    if (Math.Abs(c.R - colour.R) + Math.Abs(c.G - colour.G) + Math.Abs(c.B - colour.B) < 120) at.Add(new(x + 0.5f, y + 0.5f));
                }
            return [.. at];
        }
        static Vector2 Middle(Vector2[] of) => of.Aggregate(Vector2.Zero, (a, b) => a + b) / of.Length;
    });
}
