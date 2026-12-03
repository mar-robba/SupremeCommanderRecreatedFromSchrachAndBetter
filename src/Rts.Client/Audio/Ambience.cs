using Rts.Sim.Map;

namespace Rts.Client.Audio;

/// <summary>(I10) The ambience layers of <see cref="AmbientSynth"/>: wind and the biome beds (ambience bus; beds on the
/// mixer path only) and the reclaim / build hums (SFX bus).</summary>
public sealed partial class AmbientSynth
{
    // ------------------------------------------------------------------ wind

    private Svf _windL, _windR, _windLowL, _windLowR;
    private float _gust, _gustFrom, _gustTo = 0.5f, _gustT, _gustLen = 3f;
    private int _windCtr;

    private void Wind(ref float l, ref float r, float gain)
    {
        // Smooth random gusts (new target every 2–6 s, smoothstep interpolation).
        _gustT += Dt;
        if (_gustT >= _gustLen)
        {
            _gustT = 0;
            _gustFrom = _gustTo;
            _gustTo = _rng.Range(0.1f, 1f);
            _gustLen = _rng.Range(2f, 6f);
        }
        float u = _gustT / _gustLen;
        _gust = _gustFrom + (_gustTo - _gustFrom) * u * u * (3 - 2 * u);
        if ((_windCtr++ & 31) == 0)
        {
            float fc = 260f + 520f * _gust;
            _windL.Set(fc, 0.9f);
            _windR.Set(fc * 1.13f, 0.9f);
            _windLowL.Set(140f, 0.5f);
            _windLowR.Set(150f, 0.5f);
        }
        float nl = _rng.Bipolar(), nr = _rng.Bipolar();
        float amp = gain * (0.35f + 0.65f * _gust);
        l += (_windL.Bp(nl) * 0.55f + _windLowL.Lp(nl) * 0.5f) * amp;
        r += (_windR.Bp(nr) * 0.55f + _windLowR.Lp(nr) * 0.5f) * amp;
    }

    // ------------------------------------------------------------------ construction loops

    private Svf _reclNoise;
    private float _reclPh, _reclPh2;
    private int _reclCtr;

    private void ReclaimHum(ref float l, ref float r, float gain, float pan)
    {
        float t = (float)_time;
        if ((_reclCtr++ & 31) == 0) _reclNoise.Set(1100f + 500f * MathF.Sin(t * 2.1f), 3f);
        _reclPh += 92f * Dt; if (_reclPh >= 1) _reclPh -= 1;
        _reclPh2 += 276f * Dt; if (_reclPh2 >= 1) _reclPh2 -= 1;
        float trem = 0.7f + 0.3f * MathF.Sin(t * 2f * MathF.PI * 6.5f);
        float s = (MathF.Sin(_reclPh * 2f * MathF.PI) * 0.5f + MathF.Sin(_reclPh2 * 2f * MathF.PI) * 0.2f) * trem
                  + _reclNoise.Bp(_rng.Bipolar()) * 0.6f;
        Pan(pan, out float gl, out float gr);
        l += s * gain * gl * 0.5f;
        r += s * gain * gr * 0.5f;
    }

    private Svf _buildNoise;
    private float _bPh1, _bPh2;
    private int _buildCtr;

    private void BuildHum(ref float l, ref float r, float gain, float pan)
    {
        float t = (float)_time;
        if ((_buildCtr++ & 63) == 0) _buildNoise.Set(5200f, 1.5f);
        _bPh1 += 523f * Dt; if (_bPh1 >= 1) _bPh1 -= 1;
        _bPh2 += 786f * Dt; if (_bPh2 >= 1) _bPh2 -= 1;
        float am = 0.55f + 0.45f * MathF.Sin(t * 2f * MathF.PI * 11f);
        float s = (MathF.Sin(_bPh1 * 2f * MathF.PI) * 0.35f + MathF.Sin(_bPh2 * 2f * MathF.PI) * 0.2f) * am
                  + _buildNoise.Bp(_rng.Bipolar()) * 0.35f * (0.5f + 0.5f * MathF.Sin(t * 17f));
        Pan(pan, out float gl, out float gr);
        l += s * gain * gl * 0.35f;
        r += s * gain * gr * 0.35f;
    }

    // ------------------------------------------------------------------ (I10) biome beds (mixer path only)

    /// <summary>(I10) The map's visual biome (no sim effect): picks the ambience bed. Set by <c>GameAudio</c>.</summary>
    public Biome Biome;
    /// <summary>(I10) Target gain of the close bed (birds, insects, surf, lava): louder zoomed in.</summary>
    public float BedGain;
    /// <summary>(I10) 0..1 share of water around the camera focus (the tropical surf).</summary>
    public float WaterNear;

    private float _bed, _water;

    /// <summary>(I10) The wind's share per biome on the mixer path (tundra and desert windier, lava and tropics calmer).</summary>
    private float WindScale => Biome switch
    {
        Biome.Desert => 0.9f, Biome.Tundra => 1.3f, Biome.Lava => 0.5f, Biome.Tropical => 0.6f, _ => 1f,
    };

