namespace Rts.Client.Audio;

/// <summary>(I10) The ambience layers of <see cref="AmbientSynth"/>: wind (ambience bus) and the reclaim / build hums
/// (SFX bus).</summary>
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
}
