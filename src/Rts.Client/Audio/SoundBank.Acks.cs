namespace Rts.Client.Audio;

/// <summary>(I9) Unit acknowledgement chirps (style × <see cref="AckClass"/>, <see cref="UnitAcks"/>) and the
/// multiplayer interface sounds (chat line, player joined, player left). Industrial = a radio blip (static click, two
/// square-ish beeps); electronic = an FM chirp rising with a bell-like ping. Pitch by class: air high, experimental low.</summary>
public static partial class SoundBank
{
    private static SoundInfo AckInfo(SoundId id) => id switch
    {
        >= SoundId.AckIndustrialLand and <= SoundId.AckElectronicExperimental => new(0.24f, 3, 1f, 2, Ui: true),
        SoundId.UiChat => new(0.26f, 2, 1f, 1, Ui: true),
        SoundId.UiPlayerJoined => new(0.28f, 2, 1f, 1, Ui: true),
        SoundId.UiPlayerLeft => new(0.28f, 2, 1f, 1, Ui: true),
        _ => new(0.4f, 2, 1f, 1),
    };

    private static float[] GenerateAck(SoundId id, ref SynthRng r) => id switch
    {
        >= SoundId.AckIndustrialLand and <= SoundId.AckIndustrialExperimental => AckIndustrial(ref r, id - SoundId.AckIndustrialLand),
        >= SoundId.AckElectronicLand and <= SoundId.AckElectronicExperimental => AckElectronic(ref r, id - SoundId.AckElectronicLand),
        SoundId.UiChat => Notes(ref r, [76, 83], 0.07f),
        SoundId.UiPlayerJoined => Notes(ref r, [67, 71, 74], 0.08f),
        SoundId.UiPlayerLeft => Notes(ref r, [74, 67], 0.1f),
        _ => Synth.Alloc(0.05f),
    };

    /// <summary>Base pitch of each class (Hz): land, air, naval, engineer, commander, experimental.</summary>
    private static readonly float[] AckHz = [880f, 1320f, 660f, 1100f, 587f, 330f];

    private static float[] AckIndustrial(ref SynthRng r, int cls)
    {
        float f = AckHz[cls] * r.Range(0.98f, 1.02f);
        var b = Synth.Alloc(0.2f);
        Synth.Noise(b, ref r, 0, 0.0005f, 0.006f, 0.35f, 7000, 3000, 0.01f, hp: 1800); // key click
        Synth.Tone(b, 0.008f, 0.045f, f, 0.002f, 0.03f, 0.5f, [1f, 0f, 0.33f, 0f, 0.2f]);
        Synth.Tone(b, 0.06f, 0.06f, f * 1.26f, 0.002f, 0.04f, 0.45f, [1f, 0f, 0.33f, 0f, 0.2f]);
        Synth.Noise(b, ref r, 0.12f, 0.002f, 0.02f, 0.12f, 5000, 2000, 0.02f, hp: 1200); // squelch
        return b;
    }

    private static float[] AckElectronic(ref SynthRng r, int cls)
    {
        float f = AckHz[cls] * r.Range(0.98f, 1.02f);
        var b = Synth.Alloc(0.3f);
        Synth.Sweep(b, 0, 0.09f, f * 0.75f, f * 1.6f, 0.03f, t => Synth.AD(t, 0.003f, 0.04f), 0.5f, wave: 1);
        Synth.Bell(b, 0.05f, f * 2f, 0.035f, 0.35f, ratio: 1.41f, index: 2.5f);
        return b;
    }

    /// <summary>A few soft bell notes (MIDI numbers) <paramref name="step"/> s apart.</summary>
    private static float[] Notes(ref SynthRng r, ReadOnlySpan<int> notes, float step)
    {
        var b = Synth.Alloc(step * notes.Length + 0.25f);
        for (int k = 0; k < notes.Length; k++)
            Synth.Bell(b, k * step, Synth.Midi(notes[k]) * r.Range(0.997f, 1.003f), 0.12f, 0.5f, ratio: 2f, index: 0.8f);
        return b;
    }
}
