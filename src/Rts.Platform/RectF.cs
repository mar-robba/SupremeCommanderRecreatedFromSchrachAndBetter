using System.Numerics;

namespace Rts.Platform;

/// <summary>A rectangle in pixels: the corner at the top left, width to the right, height downwards. Four floats.</summary>
public record struct RectF
{
    public float X, Y, Width, Height;

    public RectF(float x, float y, float width, float height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public RectF(Vector2 position, Vector2 size) : this(position.X, position.Y, size.X, size.Y) { }

    public Vector2 Position
    {
        readonly get => new(X, Y);
        set => (X, Y) = (value.X, value.Y);
    }

    public Vector2 Size
    {
        readonly get => new(Width, Height);
        set => (Width, Height) = (value.X, value.Y);
    }

    /// <summary>Is the point in the rectangle? The left and upper edges belong to it, the right and lower ones do not: two
    /// buttons side by side never both take a click.</summary>
    public static bool Contains(Vector2 point, RectF rect) =>
        point.X >= rect.X && point.X < rect.X + rect.Width && point.Y >= rect.Y && point.Y < rect.Y + rect.Height;
}
