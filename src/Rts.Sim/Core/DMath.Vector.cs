using System.Numerics;
using System.Runtime.CompilerServices;

namespace Rts.Sim.Core;

/// <summary>
/// (E12) Vector dot / length / distance / normalize written out in scalar float maths, left to right, like
/// <see cref="Lerp(float, float, float)"/>: the sim never calls the System.Numerics forms (their SIMD paths are the
/// JIT's choice per CPU: a dot-product instruction or FMA contraction on another machine could change a bit). Each is
/// bit-identical to the System.Numerics form on x64 today (<c>DeterministicMathTests</c> "vector helpers"), so the
/// rewrite moved no hash. <c>MathF.Sqrt</c> is IEEE-exact (correctly rounded everywhere) and stays allowed.
/// A grep test forbids the System.Numerics forms in <c>src/Rts.Sim</c>.
/// </summary>
public static partial class DMath
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Dot(Vector2 a, Vector2 b) => a.X * b.X + a.Y * b.Y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float LengthSquared(Vector2 v) => v.X * v.X + v.Y * v.Y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float LengthSquared(Vector3 v) => v.X * v.X + v.Y * v.Y + v.Z * v.Z;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Length(Vector2 v) => MathF.Sqrt(v.X * v.X + v.Y * v.Y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Length(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float DistanceSquared(Vector2 a, Vector2 b)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y;
        return dx * dx + dy * dy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float DistanceSquared(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Distance(Vector2 a, Vector2 b) => MathF.Sqrt(DistanceSquared(a, b));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Distance(Vector3 a, Vector3 b) => MathF.Sqrt(DistanceSquared(a, b));

    /// <summary>v / |v| (as System.Numerics: a zero vector gives NaN components).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector2 Normalize(Vector2 v)
    {
        float l = Length(v);
        return new Vector2(v.X / l, v.Y / l);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 Normalize(Vector3 v)
    {
        float l = Length(v);
        return new Vector3(v.X / l, v.Y / l, v.Z / l);
    }
}
