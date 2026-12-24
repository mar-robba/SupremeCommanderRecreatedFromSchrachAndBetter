using System.Numerics;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Scene;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;
using static Rts.Client.Tests.EffectsDrawTests;

namespace Rts.Client.Tests;

/// <summary>(VK6) The domes of the shields: the rules of <see cref="ShieldRenderer.Collect"/>, and <see cref="ShieldsDraw"/> on the processor-only driver, without a window.</summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
public class ShieldsDrawTests
{
    internal static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private static ShieldRow Dome(Vector3 center, float radius, float flash = 0)
    {
        var row = new ShieldRow { Center = center, Radius = radius, HeightScale = 0.8f, Tint = new Vector3(1, 0, 0), Shown = 1, Health = 1, Flash = flash };
        ((Span<Vector4>)row.Struck).Fill(new Vector4(0, 0, 0, -1));
        return row;
    }

    private static Picture Frame(VulkanFrame frame, SceneMap map, Camera3 camera, params ShieldRow[]? rows)
    {
        GameWindow.BeginFrame();
        FrameView.Of(camera, 0.5f, 5000, Width, Height);
        Atmosphere.Update(Vector3.Distance(camera.Position, camera.Target));
        Atmosphere.Time = 1; // the lattice of a dome moves with it
        if (rows != null) frame.Scene.ShieldsDraw.Upload(rows);
        bool bloom = PostFx.Bloom;
        PostFx.Bloom = false; // the light of a dome stays where the dome is
        try { frame.Scene.Record(frame, map, camera, 0.5f, 0); }
        finally { PostFx.Bloom = bloom; }
        Picture picture = frame.ReadScreen();
        GameWindow.EndFrame();
        return picture;
    }

    private static int Apart(Picture a, Picture b, int x, int y) => Math.Max(Math.Abs(a[x, y].R - b[x, y].R), Math.Max(Math.Abs(a[x, y].G - b[x, y].G), Math.Abs(a[x, y].B - b[x, y].B)));

    /// <summary>How far before the ground a wall of the dome is seen through a point of the screen, the best of the two; below 0: none. Its own arithmetic, not the shader's.</summary>
    private static float BeforeTheGround(Camera3 camera, ShieldRow dome, float x, float y)
    {
        Vector3 ahead = Vector3.Normalize(camera.Target - camera.Position), right = Vector3.Normalize(Vector3.Cross(ahead, camera.Up)), up = Vector3.Cross(right, ahead);
        float tan = MathF.Tan(camera.FovY * MathF.PI / 360);
        Vector3 ray = ahead + right * ((x / Width * 2 - 1) * tan * Width / Height) + up * ((1 - y / Height * 2) * tan);
        var squeeze = new Vector3(1, 1 / dome.HeightScale, 1) / dome.Radius;
        Vector3 from = (camera.Position - dome.Center) * squeeze, way = ray * squeeze;
        float a = way.LengthSquared(), b = Vector3.Dot(from, way), c = b * b - a * (from.LengthSquared() - 1);
        if (c < 0) return -9;
        float ground = 1e6f;
        for (float t = 0; t < 200; t += 0.05f)
        {
            Vector3 place = camera.Position + ray * t;
            if (place.X is >= 0 and <= 64 && place.Z is >= 0 and <= 64 && place.Y < HeightAt(place.X)) { ground = t; break; }
        }
        float best = -9;
        foreach (float t in (float[])[(-b - MathF.Sqrt(c)) / a, (-b + MathF.Sqrt(c)) / a]) if (t > 0.4f) best = MathF.Max(best, t < 0.6f ? 0 : ground - t); // at the near plane: either
        return best;
    }

    /// <summary>From outside, from above, from inside, with one wall behind the camera, and with only a part of it on the screen.</summary>
    [Theory]
    [InlineData(32, 45, 62, 32, 10, 32)]
    [InlineData(32, 70, 32, 32, 10, 32)]
    [InlineData(30, 14, 34, 45, 13, 20)]
    [InlineData(32, 15, 43.5f, 32, 11, 20)]
    [InlineData(50, 22, 50, 54, 10, 20)]
    public void ADomeShowsWhereItStandsBeforeTheGroundAndNowhereElse(float x, float y, float z, float toX, float toY, float toZ) => OnTheMap((frame, map) =>
    {
        ShieldRow dome = Dome(new Vector3(32, 11, 32), 12, flash: 1);
        Camera3 camera = From(new Vector3(x, y, z), new Vector3(toX, toY, toZ));
        Frame(frame, map, camera); // the haze of a biome comes with its second frame
        Picture without = Frame(frame, map, camera), with = Frame(frame, map, camera, dome), again = Frame(frame, map, camera, dome);
        Assert.Equal(with.Rgba, again.Rgba);
        Assert.Equal(without.Rgba, Frame(frame, map, camera).Rgba); // the rows of a frame are gone with it
        var (seen, unseen) = (0, 0);
        for (int j = 2; j < Height; j += 5)
            for (int i = 2; i < Width; i += 5)
            {
                float[] round = [BeforeTheGround(camera, dome, i - 1.5f, j - 1.5f), BeforeTheGround(camera, dome, i + 2.5f, j - 1.5f), BeforeTheGround(camera, dome, i - 1.5f, j + 2.5f), BeforeTheGround(camera, dome, i + 2.5f, j + 2.5f)];
                int apart = Apart(with, without, i, j);
                if (round.Min() > 0.8f) { seen++; Assert.True(apart >= 6, $"no dome at {i}, {j}: {apart}"); }
                else if (round.Max() < -0.4f) { unseen++; Assert.True(apart == 0, $"a dome at {i}, {j}: {apart}, {round.Max()}"); }
            }
        Assert.True(seen > 100, $"{seen} places with a dome, {unseen} without");
    });

