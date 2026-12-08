using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(M5) Player target presets (Combat/TargetPresets): the preset's class ranks before every other candidate.</summary>
public class TargetPresetTests
{
    private static UnitHandle Commander(TestWorld tw, string faction, Vector2 at, int army)
    {
        int bp = tw.W.Blueprints.Factions.CommanderOf(faction);
        return tw.W.SpawnUnit(bp, army, at, MathF.PI, complete: true);
    }

    private static UnitHandle TargetOf(SimWorld w, UnitHandle h) => w.Units.WeaponsOf(h.Index)[0].Target;

    /// <summary>Two T1 tanks side by side, one with the Commander preset; two enemy tanks stand closer than the enemy
    /// commander. The default tank shoots the nearest tank, the preset tank the commander.</summary>
    private static (TestWorld tw, UnitHandle plain, UnitHandle preset, UnitHandle[] tanks, UnitHandle acu) Setup()
    {
        var tw = TestWorld.Flat(128);
        var plain = tw.Unit("uef:tank_t1", new Vector2(50, 62));
        var preset = tw.Unit("uef:tank_t1", new Vector2(50, 66));
        var tanks = new[] { tw.Unit("cybran:tank_t1", new Vector2(56, 62), 1, MathF.PI), tw.Unit("cybran:tank_t1", new Vector2(56, 66), 1, MathF.PI) };
        var acu = Commander(tw, "cybran", new Vector2(61, 64), 1);
        // The enemies hold fire so nothing dies while the targets are read.
        tw.Run(1, new SetFireStateCommand(1, [.. tanks, acu], FireState.HoldFire), new SetTargetPresetCommand(0, [preset], TargetPreset.Commander));
        return (tw, plain, preset, tanks, acu);
    }

    [Fact]
    public void CommanderPresetPicksTheCommanderOverCloserTanks()
    {
        var (tw, plain, preset, tanks, acu) = Setup();
        tw.Run(10);
        var w = tw.W;
        Assert.Equal(TargetPreset.Commander, w.Units.TargetPresets[preset.Index]);
        Assert.Contains(TargetOf(w, plain), tanks); // today's rule: the nearest threat
        Assert.Equal(acu, TargetOf(w, preset));
        tw.AssertFired(Testing.CoverageEvent.TargetPresetChosen);
    }

    [Fact]
    public void APresetSetWhileEngagedSwitchesAtOnceAndDefaultSwitchesBack()
    {
        var (tw, plain, _, tanks, acu) = Setup();
        tw.Run(10);
        Assert.Contains(TargetOf(tw.W, plain), tanks);
        tw.Run(3, new SetTargetPresetCommand(0, [plain], TargetPreset.Commander));
        Assert.Equal(acu, TargetOf(tw.W, plain));
        tw.Run(3, new SetTargetPresetCommand(0, [plain], TargetPreset.Default));
        Assert.Equal(acu, TargetOf(tw.W, plain)); // Default keeps a valid target (no switch to a lower key)
    }

    [Fact]
    public void PresetsSurviveSaveLoadAndReachTheSnapshot()
    {
        var (tw, _, preset, _, _) = Setup();
        tw.Run(5);
        var copy = tw.SaveAndLoad();
        Assert.Equal(TargetPreset.Commander, copy.World.Units.TargetPresets[preset.Index]);
        tw.AssertSaveRoundTrip(30);
        var snap = new Snapshot.SimSnapshot();
        Snapshot.SnapshotWriter.Write(tw.W, snap);
        Assert.Contains(snap.Units, v => v.Index == preset.Index && v.TargetPreset == TargetPreset.Commander);
    }

    [Fact]
    public void OnlyOwnUnitsAndKnownPresetsAreSet()
    {
        var (tw, _, _, tanks, _) = Setup();
        tw.Run(1, new SetTargetPresetCommand(0, [tanks[0]], TargetPreset.Structures));
        Assert.Equal(TargetPreset.Default, tw.W.Units.TargetPresets[tanks[0].Index]);
        Assert.False(Systems.CommandValidation.IsWellFormed(tw.W, new SetTargetPresetCommand(1, [tanks[0]], (TargetPreset)99)));
    }
}
