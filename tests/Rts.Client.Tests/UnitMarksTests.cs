using System.Numerics;
using System.Security.Cryptography;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(R6) What <see cref="UnitMarks"/> puts on the screen for the units, on the processor-only driver, from straight above.</summary>
[Collection("HotkeyTable")] // the window, FrameView and the biome are shared by the whole process
public partial class UnitMarksTests
{
    const int Width = 320, Height = 180;
    static readonly BlueprintDb Db = PoseTableTests.Db;
    static readonly Terrain Flat = new(128, 128, Enumerable.Repeat(10f, 129 * 129).ToArray(), 0f, [], [new Vector2(20, 20), new Vector2(108, 108)], 1);
    static readonly Colour[] Armies = [new(40, 90, 230, 255), new(230, 60, 40, 255)];
    static readonly int Tank = Db.IndexOf("uef_t1_tank"), Storage = Db.IndexOf("uef_t1_mass_storage");

    sealed class Game(VulkanFrame frame) : IDisposable
    {
        readonly SceneMap _map = frame.Scene.Load(Flat, Biome.Temperate, deposits: false);
        readonly PoseTable _poses = new(Db, Flat, 0);
        readonly UnitTable _table = new(frame.Device);
        UnitMarks? _marks;
        public UnitMarks Marks => _marks ??= frame.Scene.LoadMarks(Db, _table);
        public readonly SlotSet Selected = new();

        /// <summary>One frame with icons and ticks; a new snapshot is a new tick.</summary>
        public Picture Frame(SimSnapshot now, SimSnapshot? before = null, float part = 1) => Frame(now, before, part, () =>
        {
            Marks.Add(UnitMarks.Marks.Icons, 1);
            Marks.Add(UnitMarks.Marks.Ticks, 1);
        });

        public UnitLists Lists => _poses.Lists;

        /// <summary>One frame with what <paramref name="add"/> puts into the interface.</summary>
        public Picture Frame(SimSnapshot now, SimSnapshot? before, float part, Action add) => InterfaceSheetTests.Frame(frame, () =>
        {
            var camera = new Camera3 { Position = new(64, 110, 64), Target = new(64, 10, 64), Up = -Vector3.UnitZ, FovY = 45, Projection = Projection.Perspective };
            FrameView.Of(camera, CameraZoomMath.DefaultNear, CameraZoomMath.Far, Width, Height);
            _poses.Build(now, before);
            frame.Scene.Record(frame, _map, camera, CameraZoomMath.DefaultNear, part, null);
            Marks.Update(_poses, now, Selected, Armies, 1);
            add();
        });

        public void Dispose()
        {
            _marks?.Dispose();
            _table.Dispose();
            _poses.Dispose();
            _map.Dispose();
        }
    }

    static SimSnapshot Tick(int tick, params (int Bp, int Army, Vector3 Place)[] units)
    {
        SimSnapshot s = UnitSelectionTests.Few(units.Select(u => (u.Bp, u.Place)).ToArray());
        s.Tick = tick;
        for (int k = 0; k < units.Length; k++) s.Units[k].Army = units[k].Army;
        return s;
    }

    static Colour Mixed(Colour a, Colour b, float t) => ColorUtil.Lerp(a, b, t);

