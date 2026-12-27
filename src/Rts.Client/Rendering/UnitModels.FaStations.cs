using System.Numerics;
using Rts.Platform;
using Rts.Sim.Experimental;

namespace Rts.Client.Rendering;

/// <summary>
/// (12b-2) Forged Alliance engineering stations and the Novax satellite center: "fa_kennel" / "fa_kennel3" (UEF
/// Kennel T2 / T3), "cy_fa_hive" / "cy_fa_hive2" / "cy_fa_hive3" (Cybran Hive T1-T3), "fa_novax_center" (UEF
/// experimental satellite center) and "fa_novax_satellite" (its orbital satellite). UEF palette of
/// <c>UnitModels.cs</c>, Cybran palette and helpers of <c>UnitModels.Cybran*.cs</c>; dispatched by one <c>case</c> line
/// each in <see cref="Build"/> (the Hives also in <see cref="CybranMeshStats"/>). Station beams and Kennel drones are
/// effects, not part of the meshes.
/// </summary>
public static partial class UnitModels
{
    /// <summary>A straight strut of <paramref name="sides"/> sides and radius r from a to c.</summary>
    private static void FaStrut(MeshBuilder b, Vector3 a, Vector3 c, float r, Colour col, int sides = 4)
    {
        var d = c - a;
        float len = d.Length();
        if (len < 1e-5f) return;
        b.Loft(MeshBuilder.NGon(sides, r, MathF.PI / sides), [new Station(0, 1, 1), new Station(len, 1, 1)], Axis.Z, col, null, AxisFrame(a, d / len));
    }

    // ================================================================ UEF Kennel

    /// <summary>Round drone pad on the Kennel deck: a dark rim, a team ring, a yellow "H" and two corner lights.</summary>
    private static void FaDronePad(MeshBuilder b, float x, float y, float z, float r, float h)
    {
        b.Cylinder(V(x, y, z), Axis.Y, 0.03f * h, r * 1.08f, r, 10, HullDark, Pad);
        b.Cylinder(V(x, y + 0.03f * h, z), Axis.Y, 0.008f * h, r * 0.78f, r * 0.78f, 10, TeamDim);
        b.Box(V(x - 0.28f * r, y + 0.042f * h, z), V(0.1f * r, 0.006f * h, 0.6f * r), GlowY);
        b.Box(V(x + 0.28f * r, y + 0.042f * h, z), V(0.1f * r, 0.006f * h, 0.6f * r), GlowY);
        b.Box(V(x, y + 0.042f * h, z), V(0.5f * r, 0.006f * h, 0.1f * r), GlowY);
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
            b.Box(V(x + sd * 0.92f * r, y + 0.05f * h, z + sd * 0.4f * r), V(0.1f * r, 0.05f * h, 0.1f * r), GlowO);
    }

    /// <summary>The Kennel's drone (drawn by <c>UnitRenderer.Drones.cs</c>, not part of a unit): a small plated pod with a
    /// team stripe on two cross arms carrying four ducted fans, a yellow work emitter under the nose (+Z). World size
    /// (about 0.56 x 0.13 x 0.42, origin at its belly), it rests on a deck pad.</summary>
    public static UnitModel KennelDrone() => new() { Body = new InstancedMesh(KennelDroneMesh().Build()) };

    public static MeshBuilder KennelDroneMesh()
    {
        var b = new MeshBuilder();
        b.BevelBox(V(0, 0.06f, 0), V(0.2f, 0.1f, 0.3f), 0.03f, Hull, HullLight);
        b.Box(V(0, 0.105f, 0), V(0.21f, 0.02f, 0.12f), Team);
        foreach (int sz in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Box(V(0, 0.07f, sz * 0.13f), V(0.4f, 0.025f, 0.035f), HullDark);
            foreach (int sx in (ReadOnlySpan<int>)[-1, 1])
            {
                b.Cylinder(V(sx * 0.2f, 0.035f, sz * 0.13f), Axis.Y, 0.06f, 0.085f, 0.085f, 8, HullDark, Black);
                b.Box(V(sx * 0.2f, 0.098f, sz * 0.13f), V(0.03f, 0.008f, 0.14f), HullLight); // fan blade
            }
        }
        b.Box(V(0, 0.005f, 0.12f), V(0.06f, 0.03f, 0.06f), GlowY);
        return b;
    }