    /// <summary>(I10) One sample of the biome bed: wind-shaped layers follow the wind gain (desert sand hiss, tundra howl),
    /// the close layers <see cref="BedGain"/> (temperate birds, tropical insects + surf near water, lava rumble +
    /// bubbles + crackle).</summary>
    private void Bed(ref float l, ref float r, float wind, float bed)
    {
        switch (Biome)
        {
            case Biome.Temperate:
                if (bed > 1e-4f) Birds(ref l, ref r, bed * 0.38f, 1f);
                break;
            case Biome.Desert:
                if (wind > 1e-4f) SandHiss(ref l, ref r, wind);
                break;
            case Biome.Tundra:
                if (wind > 1e-4f) Howl(ref l, ref r, wind);
                break;
            case Biome.Lava:
                if (bed > 1e-4f) Lava(ref l, ref r, bed);
                break;
            case Biome.Tropical:
                if (bed > 1e-4f)
                {
                    Insects(ref l, ref r, bed);
                    Birds(ref l, ref r, bed * 0.1f, 0.6f);
                    if (_water > 1e-3f) Surf(ref l, ref r, bed * _water);
                }
                break;
        }
    }

    // birds: calls of 2-6 FM chirps (40-140 ms, 2.3-4.8 kHz, sweeping), a call every 1.5-7 s, panned at random
    private float _birdWait = 1.5f, _noteT, _noteLen, _noteF0, _noteF1, _notePh, _birdGl, _birdGr, _birdAmp, _birdBase;
    private int _birdNotes;

    private void Birds(ref float l, ref float r, float gain, float rate)
    {
        if (_birdNotes == 0)
        {
            _birdWait -= Dt * rate;
            if (_birdWait > 0) return;
            _birdNotes = 2 + (int)(_rng.Next() * 5f);
            _birdBase = _rng.Range(2300f, 4800f);
            Pan(_rng.Range(-0.85f, 0.85f), out _birdGl, out _birdGr);
            _birdAmp = _rng.Range(0.35f, 1f);
            NextNote(0f);
        }
        if (_noteT >= 0f)
        {
            float u = _noteT / _noteLen;
            _notePh += (_noteF0 + (_noteF1 - _noteF0) * u) * Dt;
            if (_notePh >= 1f) _notePh -= 1f;
            float env = MathF.Sin(MathF.PI * u);
            env *= env;
            float s = MathF.Sin(2f * MathF.PI * _notePh + 0.6f * MathF.Sin(4f * MathF.PI * _notePh)) * env * _birdAmp * gain;
            l += s * _birdGl;
            r += s * _birdGr;
        }
        _noteT += Dt;
        if (_noteT >= _noteLen)
        {
            if (--_birdNotes > 0) NextNote(_rng.Range(0.03f, 0.12f));
            else _birdWait = _rng.Range(1f, 5f);
        }
    }

    private void NextNote(float gap)
    {
        _noteT = -gap;
        _noteLen = _rng.Range(0.04f, 0.14f);
        _noteF0 = _birdBase * _rng.Range(0.85f, 1.15f);
        _noteF1 = _noteF0 * _rng.Range(0.6f, 1.5f);
        _notePh = 0;
    }

    // desert: dry sand hiss above 3.5 kHz riding the gusts
    private Svf _hissL, _hissR;
    private int _hissCtr;

    private void SandHiss(ref float l, ref float r, float gain)
    {
        if ((_hissCtr++ & 1023) == 0) { _hissL.Set(3500f, 0.7f); _hissR.Set(3800f, 0.7f); }
        float a = gain * _gust * _gust * 0.45f;
        l += _hissL.Hp(_rng.Bipolar()) * a;
        r += _hissR.Hp(_rng.Bipolar()) * a;
    }

    // tundra: two resonant bands gliding 280-700 Hz with the gust = a howl
    private Svf _howlA, _howlB;
    private float _howlF = 400f;
    private int _howlCtr;

    private void Howl(ref float l, ref float r, float gain)
    {
        if ((_howlCtr++ & 31) == 0)
        {
            _howlF += ((280f + 420f * _gust) - _howlF) * 0.02f;
            _howlA.Set(_howlF, 12f);
            _howlB.Set(_howlF * 1.49f, 12f);
        }
        float n = _rng.Bipolar();
        float a = gain * _gust * MathF.Sqrt(_gust) * 0.5f;
        float ha = _howlA.Bp(n), hb = _howlB.Bp(n);
        l += (ha + 0.5f * hb) * a;
        r += (0.7f * ha + 0.8f * hb) * a;
    }

    // lava: a deep rumble (noise under 70 Hz, slowly swelling), bubbles (falling sines) and crackle
    private Svf _rumL, _rumR, _crackF;
    private float _blorpWait = 0.5f, _blorpT = -1f, _blorpLen, _blorpF, _blorpPh, _blorpGl, _blorpGr, _crack;
    private int _rumCtr;

