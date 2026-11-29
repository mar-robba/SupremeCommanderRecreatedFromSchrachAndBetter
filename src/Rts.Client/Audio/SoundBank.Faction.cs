namespace Rts.Client.Audio;

/// <summary>
/// (I9) Faction weapon voices and impacts by target. <see cref="SoundRecipes"/> picks them from the firing unit's
/// faction <see cref="SoundStyle"/> and the weapon's class. Industrial (UEF): mechanical, metallic, noise bodies with
/// inharmonic rings and saturation (gauss cannons, railguns, rocket motors, flak, howitzers, torpedo tubes).
/// Electronic (Cybran): synthetic, buzzy, FM / square sweeps and crackle (pulse lasers, electron bolters, disintegrators,
/// EMP, proton cannons and artillery, nanodart missiles, electron flak, torpedoes). <c>SoundBankTests</c> checks that the
/// two versions of one weapon class differ measurably (centroid or band energies).
/// </summary>
public static partial class SoundBank
{
    private static SoundInfo FactionInfo(SoundId id) => id switch
    {
        SoundId.GaussCannon => new(0.42f, 8, 1f, 3),
        SoundId.GaussHeavy => new(0.58f, 4, 1.3f, 2),
        SoundId.Railgun => new(0.3f, 6, 1f, 3),
        SoundId.UefMissile => new(0.36f, 6, 1f, 3),
        SoundId.UefFlak => new(0.38f, 5, 1.1f, 3),
        SoundId.UefArtillery => new(0.55f, 5, 1.4f, 3),
        SoundId.UefTorpedo => new(0.4f, 4, 1f, 2),
        SoundId.PulseLaser => new(0.28f, 8, 0.9f, 3),
        SoundId.ElectronBolter => new(0.34f, 6, 1f, 3),
        SoundId.HeavyLaser => new(0.5f, 4, 1.3f, 2),
        SoundId.EmpCannon => new(0.5f, 4, 1.3f, 2),
        SoundId.ProtonCannon => new(0.42f, 8, 1f, 3),
        SoundId.ProtonArtillery => new(0.55f, 5, 1.4f, 3),
        SoundId.Nanodart => new(0.34f, 6, 1f, 3),
        SoundId.ElectronFlak => new(0.36f, 5, 1.1f, 3),
        SoundId.CybranTorpedo => new(0.4f, 4, 1f, 2),
        SoundId.ImpactMetal => new(0.33f, 6, 0.7f, 3),
        SoundId.ImpactWater => new(0.34f, 5, 0.8f, 3),
        SoundId.SplashLarge => new(0.5f, 4, 1.2f, 2),
        _ => AckInfo(id), // SoundBank.Acks.cs
    };

    private static float[] GenerateFaction(SoundId id, ref SynthRng r) => id switch
    {
        SoundId.GaussCannon => GaussCannon(ref r, 1f),
        SoundId.GaussHeavy => GaussCannon(ref r, 1.8f),
        SoundId.Railgun => Railgun(ref r),
        SoundId.UefMissile => UefMissile(ref r),
        SoundId.UefFlak => UefFlak(ref r),
        SoundId.UefArtillery => UefArtillery(ref r),
        SoundId.UefTorpedo => Torpedo(ref r, false),
        SoundId.PulseLaser => PulseLaser(ref r),
        SoundId.ElectronBolter => ElectronBolter(ref r),
        SoundId.HeavyLaser => HeavyLaser(ref r),
        SoundId.EmpCannon => EmpCannon(ref r),
        SoundId.ProtonCannon => ProtonCannon(ref r),
        SoundId.ProtonArtillery => ProtonArtillery(ref r),
        SoundId.Nanodart => Nanodart(ref r),
        SoundId.ElectronFlak => ElectronFlak(ref r),
        SoundId.CybranTorpedo => Torpedo(ref r, true),
        SoundId.ImpactMetal => ImpactMetal(ref r),
        SoundId.ImpactWater => ImpactWater(ref r),
        SoundId.SplashLarge => SplashLarge(ref r),
        _ => GenerateAck(id, ref r), // SoundBank.Acks.cs
    };

    // ------------------------------------------------------------------ UEF (industrial)

