using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>
/// (Owner session 2026-12-12) "Nitrous": the blockout of the owner's technical drawings ("Technical specification / 3D
/// volumetric blockout", dimensions in mm): sheet 01 of 03, primary hull & chassis volumes (scale 1:50), and sheet 02 of
/// 03, turret & weapon systems (scale 1:35, with the owner's corrections of its dimensions). Shape <c>nitrous</c>; no
/// blueprint uses it yet, it is seen through <c>--model-swap</c> (UnitModels.Swap.cs). Built in metres at the drawings'
/// numbers, then scaled uniformly to fit the blueprint's footprint (w, l); the height follows the drawings, not
/// Visual.Size.Y. Plain faces (<see cref="MeshBuilder.Plain"/>, the owner's choice: no automatic metal detail layers).
/// Hull (front = +z, the 18° glacis end; belly 0.75 m above the ground as drawn: no running gear yet): the lower hull
/// skirt (11.4 × 5.2 × 0.65, bevelled long edges, the front underside rising at 32°), the central core (4.2 wide, top
/// 1.65 above the belly, the front 4.15 m sloping down at 18° to a narrower prow), two side armour sponsons (9.8 × 0.7,
/// hexagonal section, pointed ends, team colour on the outer face) and the rear engine / power deck (3.2 long,
/// chamfered top 2.1 above the belly).
/// Turret (one weapon, turning about the turntable's axis, <see cref="NitrousTurretZ"/> on the core's flat top): the
/// turntable (Ø 3.6 × 0.35), the main core (a faceted hexagonal prism 4.5 wide, 1.45 high, chamfered front), the rear
/// bustle / capacitor pack (a tapered prism 2.2 long, 3.8 → 3.0 wide, 1.2 → 0.9 high, team colour on its upper sides),
/// the breech block (2.4 × 2.6 × 1.1, out of the core's front), two railgun barrels (6.8 × 0.65 × 0.45, an H section,
/// 1.2 apart centre to centre, the part <c>barrel0</c>), the auxiliary remote turret with its small gun (Ø 1.1 × 0.75,
/// right), the auxiliary cupola (Ø 1.1 × 0.35, left) and the sensor pod (a chamfered box 1.2 × 0.85 × 0.9, a glass lens
/// forward, left rear). Overall turret length 13.0: barrels 6.8 out of the body's front, body 6.2.
/// </summary>
public static partial class UnitModels
{
    /// <summary>Overall length and width of the hull drawing (m): the deck's rear face to the prow, sponson to sponson.</summary>
    public const float NitrousLength = 12.2f, NitrousWidth = 5.4f;
    /// <summary>Drawing heights (m above the ground): belly (ground clearance), core top, deck top.</summary>
    public const float NitrousBelly = 0.75f, NitrousCoreTop = 2.4f, NitrousDeckTop = 2.85f;
    /// <summary>Turret (m): the turning axis on the hull (z), the turret roof above the turntable's bottom, the body's
    /// front and rear and the barrels' muzzles along the turret's own z (0 = the axis).</summary>
    public const float NitrousTurretZ = -0.5f, NitrousTurretTop = 1.8f, NitrousBodyFront = 2.4f, NitrousBodyRear = -3.8f,
        NitrousMuzzle = 9.2f;
    /// <summary>Barrel axis height above the turntable's bottom and half the barrels' centre-to-centre spacing (m).</summary>
    public const float NitrousBarrelY = 1.1f, NitrousBarrelX = 0.6f;

    private static readonly float NitrousGlacis = MathF.Tan(18f * MathF.PI / 180f);
    private static readonly float NitrousUnderside = MathF.Tan(32f * MathF.PI / 180f);

    private static float NitrousScale(float w, float l) => MathF.Min(w / NitrousWidth, l / NitrousLength);

