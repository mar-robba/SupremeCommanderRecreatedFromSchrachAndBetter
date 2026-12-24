using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;

namespace Rts.Client.Tests;

/// <summary>(R4) The units in the picture of the world, on the processor-only driver: map, sky, sun and all passes of <see cref="ScenePasses"/>.</summary>
[Collection("HotkeyTable")] // the window, FrameView and the biome are shared by the whole process
public class SceneUnitsTests
{
    internal const int Width = 320, Height = 180;
    static readonly BlueprintDb Db = PoseTableTests.Db;
    internal static readonly Terrain Flat = new(128, 128, Enumerable.Repeat(10f, 129 * 129).ToArray(), 0f, [], [new Vector2(20, 20), new Vector2(100, 100)], 1);

    static SimSnapshot Tick(int tick, params Vector3[] places)
    {
        int tank = Db.IndexOf("uef_t1_tank");
        SimSnapshot s = UnitSelectionTests.Few(places.Select(p => (tank, p)).ToArray());
        s.Tick = tick;
        return s;
    }

    /// <summary>The map from above its middle; with units, those of the last of some ticks.</summary>
    internal static Picture World(VulkanFrame frame, UnitPass? units, params SimSnapshot[] ticks) => World(frame, units, null, ticks);

    /// <param name="drones">Null: the special units are written without them.</param>
    internal static Picture World(VulkanFrame frame, UnitPass? units, StationDrones? drones, params SimSnapshot[] ticks) => World(frame, units, drones, null, ticks);

    /// <param name="more">Rows of the frame that no snapshot gives.</param>
    internal static Picture World(VulkanFrame frame, UnitPass? units, StationDrones? drones, Action<FrameUnits>? more, params SimSnapshot[] ticks) =>
        World(frame, units, drones, more, new() { Position = new(64, 24, 76), Target = new(64, 10, 64), Up = Vector3.UnitY, FovY = 45, Projection = Projection.Perspective }, 1, ticks);

    static Picture World(VulkanFrame frame, UnitPass? units, StationDrones? drones, Action<FrameUnits>? more, Camera3 camera, float part, params SimSnapshot[] ticks)
    {
        using SceneMap map = frame.Scene.Load(Flat, Biome.Temperate, deposits: false);
        using var poses = new PoseTable(Db, Flat, 0);
        Picture last = null!;
        for (int i = 0; i < Math.Max(1, ticks.Length); i++)
            last = InterfaceSheetTests.Frame(frame, () =>
            {
                FrameView.Of(camera, CameraZoomMath.DefaultNear, CameraZoomMath.Far, Width, Height);
                Atmosphere.Update(Vector3.Distance(camera.Position, camera.Target));
                if (units != null)
                {
                    poses.Build(ticks[i], i > 0 ? ticks[i - 1] : null);
                    units.Update(poses, ticks[i]);
                    SpecialUnits.Collect(units, poses, i > 0 ? ticks[i - 1] : null, ticks[i], part, Atmosphere.Time, drones, null);
                    more?.Invoke(units.OfFrame);
                }
                frame.Scene.Record(frame, map, camera, CameraZoomMath.DefaultNear, part, units);
            });
        return last;
    }

