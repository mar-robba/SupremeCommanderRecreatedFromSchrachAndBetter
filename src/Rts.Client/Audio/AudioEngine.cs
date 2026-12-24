using Rts.Platform.Media;

namespace Rts.Client.Audio;

/// <summary>
/// Thin layer over the loudspeakers (<see cref="ISoundOut"/>): opens the device (never throws: <see cref="Ready"/> is false without a
/// device), turns synthesized PCM into sounds, and plays them through per-sound voice pools (twins of a sound) with
/// volume / pan / pitch per play, voice stealing and a real-time stereo stream for <see cref="AmbientSynth"/>.
/// (I10) With the mixer on (<see cref="OpenStream"/> mixer: true) the sounds are not handed to the device: every one-shot,
/// the voice lines and the continuous layers go through <see cref="Audio.Mixer"/>, rendered on the device thread by the
/// stream's callback; without it (the "Low" audio path) everything is as before I10.
/// All calls are no-ops when not ready. Main thread only (the mixer callback excepted).
/// </summary>
public sealed class AudioEngine(ISoundOut? output = null) : IDisposable
{
    private sealed class Voice
    {
        public required ISound Sound;
        public bool Twin;
        public double Started;
    }

    private readonly ISoundOut _out = output ?? SoundOut.Backend;

    public bool Ready { get; private set; }
    public string Status { get; private set; } = "not initialized";
    private readonly List<Voice>[] _voices = new List<Voice>[SoundBank.Count];
    private readonly Random _rand = new();
    private ISoundStream? _stream;
    private float[] _streamBuf = [];
    private bool _ownsDevice;

    public bool SoundsLoaded { get; private set; }

    /// <summary>(I10) The mixer, or null on the old path (sounds of the device + a stream pumped by the main thread).</summary>
    public Mixer? Mixer { get; private set; }
    private int[][] _mixSamples = new int[SoundBank.Count][];

    /// <summary>Opens the audio device. Returns false (and stays silent) if there is none.</summary>
    public bool Init()
    {
        try
        {
            if (!_out.IsOpen)
            {
                _out.Open();
                _ownsDevice = true;
            }
            Ready = _out.IsOpen;
            Status = Ready ? "ok" : "no audio device" + (_out.Error is { } why ? $" ({why})" : "");
        }
        catch (Exception e)
        {
            Ready = false;
            Status = "audio init failed: " + e.Message;
        }
        if (!Ready) Console.Error.WriteLine("Audio disabled: " + Status);
        return Ready;
    }

    /// <summary>Uploads the synthesized sounds (from <see cref="SoundBank.GenerateAll"/>) into voice pools.</summary>
    public void LoadBank(float[][][] bank)
    {
        if (!Ready || SoundsLoaded) return;
        if (Mixer != null)
        {
            for (int id = 0; id < bank.Length && id < _mixSamples.Length; id++)
                _mixSamples[id] = bank[id].Select(pcm => Mixer.AddSample(pcm, Synth.SampleRate)).Where(i => i >= 0).ToArray();
            SoundsLoaded = true;
            return;
        }
        for (int id = 0; id < bank.Length && id < _voices.Length; id++)
        {
            var list = new List<Voice>();
            var variants = new List<ISound>();
            foreach (var pcm in bank[id])
                if (_out.Load(Synth.ToPcm16(pcm), Synth.SampleRate, 1) is { } s) variants.Add(s);
            if (variants.Count == 0) { _voices[id] = list; continue; }
            int voices = Math.Max(variants.Count, SoundBank.Info((SoundId)id).Voices);
            for (int v = 0; v < voices; v++)
            {
                var src = variants[v % variants.Count];
                if (v < variants.Count) list.Add(new Voice { Sound = src });
                else if (src.Twin() is { } twin) list.Add(new Voice { Sound = twin, Twin = true });
            }
            _voices[id] = list;
        }
        SoundsLoaded = true;
    }

