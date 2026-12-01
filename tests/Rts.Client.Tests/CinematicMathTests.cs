using System.Numerics;
using Rts.Client.Rendering;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(V11) Cinematic camera maths: Catmull-Rom path, action scorer, director cuts, letterbox.</summary>
public class CinematicMathTests
{
    [Fact]
    public void SplinePassesThroughEveryControlPoint()
    {
        var pts = new List<Vector3> { new(0, 50, 0), new(100, 80, 20), new(200, 60, 200), new(50, 120, 300) };
        for (int i = 0; i < pts.Count; i++)
            Assert.True(Vector3.Distance(CinematicMath.Path(pts, i), pts[i]) < 1e-3f, $"point {i}");
        // Continuous: tiny steps never jump.
        var prev = CinematicMath.Path(pts, 0);
        for (float u = 0.01f; u <= pts.Count - 1; u += 0.01f)
        {
            var p = CinematicMath.Path(pts, u);
            Assert.True(Vector3.Distance(p, prev) < 6f, $"jump at {u}");
            prev = p;
        }
        Assert.Equal(0f, CinematicMath.Ease(-1f));
        Assert.Equal(0.5f, CinematicMath.Ease(0.5f), 1e-5f);
        Assert.Equal(1f, CinematicMath.Ease(2f));
    }

    [Fact]
    public void ScorerPicksTheHottestCellAndDecays()
    {
        var s = new ActionScorer(512, 512, 64);
        Assert.Equal(-1, s.Best());
        for (int i = 0; i < 10; i++) s.Add(new EffectEvent { Kind = EffectKind.MuzzleFlash, Pos = new Vector3(10, 0, 10) });
        s.Add(new EffectEvent { Kind = EffectKind.UnitDeath, Pos = new Vector3(300, 0, 200) });
        int best = s.Best();
        Assert.Equal(s.CellOf(300, 200), best);
        Assert.Equal(new Vector2(288, 224), s.CellCentre(best));
        s.Decay(s.HalfLife);
        Assert.Equal(CinematicMath.Weight(EffectKind.UnitDeath) * 0.5f, s.Score(best), 1e-4f);
        s.Decay(s.HalfLife * 10);
        Assert.Equal(-1, s.Best());
    }

    [Fact]
    public void DirectorHoldsAShotThenCutsToHotterActionANukeAtOnce()
    {
        var d = new CinematicDirector(new ActionScorer(1024, 1024));
        d.Scorer.Add(100, 100, 10);
        Assert.Equal(d.Scorer.CellOf(100, 100), d.Step(0.1f)); // first shot
        d.Scorer.Add(900, 900, 12); // a bit hotter: not enough, and the shot is young
        Assert.Equal(-1, d.Step(0.1f));
        d.Scorer.Add(900, 900, 20);
        Assert.Equal(-1, d.Step(1f)); // hotter but the shot is still under MinShot
        for (int i = 0; i < 60; i++) { int c = d.Step(0.1f); if (c >= 0) { Assert.Equal(d.Scorer.CellOf(900, 900), c); break; } }
        Assert.Equal(d.Scorer.CellOf(900, 900), d.CurrentCell);
        d.Scorer.Add(500, 100, CinematicMath.Weight(EffectKind.Nuke));
        Assert.Equal(d.Scorer.CellOf(500, 100), d.Step(0.1f)); // urgent
    }

    [Fact]
    public void LetterboxIsWideScreen()
    {
        Assert.Equal(92, CinematicCamera.CinematicLetterbox(1280, 720));
        Assert.Equal(0, CinematicCamera.CinematicLetterbox(2560, 720));
    }
}
