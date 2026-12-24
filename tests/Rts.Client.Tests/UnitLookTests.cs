using System.Numerics;
using Rts.Client.Rendering;
using Rts.Sim.Snapshot;

namespace Rts.Client.Tests;

/// <summary>(R4) What the surfaces of units look like: units-lit.glsl with the atlas and the surface classes of <see cref="UnitSkins"/>.</summary>
public class UnitLookTests
{
    static readonly int Tank = PoseTableTests.Db.IndexOf("uef_t1_tank"), Tower = PoseTableTests.Db.IndexOf("uef_t1_point_defense");
    static readonly Vector3 Middle = new(1000, 0, 1000);

    static SimSnapshot Scene(int tick, float health = 1)
    {
        SimSnapshot s = UnitSelectionTests.Few((Tank, Middle), (Tower, Middle + new Vector3(4, 0, 0)), (Tank, Middle - new Vector3(5, 0, 0)));
        s.Tick = tick;
        for (int k = 0; k < s.UnitCount; k++) (s.Units[k].Heading, s.Units[k].HealthFrac) = (0.6f + k, health);
        return s;
    }

    static float[] Light(uint[] picture) => [.. picture.Select(p => (p & 255) * 0.3f + (p >> 8 & 255) * 0.59f + (p >> 16 & 255) * 0.11f)];
    static int Other(uint[] a, uint[] b) => Light(a).Zip(Light(b)).Count(p => Math.Abs(p.First - p.Second) > 6);

    /// <summary><c>--detail off</c> and <c>--materials off</c> work in a game; no unit changes its outline, none turns black or white, and what was turned on again is as before.</summary>
    [Fact]
    public void PatternsAndSurfacesCanBeTurnedOff() => UnitGpu.Run(device =>
    {
        using var stage = new UnitPassTests.Stage(device, skins: true);
        var (patterns, surfaces) = (DetailTextures.Enabled, UnitRenderer.MaterialsCli);
        uint[] Seen(bool detail, bool materials)
        {
            (DetailTextures.Enabled, UnitRenderer.MaterialsCli) = (detail, materials);
            return stage.Picture($"materials-{detail}-{materials}", Scene(1), null, UnitPassTests.Stage.Camera(1, 0.6f));
        }
        try
        {
            uint[] whole = Seen(true, true), noPatterns = Seen(false, true), noSurfaces = Seen(true, false), plain = Seen(false, false);
            int solid = whole.Count(p => p != 0);
            Assert.True(solid > 2000, $"{solid} pixels are too few to see something");
            foreach (uint[] picture in (uint[][])[noPatterns, noSurfaces, plain]) Assert.Equal(whole.Select(p => p != 0), picture.Select(p => p != 0));
            Assert.InRange(Other(whole, noPatterns), solid / 10, solid);
            Assert.InRange(Other(noPatterns, plain), solid / 10, solid);
            Assert.InRange(Other(whole, noSurfaces), solid / 10, solid);
            Assert.InRange(Light(whole).Sum() / Light(plain).Sum(), 0.4f, 1.3f);
            Assert.InRange(Light(whole).Count(l => l > 250), 0, solid / 20);
            Assert.Equal(whole, Seen(true, true));
        }
        finally { (DetailTextures.Enabled, UnitRenderer.MaterialsCli) = (patterns, surfaces); }
    });

