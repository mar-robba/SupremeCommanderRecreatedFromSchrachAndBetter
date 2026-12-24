using System.Numerics;
using Rts.Client.Rendering;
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
    internal static Picture World(VulkanFrame frame, UnitPass? units, StationDrones? drones, Action<FrameUnits>? more, params SimSnapshot[] ticks)
    {
        using SceneMap map = frame.Scene.Load(Flat, Biome.Temperate, deposits: false);
        using var poses = new PoseTable(Db, Flat, 0);
        var camera = new Camera3 { Position = new(64, 24, 76), Target = new(64, 10, 64), Up = Vector3.UnitY, FovY = 45, Projection = Projection.Perspective };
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
                    SpecialUnits.Collect(units, poses, i > 0 ? ticks[i - 1] : null, ticks[i], 1, Atmosphere.Time, drones, null);
                    more?.Invoke(units.OfFrame);
                }
                frame.Scene.Record(frame, map, camera, CameraZoomMath.DefaultNear, part: 1, units);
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
