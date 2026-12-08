using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Rts.Client.Audio;

/// <summary>
/// <c>--audio-dump DIR [--audio-only id,id]</c> (no window, no device): synthesizes the sound bank on one thread (time
/// printed), writes a WAV per sound × variant, 60 s of music and of ambience, <c>metrics.csv</c> and one spectrogram
/// sheet <c>spectrograms.png</c> (log frequency 40 Hz - 18 kHz, one cell per sound, variant 0), and prints every
/// metric with the result of <see cref="SoundChecks"/> (exit 1 = a sound breaks a rule). Pure C# (own WAV / PNG writers,
/// a 3×5 pixel font), so an agent can read the sheet.
/// </summary>
public static class AudioDump
{
    public static bool TryRun(string[] args, out int exit)
    {
        exit = 0;
        int i = Array.IndexOf(args, "--audio-dump");
        if (i < 0) return false;
        string dir = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[i + 1] : "screenshots/audio";
        int o = Array.IndexOf(args, "--audio-only");
        var only = o >= 0 && o + 1 < args.Length
            ? new HashSet<string>(args[o + 1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase)
            : null;
        exit = Run(dir, only);
        return true;
    }

    public static int Run(string dir, HashSet<string>? only)
    {
        Directory.CreateDirectory(dir);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var bank = SoundBank.GenerateAll();
        var loops = MotionSounds.Generate(); // (I9) motion loops, synthesized with the bank in game too
        double ms = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"Audio dump: {bank.Sum(v => v.Length)} buffers of {SoundBank.Count} sounds + {loops.Length} motion loop buffers synthesized in {ms:F0} ms (one thread)");
        var csv = new StringBuilder("id,variant,class,gain,seconds,peak_db,rms_db,lufs,lufs_max_played,dc,tail_db,centroid_hz,sub,low,lowmid,mid,high,failures\n");
        var cells = new List<(string label, float[] pcm)>();
        int failed = 0;
        Console.WriteLine($"{"sound",-22} v {"class",-14} {"sec",5} {"peak",6} {"LUFSp",6} {"tail",6} {"centr",6} {"low",5} {"brt",5}  result");
        for (int id = 0; id < SoundBank.Count; id++)
        {
            var sid = (SoundId)id;
            if (only != null && !only.Contains(sid.ToString())) continue;
            var info = SoundBank.Info(sid);
            var cls = SoundChecks.ClassOf(sid);
            for (int v = 0; v < bank[id].Length; v++)
            {
                var pcm = bank[id][v];
                var s = AudioMetrics.Measure(pcm);
                string fail = SoundChecks.Failures(s, cls, info.Gain);
                if (fail.Length > 0) failed++;
                float played = s.MaxMomentary + AudioMetrics.Db(info.Gain);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{sid,-22} {v} {cls,-14} {s.Duration,5:F2} {s.PeakDb,6:F1} {played,6:F1} {s.TailDb,6:F0} {s.Centroid,6:F0} {s.Low,5:F2} {s.Bright,5:F2}  {(fail.Length == 0 ? "ok" : "FAIL " + fail)}"));
                csv.Append(string.Create(CultureInfo.InvariantCulture,
                    $"{sid},{v},{cls},{info.Gain},{s.Duration:F3},{s.PeakDb:F2},{s.RmsDb:F2},{s.Loudness:F2},{played:F2},{s.Dc:F5},{s.TailDb:F1},{s.Centroid:F0},{string.Join(",", s.Bands.Select(b => b.ToString("F3", CultureInfo.InvariantCulture)))},\"{fail}\"\n"));
                WriteWav(Path.Combine(dir, $"{sid}_{v}.wav"), pcm, 1);
                if (v == 0) cells.Add(($"{sid} {s.Duration:F2}S", pcm));
            }
        }
        for (int b = 0; b < loops.Length; b++) // (I9) motion loops: their own rules (MotionSounds.Failures)
        {
            var kind = (LoopKind)(b % MotionSounds.Kinds);
            string name = MotionSounds.Name(b);
            if (kind == LoopKind.None || (only != null && !only.Contains(name) && !only.Contains("loops"))) continue;
            var pcm = loops[b];
            var s = AudioMetrics.Measure(pcm);
            string fail = MotionSounds.Failures(b, pcm);
            if (fail.Length > 0) failed++;
            float played = s.Loudness + AudioMetrics.Db(MotionSounds.Gain(kind));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{name,-22} - {"loop",-14} {s.Duration,5:F2} {s.PeakDb,6:F1} {played,6:F1} {MotionSounds.SeamRatio(pcm),6:F2} {s.Centroid,6:F0} {s.Low,5:F2} {s.Bright,5:F2}  {(fail.Length == 0 ? "ok" : "FAIL " + fail)}"));
            csv.Append(string.Create(CultureInfo.InvariantCulture,
                $"{name},0,loop,{MotionSounds.Gain(kind)},{s.Duration:F3},{s.PeakDb:F2},{s.RmsDb:F2},{s.Loudness:F2},{played:F2},{s.Dc:F5},{s.TailDb:F1},{s.Centroid:F0},{string.Join(",", s.Bands.Select(x => x.ToString("F3", CultureInfo.InvariantCulture)))},\"{fail}\"\n"));
            WriteWav(Path.Combine(dir, $"{name}.wav"), pcm, 1);
            cells.Add(($"{name.ToUpperInvariant()} {s.Duration:F2}S", pcm));
        }
        var streams = new List<(string name, float[] l, float[] r)>();
        if (only == null || only.Contains("music") || only.Contains("ambience")) streams.AddRange(RenderStreams(60f));
        // (I10) through the mixer (limiter included): the biome beds, the four music levels, the stingers
        bool beds = only == null || only.Contains("beds") || only.Contains("ambience");
        bool layers = only == null || only.Contains("layers") || only.Contains("music");
        if (beds || layers) streams.AddRange(RenderMixStreams(beds, layers));
        foreach (var (name, l, r) in streams)
            {
                var mono = new float[l.Length];
                for (int k = 0; k < l.Length; k++) mono[k] = 0.5f * (l[k] + r[k]);
                var sl = AudioMetrics.Measure(l);
                var sr = AudioMetrics.Measure(r);
                string fail = StreamFailures(name, sl, sr);
                if (fail.Length > 0) failed++;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{name,-22} - {"stream",-14} {sl.Duration,5:F0} {MathF.Max(sl.PeakDb, sr.PeakDb),6:F1} {sl.Loudness,6:F1} {"",6} {sl.Centroid,6:F0} {sl.Low,5:F2} {sl.Bright,5:F2}  {(fail.Length == 0 ? "ok" : "FAIL " + fail)}"));
                var st = new float[l.Length * 2];
                for (int k = 0; k < l.Length; k++) { st[2 * k] = l[k]; st[2 * k + 1] = r[k]; }
                int secs = (int)MathF.Round(l.Length / (float)Synth.SampleRate);
                WriteWav(Path.Combine(dir, $"{name}_{secs}s.wav"), st, 2);
                cells.Add(($"{name.ToUpperInvariant()} {secs}S", mono));
            }
        File.WriteAllText(Path.Combine(dir, "metrics.csv"), csv.ToString());
        string sheet = Path.Combine(dir, "spectrograms.png");
        WriteSheet(sheet, cells);
        Console.WriteLine($"Audio dump: {cells.Count} spectrograms in {sheet}, WAVs and metrics.csv in {dir}; {failed} buffer(s) break a rule");
        return failed > 0 ? 1 : 0;
    }

