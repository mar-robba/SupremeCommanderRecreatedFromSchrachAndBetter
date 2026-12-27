using System.Numerics;
using Raylib_cs;
using Rts.Platform;

namespace Rts.Client;

/// <summary>(VK1) <see cref="Draw3D"/> on raylib.</summary>
public sealed class RaylibDraw3D : IDraw3D
{
    public void Begin(Camera3 camera) => Raylib.BeginMode3D(camera.Rl());
    public void End() => Raylib.EndMode3D();
    public void ClipPlanes(float near, float far) => Rlgl.SetClipPlanes(near, far);
    public void Line(Vector3 from, Vector3 to, Colour colour) => Raylib.DrawLine3D(from, to, colour.Rl());
    public void Circle(Vector3 centre, float radius, Vector3 axis, float angle, Colour colour) => Raylib.DrawCircle3D(centre, radius, axis, angle, colour.Rl());
    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Colour colour) => Raylib.DrawTriangle3D(a, b, c, colour.Rl());
    public void Sphere(Vector3 centre, float radius, Colour colour) => Raylib.DrawSphere(centre, radius, colour.Rl());
    public void SphereEx(Vector3 centre, float radius, int rings, int slices, Colour colour) => Raylib.DrawSphereEx(centre, radius, rings, slices, colour.Rl());
    public void Plane(Vector3 centre, Vector2 size, Colour colour) => Raylib.DrawPlane(centre, size, colour.Rl());
    public void Cube(Vector3 centre, float width, float height, float length, Colour colour) => Raylib.DrawCube(centre, width, height, length, colour.Rl());
    public void CubeV(Vector3 centre, Vector3 size, Colour colour) => Raylib.DrawCubeV(centre, size, colour.Rl());
    public void CubeWires(Vector3 centre, float width, float height, float length, Colour colour) => Raylib.DrawCubeWires(centre, width, height, length, colour.Rl());
    public void CubeWiresV(Vector3 centre, Vector3 size, Colour colour) => Raylib.DrawCubeWiresV(centre, size, colour.Rl());
    public void Cylinder(Vector3 position, float top, float bottom, float height, int slices, Colour colour) => Raylib.DrawCylinder(position, top, bottom, height, slices, colour.Rl());
    public void CylinderWires(Vector3 position, float top, float bottom, float height, int slices, Colour colour) => Raylib.DrawCylinderWires(position, top, bottom, height, slices, colour.Rl());
    public void Flush() => Rlgl.DrawRenderBatchActive();
    public void DisableDepthTest() => Rlgl.DisableDepthTest();
    public void EnableDepthTest() => Rlgl.EnableDepthTest();
    public void DisableBackfaceCulling() => Rlgl.DisableBackfaceCulling();
    public void EnableBackfaceCulling() => Rlgl.EnableBackfaceCulling();
    public void PushMatrix() => Rlgl.PushMatrix();
    public void PopMatrix() => Rlgl.PopMatrix();
    public void Translate(float x, float y, float z) => Rlgl.Translatef(x, y, z);
    public void Rotate(float angle, float x, float y, float z) => Rlgl.Rotatef(angle, x, y, z);
    public Vector2 WorldToScreen(Vector3 position, Camera3 camera) => Raylib.GetWorldToScreen(position, camera.Rl());
    public Vector2 WorldToScreenEx(Vector3 position, Camera3 camera, int width, int height) => Raylib.GetWorldToScreenEx(position, camera.Rl(), width, height);
    public Ray3 ScreenToWorldRay(Vector2 pixel, Camera3 camera) => Raylib.GetScreenToWorldRay(pixel, camera.Rl()).Ours();
}
