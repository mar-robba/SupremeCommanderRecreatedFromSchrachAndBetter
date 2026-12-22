using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G1; C4's weapon) One thing a model aims: its world yaw and pitch (radians, the sim's: yaw from +x
/// toward +z), whether it holds a target, and its latest shot. The manifest calls channel N <c>weapon:N:...</c>.</summary>
public readonly record struct AimChannel(float Yaw, float Pitch, bool Engaged, CadShot Shot = default);

/// <summary>
/// (Track C, G1) Everything the animation of a CAD model reads about the thing it moves, this frame: the drivers, the
/// secondary motion and the thrusters know nothing else, so they do not know where it comes from. Sources: a unit of the
/// game (<see cref="GameSignals"/>), the scripted <see cref="Choreography"/> of the stage. A plain value of fixed size:
/// no allocation per unit and frame. <c>default</c> is dead and without a matrix: start from <see cref="Still"/>.
/// </summary>
public struct MotionSignals
{
    public const int MaxAims = Rts.Sim.World.UnitStore.MaxWeapons;

    [InlineArray(MaxAims)]
    private struct Channels { private AimChannel _first; }

    /// <summary>The matrix the model is drawn with (rigid, row vectors, the tilt included).</summary>
    public Matrix4x4 Unit;
    /// <summary>Speed over the ground (game units per second) and its share of the top speed (0..1).</summary>
    public float Speed, SpeedShare;
    /// <summary>Turn rate over the ground, radians per second: the change of the heading, whose sign is the sim's (+ = from +x toward +z).</summary>
    public float Turn;
    /// <summary>Health left, 0..1.</summary>
    public float Health;
    public bool Alive;
    private int _aims;
    private Channels _channels;

    /// <summary>At rest, whole, aiming nothing.</summary>
    public static MotionSignals Still(in Matrix4x4 unit) => new() { Unit = unit, Health = 1, Alive = true };

    /// <summary>The aim channels it has, in order.</summary>
    [UnscopedRef]
    public readonly ReadOnlySpan<AimChannel> Aims => ((ReadOnlySpan<AimChannel>)_channels)[.._aims];

    /// <summary>Gives it <paramref name="count"/> aim channels (at most <see cref="MaxAims"/>), to fill.</summary>
    [UnscopedRef]
    public Span<AimChannel> SetAims(int count)
    {
        _aims = Math.Min(count, MaxAims);
        return ((Span<AimChannel>)_channels)[.._aims];
    }

    /// <summary>A copy with these aim channels.</summary>
    public readonly MotionSignals With(ReadOnlySpan<AimChannel> aims)
    {
        var s = this;
        aims[..Math.Min(aims.Length, MaxAims)].CopyTo(s.SetAims(aims.Length));
        return s;
    }

    /// <summary>Any channel holds a target.</summary>
    public readonly bool Engaged
    {
        get
        {
            foreach (ref readonly var a in Aims) if (a.Engaged) return true;
            return false;
        }
    }
}