    /// <summary>Where a unit goes from the pipeline of the near units to that of the small ones (<see cref="UnitSelection.SmallPixel"/>) its color does not jump: every
    /// fourth model, whole and damaged, drawn by both from the same place. Burnt patches are found at the
    /// corners of a small unit, so on large faces they lie a little elsewhere: a wider border.</summary>
    [Fact]
    public void NoColorJumpsWhereAUnitBecomesSmall() => UnitGpu.Run(device =>
    {
        using var stage = new UnitPassTests.Stage(device, skins: true);
        var (lod, border, tick, wrong) = (UnitRenderer.LodCli, stage.Units.Selection.SmallPixel, 1, new List<string>());
        UnitRenderer.LodCli = false; // the full model for both
        try
        {
            for (int model = 0; model < PoseTableTests.Db.Count; model += 4)
            {
                SimSnapshot Now() { var s = UnitSelectionTests.Few((model, Middle)); (s.Tick, s.Units[0].Heading, s.Units[0].HealthFrac) = (tick++, 0.6f, model % 8 == 0 ? 1 : 0.25f); return s; }
                stage.Units.Selection.SmallPixel = border;
                stage.Frame(Now(), null, UnitPassTests.Stage.Camera(1, 4), shadows: true);
                Assert.Equal((1, 0), (stage.Units.Seen.Groups, stage.Units.Seen.Large));
                uint[] small = stage.Picture($"small-{model}", Now(), null, UnitPassTests.Stage.Camera(1, 4));
                stage.Units.Selection.SmallPixel = float.MaxValue;
                uint[] near = stage.Picture($"near-{model}", Now(), null, UnitPassTests.Stage.Camera(1, 4));
                Assert.Equal((1, 1), (stage.Units.Seen.Groups, stage.Units.Seen.Large));
                Assert.Equal(near.Select(p => p != 0), small.Select(p => p != 0));
                float[] of = [Mean(near, 0) - Mean(small, 0), Mean(near, 8) - Mean(small, 8), Mean(near, 16) - Mean(small, 16)];
                if (of.Max(Math.Abs) > (model % 8 == 0 ? 4 : 10)) wrong.Add($"{PoseTableTests.Db[model].Id}: {of[0]:0.0} {of[1]:0.0} {of[2]:0.0} of 255, {near.Count(p => p != 0)} pixels{(model % 8 == 0 ? "" : ", damaged")}");
            }
        }
        finally { UnitRenderer.LodCli = lod; }
        Assert.True(wrong.Count == 0, $"{wrong.Count} models change:\n{string.Join("\n", wrong)}");

        static float Mean(uint[] picture, int channel) => picture.Where(p => p != 0).Select(p => (float)(p >> channel & 255)).DefaultIfEmpty().Average();
    });

    [Fact]
    public void APointLightShinesOnWhatIsNearIt() => UnitGpu.Run(device =>
    {
        using var stage = new UnitPassTests.Stage(device, skins: true);
        uint[] before = stage.Picture("light-off", Scene(1), null, UnitPassTests.Stage.Camera(1));
        stage.Light(Middle + new Vector3(0, 2, 1), 3, new(0, 2, 0)); // over the first tank, the others are out of its reach
        uint[] after = stage.Picture("light-on", Scene(1), null, UnitPassTests.Stage.Camera(1));
        int[] changed = [.. Enumerable.Range(0, before.Length).Where(i => before[i] != after[i])];
        Assert.InRange(changed.Length, 100, before.Count(p => p != 0) / 2);
        Assert.All(changed, i => Assert.True((after[i] >> 8 & 255) >= (before[i] >> 8 & 255), "a light takes nothing away"));
        Assert.True(changed.Average(i => (after[i] >> 8 & 255) - (before[i] >> 8 & 255)) > 15, "it is hardly seen");
    });

    /// <summary>Nothing down to half its health, then burnt patches that grow.</summary>
    [Fact]
    public void AUnitBurnsFromHalfItsHealthOn() => UnitGpu.Run(device =>
    {
        using var stage = new UnitPassTests.Stage(device, skins: true);
        int tick = 1;
        uint[] Seen(float health)
        {
            stage.Frame(Scene(tick++, health), null, UnitPassTests.Stage.Camera(1), shadows: false);
            return stage.Picture($"health-{health}", Scene(tick++, health), null, UnitPassTests.Stage.Camera(1));
        }
        uint[] whole = Seen(1), half = Seen(0.5f), burnt = Seen(0.2f), wreck = Seen(0.02f);
        Assert.Equal(whole, half);
        Assert.InRange(Light(burnt).Sum() / Light(whole).Sum(), 0.4f, 0.97f);
        Assert.InRange(Light(wreck).Sum() / Light(burnt).Sum(), 0.2f, 0.9f);
    });
}
