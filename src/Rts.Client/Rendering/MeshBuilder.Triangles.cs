using System.Numerics;
using Rts.Platform;

namespace Rts.Client.Rendering;

public sealed partial class MeshBuilder
{
    /// <summary>(Owner session 2026-12-01) One triangle in its own winding (counter-clockwise = front), for imported
    /// meshes (<see cref="StlMesh"/>): unlike the convex parts, its facing is not guessed from a centroid. Goes through
    /// <see cref="Transform"/>, skins and the automatic skin like any face.</summary>
    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Colour col)
    {
        a = Vector3.Transform(a, Transform); b = Vector3.Transform(b, Transform); c = Vector3.Transform(c, Transform);
        var n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() < 1e-14f) return;
        // Face() flips a face whose normal points toward the centroid: a centroid just behind the face keeps the winding.
        Face([a, b, c], col, (a + b + c) / 3f - Vector3.Normalize(n));
    }
}