    // ------------------------------------------------------------------ streams

    /// <summary>Loudness window (integrated, per channel) and no clipping of the 60 s music / ambience renders.</summary>
    public static readonly (float min, float max) MusicWindow = (-34f, -16f), AmbienceWindow = (-36f, -16f);
    /// <summary>(I10) Loudness window of a biome bed at mid zoom (quieter than the ambience at its loudest).</summary>
    public static readonly (float min, float max) BedWindow = (-40f, -20f);

    public static string StreamFailures(string name, AudioStats l, AudioStats r)
    {
        var w = name.StartsWith("music") || name.StartsWith("stinger") ? MusicWindow : name.StartsWith("bed_") ? BedWindow : AmbienceWindow;
        var f = new List<string>();
        if (!l.Finite || !r.Finite) f.Add("NaN/Inf");
        if (MathF.Max(l.PeakDb, r.PeakDb) > SoundChecks.MaxPeakDb) f.Add($"peak {MathF.Max(l.PeakDb, r.PeakDb):F2} dB");
        foreach (var s in new[] { l, r })
            if (s.Loudness < w.min || s.Loudness > w.max) f.Add($"loudness {s.Loudness:F1} outside [{w.min}, {w.max}]");
        return string.Join("; ", f.Distinct());
    }

    /// <summary>60 s (or <paramref name="seconds"/>) of the music alone (default music volume) and of the in-game
    /// ambience at its loudest (wind zoomed out, build and reclaim hums at full gain), as (name, left, right).</summary>
    public static IEnumerable<(string name, float[] l, float[] r)> RenderStreams(float seconds)
    {
        var defaults = new AudioSettings();
        yield return Render(new AmbientSynth(7) { MusicGain = defaults.Music }, seconds, "music");
        yield return Render(new AmbientSynth(7)
        {
            WindGain = defaults.Ambient * 0.42f, ReclaimGain = 0.55f, ReclaimPan = -0.4f, BuildGain = 0.4f, BuildPan = 0.4f,
        }, seconds, "ambience");
    }

