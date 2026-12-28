using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>One phase of a <see cref="Choreography"/>, seconds; <paramref name="Show"/> = the moment that shows it best.</summary>
public readonly record struct ChoreoPhase(string Name, double Start, double Length, double Show)
{
    public double End => Start + Length;
}

/// <summary>
/// (Track C, G1) A scripted life of any model, outside a game: a pure function of time to <see cref="MotionSignals"/>, so what
/// the drivers do can be judged without a unit. Rest, look left / right / up / down, start, cruise, turn (a quarter, to
/// the left; less for a long walker), stop, a burst, damage, rest.
/// <para>The size rule, from the longest side L of the model's bounds in metres: top speed = 0.4·√(g·L) (the same Froude
/// number for all: a big one looks heavy, not slow), and no more than the caller's limit (what a model's legs can walk); every phase lasts its base time × clamp((L/12)^¼, 0.7, 1.5); a hit
/// rocks the body 3° × clamp(√(12/L), 0.4, 1.3). Angles of view do not scale. The last rest is never shortened: a hatch opens
/// after <see cref="CadMotion.HatchAfter"/> seconds.</para>
/// <para>(G3) A model that walks turns no faster than its legs can follow (<see cref="CadTurnPace"/>: the farthest feet go fastest,
/// and a long body's go sideways). Where the quarter turn at full speed asks too much, the body slows to
/// <see cref="TurnPace"/> of its speed as the turn rate rises (both on the same bell, so that checking the peak checks the whole
/// phase) and the turn lasts as long as the peak rate needs, up to <see cref="TurnStretch"/> times its usual length; past that the
/// angle is smaller. A long walker so turns by a few degrees in some seconds, not by a quarter in a minute. A model without legs
/// is not asked and moves as before.</para>
/// <para>(G3) Two more things a walker does, for its planted feet: it takes <see cref="WalkerRamp"/> times as long to start and to
/// stop (a foot lands by the speed of that moment, and a quick ramp leaves it out of reach), and it does not lean as it starts,
/// stops or turns (the gait keeps the body level: a tilted one takes its end feet off the ground).</para>
/// <para>Ramps are quintic, so speeds, angles and their rates never jump; only shots are instants, on whole ticks as in the
/// game. It starts at the origin facing the model's front (+z), and ends whole and still, elsewhere: the viewer follows it.</para>
/// </summary>
public sealed class Choreography
{
    public const float Gravity = 9.81f, LookYaw = 60, LookUp = 22, LookDown = -10, TurnDegrees = -90;
    public const float LeanDegrees = 1.5f, RockDegrees = 3;
    public const int Shots = 4, Hits = 3;
    public const float HealthLeft = 0.3f, LastRest = 6.5f;
    /// <summary>(G3) Walkers that cannot turn at full speed: the share of the speed left at the peak of the turn, the share of the
    /// legs' top cycle rate the turn may ask, and the most the turn phase is lengthened.</summary>
    public const float TurnPace = 0.5f, TurnLoad = 0.9f, TurnStretch = 3;
    /// <summary>(G3) How much longer a walker's start and stop last.</summary>
    public const float WalkerRamp = 2;
    private const double PathStep = 1 / 200.0;

    public const int Rest = 0, Left = 1, Right = 2, Up = 3, Down = 4, Start = 5, Cruise = 6, Turn = 7, Stop = 8, Burst = 9, Damage = 10, RestAgain = 11;

    // name, base seconds, where in the phase it shows best
    private static readonly (string Name, float Seconds, float Show)[] Script =
    [
        ("rest", 1, 0.5f), ("look left", 1.6f, 0.98f), ("look right", 2, 0.98f), ("look up", 1.2f, 0.98f), ("look down", 1.2f, 0.98f),
        ("start", 1.6f, 0.5f), ("cruise", 1.2f, 0.5f), ("turn", 2.4f, 0.5f), ("stop", 1.6f, 0.5f), ("burst", 2, 0.5f), ("damage", 2, 0.98f), ("rest again", LastRest, 0.98f),
    ];
    /// <summary>The share of a look phase spent moving; the rest holds.</summary>
    private const double LookMove = 0.7;