    /// <summary>Kennel: a square plated pad with a hangar tower at the back (dark door with a yellow lintel facing +Z,
    /// team band, control cab, a roof drone pad and a red-lit mast) and round drone pads on the deck, linked to the
    /// tower by a gantry boom. T3: a taller two-block tower with glazed cab, four deck pads and two booms.</summary>
    private static void FaKennel(MeshBuilder b, float w, float h, float l, int tier)
    {
        bool t3 = tier >= 3;
        float y0 = 0.07f * h;
        Foundation(b, w, l, y0, HullDark, 0.03f);
        b.Box(V(0, y0 + 0.006f * h, 0), V(0.9f * w, 0.012f * h, 0.9f * l), Pad);
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1]) // team edge strips along the sides of the deck
            b.Box(V(sd * 0.455f * w, y0 + 0.012f * h, 0), V(0.02f * w, 0.02f * h, 0.86f * l), Team);

        float tw = (t3 ? 0.36f : 0.34f) * w, tl = (t3 ? 0.36f : 0.32f) * l, tz = -0.17f * l;
        float th = (t3 ? 0.42f : 0.5f) * h;
        b.BevelBox(V(0, y0 + th * 0.5f, tz), V(tw, th, tl), 0.04f * w, Hull, HullLight);
        float front = tz + tl * 0.5f;
        b.Box(V(0, y0 + 0.17f * th, front + 0.004f * l), V(0.6f * tw, 0.34f * th, 0.01f * l), Black);
        b.Box(V(0, y0 + 0.37f * th, front + 0.006f * l), V(0.66f * tw, 0.04f * th, 0.012f * l), GlowY);
        b.Box(V(0, y0 + 0.78f * th, tz), V(tw * 1.02f, 0.08f * th, tl * 1.02f), Team);
        float top = y0 + th;
        if (t3)
        {
            // Second, narrower block with a glazed control cab.
            float th2 = 0.26f * h;
            b.BevelBox(V(0, top + th2 * 0.5f, tz), V(0.8f * tw, th2, 0.8f * tl), 0.03f * w, Hull, HullLight);
            b.Box(V(0, top + 0.6f * th2, tz + 0.4f * tl + 0.004f * l), V(0.6f * tw, 0.3f * th2, 0.01f * l), Glass);
            b.Box(V(0, top + 0.86f * th2, tz), V(0.82f * tw, 0.08f * th2, 0.82f * tl), Team);
            top += th2;
        }
        else b.Box(V(0, top - 0.12f * th, front + 0.004f * l), V(0.5f * tw, 0.12f * th, 0.01f * l), Glass);
        b.Frustum(V(0, top, tz), tw * (t3 ? 0.84f : 1.04f), tl * (t3 ? 0.84f : 1.04f), tw * 0.7f, tl * 0.7f, 0.06f * h, HullDark, Pad, null, 0.1f);
        float roof = top + 0.06f * h;
        FaDronePad(b, 0, roof, tz, 0.12f * w, h);
        b.Cylinder(V(0.13f * w, roof, tz - 0.11f * l), Axis.Y, 0.24f * h, 0.012f * w, 0.008f * w, 5, HullLight);
        b.Box(V(0.13f * w, roof + 0.24f * h, tz - 0.11f * l), V(0.028f * w, 0.028f * w, 0.028f * w), GlowR);

        // Deck drone pads (front pair; T3 also a back pair beside the tower), gantry booms from the tower.
        float padR = 0.11f * w, padY = y0 + 0.012f * h;
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
        {
            FaDronePad(b, sd * 0.25f * w, padY, 0.25f * l, padR, h);
            if (t3) FaDronePad(b, sd * 0.33f * w, padY, -0.3f * l, padR, h);
        }
        int booms = t3 ? 2 : 1;
        for (int k = 0; k < booms; k++)
        {
            float sx = booms == 1 ? 0.12f * w : (k == 0 ? -0.14f : 0.14f) * w;
            float by = y0 + 0.88f * th;
            b.Box(V(sx, by, front + 0.2f * l), V(0.05f * w, 0.05f * h, 0.4f * l), HullDark, HullLight);
            b.Box(V(sx, by - 0.06f * h, front + 0.38f * l), V(0.04f * w, 0.1f * h, 0.04f * l), Dark);
            b.Box(V(sx, by - 0.12f * h, front + 0.38f * l), V(0.03f * w, 0.02f * h, 0.03f * l), GlowC);
        }
    }

    // ================================================================ Cybran Hive

    /// <summary>Hive: a low faceted hexagonal body (team plates and red slits on alternate faces) with a central hex
    /// column and red-lit spire; one ring of three angled emitter arms per tier (T1 one, T2 two, T3 three, each ring
    /// turned 60 degrees), every arm ending in a black claw with a red emitter tip.</summary>
    private static MeshBuilder? CyFaHive(MeshBuilder b, float w, float h, float l, int tier)
    {
        float y0 = 0.04f * h;
        CyFoundation(b, w * 0.96f, l * 0.96f, y0, CyHullDark, 0.3f);
        var hex = MeshBuilder.NGon(6, 0.5f, 0);
        float bh = 0.3f * MathF.Min(w, l);
        b.Loft(hex, [new Station(y0, 0.92f * w, 0.92f * l), new Station(y0 + 0.62f * bh, 0.96f * w, 0.96f * l),
                     new Station(y0 + bh, 0.66f * w, 0.66f * l)], Axis.Y, CyHull, CyHullDark);
        float bodyTop = y0 + bh;
        for (int j = 0; j < 6; j++)
        {
            float a = (j + 0.5f) * MathF.PI / 3f;
            var face = RotY(-a + MathF.PI / 2);
            var c = V(MathF.Cos(a) * 0.42f * w, y0 + 0.4f * bh, MathF.Sin(a) * 0.42f * l);
            if (j % 2 == 0) b.Box(V(0, 0, 0), V(0.24f * w, 0.3f * bh, 0.02f * w), CyTeam, null, face * Matrix4x4.CreateTranslation(c));
            else b.Box(V(0, 0, 0), V(0.2f * w, 0.06f * bh, 0.02f * w), CyRed, null, face * Matrix4x4.CreateTranslation(c));
        }

        float top = 0.82f * h;
        b.Loft(hex, [new Station(bodyTop - 0.02f * h, 0.34f * w, 0.34f * l), new Station(top - 0.08f * h, 0.24f * w, 0.24f * l),
                     new Station(top, 0.12f * w, 0.12f * l)], Axis.Y, CyHullDark, CyHull);
        Spike(b, V(0, top - 0.01f * h, 0), V(0, h, 0), 0.05f * w, CyHull, 6);
        b.Box(V(0, top + 0.02f * h, 0), V(0.05f * w, 0.03f * h, 0.05f * w), CyRed);

        float span = top - 0.08f * h - bodyTop;
        for (int k = 0; k < tier; k++)
        {
            float yk = bodyTop + span * (k + 0.45f) / (tier + 0.1f);
            float rc = (0.17f - 0.05f * (k + 0.45f) / (tier + 0.1f)) * w; // column radius at yk
            float reach = (0.46f - 0.05f * k) * w;
            for (int j = 0; j < 3; j++)
            {
                float a = (k * 60f + j * 120f + 30f) * MathF.PI / 180f;
                var dir = V(MathF.Cos(a), 0, MathF.Sin(a));
                var p0 = dir * rc + V(0, yk, 0);
                var p1 = dir * (0.62f * reach) + V(0, yk + 0.1f * h / tier + 0.04f * h, 0);
                var p2 = dir * reach + V(0, yk - 0.02f * h, 0);
                b.BevelBox(p0, V(0.07f * w, 0.07f * w, 0.07f * w), 0.015f * w, CyHull);
                FaStrut(b, p0, p1, 0.028f * w, CyHull);
                b.Box(p1, V(0.06f * w, 0.05f * w, 0.06f * w), CyTeam);
                Spike(b, p1, p2, 0.026f * w, CyBlack);
                b.Box(p2 + V(0, 0.01f * h, 0), V(0.035f * w, 0.035f * w, 0.035f * w), CyRed);
            }
        }
        return null; // no turret mesh
    }

    // ================================================================ Novax center

    /// <summary>Novax center: a wide plated base with an octagonal plinth, four corner buttress blocks (team bands,
    /// yellow lights), a central pedestal carrying the launch pad (its top at <see cref="NovaxCenter.PadHeight"/> of the
    /// height, where the sim builds the satellite; cyan lights round it) held by four clamp arms, a tilted uplink dish
    /// on a pylon at the back left, a tall red-lit mast at the back right and a glazed control block at the front.</summary>
    private static void FaNovaxCenter(MeshBuilder b, float w, float h, float l)
    {
        float y0 = 0.05f * h;
        Foundation(b, w, l, y0, HullDark, 0.02f);
        var oct = MeshBuilder.NGon(8, 0.5f, MathF.PI / 8);
        b.Loft(oct, [new Station(y0, 0.92f * w, 0.92f * l), new Station(y0 + 0.1f * h, 0.88f * w, 0.88f * l),
                     new Station(y0 + 0.15f * h, 0.74f * w, 0.74f * l)], Axis.Y, Hull, HullLight);
        float deck = y0 + 0.15f * h;
        foreach (int sx in (ReadOnlySpan<int>)[-1, 1])
        foreach (int sz in (ReadOnlySpan<int>)[-1, 1])
        {
            var c = V(sx * 0.39f * w, y0, sz * 0.39f * l);
            b.Frustum(c, 0.18f * w, 0.18f * l, 0.13f * w, 0.13f * l, 0.26f * h, HullDark, Hull, null, 0.12f);
            b.Box(c + V(0, 0.18f * h, 0), V(0.155f * w, 0.035f * h, 0.155f * l), Team);
            b.Box(c + V(0, 0.27f * h, 0), V(0.03f * w, 0.02f * h, 0.03f * l), GlowY);
        }
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1]) // team stripes on the plinth faces
        {
            b.Box(V(sd * 0.445f * w, y0 + 0.07f * h, 0), V(0.012f * w, 0.035f * h, 0.3f * l), Team);
            b.Box(V(0, y0 + 0.07f * h, sd * 0.445f * l), V(0.3f * w, 0.035f * h, 0.012f * l), Team);
        }

        // Launch pedestal and pad (the satellite is built on it, then climbs).
        float pad = NovaxCenter.PadHeight * h;
        b.Cylinder(V(0, deck, 0), Axis.Y, pad - deck - 0.05f * h, 0.17f * w, 0.11f * w, 12, Hull, HullDark);
        b.Box(V(0, deck + 0.12f * h, 0), V(0.25f * w, 0.04f * h, 0.25f * l), Team);
        b.Cylinder(V(0, pad - 0.05f * h, 0), Axis.Y, 0.05f * h, 0.2f * w, 0.22f * w, 16, HullLight, Pad);
        for (int j = 0; j < 8; j++)
        {
            float a = j * MathF.PI / 4f;
            b.Box(V(MathF.Cos(a) * 0.2f * w, pad + 0.004f * h, MathF.Sin(a) * 0.2f * l), V(0.025f * w, 0.012f * h, 0.025f * w), GlowC);
        }
        for (int j = 0; j < 4; j++) // clamp arms: deck → elbow beside the pad → claw over its rim
        {
            float a = (j * 90f + 45f) * MathF.PI / 180f;
            var dir = V(MathF.Cos(a), 0, MathF.Sin(a));
            var p0 = dir * 0.27f * w + V(0, deck, 0);
            var p1 = dir * 0.29f * w + V(0, pad + 0.05f * h, 0);
            var p2 = dir * 0.21f * w + V(0, pad + 0.16f * h, 0);
            FaStrut(b, p0, p1, 0.03f * w, Hull);
            b.BevelBox(p1, V(0.07f * w, 0.06f * h, 0.07f * w), 0.012f * w, HullDark, Team);
            FaStrut(b, p1, p2, 0.02f * w, HullLight);
            b.Box(p2, V(0.03f * w, 0.03f * w, 0.03f * w), GlowC);
        }

        // Uplink dish on a pylon (back left), tilted up and back.
        var dishBase = V(-0.24f * w, deck, -0.3f * l);
        b.Cylinder(dishBase, Axis.Y, 0.36f * h, 0.05f * w, 0.035f * w, 8, HullDark, Hull);
        var dishXf = Matrix4x4.CreateRotationX(-0.6f) * Matrix4x4.CreateRotationY(0.5f) * Matrix4x4.CreateTranslation(dishBase + V(0, 0.38f * h, 0));
        b.Cylinder(V(0, 0, 0), Axis.Y, 0.09f * h, 0.03f * w, 0.17f * w, 14, HullLight, Dark, dishXf);
        b.Cylinder(V(0, 0.02f * h, 0), Axis.Y, 0.2f * h, 0.012f * w, 0.006f * w, 5, Hull, null, dishXf);
        b.Box(V(0, 0.22f * h, 0), V(0.025f * w, 0.025f * w, 0.025f * w), GlowC, null, dishXf);

        // Mast (back right): a tapered tower with cross bars and a red beacon at the top of the height.
        var mast = V(0.24f * w, deck, -0.3f * l);
        b.Cylinder(mast, Axis.Y, 0.98f * h - deck, 0.035f * w, 0.012f * w, 6, Hull, HullLight);
        for (int k = 0; k < 3; k++)
            b.Box(mast + V(0, (0.28f + 0.18f * k) * h, 0), V((0.12f - 0.025f * k) * w, 0.015f * h, 0.02f * l), HullDark);
        b.Box(mast + V(0, 0.98f * h - deck, 0), V(0.03f * w, 0.03f * w, 0.03f * w), GlowR);

        // Control block at the front with a glazed band.
        b.BevelBox(V(0, deck + 0.07f * h, 0.3f * l), V(0.3f * w, 0.14f * h, 0.12f * l), 0.02f * w, Hull, HullLight);
        b.Box(V(0, deck + 0.09f * h, 0.36f * l + 0.003f * l), V(0.24f * w, 0.04f * h, 0.006f * l), Glass);
        b.Box(V(0, deck + 0.145f * h, 0.3f * l), V(0.31f * w, 0.012f * h, 0.13f * l), Team);
    }

    // ================================================================ Novax satellite

    /// <summary>Novax satellite (drawn at its orbital height): a compact armoured body (team band, top antenna dish),
    /// two wide dark-blue solar wings on struts along X (frame ribs, yellow tip lights) and a cyan-tipped laser emitter
    /// pointing down under the body. Visual.Size X is the wing span, so the cull and pick radius cover the wings.</summary>
    private static void FaNovaxSatellite(MeshBuilder b, float w, float h, float l)
    {
        float bw = MathF.Min(0.24f * w, 0.55f * l);
        var oct = MeshBuilder.NGon(8, 0.5f, MathF.PI / 8);
        b.Loft(oct, [new Station(0.3f * h, 0.7f * bw, 0.7f * bw), new Station(0.42f * h, bw, bw), new Station(0.8f * h, bw, bw),
                     new Station(0.92f * h, 0.66f * bw, 0.66f * bw)], Axis.Y, Hull, HullLight);
        b.Cylinder(V(0, 0.6f * h, 0), Axis.Y, 0.08f * h, 0.51f * bw, 0.51f * bw, 8, Team, null, null, MathF.PI / 8);
        b.Box(V(0, 0.62f * h, 0.5f * bw), V(0.3f * bw, 0.1f * h, 0.04f * bw), Glass);
        // Antenna dish on top.
        b.Cylinder(V(0, 0.92f * h, 0), Axis.Y, 0.1f * h, 0.04f * bw, 0.04f * bw, 5, HullDark);
        b.Cylinder(V(0, 1.0f * h, 0), Axis.Y, 0.06f * h, 0.06f * bw, 0.3f * bw, 10, HullLight, Dark);
        // Emitter pointing down.
        b.Cylinder(V(0, 0.06f * h, 0), Axis.Y, 0.26f * h, 0.1f * bw, 0.28f * bw, 8, HullDark, Hull);
        b.Cylinder(V(0, 0.0f * h, 0), Axis.Y, 0.07f * h, 0.07f * bw, 0.09f * bw, 8, GlowC);
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
        {
            float x0 = sd * 0.5f * bw, x1 = sd * 0.5f * w;
            b.Cylinder(V(sd < 0 ? x0 - 0.1f * w : x0, 0.6f * h, 0), Axis.X, 0.1f * w, 0.05f * bw, 0.05f * bw, 6, HullDark);
            float px = (x0 + sd * 0.1f * w + x1) * 0.5f, pw = MathF.Abs(x1 - x0) - 0.1f * w;
            b.Box(V(px, 0.6f * h, 0), V(pw, 0.05f * h, 0.92f * l), HullDark);
            b.Box(V(px, 0.63f * h, 0), V(pw * 0.96f, 0.02f * h, 0.84f * l), Glass);
            for (int k = 1; k < 4; k++)
                b.Box(V(x0 + sd * 0.1f * w + sd * pw * k / 4f, 0.645f * h, 0), V(0.012f * w, 0.02f * h, 0.86f * l), HullLight);
            b.Box(V(px, 0.645f * h, 0), V(pw * 0.96f, 0.02f * h, 0.03f * l), HullLight);
            b.Box(V(x1 - sd * 0.02f * w, 0.6f * h, 0.44f * l), V(0.03f * w, 0.08f * h, 0.04f * l), GlowY);
        }
    }
}
