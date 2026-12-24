using System.Numerics;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(VK7) Wrecks in the picture, on the processor-only driver, with all passes of <see cref="ScenePasses"/>: on land, over deep water, hidden, reclaimed.</summary>
[Collection("HotkeyTable")] // the window, FrameView and the biome are shared by the whole process
public class SceneWrecksTests
{
    private const int Width = 320, Height = 180, Side = 128;
    private static readonly BlueprintDb Db = ShieldsDrawTests.Db;
    /// <summary>Land on the left, the ground of a sea on the right.</summary>
    private static readonly Terrain Coast = new(Side, Side, [.. Enumerable.Range(0, (Side + 1) * (Side + 1)).Select(i => i % (Side + 1) < 64 ? 10f : 0f)], 8f, [], [new Vector2(20, 20), new Vector2(100, 100)], 1);

    private static int Model(Func<UnitBlueprint, bool> which) => Enumerable.Range(0, Db.Count).First(i => which(Db[i]));

    private static PropView Wreck(int id, int bp, float x, float y, float z) => new()
        { Id = id, Bp = bp, Kind = PropKind.Wreck, Heading = 0.7f, Radius = 1.5f, Pos = new(x, y, z), Mass = 10, MassMax = 10 };

    private static int Changed(Picture a, Picture b, int from = 0, int to = Width)
    {
        int changed = 0;
        for (int y = 0; y < Height; y++)
            for (int x = from; x < to; x++)
                if (Math.Abs(a[x, y].R - b[x, y].R) + Math.Abs(a[x, y].G - b[x, y].G) + Math.Abs(a[x, y].B - b[x, y].B) > 30) changed++;
        return changed;
    }

    [Fact]
    public void AWreckIsSeenAsItsRowSays() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        int tank = Model(b => !b.IsStructure && b.Movement.Layer == MotionLayer.Land && b.Weapons.Length > 0), ship = Model(b => b.Movement.Layer == MotionLayer.Water && b.Weapons.Length > 0);
        // A tank, a rubble heap; a ship that sinks where the sea is 8 deep.
        PropView onLand = Wreck(1, tank, 58, 10, 62), rubble = Wreck(2, -1, 54, 10, 66), sinks = Wreck(3, ship, 74, 0, 64);
        using var pool = new MeshPool(frame.Device, Db);
        _ = (pool[tank].LevelCount, pool[ship].LevelCount, pool[pool.Rubble].LevelCount);
        using (frame.Scene.Load(Coast, Biome.Temperate, deposits: false)) { }

        // Shown at a tick after they appeared at tick 100, on a map of its own; the last frame of three, so that a list is reused too.
        Picture Show(PropView[] wrecks, int tick, float shown = 1, bool old = false, UnitPass? units = null)
        {
            using SceneMap map = frame.Scene.Load(Coast, Biome.Temperate, deposits: false);
            map.Wrecks = new SceneWrecks(frame.Device, pool, Coast) { DeathShows = (_, _, _) => shown };
            var mirror = new SnapshotMirror();
            SimSnapshot Snapshot(long seq, PropView[] props) => new() { Tick = 100, PropsFull = seq == 1, FogFull = true, PropBaseSeq = seq - 1, StreamSeq = seq, Props = props, PropCount = props.Length, PropRemoved = [] };
            if (!old) { Assert.True(mirror.Apply(Snapshot(1, []))); map.Wrecks.Rows.Follow(mirror, 99); }
            Assert.True(mirror.Apply(Snapshot(old ? 1 : 2, wrecks)));
            map.Wrecks.Rows.Follow(mirror, 100);
            var camera = new Camera3 { Position = new(64, 34, 84), Target = new(64, 8, 64), Up = Vector3.UnitY, FovY = 45, Projection = Projection.Perspective };
            Picture? picture = null;
            for (int i = 0; i < 3; i++)
                picture = InterfaceSheetTests.Frame(frame, () =>
                {
                    FrameView.Of(camera, CameraZoomMath.DefaultNear, CameraZoomMath.Far, Width, Height);
                    Atmosphere.Update(Vector3.Distance(camera.Position, camera.Target));
                    Atmosphere.Time = 3;
                    map.Wrecks.Update(mirror, 100, tick, 0, FrameView.Current, null);
                    frame.Scene.Record(frame, map, camera, CameraZoomMath.DefaultNear, part: 1, units);
                });
            Assert.Equal(0, map.Wrecks.Sent.Rows); // the rows went in the first of the three
            Assert.Equal(0, map.Wrecks.Sent.Lists);
            return picture!;
        }

