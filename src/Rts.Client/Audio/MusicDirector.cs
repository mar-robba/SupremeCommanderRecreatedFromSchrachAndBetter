namespace Rts.Client.Audio;

/// <summary>(I10) The layers of the adaptive score (index into <see cref="MusicDirector.LayerTargets"/> and
/// <see cref="AmbientSynth.LayerTarget"/>): the calm pad, an eighth-note pulse, percussion, low FM "brass".</summary>
public enum MusicLayer : byte { Pad, Pulse, Percussion, Brass }

/// <summary>(I10) One-off musical cues over the score.</summary>
public enum MusicStinger : byte { None, Experimental, Nuke, Victory, Defeat }

/// <summary>
/// (I10) The battle state of the adaptive music (pure, main thread, tested without raylib), SupCom's calm / battle switch
/// with more steps. Inputs each frame: own units damaged per second, the enemy army value (mass) in view, the commander
/// under attack. A raw intensity 0..1 (the strongest of the three) is smoothed (rise τ <see cref="RiseTau"/>, fall τ
/// <see cref="FallTau"/>); the <see cref="Level"/> 0 calm, 1 tension, 2 battle, 3 heavy steps up as soon as the intensity
/// passes <see cref="Enter"/> and steps down one level at a time only after it stayed below <see cref="Exit"/> for
/// <see cref="Hold"/> seconds, so the score does not flap. Each level sets the layer gains of <see cref="LayerTargets"/>;
/// the synth ramps toward them (<see cref="AmbientSynth.LayerFadeIn"/> / <see cref="AmbientSynth.LayerFadeOut"/>).
/// </summary>
public sealed class MusicDirector
{
    public const float RiseTau = 1f, FallTau = 6f, Hold = 8f, CommanderHeld = 6f;
    /// <summary>Units damaged per second that make full intensity; enemy mass in view that makes <see cref="ViewWeight"/>.</summary>
    public const float FullDamageRate = 4f, FullViewMass = 3000f, ViewWeight = 0.6f, CommanderIntensity = 0.8f;
    /// <summary>Intensity to enter level k (index k) and to leave it (stay below for <see cref="Hold"/> s).</summary>
    public static readonly float[] Enter = [0f, 0.15f, 0.4f, 0.75f], Exit = [0f, 0.08f, 0.25f, 0.55f];
    /// <summary>Layer gains per level (rows = level, columns = <see cref="MusicLayer"/>).</summary>
    public static readonly float[][] Gains =
    [
        [1f, 0f, 0f, 0f],
        [1f, 0.7f, 0f, 0f],
        [0.9f, 1f, 0.9f, 0f],
        [0.85f, 1f, 1f, 1f],
    ];

    public float Intensity { get; private set; }
    public int Level { get; private set; }
    public float[] LayerTargets => Gains[Level];
    private float _below, _commander;

    /// <summary>One step of <paramref name="dt"/> seconds.</summary>
    public void Update(float dt, float damagedPerSec, float enemyMassInView, bool commanderUnderAttack)
    {
        _commander = commanderUnderAttack ? CommanderHeld : MathF.Max(0f, _commander - dt);
        float raw = MathF.Max(Math.Clamp(damagedPerSec / FullDamageRate, 0f, 1f),
            ViewWeight * Math.Clamp(enemyMassInView / FullViewMass, 0f, 1f));
        if (_commander > 0) raw = MathF.Max(raw, CommanderIntensity);
        float tau = raw > Intensity ? RiseTau : FallTau;
        Intensity += (raw - Intensity) * (1f - MathF.Exp(-dt / tau));

        while (Level < 3 && Intensity >= Enter[Level + 1]) { Level++; _below = 0; }
        if (Level > 0 && Intensity < Exit[Level])
        {
            _below += dt;
            if (_below >= Hold) { Level--; _below = 0; }
        }
        else _below = 0;
    }

    /// <summary>Back to calm at once (a new game, a replay seek).</summary>
    public void Reset() { Intensity = 0; Level = 0; _below = 0; _commander = 0; }
}
