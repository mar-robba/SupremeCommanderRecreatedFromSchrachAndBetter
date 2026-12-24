using System.Numerics;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(VK7) Trees and rocks from game to game, on the processor-only driver: map, sky, sun and all passes of <see cref="ScenePasses"/>.</summary>
[Collection("HotkeyTable")] // the window, FrameView and the biome are shared by the whole process
public class ScenePropsTests
{
    private const int Width = 320, Height = 180, Side = 128;
    private static readonly Terrain Flat = new(Side, Side, Enumerable.Repeat(10f, (Side + 1) * (Side + 1)).ToArray(), 0f, [], [new Vector2(20, 20), new Vector2(100, 100)], 1);

    /// <summary>The same forest in every game: a third of it is in the fog of war at the start.</summary>
    private static PropView[] Forest(int count)
    {
        var random = new Random(5);
        return [.. Enumerable.Range(1, count).Select(id => new PropView
        {
            Id = id, Bp = -1, Kind = id % 5 == 0 ? PropKind.Rock : PropKind.Tree, Variant = (byte)random.Next(4), Heading = random.NextSingle() * 6, Radius = 0.5f + random.NextSingle(),
            Pos = new Vector3(34 + random.NextSingle() * 60, 10, 34 + random.NextSingle() * 60), Mass = 10, MassMax = 10,
        })];
    }

    private static bool Seen(PropView p) => p.Id % 3 != 0;

    private static PropView At(PropView p, int tick)
    {
        if (p.Kind != PropKind.Tree || tick < 100) return p;
        bool falls = p.Id % 4 == 0, burns = p.Id % 3 != 1;
        if (falls) (p.Flags, p.FallTick, p.FallHeading, p.StateTick) = (p.Flags | PropFlags.Fallen, 95, p.Id, 95);
        if (burns) (p.Flags, p.StateTick, p.BurnEnd) = (p.Flags | (tick < 200 ? PropFlags.Burning : PropFlags.Burnt), tick < 200 ? 90 : 200, 200);
        return p;
    }

    private sealed class Game(VulkanFrame frame, Biome biome, bool near = false) : IDisposable
    {
        private readonly SceneMap _map = frame.Scene.Load(Flat, biome);
        private readonly SnapshotMirror _mirror = new();
        private long _seq;

        public PropRows Rows => _map.Props!.Rows;

        /// <summary>One frame at a tick, after a snapshot that holds all trees or only those that changed.</summary>
        public Picture Show(int tick, PropView[] props, bool all, UnitPass? units = null, PoseTable? poses = null, SimSnapshot? withUnits = null)
        {
            var now = new SimSnapshot
            {
                Tick = tick, PropsFull = all, FogFull = true, PropBaseSeq = _seq, StreamSeq = ++_seq, Props = props, PropCount = props.Length, PropRemoved = [],
            };
            Assert.True(_mirror.Apply(now));
            var camera = new Camera3 { Position = near ? new(54, 24, 70) : new(64, 44, 100), Target = new(64, 10, 64), Up = Vector3.UnitY, FovY = 45, Projection = Projection.Perspective };
            return InterfaceSheetTests.Frame(frame, () =>
            {
                FrameView.Of(camera, CameraZoomMath.DefaultNear, CameraZoomMath.Far, Width, Height);
                Atmosphere.Update(Vector3.Distance(camera.Position, camera.Target));
                Atmosphere.Time = 3; // the clouds and the flicker of the fire
                _map.Props!.Update(_mirror, null, now, 0, FrameView.Current, null);
                if (units != null)
                {
                    poses!.Build(withUnits!, null);
                    units.Update(poses, withUnits!);
                }
                frame.Scene.Record(frame, _map, camera, CameraZoomMath.DefaultNear, part: 1, units);
            });
        }

        public void Dispose() => _map.Dispose();
    }

    private static int Changed(Picture a, Picture b)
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

