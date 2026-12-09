using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>
/// (V9) Switch, clock and wake queue of the water and the sky (client only). <see cref="On"/> = CLI
/// <c>--watersky on|off</c>, else the graphics preset (Medium and up, like the V7 lights; Low = off = the water, sky
/// and terrain shaders draw exactly as before V9). The refraction / reflection water also needs the frame pipeline
/// (<see cref="PostFx.Active"/>: its colour and depth copies); without it (menus, <c>--postfx off</c>) the old water
/// shader draws. Wakes: the effects renderer (<c>EffectsRenderer.Naval.cs</c>) queues foam stamps and the game time
/// that passed with <see cref="Stamp"/> / <see cref="Advance"/>; the next water draw consumes them
/// (<c>TerrainRenderer.Water.cs</c>).
/// </summary>
public static class WaterSky
{
    public static bool Preset = true;
    public static bool? Cli;
    public static bool On => Cli ?? Preset;

    /// <summary>Preset rule: on from Medium (the frame pipeline's; <c>--postfx off</c> = off).</summary>
    public static bool PresetOn(int quality, string? postFxSpec = null) =>
        Materials.TerrainStrataRules.PresetLevel(quality, postFxSpec) >= 1;

    /// <summary>Game time in seconds (frozen while paused), set by the effects renderer from the drawn snapshot's tick
    /// (<see cref="SyncClock"/>): the cloud drift, the V9 surface's waves and the wake decay run on it, so a held
    /// shot-list tick draws the same clouds and waves every run. Menus (no effects renderer) fall back to the wall
    /// clock.</summary>
    public static float GameTime { get; private set; }
    private static int _clockFrame = -1;

    /// <summary>The cloud clock of this frame: game time when a game advanced it in the last frames, else wall time.</summary>
    public static float CloudTime => ShadowMap.Frame - _clockFrame <= 2 ? GameTime : Atmosphere.Time;

    /// <summary>A foam stamp on the wake texture: world XZ centre, radius (world units), strength (≈ foam added).</summary>
    public readonly record struct WakeStamp(Vector2 Pos, float Radius, float Strength);

    /// <summary>Maximum stamps kept between two water draws (extra ones are dropped).</summary>
    public const int MaxStamps = 2048;
    internal static readonly List<WakeStamp> Stamps = new();
    internal static float PendingDt;

    /// <summary>Sets the clock to the drawn snapshot's game time (<see cref="WaterSkyMath.GameClock"/>: the tick, never
    /// the frame rate; frozen while paused); the wake decays by the time that passed (none on a seek back or a new
    /// game).</summary>
    public static void SyncClock(int tick, float alpha)
    {
        _clockFrame = ShadowMap.Frame;
        float t = WaterSkyMath.GameClock(tick, alpha);
        if (t > GameTime) PendingDt += t - GameTime;
        GameTime = t;
    }

    /// <summary>Queues a foam stamp for the wake texture (no-op when the switch is off).</summary>
    public static void Stamp(Vector3 pos, float radius, float strength)
    {
        if (!On || Stamps.Count >= MaxStamps || radius <= 0 || strength <= 0) return;
        Stamps.Add(new WakeStamp(new Vector2(pos.X, pos.Z), radius, strength));
    }

    /// <summary>A new game: no stamps or time left from the previous one.</summary>
    internal static void ResetQueue()
    {
        Stamps.Clear();
        PendingDt = 0;
    }
}
