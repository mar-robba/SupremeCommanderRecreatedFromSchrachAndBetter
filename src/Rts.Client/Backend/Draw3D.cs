using System.Numerics;
using Rts.Platform;

namespace Rts.Client;

/// <summary>(VK1) What draws for <see cref="Draw3D"/>: raylib today, Vulkan from VK4.</summary>
public interface IDraw3D
{
    void Begin(Camera3 camera);
    void End();
    /// <summary>Nearest and farthest depth drawn, from the next <see cref="Begin"/> on.</summary>
    void ClipPlanes(float near, float far);
    void Line(Vector3 from, Vector3 to, Colour colour);
    void Circle(Vector3 centre, float radius, Vector3 axis, float angle, Colour colour);
    void Triangle(Vector3 a, Vector3 b, Vector3 c, Colour colour);
    void Sphere(Vector3 centre, float radius, Colour colour);
    void SphereEx(Vector3 centre, float radius, int rings, int slices, Colour colour);
    void Plane(Vector3 centre, Vector2 size, Colour colour);
    void Cube(Vector3 centre, float width, float height, float length, Colour colour);
    void CubeV(Vector3 centre, Vector3 size, Colour colour);
    void CubeWires(Vector3 centre, float width, float height, float length, Colour colour);
    void CubeWiresV(Vector3 centre, Vector3 size, Colour colour);
    void Cylinder(Vector3 position, float top, float bottom, float height, int slices, Colour colour);
    void CylinderWires(Vector3 position, float top, float bottom, float height, int slices, Colour colour);
    /// <summary>Draws now what is still waiting: before a change of state that must not touch it.</summary>
    void Flush();
    void DisableDepthTest();
    void EnableDepthTest();
    void DisableBackfaceCulling();
    void EnableBackfaceCulling();
    void PushMatrix();
    void PopMatrix();
    void Translate(float x, float y, float z);
    /// <summary>Degrees around an axis.</summary>
    void Rotate(float angle, float x, float y, float z);
    /// <summary>The pixel of a point; behind the camera the answer means nothing.</summary>
    Vector2 WorldToScreen(Vector3 position, Camera3 camera);
    Vector2 WorldToScreenEx(Vector3 position, Camera3 camera, int width, int height);
    Ray3 ScreenToWorldRay(Vector2 pixel, Camera3 camera);
}

/// <summary>
/// (VK1) The simple shapes drawn in the world, and the way between world and screen, in the order they are drawn. Shapes, parameters and
/// their order are raylib's, only those the game uses: a new one goes in <see cref="IDraw3D"/> together with its first caller.
/// </summary>
public static class Draw3D
{
    /// <summary>What draws.</summary>
    public static IDraw3D Backend = new RaylibDraw3D();

    public static void Begin(Camera3 camera) => Backend.Begin(camera);
    public static void End() => Backend.End();
    public static void ClipPlanes(float near, float far) => Backend.ClipPlanes(near, far);
    public static void Line(Vector3 from, Vector3 to, Colour colour) => Backend.Line(from, to, colour);
    public static void Circle(Vector3 centre, float radius, Vector3 axis, float angle, Colour colour) => Backend.Circle(centre, radius, axis, angle, colour);
    public static void Triangle(Vector3 a, Vector3 b, Vector3 c, Colour colour) => Backend.Triangle(a, b, c, colour);
    public static void Sphere(Vector3 centre, float radius, Colour colour) => Backend.Sphere(centre, radius, colour);
    public static void SphereEx(Vector3 centre, float radius, int rings, int slices, Colour colour) => Backend.SphereEx(centre, radius, rings, slices, colour);
    public static void Plane(Vector3 centre, Vector2 size, Colour colour) => Backend.Plane(centre, size, colour);
    public static void Cube(Vector3 centre, float width, float height, float length, Colour colour) => Backend.Cube(centre, width, height, length, colour);
    public static void CubeV(Vector3 centre, Vector3 size, Colour colour) => Backend.CubeV(centre, size, colour);
    public static void CubeWires(Vector3 centre, float width, float height, float length, Colour colour) => Backend.CubeWires(centre, width, height, length, colour);
    public static void CubeWiresV(Vector3 centre, Vector3 size, Colour colour) => Backend.CubeWiresV(centre, size, colour);
    public static void Cylinder(Vector3 position, float top, float bottom, float height, int slices, Colour colour) => Backend.Cylinder(position, top, bottom, height, slices, colour);
    public static void CylinderWires(Vector3 position, float top, float bottom, float height, int slices, Colour colour) => Backend.CylinderWires(position, top, bottom, height, slices, colour);
    public static void Flush() => Backend.Flush();
    public static void DisableDepthTest() => Backend.DisableDepthTest();
    public static void EnableDepthTest() => Backend.EnableDepthTest();
    public static void DisableBackfaceCulling() => Backend.DisableBackfaceCulling();
    public static void EnableBackfaceCulling() => Backend.EnableBackfaceCulling();
    public static void PushMatrix() => Backend.PushMatrix();
    public static void PopMatrix() => Backend.PopMatrix();
    public static void Translate(float x, float y, float z) => Backend.Translate(x, y, z);
    public static void Rotate(float angle, float x, float y, float z) => Backend.Rotate(angle, x, y, z);
    public static Vector2 WorldToScreen(Vector3 position, Camera3 camera) => Backend.WorldToScreen(position, camera);
    public static Vector2 WorldToScreenEx(Vector3 position, Camera3 camera, int width, int height) => Backend.WorldToScreenEx(position, camera, width, height);
    public static Ray3 ScreenToWorldRay(Vector2 pixel, Camera3 camera) => Backend.ScreenToWorldRay(pixel, camera);
}
