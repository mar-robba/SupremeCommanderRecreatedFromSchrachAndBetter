using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;
using static Rts.Client.Tests.SceneUnitsTests;

namespace Rts.Client.Tests;

/// <summary>(R5) What is drawn from a unit's model and is no solid unit of the snapshot, in the picture of the world on the processor-only driver.</summary>
[Collection("HotkeyTable")] // the window, FrameView and the biome are shared by the whole process
public class SpecialUnitsTests
{
    static readonly BlueprintDb Db = PoseTableTests.Db;
    static readonly Vector3 Middle = new(64, 10, 64);

    static SimSnapshot Tick(int tick, params (int, Vector3)[] units)
    {
        SimSnapshot s = UnitSelectionTests.Few(units);
        s.Tick = tick;
        return s;
    }

    static SimSnapshot Remembered(int tick, int structure)
    {
        SimSnapshot s = Tick(tick);
        (s.Ghosts[0], s.GhostCount) = (new GhostView { Bp = structure, Pos = Middle }, 1);
        return s;
    }

    /// <summary>How much color there is, over the whole picture.</summary>
    static long Colorful(Picture a)
    {
        long sum = 0;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++) sum += Math.Max(a[x, y].R, Math.Max(a[x, y].G, a[x, y].B)) - Math.Min(a[x, y].R, Math.Min(a[x, y].G, a[x, y].B));
        return sum;
    }

    /// <summary>A structure that was seen once: it stands where the snapshot remembers it, half gray, and is gone as soon as the snapshot forgets it.</summary>
    [Fact]
    public void AStructureSeenOnceStandsWhereTheSnapshotRemembersIt() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        int factory = Db.IndexOf("uef_t1_land_factory");
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"]);
        units.SetArmies([new Colour(255, 40, 30, 255)]);
        Picture empty = World(frame, null), seen = World(frame, units, Tick(1, (factory, Middle))), remembered = World(frame, units, Remembered(2, factory));
        Assert.InRange(Changed(empty, remembered), 400, 40000);
        Assert.InRange(Changed(seen, remembered), 100, 40000);
        Assert.True(Colorful(remembered) < Colorful(seen), "what is remembered is as colorful as what is seen");
        Assert.InRange(Changed(empty, World(frame, units, Tick(3))), 0, 0);
    });

    /// <summary>One unit as it stands, and as <paramref name="change"/> makes it: how many pixels are not the empty map's, and what the lists hold.</summary>
    static (int Solid, int Other, int FromSolid) Beside(VulkanFrame frame, UnitPass units, int blueprint, Func<UnitView, UnitView> change)
    {
        SimSnapshot whole = Tick(1, (blueprint, Middle)), other = Tick(2, (blueprint, Middle));
        other.Units[0] = change(other.Units[0]);
        Picture empty = World(frame, null), solid = World(frame, units, whole), changed = World(frame, units, other);
        return (Changed(empty, solid), Changed(empty, changed), Changed(solid, changed));
    }

    /// <summary>What is being built is there up to its part, a hologram above, and throws no shadow; an upgrade grows round the old structure, which stays.</summary>
    [Fact]
    public void WhatIsBuiltGrowsFromTheGround() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        int factory = Db.IndexOf("uef_t1_land_factory"), next = Db.IndexOf("uef_t2_land_factory");
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"]);
        var (_, other, fromSolid) = Beside(frame, units, factory, unit => unit with { Flags = UnitFlags.UnderConstruction, BuildFrac = 0.4f });
        Assert.InRange(other, 400, 40000);
        Assert.InRange(fromSolid, 400, 40000);
        Assert.Equal((0, 1), units.Seen.Of(UnitWay.Rising));
        Assert.Equal(0, units.Shading.Units);

        Beside(frame, units, factory, unit => unit with { UpgradeBp = next, UpgradeFrac = 0.4f });
        Assert.Equal((2, 1), (units.Seen.Units, units.Shading.Units));
        Assert.Equal((1, 2), units.Seen.Of(UnitWay.Rising));
    });

    /// <summary>A cloaked unit of one's own is a shimmer: seen, but less than a solid one, and without a shadow.</summary>
    [Fact]
    public void ACloakedUnitShimmers() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"]);
        var (solid, cloaked, _) = Beside(frame, units, Db.IndexOf("uef_t1_land_factory"), unit => unit with { Status = UnitStatus.Cloaked });
        Assert.InRange(cloaked, 50, solid - 200);
        Assert.Equal((0, 1), units.Seen.Of(UnitWay.Cloaked));
        Assert.Equal(0, units.Shading.Units);
    });

    /// <summary>Deep water hides the solid unit, so it has a light of its own over the water; near the surface it has none. (No water in the picture here.)</summary>
    [Fact]
    public void WhoStandsDeepUnderWaterGlows() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        int walker = Db.IndexOf("cybran_x_megalith");
        Picture Under(float water, int glows, int bp)
        {
            var sea = new Terrain(128, 128, Enumerable.Repeat(10f, 129 * 129).ToArray(), water, [], [new Vector2(20, 20), new Vector2(100, 100)], 1);
            using UnitPass units = frame.Scene.LoadUnits(Db, sea, ["cybran"]);
            SimSnapshot tick = Tick(1, (bp, Middle));
            (tick.Units[0].Heading, tick.Units[0].TurretHeading) = (0.7f, 1.9f);
            Picture picture = World(frame, units, tick);
            foreach (UnitRow light in units.OfFrame.Rows)
            {
                Assert.Equal(1.9f, light.TurretYaw, 0.001f); // on the solid unit's turret, wherever the body looks
                Assert.Equal(Middle.Y + PoseRules.Bob(PoseRules.KindOf(Db[bp]), Atmosphere.Time, 0), light.Position.Y, 0.001f); // and it goes up and down with it
            }
            var (from, to) = units.Seen.Of(UnitWay.Cloaked);
            Assert.Equal((glows, 1), (to - from, units.Shading.Units));
            return picture;
        }
        Picture shallow = Under(12, 0, walker), deep = Under(22, 1, walker);
        Under(22, 1, Db.IndexOf("cybran_t1_sub"));
        Assert.InRange(Changed(shallow, deep), 100, 40000);
        Assert.True(Bright(deep) > Bright(shallow), "the light over a deep unit makes it darker");
    });

    static readonly DeathStart Falls = new() { Pos = Middle, End = Middle, EndTime = 0.1f, Vel = new(3, 0, 1), Heading = 0.7f, Height = 5, Radius = 4, Floor = 10, Water = 0, Seed = 0.3f, BlastDelay = 1 };

    /// <summary>Every kind of death, at every moment: a corner of the body and one of the turret stand where the matrices of <see cref="DeathAnim"/> put them.</summary>
    [Theory]
    [InlineData(DeathKind.AirCrash), InlineData(DeathKind.ShipSink), InlineData(DeathKind.Collapse), InlineData(DeathKind.BigFall), InlineData(DeathKind.CommanderFall)]
    public void TheDyingLieAsTheirSequenceSays(DeathKind kind)
    {
        DeathStart start = Falls with { Kind = kind, Pos = kind == DeathKind.AirCrash ? Middle + new Vector3(0, 20, 0) : Middle };
        DeathPlan plan = DeathAnim.Plan(start);
        var rows = new FrameUnits();
        for (int i = 0; i < 40; i++)
        {
            DeathPose pose = DeathAnim.Pose(plan, plan.Duration * i / 40);
            float turn = i * 0.4f - 3;
            UnitRow row = SpecialUnits.Dying(rows, pose, 3, 1, turn, kind == DeathKind.ShipSink);
            Matrix4x4 body = DeathAnim.Matrix(pose);
            var pressed = new Vector3(1, 1 - (row.Flags >> 16) / 65535f, 1);
            Vector3 corner = new(1, 2, 3);
            Assert.True(Vector3.Distance(Vector3.Transform(corner, body), row.Placed(corner * pressed)) < 0.001f, $"body at {i}");
            // The turret in the plane of the body: as Axes of units.glsl lays the row's yaw into it.
            Matrix4x4 straight = PoseRules.Body(default, row.Rotation);
            Vector3 shot = Vector3.TransformNormal(Vector3.UnitZ, PoseRules.Turret(straight, row.TurretYaw)), asked = Vector3.TransformNormal(Vector3.UnitZ, Matrix4x4.CreateRotationY(-turn) * DeathAnim.Matrix(pose with { Squash = 1 }));
            Assert.True(Vector3.Distance(asked, shot) < 0.01f, $"turret at {i}: {shot}, not {asked}");
            Assert.Equal(pose.Visible, row.Built);
        }
    }

    /// <summary>A falling structure is solid and throws its shadow, gets darker, and goes out in holes.</summary>
    [Fact]
    public void AFallenStructureBurnsAway() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        int factory = Db.IndexOf("uef_t1_land_factory");
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"]);
        Picture Fallen(int tick, float burnt, float visible) => World(frame, units, null, rows =>
            SpecialUnits.Dying(rows, new DeathPose { Pos = Middle, Squash = 1, Char = burnt, Visible = visible }, factory, 0, 0, sinks: false), Tick(tick));
        Picture empty = World(frame, null), whole = World(frame, units, Tick(1, (factory, Middle))), fresh = Fallen(2, 0, 1), black = Fallen(3, 1, 1);
        Assert.Equal((0, 1), units.Seen.Of(UnitWay.Burning));
        Assert.Equal(1, units.Shading.Units);
        Picture half = Fallen(4, 1, 0.5f), last = Fallen(5, 1, 0.02f);
        int all = Changed(empty, whole);
        Assert.InRange(Changed(empty, black), all / 2, all * 2);
        Assert.True(Bright(black) < Bright(fresh) && Bright(fresh) < Bright(whole), $"{Bright(black)} {Bright(fresh)} {Bright(whole)}");
        Assert.InRange(Changed(black, half), all / 10, all);
        Assert.InRange(Changed(whole, last), all / 4, all * 2);
        Assert.InRange(Changed(empty, Fallen(6, 1, 0.001f)), 0, all / 50); // its shadow goes with it
    });

    static long Bright(Picture a)
    {
        long sum = 0;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++) sum += a[x, y].R + a[x, y].G + a[x, y].B;
        return sum;
    }

    /// <summary>What a carrier holds: everything has a place, nothing stands in its neighbour, and what hangs is under the belly and no longer than the hull.</summary>
    [Fact]
    public void CargoHasRoom() => UnitGpu.Run(device =>
    {
        using var pool = new MeshPool(device, Db);
        var places = new (Vector3 At, float Scale)[CargoPlaces.Most];
        int[] land = [Db.IndexOf("uef_t1_tank"), Db.IndexOf("uef_t1_engineer")];
        foreach (var (id, count) in ((string, int)[])[("uef_t1_transport", 6), ("uef_t2_transport", 12)])
        {
            int carrier = Db.IndexOf(id);
            CargoUnitView[] cargo = [.. Enumerable.Range(0, count).Select(k => new CargoUnitView { Bp = land[k % 2], HealthFrac = 1 })];
            Assert.Equal(count, CargoPlaces.Of(pool, carrier, land: true, cargo, places));
            for (int k = 0; k < count; k++)
            {
                Vector3 Half(int i) => Db[cargo[i].Bp].Visual.Size * places[i].Scale / 2;
                Assert.Equal(pool[carrier].MinY + 0.03f, places[k].At.Y + pool[cargo[k].Bp].MaxY * places[k].Scale, 0.001f);
                Assert.InRange(MathF.Abs(places[k].At.Z) + Half(k).Z, 0, Db[carrier].Visual.Size.Z / 2);
                for (int i = 0; i < k; i++)
                {
                    Vector3 between = Vector3.Abs(places[k].At - places[i].At), touch = Half(k) + Half(i);
                    Assert.True(between.X >= touch.X || between.Z >= touch.Z, $"{id}: {i} and {k}");
                }
            }
        }
        int plane = Db.IndexOf("uef_t1_interceptor"), staging = Enumerable.Range(0, Db.Count).First(i => UnitModels.BaseShape(Db[i].Visual.Shape) == "air_staging");
        CargoUnitView[] parked = [.. Enumerable.Repeat(new CargoUnitView { Bp = plane, HealthFrac = 1 }, 5)];
        Assert.Equal(4, CargoPlaces.Of(pool, staging, land: false, parked, places)); // four pads
        Assert.Equal(4, places.Take(4).Select(p => p.At).Distinct().Count());
    });

    /// <summary>Tanks under a transport: in the picture and in the sun's map, and exactly as high as the transport that bobs in the air.</summary>
    [Fact]
    public void CargoHangsUnderItsTransport() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        int transport = Db.IndexOf("uef_t1_transport"), tank = Db.IndexOf("uef_t1_tank");
        SimSnapshot Loaded(int tick, int count)
        {
            SimSnapshot s = Tick(tick, (transport, Middle + new Vector3(0, 5, 0)));
            (s.CargoViews[0], s.CargoViewCount, s.CargoUnitCount) = (new CargoView { Unit = 0, Gen = 1, Layer = (byte)CargoLayer.Land, Count = count }, 1, count);
            for (int k = 0; k < count; k++) s.CargoUnits[k] = new CargoUnitView { Bp = tank, HealthFrac = 1 };
            return s;
        }
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"]);
        Picture without = World(frame, units, Loaded(1, 0)), with = World(frame, units, Loaded(2, 4));
        Assert.Equal((5, 5, 5), (units.OfFrame.Count, units.Seen.Units, units.Shading.Units)); // the transport is a row of the frame too: it has parts that move
        Assert.InRange(Changed(without, with), 50, 20000);
        UnitRow row = units.OfFrame.Rows[0];
        float top = row.Position.Y + units.Pool[tank].MaxY * row.Scale, belly = Middle.Y + 5 + PoseRules.Bob(PoseKind.Air, Atmosphere.Time, 0) + units.Pool[transport].MinY;
        Assert.Equal(belly + 0.03f, top, 0.001f);
    });

    /// <summary>Who stands on a ship stands on the ship of the shader, which <c>UnitTableTests</c> compares with the same rules.</summary>
    [Fact]
    public void ACarrierMovesAsItsRules()
    {
        for (int i = 0; i < 20; i++)
        {
            float heading = i * 0.7f, time = i * 3.1f;
            foreach (PoseKind kind in (PoseKind[])[PoseKind.Naval, PoseKind.Air, PoseKind.Structure])
            {
                var at = new UnitRow { Position = Middle, Scale = 1, Rotation = PoseRules.Rotation(heading, Vector3.UnitY) };
                UnitRow moved = SpecialUnits.Moving(at, new ModelRow { Kind = (uint)kind }, time, i);
                Vector3 up = kind == PoseKind.Naval ? PoseRules.Rock(heading, time, i) : Vector3.UnitY, corner = new(3, 2, -20);
                Vector3 asked = Vector3.Transform(corner, PoseRules.Body(Middle + Vector3.UnitY * PoseRules.Bob(kind, time, i), heading, up));
                Assert.True(Vector3.Distance(asked, moved.Placed(corner)) < 0.001f, $"{kind} {i}");
            }
        }
    }

    /// <summary>The Kennel's drones rest on its pads: they are in the picture, and without them the Kennel alone is.</summary>
    [Fact]
    public void ADroneRestsOnEveryPadOfAKennel() => InterfaceSheetTests.Run(Width, Height, frame =>
    {
        int kennel = Db.IndexOf("uef_t2_engineering_station");
        using UnitPass units = frame.Scene.LoadUnits(Db, Flat, ["uef"]);
        Picture without = World(frame, units, Tick(1, (kennel, Middle)));
        Assert.Equal(0, units.OfFrame.Count);
        Picture with = World(frame, units, new StationDrones(Db, Flat), Tick(1, (kennel, Middle)));
        Assert.Equal(2, units.OfFrame.Count);
        Assert.Equal(3, units.Seen.Units);
        Assert.Equal(3, units.Shading.Units);
        Assert.InRange(Changed(without, with), 5, 3000);
    });
}