    /// <summary>Hull into <paramref name="b"/>; returns the turret builder (its pivot added to <paramref name="pivots"/>).</summary>
    private static MeshBuilder Nitrous(MeshBuilder b, List<Vector3> pivots, float w, float h, float l)
    {
        float s = NitrousScale(w, l);
        b.Plain = true;
        var keep = b.Transform;
        b.Transform = Matrix4x4.CreateScale(s) * keep;
        NitrousSkirt(b);
        NitrousCore(b);
        foreach (int side in (ReadOnlySpan<int>)[-1, 1]) NitrousSponson(b, side);
        NitrousDeck(b);
        b.Transform = keep;
        var t = new MeshBuilder { Plain = true, Transform = Matrix4x4.CreateScale(s) };
        NitrousTurret(t, s);
        pivots.Add(V(0, NitrousCoreTop * s, NitrousTurretZ * s));
        return t;
    }

    /// <summary>Bounding radius round the model origin with the turret turned any way (the barrels reach farthest).</summary>
    public static float NitrousRadius(float w, float l) =>
        NitrousScale(w, l) * (MathF.Abs(NitrousTurretZ) + MathF.Sqrt(NitrousMuzzle * NitrousMuzzle + 1f) + 0.5f);

    /// <summary>Lower hull skirt bevel: 11.4 × 5.2 × 0.65 from the belly, bevelled long bottom edges; the rear
    /// underside rises at 45°, the front at about 32°, both ends chamfered in plan.</summary>
    private static void NitrousSkirt(MeshBuilder b)
    {
        const float top = NitrousBelly + 0.65f;
        Vector3[] Ring(float z, float hw, float yb, float ys, float hb) =>
            [V(-hw, top, z), V(hw, top, z), V(hw, ys, z), V(hb, yb, z), V(-hb, yb, z), V(-hw, ys, z)];
        float frontBevel = (top - 0.10f - NitrousBelly) / NitrousUnderside; // to a 0.1 m nose
        Vector3[][] rings =
        [
            Ring(-5.8f, 2.4f, NitrousBelly + 0.40f, NitrousBelly + 0.50f, 2.2f),
            Ring(-5.4f, 2.6f, NitrousBelly, NitrousBelly + 0.40f, 2.15f),
            Ring(5.6f - frontBevel, 2.6f, NitrousBelly, NitrousBelly + 0.40f, 2.15f),
            Ring(5.6f, 2.2f, top - 0.10f, top - 0.05f, 2.0f),
        ];
        b.LoftRings(rings, [HullDark, Hull, HullDark, Dark, HullDark, Hull], HullDark);
    }

    /// <summary>Main hull box / central core: 4.2 wide, chamfered top edges, from the rear (z -6.0) flat to the
    /// glacis, which falls at 18° over the front 4.15 m to a 3.0-wide prow 0.1 m high; the prow's underside rises
    /// at 32°.</summary>
    private static void NitrousCore(MeshBuilder b)
    {
        const float rear = -6.0f, tip = NitrousLength / 2, belly = NitrousBelly + 0.05f;
        const float tipTop = 1.05f, tipBottom = 0.95f;
        float glacis = tip - (NitrousCoreTop - tipTop) / NitrousGlacis; // where the 18° slope starts
        float under = tip - (tipBottom - belly) / NitrousUnderside;      // where the 32° underside starts
        float Half(float z) => z <= glacis ? 2.1f : 2.1f - 0.6f * (z - glacis) / (tip - glacis);
        float Top(float z) => z <= glacis ? NitrousCoreTop : NitrousCoreTop - NitrousGlacis * (z - glacis);
        float Bottom(float z) => z <= under ? belly : belly + NitrousUnderside * (z - under);
        Vector3[] Ring(float z)
        {
            float hw = Half(z), yt = Top(z), yb = Bottom(z);
            float ct = MathF.Min(0.30f, 0.45f * (yt - yb)), cb = MathF.Min(0.15f, 0.3f * (yt - yb));
            return
            [
                V(-hw + cb, yb, z), V(hw - cb, yb, z), V(hw, yb + cb, z), V(hw, yt - ct, z),
                V(hw - ct, yt, z), V(-hw + ct, yt, z), V(-hw, yt - ct, z), V(-hw, yb + cb, z),
            ];
        }
        Vector3[][] rings = [Ring(rear), Ring(glacis), Ring(under), Ring(tip)];
        b.LoftRings(rings, [Dark, HullDark, Hull, Hull, HullLight, Hull, Hull, HullDark], Hull);
    }

