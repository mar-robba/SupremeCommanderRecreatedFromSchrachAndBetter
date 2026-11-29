using System.Numerics;
using Rts.Client.Audio;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>(I9) Motion loops: the loop buffers' rules, the kinds of real blueprints, doppler and step rate, the voice
/// selection (8 nearest, fades, waiting) and the mixer.</summary>
public class AudioMotionTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
    private static readonly float[][] Loops = MotionSounds.Generate();

    [Fact]
    public void EveryLoopBufferPassesItsRules()
    {
        Assert.Equal(2 * MotionSounds.Kinds, Loops.Length);
        for (int b = 0; b < Loops.Length; b++)
            Assert.True(MotionSounds.Failures(b, Loops[b]) == "", $"{MotionSounds.Name(b)}: {MotionSounds.Failures(b, Loops[b])}");
        // Loops are seamless: the jump from the last sample to the first is no steeper than a step inside.
        foreach (var k in new[] { LoopKind.Aircraft, LoopKind.Hover, LoopKind.Wake })
            Assert.InRange(MotionSounds.SeamRatio(Loops[MotionSounds.BufferIndex(SoundStyle.Industrial, k)]), 0f, 1f);
    }

    [Fact]
    public void FactionLoopsDifferMeasurably()
    {
        foreach (var k in new[] { LoopKind.Aircraft, LoopKind.Hover, LoopKind.Footsteps })
        {
            var u = AudioMetrics.Measure(Loops[MotionSounds.BufferIndex(SoundStyle.Industrial, k)]);
            var c = AudioMetrics.Measure(Loops[MotionSounds.BufferIndex(SoundStyle.Electronic, k)]);
            float bands = 0;
            for (int i = 0; i < u.Bands.Length; i++) bands += MathF.Abs(u.Bands[i] - c.Bands[i]);
            // Centroids 15 % apart or band energies 0.2 apart (sum of |differences|).
            Assert.True(MathF.Abs(u.Centroid - c.Centroid) > 0.15f * MathF.Max(u.Centroid, c.Centroid) || bands > 0.2f,
                $"{k}: centroid {u.Centroid:F0} / {c.Centroid:F0}, bands {bands:F2}");
        }
        Assert.Equal(MotionSounds.BufferIndex(SoundStyle.Industrial, LoopKind.Wake), MotionSounds.BufferIndex(SoundStyle.Classic, LoopKind.Wake));
    }

    [Fact]
    public void BlueprintsGetTheirLoopKind()
    {
        var kinds = new Dictionary<LoopKind, int>();
        for (int b = 0; b < Db.Count; b++)
        {
            var bp = Db[b];
            var k = MotionSounds.KindOf(bp);
            kinds[k] = kinds.GetValueOrDefault(k) + 1;
            if (bp.IsStructure) Assert.Equal(LoopKind.None, k);
            if (k == LoopKind.Footsteps) Assert.True(bp.Has(UnitCategory.Experimental), bp.Id);
        }
        foreach (var k in new[] { LoopKind.Aircraft, LoopKind.Footsteps, LoopKind.Hover, LoopKind.Wake })
            Assert.True(kinds.GetValueOrDefault(k) > 0, $"no blueprint plays {k}");
    }

    [Fact]
    public void DopplerRisesWhenApproachingAndStepsFollowSpeed()
    {
        var rel = new Vector2(50, 0); // source 50 units east of the listener
        Assert.True(MotionSounds.Doppler(rel, new Vector2(-20, 0)) > 1.15f);  // flying toward the listener
        Assert.True(MotionSounds.Doppler(rel, new Vector2(20, 0)) < 0.85f);   // flying away
        Assert.Equal(1f, MotionSounds.Doppler(rel, new Vector2(0, 20)), 3);   // passing sideways
        Assert.Equal(MotionSounds.MaxPitch, MotionSounds.Doppler(rel, new Vector2(-500, 0)));
        Assert.Equal(MotionSounds.MinPitch, MotionSounds.Doppler(rel, new Vector2(500, 0)));

        Assert.Equal(0f, MotionSounds.StepRate(0f, 8));
        Assert.True(MotionSounds.StepRate(2f, 8) < MotionSounds.StepRate(3f, 8));
        Assert.True(MotionSounds.StepRate(3f, 12) < MotionSounds.StepRate(3f, 6)); // bigger walkers step slower
        Assert.Equal(MotionSounds.MaxStepRate, MotionSounds.StepRate(100f, 4));
        // A step buffer ends before the next step starts.
        float stepSec = Loops[MotionSounds.BufferIndex(SoundStyle.Industrial, LoopKind.Footsteps)].Length / (float)Synth.SampleRate;
        Assert.True(stepSec < 1f / MotionSounds.MaxStepRate);
    }

    private static List<LoopCandidate> Cands(int n, float distScale = 10f, int keyBase = 0) =>
        Enumerable.Range(0, n).Select(i => new LoopCandidate { Key = keyBase + i, Buffer = 1, Dist = (n - i) * distScale, Gain = 0.5f, Pitch = 1 }).ToList();

    [Fact]
    public void SelectorKeepsTheEightNearestAndFades()
    {
        var sel = new LoopSelector();
        var c = Cands(12); // key 11 nearest ... key 0 farthest
        sel.Update(c, 0.1f);
        Assert.Equal(LoopSelector.MaxVoices, sel.BusyCount);
        var keys = sel.Voices.Select(v => v.Key).OrderBy(k => k).ToArray();
        Assert.Equal(Enumerable.Range(4, 8).ToArray(), keys); // the 8 nearest
        Assert.All(sel.Voices, v => Assert.InRange(v.Level, 0.001f, 0.25f)); // fading in
        for (int f = 0; f < 4; f++) sel.Update(c, 0.1f);
        Assert.All(sel.Voices, v => Assert.Equal(0.5f, v.Level, 3)); // in after FadeIn

        // The nearest unit leaves: its voice fades out over FadeOut, then the next nearest takes it.
        c.RemoveAll(x => x.Key == 11);
        sel.Update(c, 0.1f);
        var leaving = sel.Voices.Single(v => v.Key == 11);
        Assert.False(leaving.Wanted);
        Assert.InRange(leaving.Level, 0.01f, 0.49f);
        Assert.DoesNotContain(sel.Voices, v => v.Key == 3); // waits: no voice is free yet
        for (int f = 0; f < 6; f++) { sel.Update(c, 0.1f); Assert.True(sel.BusyCount <= LoopSelector.MaxVoices); }
        Assert.DoesNotContain(sel.Voices, v => v.Key == 11);
        Assert.Contains(sel.Voices, v => v.Key == 3);

        // Order of the candidates does not matter; equal distances break by key.
        var a = new LoopSelector();
        var b = new LoopSelector();
        var same = Enumerable.Range(0, 10).Select(i => new LoopCandidate { Key = i, Buffer = 1, Dist = 5, Gain = 1 }).ToList();
        a.Update(same, 0.1f);
        same.Reverse();
        b.Update(same, 0.1f);
        Assert.Equal(a.Voices.Select(v => v.Key).OrderBy(k => k), b.Voices.Select(v => v.Key).OrderBy(k => k));
        Assert.Equal(Enumerable.Range(0, 8), a.Voices.Select(v => v.Key).OrderBy(k => k));

        // Everything gone (or paused): all voices fade out and free.
        for (int f = 0; f < 6; f++) sel.Update(new List<LoopCandidate>(), 0.1f);
        Assert.Equal(0, sel.BusyCount);
    }

    [Fact]
    public void MixerPlaysLoopsSmoothlyAndFallsSilent()
    {
        var mix = new LoopMixer(Loops);
        int jet = MotionSounds.BufferIndex(SoundStyle.Industrial, LoopKind.Aircraft);
        int step = MotionSounds.BufferIndex(SoundStyle.Electronic, LoopKind.Footsteps);
        for (int i = 0; i < LoopSelector.MaxVoices; i++) mix.Set(i, i % 2 == 0 ? jet : step, 0.3f, i / 4f - 1f, 0.9f + 0.05f * i, 1.5f);
        float peak = 0, maxStep = 0, last = 0;
        for (int blk = 0; blk < 30; blk++) // ~2.8 s: several loop wraps and steps
        {
            var o = mix.Render(4096);
            for (int s = 0; s < 2 * 4096; s += 2)
            {
                Assert.True(float.IsFinite(o[s]) && float.IsFinite(o[s + 1]));
                peak = MathF.Max(peak, MathF.Abs(o[s]));
                maxStep = MathF.Max(maxStep, MathF.Abs(o[s] - last));
                last = o[s];
            }
        }
        Assert.InRange(peak, 0.05f, 3f);
        Assert.True(maxStep < 0.5f, $"step {maxStep}"); // no click from block edges or loop wraps
        mix.Silence();
        for (int blk = 0; blk < 10; blk++) mix.Render(4096);
        var silent = mix.Render(4096);
        Assert.True(silent.Take(2 * 4096).All(x => MathF.Abs(x) < 1e-3f));
    }
}