    /// <summary>(I10) The mixer path (<see cref="AmbientSynth"/> as a source of a <see cref="Mixer"/>, master limiter
    /// included): each biome bed 20 s (ambience at default volume, mid zoom; tropical with water around), the music levels
    /// calm / tension / battle / heavy 30 s each (<see cref="MusicDirector.Gains"/>), each stinger 8 s over the calm pad.</summary>
    public static IEnumerable<(string name, float[] l, float[] r)> RenderMixStreams(bool beds, bool layers)
    {
        var d = new AudioSettings();
        if (beds)
            foreach (var b in Enum.GetValues<Rts.Sim.Map.Biome>())
                yield return RenderMix(new AmbientSynth(7)
                {
                    Biome = b, WindGain = d.Ambient * 0.25f, BedGain = d.Ambient * 0.7f,
                    WaterNear = b == Rts.Sim.Map.Biome.Tropical ? 1f : 0f,
                }, 20f, "bed_" + b.ToString().ToLowerInvariant(), null);
        if (!layers) yield break;
        string[] level = ["calm", "tension", "battle", "heavy"];
        for (int k = 0; k < level.Length; k++)
        {
            var s = new AmbientSynth(7) { MusicGain = d.Music, Tension = MusicDirector.Enter[k] };
            MusicDirector.Gains[k].CopyTo(s.LayerTarget, 0);
            yield return RenderMix(s, 30f, "music_" + level[k], null);
        }
        foreach (var st in new[] { MusicStinger.Experimental, MusicStinger.Nuke, MusicStinger.Victory, MusicStinger.Defeat })
            yield return RenderMix(new AmbientSynth(7) { MusicGain = d.Music }, 8f,
                "stinger_" + st.ToString().ToLowerInvariant(), st);
    }

    private static (string, float[], float[]) RenderMix(AmbientSynth synth, float seconds, string name, MusicStinger? stinger)
    {
        var mixer = new Mixer();
        mixer.Sources[0] = synth;
        if (stinger is { } st) synth.Stinger(st);
        int frames = (int)(seconds * Synth.SampleRate), block = Mixer.BlockFrames;
        var l = new float[frames];
        var r = new float[frames];
        var buf = new float[block * 2];
        for (int k = 0; k < frames; k += block)
        {
            mixer.Render(buf, block);
            for (int j = 0; j < block && k + j < frames; j++) { l[k + j] = buf[2 * j]; r[k + j] = buf[2 * j + 1]; }
        }
        return (name, l, r);
    }