    /// <summary>Side armour sponson (extruded polygonal prism): 9.8 long (z -4.5..5.3, its tip beside the prow),
    /// 0.7 wide (x 2.0..2.7, its inner face inside the core), a hexagonal section 1.0 high whose top is 0.55 under the
    /// core's (the step of the drawing's isometric view), both ends drawn to a point in plan and elevation (the
    /// elongated hexagon of the side elevation).</summary>
    private static void NitrousSponson(MeshBuilder b, int side)
    {
        const float x0 = 2.0f, y0 = 0.85f, y1 = 1.85f, mid = 0.5f * (y0 + y1);
        Vector3[] Full(float z) =>
        [
            V(side * x0, y0, z), V(side * 2.4f, y0, z), V(side * 2.7f, 1.18f, z),
            V(side * 2.7f, 1.52f, z), V(side * 2.4f, y1, z), V(side * x0, y1, z),
        ];
        Vector3[] End(float z) =>
        [
            V(side * x0, mid - 0.13f, z), V(side * 2.2f, mid - 0.13f, z), V(side * 2.32f, mid - 0.05f, z),
            V(side * 2.32f, mid + 0.05f, z), V(side * 2.2f, mid + 0.13f, z), V(side * x0, mid + 0.13f, z),
        ];
        Vector3[][] rings = [End(-4.5f), Full(-3.8f), Full(4.4f), End(5.3f)];
        b.LoftRings(rings, [Dark, HullDark, Team, Hull, HullLight, HullDark], Hull);
    }

    /// <summary>Rear engine / power deck (chamfered box): 3.2 long at the rear end (z -6.1..-2.9), 4.6 wide (over the
    /// core's edges, between the sponsons' outer faces), its top 0.45 above the core's (2.1 above the belly), the top
    /// edges chamfered all round.</summary>
    private static void NitrousDeck(MeshBuilder b)
    {
        const float zc = -4.5f;
        b.Loft(MeshBuilder.Rect(1, 1),
        [
            new Station(2.1f, 4.6f, 3.2f, 0, zc),
            new Station(NitrousDeckTop - 0.25f, 4.6f, 3.2f, 0, zc),
            new Station(NitrousDeckTop, 3.9f, 2.5f, 0, zc),
        ], Axis.Y, Hull, HullLight);
    }

