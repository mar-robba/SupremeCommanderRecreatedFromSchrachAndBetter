using Rts.Sim.Data;

namespace Rts.Client.Audio;

/// <summary>(I9) Acknowledgement class of a unit (its chirp family); ordered by the priority a mixed selection uses
/// (the highest wins).</summary>
public enum AckClass { Land, Air, Naval, Engineer, Commander, Experimental }

/// <summary>
/// (I9) Unit responses: a short procedural chirp per faction style × <see cref="AckClass"/> when the player selects units
/// (pitch 1) or gives them an order (pitch <see cref="OrderPitch"/>). Pure parts: the class of a blueprint, the sound of
/// (style, class) and the rate limiter <see cref="AckLimiter"/>. Played by <c>GameAudio.Acks.cs</c>, switched by
/// <see cref="AudioSettings.UnitResponses"/> ("Unit responses" in the audio settings).
/// </summary>
public static class UnitAcks
{
    public const float OrderPitch = 1.12f;

    public static AckClass ClassOf(UnitBlueprint bp) =>
        bp.Has(UnitCategory.Experimental) ? AckClass.Experimental
        : bp.Has(UnitCategory.Commander) ? AckClass.Commander
        : bp.Has(UnitCategory.Engineer) ? AckClass.Engineer
        : bp.Has(UnitCategory.Naval) ? AckClass.Naval
        : bp.Has(UnitCategory.Air) ? AckClass.Air
        : AckClass.Land;

    /// <summary>The chirp of (style, class); the classic style uses the industrial set.</summary>
    public static SoundId Sound(SoundStyle style, AckClass c) =>
        (SoundId)((int)(style == SoundStyle.Electronic ? SoundId.AckElectronicLand : SoundId.AckIndustrialLand) + (int)c);
}

/// <summary>(I9) Rate limiter of the acknowledgements: none within <see cref="MinGap"/> s of the last one, and the same
/// key (sound × select / order) not again within <see cref="SameGap"/> s (box-select spam and order spam stay quiet).</summary>
public sealed class AckLimiter
{
    public float MinGap = 0.3f, SameGap = 1.2f;
    private double _last = double.NegativeInfinity, _lastSame = double.NegativeInfinity;
    private int _lastKey = int.MinValue;

    public bool TryPlay(int key, double now)
    {
        if (now - _last < MinGap) return false;
        if (key == _lastKey && now - _lastSame < SameGap) return false;
        _last = _lastSame = now;
        _lastKey = key;
        return true;
    }
}
