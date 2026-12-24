using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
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

    /// <summary>Where a unit goes from the pipeline of the near units to that of the small ones (<see cref="UnitSelection.SmallPixel"/>) nothing jumps: every fourth
    /// model, whole and damaged, in the middle of the picture and in its corner, drawn by both from the first place where <see cref="UnitSelection.SetLevels"/> calls it
    /// small. Bevels and dirt must be gone there: they are not if a pixel is smaller than 0.1 map units, as in the corner if the border went by the distance.
    /// Burnt patches are found at the corners of a small unit, so on large faces they lie a little elsewhere: a wider border.</summary>
    [Fact]
    public void NothingJumpsWhereAUnitBecomesSmall() => UnitGpu.Run(device =>
    {
        using var stage = new UnitPassTests.Stage(device, skins: true);
        var (lod, border, tick, wrong) = (UnitRenderer.LodCli, stage.Units.Selection.SmallPixel, 1, new List<string>());
        UnitRenderer.LodCli = false; // the full model for both
        try
        {
            for (int model = 0; model < PoseTableTests.Db.Count; model += 4)
                foreach (bool corner in (bool[])[false, true])
                {
                    bool whole = model % 8 == 0;
                    View Camera(float away) => UnitPassTests.Stage.Camera(1, away);
                    SimSnapshot Now(float away)
                    {
                        SimSnapshot s = UnitSelectionTests.Few((model, corner ? InCorner(stage, model, away) : Middle));
                        (s.Tick, s.Units[0].Heading, s.Units[0].HealthFrac) = (tick++, 0.6f, whole ? 1 : 0.25f);
                        return s;
                    }
                    bool Small(float away)
                    {
                        stage.Units.Selection.SmallPixel = border;
                        stage.Frame(Now(away), null, Camera(away), shadows: false);
                        Assert.Equal(1, stage.Units.Seen.Groups);
                        return stage.Units.Seen.Large == 0;
                    }
                    float near = 1, far = 4;
                    Assert.True(Small(far));
                    for (int half = 0; half < 9; half++) (near, far) = Small((near + far) / 2) ? (near, (near + far) / 2) : ((near + far) / 2, far);

                    Assert.True(Small(far));
                    uint[] small = stage.Picture($"small-{model}-{corner}", Now(far), null, Camera(far));
                    stage.Units.Selection.SmallPixel = float.MaxValue;
                    uint[] large = stage.Picture($"near-{model}-{corner}", Now(far), null, Camera(far));
                    Assert.Equal((1, 1), (stage.Units.Seen.Groups, stage.Units.Seen.Large));
                    Assert.Equal(large.Select(p => p != 0), small.Select(p => p != 0));
                    int solid = large.Count(p => p != 0);
                    float[] of = [Mean(large, 0) - Mean(small, 0), Mean(large, 8) - Mean(small, 8), Mean(large, 16) - Mean(small, 16)];
                    float pixel = Light(large).Zip(Light(small)).Sum(p => Math.Abs(p.First - p.Second)) / solid; // 0.09 at most; with the border by the distance 1.1, in the corner
                    if (of.Max(Math.Abs) > (whole ? 0.5f : 10) || whole && pixel > 0.2f)
                        wrong.Add($"{PoseTableTests.Db[model].Id}{(corner ? ", in the corner" : "")}{(whole ? "" : ", damaged")}: {of[0]:0.0} {of[1]:0.0} {of[2]:0.0} of 255, a pixel {pixel:0.00}, {solid} pixels");
                }
        }
        finally { UnitRenderer.LodCli = lod; }
        Assert.True(wrong.Count == 0, $"{wrong.Count} models change:\n{string.Join("\n", wrong)}");

        static float Mean(uint[] picture, int channel) => picture.Where(p => p != 0).Select(p => (float)(p >> channel & 255)).DefaultIfEmpty().Average();
    });

    /// <summary>The number of a pattern comes whole to the pixels of a triangle thin as a splinter. As a float between the corners it came out as another one, that of
    /// an empty place in the table of textures: llvmpipe died in just this picture.</summary>
    [Fact]
    public void AThinTriangleKeepsItsPattern() => UnitGpu.Run(device =>
    {
        using var stage = new UnitPassTests.Stage(device, skins: true);
        bool? lod = UnitRenderer.LodCli;
        (stage.Units.Selection.SmallPixel, UnitRenderer.LodCli) = (0, false);
        try
        {
            int model = PoseTableTests.Db.IndexOf("uef_t3_mass_fabricator");
            SimSnapshot now = UnitSelectionTests.Few((model, InCorner(stage, model, 1.5625f)));
            now.Units[0].Heading = 0.6f;
            Assert.Contains(stage.Picture("thin", now, null, UnitPassTests.Stage.Camera(1, 1.5625f)), p => p != 0);
            Assert.Equal((1, 0), (stage.Units.Seen.Groups, stage.Units.Seen.Large));
        }
        finally { UnitRenderer.LodCli = lod; }
    });

    /// <summary>Where a model stands whole in the corner of <see cref="UnitPassTests.Stage.Camera"/>, as deep in the picture as its focus.</summary>
    static Vector3 InCorner(UnitPassTests.Stage stage, int model, float away)
    {
        ModelRow row = stage.Units.Pool[model];
        float radius = row.Radius + row.Middle.Length() + 1, up = MathF.Tan(0.4f) * new Vector2(14, 16).Length() * away, right = up * 480 / 270;
        return Middle + new Vector3(right - radius, 0, 0) + Vector3.Normalize(new(0, 16, -14)) * (up - radius);
    }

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