    private static (string, float[], float[]) Render(AmbientSynth synth, float seconds, string name)
    {
        int frames = (int)(seconds * Synth.SampleRate), block = 4096;
        var l = new float[frames];
        var r = new float[frames];
        var buf = new float[block * 2];
        for (int k = 0; k < frames; k += block)
        {
            synth.Render(buf, block);
            for (int j = 0; j < block && k + j < frames; j++) { l[k + j] = buf[2 * j]; r[k + j] = buf[2 * j + 1]; }
        }
        return (name, l, r);
    }

    // ------------------------------------------------------------------ files

    public static void WriteWav(string path, ReadOnlySpan<float> interleaved, int channels)
    {
        var pcm = Synth.ToPcm16(interleaved);
        using var w = new BinaryWriter(File.Create(path));
        int bytes = pcm.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(Synth.SampleRate);
        w.Write(Synth.SampleRate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (short s in pcm) w.Write(s);
    }

    private const int CellW = 200, CellH = 80, LabelH = 14, Cols = 6, Pad = 6;

    /// <summary>Grid of spectrograms (x = the sound's whole duration, y = log frequency 40 Hz - 18 kHz, colour = level
    /// -84..0 dB) with the sound name and length above each cell.</summary>
    public static void WriteSheet(string path, List<(string label, float[] pcm)> cells)
    {
        int rows = Math.Max(1, (cells.Count + Cols - 1) / Cols);
        int w = Pad + Cols * (CellW + Pad), h = Pad + rows * (CellH + LabelH + Pad);
        var img = new byte[w * h * 3];
        Array.Fill(img, (byte)18);
        const int n = 1024;
        var power = new float[n / 2];
        var re = new float[n];
        var im = new float[n];
        double ref0 = Math.Pow(n / 4.0, 2);
        for (int c = 0; c < cells.Count; c++)
        {
            int x0 = Pad + c % Cols * (CellW + Pad), y0 = Pad + c / Cols * (CellH + LabelH + Pad);
            DrawText(img, w, x0, y0 + 2, cells[c].label.ToUpperInvariant(), 210, 210, 210);
            var pcm = cells[c].pcm;
            for (int col = 0; col < CellW; col++)
            {
                Array.Clear(power);
                int start = (int)((long)col * Math.Max(0, pcm.Length - n) / CellW);
                AudioMetrics.AddFramePower(pcm, start, power, re, im);
                for (int row = 0; row < CellH; row++)
                {
                    float f = 40f * MathF.Pow(18000f / 40f, row / (float)(CellH - 1));
                    int bin = Math.Clamp((int)MathF.Round(f * n / Synth.SampleRate), 1, n / 2 - 1);
                    float db = (float)(10 * Math.Log10(Math.Max(power[bin], 1e-12) / ref0));
                    var (r, g, b) = Heat(Math.Clamp((db + 84f) / 84f, 0f, 1f));
                    int p = ((y0 + LabelH + CellH - 1 - row) * w + x0 + col) * 3;
                    img[p] = r; img[p + 1] = g; img[p + 2] = b;
                }
            }
        }
        WritePng(path, img, w, h);
    }

    private static (byte, byte, byte) Heat(float t)
    {
        // black → blue → magenta → orange → yellow-white
        ReadOnlySpan<float> k = [0, 0, 0, 0.25f, 0.05f, 0.05f, 0.5f, 0.55f, 0.1f, 0.55f, 0.75f, 1f, 0.45f, 0.1f, 1f, 1f, 1f, 0.85f];
        float x = t * 5f;
        int i = Math.Min(4, (int)x);
        float u = x - i;
        Span<byte> c = stackalloc byte[3];
        for (int ch = 0; ch < 3; ch++) c[ch] = (byte)(255 * (k[i * 3 + ch] + (k[(i + 1) * 3 + ch] - k[i * 3 + ch]) * u));
        return (c[0], c[1], c[2]);
    }

    // 3×5 glyphs, rows top to bottom, 3 bits per row (MSB = left).
    private static readonly Dictionary<char, int> Glyphs = new()
    {
        ['A'] = 0b010_101_111_101_101, ['B'] = 0b110_101_110_101_110, ['C'] = 0b011_100_100_100_011, ['D'] = 0b110_101_101_101_110,
        ['E'] = 0b111_100_110_100_111, ['F'] = 0b111_100_110_100_100, ['G'] = 0b011_100_101_101_011, ['H'] = 0b101_101_111_101_101,
        ['I'] = 0b111_010_010_010_111, ['J'] = 0b001_001_001_101_010, ['K'] = 0b101_101_110_101_101, ['L'] = 0b100_100_100_100_111,
        ['M'] = 0b101_111_111_101_101, ['N'] = 0b110_101_101_101_101, ['O'] = 0b010_101_101_101_010, ['P'] = 0b110_101_110_100_100,
        ['Q'] = 0b010_101_101_110_011, ['R'] = 0b110_101_110_101_101, ['S'] = 0b011_100_010_001_110, ['T'] = 0b111_010_010_010_010,
        ['U'] = 0b101_101_101_101_111, ['V'] = 0b101_101_101_101_010, ['W'] = 0b101_101_111_111_101, ['X'] = 0b101_101_010_101_101,
        ['Y'] = 0b101_101_010_010_010, ['Z'] = 0b111_001_010_100_111, ['0'] = 0b111_101_101_101_111, ['1'] = 0b010_110_010_010_111,
        ['2'] = 0b110_001_010_100_111, ['3'] = 0b110_001_010_001_110, ['4'] = 0b101_101_111_001_001, ['5'] = 0b111_100_110_001_110,
        ['6'] = 0b011_100_111_101_111, ['7'] = 0b111_001_010_010_010, ['8'] = 0b111_101_111_101_111, ['9'] = 0b111_101_111_001_110,
        ['.'] = 0b000_000_000_000_010, ['_'] = 0b000_000_000_000_111, ['-'] = 0b000_000_111_000_000, [':'] = 0b000_010_000_010_000,
    };

    private static void DrawText(byte[] img, int w, int x, int y, string text, byte r, byte g, byte b)
    {
        foreach (char ch in text)
        {
            if (Glyphs.TryGetValue(ch, out int bits))
                for (int row = 0; row < 5; row++)
                    for (int col = 0; col < 3; col++)
                        if ((bits >> ((4 - row) * 3 + (2 - col)) & 1) != 0)
                            for (int dy = 0; dy < 2; dy++)
                                for (int dx = 0; dx < 2; dx++)
                                {
                                    int px = x + col * 2 + dx, py = y + row * 2 + dy;
                                    if (px < 0 || px >= w || py < 0 || py * w * 3 >= img.Length) continue;
                                    int p = (py * w + px) * 3;
                                    img[p] = r; img[p + 1] = g; img[p + 2] = b;
                                }
            x += 8;
        }
    }

    /// <summary>Minimal PNG writer: 8-bit RGB, filter 0, one zlib IDAT chunk.</summary>
    public static void WritePng(string path, byte[] rgb, int w, int h)
    {
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
            for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(rgb, y * w * 3, w * 3); }
        using var f = File.Create(path);
        f.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BE(ihdr, 0, w); BE(ihdr, 4, h);
        ihdr[8] = 8; ihdr[9] = 2;
        Chunk(f, "IHDR", ihdr);
        Chunk(f, "IDAT", raw.ToArray());
        Chunk(f, "IEND", []);
    }

    private static void BE(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var head = new byte[8];
        BE(head, 0, data.Length);
        Encoding.ASCII.GetBytes(type, 0, 4, head, 4);
        s.Write(head);
        s.Write(data);
        uint crc = Crc(Crc(0xFFFFFFFFu, head.AsSpan(4)), data) ^ 0xFFFFFFFFu;
        var c = new byte[4];
        BE(c, 0, (int)crc);
        s.Write(c);
    }

    private static uint[]? _crcTable;

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        var t = _crcTable ??= Enumerable.Range(0, 256).Select(n =>
        {
            uint c = (uint)n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            return c;
        }).ToArray();
        foreach (byte b in data) crc = t[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}
