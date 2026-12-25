using System.Numerics;

namespace Rts.Client.Rendering.Fx;

/// <summary>What an effect of the owner's effects laboratory is for (the sheet's <c>ruolo</c>).</summary>
public enum FxRole : byte { Muzzle, Shot, Impact, Explosion, Beam }

/// <summary>What a particle's first direction turns round (the sheet's <c>asse</c>): up, the way of the shot, away from the middle, level with the ground.</summary>
public enum FxAxis : byte { Up, Along, Outward, Level }

/// <summary>A drawn number of the birth rule: xorshift32, the same as the laboratory's <c>Dado</c>.</summary>
public struct FxDice(uint seed)
{
    private uint _state = seed;

    public float Roll()
    {
        _state ^= _state << 13; _state ^= _state >> 17; _state ^= _state << 5;
        return (_state & 0xFFFFFF) / 16777216f;
    }

    public float Between(Vector2 range) => range.X + (range.Y - range.X) * Roll();
}

/// <summary>
/// One layer of particles (<c>strato NAME particelle</c>). Lengths in map units, seconds, radians, all for size 1: an amount grows with the size
/// of the event to the power <c>Grow*</c>. The curves over a life are kept as <see cref="Samples"/> values, read between two of them.
/// </summary>
public sealed class FxParticles
{
    public const int Samples = 32;

    public required string Name;
    public float Shape;
    /// <summary>The book's name, null for a shape of the shader; <see cref="BookRow"/> is its place in the atlas (<see cref="FxLibrary"/>).</summary>
    public string? Book;
    public int BookRow;
    public PMode Mode;
    public PBlend Blend;
    public Vector2 Count, Delay, Life, Speed, Size, Tone, Turn, TurnRate, Pages;
    /// <summary>Of a shot: map units between two particles of its trail. Of a beam: particles a second at its end.</summary>
    public float Spacing, Rate;
    public float GrowSize, GrowSpeed, GrowLife, GrowCount;
    public float Radius, Lift, Ahead, Spread, Army, Drag, Gravity;
    public FxAxis Axis;
    /// <summary>Of a streak: length in widths at rest, and the seconds of speed added to it.</summary>
    public float Long, Stretch;
    public bool Collide, Detail;
    public float Heat;
    /// <summary>The heat of the book has the army's colour instead of the fire's.</summary>
    public bool HeatOfArmy;
    public readonly float[] SizeCurve = new float[Samples];
    public readonly Vector4[] ColorCurve = new Vector4[Samples];

    /// <summary>What lies on the ground or runs along it is not born in the air.</summary>
    public bool NeedsGround => Mode == PMode.Flat || Axis == FxAxis.Level;

    public float SizeAt(float t) { int i = At(ref t); return SizeCurve[i] + (SizeCurve[i + 1] - SizeCurve[i]) * t; }
    public Vector4 ColorAt(float t) { int i = At(ref t); return Vector4.Lerp(ColorCurve[i], ColorCurve[i + 1], t); }

    private static int At(ref float t)
    {
        t = Math.Clamp(t, 0, 1) * (Samples - 1);
        int i = Math.Min((int)t, Samples - 2);
        t -= i;
        return i;
    }

    /// <summary>How many are born at once: at least one. <paramref name="detail"/> = the particle LOD, only for layers that allow it.</summary>
    public int CountOf(float size, float roll, float detail) =>
        Math.Max(1, (int)MathF.Floor((Count.X + (Count.Y - Count.X) * roll) * MathF.Pow(size, GrowCount) * (Detail ? detail : 1) + 0.5f));