    /// <summary>Ten games, each in another biome: green, on fire, burnt, and (a replay) back to the start; then the burnt forest as a saved game that
    /// is loaded. The second game of a biome looks like its first, nothing is left on the card, no pipeline is made after loading (Run fails on one).</summary>
    [Fact]
    public void AGameLeavesNothingForTheNext() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        PropView[] forest = Forest(1400);
        PropView[] Now(int tick) => [.. forest.Select(p => At(p, tick))];
        using (frame.Scene.Load(Flat, Biome.Temperate, deposits: false)) { } // the menu's map
        using (var first = new Game(frame, Biome.Temperate)) first.Show(1, forest, all: true); // brings what the program keeps: the targets of the world
        int before = frame.Device.LiveResourceCount;
        var games = new Picture[10][];
        for (int i = 0; i < games.Length; i++)
        {
            Biome biome = Biomes.All[i % Biomes.All.Length];
            PropView[] start = [.. forest.Where(Seen)];
            using (var game = new Game(frame, biome))
            {
               Picture green = game.Show(10, start, all: true);
                int room = game.Rows.Room;
                Picture seen = game.Show(20, forest, all: false); // the third that was in the fog: the buffer grows, all rows are sent again
                Assert.True(game.Rows.Room > room && game.Rows.Count == forest.Length, "the buffer did not have to grow");
                Picture fire = game.Show(130, Now(130), all: false); // only what changed is sent
                Assert.NotEmpty(game.Rows.Burning(130));
                Picture burnt = game.Show(600, Now(600), all: false), again = game.Show(10, start, all: true);
                games[i] = [green, fire, burnt];
                Assert.Equal(green.Rgba, again.Rgba);
                Assert.InRange(Changed(seen, fire), 1000, Width * Height);
               Assert.InRange(Changed(fire, burnt), 1000, Width * Height);
            }
            Assert.Equal(before, frame.Device.LiveResourceCount);
            if (i >= Biomes.All.Length)
            {
                for (int k = 0; k < 3; k++) Assert.Equal(games[i - Biomes.All.Length][k].Rgba, games[i][k].Rgba);
                continue;
            }
            using (var loaded = new Game(frame, biome)) Assert.Equal(games[i][2].Rgba, loaded.Show(600, Now(600), all: true).Rgba);
            Assert.Equal(before, frame.Device.LiveResourceCount);
            if (i > 0) Assert.InRange(Changed(games[i - 1][0], games[i][0]), 1000, Width * Height);
        }
    });

    private static PropView[] OneTree => [new PropView { Id = 1, Bp = -1, Kind = PropKind.Tree, Variant = 2, Radius = 1.2f, Pos = new Vector3(64, 10, 64), Mass = 10, MassMax = 10 }];

    private static int Sum(Colour c) => c.R + c.G + c.B;

    /// <summary>The shadow of a large unit falls on the tree under it (a tree casts none): only pixels of the tree that the unit does not cover are counted.</summary>
    [Fact]
    public void TheShadowOfAUnitFallsOnATree() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame, Biome.Temperate, near: true);
        using UnitPass units = frame.Scene.LoadUnits(PoseTableTests.Db, Flat, ["uef"]);
        using var poses = new PoseTable(PoseTableTests.Db, Flat, 0);
        SimSnapshot fatboy = UnitSelectionTests.Few((PoseTableTests.Db.IndexOf("uef_x_fatboy"), new Vector3(64, 11, 64) + 9 * TerrainRenderer.SunDir)); // in the air: it is too low for the crown
        bool was = ShadowMap.Enabled;
        Picture ground, tree, open, shaded;
        try
        {
            ShadowMap.Enabled = false;
            (ground, tree) = (game.Show(10, [], all: true), game.Show(10, OneTree, all: true));
            open = game.Show(10, OneTree, all: true, units, poses, fatboy);
            ShadowMap.Enabled = true;
            shaded = game.Show(10, OneTree, all: true, units, poses, fatboy);
        }
        finally { ShadowMap.Enabled = was; }
        var (seen, darker) = (0, 0);
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (Sum(ground[x, y]) - Sum(tree[x, y]) is > -30 and < 30 || Sum(open[x, y]) != Sum(tree[x, y])) continue;
                seen++;
                if (Sum(shaded[x, y]) < Sum(open[x, y]) - 30) darker++;
            }
        Assert.True(seen > 50 && darker > seen / 4, $"{darker} of {seen} pixels of the tree are darker");
    });

    /// <summary>A light of an explosion falls on the tree, not only on the ground: the pixels of the tree alone are counted.</summary>
    [Fact]
    public void APointLightFallsOnATree() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using var game = new Game(frame, Biome.Temperate, near: true);
        var pictures = new Picture[3]; // the ground, the tree, the tree with a light
        for (int i = 0; i < 3; i++)
        {
            if (i == 2) Rendering.Lights.AddFrame(new Vector3(64, 13, 68), 12, new Vector3(3, 1, 0.3f));
            pictures[i] = game.Show(10, i == 0 ? [] : OneTree, all: true);
        }
        Rendering.Lights.Clear();
        var (tree, lit) = (0, 0);
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                Colour ground = pictures[0][x, y], dark = pictures[1][x, y], bright = pictures[2][x, y];
                if (Sum(ground) - Sum(dark) is > -30 and < 30) continue;
                tree++;
                if (bright.R > dark.R + 25) lit++;
            }
        Assert.True(tree > 50 && lit > tree / 4, $"{lit} of {tree} pixels of the tree are brighter");
    });

    /// <summary>A real game's fog: a tree on ground that nobody has seen is dark, one beside the player's commander has its own colors.</summary>
    [Fact]
    public void TheFogOfWarLiesOnATree() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        var sim = GameSession.CreateSimulation(ShieldsDrawTests.Db, new GameConfig { Seed = 3, MapSize = 256 }, out int local);
        for (int i = 0; i < 20; i++) sim.Step(); // who sees what is worked out as the game runs
        Terrain land = sim.World.Terrain;
        var (context, _) = ShieldsDrawTests.Game(sim, local, fog: true);
        using var asInTheGame = new ShieldsDrawTests.OnVulkan(); // before the fog: its Dispose asks too
        using var fog = new FogRenderer(context, enabled: true);
        using SceneMap map = frame.Scene.Load(land, context.Biome);

        Picture Show(Vector3 place, bool tree, bool dark)
        {
            fog.SetEnabled(dark);
            fog.Update(context.Snapshots, keys: false);
            Assert.Equal(dark, fog.Active);
            PropView[] props = tree ? [new PropView { Id = 1, Bp = -1, Kind = PropKind.Tree, Variant = 2, Radius = 1.2f, Pos = place, Mass = 10, MassMax = 10 }] : [];
            var now = new SimSnapshot { Tick = 1, PropsFull = true, FogFull = true, StreamSeq = 1, Props = props, PropCount = props.Length, PropRemoved = [] };
            var mirror = new SnapshotMirror();
            Assert.True(mirror.Apply(now));
            var camera = new Camera3 { Position = place + new Vector3(0, 14, 10), Target = place, Up = Vector3.UnitY, FovY = 45, Projection = Projection.Perspective };
            return InterfaceSheetTests.Frame(frame, () =>
            {
                FrameView.Of(camera, CameraZoomMath.DefaultNear, CameraZoomMath.Far, Width, Height);
                Atmosphere.Update(Vector3.Distance(camera.Position, camera.Target));
                Atmosphere.Time = 3;
                map.Props!.Update(mirror, null, now, 0, FrameView.Current, null);
                frame.Scene.Record(frame, map, camera, CameraZoomMath.DefaultNear, part: 1);
            });
        }

        // How bright the pixels of the tree are in the fog, beside the same pixels without fog.
        float Light(Vector2 at)
        {
            var place = new Vector3(at.X, land.GetHeight(at.X, at.Y), at.Y);
            Picture bare = Show(place, tree: false, dark: false), clear = Show(place, tree: true, dark: false), foggy = Show(place, tree: true, dark: true);
            var (pixels, with, without) = (0, 0, 0);
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    Colour a = clear[x, y], b = foggy[x, y];
                    if (a == bare[x, y]) continue;
                    (pixels, with, without) = (pixels + 1, with + b.R + b.G + b.B, without + a.R + a.G + a.B);
                }
            Assert.True(pixels > 500, $"no tree at {at}: {pixels} pixels");
            return (float)with / without;
        }
        Vector2 own = ShieldsDrawTests.Commander(sim, local), enemy = land.StartPositions.MaxBy(p => Vector2.Distance(p, own));
        float seen = Light(own + new Vector2(6, 0)), unseen = Light(enemy);
        Assert.True(seen is > 0.99f and < 1.01f && unseen < 0.6f, $"beside the commander {seen}, on ground nobody has seen {unseen}");
    });
}
