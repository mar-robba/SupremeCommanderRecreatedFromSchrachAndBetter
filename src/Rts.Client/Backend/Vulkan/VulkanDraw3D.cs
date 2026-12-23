using System.Numerics;
using Rts.Platform;

namespace Rts.Client;

/// <summary>
/// (VK4) <see cref="Draw3D"/> on Vulkan: the way between world and screen, which picking and every 2D part over the world need. The shapes draw
/// nothing until VK5. Perspective cameras only: the game has no other.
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

    public void Begin(Camera3 camera) { }
    public void End() { }
    public void ClipPlanes(float near, float far) { }
    public void Line(Vector3 from, Vector3 to, Colour colour) { }
    public void Circle(Vector3 centre, float radius, Vector3 axis, float angle, Colour colour) { }
    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Colour colour) { }
    public void Sphere(Vector3 centre, float radius, Colour colour) { }
    public void SphereEx(Vector3 centre, float radius, int rings, int slices, Colour colour) { }
    public void Plane(Vector3 centre, Vector2 size, Colour colour) { }
    public void Cube(Vector3 centre, float width, float height, float length, Colour colour) { }
    public void CubeV(Vector3 centre, Vector3 size, Colour colour) { }
    public void CubeWires(Vector3 centre, float width, float height, float length, Colour colour) { }
    public void CubeWiresV(Vector3 centre, Vector3 size, Colour colour) { }
    public void Cylinder(Vector3 position, float top, float bottom, float height, int slices, Colour colour) { }
    public void CylinderWires(Vector3 position, float top, float bottom, float height, int slices, Colour colour) { }
    public void Flush() { }
    public void DisableDepthTest() { }
    public void EnableDepthTest() { }
    public void DisableBackfaceCulling() { }
    public void EnableBackfaceCulling() { }
    public void PushMatrix() { }
    public void PopMatrix() { }
    public void Translate(float x, float y, float z) { }
    public void Rotate(float angle, float x, float y, float z) { }
}
