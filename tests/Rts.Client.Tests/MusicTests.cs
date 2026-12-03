using Rts.Client.Audio;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(I10) The adaptive music: the director's levels with hysteresis on a scripted battle, the layer ramps
/// (no hard cut), the stingers and the menu theme; pure, no raylib.</summary>
public class MusicTests
{
    [Fact]
    public void ScriptedBattleStepsUpAtOnceAndDownSlowlyWithHysteresis()
    {
        var d = new MusicDirector();
        int Run(float seconds, float damaged, float mass, bool cmd = false)
        {
            for (float t = 0; t < seconds; t += 0.1f) d.Update(0.1f, damaged, mass, cmd);
            return d.Level;
        }
        Assert.Equal(0, Run(20, 0, 0));          // peace
        Assert.Equal(1, Run(5, 0, 2000));        // an enemy army in view: tension, not battle
        Assert.Equal(1, Run(30, 0, 2000));
        Assert.Equal(3, Run(6, 6, 2000));        // heavy losses: up at once
        Assert.Equal(3, Run(1.5f, 0, 0));        // a lull of a few seconds does not drop it (hold)
        Assert.Equal(3, Run(0.5f, 6, 0));        // the fight resumes
        int[] levels = new int[400];
        for (int i = 0; i < levels.Length; i++) { d.Update(0.1f, 0, 0, false); levels[i] = d.Level; }
        for (int i = 1; i < levels.Length; i++) Assert.True(levels[i] >= levels[i - 1] - 1); // one step at a time
        Assert.Equal(0, levels[^1]);
        int firstDrop = Array.FindIndex(levels, l => l < 3);
        Assert.True(firstDrop * 0.1f >= MusicDirector.Hold, $"left heavy after {firstDrop * 0.1f:F1} s");
        // Hovering between the exit and enter thresholds of battle keeps the level: no flapping.
        d.Reset();
        Run(10, 2, 0); // intensity → 0.5: battle
        Assert.Equal(2, d.Level);
        Assert.Equal(2, Run(60, 1.3f, 0)); // 0.325: below battle's entry (0.4), above its exit (0.25)
        // The commander under attack alone is a battle.
        d.Reset();
        Assert.Equal(3, Run(8, 0, 0, cmd: true));
    }

    [Fact]
    public void LayerGainsRampWithABoundedStepPerBlock()
    {
        var s = new AmbientSynth(7) { MusicGain = 0.5f };
        var buses = Enumerable.Range(0, 5).Select(_ => new float[2 * 256]).ToArray();
        float[] prev = new float[4];
        float maxStep = 0;
        void Block()
        {
            foreach (var b in buses) Array.Clear(b);
            s.Render(buses, 256);
            for (int i = 0; i < 4; i++)
            {
                float g = s.LayerGain((MusicLayer)i);
                maxStep = MathF.Max(maxStep, MathF.Abs(g - prev[i]));
                prev[i] = g;
            }
        }
        prev[0] = 1f;
        for (int i = 0; i < 50; i++) Block();
        MusicDirector.Gains[3].CopyTo(s.LayerTarget, 0); // calm → heavy at once
        for (int i = 0; i < 1000; i++) Block();           // ~5.8 s
        Assert.Equal(1f, s.LayerGain(MusicLayer.Brass), 3);
        MusicDirector.Gains[0].CopyTo(s.LayerTarget, 0);  // heavy → calm at once
        for (int i = 0; i < 1200; i++) Block();
        Assert.Equal(0f, s.LayerGain(MusicLayer.Percussion), 3);
        float bound = 256f / Synth.SampleRate / AmbientSynth.LayerFadeIn;
        Assert.True(maxStep <= bound * 1.01f, $"step {maxStep} > {bound}");
        foreach (var b in buses) Assert.All(b, x => Assert.True(float.IsFinite(x)));
    }