    /// <summary>
    /// Plays a sound on a free voice (random variant); if all voices are busy, steals the oldest one that has
    /// played at least <paramref name="minStealAge"/> seconds. Returns false if nothing was played.
    /// </summary>
    public bool Play(SoundId id, float volume, float pan = 0, float pitch = 1, double minStealAge = 0.05, float far = 0)
    {
        if (!SoundsLoaded || volume <= 0.001f) return false;
        if (Mixer != null)
        {
            var samples = _mixSamples[(int)id];
            if (samples == null || samples.Length == 0) return false;
            return Mixer.Play(samples[_rand.Next(samples.Length)], MixClasses.BusOf(id), MixClasses.PriorityOf(id), volume, pan,
                pitch, far, group: (int)id, limit: SoundBank.Info(id).Voices);
        }
        var list = _voices[(int)id];
        if (list == null || list.Count == 0) return false;
        double now = GameWindow.Time();
        Voice? pick = null;
        int start = _rand.Next(list.Count);
        for (int k = 0; k < list.Count; k++)
        {
            var v = list[(start + k) % list.Count];
            if (!v.Sound.IsPlaying) { pick = v; break; }
        }
        if (pick == null)
        {
            foreach (var v in list)
                if (pick == null || v.Started < pick.Started) pick = v;
            if (pick == null || now - pick.Started < minStealAge) return false;
            pick.Sound.Stop();
        }
        pick.Sound.SetVolume(Math.Clamp(volume, 0f, 1f));
        pick.Sound.SetPan(Math.Clamp(pan, -1f, 1f));
        pick.Sound.SetPitch(Math.Clamp(pitch, 0.25f, 4f));
        pick.Sound.Play();
        pick.Started = now;
        return true;
    }

    /// <summary>Number of voices of a sound currently playing.</summary>
    public int Playing(SoundId id)
    {
        if (Mixer != null) return Mixer.Playing((int)id);
        var list = _voices[(int)id];
        if (!SoundsLoaded || list == null) return 0;
        int n = 0;
        foreach (var v in list) if (v.Sound.IsPlaying) n++;
        return n;
    }

    public void SetMasterVolume(float v)
    {
        if (Ready) _out.SetMasterVolume(Math.Clamp(v, 0f, 1f));
    }

    // ------------------------------------------------------------------ real-time stream

    /// <summary>Opens a stereo float stream fed by <see cref="PumpStream"/> (sub-buffers of <paramref name="frames"/>), or
    /// (I10, <paramref name="mixer"/>) by the <see cref="Audio.Mixer"/>, called on the device thread.</summary>
    public void OpenStream(int frames = 4096, bool mixer = false)
    {
        if (!Ready || _stream != null) return;
        if (mixer)
        {
            try
            {
                var mix = Mixer = new Mixer(Synth.SampleRate);
                _stream = _out.OpenStream(Synth.SampleRate, samples => mix.Render(samples, samples.Length / 2));
                if (_stream != null)
                {
                    _stream.Play();
                    return;
                }
            }
            catch (Exception e) { Console.Error.WriteLine("Audio mixer disabled: " + e.Message); }
            Mixer = null; // fall back to the old path
        }
        try
        {
            _stream = _out.OpenStream(Synth.SampleRate, frames);
            _streamBuf = new float[frames * 2];
            _stream?.Play();
        }
        catch (Exception e)
        {
            _stream = null;
            Console.Error.WriteLine("Audio stream disabled: " + e.Message);
        }
    }

    /// <summary>Refills the stream's processed sub-buffers by calling the generator (main thread, once per frame).</summary>
    public void PumpStream(AmbientSynth synth)
    {
        if (_stream == null) return;
        if (Mixer != null) // (I10) the callback renders; only keep the stream playing
        {
            if (!_stream.IsPlaying) _stream.Play();
            return;
        }
        for (int guard = 0; guard < 2 && _stream.WantsBlock; guard++)
        {
            synth.Render(_streamBuf, _streamBuf.Length / 2);
            _stream.Write(_streamBuf);
        }
        if (!_stream.IsPlaying) _stream.Play();
    }

    public void Dispose()
    {
        if (!Ready) return;
        _stream?.Dispose();
        _stream = null;
        foreach (var list in _voices)
        {
            if (list == null) continue;
            foreach (var v in list) if (v.Twin) v.Sound.Dispose();
            foreach (var v in list) if (!v.Twin) v.Sound.Dispose();
            list.Clear();
        }
        SoundsLoaded = false;
        Mixer = null;
        if (_ownsDevice) _out.Close();
        Ready = false;
    }
}