    public readonly ChoreoPhase[] Phases;
    public readonly double Duration;
    /// <summary>Top speed, metres per second (= game units at the stage's scale).</summary>
    public readonly float TopSpeed;
    public readonly int Aims;
    /// <summary>The heading gained in the turn, degrees: <see cref="TurnDegrees"/>, or less for a long walker.</summary>
    public readonly float Turned = TurnDegrees;
    private readonly float _slow; // share of the speed lost at the peak of the turn
    private readonly float _lean; // degrees
    private readonly float _rock;
    private readonly int _firstShot, _shotEvery; // ticks
    private readonly Vector2[] _path; // (x, z) every PathStep

    /// <param name="legs">(G3) The load of walking forward at a speed while turning at a rate (units/s, rad/s, positive to the
    /// left) as a share of what the legs can follow; null = no legs.</param>
    public Choreography(float length, int aims, float maxSpeed = float.PositiveInfinity, Func<float, float, float>? legs = null)
    {
        length = MathF.Max(length, 0.01f);
        Aims = Math.Clamp(aims, 0, MotionSignals.MaxAims);
        TopSpeed = MathF.Min(0.4f * MathF.Sqrt(Gravity * length), maxSpeed);
        double k = Math.Clamp(Math.Pow(length / 12, 0.25), 0.7, 1.5);
        _rock = RockDegrees * Math.Clamp(MathF.Sqrt(12 / length), 0.4f, 1.3f) * MathF.PI / 180;
        _lean = legs == null ? LeanDegrees : 0;
        Phases = new ChoreoPhase[Script.Length];
        double t = 0;
        for (int i = 0; i < Script.Length; i++)
        {
            double len = i == RestAgain ? Math.Max(LastRest, LastRest * k) : Script[i].Seconds * k;
            if (legs != null && i is Start or Stop) len *= WalkerRamp;
            if (i == Turn && legs != null) (len, Turned, _slow) = WalkedTurn(legs, len);
            Phases[i] = new ChoreoPhase(Script[i].Name, t, len, t + len * Script[i].Show);
            t += len;
        }
        Duration = t;
        _firstShot = (int)Math.Ceiling((Phases[Burst].Start + Phases[Burst].Length * 0.1) * 10);
        _shotEvery = Math.Max(1, (int)Math.Floor(Phases[Burst].Length * 10 * 0.8 / Shots));
        // the shot's tile: a tick after the third one, the barrel still back
        Phases[Burst] = Phases[Burst] with { Show = (_firstShot + 2 * _shotEvery + 0.7) / 10 };
        _path = new Vector2[(int)(Duration / PathStep) + 2];
        for (int i = 1; i < _path.Length; i++) _path[i] = _path[i - 1] + Along((i - 0.5) * PathStep) * (float)PathStep;
    }

    /// <summary>(G3) The turn phase of a walker: its length, its angle and the speed it gives up.</summary>
    private (double Length, float Degrees, float Slow) WalkedTurn(Func<float, float, float> legs, double usual)
    {
        float sign = -MathF.Sign(TurnDegrees); // the yaw rate is positive to the left
        float quarter = MathF.Abs(TurnDegrees) * MathF.PI / 180, peak = Rate(0.5);
        if (legs(TopSpeed, sign * (float)(peak * quarter / usual)) <= TurnLoad) return (usual, TurnDegrees, 0);
        float lo = 0, hi = (float)(peak * quarter / usual); // the load rises with the rate
        for (int i = 0; i < 40; i++)
        {
            float mid = (lo + hi) / 2;
            if (legs(TopSpeed * TurnPace, sign * mid) <= TurnLoad) lo = mid; else hi = mid;
        }
        double length = Math.Clamp(peak * quarter / Math.Max(lo, 1e-6f), usual, usual * TurnStretch);
        float angle = MathF.Min(quarter, (float)(lo * length / peak));
        return (length, MathF.CopySign(angle * 180 / MathF.PI, TurnDegrees), 1 - TurnPace);
    }

    /// <summary>The phase at time <paramref name="t"/> (seconds, limited to the script).</summary>
    public int PhaseAt(double t)
    {
        for (int i = Phases.Length - 1; i > 0; i--) if (t >= Phases[i].Start) return i;
        return 0;
    }

