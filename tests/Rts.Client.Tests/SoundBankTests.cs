using Rts.Client.Audio;

namespace Rts.Client.Tests;

/// <summary>(I9) Every synthesized buffer measured against the rules of <see cref="SoundChecks"/> (peak, DC, tail,
/// loudness and duration window of its class), the brightness order of the weapon families, and the 60 s music /
/// ambience renders. The same numbers are printed by <c>--audio-dump DIR</c>.</summary>
public class SoundBankTests
{
    private static readonly Lazy<float[][][]> Bank = new(SoundBank.GenerateAll);
    private static readonly Lazy<AudioStats[][]> Stats = new(() =>
        Bank.Value.Select(vs => vs.Select(v => AudioMetrics.Measure(v)).ToArray()).ToArray());

    private static AudioStats S(SoundId id, int v = 0) => Stats.Value[(int)id][v];
    private static float MeanCentroid(SoundId id) => Stats.Value[(int)id].Average(s => s.Centroid);

    [Fact]
    public void EveryBufferPassesTheRulesOfItsClass()
    {
        var failures = new List<string>();
        for (int id = 0; id < SoundBank.Count; id++)
        {
            var sid = (SoundId)id;
            for (int v = 0; v < Stats.Value[id].Length; v++)
            {
                string f = SoundChecks.Failures(Stats.Value[id][v], SoundChecks.ClassOf(sid), SoundBank.Info(sid).Gain);
                if (f.Length > 0) failures.Add($"{sid}_{v} ({SoundChecks.ClassOf(sid)}): {f}");
            }
        }
        Assert.True(failures.Count == 0, "sounds out of their rules:\n" + string.Join("\n", failures));
    }

    [Fact]
    public void WeaponFamiliesAreOrderedByBrightness()
    {
        // Mean spectral centroid over the variants: lasers sit above cannons, cannons above explosions, small blasts
        // above large ones (the mix stays readable when they overlap).
        float laser = MeanCentroid(SoundId.Laser), cannon = MeanCentroid(SoundId.Cannon);
        float small = MeanCentroid(SoundId.ExplosionSmall), large = MeanCentroid(SoundId.ExplosionLarge);
        Assert.True(laser > cannon * 1.5f, $"laser {laser:F0} Hz vs cannon {cannon:F0} Hz");
        Assert.True(cannon > small * 1.03f, $"cannon {cannon:F0} Hz vs small explosion {small:F0} Hz");
        Assert.True(small > large, $"small explosion {small:F0} Hz vs large {large:F0} Hz");
        // Explosions by size get louder as they get bigger (as played, after the bank gain).
        float Played(SoundId id) => S(id).MaxMomentary + AudioMetrics.Db(SoundBank.Info(id).Gain);
        Assert.True(Played(SoundId.ExplosionSmall) < Played(SoundId.ExplosionLarge));
        Assert.True(Played(SoundId.ExplosionLarge) < Played(SoundId.NukeExplosion));
    }

    [Fact]
    public void EveryClassWindowIsConsistent()
    {
        foreach (var c in Enum.GetValues<SoundClass>())
        {
            var w = SoundChecks.Window(c);
            Assert.True(w.MinLufs < w.MaxLufs && w.MinSeconds < w.MaxSeconds, c.ToString());
        }
        Assert.True(SoundChecks.Window(SoundClass.Ui).MaxLufs <= SoundChecks.Window(SoundClass.ExplosionLarge).MaxLufs);
    }

    [Fact]
    public void MusicAndAmbienceStreamsDoNotClipAndSitInTheirWindows()
    {
        foreach (var (name, l, r) in AudioDump.RenderStreams(60f))
        {
            var sl = AudioMetrics.Measure(l);
            var sr = AudioMetrics.Measure(r);
            Assert.Equal(60f * Synth.SampleRate, l.Length, 1f);
            string f = AudioDump.StreamFailures(name, sl, sr);
            Assert.True(f.Length == 0, $"{name}: {f}");
        }
    }

    [Fact]
    public void WavAndPngWritersProduceValidHeaders()
    {
        string dir = Path.Combine(Path.GetTempPath(), "rts-audio-test-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        try
        {
            string wav = Path.Combine(dir, "a.wav");
            AudioDump.WriteWav(wav, Bank.Value[(int)SoundId.UiClick][0], 1);
            var w = File.ReadAllBytes(wav);
            Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(w, 0, 4));
            Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(w, 8, 4));
            Assert.Equal(44 + Bank.Value[(int)SoundId.UiClick][0].Length * 2, w.Length);
            Assert.Equal(Synth.SampleRate, BitConverter.ToInt32(w, 24));

            string png = Path.Combine(dir, "s.png");
            AudioDump.WriteSheet(png, [("CLICK", Bank.Value[(int)SoundId.UiClick][0]), ("BOOM", Bank.Value[(int)SoundId.ExplosionLarge][0])]);
            var p = File.ReadAllBytes(png);
            Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A }, p[..8]);
            Assert.True(p.Length > 1000);
        }
        finally { Directory.Delete(dir, true); }
    }
}
