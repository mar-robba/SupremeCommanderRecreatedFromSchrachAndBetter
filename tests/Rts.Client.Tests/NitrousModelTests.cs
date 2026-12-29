using Rts.Platform;
using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Materials;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>
/// (Owner session 2026-12-12) The Nitrous blockout (UnitModels.Nitrous.cs) keeps the numbers of the owner's drawings
/// (dimensions in mm): sheet 01, the hull, 12,200 long, 5,400 wide, belly 750 above the ground, deck top 2,100 above the
/// belly, symmetric, scaled uniformly into a blueprint's footprint; sheet 02 with the owner's corrections, the turret,
/// 13,000 from the bustle's rear to the muzzles (body 6,200, barrels 6,800 out of it), 4,500 wide, roof 1,800 above the
/// turntable's bottom, the barrels one pitching part; plain faces (no automatic detail layer). And the client-only
/// <c>--model-swap</c> (UnitModels.Swap.cs). Built without the GPU.
/// </summary>
public class NitrousModelTests
{
    [Fact]
    public void HullKeepsTheDrawingsDimensions()
    {
        var s = UnitModels.NitrousMeshStats(UnitModels.NitrousWidth, 3f, UnitModels.NitrousLength); // scale 1: metres
        Assert.InRange(s.Verts, 1, 65534);
        Assert.Equal(12.2f, s.Max.Z - s.Min.Z, 0.01f);
        Assert.Equal(5.4f, s.Max.X - s.Min.X, 0.01f);
        Assert.Equal(0f, s.Min.X + s.Max.X, 0.001f); // symmetric
        Assert.Equal(0.75f, s.Min.Y, 0.001f);       // ground clearance
        Assert.Equal(2.85f, s.Max.Y, 0.001f);       // 0.75 + 2.10
        Assert.Equal(6.1f, s.Max.Z, 0.01f);         // the prow is the front (+z)
    }

    [Fact]
    public void HullScalesUniformlyIntoTheFootprint()
    {
        // The Riptide's footprint (1.2 x 0.8 x 1.7): the length binds, the width and height follow the drawing.
        var s = UnitModels.NitrousMeshStats(1.2f, 0.8f, 1.7f);
        float k = 1.7f / UnitModels.NitrousLength;
        Assert.Equal(1.7f, s.Max.Z - s.Min.Z, 0.005f);
        Assert.Equal(5.4f * k, s.Max.X - s.Min.X, 0.005f);
        Assert.Equal(2.85f * k, s.Max.Y, 0.005f);
        // A wide, short footprint: the width binds.
        var wide = UnitModels.NitrousMeshStats(1f, 1f, 10f);
        Assert.Equal(1f, wide.Max.X - wide.Min.X, 0.005f);
    }

    [Fact]
    public void TurretKeepsSheet02sCorrectedDimensions()
    {
        var (_, turret, pivot) = UnitModels.NitrousBuilders(UnitModels.NitrousWidth, 3f, UnitModels.NitrousLength); // metres
        var s = UnitModels.NitrousMeshStats(turret);
        Assert.InRange(s.Verts, 1, 65534);
        Assert.Equal(13.0f, s.Max.Z - s.Min.Z, 0.01f);                                  // bustle rear to muzzles
        Assert.Equal(6.8f, UnitModels.NitrousMuzzle - UnitModels.NitrousBodyFront, 0.001f); // the barrels' section
        Assert.Equal(6.2f, UnitModels.NitrousBodyFront - UnitModels.NitrousBodyRear, 0.001f); // the body's section
        Assert.Equal(4.5f, s.Max.X - s.Min.X, 0.01f);
        Assert.Equal(0f, s.Min.Y, 0.001f);                                               // on the turntable's bottom
        Assert.Equal(new Vector3(0, UnitModels.NitrousCoreTop, UnitModels.NitrousTurretZ), pivot); // on the core's top
        var barrels = Assert.Single(turret.Parts!);
        Assert.Equal("barrel0", barrels.Name);
        Assert.Equal(RigChannel.Pitch, barrels.Channel);
        // The two barrels: 0.65 wide, 1.2 apart centre to centre, from the breech to the muzzle.
        float bx0 = float.MaxValue, bx1 = float.MinValue, bz1 = float.MinValue;
        for (int i = barrels.V0; i < barrels.V1; i++)
        {
            var p = turret.Positions[i];
            if (p.Z < 5f) continue; // past the sleeves: the bare barrels
            bx0 = MathF.Min(bx0, p.X); bx1 = MathF.Max(bx1, p.X); bz1 = MathF.Max(bz1, p.Z);
        }
        Assert.Equal(1.2f + 0.65f, bx1 - bx0, 0.001f);
        Assert.Equal(UnitModels.NitrousMuzzle, bz1, 0.001f);
    }

    [Fact]
    public void TurnedTurretStaysInsideTheCullRadius()
    {
        var (_, turret, pivot) = UnitModels.NitrousBuilders(1.2f, 0.8f, 1.7f);
        float reach = 0;
        foreach (var p in turret.Positions) reach = MathF.Max(reach, MathF.Sqrt(p.X * p.X + p.Z * p.Z));
        Assert.True(MathF.Abs(pivot.Z) + reach <= UnitModels.NitrousRadius(1.2f, 1.7f));
    }

    [Fact]
    public void FacesArePlainUnderAutomaticSkins()
    {
        using var auto = MeshBuilder.BeginAuto(MaterialStyle.Uef, 10f);
        var control = new MeshBuilder();
        control.Box(Vector3.Zero, new Vector3(4, 4, 4), new Colour((byte)116, (byte)122, (byte)131, (byte)255));
        Assert.NotEqual(Vector2.Zero, control.SkinData(0).Skin); // the same scope skins an ordinary builder
        var (hull, turret, _) = UnitModels.NitrousBuilders(UnitModels.NitrousWidth, 3f, UnitModels.NitrousLength);
        foreach (var m in new[] { hull, turret })
            for (int i = 0; i < m.VertexCount; i++) Assert.Equal(Vector2.Zero, m.SkinData(i).Skin);
    }
}

/// <summary>The tests of <see cref="NitrousModelTests"/> that set what a model is drawn from: they run alone (<see cref="ModelSwitches"/>).</summary>
[Collection(ModelSwitches.Name)]
public class NitrousModelSwapTests
{
    [Fact]
    public void ModelSwapParsesAndChangesOnlyTheNamedBlueprint()
    {
        try
        {
            UnitModels.ParseSwaps("Test_Swap_A=Nitrous, test_swap_b = tank");
            var a = new UnitBlueprint { Id = "test_swap_a", Visual = new VisualBlueprint { Shape = "hover_tank" } };
            var c = new UnitBlueprint { Id = "test_swap_c", Visual = new VisualBlueprint { Shape = "hover_tank" } };
            Assert.Equal("nitrous", UnitModels.ShapeOf(a));
            Assert.Equal("tank", UnitModels.ShapeSwaps["test_swap_b"]);
            Assert.Equal("hover_tank", UnitModels.ShapeOf(c));
            Assert.Throws<ArgumentException>(() => UnitModels.ParseSwaps("test_swap_d"));
            Assert.Throws<ArgumentException>(() => UnitModels.ParseSwaps("=nitrous"));
            Assert.Throws<ArgumentException>(() => UnitModels.ParseSwaps("test_swap_e="));
        }
        finally
        {
            foreach (var id in new[] { "test_swap_a", "test_swap_b" }) UnitModels.ShapeSwaps.Remove(id);
        }
    }
}
