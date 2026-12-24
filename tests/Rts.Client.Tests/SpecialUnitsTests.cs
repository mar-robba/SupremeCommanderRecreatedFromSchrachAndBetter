using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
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