    [Fact]
    public void HeavyLayersAddLowEndAndStingersPlayAndEnd()
    {
        static (double rms, int stVoices) Render(float[] targets, MusicStinger st, bool menu = false)
        {
            var s = new AmbientSynth(7) { MusicGain = 0.5f, Menu = menu };
            targets.CopyTo(s.LayerTarget, 0);
            var buses = Enumerable.Range(0, 5).Select(_ => new float[2 * 256]).ToArray();
            double sum = 0; int n = 0, maxSt = 0;
            for (int i = 0; i < 1400; i++) // ~8 s
            {
                if (i == 700) s.Stinger(st);
                foreach (var b in buses) Array.Clear(b);
                s.Render(buses, 256);
                maxSt = Math.Max(maxSt, s.StingerVoices);
                if (i >= 700) foreach (float x in buses[(int)MixBus.Music]) { sum += x * x; n++; }
            }
            Assert.Equal(0, s.StingerVoices == 0 || st != MusicStinger.None ? 0 : 1);
            return (Math.Sqrt(sum / n), maxSt);
        }
        var calm = Render([MusicDirector.Gains[3][0], 0f, 0f, 0f], MusicStinger.None); // the same pad level, no layers
        var heavy = Render(MusicDirector.Gains[3], MusicStinger.None);
        Assert.True(heavy.rms > calm.rms * 1.5, $"heavy {heavy.rms:F4} vs calm {calm.rms:F4}");
        foreach (var st in new[] { MusicStinger.Experimental, MusicStinger.Nuke, MusicStinger.Victory, MusicStinger.Defeat })
            Assert.True(Render(MusicDirector.Gains[0], st).stVoices >= 2, st.ToString());
        // The menu theme ignores the battle layers.
        var menu = Render(MusicDirector.Gains[3], MusicStinger.None, menu: true);
        Assert.True(menu.rms < heavy.rms, $"menu {menu.rms:F4}");
    }

    /// <summary>(I10) Each biome bed is a distinct sound on the ambience bus (lava = sub rumble, desert = bright hiss,
    /// tropical surf only with water around), and the old stream path (the mixer off) ignores the biome.</summary>
    [Fact]
    public void BiomeBedsDifferAndTheOldPathIgnoresThem()
    {
        AudioStats Bed(Rts.Sim.Map.Biome b, float water)
        {
            var s = new AmbientSynth(3) { Biome = b, WindGain = 0.15f, BedGain = 0.4f, WaterNear = water };
            float[][] buses = [new float[512], new float[512], new float[512], new float[512], new float[512], new float[512]];
            var pcm = new float[256 * 1200]; // ~7 s
            for (int i = 0; i < 1200; i++)
            {
                foreach (var x in buses) Array.Clear(x);
                s.Render(buses, 256);
                for (int k = 0; k < 256; k++) pcm[i * 256 + k] = buses[(int)MixBus.Ambience][2 * k];
            }
            Assert.All(pcm, x => Assert.True(float.IsFinite(x)));
            return AudioMetrics.Measure(pcm);
        }
        var temperate = Bed(Rts.Sim.Map.Biome.Temperate, 0);
        var lava = Bed(Rts.Sim.Map.Biome.Lava, 0);
        var desert = Bed(Rts.Sim.Map.Biome.Desert, 0);
        Assert.True(lava.Low > 0.8f, $"lava low share {lava.Low:F2}");
        Assert.True(desert.Centroid > 2f * temperate.Centroid || desert.Centroid > 6000f, $"desert {desert.Centroid:F0} temperate {temperate.Centroid:F0}");
        var dry = Bed(Rts.Sim.Map.Biome.Tropical, 0);
        var surf = Bed(Rts.Sim.Map.Biome.Tropical, 1);
        Assert.True(surf.RmsDb > dry.RmsDb + 3f, $"surf {surf.RmsDb:F1} dB vs dry {dry.RmsDb:F1} dB");
        Assert.True(MathF.Max(lava.PeakDb, surf.PeakDb) < -1f);

        // Old path: identical output whatever the biome.
        float[] Old(Rts.Sim.Map.Biome b)
        {
            var s = new AmbientSynth(3) { Biome = b, WindGain = 0.15f, BedGain = 0.4f, WaterNear = 1f, MusicGain = 0.3f };
            var o = new float[2 * 4096];
            s.Render(o, 4096);
            return o;
        }
        Assert.Equal(Old(Rts.Sim.Map.Biome.Temperate), Old(Rts.Sim.Map.Biome.Lava));
    }

    /// <summary>(I10) The share of water round the camera focus (the tropical surf) from the terrain heights.</summary>
    [Fact]
    public void WaterShareCountsTheGroundUnderTheWaterLevel()
    {
        int w = 64, h = 64;
        var heights = new float[(w + 1) * (h + 1)];
        for (int z = 0; z <= h; z++)
            for (int x = 0; x <= w; x++) heights[z * (w + 1) + x] = x < 32 ? 0f : 10f; // west half under water (level 5)
        var t = new Rts.Sim.Map.Terrain(w, h, heights, 5f, [], [], 1);
        Assert.Equal(1f, GameAudio.WaterShare(t, 10f, 32f, 8f));
        Assert.Equal(0f, GameAudio.WaterShare(t, 54f, 32f, 8f));
        float half = GameAudio.WaterShare(t, 32f, 32f, 8f);
        Assert.InRange(half, 0.3f, 0.7f);
    }
}
