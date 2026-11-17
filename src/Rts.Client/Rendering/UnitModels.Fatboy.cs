using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>
/// (Owner session 2026-11-17, outside the roadmap; second attempt: "futuristic but brutal, dieselpunk, heavy metal,
/// heavy human technology; an original low-detail shape, the detail comes from images and algorithms on the
/// surfaces") The UEF Fatboy as a land dreadnought on four crawlers. Its lines rise from the bow to the stern: a V
/// ram like an icebreaker's prow, low front haunches (armour over the front crawlers, whose fronts reach past them
/// like paws), a waist amidships carrying two massive raked funnels over the forge (the open assembly bay: the unit
/// being built rides at the model origin, on the bay floor, in the furnace glow), and high rear haunches round the
/// stepped citadel that lifts the rear turret over the front one. Two casemate turrets with heavy twin cannons and
/// accelerator collars. The funnel collars carry the shield emitters. The geometry stays plain on purpose: the
/// surface detail comes from the detail textures and the shader.
/// Built in design units for Visual.Size 6 x 4.2 x 8.5 (<see cref="FatboyDesignSize"/>) and scaled to the blueprint's
/// size; the turret mesh is drawn at both pivots. Clearances: inside the sweep circle of each turret's barrels (radius
/// <see cref="FbSweep"/> round its pivot) everything stays below that turret's barrels, so turning turrets never cut
/// through the hull (<see cref="FatboyClearanceViolations"/>).
/// </summary>
public static partial class UnitModels
{
    // Fatboy-only palette (the shared UEF colours are in UnitModels.cs).
    private static readonly Color FbSteel = Mat.M(78, 82, 88);       // armour plate
    private static readonly Color FbSteelTop = Mat.M(94, 98, 104);   // upward faces of the armour
    private static readonly Color FbGraphite = Mat.M(50, 52, 56);      // lower hull, frames
    private static readonly Color FbBlack = Mat.M(27, 28, 31);         // recesses, the bay
    private static readonly Color FbTread = Mat.M(40, 38, 36);         // crawler tracks
    private static readonly Color FbGun = Mat.M(60, 62, 66);           // gun barrels
    private static readonly Color FbHazard = Mat.M(196, 152, 36);      // hazard stripes (painted by the atlas' hazard mask)
    private static readonly Color FbEdge = Mat.M(150, 152, 150);       // worn cutting edges
    private static readonly Color FbBrass = Mat.M(146, 108, 62);       // accelerator collars
    private static readonly Color FbGlowHeat = Mat.G(255, 112, 40);    // the forge, funnel mouths
    private static readonly Color FbGlowWork = Mat.G(255, 206, 120);   // work lights, nanolathe emitters
    private static readonly Color FbGlowCyan = Mat.G(110, 210, 255);   // shield emitters

    // Turret pivots (design units): front turret A on the front deck, rear turret B on the citadel.
    private const float FbAY = 1.8f, FbAZ = 2.3f, FbBY = 2.65f, FbBZ = -2.4f;
    /// <summary>Radius of the barrels' sweep circle round a pivot (muzzle brake corners plus a margin).</summary>
    private const float FbSweep = 2.7f;
    /// <summary>Lowest point of the barrels above the pivot.</summary>
    private const float FbBarrelBottom = 0.16f;
    /// <summary>Top of the front deck.</summary>
    private const float FbDeck = 1.75f;

    /// <summary>Size the Fatboy is designed at; the model is scaled by Visual.Size / this.</summary>
    public static readonly Vector3 FatboyDesignSize = new(6f, 4.2f, 8.5f);
    /// <summary>Nanolathe emitters under the forge's gantry (design units). The build beams of EffectsRenderer.Fatboy.cs
    /// start here.</summary>
    public static readonly Vector3[] FatboyEmitters = [new(0.62f, 1.45f, -0.2f), new(-0.62f, 1.45f, -0.2f), new(0f, 1.45f, -0.2f)];
    /// <summary>Mouths of the two funnels (design units), where EffectsRenderer.Fatboy.cs lets the smoke out.</summary>
    public static readonly Vector3[] FatboyStackTops = [new(2.62f, 4.12f, -0.4f), new(-2.62f, 4.12f, -0.4f)];