    /// <summary>A top 0.35 over the ground has half its strength: no hard line where a dome meets something solid.</summary>
    [Fact]
    public void TheEdgeAtTheGroundIsSoft() => OnTheMap((frame, map) =>
    {
        var ground = new Vector3(12, Ground, 32);
        Camera3 above = From(ground + new Vector3(0, 30, 0), ground);
        Vector3 Top(float over, float shown)
        {
            ShieldRow dome = Dome(ground + new Vector3(0, over - 8, 0), 10, flash: 1);
            dome.Shown = shown;
            return At(Frame(frame, map, above, dome), above, ground);
        }
        Vector3 none = Top(-0.1f, 1), half = Top(0.35f, 1), expected = Top(2, 0.5f), whole = Top(2, 1);
        Assert.True(Vector3.Distance(half, expected) < 5, $"0.35 over the ground {half}, half a dome {expected}, none {none}, whole {whole}");
        Assert.True(whole.X - half.X > 15 && half.X - none.X > 15, $"none {none}, half {half}, whole {whole}");
    });

    [Fact]
    public void AHitShowsOnTheSideThatWasStruckAndRunsOutward() => OnTheMap((frame, map) =>
    {
        ShieldRow dome = Dome(new Vector3(32, 11, 32), 14);
        Vector3 OnDome(float turn) => dome.Center + new Vector3(MathF.Sin(turn) * 0.8f, 0.6f * dome.HeightScale, MathF.Cos(turn) * 0.8f) * dome.Radius; // turn 0: toward the camera
        Vector3 struck = OnDome(-0.8f), other = OnDome(0.8f), beside = OnDome(-0.1f);
        ShieldRow At_(float seconds) { ShieldRow row = dome; row.Struck[3] = new Vector4(struck, seconds); return row; }
        Picture calm = Frame(frame, map, Slanted, dome), now = Frame(frame, map, Slanted, At_(0)), later = Frame(frame, map, Slanted, At_(Vector3.Distance(struck, beside) / 16)), gone = Frame(frame, map, Slanted, At_(-1));
        float More(Picture picture, Vector3 place) => (At(picture, Slanted, place) - At(calm, Slanted, place)).Length();
        Assert.True(More(now, struck) > 60 && More(now, other) < 2 && More(now, beside) < 5, $"at once: there {More(now, struck)}, on the other side {More(now, other)}, beside {More(now, beside)}");
        Assert.True(More(later, beside) > 25 && More(later, other) < More(later, beside) / 3, $"later: there {More(later, struck)}, on the other side {More(later, other)}, beside {More(later, beside)}");
        Assert.Equal(calm.Rgba, gone.Rgba);
    });

    [Fact]
    public void ADomeThatIsHalfThereHasHalfItsStrength() => OnTheMap((frame, map) =>
    {
        ShieldRow whole = Dome(new Vector3(32, 11, 32), 14, flash: 0.5f), half = whole, none = whole;
        (half.Shown, none.Shown) = (0.5f, 0);
        Picture without = Frame(frame, map, Slanted);
        Vector3 top = whole.Center + new Vector3(0, whole.Radius * whole.HeightScale, 0);
        float More(ShieldRow row) => (At(Frame(frame, map, Slanted, row), Slanted, top) - At(without, Slanted, top)).Length();
        Assert.Equal(without.Rgba, Frame(frame, map, Slanted, none).Rgba);
        Assert.InRange(More(half) / More(whole), 0.35f, 0.65f);
        Assert.True(More(whole) > 20, $"{More(whole)}");
    });