        PropView[] all = [onLand, rubble, sinks];
        Picture none = Show([], 400), fresh = Show(all, 101);
        if (Environment.GetEnvironmentVariable("RTS_WRECK_PICTURES") is { } folder) // to look at them
            foreach (var (name, picture) in new[] { ("none", none), ("fresh", fresh), ("sinking", Show(all, 150)), ("cold", Show(all, 400)) }) Png.Save(picture, Path.Combine(folder, name + ".png"));
        int resources = frame.Device.LiveResourceCount;
        Assert.Equal(fresh.Rgba, Show(all, 101).Rgba); // the same twice, and nothing is left on the card
        Assert.Equal(resources, frame.Device.LiveResourceCount);
        int land = Changed(none, fresh, 0, 160), sea = Changed(none, fresh, 160);
        Assert.True(land > 150 && sea > 150, $"fresh: {land} pixels on land, {sea} at sea");
        Assert.InRange(Changed(none, Show(all, 101, shown: 0)), 0, 5); // the death sequence of their units still plays
        Assert.InRange(Changed(fresh, Show(all, 101, shown: 0.5f)), 100, land + sea); // half of the pixels
        Picture cold = Show(all, 400);
        Assert.InRange(Changed(none, cold, 160), 0, 5); // sunk
        int Glowing(Picture picture) => Enumerable.Range(0, Width * Height).Count(i => picture[i % Width, i / Width] is { R: > 180, G: < 140, B: < 100 });
        Assert.True(Glowing(fresh) > 20 && Glowing(cold) == 0, $"glowing cracks: {Glowing(fresh)} pixels fresh, {Glowing(cold)} cold");
        Assert.Equal(Show(all, 5000).Rgba, Show(all, 100, old: true).Rgba); // a loaded game: neither glows nor sinks again
        Assert.InRange(Changed(cold, Show([onLand with { Mass = 2 }, rubble with { Mass = 2 }], 400), 0, 160), 60, Width * Height); // reclaimed: deeper in the ground and gray

        // They shade themselves and the ground beside them, where no pixel is theirs. The sun's shadow is drawn only with a list of units: an empty one.
        using UnitPass nobody = frame.Scene.LoadUnits(Db, Coast, []);
        using var poses = new PoseTable(Db, Coast, 0);
        PropView[] factory = [Wreck(4, Model(b => b.IsStructure && b.Has(UnitCategory.Factory)), 54, 10, 64) with { Radius = 4 }]; // a tall one: a tank's shadow is a dozen pixels here
        SimSnapshot empty = UnitSelectionTests.Few();
        poses.Build(empty, null);
        nobody.Update(poses, empty);
        bool was = ShadowMap.Enabled;
        Picture bare, open, shaded;
        try
        {
            ShadowMap.Enabled = false;
            (bare, open) = (Show([], 400, units: nobody), Show(factory, 400, units: nobody));
            ShadowMap.Enabled = true;
            shaded = Show(factory, 400, units: nobody);
        }
        finally { ShadowMap.Enabled = was; }
        int Light(Picture picture, int i) => picture[i % Width, i / Width] is var c ? c.R + c.G + c.B : 0;
        int[] darker = [.. Enumerable.Range(0, Width * Height).Where(i => Light(shaded, i) < Light(open, i) - 30)];
        int beside = darker.Count(i => bare[i % Width, i / Width].Equals(open[i % Width, i / Width]));
        Assert.True(darker.Length > 50 && beside > 15, $"in the shadow: {darker.Length} pixels, {beside} of them on the ground");
    });
}