    /// <summary>Fatboy: body into <paramref name="b"/>, the twin cannon turret returned (pivots: front, rear).</summary>
    private static MeshBuilder Fatboy(MeshBuilder b, List<Vector3> pivots, float w, float h, float l)
    {
        var scale = Matrix4x4.CreateScale(new Vector3(w, h, l) / FatboyDesignSize);
        b.Transform = scale;
        FbSkins(b);
        FbKeel(b);
        FbProw(b);
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            FbCrawler(b, s, 1.0f, 4.12f, 1.0f);
            FbCrawler(b, s, -4.22f, -1.0f, 1.15f);
            FbHaunch(b, s, front: true);
            FbHaunch(b, s, front: false);
            FbWaist(b, s);
            FbFunnel(b, s);
        }
        FbCitadel(b);
        FbForge(b);
        b.Transform = Matrix4x4.Identity;

        var t = new MeshBuilder { Transform = scale };
        FbSkins(t);
        FbTurret(t);
        t.Transform = Matrix4x4.Identity;
        pivots.Add(Vector3.Transform(V(0, FbAY, FbAZ), scale));
        pivots.Add(Vector3.Transform(V(0, FbBY, FbBZ), scale));
        return t;
    }

    /// <summary>Test hook (nothing uploaded): vertex and triangle counts of the Fatboy body and turret, pivots, lowest
    /// and highest body point.</summary>
    public static (int BodyVerts, int BodyTris, int TurretVerts, int TurretTris, int Pivots, float MinY, float MaxY) FatboyMeshStats(float w = 6f, float h = 4.2f, float l = 8.5f)
    {
        var b = new MeshBuilder();
        var pivots = new List<Vector3>();
        var t = Fatboy(b, pivots, w, h, l);
        var (minY, maxY, _) = b.Bounds();
        return (b.VertexCount, b.TriangleCount, t.VertexCount, t.TriangleCount, pivots.Count, minY, maxY);
    }

    /// <summary>Test hook: the body's vertices (design units) inside a turret's sweep circle and higher than its
    /// barrels, i.e. where a turning turret would cut through the hull. Empty when the clearance rule holds.</summary>
    public static List<Vector3> FatboyClearanceViolations()
    {
        var b = new MeshBuilder();
        var pivots = new List<Vector3>();
        Fatboy(b, pivots, FatboyDesignSize.X, FatboyDesignSize.Y, FatboyDesignSize.Z);
        var bad = new List<Vector3>();
        foreach (var p in b.Positions)
            foreach (var pv in pivots)
                if (Vector2.Distance(new Vector2(p.X, p.Z), new Vector2(pv.X, pv.Z)) < FbSweep && p.Y > pv.Y + FbBarrelBottom)
                    bad.Add(p);
        return bad;
    }

    // ================================================================ helpers

    /// <summary>The palette as materials: each colour gets a layer of the detail atlas (DetailLayers) and a tile size
    /// in world units.</summary>
    private static void FbSkins(MeshBuilder m)
    {
        m.MapSkin(FbSteel, Skin.Of("panels_large", 4.5f));
        m.MapSkin(FbSteelTop, Skin.Of("panels_large", 5f, Deg(90)));
        m.MapSkin(FbGraphite, Skin.Of("octa_panels", 1.6f));
        m.MapSkin(FbTread, Skin.Of("track_links", 1.6f));
        m.MapSkin(FbEdge, Skin.Of("metal_grain", 2f));
        m.MapSkin(Team, Skin.Of("paint_wear", 2.5f));
        m.MapSkin(FbBrass, Skin.Of("brushed_proc", 1.5f));
        m.MapSkin(FbGun, Skin.Of("metal_grain", 2f, Deg(90)));
        m.MapSkin(FbHazard, Skin.Of("hazard", 1.2f, paint: true));
        m.MapSkin(FbBlack, Skin.Of("louvres", 1.2f));
    }

    private static float Deg(float d) => d * MathF.PI / 180f;

    /// <summary>Hexagonal section at z: bottom half-width bw at y0, chine half-width cw at cy, top half-width tw at
    /// ty. Bands: 0 bottom, 1 +x lower, 2 +x upper, 3 top, 4 -x upper, 5 -x lower.</summary>
    private static Vector3[] FbHex(float z, float bw, float y0, float cw, float cy, float tw, float ty, float x = 0) =>
        [V(x - bw, y0, z), V(x + bw, y0, z), V(x + cw, cy, z), V(x + tw, ty, z), V(x - tw, ty, z), V(x - cw, cy, z)];

    /// <summary>Box from a to c, cross-section tx (frame X) by ty (frame Y), frame X = <paramref name="side"/>.</summary>
    private static void FbBar(MeshBuilder m, Vector3 a, Vector3 c, float tx, float ty, Color col, Vector3? side = null)
    {
        var d = Vector3.Normalize(c - a);
        var sd = side ?? (MathF.Abs(d.Y) > 0.95f ? Vector3.UnitX : Vector3.Cross(Vector3.UnitY, d));
        float len = (c - a).Length();
        var x = Vector3.Normalize(sd - d * Vector3.Dot(sd, d));
        var y = Vector3.Cross(d, x);
        var f = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, d.X, d.Y, d.Z, 0, a.X, a.Y, a.Z, 1);
        m.Box(V(0, 0, 0.5f * len), V(tx, ty, len), col, null, f);
    }

    /// <summary>Mirrors x for the -x side (s = -1); faces stay outward (MeshBuilder fixes the winding).</summary>
    private static Matrix4x4 FbSide(int s) => Matrix4x4.CreateScale(s, 1, 1);

    // ================================================================ hull and prow

    /// <summary>The keel between the crawlers, split round the forge, and the front deck block under turret A.</summary>
    private static void FbKeel(MeshBuilder b)
    {
        ReadOnlySpan<Color> keel = [FbBlack, FbGraphite, FbGraphite, FbSteelTop, FbGraphite, FbGraphite];
        b.LoftRings([FbHex(3.3f, 1.3f, 0.45f, 1.62f, 0.85f, 1.55f, FbDeck), FbHex(1.28f, 1.3f, 0.42f, 1.62f, 0.85f, 1.55f, FbDeck)], keel);
        b.LoftRings([FbHex(-1.28f, 1.3f, 0.42f, 1.62f, 0.85f, 1.55f, 1.8f), FbHex(-4.0f, 1.3f, 0.42f, 1.62f, 0.85f, 1.55f, 1.8f),
                     FbHex(-4.3f, 1.2f, 0.7f, 1.55f, 0.95f, 1.5f, 1.8f)], keel);
    }

    /// <summary>
    /// The V prow: a worn cutting edge just above the ground at the bow, two raked faces up to the front deck, a
    /// heavy ridge spine; it sits between the front crawlers, which reach past its shoulders.
    /// </summary>
    private static void FbProw(MeshBuilder b)
    {
        Vector3[] low = [V(-1.75f, 0.3f, 3.35f), V(0, 0.3f, 4.42f), V(1.75f, 0.3f, 3.35f), V(1.75f, 0.3f, 2.7f), V(-1.75f, 0.3f, 2.7f)];
        Vector3[] mid = [V(-1.8f, 0.55f, 3.3f), V(0, 0.55f, 4.32f), V(1.8f, 0.55f, 3.3f), V(1.8f, 0.55f, 2.7f), V(-1.8f, 0.55f, 2.7f)];
        Vector3[] top = [V(-1.6f, FbDeck - 0.01f, 2.85f), V(0, FbDeck - 0.01f, 3.25f), V(1.6f, FbDeck - 0.01f, 2.85f), V(1.6f, FbDeck - 0.01f, 2.5f), V(-1.6f, FbDeck - 0.01f, 2.5f)];
        b.LoftRings([low, mid], [FbHazard, FbHazard, FbGraphite, FbGraphite, FbGraphite], FbBlack, capEnd: false);
        b.LoftRings([mid, top], [FbSteel, FbSteel, FbSteel, FbSteel, FbSteel], FbSteelTop, capStart: false);
        FbBar(b, V(0, 0.62f, 4.3f), V(0, FbDeck + 0.03f, 3.2f), 0.26f, 0.14f, FbGraphite);
    }

    // ================================================================ running gear and armour

    /// <summary>
    /// One crawler (s = +1 the +x side) from z0 to z1, height h: a track block whose loop is chamfered round the idler
    /// and the sprocket; the haunch above hides its top.
    /// </summary>
    private static void FbCrawler(MeshBuilder b, int s, float z0, float z1, float h)
    {
        Vector2[] loop = [V2(z0 + 0.42f, 0f), V2(z1 - 0.42f, 0f), V2(z1, 0.48f * h), V2(z1 - 0.2f, h), V2(z0 + 0.2f, h), V2(z0, 0.48f * h)];
        b.SideSlab(loop, 1.82f, 2.9f, FbTread, null, FbSide(s));
        // Hubs on the outer face, below the haunch.
        float span = z1 - z0;
        foreach (float f in (ReadOnlySpan<float>)[0.18f, 0.82f])
            b.Cylinder(V(2.9f, 0.48f * h, z0 + f * span), Axis.X, 0.06f, 0.3f * h, 0.26f * h, 8, FbGraphite, FbSteel, FbSide(s));
    }

    /// <summary>
    /// Armour haunch over a crawler (s = +1 the +x side): the front one low with a raked nose, the rear one higher and
    /// longer (the lines rise aft). Section: a flat underside, a belt kicked out at the chine, a cheek sloping in to
    /// the top. A team band runs along the rear haunch's belt.
    /// </summary>
    private static void FbHaunch(MeshBuilder b, int s, bool front)
    {
        // (z, underside y, chine y, top outer y, top inner y, squeeze toward the haunch's centre at the raked ends)
        ReadOnlySpan<(float z, float y0, float yc, float yo, float yi, float sq)> st = front
            ? [(3.82f, 0.98f, 1.05f, 1.18f, 1.25f, 0.4f), (3.25f, 0.62f, 0.98f, 1.5f, 1.62f, 0f), (1.15f, 0.6f, 1.0f, 1.56f, 1.7f, 0f), (0.78f, 0.95f, 1.12f, 1.5f, 1.62f, 0.15f)]
            : [(-0.78f, 0.95f, 1.2f, 1.75f, 1.9f, 0.15f), (-1.2f, 0.5f, 1.05f, 1.95f, 2.12f, 0f), (-3.72f, 0.48f, 1.05f, 2.0f, 2.18f, 0f), (-4.3f, 0.75f, 1.12f, 1.8f, 1.95f, 0.18f)];
        const float xi = 1.5f, xb = 2.92f, xc = 3.0f, xo = 2.62f;
        float mid = 0.5f * (xi + xc);
        var rings = new Vector3[st.Length][];
        for (int k = 0; k < st.Length; k++)
        {
            var q = st[k];
            float X(float x) => x + (mid - x) * q.sq;
            rings[k] = [V(X(xi), q.y0, q.z), V(X(xb), q.y0, q.z), V(X(xc), q.yc, q.z), V(X(xo), q.yo, q.z), V(X(xi), q.yi, q.z)];
        }
        b.LoftRings(rings, [FbGraphite, front ? FbSteel : Team, FbSteel, FbSteelTop, FbSteel], FbSteel, FbSide(s));
    }

    /// <summary>The waist amidships (s = +1 the +x side): a sponson between the haunches carrying the funnel, its
    /// side recessed behind the haunches' belts.</summary>
    private static void FbWaist(MeshBuilder b, int s)
    {
        b.LoftRings([FbHex(0.85f, 0.6f, 0.62f, 0.66f, 1.1f, 0.58f, 1.72f, 2.12f), FbHex(-0.85f, 0.6f, 0.62f, 0.66f, 1.1f, 0.58f, 1.72f, 2.12f)],
            [FbGraphite, FbGraphite, FbSteel, FbSteelTop, FbSteel, FbGraphite], FbSteel, FbSide(s));
    }

    // ================================================================ superstructure

    /// <summary>The stepped citadel round turret B: a raked front face over the forge, an octagonal plinth, a raked
    /// stern with the dark exit door and a work-light lintel.</summary>
    private static void FbCitadel(MeshBuilder b)
    {
        ReadOnlySpan<Color> bands = [FbGraphite, FbSteel, FbSteel, FbSteelTop, FbSteel, FbSteel];
        b.LoftRings([
            FbHex(-1.26f, 1.6f, 1.7f, 1.62f, 1.78f, 1.5f, 1.82f),
            FbHex(-1.85f, 1.6f, 1.7f, 1.62f, 2.15f, 1.38f, 2.5f),
            FbHex(-3.7f, 1.6f, 1.7f, 1.62f, 2.15f, 1.38f, 2.5f),
            FbHex(-4.25f, 1.5f, 1.7f, 1.55f, 2.05f, 1.2f, 2.25f),
        ], bands, FbSteel);
        b.Cylinder(V(0, 2.45f, FbBZ), Axis.Y, FbBY - 2.45f, 1.18f, 1.12f, 8, FbGraphite, FbSteelTop);

        b.LoftRings([[V(-0.85f, 0.75f, -4.31f), V(0.85f, 0.75f, -4.31f), V(0.85f, 1.72f, -4.28f), V(-0.85f, 1.72f, -4.28f)],
                     [V(-0.85f, 0.75f, -4.4f), V(0.85f, 0.75f, -4.4f), V(0.85f, 1.72f, -4.37f), V(-0.85f, 1.72f, -4.37f)]], [FbBlack]);
        FbBar(b, V(-0.8f, 1.84f, -4.3f), V(0.8f, 1.84f, -4.3f), 0.07f, 0.07f, FbGlowWork, Vector3.UnitY);
    }

    /// <summary>
    /// A funnel on the waist (s = +1 the +x side): a flared armoured base, then a massive slab-sided stack whose
    /// front face rakes back, a team band, a cyan shield-emitter collar, and a cap whose cut rises aft over a furnace
    /// glow. It stands where neither turret's sweep reaches above the barrels.
    /// </summary>
    private static void FbFunnel(MeshBuilder b, int s)
    {
        const float x = 2.62f;
        // Section: rear face, rear corners chamfered, front face; hw = half width across x.
        Vector3[] Ring(float y, float zf, float zr, float hw) =>
            [V(x - hw, y, zr + 0.12f), V(x - 0.7f * hw, y, zr), V(x + 0.7f * hw, y, zr), V(x + hw, y, zr + 0.12f), V(x + hw, y, zf), V(x - hw, y, zf)];
        var side = FbSide(s);
        b.LoftRings([Ring(FbDeck - 0.04f, 0.72f, -0.78f, 0.6f), Ring(2.25f, 0.55f, -0.78f, 0.42f)], [FbSteel], FbGraphite, side);
        b.LoftRings([Ring(2.25f, 0.55f, -0.78f, 0.36f), Ring(3.45f, 0.05f, -0.8f, 0.34f)], [FbSteel], FbSteel, side, capStart: false, capEnd: false);
        b.LoftRings([Ring(3.45f, 0.05f, -0.8f, 0.34f), Ring(3.62f, -0.02f, -0.8f, 0.34f)], [FbGlowCyan], FbGlowCyan, side, capStart: false, capEnd: false);
        b.LoftRings([Ring(3.62f, -0.02f, -0.8f, 0.35f), Ring(3.86f, -0.12f, -0.82f, 0.36f)], [Team], Team, side, capStart: false, capEnd: false);
        var lo = Ring(3.86f, -0.12f, -0.82f, 0.36f);
        var hi = Ring(3.86f, -0.12f, -0.82f, 0.36f);
        for (int k = 0; k < hi.Length; k++) hi[k].Y = 3.89f + 0.3f * (-0.12f - hi[k].Z) / 0.7f;
        b.LoftRings([lo, hi], [FbGraphite], FbBlack, side);
        var g = Ring(0, -0.2f, -0.72f, 0.28f);
        for (int k = 0; k < g.Length; k++) g[k].Y = 3.86f + 0.3f * (-0.12f - g[k].Z) / 0.7f;
        var g2 = (Vector3[])g.Clone();
        for (int k = 0; k < g2.Length; k++) g2[k].Y += 0.03f;
        b.LoftRings([g, g2], [FbGlowHeat], FbGlowHeat, side);
    }

    /// <summary>The forge (assembly bay): dark walls with a furnace glow along their foot, a floor with an orange
    /// assembly grid (top at 0.22, the built unit stands on it), a gantry across carrying the nanolathe emitters.</summary>
    private static void FbForge(MeshBuilder b)
    {
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Box(V(s * 1.42f, 1.0f, 0), V(0.06f, 1.6f, 2.6f), FbBlack);
            b.Box(V(s * 1.38f, 0.3f, 0), V(0.03f, 0.08f, 2.5f), FbGlowHeat);
        }
        b.Box(V(0, 0.16f, 0), V(2.84f, 0.12f, 2.6f), FbBlack);
        for (int k = -2; k <= 2; k++)
        {
            b.Box(V(k * 0.52f, 0.225f, 0), V(0.035f, 0.012f, 2.45f), FbGlowHeat);
            b.Box(V(0, 0.225f, k * 0.48f), V(2.6f, 0.012f, 0.035f), FbGlowHeat);
        }
        b.Box(V(0, 1.6f, -0.2f), V(2.9f, 0.22f, 0.34f), FbGraphite);
        foreach (var e in FatboyEmitters)
            b.Box(e, V(0.16f, 0.1f, 0.16f), FbGlowWork);
    }

    // ================================================================ turret

    /// <summary>
    /// The casemate turret (drawn at both pivots): a low, wide, faceted house with a wedge front, a thick mantlet,
    /// twin heavy cannons with three brass accelerator collars each and boxy muzzle brakes, a team band on the roof.
    /// </summary>
    private static void FbTurret(MeshBuilder t)
    {
        t.Cylinder(V(0, 0, 0), Axis.Y, 0.1f, 1.08f, 1.05f, 12, FbBlack, FbGraphite);
        Vector3[] Sec(float z, float w, float h) =>
            [V(-0.5f * w, 0.08f, z), V(0.5f * w, 0.08f, z), V(0.54f * w, 0.08f + 0.42f * h, z), V(0.38f * w, 0.08f + h, z), V(-0.38f * w, 0.08f + h, z), V(-0.54f * w, 0.08f + 0.42f * h, z)];
        t.LoftRings([Sec(-1.2f, 1.9f, 0.46f), Sec(-0.8f, 2.25f, 0.62f), Sec(0.45f, 2.2f, 0.62f), Sec(1.0f, 1.3f, 0.36f)],
            [FbGraphite, FbSteel, FbSteel, FbSteelTop, FbSteel, FbSteel], FbSteel);
        t.Box(V(0, 0.705f, -0.3f), V(1.66f, 0.02f, 0.46f), Team);
        t.BevelBox(V(0, 0.33f, 1.0f), V(1.2f, 0.42f, 0.24f), 0.08f, FbGraphite, FbGraphite);
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            float x = s * 0.33f;
            const float y = 0.33f;
            t.Cylinder(V(x, y, 1.0f), Axis.Z, 1.35f, 0.14f, 0.12f, 8, FbGun, FbBlack);
            foreach (float z in (ReadOnlySpan<float>)[1.25f, 1.47f, 1.69f])
                t.Cylinder(V(x, y, z), Axis.Z, 0.12f, 0.19f, 0.19f, 8, FbBrass, FbBrass);
            t.BevelBox(V(x, y, 2.42f), V(0.36f, 0.3f, 0.3f), 0.06f, FbBlack, FbGraphite);
        }
    }
}
