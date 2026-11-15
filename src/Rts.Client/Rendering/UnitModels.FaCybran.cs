using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>
/// (12b-1) Forged Alliance Cybran shapes: "cy_fa_wailer" (T3 heavy gunship), "cy_fa_hoplite" (T2 rocket bot),
/// "cy_fa_brick" (T3 armoured assault bot) and "cy_fa_megalith" (experimental megabot). Palette and helpers of
/// <c>UnitModels.Cybran.cs</c> / <c>UnitModels.CybranAir.cs</c>; dispatched by one <c>case</c> line each in
/// <see cref="Build"/> (before the generic Cybran dispatch). The Megalith's legs reach outside Visual.Size: covered by
/// <c>CybranCullRadius</c>.
/// </summary>
public static partial class UnitModels
{
    /// <summary>Wailer: a narrow faceted dart with two pairs of swept blades (team edges), red lift slits under the
    /// blades and a spined tail; turret = the chin laser/rocket pod (twin laser barrels over a rocket box).</summary>
    private static MeshBuilder CyFaWailer(MeshBuilder b, List<Vector3> pivots, float w, float h, float l)
    {
        CyWedge(b, 0, 0.32f * h, 0.24f * w, 0.38f * h, -0.5f * l, 0.48f * l, CyHull, CyHullDark, 0, 0.3f);
        b.Box(V(0, 0.66f * h, 0.28f * l), V(0.08f * w, 0.03f * h, 0.1f * l), CyRed);
        Fin(b, 0, 0.02f * w, 0.66f * h, -0.5f * l, -0.3f * l, -0.5f * l, 1.0f * h, CyTeam);
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
        {
            CyWingPanel(b, sd, 0.1f * w, 0.12f * l, -0.08f * l, 0.5f * w, -0.14f * l, -0.26f * l, 0.5f * h, 0.54f * h, CyHull);
            CyWingPanel(b, sd, 0.1f * w, -0.2f * l, -0.36f * l, 0.38f * w, -0.4f * l, -0.48f * l, 0.48f * h, 0.52f * h, CyHullDark);
            b.Box(V(sd * 0.45f * w, 0.55f * h, -0.2f * l), V(0.06f * w, 0.02f * h, 0.08f * l), CyTeam);
            b.Box(V(sd * 0.22f * w, 0.46f * h, -0.04f * l), V(0.16f * w, 0.01f * h, 0.03f * l), CyRed);
            b.Cylinder(V(sd * 0.2f * w, 0.4f * h, -0.12f * l), Axis.Z, 0.14f * l, 0.03f * w, 0.03f * w, 5, CyBlack); // AA dart tube
        }
        var t = new MeshBuilder();
        t.Box(V(0, 0, 0), V(0.18f * w, 0.14f * h, 0.14f * l), CyHullDark, CyHull);
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
        {
            t.Cylinder(V(sd * 0.05f * w, 0.03f * h, 0.05f * l), Axis.Z, 0.12f * l, 0.018f * w, 0.014f * w, 5, CyBlack);
            t.Box(V(sd * 0.05f * w, 0.03f * h, 0.172f * l), V(0.02f * w, 0.02f * w, 0.004f * l), CyRed);
        }
        t.Box(V(0, -0.05f * h, 0.07f * l), V(0.14f * w, 0.05f * h, 0.06f * l), CyTeam);
        pivots.Add(V(0, 0.26f * h, 0.32f * l));
        return t;
    }