    /// <summary>The turret (sheet 02) in metres, origin = the turning axis at the turntable's bottom (on the core's top),
    /// +z forward; <paramref name="s"/> = the model scale (the barrels' part pivot and recoil are in model units).</summary>
    private static void NitrousTurret(MeshBuilder t, float s)
    {
        const float ring = 0.35f, chine = 0.65f, top = NitrousTurretTop;
        // Turret base ring / turntable: Ø 3.6 × 0.35.
        t.Cylinder(V(0, 0, 0), Axis.Y, ring, 1.8f, 1.8f, 24, HullDark, Dark);
        // Main turret core: a hexagonal section (the lower facet flares out to the chine 0.65 up, the upper facet slopes
        // in to the roof), 4.5 wide amidships, the front chamfered in plan to 3.0, the rear narrowing into the bustle.
        Vector3[] Core(float z, float hc) =>
        [
            V(-(hc - 0.35f), ring, z), V(hc - 0.35f, ring, z), V(hc, chine, z),
            V(hc - 0.65f, top, z), V(-(hc - 0.65f), top, z), V(-hc, chine, z),
        ];
        t.LoftRings([Core(-1.7f, 1.95f), Core(-1.0f, 2.25f), Core(1.4f, 2.25f), Core(NitrousBodyFront, 1.5f)],
            [Dark, HullDark, Hull, HullLight, Hull, HullDark], Hull);
        // Rear turret bustle / capacitor pack: a tapered prism from inside the core to the body's rear.
        Vector3[] Bustle(float z, float hc, float yb, float ych, float yt) =>
        [
            V(-(hc - 0.3f), yb, z), V(hc - 0.3f, yb, z), V(hc, ych, z),
            V(hc - 0.5f, yt, z), V(-(hc - 0.5f), yt, z), V(-hc, ych, z),
        ];
        t.LoftRings([Bustle(NitrousBodyRear, 1.5f, 0.65f, 0.85f, 1.55f), Bustle(-1.5f, 1.9f, 0.5f, 0.75f, 1.7f)],
            [Dark, HullDark, Team, HullLight, Team, HullDark], Hull);
        // Dual railgun housing / breech block: 2.4 long, 2.6 wide, 1.1 high round the barrels' axis, 0.9 out of the front.
        t.BevelBox(V(0, NitrousBarrelY, 2.1f), V(2.6f, 1.1f, 2.4f), 0.12f, Hull, HullLight);
        // Auxiliary remote turret (right, -x): a cylinder base, an octagonal head and its small gun; 0.75 high.
        t.Cylinder(V(-0.95f, top, -0.3f), Axis.Y, 0.25f, 0.55f, 0.55f, 16, HullDark, Dark);
        t.Cylinder(V(-0.95f, top + 0.25f, -0.3f), Axis.Y, 0.5f, 0.45f, 0.42f, 8, Hull, HullLight);
        t.Cylinder(V(-0.95f, top + 0.5f, 0.05f), Axis.Z, 0.75f, 0.07f, 0.06f, 6, Dark);
        // Auxiliary cupola (left, +x): a plain cylinder Ø 1.1 × 0.35.
        t.Cylinder(V(0.95f, top, -0.3f), Axis.Y, 0.35f, 0.55f, 0.55f, 16, HullDark, HullLight);
        // Sensor pod / optical housing (left rear): a chamfered box on a low plinth, a glass lens forward.
        t.Box(V(0.75f, top + 0.03f, -1.2f), V(0.8f, 0.1f, 0.6f), Dark);
        t.BevelBox(V(0.75f, top + 0.075f + 0.425f, -1.2f), V(1.2f, 0.85f, 0.9f), 0.15f, Hull, HullLight);
        t.Box(V(0.75f, top + 0.5f, -0.74f), V(0.8f, 0.42f, 0.04f), Glass);
        // Dual barrel extrusions (one part: pitch about the breech's front, recoil): 6.8 × 0.65 × 0.45 each, an H section
        // (top and bottom rails, a dark web between), a sleeve 1.2 long at the breech.
        int v0 = t.VertexCount;
        const float zb = NitrousBodyFront + 0.2f, len = NitrousMuzzle - zb, zc = zb + len / 2;
        foreach (int side in (ReadOnlySpan<int>)[-1, 1])
        {
            float x = side * NitrousBarrelX;
            t.Box(V(x, NitrousBarrelY + 0.15f, zc), V(0.65f, 0.15f, len), Hull, HullLight);
            t.Box(V(x, NitrousBarrelY - 0.15f, zc), V(0.65f, 0.15f, len), Hull);
            t.Box(V(x, NitrousBarrelY, zc), V(0.35f, 0.16f, len), Dark);
            t.Box(V(x, NitrousBarrelY, 3.3f + 0.6f), V(0.8f, 0.6f, 1.2f), HullDark, Hull);
        }
        t.Part("barrel0", v0, RigChannel.Pitch, Vector3.Transform(V(0, NitrousBarrelY, 3.3f), t.Transform), 0.5f * s);
    }

    /// <summary>Upload-free build of the Nitrous at a footprint (tests, materials-off scope): the hull and turret
    /// builders and the turret's pivot.</summary>
    public static (MeshBuilder Hull, MeshBuilder Turret, Vector3 Pivot) NitrousBuilders(float w, float h, float l)
    {
        var b = new MeshBuilder();
        var pivots = new List<Vector3>();
        var t = Nitrous(b, pivots, w, h, l);
        return (b, t, pivots[0]);
    }

    /// <summary>Upload-free numbers of a Nitrous builder (tests): vertices, triangles and the bounds.</summary>
    public static (int Verts, int Tris, Vector3 Min, Vector3 Max) NitrousMeshStats(MeshBuilder m)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var p in m.Positions) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
        return (m.VertexCount, m.TriangleCount, min, max);
    }

    /// <summary>Upload-free numbers of the Nitrous hull at a footprint (tests).</summary>
    public static (int Verts, int Tris, Vector3 Min, Vector3 Max) NitrousMeshStats(float w, float h, float l) =>
        NitrousMeshStats(NitrousBuilders(w, h, l).Hull);
}