    /// <summary>A real game's fog: nothing of a dome shows at the enemy's place, all of it at the player's.</summary>
    [Fact]
    public void TheFogOfWarHidesADome() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        var sim = GameSession.CreateSimulation(Db, new GameConfig { Seed = 3, MapSize = 256 }, out int local);
        for (int i = 0; i < 20; i++) sim.Step(); // who sees what is worked out as the game runs
        var (context, _) = Game(sim, local, fog: true);
        using var asInTheGame = new OnVulkan(); // before the fog: its Dispose asks too
        using var fog = new FogRenderer(context, enabled: true);
        fog.Update(context.Snapshots, keys: false);
        using SceneMap map = frame.Scene.Load(sim.World.Terrain, context.Biome, deposits: false);
        int Changed(Vector2 at)
        {
            var place = new Vector3(at.X, sim.World.Terrain.GetSurfaceHeight(at), at.Y);
            Camera3 above = From(place + new Vector3(0, 40, 0), place);
            Picture without = Frame(frame, map, above), with = Frame(frame, map, above, Dome(place, 8, flash: 1));
            return Enumerable.Range(0, Width * Height).Count(i => Apart(without, with, i % Width, i / Width) > 0);
        }
        Vector2 own = sim.World.Terrain.StartPositions[0], enemy = sim.World.Terrain.StartPositions[1];
        if (Vector2.Distance(own, Commander(sim, local)) > Vector2.Distance(enemy, Commander(sim, local))) (own, enemy) = (enemy, own);
        Assert.True(fog.Active);
        Assert.Equal(0, Changed(enemy));
        Assert.True(Changed(own) > 3000, $"{Changed(own)} at {own}, the commander at {Commander(sim, local)}");
        fog.SetEnabled(false);
        Assert.True(Changed(enemy) > 3000, $"without fog of war {Changed(enemy)}");
    });

    /// <summary><see cref="Gfx.Vulkan"/> as with <c>--gfx vk</c>: without it the fog of war calls raylib, which has no window here and ends the process.</summary>
    internal sealed class OnVulkan : IDisposable
    {
        public OnVulkan() => Set(true);
        public void Dispose() => Set(false);
        private static void Set(bool on) => typeof(Gfx).GetProperty(nameof(Gfx.Vulkan))!.GetSetMethod(nonPublic: true)!.Invoke(null, [on]);
    }

    internal static Vector2 Commander(Simulation sim, int army)
    {
        SimSnapshot first = new SimRunner(sim).TakeLatest()!;
        for (int i = 0; i < first.UnitCount; i++) if (first.Units[i].Army == army) return new Vector2(first.Units[i].Pos.X, first.Units[i].Pos.Z);
        throw new InvalidOperationException("no commander");
    }

    internal static (GameContext Context, SimSnapshot First) Game(Simulation sim, int local, bool fog)
    {
        var (runner, snapshots) = GameSession.Watch(sim, local, new ClientOptions { NoFog = !fog }, replay: false, observer: false);
        snapshots.Poses = new PoseTable(Db, sim.World.Terrain);
        return (new GameContext
        {
            Db = Db, Terrain = sim.World.Terrain, Runner = runner, Snapshots = snapshots, Camera = new RtsCamera(sim.World.Terrain), TerrainRenderer = null!, Feedback = new FeedbackMarkers(), LocalArmy = local,
        }, snapshots.Current);
    }

    /// <summary>Where nobody brings domes (the studio), those of the frame before are gone.</summary>
    [Fact]
    public void AFrameThatBringsNoDomesShowsNone() => OnTheMap((frame, map) =>
    {
        Picture without = Frame(frame, map, Slanted), with = Frame(frame, map, Slanted, Dome(new Vector3(32, 11, 32), 8)), after = Frame(frame, map, Slanted, rows: null);
        Assert.Contains(Enumerable.Range(0, Width * Height), i => Apart(without, with, i % Width, i / Width) > 20);
        Assert.Equal(without.Rgba, after.Rgba);
    });

    /// <summary>From the middle of a ball every wall is seen head on: no rim there, and no pixel without a number because of the rounding.</summary>
    [Fact]
    public void FromItsMiddleADomeIsAnEvenVeil() => OnTheMap((frame, map) =>
    {
        ShieldRow ball = Dome(new Vector3(32, 40, 32), 8) with { HeightScale = 1 };
        Camera3 middle = From(ball.Center, new Vector3(45, 30, 32));
        Picture without = Frame(frame, map, middle), with = Frame(frame, map, middle, ball);
        int darker = 0, brighter = 0;
        for (int i = 0; i < Width * Height; i++)
        {
            int more = with[i % Width, i / Width].R - without[i % Width, i / Width].R;
            if (more < -2) darker++;
            if (more > 60) brighter++;
        }
        Assert.True(darker == 0 && brighter == 0, $"darker {darker}, brighter {brighter}");
        Assert.True(Enumerable.Range(0, Width * Height).Count(i => Apart(without, with, i % Width, i / Width) > 0) > Width * Height * 9 / 10);
    });

    [Fact]
    public void MoreDomesThanTheRoomHoldsGrowItOnceAndAllocateNothingWarm() => OnTheMap((frame, map) =>
    {
        ShieldRow[] rows = [.. Enumerable.Range(0, 100).Select(i => Dome(new Vector3(i % 10 * 6, 11, i / 10 * 6), 3))];
        Frame(frame, map, Slanted, rows[0]);
        int before = frame.Device.LiveResourceCount;
        for (int i = 0; i < 4; i++) Frame(frame, map, Slanted, rows);
        Assert.Equal(before, frame.Device.LiveResourceCount);
        GameWindow.BeginFrame();
        Assert.Equal(0, Allocations.Of(() => frame.Scene.ShieldsDraw.Upload(rows)));
        frame.Scene.Record(frame, map, Slanted, 0.5f, 0);
        GameWindow.EndFrame();
    });

    /// <summary>The rules that both ways to draw share: when a dome is there, how much of it, where it was struck, in which order.</summary>
    [Fact]
    public void ADomeComesFadesAndRemembersItsHits()
    {
        var sim = GameSession.CreateSimulation(Db, new GameConfig { Seed = 3, MapSize = 256 }, out int local);
        var (context, snapshot) = Game(sim, local, fog: false);
        FrameView.Of(From(new Vector3(100, 60, 160), new Vector3(100, 10, 100)), 0.5f, 5000, Width, Height);
        using var shields = new ShieldRenderer(context);
        int free = Array.IndexOf(snapshot.SlotToView, -1);
        Assert.True(free >= 0, "a slot without a unit");
        ShieldView View(int gen, Vector3 center) => new() { Unit = free, Gen = gen, Center = center, Radius = 10, HeightScale = 1, HpFrac = 0.7f, Up = true };
        var (near, far) = (new Vector3(100, 10, 110), new Vector3(100, 10, 80));
        (snapshot.Shields[0], snapshot.Shields[1], snapshot.ShieldCount) = (View(1, near), View(2, far), 2);
        float passed = 0;
        ShieldRow[] After(float dt, params EffectEvent[] effects) { passed += dt; shields.Collect(dt, snapshot, 1, [.. effects]); return shields.Rows.ToArray(); }
        static EffectEvent Hit(Vector3 at) => new() { Kind = EffectKind.ShieldHit, Pos = at, Size = 1 };

        ShieldRow[] rows = After(0.1f);
        Assert.Equal([far, near], rows.Select(r => r.Center)); // the farthest first
        Assert.All(rows, r => Assert.Equal((1, 0, 0.7f), (r.Shown, r.Flash, r.Health)));
        Vector3 side = near + new Vector3(10, 0, 0);
        rows = After(0.1f, Hit(side), Hit(near + new Vector3(0, 40, 0)));
        Assert.Equal(new Vector4(side, 0.1f), rows[1].Struck[0]);
        Assert.Equal(-1, rows[1].Struck[1].W); // the other one was too far from both
        Assert.Equal(-1, rows[0].Struck[0].W);
        Assert.True(rows[1].Flash > 0 && rows[0].Flash == 0);
        Assert.Equal(0.6f, After(0.5f)[1].Struck[0].W, 0.001f);
        Assert.Equal(-1, After(0.6f)[1].Struck[0].W);

        snapshot.Shields[0].Up = false; // it collapses: a flash, then nothing
        rows = After(0.05f);
        Assert.True(rows[1].Flash > 0.8f && rows[1].Health == 0);
        float shown = rows[1].Shown;
        for (int i = 0; i < 100 && After(0.05f) is { Length: 2 } two; i++) { Assert.True(two[1].Shown <= shown); shown = two[1].Shown; }
        Assert.Equal([far], After(0.05f).Select(r => r.Center));
        snapshot.Shields[0].Up = true; // and it comes back, slowly
        Assert.InRange(After(0.05f)[1].Shown, 0.01f, 0.3f);
        Assert.InRange(After(0.4f)[1].Shown, 0.8f, 1);

        snapshot.ShieldCount = 1; // the far one is no longer told: its unit died, or went out of sight
        Assert.InRange(After(0.1f)[0].Shown, 0.4f, 0.7f);
        for (int i = 0; i < 100; i++) After(0.05f);
        Assert.Equal([near], After(0.05f).Select(r => r.Center));
        context.Runner.Paused = true;
        rows = After(5, Hit(side));
        Assert.Equal(new Vector4(side, 0), rows[0].Struck[1]); // the second place of the list, and no time goes by
    }
}