    /// <summary>
    /// The birth of a particle. Fourteen numbers are drawn, always, in this order: it is the contract with the laboratory (its <c>nucleo/moto.py</c>),
    /// held by <c>FxGoldenTests</c>. <paramref name="army"/> = the colour of who shoots.
    /// </summary>
    public void Birth(ref Particle p, ref FxDice dice, Vector3 at, Vector3 along, float size, Vector3 army)
    {
        float larger = MathF.Pow(size, GrowSize);
        p.Age = -dice.Between(Delay);
        p.Life = dice.Between(Life) * MathF.Pow(size, GrowLife);
        float u = dice.Roll(), v = dice.Roll();
        float speed = dice.Between(Speed) * MathF.Pow(size, GrowSpeed);
        float pu = dice.Roll(), pv = dice.Roll(), far = MathF.Cbrt(dice.Roll());
        p.Size0 = dice.Between(Size) * larger;
        p.Rot = dice.Between(Turn);
        p.RotVel = dice.Between(TurnRate);
        p.Seed = dice.Roll();
        bool mirrored = dice.Roll() < 0.5f;
        float tone = dice.Between(Tone);

        Vector3 inBall = InCone(Vector3.UnitY, MathF.PI, pu, pv), way;
        if (Axis == FxAxis.Level)
        {
            var (high, wide) = MathF.SinCos(Spread * u);
            var (sin, cos) = MathF.SinCos(v * MathF.Tau);
            way = new Vector3(wide * cos, high, wide * sin);
        }
        else way = InCone(Axis switch { FxAxis.Along => along, FxAxis.Outward => inBall, _ => Vector3.UnitY }, Spread, u, v);
        p.Pos = at + inBall * (Radius * larger * far) + Vector3.UnitY * (Lift * larger) + along * (Ahead * larger);
        p.Vel = way * speed;
        p.Drag = Drag; p.Gravity = Gravity; p.Collide = Collide;
        p.Shape = Shape; p.Mode = Mode; p.Blend = Blend;
        // Heat of the army's colour takes that colour whole: Army and Tone are of the smoke, which such a layer leaves as its curve says (ParticleSystem.BuildBooks).
        p.C0 = new Vector4(HeatOfArmy ? army : Vector3.Lerp(Vector3.One, army, Army) * tone, mirrored ? -1 : 1);
    }

    /// <summary>A direction out of the cone of half angle <paramref name="spread"/> round <paramref name="axis"/>, all equally likely.</summary>
    public static Vector3 InCone(Vector3 axis, float spread, float u, float v)
    {
        float high = 1 - u * (1 - MathF.Cos(spread)), wide = MathF.Sqrt(MathF.Max(0, 1 - high * high));
        Vector3 side = Vector3.Normalize(Vector3.Cross(MathF.Abs(axis.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY, axis)), other = Vector3.Cross(axis, side);
        var (sin, cos) = MathF.SinCos(v * MathF.Tau);
        return axis * high + side * (wide * cos) + other * (wide * sin);
    }
}

/// <summary>A quad drawn anew each frame: a part of a shot, or the glow at an end of a beam (<c>strato NAME corpo</c>). Of a beam the size is in
/// widths of its glow. <c>Pulse</c> = how much the size swings, and how often a second.</summary>
public sealed record FxBody(string Name, float Shape, bool Streak, bool AtMuzzle, float Size, float Length, Vector4 Color, float Army, Vector2 Pulse);

/// <summary>A layer of a beam from muzzle to end (<c>strato NAME fascio</c>), in widths of the beam's core or glow.</summary>
public sealed record FxStrip(string Name, bool OfGlow, float Width, Vector4 Color, float Army, float Wobble, Vector2 Pulse);

/// <summary>A light on ground and units (<c>strato NAME luce</c>); <c>Life</c> 0 = as long as the shot or the beam.</summary>
public sealed record FxLight(string Name, float Radius, float Grow, Vector3 Color, float Army, float Life, float Lift);

/// <summary>An effect of the laboratory as its sheet tells it.</summary>
public sealed class FxEffect
{
    public required string Name, Title;
    public FxRole Role;
    /// <summary>The size of the laboratory's own pictures, and the sizes the game may ask for.</summary>
    public float ShownSize, MinSize, MaxSize;
    public FxParticles[] Particles = [];
    public FxBody[] Bodies = [];
    public FxStrip[] Strips = [];
    public FxLight[] Lights = [];
}