    /// <summary>Hoplite: a light two-legged bot, small angular torso; turret = a shoulder rocket box (2x3 red-tipped
    /// cells) on a short neck, a team stripe on top.</summary>
    private static MeshBuilder CyFaHoplite(MeshBuilder b, List<Vector3> pivots, float w, float h, float l)
    {
        CyLegSet(b, 1, w, h, l, 0.5f, 0.3f, 0, 0.22f, 0.32f, 0.26f, 0.07f, CyHull, CyHullDark, CyBlack);
        CyWedge(b, 0, 0.44f * h, 0.42f * w, 0.18f * h, -0.3f * l, 0.3f * l, CyHull, CyHullDark);
        b.Box(V(0, 0.55f * h, 0.27f * l), V(0.14f * w, 0.03f * h, 0.02f * l), CyRed);
        var t = new MeshBuilder();
        t.Cylinder(V(0, -0.02f * h, 0), Axis.Y, 0.06f * h, 0.08f * w, 0.08f * w, 6, CyBlack);
        t.BevelBox(V(0, 0.12f * h, -0.02f * l), V(0.5f * w, 0.18f * h, 0.42f * l), 0.03f * w, CyHullDark, CyHull);
        t.Box(V(0, 0.215f * h, -0.02f * l), V(0.1f * w, 0.012f * h, 0.38f * l), CyTeam);
        for (int i = 0; i < 6; i++)
        {
            float x = (-0.15f + (i % 3) * 0.15f) * w, y = (i < 3 ? 0.08f : 0.16f) * h;
            t.Cylinder(V(x, y, 0.18f * l), Axis.Z, 0.02f * l, 0.05f * w, 0.05f * w, 5, CyBlack);
            t.Box(V(x, y, 0.2f * l), V(0.05f * w, 0.05f * w, 0.004f * l), CyRed);
        }
        pivots.Add(V(0, 0.6f * h, 0));
        return t;
    }

    /// <summary>Brick: a squat heavy two-legged bot with thick legs, a wide armoured shoulder block (team plates) and a
    /// small sensor head; turret = the big right-arm pulse laser (heavy barrel, red emitter) with a torpedo pod under
    /// the left shoulder.</summary>
    private static MeshBuilder CyFaBrick(MeshBuilder b, List<Vector3> pivots, float w, float h, float l)
    {
        CyLegSet(b, 1, w, h, l, 0.42f, 0.26f, 0, 0.24f, 0.36f, 0.3f, 0.12f, CyHull, CyHullDark, CyBlack);
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
            b.BevelBox(V(sd * 0.3f * w, 0.03f * h, 0.04f * l), V(0.2f * w, 0.06f * h, 0.36f * l), 0.02f * w, CyHullDark);
        b.Loft(MeshBuilder.Chamfered(1, 1, 0.3f), [new Station(0.38f * h, 0.56f * w, 0.5f * l), new Station(0.62f * h, 0.86f * w, 0.62f * l),
                                                    new Station(0.74f * h, 0.66f * w, 0.48f * l)], Axis.Y, CyHull, CyHullDark);
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
            b.BevelBox(V(sd * 0.36f * w, 0.66f * h, 0), V(0.14f * w, 0.1f * h, 0.4f * l), 0.03f * w, CyTeam);
        b.BevelBox(V(0, 0.79f * h, 0.12f * l), V(0.2f * w, 0.1f * h, 0.2f * l), 0.03f * w, CyHullDark);
        b.Box(V(0, 0.8f * h, 0.225f * l), V(0.14f * w, 0.03f * h, 0.01f * l), CyRed);
        b.Cylinder(V(-0.38f * w, 0.52f * h, -0.1f * l), Axis.Z, 0.34f * l, 0.06f * w, 0.06f * w, 6, CyHullDark, CyBlack); // torpedo pod
        var t = new MeshBuilder();
        t.BevelBox(V(0, 0, 0), V(0.22f * w, 0.2f * h, 0.36f * l), 0.03f * w, CyHull, CyHullLight);
        t.Cylinder(V(0, 0, 0.16f * l), Axis.Z, 0.42f * l, 0.08f * w, 0.065f * w, 8, CyBlack);
        t.Cylinder(V(0, 0, 0.3f * l), Axis.Z, 0.1f * l, 0.1f * w, 0.1f * w, 8, CyHullDark);
        t.Box(V(0, 0, 0.585f * l), V(0.08f * w, 0.08f * w, 0.006f * l), CyRed);
        t.Box(V(0, 0.105f * h, 0), V(0.12f * w, 0.01f * h, 0.3f * l), CyTeam);
        pivots.Add(V(0.4f * w, 0.56f * h, 0.06f * l));
        return t;
    }