    /// <summary>Pixels of a colour in the square around a place of the world; null = in the whole picture.</summary>
    static int Count(Picture picture, Colour wanted, Vector3? place = null, float side = 0)
    {
        Vector2 at = default;
        if (place is { } p) Assert.True(FrameView.Current.WorldToScreen(p, out at));
        int count = 0;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (place != null && (Math.Abs(x + 0.5f - at.X) > side / 2 + 1 || Math.Abs(y + 0.5f - at.Y) > side / 2 + 1)) continue;
                Colour c = picture[x, y];
                if (Math.Abs(c.R - wanted.R) <= 3 && Math.Abs(c.G - wanted.G) <= 3 && Math.Abs(c.B - wanted.B) <= 3) count++;
            }
        return count;
    }

    static bool Same(Picture a, Picture b)
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (a[x, y] != b[x, y]) return false;
        return true;
    }

    /// <summary>Each in its army's colour, over its unit and nowhere else, also between two ticks; the picture is the same when it is drawn again.</summary>
    [Fact]
    public void AnIconStandsOverItsUnit() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        Vector3 own = new(50, 10, 60), enemy = new(80, 10, 70), way = new(8, 0, 0);
        SimSnapshot before = Tick(1, (Tank, 0, own), (Storage, 1, enemy)), now = Tick(2, (Tank, 0, own + way), (Storage, 1, enemy));
        Picture half = game.Frame(now, before, 0.5f), again = game.Frame(now, before, 0.5f);
        float tank = IconRenderer.SideOf(Db[Tank]), storage = IconRenderer.SideOf(Db[Storage]);
        Assert.InRange(Count(half, Armies[0], own + way / 2, tank), 40, 600);
        Assert.InRange(Count(half, Armies[1], enemy, storage), 60, 800);
        Assert.Equal(Count(half, Armies[0]), Count(half, Armies[0], own + way / 2, tank));
        Assert.Equal(Count(half, Armies[1]), Count(half, Armies[1], enemy, storage));
        Assert.True(Same(half, again));
    });

    /// <summary>Selected = a white edge, at once and not at the next tick; under construction = a paler colour; hurt = a tick under the icon, which who is whole has not.</summary>
    [Fact]
    public void SelectionConstructionAndDamageShow() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        Vector3 place = new(50, 10, 60), other = new(80, 10, 70);
        float side = IconRenderer.SideOf(Db[Tank]);
        SimSnapshot tick = Tick(1, (Tank, 0, place), (Tank, 0, other));
        Picture plain = game.Frame(tick);
        long sent = game.Marks.BytesSent;
        game.Frame(tick);
        Assert.Equal(sent, game.Marks.BytesSent); // the same tick, nothing new
        game.Selected.Add(1);
        Picture chosen = game.Frame(tick);
        Assert.InRange(game.Marks.BytesSent - sent, 1, 64);
        Assert.InRange(Count(chosen, Colour.White, other, side) - Count(plain, Colour.White, other, side), 10, 600); // the edge is little over a pixel wide
        Assert.Equal(Count(plain, Colour.White, place, side), Count(chosen, Colour.White, place, side));

        SimSnapshot hurt = Tick(2, (Tank, 0, place), (Tank, 0, other));
        hurt.Units[0].HealthFrac = 0.4f;
        hurt.Units[1].Flags |= UnitFlags.UnderConstruction;
        hurt.Units[1].BuildFrac = 0.5f;
        game.Selected.Clear();
        Picture marked = game.Frame(hurt);
        Assert.Equal(0, Count(marked, Armies[0], other, side));
        Assert.InRange(Count(marked, Mixed(Armies[0], new Colour(150, 210, 255, 255), 0.6f), other, side), 40, 600);
        Assert.Equal(0, TickPixels(plain, Ui.Warn, place));
        Assert.InRange(TickPixels(marked, Ui.Warn, place), 6, 40);
        Assert.InRange(TickPixels(marked, Ui.BuildBlue, other), 6, 60);

        int TickPixels(Picture picture, Colour colour, Vector3 unit)
        {
            Assert.True(FrameView.Current.WorldToScreen(unit, out Vector2 at));
            int count = 0;
            for (int y = (int)(at.Y + side / 2) - 1; y < at.Y + side / 2 + 6; y++)
                for (int x = (int)at.X - 12; x < at.X + 12; x++)
                {
                    Colour c = picture[x, y];
                    if (Math.Abs(c.R - colour.R) + Math.Abs(c.G - colour.G) + Math.Abs(c.B - colour.B) < 75) count++;
                }
            return count;
        }
    });

    /// <summary>The table on the card keeps the row of who is gone: its slot must be in no list.</summary>
    [Fact]
    public void WhoLeftTheSnapshotHasNoIcon() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        var own = (Tank, 0, new Vector3(50, 10, 60));
        var enemy = (Tank, 1, new Vector3(80, 10, 70));
        SimSnapshot both = Tick(2, own, enemy);
        Picture alone = game.Frame(Tick(1, own)), seen = game.Frame(both), gone = game.Frame(Tick(3, own), both);
        Assert.InRange(Count(seen, Armies[1]), 40, 600);
        Assert.Equal([0u], game.Marks.Entries.ToArray());
        Assert.Equal(0, Count(gone, Armies[1]));
        Assert.True(Same(alone, gone));
    });

    /// <summary>What the simulation hides from an army has no icon in its picture; a structure it saw once stays, greyed.</summary>
    [Fact]
    public void TheFogOfWarHidesTheEnemysIcons() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        var armies = Enumerable.Range(0, 2).Select(a => new Army { Index = a, Team = a, Name = $"A{a}" }).ToArray();
        var sim = new Simulation(new SimWorld(Db, Flat, armies, 1, unitCapacity: 1024, projectileCapacity: 4096));
        UnitHandle scout = sim.World.SpawnUnit(Tank, 0, new Vector2(40, 60), 0);
        sim.World.SpawnUnit(Tank, 1, new Vector2(95, 64), 0);
        sim.World.SpawnUnit(Storage, 1, new Vector2(48, 60), 0);
        sim.Step();
        sim.World.Units.Pos[scout.Index] = new Vector2(40, 98); // away from the storage, farther yet from the tank
        sim.Step();
        SimSnapshot all = new(), fogged = new();
        sim.WriteSnapshot(all, -1);
        sim.Step();
        sim.WriteSnapshot(fogged, 0);
        Assert.Equal((3, 0), (all.UnitCount, all.GhostCount));
        Assert.Equal((1, 1), (fogged.UnitCount, fogged.GhostCount));
        using var game = new Game(frame);
        Picture whole = game.Frame(all), mine = game.Frame(fogged, all); // the rows of the hidden ones are still on the card
        Assert.InRange(Count(whole, Armies[1]), 100, 2000);
        Assert.Equal(0, Count(mine, Armies[1]));
        Assert.InRange(Count(mine, Armies[0]), 40, 600);
        Assert.True(FrameView.Current.WorldToScreen(fogged.Ghosts[0].Pos, out Vector2 at));
        (fogged.GhostCount, fogged.Tick) = (0, fogged.Tick + 1);
        Picture bare = game.Frame(fogged);
        Colour pale = Mixed(Armies[1], new Colour(120, 120, 120, 255), 0.55f);
        int greyed = 0;
        for (int y = (int)at.Y - 12; y < at.Y + 12; y++)
            for (int x = (int)at.X - 12; x < at.X + 12; x++)
            {
                Colour c = mine[x, y], under = bare[x, y];
                if (Math.Abs(c.R - pale.R * 0.75f - under.R * 0.25f) < 4 && Math.Abs(c.G - pale.G * 0.75f - under.G * 0.25f) < 4) greyed++;
            }
        Assert.InRange(greyed, 60, 576);
    });

    /// <summary>Two icons over each other while they move: the later slot stays whole on top in each frame, or they flicker.</summary>
    [Fact]
    public void OverlappingIconsKeepTheirOrder() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame);
        float side = IconRenderer.SideOf(Db[Tank]);
        int whole = Count(game.Frame(Tick(1, (Tank, 1, new(64, 10, 64)))), Armies[1]);
        SimSnapshot? before = null;
        for (int i = 0; i < 10; i++)
        {
            Vector3 below = new(50 + 1.37f * i, 10, 60 + 0.61f * i), above = below + new Vector3(4, 0, 2);
            SimSnapshot now = Tick(2 + i, (Tank, 0, below), (Tank, 1, above));
            Picture picture = game.Frame(now, before, 1);
            Assert.Equal(whole, Count(picture, Armies[1], above, side));
            Assert.InRange(Count(picture, Armies[0]), 1, whole - 1); // the other one is partly under it
            before = now;
        }
    });

    /// <summary>The icons of OpenGL are drawn by the same function as before it could draw any side: SHA-256 of all its cells of 64 pixels, made with the function of b87f9ab5.</summary>
    [Fact]
    public void TheCellsOfOpenGlStayAsTheyWere()
    {
        const int side = 64;
        var all = new MemoryStream();
        foreach (string kind in IconAtlas.Kinds)
            for (int tech = 0; tech < 4; tech++)
                for (int chosen = 0; chosen < 2; chosen++)
                {
                    var cell = new byte[side * side * 4];
                    IconAtlas.RasterCell(cell, side, side, 0, 0, kind, tech, chosen == 1);
                    all.Write(cell);
                }
        Assert.Equal("E07D68DC60A4CC7FF4EEC7C489094E2686DB45F271E1C3CD6F852DEC3B3015B3", Convert.ToHexString(SHA256.HashData(all.ToArray())));
    }
}