    /// <summary>Gauss cannon: magnetic snap (falling sine), steel body, low thump, inharmonic barrel ring.</summary>
    private static float[] GaussCannon(ref SynthRng r, float size)
    {
        var b = Synth.Alloc(0.5f * size);
        Synth.Noise(b, ref r, 0, 0.0005f, 0.006f, 0.9f, 10000, 4000, 0.01f, hp: 1200);
        Synth.Sweep(b, 0, 0.1f * size, r.Range(3200, 3600) / size, 700, 0.02f, t => Synth.AD(t, 0.0005f, 0.025f * size), 0.45f);
        Synth.Thump(b, 0, r.Range(140, 160) / MathF.Sqrt(size), 45, 0.03f, 0.002f, 0.1f * size, 1.1f);
        Synth.Noise(b, ref r, 0.002f, 0.002f, 0.07f * size, 0.6f, 3000, 600, 0.05f);
        Synth.Bell(b, 0.002f, r.Range(1150, 1300) / size, 0.09f * size, 0.18f, ratio: 2.76f, index: 1.4f);
        Synth.Saturate(b, 1.9f);
        return b;
    }

    /// <summary>Railgun: hard electric crack, bright descending whine, no thump.</summary>
    private static float[] Railgun(ref SynthRng r)
    {
        var b = Synth.Alloc(0.36f);
        Synth.Noise(b, ref r, 0, 0.0003f, 0.01f, 1f, 14000, 7000, 0.01f, hp: 3000);
        Synth.Sweep(b, 0, 0.32f, r.Range(6500, 7200), 1800, 0.07f, t => Synth.AD(t, 0.001f, 0.08f), 0.5f);
        Synth.Sweep(b, 0, 0.2f, r.Range(4300, 4700), 900, 0.05f, t => Synth.AD(t, 0.001f, 0.04f), 0.25f, wave: 2);
        Synth.Saturate(b, 1.4f);
        return b;
    }

    /// <summary>Rocket motor: ignition thump and a rough low-mid roar (band noise falling), mechanical rattle.</summary>
    private static float[] UefMissile(ref SynthRng r)
    {
        var b = Synth.Alloc(0.85f);
        Synth.Thump(b, 0, 180, 70, 0.02f, 0.001f, 0.05f, 0.8f);
        Synth.BandNoise(b, ref r, 0, 0.8f, r.Range(1500, 1800), 500, 0.3f, 1.1f, t => Synth.AD(t, 0.01f, 0.25f), 1.1f);
        Synth.Rumble(b, ref r, 0, 0.01f, 0.25f, 0.5f, 350);
        Synth.Crackle(b, ref r, 0.01f, 0.3f, 60, 0.15f, 0.2f, center: 1200f);
        Synth.Saturate(b, 1.6f);
        return b;
    }

    /// <summary>Flak gun: a double report with a steel clank.</summary>
    private static float[] UefFlak(ref SynthRng r)
    {
        var b = Synth.Alloc(0.32f);
        for (int k = 0; k < 2; k++)
        {
            float t0 = k * r.Range(0.06f, 0.08f);
            Synth.Thump(b, t0, r.Range(170, 200), 60, 0.015f, 0.001f, 0.04f, 1f - 0.3f * k);
            Synth.Noise(b, ref r, t0, 0.0008f, 0.025f, 0.7f, 4500, 1000, 0.03f, hp: 300);
        }
        Synth.Ping(b, 0.001f, r.Range(1700, 1900), 0.04f, 0.2f);
        Synth.Saturate(b, 1.9f);
        return b;
    }

    /// <summary>Howitzer: deep boom, breech clank, long low rumble.</summary>
    private static float[] UefArtillery(ref SynthRng r)
    {
        var b = Synth.Alloc(1.7f);
        Synth.Noise(b, ref r, 0, 0.0005f, 0.012f, 0.9f, 7000, 2000, 0.02f, hp: 500);
        Synth.Thump(b, 0, r.Range(75, 85), 24, 0.08f, 0.004f, 0.36f, 1.5f);
        Synth.Noise(b, ref r, 0.003f, 0.004f, 0.25f, 0.8f, 1200, 220, 0.2f);
        Synth.Bell(b, 0.25f, r.Range(700, 800), 0.06f, 0.12f, ratio: 2.4f, index: 1.2f); // breech
        Synth.Rumble(b, ref r, 0.03f, 0.05f, 0.55f, 0.9f, 160);
        Synth.Saturate(b, 2.2f);
        return b;
    }

    /// <summary>Torpedo launch: a dull underwater thunk and bubbles (UEF: compressed-air tube; Cybran: a wobbling hum).</summary>
    private static float[] Torpedo(ref SynthRng r, bool electronic)
    {
        var b = Synth.Alloc(0.9f);
        Synth.Thump(b, 0, r.Range(120, 140), 50, 0.05f, 0.003f, 0.12f, 1f);
        Synth.BandNoise(b, ref r, 0, 0.7f, 900, 350, 0.3f, 3f, t => Synth.AD(t, 0.02f, 0.2f), 0.6f);
        for (int k = 0; k < 10; k++)
            Synth.Ping(b, r.Range(0.03f, 0.6f), r.Range(400, 900), 0.02f, 0.12f); // bubbles
        if (electronic)
            Synth.Tone(b, 0, 0.7f, r.Range(210, 240), 0.02f, 0.3f, 0.35f, [1f, 0f, 0.5f, 0f, 0.3f], vibratoHz: 11f, vibratoDepth: 0.06f);
        else
            Synth.Noise(b, ref r, 0, 0.002f, 0.08f, 0.5f, 2500, 600, 0.05f, hp: 200); // air blast
        return b;
    }