    /// <summary>Megalith: a huge flat crab hull (faceted, red seams, team shell plates) on four spread legs, a front
    /// sensor ridge, torpedo bays and AA dart racks on the flanks, a rear factory hatch; turret = the twin long proton
    /// cannons on a low forward mount (violet-red muzzles).</summary>
    private static MeshBuilder CyFaMegalith(MeshBuilder b, List<Vector3> pivots, float w, float h, float l)
    {
        CyLegSet(b, 2, w, h, l, 0.5f, 0.62f, 0.75f, 0.3f, 0.6f, 0.74f, 0.07f, CyHull, CyHullDark, CyBlack);
        b.Loft(MeshBuilder.Chamfered(1, 1, 0.35f), [new Station(0.38f * h, 0.62f * w, 0.66f * l), new Station(0.56f * h, 0.78f * w, 0.8f * l),
                                                     new Station(0.72f * h, 0.56f * w, 0.6f * l)], Axis.Y, CyHull, CyHullDark);
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
        {
            b.BevelBox(V(sd * 0.24f * w, 0.73f * h, -0.06f * l), V(0.2f * w, 0.05f * h, 0.42f * l), 0.03f * w, CyTeam);
            b.Box(V(sd * 0.395f * w, 0.5f * h, 0), V(0.01f * w, 0.03f * h, 0.5f * l), CyRed);
            b.BevelBox(V(sd * 0.36f * w, 0.46f * h, 0.2f * l), V(0.08f * w, 0.1f * h, 0.16f * l), 0.02f * w, CyHullDark); // torpedo bay
            for (int k = 0; k < 3; k++) // AA dart rack
                b.Cylinder(V(sd * 0.32f * w, 0.74f * h, (-0.28f + k * 0.04f) * l), Axis.Y, 0.08f * h, 0.015f * w, 0.012f * w, 5, CyBlack);
        }
        b.BevelBox(V(0, 0.62f * h, 0.36f * l), V(0.36f * w, 0.12f * h, 0.1f * l), 0.03f * w, CyHullDark);
        b.Box(V(0, 0.64f * h, 0.413f * l), V(0.26f * w, 0.03f * h, 0.006f * l), CyRed);
        b.Box(V(0, 0.5f * h, -0.4f * l), V(0.28f * w, 0.16f * h, 0.02f * l), CyBlack, CyRedDim); // factory hatch
        var t = new MeshBuilder();
        t.BevelBox(V(0, 0, 0), V(0.4f * w, 0.14f * h, 0.24f * l), 0.03f * w, CyHull, CyHullLight);
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
        {
            t.BevelBox(V(sd * 0.12f * w, 0.02f * h, 0.12f * l), V(0.1f * w, 0.12f * h, 0.16f * l), 0.02f * w, CyHullDark);
            t.Cylinder(V(sd * 0.12f * w, 0.02f * h, 0.18f * l), Axis.Z, 0.46f * l, 0.035f * w, 0.028f * w, 8, CyBlack);
            t.Cylinder(V(sd * 0.12f * w, 0.02f * h, 0.5f * l), Axis.Z, 0.05f * l, 0.045f * w, 0.045f * w, 8, CyHullDark);
            t.Box(V(sd * 0.12f * w, 0.02f * h, 0.643f * l), V(0.04f * w, 0.04f * w, 0.005f * l), CyViolet);
        }
        t.Box(V(0, 0.075f * h, 0), V(0.2f * w, 0.01f * h, 0.18f * l), CyTeam);
        pivots.Add(V(0, 0.8f * h, 0.12f * l));
        return t;
    }
}