    internal static int Changed(Picture a, Picture b)
    {
        int changed = 0;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                Colour p = a[x, y], q = b[x, y];
                if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 45) changed++;
            }
        return changed;
    }

    /// <summary>A game, the menu's map, a second game: the same picture, nothing left on the card, no pipeline made after loading (Run fails on one).</summary>
    [Fact]
    public void AGameLeavesNothingForTheNext() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        Picture empty = World(frame, null);
        using (frame.Scene.LoadUnits(Db, Flat, [])) { } // the first game brings what the program keeps (UnitSkins)
        int before = frame.Device.LiveResourceCount;
        var games = new Picture[2];
        for (int i = 0; i < 2; i++)
        {
            using (UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"])) games[i] = World(frame, units, Tick(1, new(61, 10, 64), new(67, 10, 64)));
            Assert.InRange(Changed(empty, World(frame, null)), 0, 20);
            Assert.Equal(before, frame.Device.LiveResourceCount);
        }
        Assert.InRange(Changed(empty, games[0]), 400, 20000);
        Assert.InRange(Changed(games[0], games[1]), 0, 20);
    });

    /// <summary>The units shade the ground on one side of them and nothing gets brighter; the open ground does not shade itself. Without shadows neither.</summary>
    [Fact]
    public void AUnitShadesTheGroundBesideIt() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"]);
        SimSnapshot tick = Tick(1, new(61, 10, 64), new(67, 10, 64));
        bool was = ShadowMap.Enabled;
        var pictures = new Picture[2];
        try
        {
            for (int i = 0; i < 2; i++) { ShadowMap.Enabled = i == 1; pictures[i] = World(frame, units, tick); }
        }
        finally { ShadowMap.Enabled = was; }
        int darker = 0, brighter = 0;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                Colour open = pictures[0][x, y], shaded = pictures[1][x, y];
                int change = shaded.R + shaded.G + shaded.B - open.R - open.G - open.B;
                if (change < -30) darker++;
                if (change > 30) brighter++;
            }
        Assert.InRange(darker, 60, 3000);
        Assert.InRange(brighter, 0, 10);
    });

    /// <summary>An enemy that goes into the fog of war is not in the next snapshot: neither it nor its shadow is drawn, though the table on the card still has its old row.</summary>
    [Fact]
    public void WhoLeftTheSnapshotIsNotDrawn() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"]);
        Vector3 own = new(58, 10, 64), enemy = new(68, 10, 62);
        Picture alone = World(frame, units, Tick(1, own), Tick(2, own)), seen = World(frame, units, Tick(3, own, enemy), Tick(4, own, enemy)), gone = World(frame, units, Tick(5, own, enemy), Tick(6, own));
        Assert.InRange(Changed(alone, seen), 100, 20000);
        Assert.InRange(Changed(alone, gone), 0, 20);
    });

    /// <summary>In the middle of a tick an upgrade is half as far on as its tick brings it, and the cargo hangs under the transport where that is by then.</summary>
    [Fact]
    public void WhatTheFrameAddsMovesBetweenTheTicks() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        int extractor = Db.IndexOf("uef_t1_mass_extractor"), next = Db.IndexOf("uef_t2_mass_extractor"), transport = Db.IndexOf("uef_t1_transport"), tank = Db.IndexOf("uef_t1_tank");
        SimSnapshot At(int tick, float upgraded, float x)
        {
            SimSnapshot s = UnitSelectionTests.Few((extractor, new(60, 10, 64)), (transport, new(x, 15, 64)));
            (s.Tick, s.Units[0].UpgradeBp, s.Units[0].UpgradeFrac) = (tick, next, upgraded);
            (s.CargoViews, s.CargoUnits) = ([new CargoView { Unit = 1, Gen = 1, Layer = (byte)CargoLayer.Land, Count = 1 }], [new CargoUnitView { Bp = tank, HealthFrac = 1 }]);
            (s.CargoViewCount, s.CargoUnitCount) = (1, 1);
            return s;
        }
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"]);
        (UnitRow Upgrade, UnitRow Cargo, Picture Picture) Seen(float part, params SimSnapshot[] ticks)
        {
            var camera = new Camera3 { Position = new(64, 24, 76), Target = new(64, 12, 64), Up = Vector3.UnitY, FovY = 45, Projection = Projection.Perspective };
            Picture picture = World(frame, units, null, null, camera, part, ticks);
            UnitRow Of(int bp) => units.OfFrame.Rows.ToArray().Single(r => PoseTable.Who(r).Bp == bp);
            return (Of(next), Of(tank), picture);
        }
        var before = Seen(1, At(1, 0.2f, 66));
        var middle = Seen(0.5f, At(1, 0.2f, 66), At(2, 0.6f, 69));
        var after = Seen(1, At(1, 0.2f, 66), At(2, 0.6f, 69));
        Assert.Equal((0.2f, 0.4f, 0.6f), (before.Upgrade.Built, MathF.Round(middle.Upgrade.Built, 4), after.Upgrade.Built));
        float way = after.Cargo.Position.X - before.Cargo.Position.X;
        Assert.InRange(way, 2.8f, 3); // the transport's 3, less what its nose goes down by
        Assert.Equal(way / 2, middle.Cargo.Position.X - before.Cargo.Position.X, 0.01f);
        Assert.InRange(Changed(before.Picture, middle.Picture), 100, 20000);
        Assert.InRange(Changed(middle.Picture, after.Picture), 100, 20000);
    });

    /// <summary>A tank that went a quarter of a link ahead, beside one that just came into view at the same place: only the links differ. On the tread's side they
    /// run ahead above its middle and back below it, in front they run down; a turn to the right on the spot runs the right tread back.</summary>
    [Fact]
    public void TheLinksRunRoundTheTread() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"]);
        Vector3 tread = units.Pool.RigOf(Db.IndexOf("uef_t1_tank"))!.Parts.First(p => p.Channel == RigChannel.Tread).Pivot, at = new(64, 10, 64);
        int seen = 1;
        SimSnapshot Of(Vector3 place, float heading = 0)
        {
            SimSnapshot s = Tick(1000, place);
            (s.Units[0].Gen, s.Units[0].Heading) = (seen, heading);
            return s;
        }
        (Picture Still, Picture Ran) From(Vector3 side, Vector3 target, Func<SimSnapshot> before)
        {
            var camera = new Camera3 { Position = target + 9 * side, Target = target, Up = Vector3.UnitY, FovY = 5, Projection = Projection.Perspective };
            Picture still = World(frame, units, null, null, camera, 1, Of(at));
            seen++; // the way of a unit is counted from where it was first seen
            Picture ran = World(frame, units, null, null, camera, 1, before(), Of(at));
            seen++;
            return (still, ran);
        }
        SimSnapshot Behind() => Of(at - new Vector3(0.01f, 0, 0));
        var (still, ran) = From(Vector3.UnitZ, at + new Vector3(0, tread.Y, 0), Behind); // its right side
        Assert.InRange(Shift(still, ran, (60, 66), (200, 18), (1, 0)), 1, 3);
        Assert.InRange(Shift(still, ran, (60, 96), (200, 18), (1, 0)), -3, -1);
        (still, ran) = From(Vector3.UnitX, at + new Vector3(0, tread.Y, tread.X), Behind);
        Assert.InRange(Shift(still, ran, (150, 70), (20, 40), (0, 1)), 1, 3);
        (still, ran) = From(Vector3.UnitZ, at + new Vector3(0, tread.Y, 0), () => Of(at, -0.01f / MathF.Abs(tread.X)));
        Assert.InRange(Shift(still, ran, (60, 66), (200, 18), (1, 0)), -3, -1);
    });

    /// <summary>By how many pixels along <paramref name="way"/> the lines across it moved, less than half the way from one to the next.</summary>
    static int Shift(Picture from, Picture to, (int X, int Y) corner, (int X, int Y) size, (int X, int Y) way)
    {
        int Step(Picture p, int x, int y) => p[x + way.X, y + way.Y].B - p[x - way.X, y - way.Y].B;
        return Enumerable.Range(-4, 9).MinBy(s => Enumerable.Range(0, size.X * size.Y).Sum(i =>
        {
            int x = corner.X + i % size.X, y = corner.Y + i / size.X;
            return Math.Abs(Step(to, x + s * way.X, y + s * way.Y) - Step(from, x, y));
        }));
    }

    /// <summary>(VK7) <c>--gallery</c>: models that no blueprint of the game has are drawn in the calls of the units, each under its own number.</summary>
    [Fact]
    public void TheGalleryStandsBesideTheUnits() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        var gallery = new UnitGallery(Flat);
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, [], gallery.Blueprints);
        Assert.Equal(units.Pool.FirstExtra + gallery.Things.Length, units.Pool.Count);
        for (int i = 0; i < gallery.Things.Length; i++)
            Assert.Equal((i, ModelMesh.Of(gallery.Blueprints[i]).Row.Radius), (i, units.Pool[units.Pool.FirstExtra + i].Radius));
        Picture empty = World(frame, units, Tick(1)), full = World(frame, units, null, rows => gallery.AddTo(rows, units.Pool, 2, 1), Tick(2));
        Assert.Equal(gallery.Things.Length, units.OfFrame.Count);
        Assert.InRange(Changed(empty, full), 400, 30000);
    });
}