    // ------------------------------------------------------------------ Cybran (electronic)

    /// <summary>Pulse laser: short square-ish chirp falling an octave, a fizz on top.</summary>
    private static float[] PulseLaser(ref SynthRng r)
    {
        var b = Synth.Alloc(0.18f);
        float f0 = r.Range(3000, 3400);
        Synth.Sweep(b, 0, 0.16f, f0, f0 * 0.45f, 0.04f, t => Synth.AD(t, 0.001f, 0.035f), 0.7f, wave: 1);
        Synth.Noise(b, ref r, 0, 0.0005f, 0.012f, 0.3f, 12000, 6000, 0.01f, hp: 4000);
        return b;
    }

    /// <summary>Electron bolter: a buzzing FM zap with a crackle of sparks.</summary>
    private static float[] ElectronBolter(ref SynthRng r)
    {
        var b = Synth.Alloc(0.4f);
        Synth.Bell(b, 0, r.Range(1300, 1500), 0.08f, 0.6f, ratio: 1.41f, index: 4f);
        Synth.Sweep(b, 0, 0.3f, r.Range(2400, 2700), 600, 0.06f, t => Synth.AD(t, 0.001f, 0.07f), 0.4f, wave: 1);
        Synth.Crackle(b, ref r, 0, 0.25f, 180, 0.3f, 0.08f, center: 5000f);
        return b;
    }

    /// <summary>Disintegrator / heavy laser: a long descending saw-like whine with a resonant FM body.</summary>
    private static float[] HeavyLaser(ref SynthRng r)
    {
        var b = Synth.Alloc(0.8f);
        float f0 = r.Range(2000, 2300);
        Synth.Sweep(b, 0, 0.75f, f0, 300, 0.2f, t => Synth.AD(t, 0.003f, 0.2f), 0.7f, wave: 2);
        Synth.Sweep(b, 0, 0.6f, f0 * 1.5f, 900, 0.15f, t => Synth.AD(t, 0.002f, 0.12f), 0.3f, wave: 1);
        Synth.Bell(b, 0, r.Range(160, 190), 0.25f, 0.5f, ratio: 1.5f, index: 3f);
        Synth.Crackle(b, ref r, 0, 0.4f, 90, 0.2f, 0.2f, center: 4500f);
        return b;
    }

    /// <summary>EMP: a discharge snap, a falling electric buzz and a dense crackle.</summary>
    private static float[] EmpCannon(ref SynthRng r)
    {
        var b = Synth.Alloc(1.1f);
        Synth.Thump(b, 0, r.Range(110, 130), 40, 0.05f, 0.002f, 0.2f, 1.1f);
        Synth.Tone(b, 0, 0.9f, r.Range(95, 110), 0.003f, 0.35f, 0.5f, [1f, 0.7f, 0.5f, 0.35f, 0.25f, 0.18f], vibratoHz: 30f, vibratoDepth: 0.08f);
        Synth.Crackle(b, ref r, 0, 0.8f, 260, 0.4f, 0.35f, center: 3800f);
        Synth.Sweep(b, 0, 0.5f, 1800, 200, 0.1f, t => Synth.AD(t, 0.002f, 0.12f), 0.3f, wave: 1);
        return b;
    }

    /// <summary>Proton cannon: a synthetic punch (square sweep down) over a short thump, no metal ring.</summary>
    private static float[] ProtonCannon(ref SynthRng r)
    {
        var b = Synth.Alloc(0.45f);
        Synth.Sweep(b, 0, 0.3f, r.Range(1600, 1800), 220, 0.04f, t => Synth.AD(t, 0.001f, 0.07f), 0.7f, wave: 1);
        Synth.Thump(b, 0, r.Range(150, 170), 55, 0.03f, 0.002f, 0.08f, 0.8f);
        Synth.Noise(b, ref r, 0, 0.0005f, 0.01f, 0.4f, 9000, 4000, 0.01f, hp: 2500);
        Synth.Crackle(b, ref r, 0.01f, 0.2f, 80, 0.15f, 0.1f, center: 4000f);
        return b;
    }