    private void Lava(ref float l, ref float r, float gain)
    {
        if ((_rumCtr++ & 1023) == 0) { _rumL.Set(60f, 0.8f); _rumR.Set(68f, 0.8f); _crackF.Set(2400f, 1.2f); }
        float swell = 0.65f + 0.35f * MathF.Sin((float)_time * 2f * MathF.PI * 0.09f);
        float rg = gain * swell * 2.6f;
        l += _rumL.Lp(_rng.Bipolar()) * rg;
        r += _rumR.Lp(_rng.Bipolar()) * rg;
        // bubbles
        if (_blorpT < 0f)
        {
            _blorpWait -= Dt;
            if (_blorpWait <= 0f)
            {
                _blorpT = 0f;
                _blorpLen = _rng.Range(0.08f, 0.22f);
                _blorpF = _rng.Range(110f, 240f);
                _blorpPh = 0f;
                Pan(_rng.Range(-0.7f, 0.7f), out _blorpGl, out _blorpGr);
                _blorpWait = _rng.Range(0.3f, 1.8f);
            }
        }
        else
        {
            float u = _blorpT / _blorpLen;
            _blorpPh += _blorpF * (1f - 0.6f * u) * Dt;
            if (_blorpPh >= 1f) _blorpPh -= 1f;
            float env = MathF.Sin(MathF.PI * u);
            float s = MathF.Sin(2f * MathF.PI * _blorpPh) * env * gain * 0.35f;
            l += s * _blorpGl;
            r += s * _blorpGr;
            _blorpT += Dt;
            if (_blorpT >= _blorpLen) _blorpT = -1f;
        }
        // crackle: sparse pops through a band-pass
        if (_rng.Next() < 0.0004f) _crack = _rng.Range(0.4f, 1f);
        _crack *= 0.993f;
        float c = _crackF.Bp(_rng.Bipolar() * _crack) * gain * 0.35f;
        l += c;
        r += c * 0.6f;
    }

    // tropics: cicadas (pulsed 4.7-5.1 kHz noise in swelling phrases) and a cricket (4.1 kHz triplets)
    private Svf _cicL, _cicR;
    private float _cicPh, _cicEnv, _cicTarget = 0.8f, _cicT = 4f, _crkT, _crkPh;
    private int _cicCtr;

    private void Insects(ref float l, ref float r, float gain)
    {
        if ((_cicCtr++ & 1023) == 0) { _cicL.Set(4700f, 7f); _cicR.Set(5100f, 7f); }
        _cicT -= Dt;
        if (_cicT <= 0f)
        {
            _cicTarget = _cicTarget > 0.5f ? _rng.Range(0f, 0.25f) : _rng.Range(0.6f, 1f);
            _cicT = _rng.Range(3f, 9f);
        }
        _cicEnv += (_cicTarget - _cicEnv) * (Dt / 1.5f);
        _cicPh += 47f * Dt;
        if (_cicPh >= 1f) _cicPh -= 1f;
        float pulse = MathF.Sin(MathF.PI * _cicPh);
        pulse *= pulse;
        pulse *= pulse;
        float a = gain * _cicEnv * pulse * 0.07f;
        l += _cicL.Bp(_rng.Bipolar()) * a;
        r += _cicR.Bp(_rng.Bipolar()) * a;
        _crkT += Dt;
        if (_crkT >= 0.45f) _crkT -= 0.45f;
        _crkPh += 4100f * Dt;
        if (_crkPh >= 1f) _crkPh -= 1f;
        if (_crkT < 0.09f)
        {
            float u = (_crkT % 0.03f) / 0.03f, e = MathF.Sin(MathF.PI * u);
            float c = MathF.Sin(2f * MathF.PI * _crkPh) * e * e * gain * 0.06f;
            l += c * 0.4f;
            r += c * 0.9f;
        }
    }

    // surf: a wave every 6.5-11 s (a swell, the crash, a long wash), low-passed noise whose cutoff follows the wave
    private Svf _surfL, _surfR;
    private float _waveT, _waveLen = 8f;
    private int _surfCtr;

    private void Surf(ref float l, ref float r, float gain)
    {
        _waveT += Dt;
        if (_waveT >= _waveLen) { _waveT = 0f; _waveLen = _rng.Range(6.5f, 11f); }
        float u = _waveT / _waveLen, w = u < 0.35f ? (u / 0.35f) * (u / 0.35f) : MathF.Exp(-(u - 0.35f) * 6f);
        if ((_surfCtr++ & 31) == 0) { float fc = 300f + 2200f * w; _surfL.Set(fc, 0.6f); _surfR.Set(fc * 1.1f, 0.6f); }
        float a = gain * (0.25f + 0.75f * w) * 0.5f;
        l += _surfL.Lp(_rng.Bipolar()) * a;
        r += _surfR.Lp(_rng.Bipolar()) * a;
    }
}
