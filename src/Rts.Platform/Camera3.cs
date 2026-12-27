using System.Numerics;

namespace Rts.Platform;

/// <summary>How a <see cref="Camera3"/> draws depth. The game has one way.</summary>
public enum Projection
{
    Perspective = 0,
}

/// <summary>The eye of a 3D view. World space of the client: (x, y up, z).</summary>
public record struct Camera3
{
    public Vector3 Position, Target, Up;
    /// <summary>Vertical field of view, degrees.</summary>
    public float FovY;
    public Projection Projection;

    public Camera3(Vector3 position, Vector3 target, Vector3 up, float fovY, Projection projection)
    {
        Position = position;
        Target = target;
        Up = up;
        FovY = fovY;
        Projection = projection;
    }
}

/// <summary>A half line in the world: what is under a pixel of the screen.</summary>
public record struct Ray3
{
    public Vector3 Position, Direction;

    public Ray3(Vector3 position, Vector3 direction)
    {
        Position = position;
        Direction = direction;
    }
}