    /// <summary>What the model is told at time <paramref name="t"/>; the same time, the same signals.</summary>
    public MotionSignals At(double t)
    {
        t = Math.Clamp(t, 0, Duration);
        var (pitch, roll, health) = Hit(t);
        var start = Phases[Start];
        var stop = Phases[Stop];
        float lean = _lean * MathF.PI / 180;
        pitch += lean * (Rate(Share(start, t)) - Rate(Share(stop, t))) / Rate(0.5); // nose up as it starts, down as it stops
        float turnShare = Rate(Share(Phases[Turn], t));
        roll += lean * turnShare / Rate(0.5);
        float heading = Heading(t);
        int cell = Math.Min((int)(t / PathStep), _path.Length - 1);
        double from = cell * PathStep;
        var at = _path[cell] + Along((from + t) / 2) * (float)(t - from);

        var s = MotionSignals.Still(Matrix4x4.CreateRotationZ(roll) * Matrix4x4.CreateRotationX(-pitch) *
            Matrix4x4.CreateRotationY(MathF.PI / 2 - heading) * Matrix4x4.CreateTranslation(at.X, 0, at.Y));
        s.SpeedShare = SpeedShare(t);
        s.Speed = s.SpeedShare * TopSpeed;
        s.Turn = (float)(turnShare / Phases[Turn].Length) * Turned * MathF.PI / 180;
        s.Health = health;
        int phase = PhaseAt(t);
        bool engaged = phase is >= Left and <= Down or Burst or Damage;
        var (yaw, up) = Look(t);
        var aims = s.SetAims(Aims);
        for (int w = 0; w < aims.Length; w++) aims[w] = new AimChannel(heading + yaw, up, engaged, ShotAt(t, w));
        return s;
    }

    /// <summary>The latest shot of channel <paramref name="aim"/>: one barrel after the other, each channel a tick after the one before.</summary>
    private CadShot ShotAt(double t, int aim)
    {
        int n = (int)Math.Floor((t * 10 - _firstShot - aim + 1e-6) / _shotEvery);
        if (n < 0) return default;
        n = Math.Min(n, Shots - 1);
        return new CadShot(_firstShot + aim + n * _shotEvery, n, 1);
    }

    private (float Yaw, float Pitch) Look(double t)
    {
        float yaw = 0, pitch = 0;
        Go(ref yaw, Left, -LookYaw);
        Go(ref yaw, Right, LookYaw);
        Go(ref yaw, Up, 0);
        Go(ref pitch, Up, LookUp);
        Go(ref pitch, Down, LookDown);
        Go(ref pitch, Start, 0);
        return (yaw * MathF.PI / 180, pitch * MathF.PI / 180);

        void Go(ref float v, int phase, float to) => v += (to - v) * Ease((t - Phases[phase].Start) / (Phases[phase].Length * LookMove));
    }

    private (float Pitch, float Roll, float Health) Hit(double t)
    {
        float pitch = 0, roll = 0, health = 1;
        var d = Phases[Damage];
        double each = d.Length / Hits;
        for (int i = 0; i < Hits; i++)
        {
            double s = (t - d.Start - i * each) / each;
            float bump = _rock * Rate(s) / Rate(0.5);
            if (i % 2 == 0) roll += i == 0 ? bump : -bump; else pitch += bump;
            health -= (1 - HealthLeft) / Hits * Ease(s * 2);
        }
        return (pitch, roll, health + (1 - HealthLeft) * Ease(Share(Phases[RestAgain], t) * 3)); // mended: the loop closes
    }

    private float SpeedShare(double t) =>
        (Ease(Share(Phases[Start], t)) - Ease(Share(Phases[Stop], t))) * (1 - _slow * Rate(Share(Phases[Turn], t)) / Rate(0.5));
    private float Heading(double t) => MathF.PI / 2 + Turned * MathF.PI / 180 * Ease(Share(Phases[Turn], t));

    private Vector2 Along(double t)
    {
        var (sin, cos) = MathF.SinCos(Heading(t));
        return new Vector2(cos, sin) * (SpeedShare(t) * TopSpeed);
    }

    private static double Share(in ChoreoPhase p, double t) => (t - p.Start) / p.Length;

    /// <summary>0 → 1 over s = 0..1 with no speed and no acceleration at the ends.</summary>
    public static float Ease(double s)
    {
        s = Math.Clamp(s, 0, 1);
        return (float)(s * s * s * (s * (6 * s - 15) + 10));
    }

    /// <summary>The slope of <see cref="Ease"/>: 0 at both ends and outside, 1.875 in the middle.</summary>
    public static float Rate(double s)
    {
        s = Math.Clamp(s, 0, 1);
        return (float)(30 * s * s * (1 - s) * (1 - s));
    }
}
