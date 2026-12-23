using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Platform;
using Rts.Client.Rendering;

namespace Rts.Client;

/// <summary>
/// (VK4, VK5) <see cref="Draw3D"/> on Vulkan: the way between world and screen, which picking and every 2D part over the world need, and the shapes.
/// These are only collected here, one row each; <see cref="Rendering.WorldShapes"/> draws them all at once, last in the world: what is drawn after
/// <c>ScenePasses.Record</c> does not show. Perspective cameras only: the game has no other.
/// </summary>
public sealed class VulkanDraw3D : IDraw3D
{
    /// <summary>The camera's axes, right and up as long as half the picture is at distance 1.</summary>
    private static (Vector3 Forward, Vector3 Right, Vector3 Up) Axes(in Camera3 camera, float width, float height)
    {
        var forward = Vector3.Normalize(camera.Target - camera.Position);
        var right = Vector3.Normalize(Vector3.Cross(forward, camera.Up));
        float half = MathF.Tan(camera.FovY * MathF.PI / 360f);
        return (forward, right * (half * width / height), Vector3.Cross(right, forward) * half);
    }

    public Vector2 WorldToScreen(Vector3 position, Camera3 camera) => WorldToScreenEx(position, camera, GameWindow.Width(), GameWindow.Height());

    public Vector2 WorldToScreenEx(Vector3 position, Camera3 camera, int width, int height)
    {
        var (forward, right, up) = Axes(camera, width, height);
        var from = position - camera.Position;
        float depth = Vector3.Dot(from, forward);
        float x = Vector3.Dot(from, right) / right.LengthSquared() / depth, y = Vector3.Dot(from, up) / up.LengthSquared() / depth;
        return new Vector2((x + 1) * 0.5f * width, (1 - y) * 0.5f * height);
    }

    public Ray3 ScreenToWorldRay(Vector2 pixel, Camera3 camera)
    {
        float width = GameWindow.Width(), height = GameWindow.Height();
        var (forward, right, up) = Axes(camera, width, height);
        return new Ray3(camera.Position, Vector3.Normalize(forward + right * (2 * pixel.X / width - 1) + up * (1 - 2 * pixel.Y / height)));
    }

    // ---------------------------------------------------------------- shapes

    /// <summary>Straight pieces of a circle: as few as keep each of them within half a pixel of the arc, where the circle is nearest to the camera of
    /// <see cref="FrameView.Current"/>. A selected structure far away needs 12, a radar's range round the camera the most.</summary>
    private static int PiecesOf(Vector3 centre, float radius)
    {
        var view = FrameView.Current;
        float away = MathF.Max(MathF.Abs(Vector3.Distance(view.CamPos, centre) - radius), 0.01f);
        float pixels = radius / away * view.ScreenH * view.Proj.M22 / 2; // the radius; a piece lies radius * angle^2 / 8 inside the arc
        return (int)Math.Clamp(MathF.Ceiling(MathF.PI * MathF.Sqrt(pixels)), 12, 256);
    }

    private readonly List<WorldShape> _shapes = [];
    private readonly Stack<Matrix4x4> _kept = [];
    private Matrix4x4 _placed = Matrix4x4.Identity;
    private WorldShape.Kinds _through;

    /// <summary>What was drawn since the frame began, in its order.</summary>
    public ReadOnlySpan<WorldShape> Shapes => CollectionsMarshal.AsSpan(_shapes);

    /// <summary>A new frame: nothing is drawn yet, nothing moved or turned.</summary>
    public void Clear()
    {
        _shapes.Clear();
        _kept.Clear();
        (_placed, _through) = (Matrix4x4.Identity, 0);
    }

    private Vector3 Placed(Vector3 at) => Vector3.Transform(at, _placed);