    /// <summary>Proton artillery: a deep synthetic boom (sub sweep), a buzzing tail and sparks.</summary>
    private static float[] ProtonArtillery(ref SynthRng r)
    {
        var b = Synth.Alloc(1.5f);
        Synth.Thump(b, 0, r.Range(95, 105), 28, 0.07f, 0.003f, 0.3f, 1.3f);
        Synth.Sweep(b, 0, 1f, r.Range(900, 1000), 90, 0.2f, t => Synth.AD(t, 0.002f, 0.25f), 0.6f, wave: 1);
        Synth.Crackle(b, ref r, 0.02f, 0.9f, 120, 0.25f, 0.4f, center: 3000f);
        Synth.Rumble(b, ref r, 0.02f, 0.04f, 0.45f, 0.6f, 200);
        return b;
    }

    /// <summary>Nanodart missile: a high hiss and a rising electronic chirp.</summary>
    private static float[] Nanodart(ref SynthRng r)
    {
        var b = Synth.Alloc(0.6f);
        Synth.BandNoise(b, ref r, 0, 0.55f, r.Range(2500, 3000), r.Range(6000, 7000), 0.15f, 2f, t => Synth.AD(t, 0.01f, 0.15f), 0.9f);
        Synth.Sweep(b, 0, 0.3f, 1200, r.Range(3600, 4000), 0.08f, t => Synth.AD(t, 0.002f, 0.08f), 0.35f, wave: 1);
        Synth.Thump(b, 0, 260, 120, 0.01f, 0.001f, 0.02f, 0.4f);
        return b;
    }

    /// <summary>Electron flak: two buzzing electric pops.</summary>
    private static float[] ElectronFlak(ref SynthRng r)
    {
        var b = Synth.Alloc(0.3f);
        for (int k = 0; k < 2; k++)
        {
            float t0 = k * r.Range(0.05f, 0.07f);
            Synth.Sweep(b, t0, 0.1f, r.Range(2600, 3000), 700, 0.02f, t => Synth.AD(t, 0.0005f, 0.025f), 0.6f, wave: 1);
            Synth.Crackle(b, ref r, t0, 0.06f, 300, 0.4f, 0.03f, center: 5500f);
        }
        Synth.Thump(b, 0, 220, 90, 0.01f, 0.001f, 0.03f, 0.5f);
        return b;
    }

    // ------------------------------------------------------------------ impacts by target

    /// <summary>Shell on armour: a bright metallic clang (inharmonic bell) over a short knock.</summary>
    private static float[] ImpactMetal(ref SynthRng r)
    {
        var b = Synth.Alloc(0.3f);
        Synth.Noise(b, ref r, 0, 0.0005f, 0.008f, 0.8f, 9000, 3000, 0.02f, hp: 1500);
        Synth.Bell(b, 0, r.Range(1800, 2400), 0.07f, 0.6f, ratio: 2.71f, index: 1.8f);
        Synth.Thump(b, 0, 220, 100, 0.01f, 0.001f, 0.02f, 0.4f);
        return b;
    }

    /// <summary>Shell in water: a plop and a short spray.</summary>
    private static float[] ImpactWater(ref SynthRng r)
    {
        var b = Synth.Alloc(0.45f);
        Synth.Sweep(b, 0, 0.08f, r.Range(500, 600), 1400, 0.03f, t => Synth.AD(t, 0.002f, 0.03f), 0.6f); // plop (rising)
        Synth.BandNoise(b, ref r, 0.01f, 0.4f, 3000, 1500, 0.2f, 1f, t => Synth.AD(t, 0.01f, 0.1f), 0.7f);
        for (int k = 0; k < 6; k++) Synth.Ping(b, r.Range(0.05f, 0.3f), r.Range(800, 1600), 0.015f, 0.1f);
        return b;
    }

    /// <summary>Explosion in water: a deep thud and a tall spray column falling back.</summary>
    private static float[] SplashLarge(ref SynthRng r)
    {
        var b = Synth.Alloc(1.4f);
        Synth.Thump(b, 0, r.Range(80, 95), 35, 0.06f, 0.004f, 0.2f, 1.1f);
        Synth.Noise(b, ref r, 0, 0.01f, 0.5f, 0.8f, 5000, 1500, 0.4f, hp: 400);
        Synth.BandNoise(b, ref r, 0.3f, 1f, 2500, 1200, 0.4f, 0.8f, t => MathF.Min(1, t / 0.15f) * MathF.Exp(-t / 0.35f), 0.5f);
        Synth.Rumble(b, ref r, 0, 0.02f, 0.35f, 0.5f, 200);
        return b;
    }
}
