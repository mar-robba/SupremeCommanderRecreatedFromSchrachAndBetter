using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>
/// (12b-1) Forged Alliance UEF shapes: "fa_broadsword" (T3 heavy gunship) and "fa_continental" (T3 heavy air
/// transport). UEF palette of <c>UnitModels.cs</c>; dispatched by one <c>case</c> line each in <see cref="Build"/>.
/// Cargo hanging under the Continental is drawn by the generic cargo code (UnitRenderer.Cargo.cs).
/// </summary>
public static partial class UnitModels
{
    /// <summary>Broadsword: a broad armoured centre pod between two tail booms, a stub wing carrying a big lift fan on
    /// each side (team rims), twin fins on the booms; turret = the chin plasma cannon (long barrel, cyan muzzle).</summary>
    private static MeshBuilder FaBroadsword(MeshBuilder b, List<Vector3> pivots, float w, float h, float l)
    {
        var oct = MeshBuilder.NGon(8, 1, MathF.PI / 8);
        b.Loft(oct, [
            new Station(-0.3f * l, 0.12f * w, 0.2f * h, 0, 0.55f * h), new Station(-0.05f * l, 0.2f * w, 0.4f * h, 0, 0.5f * h),
            new Station(0.3f * l, 0.17f * w, 0.32f * h, 0, 0.46f * h), new Station(0.48f * l, 0.06f * w, 0.12f * h, 0, 0.44f * h)], Axis.Z, Hull, HullDark);
        b.Box(V(0, 0.6f * h, 0.3f * l), V(0.2f * w, 0.1f * h, 0.12f * l), Glass);
        b.Box(V(0, 0.68f * h, -0.08f * l), V(0.16f * w, 0.06f * h, 0.3f * l), Team);
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
        {
            // Stub wing + lift fan.
            b.Box(V(sd * 0.26f * w, 0.56f * h, 0.02f * l), V(0.32f * w, 0.06f * h, 0.16f * l), HullDark);
            b.Cylinder(V(sd * 0.38f * w, 0.38f * h, 0.02f * l), Axis.Y, 0.26f * h, 0.12f * w, 0.12f * w, 10, Hull, Black);
            b.Cylinder(V(sd * 0.38f * w, 0.56f * h, 0.02f * l), Axis.Y, 0.08f * h, 0.125f * w, 0.125f * w, 10, Team);
            b.Cylinder(V(sd * 0.38f * w, 0.375f * h, 0.02f * l), Axis.Y, 0.01f * h, 0.09f * w, 0.09f * w, 10, GlowC);
            // Tail boom with a fin and a team tip.
            b.Cylinder(V(sd * 0.16f * w, 0.5f * h, -0.48f * l), Axis.Z, 0.46f * l, 0.04f * w, 0.05f * w, 6, Hull, Dark);
            b.Box(V(sd * 0.16f * w, 0.72f * h, -0.44f * l), V(0.02f * w, 0.4f * h, 0.1f * l), HullLight);
            b.Box(V(sd * 0.16f * w, 0.93f * h, -0.44f * l), V(0.025f * w, 0.05f * h, 0.1f * l), Team);
            // Flak pods (the light anti-air gun) under the wing roots.
            b.Cylinder(V(sd * 0.2f * w, 0.42f * h, 0.08f * l), Axis.Z, 0.14f * l, 0.025f * w, 0.025f * w, 6, Dark);
        }
        b.Box(V(0, 0.5f * h, -0.48f * l), V(0.36f * w, 0.04f * h, 0.06f * l), HullDark);
        var t = new MeshBuilder();
        t.BevelBox(V(0, 0, 0), V(0.16f * w, 0.14f * h, 0.16f * l), 0.02f * w, HullDark, Hull);
        t.Cylinder(V(0, -0.01f * h, 0.06f * l), Axis.Z, 0.24f * l, 0.04f * w, 0.035f * w, 8, Dark);
        t.Cylinder(V(0, -0.01f * h, 0.12f * l), Axis.Z, 0.05f * l, 0.055f * w, 0.055f * w, 8, HullDark);
        t.Box(V(0, -0.01f * h, 0.305f * l), V(0.05f * w, 0.05f * w, 0.008f * l), GlowC);
        pivots.Add(V(0, 0.3f * h, 0.3f * l));
        return t;
    }

    /// <summary>Continental: a long flat-topped box hull with a glazed nose, four engine pods on pylons at the
    /// corners (team bands, cyan exhausts), cargo clamp rails along the belly, a dorsal shield emitter dome and four
    /// small gun blisters.</summary>
    private static void FaContinental(MeshBuilder b, float w, float h, float l)
    {
        b.BevelBox(V(0, 0.55f * h, -0.02f * l), V(0.42f * w, 0.42f * h, 0.86f * l), 0.06f * w, Hull, HullLight);
        b.Frustum(V(0, 0.34f * h, 0.41f * l), 0.42f * w, 0.1f * l, 0.24f * w, 0.06f * l, 0.38f * h, HullLight);
        b.Box(V(0, 0.64f * h, 0.45f * l), V(0.26f * w, 0.12f * h, 0.04f * l), Glass);
        b.Box(V(0, 0.77f * h, -0.05f * l), V(0.3f * w, 0.02f * h, 0.66f * l), Team);
        b.Cylinder(V(0, 0.76f * h, 0.05f * l), Axis.Y, 0.1f * h, 0.1f * w, 0.06f * w, 8, HullDark, GlowC); // shield emitter
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Box(V(sd * 0.2f * w, 0.32f * h, -0.02f * l), V(0.03f * w, 0.06f * h, 0.8f * l), Dark); // clamp rail
            for (int k = 0; k < 4; k++)
                b.Box(V(sd * 0.17f * w, 0.27f * h, (-0.32f + k * 0.2f) * l), V(0.05f * w, 0.08f * h, 0.03f * l), HullDark);
            foreach (float z in (ReadOnlySpan<float>)[-0.32f, 0.26f])
            {
                b.Box(V(sd * 0.3f * w, 0.62f * h, z * l), V(0.2f * w, 0.06f * h, 0.08f * l), HullDark); // pylon
                b.Cylinder(V(sd * 0.4f * w, 0.58f * h, (z - 0.12f) * l), Axis.Z, 0.24f * l, 0.1f * w, 0.09f * w, 10, Hull, Black);
                b.Cylinder(V(sd * 0.4f * w, 0.58f * h, (z + 0.02f) * l), Axis.Z, 0.05f * l, 0.105f * w, 0.105f * w, 10, Team);
                b.Cylinder(V(sd * 0.4f * w, 0.58f * h, (z - 0.125f) * l), Axis.Z, 0.006f * l, 0.07f * w, 0.07f * w, 10, GlowC);
                b.Cylinder(V(sd * 0.22f * w, 0.48f * h, (z + 0.06f) * l), Axis.Z, 0.06f * l, 0.025f * w, 0.02f * w, 6, Dark); // gun
            }
        }
    }
}