    public void Line(Vector3 from, Vector3 to, Colour colour) =>
        _shapes.Add(new WorldShape { A = Placed(from), B = Placed(to), Colour = colour, Kind = WorldShape.Kinds.Line | _through });

    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Colour colour) =>
        _shapes.Add(new WorldShape { A = Placed(a), B = Placed(b), C = Placed(c), Colour = colour, Kind = WorldShape.Kinds.Triangle | _through });

    public void Sphere(Vector3 centre, float radius, Colour colour) =>
        _shapes.Add(new WorldShape { A = Placed(centre), Radius = radius, Colour = colour, Kind = WorldShape.Kinds.Disc | _through });

    public void SphereEx(Vector3 centre, float radius, int rings, int slices, Colour colour) => Sphere(centre, radius, colour);

    public void Circle(Vector3 centre, float radius, Vector3 axis, float angle, Colour colour)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle * MathF.PI / 180);
        Vector3 right = Vector3.Transform(Vector3.UnitX * radius, turn), up = Vector3.Transform(Vector3.UnitY * radius, turn), before = centre + right;
        int pieces = PiecesOf(Placed(centre), radius);
        for (int i = 1; i <= pieces; i++)
        {
            var (sin, cos) = MathF.SinCos(i % pieces * MathF.Tau / pieces);
            var next = centre + right * cos + up * sin;
            Line(before, next, colour);
            before = next;
        }
    }

    public void Plane(Vector3 centre, Vector2 size, Colour colour)
    {
        Vector3 x = new(size.X / 2, 0, 0), z = new(0, 0, size.Y / 2);
        Side(centre - x - z, centre + x - z, centre + x + z, centre - x + z, colour);
    }

    private void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Colour colour)
    {
        Triangle(a, b, c, colour);
        Triangle(a, c, d, colour);
    }

    /// <summary>A corner of a box: a bit of its number says on which side it lies, x, y, z.</summary>
    private static Vector3 Corner(Vector3 centre, Vector3 size, int number) =>
        centre + size * new Vector3((number & 1) - 0.5f, (number >> 1 & 1) - 0.5f, (number >> 2) - 0.5f);

    public void CubeV(Vector3 centre, Vector3 size, Colour colour)
    {
        for (int axis = 1; axis <= 4; axis *= 2)
        {
            int next = axis == 4 ? 1 : axis * 2, last = 7 - axis - next;
            for (int side = 0; side <= axis; side += axis)
                Side(Corner(centre, size, side), Corner(centre, size, side + next), Corner(centre, size, side + next + last), Corner(centre, size, side + last), colour);
        }
    }

    public void CubeWiresV(Vector3 centre, Vector3 size, Colour colour)
    {
        for (int corner = 0; corner < 8; corner++)
            for (int axis = 1; axis <= 4; axis *= 2)
                if ((corner & axis) == 0) Line(Corner(centre, size, corner), Corner(centre, size, corner + axis), colour);
    }

    public void Cube(Vector3 centre, float width, float height, float length, Colour colour) => CubeV(centre, new(width, height, length), colour);
    public void CubeWires(Vector3 centre, float width, float height, float length, Colour colour) => CubeWiresV(centre, new(width, height, length), colour);

    public void Cylinder(Vector3 position, float top, float bottom, float height, int slices, Colour colour) => throw NoCylinder();
    public void CylinderWires(Vector3 position, float top, float bottom, float height, int slices, Colour colour) => throw NoCylinder();
    private static NotSupportedException NoCylinder() => new("only the deposits of OpenGL are cylinders");

    public void DisableDepthTest() => _through = WorldShape.Kinds.Through;
    public void EnableDepthTest() => _through = 0;
    public void PushMatrix() => _kept.Push(_placed);
    public void PopMatrix() => _placed = _kept.Pop();
    public void Translate(float x, float y, float z) => _placed = Matrix4x4.CreateTranslation(x, y, z) * _placed;
    public void Rotate(float angle, float x, float y, float z) =>
        _placed = Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(new Vector3(x, y, z)), angle * MathF.PI / 180) * _placed;

    // The world's pass has its camera and planes from ScenePasses.Record, every shape is seen from both sides, and there is no batch to end.
    public void Begin(Camera3 camera) { }
    public void End() { }
    public void ClipPlanes(float near, float far) { }
    public void Flush() { }
    public void DisableBackfaceCulling() { }
    public void EnableBackfaceCulling() { }
}

/// <summary>(VK5) One shape in the world, as <c>world-shapes.vert</c> reads it: a Line from A to B, a Disc round A that faces the camera (a sphere of
/// one colour looks the same), a Triangle A B C. Through = nothing hides it.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct WorldShape
{
    [Flags]
    public enum Kinds : uint { Line, Disc, Triangle, Through = 4 }

    public Vector3 A;
    public Colour Colour;
    public Vector3 B;
    public float Radius;
    public Vector3 C;
    public Kinds Kind;
}
