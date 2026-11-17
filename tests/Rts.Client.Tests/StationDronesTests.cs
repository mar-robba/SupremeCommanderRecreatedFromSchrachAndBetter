using System.Numerics;
using Rts.Client.Rendering;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>(12b-2) Station visuals: which blueprints are Kennels / Hives, the drone pads and the model-local transform.</summary>
public class StationDronesTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    [Theory]
    [InlineData("uef_t2_engineering_station", StationDrones.Kind.Kennel, 2)]
    [InlineData("uef_t3_engineering_station", StationDrones.Kind.Kennel, 3)]
    [InlineData("cybran_t1_engineering_station", StationDrones.Kind.Hive, 1)]
    [InlineData("cybran_t2_engineering_station", StationDrones.Kind.Hive, 2)]
    [InlineData("cybran_t3_engineering_station", StationDrones.Kind.Hive, 3)]
    [InlineData("uef_x_novax_center", StationDrones.Kind.None, 0)]
    public void StationsAreRecognisedByShape(string id, StationDrones.Kind kind, int tier)
    {
        var d = new StationDrones(Db, null!); // KindOf never reads the terrain
        Assert.Equal((kind, tier), d.KindOf(Db.IndexOf(id)));
        Assert.Equal((StationDrones.Kind.None, 0), d.KindOf(-1));
    }

    [Fact]
    public void LocalMatchesTheModelAxes()
    {
        // Heading 0 faces +X: model forward (+Z) → world +X, model right (+X) → world -Z (UnitRenderer.AddUnit).
        var p = StationDrones.Local(new Vector3(10, 2, 20), 0f, new Vector3(1, 0.5f, 3));
        Assert.Equal(13f, p.X, 4);
        Assert.Equal(2.5f, p.Y, 4);
        Assert.Equal(19f, p.Z, 4);
    }

    [Fact]
    public void DronePadsSitOnTheDeckInsideTheFootprint()
    {
        Assert.Equal(2, StationDrones.PadCount(2));
        Assert.Equal(4, StationDrones.PadCount(3));
        var size = Db["uef_t3_engineering_station"].Visual.Size;
        for (int i = 0; i < 4; i++)
        {
            var l = StationDrones.PadLocal(i, size);
            Assert.InRange(MathF.Abs(l.X), 0.2f * size.X, 0.45f * size.X);
            Assert.InRange(MathF.Abs(l.Z), 0.2f * size.Z, 0.45f * size.Z);
            Assert.InRange(l.Y, 0.1f * size.Y, 0.15f * size.Y);
        }
        Assert.NotEqual(StationDrones.PadLocal(0, size), StationDrones.PadLocal(1, size));
    }
}
