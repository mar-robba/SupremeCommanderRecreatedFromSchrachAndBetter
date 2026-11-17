using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>
/// (Owner session 2026-11-17, outside the roadmap) The UEF Fatboy as an original "land dreadnought" factory: a full-length
/// double-belt track assembly on each side under armoured skirts, a toothed ram blade across the bow, two twin heavy
/// gauss turrets on the centre line (the rear one raised on the factory hall, firing over the front one), an open
/// assembly well amidships (the unit being built rides at the model origin, so its construction hologram shows in the
/// well under the gantry crane and the nanolathe arms), a drive-through bay to the rear ramp, flak mounts and exhaust
/// stacks on the side sponsons and the twin shield emitter pylons at the rear corners.
/// Built in design units for Visual.Size 6 x 4.2 x 8.5 and scaled to the blueprint's size; the turret mesh is drawn at
/// both pivots. Clearances: inside the sweep circle of each turret's barrels (radius <see cref="FbSweep"/> round its
/// pivot) every fitting stays below that turret's barrels, so turning turrets never cut through the hull.
/// </summary>
public static partial class UnitModels
{
    // Fatboy-only palette (the shared UEF colours are in UnitModels.cs).
    private static readonly Color FbSteel = Mat.M(172, 180, 190);   // machined parts: ram rods, rails, hubs
    private static readonly Color FbGun = Mat.M(74, 78, 87);        // barrels
    private static readonly Color FbTread = Mat.M(40, 40, 43);      // track links
    private static readonly Color FbCopper = Mat.M(170, 112, 62);   // accelerator windings
    private static readonly Color FbPlate = Mat.M(132, 138, 147);   // applique armour tiles
    private static readonly Color FbDeck = Mat.M(96, 101, 110);     // decks and walkways
    private static readonly Color FbTeamDark = Mat.T(140);          // team colour on shaded faces
    private static readonly Color FbGlowWork = Mat.G(255, 214, 140); // work lights
    private static readonly Color FbGlowHeat = Mat.G(255, 108, 40);  // exhaust and radiator heat
    private static readonly Color FbGlowGrid = Mat.G(80, 175, 225);  // assembly grid

    // Turret pivots (design units): front turret A on the glacis, rear turret B raised on the factory hall.
    private const float FbAY = 2.12f, FbAZ = 2.55f, FbBY = 2.75f, FbBZ = -2.4f;
    /// <summary>Radius of the barrels' sweep circle round a pivot (muzzle brake tip).</summary>
    private const float FbSweep = 2.9f;
    // Deck heights: sponson decks, hall roof.
    private const float FbDeckY = 2.08f, FbHallY = 2.6f;

    /// <summary>Size the Fatboy is designed at; the model is scaled by Visual.Size / this.</summary>
    public static readonly Vector3 FatboyDesignSize = new(6f, 4.2f, 8.5f);
    /// <summary>Nanolathe emitters of the assembly well (design units): crane head, left arm tip, right arm tip.
    /// The build beams of EffectsRenderer.Fatboy.cs start here.</summary>
    public static readonly Vector3[] FatboyEmitters = [new(0.35f, 1.72f, -0.62f), new(0.5f, 0.85f, 0.35f), new(-0.55f, 1.05f, 0.75f)];
    /// <summary>Mouths of the four exhaust stacks (design units), where EffectsRenderer.Fatboy.cs lets the smoke out.</summary>
    public static readonly Vector3[] FatboyStackTops = [new(2.65f, 3.02f, -0.3f), new(2.65f, 3.02f, -0.9f), new(-2.65f, 3.02f, -0.3f), new(-2.65f, 3.02f, -0.9f)];

    /// <summary>Fatboy: body into <paramref name="b"/>, the twin gauss turret returned (pivots: front, rear).</summary>
    private static MeshBuilder Fatboy(MeshBuilder b, List<Vector3> pivots, float w, float h, float l)
    {
        var scale = Matrix4x4.CreateScale(w / 6f, h / 4.2f, l / 8.5f);
        b.Transform = scale;
        foreach (int s in (ReadOnlySpan<int>)[-1, 1]) FbTrackAssembly(b, s);
        FbHull(b);
        FbWell(b);
        FbBow(b);
        FbStern(b);
        FbDecks(b);
        b.Transform = Matrix4x4.Identity;

        var t = new MeshBuilder { Transform = scale };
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

    // ================================================================ helpers

    /// <summary>Row-vector frame: +Z from a towards c, +X = <paramref name="side"/> made perpendicular, origin a.</summary>
    private static Matrix4x4 FbFrame(Vector3 a, Vector3 c, Vector3 side, out float length)
    {
        var d = c - a;
        length = d.Length();
        var z = d / length;
        var x = Vector3.Normalize(side - z * Vector3.Dot(side, z));
        var y = Vector3.Cross(z, x);
        return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, a.X, a.Y, a.Z, 1);
    }

    private static Matrix4x4 FbFrame(Vector3 a, Vector3 c, out float length)
    {
        var d = Vector3.Normalize(c - a);
        var side = MathF.Abs(d.Y) > 0.95f ? Vector3.UnitX : Vector3.Cross(Vector3.UnitY, d);
        return FbFrame(a, c, side, out length);
    }

    /// <summary>Box from a to c, cross-section tx (frame X) by ty (frame Y).</summary>
    private static void FbBar(MeshBuilder m, Vector3 a, Vector3 c, float tx, float ty, Color col)
    {
        var f = FbFrame(a, c, out float len);
        m.Box(V(0, 0, 0.5f * len), V(tx, ty, len), col, null, f);
    }

    /// <summary>Cylinder from a to c.</summary>
    private static void FbRod(MeshBuilder m, Vector3 a, Vector3 c, float r, int sides, Color col, Color? cap = null)
    {
        var f = FbFrame(a, c, out float len);
        m.Cylinder(V(0, 0, 0), Axis.Z, len, r, r, sides, col, cap, f);
    }

    /// <summary>Hydraulic ram from a to c: dark barrel over the first 55 %, polished rod after it.</summary>
    private static void FbRam(MeshBuilder m, Vector3 a, Vector3 c, float r)
    {
        FbRod(m, a, Vector3.Lerp(a, c, 0.55f), r, 8, HullDark, Dark);
        FbRod(m, Vector3.Lerp(a, c, 0.5f), c, r * 0.55f, 6, FbSteel, Dark);
    }

    private static float Deg(float d) => d * MathF.PI / 180f;

    /// <summary>Sponson cross-section (x, y) relative to its bottom centre, outer face sloping in by 18 degrees.</summary>
    private static Vector2[] FbSponsonProfile(int s) =>
        [V2(-s * 0.68f, 0), V2(s * 0.68f, 0), V2(s * 0.46f, FbDeckY - 1.42f), V2(-s * 0.68f, FbDeckY - 1.42f)];

    // ================================================================ running gear

    /// <summary>(z, y) centre line of a track belt: bottom run, front idler arc, top run, rear sprocket arc.</summary>
    private static readonly Vector2[] FbBeltLoop = BuildFbBeltLoop();

    private static Vector2[] BuildFbBeltLoop()
    {
        var pts = new List<Vector2> { V2(-2.95f, 0.05f), V2(2.95f, 0.05f) };
        foreach (float a in (ReadOnlySpan<float>)[-75, -35, 5, 45, 90]) pts.Add(V2(3.5f + 0.46f * MathF.Cos(Deg(a)), 0.74f + 0.46f * MathF.Sin(Deg(a))));
        foreach (float a in (ReadOnlySpan<float>)[90, 135, 175, 215, 255]) pts.Add(V2(-3.55f + 0.46f * MathF.Cos(Deg(a)), 0.74f + 0.46f * MathF.Sin(Deg(a))));
        return pts.ToArray();
    }

    /// <summary>One track belt between x0 and x1: band segments round the loop, grousers on the arcs and inclines
    /// (the bottom run is on the ground, the top run under the fender).</summary>
    private static void FbBelt(MeshBuilder b, float x0, float x1)
    {
        var loop = FbBeltLoop;
        float cx = 0.5f * (x0 + x1), wdt = x1 - x0;
        for (int i = 0; i < loop.Length; i++)
        {
            var p = loop[i];
            var q = loop[(i + 1) % loop.Length];
            var f = FbFrame(V(cx, p.Y, p.X), V(cx, q.Y, q.X), Vector3.UnitX, out float len);
            b.Box(V(0, 0, 0.5f * len), V(wdt, 0.1f, len + 0.03f), FbTread, null, f);
            if (i == 0 || i == 6) continue;
            int n = i is 1 or 11 ? 2 : 1;
            for (int k = 0; k < n; k++)
                b.Box(V(0, -0.085f, len * (k + 0.5f) / n), V(wdt * 1.02f, 0.07f, 0.11f), Dark, null, f); // frame +Y points into the loop
        }
    }

    /// <summary>Wheel between x0 and x1 (axle along X), hub boss on the outer face (side s).</summary>
    private static void FbWheel(MeshBuilder b, float x0, float x1, float z, float y, float r, int sides, Color rim, int s, bool hub = true)
    {
        b.Cylinder(V(x0, y, z), Axis.X, x1 - x0, r, r, sides, rim, HullDark);
        if (!hub) return;
        float xo = s > 0 ? x1 : x0;
        b.Cylinder(V(xo, y, z), Axis.X, s * 0.05f, 0.45f * r, 0.36f * r, 6, FbSteel, Dark);
    }

    /// <summary>
    /// Track assembly of one side (s = +1 left, -1 right): outer and inner belts, dark track frames inside the loops,
    /// road wheels, idler and sprocket on the outer belt, a fender over both belts and five armoured skirt panels
    /// hanging over the upper half of the outer belt.
    /// </summary>
    private static void FbTrackAssembly(MeshBuilder b, int s)
    {
        float Lo(float a, float c) => MathF.Min(s * a, s * c);
        float Hi(float a, float c) => MathF.Max(s * a, s * c);
        FbBelt(b, Lo(2.30f, 2.92f), Hi(2.30f, 2.92f));
        FbBelt(b, Lo(1.66f, 2.24f), Hi(1.66f, 2.24f));
        Vector2[] frame = [V2(-3.42f, 0.2f), V2(3.38f, 0.2f), V2(3.78f, 0.72f), V2(3.42f, 1.1f), V2(-3.48f, 1.1f), V2(-3.84f, 0.72f)];
        b.SideSlab(frame, Lo(1.70f, 2.88f), Hi(1.70f, 2.88f), Black);

        // Road wheels, idler and drive sprocket on the outer belt; plain ones on the inner belt (seen at the ends).
        foreach (float z in (ReadOnlySpan<float>)[-2.75f, -1.65f, -0.55f, 0.55f, 1.65f, 2.75f])
            FbWheel(b, Lo(2.34f, 2.88f), Hi(2.34f, 2.88f), z, 0.33f, 0.27f, 8, Dark, s);
        FbWheel(b, Lo(2.34f, 2.88f), Hi(2.34f, 2.88f), 3.5f, 0.74f, 0.37f, 12, Dark, s);
        FbWheel(b, Lo(1.70f, 2.20f), Hi(1.70f, 2.20f), 3.5f, 0.74f, 0.36f, 10, Dark, s, false);
        FbWheel(b, Lo(2.34f, 2.88f), Hi(2.34f, 2.88f), -3.55f, 0.74f, 0.36f, 12, HullDark, s);
        FbWheel(b, Lo(1.70f, 2.20f), Hi(1.70f, 2.20f), -3.55f, 0.74f, 0.35f, 10, HullDark, s, false);
        for (int k = 0; k < 6; k++)
        {
            // Sprocket spokes on the outer face.
            float a = k * MathF.Tau / 6f;
            var c = V(s * 2.9f, 0.74f + 0.2f * MathF.Sin(a), -3.55f + 0.2f * MathF.Cos(a));
            FbBar(b, V(s * 2.9f, 0.74f, -3.55f), c, 0.04f, 0.07f, FbSteel);
        }

        // Fender over both belts, sloping down over the idler.
        b.Loft(MeshBuilder.Rect(1, 1), [new Station(-4.06f, 1.36f, 0.1f, s * 2.3f, 1.28f), new Station(-3.62f, 1.36f, 0.12f, s * 2.3f, 1.36f),
            new Station(3.30f, 1.36f, 0.12f, s * 2.3f, 1.36f), new Station(4.0f, 1.36f, 0.1f, s * 2.3f, 1.12f)], Axis.Z, HullDark, Dark);

        // Skirt panels: hung from the sponson edge, kicked out at the bottom, the end panels cut back over the idler
        // and the sprocket; team stripe, dark lower lip, bolts; a dark ledge above them.
        for (int k = 0; k < 5; k++)
        {
            float z0 = -3.28f + k * 1.27f;
            var hang = T(0, -1.42f, 0) * Matrix4x4.CreateRotationZ(s * Deg(7)) * T(s * 2.99f, 1.42f, z0 + 0.6f);
            float lip0 = -0.59f, lip1 = 0.59f;
            if (k == 4) { b.SideSlab([V2(-0.61f, 0.62f), V2(0.24f, 0.62f), V2(0.61f, 0.98f), V2(0.61f, 1.42f), V2(-0.61f, 1.42f)], -0.04f, 0.04f, Hull, HullLight, hang); lip1 = 0.2f; }
            else if (k == 0) { b.SideSlab([V2(-0.61f, 0.98f), V2(-0.24f, 0.62f), V2(0.61f, 0.62f), V2(0.61f, 1.42f), V2(-0.61f, 1.42f)], -0.04f, 0.04f, Hull, HullLight, hang); lip0 = -0.2f; }
            else b.BevelBox(V(0, 1.02f, 0), V(0.08f, 0.8f, 1.22f), 0.025f, Hull, HullLight, hang);
            b.Box(V(s * 0.045f, 1.2f, 0), V(0.012f, 0.1f, 1.1f), Team, null, hang);
            b.Box(V(s * 0.045f, 0.66f, 0.5f * (lip0 + lip1)), V(0.014f, 0.08f, lip1 - lip0), HullDark, null, hang);
            foreach (float dz in (ReadOnlySpan<float>)[-0.45f, 0.45f])
                b.Box(V(s * 0.05f, 1.33f, dz), V(0.02f, 0.05f, 0.05f), FbSteel, null, hang);
        }
        b.Box(V(s * 3.0f, 1.45f, -0.2f), V(0.06f, 0.06f, 7.3f), Dark);
    }

    // ================================================================ hull

    /// <summary>Nose block with the long glacis, side sponsons over the tracks (outer faces sloping in), the rear factory
    /// hall over the drive-through tunnel, well walls and floors, and the two turret barbettes.</summary>
    private static void FbHull(MeshBuilder b)
    {
        var box = MeshBuilder.Chamfered(1, 1, 0.06f);
        // Nose: from the well's front wall, glacis sloping 30 degrees down to the blade.
        b.Loft(box, [new Station(1.45f, 3.24f, 1.57f, 0, 1.165f), new Station(2.35f, 3.24f, 1.57f, 0, 1.165f), new Station(3.95f, 3.0f, 0.5f, 0, 0.8f)], Axis.Z, HullDark, Dark);
        b.Box(V(0, 0.25f, 1.47f), V(3.16f, 0.3f, 0.06f), Dark); // lip down to the well floor

        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            // Sponson over the track assembly: flat deck, long sloped front whose outer corner also cuts back in plan
            // (the outline points forward), chamfered rear.
            float dh = FbDeckY - 1.42f;
            b.Loft(FbSponsonProfile(s), [new Station(-3.98f, 1, 0.8f, s * 2.3f, 1.42f), new Station(-3.76f, 1, 1, s * 2.3f, 1.42f),
                new Station(2.25f, 1, 1, s * 2.3f, 1.42f), new Station(3.1f, 1, 0.665f, s * 2.3f, 1.42f),
                new Station(3.98f, 0.684f, 0.21f / dh, s * 2.085f, 1.42f)], Axis.Z, Hull, HullLight);
            // Well side wall below the sponson (hides the inner belt).
            b.Box(V(s * 1.6f, 0.77f, 0), V(0.08f, 1.3f, 2.9f), Dark);
            // Hall walls either side of the tunnel.
            b.Box(V(s * 1.31f, 0.84f, -2.8f), V(0.62f, 0.92f, 2.7f), HullDark);
        }

        // Factory hall over the tunnel: raised roof deck for turret B, chamfered rear edge.
        b.Loft(box, [new Station(-1.45f, 3.24f, FbHallY - 1.3f, 0, 0.5f * (FbHallY + 1.3f)), new Station(-3.8f, 3.24f, FbHallY - 1.3f, 0, 0.5f * (FbHallY + 1.3f)),
            new Station(-4.15f, 3.2f, 0.95f, 0, 1.775f)], Axis.Z, Hull, HullLight);
        b.Box(V(0, 0.09f, -2.8f), V(2.0f, 0.06f, 2.7f), Dark); // tunnel floor
        b.Box(V(0, 0.122f, -2.8f), V(0.05f, 0.006f, 2.6f), GlowY); // guide line
        b.Box(V(0, 0.15f, 0), V(3.16f, 0.14f, 2.9f), Dark); // well floor (raised: bumps of the ground stay under it)

        // Barbettes: turret A's ring rises out of the glacis, turret B's stands on the hall roof.
        b.Cylinder(V(0, 1.1f, FbAZ), Axis.Y, FbAY - 1.1f, 1.08f, 1.05f, 16, HullDark, Dark);
        b.Cylinder(V(0, FbAY - 0.08f, FbAZ), Axis.Y, 0.03f, 1.07f, 1.07f, 16, Team);
        b.Cylinder(V(0, FbHallY - 0.15f, FbBZ), Axis.Y, FbBY - FbHallY + 0.15f, 1.08f, 1.05f, 16, HullDark, Dark);
        b.Cylinder(V(0, FbBY - 0.08f, FbBZ), Axis.Y, 0.03f, 1.07f, 1.07f, 16, Team);
    }

    // ================================================================ assembly well

    /// <summary>The open well amidships: floor with a glowing assembly grid and hazard borders, wall frames, lights and
    /// conduits, a control window over the tunnel mouth, the gantry crane on rails along the sponson edges, and two
    /// articulated nanolathe arms hung from the side walls.</summary>
    private static void FbWell(MeshBuilder b)
    {
        // Assembly grid: outline + centre cross, hazard bands at the front and rear edges.
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Box(V(s * 1.15f, 0.225f, 0), V(0.04f, 0.01f, 2.3f), FbGlowGrid);
            b.Box(V(0, 0.225f, s * 1.15f), V(2.34f, 0.01f, 0.04f), FbGlowGrid);
            for (int k = 0; k < 8; k++)
                b.Box(V(-1.36f + k * 0.39f, 0.225f, s * 1.36f), V(0.19f, 0.012f, 0.14f), Hazard);
        }
        b.Box(V(0, 0.224f, 0), V(0.03f, 0.008f, 2.3f), FbGlowGrid);
        b.Box(V(0, 0.224f, 0), V(2.3f, 0.008f, 0.03f), FbGlowGrid);

        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            // Wall frames, work lights and conduits on each side wall.
            foreach (float z in (ReadOnlySpan<float>)[-1.1f, 0f, 1.1f])
                b.Box(V(s * 1.53f, 1.06f, z), V(0.07f, 1.9f, 0.12f), HullDark);
            foreach (float z in (ReadOnlySpan<float>)[-0.55f, 0.55f])
                b.Box(V(s * 1.545f, 1.5f, z), V(0.03f, 0.07f, 0.3f), FbGlowWork);
            FbRod(b, V(s * 1.52f, 0.5f, -1.4f), V(s * 1.52f, 0.5f, 1.4f), 0.045f, 6, Dark);
            FbRod(b, V(s * 1.52f, 0.62f, -1.4f), V(s * 1.52f, 0.62f, 1.4f), 0.03f, 6, FbCopper);
            // Crane rails on the sponson edges.
            b.Box(V(s * 1.69f, FbDeckY + 0.035f, 0), V(0.1f, 0.07f, 2.95f), Dark);
        }
        // Lights over the tunnel mouth and on the nose wall; control window over the tunnel.
        b.Box(V(0, 1.24f, -1.44f), V(1.7f, 0.05f, 0.04f), FbGlowWork);
        b.Box(V(0, 1.24f, 1.44f), V(1.7f, 0.05f, 0.04f), FbGlowWork);
        b.Box(V(0, 2.12f, -1.44f), V(2.2f, 0.3f, 0.04f), Glass);
        b.Box(V(0, 2.03f, -1.43f), V(2.0f, 0.04f, 0.04f), GlowC);
        b.Box(V(0, 2.3f, -1.42f), V(2.5f, 0.06f, 0.1f), HullDark);

        // Gantry crane: bridge beam across the well with end trucks, a trolley with a downward nanolathe head.
        float cz = -0.62f, by = 2.3f;
        b.Box(V(0, by, cz), V(3.52f, 0.16f, 0.2f), HullLight);
        b.Box(V(0, by + 0.1f, cz), V(3.3f, 0.04f, 0.12f), Hazard);
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
            b.BevelBox(V(s * 1.69f, FbDeckY + 0.14f, cz), V(0.2f, 0.18f, 0.5f), 0.03f, HullDark, Dark);
        b.Box(V(0.35f, by - 0.12f, cz), V(0.42f, 0.14f, 0.34f), Dark);
        b.Cylinder(V(0.35f, by - 0.19f, cz), Axis.Y, -0.32f, 0.07f, 0.04f, 6, HullDark);
        b.Cylinder(V(0.35f, by - 0.51f, cz), Axis.Y, -0.07f, 0.06f, 0.02f, 6, GlowY);

        // Two nanolathe arms hung from the side walls under the deck edge, leaning into the well (different poses).
        FbNanoArm(b, 1, 0.7f, FatboyEmitters[1]);
        FbNanoArm(b, -1, 0.35f, FatboyEmitters[2]);
    }

    /// <summary>Nanolathe arm on side s at z: shoulder block on the well wall, upper arm with a ram, elbow, forearm,
    /// emitter head pointing at <paramref name="tip"/>. Stays below turret A's barrels.</summary>
    private static void FbNanoArm(MeshBuilder b, int s, float z, Vector3 tip)
    {
        var shoulder = V(s * 1.48f, 1.82f, z);
        var elbow = V(s * 1.05f, 2.02f, z + 0.08f * s);
        b.BevelBox(V(s * 1.5f, 1.8f, z), V(0.14f, 0.26f, 0.3f), 0.03f, HullDark, Dark);
        FbBar(b, shoulder, elbow, 0.12f, 0.13f, HullLight);
        FbRam(b, V(s * 1.5f, 1.62f, z + 0.1f), Vector3.Lerp(shoulder, elbow, 0.75f) + V(0, 0, 0.1f), 0.035f);
        b.Sphere(elbow, V(0.085f, 0.085f, 0.085f), 3, 6, Dark);
        var wrist = Vector3.Lerp(elbow, tip, 0.78f);
        FbBar(b, elbow, wrist, 0.1f, 0.1f, Hull);
        b.Box(Vector3.Lerp(elbow, wrist, 0.45f), V(0.12f, 0.12f, 0.12f), Hazard);
        FbRod(b, wrist, Vector3.Lerp(elbow, tip, 0.9f), 0.06f, 6, Dark);
        FbRod(b, Vector3.Lerp(elbow, tip, 0.9f), tip, 0.04f, 6, GlowY, GlowY);
    }

    // ================================================================ bow

    /// <summary>Two-facet ram blade (shallow V) with a central prow, steel ribs, cutting edge and teeth, lift rams;
    /// applique tiles on the glacis; Gatling riot guns in ball mounts and headlights in the sponson fronts.</summary>
    private static void FbBow(MeshBuilder b)
    {
        // Blade facets, lofted along X and sheared back towards the outer ends: lower facet near vertical, upper raked.
        Vector2[] lower = [V2(0.06f, 0.08f), V2(-0.08f, 0.08f), V2(-0.11f, 0.46f), V2(0.03f, 0.46f)];
        Vector2[] upper = [V2(0.03f, 0.46f), V2(-0.11f, 0.46f), V2(-0.26f, 0.84f), V2(-0.14f, 0.84f)];
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Loft(lower, [new Station(0, 1, 1, 4.26f, 0), new Station(s * 2.98f, 1, 1, 4.1f, 0)], Axis.X, FbGun, Dark);
            b.Loft(upper, [new Station(0, 1, 1, 4.26f, 0), new Station(s * 2.98f, 1, 1, 4.1f, 0)], Axis.X, HullDark, Dark);
            // Cutting edge and top lip.
            FbBar(b, V(0, 0.11f, 4.33f), V(s * 2.98f, 0.11f, 4.17f), 0.06f, 0.07f, FbSteel);
            FbRod(b, V(0, 0.86f, 4.13f), V(s * 2.98f, 0.86f, 3.97f), 0.055f, 8, HullDark, Dark);
            // Steel ribs on the face, following both facets; hazard bands at the outer corners.
            for (int k = 0; k < 4; k++)
            {
                float x = s * (0.55f + k * 0.62f), dz = -0.16f * MathF.Abs(x) / 2.98f;
                FbBar(b, V(x, 0.12f, 4.33f + dz), V(x, 0.46f, 4.3f + dz), 0.07f, 0.04f, FbSteel);
                FbBar(b, V(x, 0.46f, 4.3f + dz), V(x, 0.82f, 4.13f + dz), 0.07f, 0.04f, FbSteel);
            }
            foreach (int k in (ReadOnlySpan<int>)[0, 1])
                FbBar(b, V(s * (2.62f + k * 0.2f), 0.5f, 4.29f - 0.15f), V(s * (2.62f + k * 0.2f), 0.8f, 4.14f - 0.15f), 0.1f, 0.03f, k == 0 ? Hazard : Black);
            // Lift rams from the glacis to the back of the blade.
            FbRam(b, V(s * 1.25f, 1.36f, 3.4f), V(s * 1.25f, 0.8f, 4.03f), 0.07f);
            b.Box(V(s * 1.25f, 0.77f, 4.04f), V(0.16f, 0.12f, 0.12f), Dark);
        }
        // Central prow: a four-sided spike from the blade face.
        b.Loft(MeshBuilder.Rect(1, 1), [new Station(4.2f, 0.5f, 0.48f, 0, 0.45f), new Station(4.62f, 0.04f, 0.06f, 0, 0.4f)], Axis.Z, FbSteel, Dark);
        // Teeth along the cutting edge.
        for (int k = -7; k <= 7; k++)
        {
            float x = k * 0.4f;
            float edge = 4.33f - 0.16f * MathF.Abs(x) / 2.98f;
            b.Loft(MeshBuilder.Rect(1, 1), [new Station(edge - 0.06f, 0.15f, 0.14f, x, 0.12f), new Station(edge + 0.2f, 0.03f, 0.03f, x, 0.07f)], Axis.Z, FbSteel, Dark);
        }

        // Applique tiles on the lower glacis, beside the barbette and between the rams.
        var glacis = FbFrame(V(0, 1.95f, 2.35f), V(0, 1.05f, 3.95f), Vector3.UnitX, out _);
        for (int col = 0; col < 7; col++)
        {
            float x = -1.38f + col * 0.46f;
            if (MathF.Abs(MathF.Abs(x) - 1.25f) < 0.14f) continue;
            float s0 = MathF.Abs(x) > 1.0f ? 0.25f : 1.22f; // under the barbette only the lower row
            for (float sl = s0; sl < 1.75f; sl += 0.38f)
                b.Box(V(x, 0.035f, sl), V(0.4f, 0.06f, 0.33f), Hull, null, glacis);
        }

        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            // Riot gun: ball mount bulging from the sloped sponson front, six-barrel rotary gun.
            var ball = V(s * 2.3f, 1.7f, 3.55f);
            b.Sphere(ball, V(0.25f, 0.25f, 0.25f), 5, 8, HullDark);
            b.Cylinder(ball + V(0, 0, 0.17f), Axis.Z, 0.16f, 0.12f, 0.11f, 8, Dark);
            for (int k = 0; k < 6; k++)
            {
                float a = k * MathF.Tau / 6f;
                b.Cylinder(ball + V(0.065f * MathF.Cos(a), 0.065f * MathF.Sin(a), 0.26f), Axis.Z, 0.5f, 0.022f, 0.022f, 5, FbGun, Black);
            }
            b.Cylinder(ball + V(0, 0, 0.52f), Axis.Z, 0.04f, 0.1f, 0.1f, 8, Dark);
            b.Cylinder(ball + V(0, 0, 0.72f), Axis.Z, 0.04f, 0.095f, 0.095f, 8, Dark);
            // Headlights in the sponson front.
            foreach (float x in (ReadOnlySpan<float>)[2.44f, 1.84f])
            {
                b.Box(V(s * x, 1.52f, 3.99f), V(0.2f, 0.08f, 0.03f), GlowW);
                b.Box(V(s * x, 1.58f, 3.99f), V(0.24f, 0.03f, 0.07f), Dark);
            }
        }
    }

    // ================================================================ stern

    /// <summary>Rear bay frame with hazard posts and the lowered ramp, radiator grille, tail lights, flak mounts and
    /// exhaust stacks on the sponsons, the shield emitter pylons at the rear corners.</summary>
    private static void FbStern(MeshBuilder b)
    {
        // Bay frame: posts with hazard bands, lintel with work lights.
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Box(V(s * 1.07f, 0.74f, -4.2f), V(0.16f, 1.26f, 0.14f), HullDark);
            for (int k = 0; k < 4; k++)
                b.Box(V(s * 1.07f, 0.28f + k * 0.28f, -4.275f), V(0.165f, 0.13f, 0.01f), Hazard);
            b.Box(V(s * 0.6f, 1.25f, -4.27f), V(0.3f, 0.05f, 0.03f), FbGlowWork);
        }
        b.Box(V(0, 1.38f, -4.22f), V(2.36f, 0.18f, 0.18f), HullDark);
        // Roll-up door, half raised: slats and a hazard edge.
        for (int k = 0; k < 4; k++) b.Box(V(0, 0.93f + k * 0.1f, -4.12f - 0.012f * (k & 1)), V(1.98f, 0.095f, 0.05f), (k & 1) == 0 ? Hull : HullDark);
        b.Box(V(0, 0.86f, -4.13f), V(1.98f, 0.05f, 0.06f), Hazard);

        // Ramp hinged at the bay sill, down to the ground; ridges, hazard rails, guide strip.
        var ramp = FbFrame(V(0, 0.1f, -4.18f), V(0, 0.02f, -4.92f), -Vector3.UnitX, out float rl); // frame +Y up
        b.Box(V(0, 0, 0.5f * rl), V(1.84f, 0.06f, rl), HullDark, null, ramp);
        for (int k = 0; k < 3; k++) b.Box(V(0, 0.04f, 0.15f + k * 0.2f), V(1.7f, 0.025f, 0.04f), Dark, null, ramp);
        foreach (int s in (ReadOnlySpan<int>)[-1, 1]) b.Box(V(s * 0.88f, 0.05f, 0.5f * rl), V(0.07f, 0.06f, rl), Hazard, null, ramp);
        b.Box(V(0, 0.035f, 0.5f * rl), V(0.05f, 0.02f, rl * 0.9f), GlowY, null, ramp);

        // Radiator grille in the hall's rear face, with heat glowing behind the slats.
        b.Box(V(0, 1.82f, -4.155f), V(1.5f, 0.52f, 0.02f), FbGlowHeat);
        for (int k = 0; k < 5; k++) b.Box(V(0, 1.6f + k * 0.11f, -4.17f), V(1.56f, 0.05f, 0.04f), Dark);

        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            // Tail lights in the sponson rear faces.
            b.Box(V(s * 2.5f, 1.75f, -3.99f), V(0.3f, 0.07f, 0.03f), GlowR);
            b.Box(V(s * 2.08f, 1.75f, -3.99f), V(0.14f, 0.07f, 0.03f), GlowO);

            FbFlak(b, s, V(s * 2.38f, FbDeckY, -2.45f));
            foreach (float z in (ReadOnlySpan<float>)[-0.3f, -0.9f]) FbStack(b, s, z);
            FbShieldPylon(b, s);
        }
    }

    /// <summary>Quad flak mount on a sponson deck: ring, housing, ammo drums, four barrels pitched up 55 degrees.</summary>
    private static void FbFlak(MeshBuilder b, int s, Vector3 at)
    {
        b.Cylinder(at, Axis.Y, 0.08f, 0.26f, 0.24f, 10, Dark);
        b.BevelBox(at + V(0, 0.2f, 0), V(0.38f, 0.22f, 0.36f), 0.05f, HullLight, Hull);
        b.Box(at + V(0, 0.315f, -0.04f), V(0.2f, 0.01f, 0.2f), Team);
        foreach (int k in (ReadOnlySpan<int>)[-1, 1])
            b.Cylinder(at + V(k * 0.2f, 0.2f, 0), Axis.X, k * 0.1f, 0.09f, 0.09f, 8, Dark, HullDark);
        var pitch = PitchUp(Deg(55)) * T(at.X, at.Y + 0.24f, at.Z + 0.1f);
        foreach (int i in (ReadOnlySpan<int>)[-1, 1])
        foreach (int j in (ReadOnlySpan<int>)[-1, 1])
            b.Cylinder(V(i * 0.06f, j * 0.05f, 0), Axis.Z, 0.42f, 0.025f, 0.022f, 5, FbGun, Black, pitch);
        b.Box(V(0, 0, 0.3f), V(0.2f, 0.04f, 0.03f), Dark, null, pitch);
        b.Box(at + V(-s * 0.16f, 0.36f, 0.05f), V(0.06f, 0.06f, 0.08f), GlowC);
    }

    /// <summary>Exhaust stack on the outer sponson edge: base, stack leaning out, glowing mouth, heat shield.</summary>
    private static void FbStack(MeshBuilder b, int s, float z)
    {
        b.Box(V(s * 2.5f, FbDeckY + 0.04f, z), V(0.34f, 0.1f, 0.34f), Dark);
        var foot = V(s * 2.5f, FbDeckY + 0.05f, z);
        var top = V(s * 2.64f, 2.98f, z);
        FbRod(b, foot, top, 0.13f, 8, HullDark, FbGlowHeat);
        FbRod(b, Vector3.Lerp(foot, top, 0.9f), Vector3.Lerp(foot, top, 1.02f), 0.155f, 8, Dark, FbGlowHeat);
        var shield = FbFrame(V(s * 2.68f, 2.3f, z), V(s * 2.77f, 2.82f, z), V(0, 0, 1), out float sl);
        b.Box(V(0, 0, 0.5f * sl), V(0.3f, 0.03f, sl), Hull, null, shield);
        for (int k = 0; k < 3; k++) b.Box(V(0, s * 0.012f, 0.1f + k * 0.14f), V(0.2f, 0.02f, 0.05f), Black, null, shield);
    }

    /// <summary>Shield emitter pylon at a rear corner (outside turret B's sweep): base, column leaning out with a
    /// team band, emitter crown with three prongs round a glowing orb, feed cable.</summary>
    private static void FbShieldPylon(MeshBuilder b, int s)
    {
        float x = s * 2.62f, z = -3.62f;
        b.BevelBox(V(x, FbDeckY + 0.1f, z), V(0.5f, 0.22f, 0.6f), 0.06f, HullDark, Hull);
        var lean = Matrix4x4.CreateRotationZ(-s * Deg(6)) * T(x, FbDeckY + 0.2f, z);
        b.Frustum(V(0, 0, 0), 0.36f, 0.36f, 0.2f, 0.2f, 1.25f, Hull, HullLight, lean, 0.25f);
        b.Frustum(V(0, 0.5f, 0), 0.32f, 0.32f, 0.3f, 0.3f, 0.12f, Team, null, lean, 0.25f);
        b.Cylinder(V(0, 1.2f, 0), Axis.Y, 0.09f, 0.17f, 0.15f, 8, Dark, null, lean);
        b.Sphere(V(0, 1.46f, 0), V(0.12f, 0.12f, 0.12f), 4, 8, GlowC, lean);
        for (int k = 0; k < 3; k++)
        {
            float a = k * MathF.Tau / 3f + 0.5f;
            var root = V(0.12f * MathF.Cos(a), 1.26f, 0.12f * MathF.Sin(a));
            var tipP = V(0.21f * MathF.Cos(a), 1.66f, 0.21f * MathF.Sin(a));
            FbRod(b, Vector3.Transform(root, lean), Vector3.Transform(tipP, lean), 0.025f, 5, HullLight, GlowC);
        }
        FbRod(b, V(x - s * 0.2f, FbDeckY + 0.2f, z + 0.22f), V(x - s * 0.02f, 3.3f, z + 0.06f), 0.03f, 5, Dark);
    }

    // ================================================================ decks

    /// <summary>Deck furniture: team stripes, seams, hatches and vents on the sponson decks, storage bins on the
    /// sloped flanks, handrails along the well, the hall roof walkways, a sensor mast and an antenna.</summary>
    private static void FbDecks(MeshBuilder b)
    {
        float flank = Deg(18.4f);
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            // Team stripe along the outer deck edge, seams across the deck.
            b.Box(V(s * 2.66f, FbDeckY + 0.006f, -0.75f), V(0.16f, 0.012f, 6.0f), Team);
            foreach (float z in (ReadOnlySpan<float>)[2.2f, 1.45f, -1.45f])
                b.Box(V(s * 2.2f, FbDeckY + 0.004f, z), V(1.1f, 0.01f, 0.03f), Dark);
            // Chevron pair beside the well's front corner.
            foreach (float dz in (ReadOnlySpan<float>)[0.12f, -0.12f])
                b.Box(V(s * 2.2f, FbDeckY + 0.008f, 1.22f + dz), V(0.6f, 0.01f, 0.09f), FbTeamDark);
            // Engine vents beside the well.
            b.Box(V(s * 2.15f, FbDeckY + 0.01f, 0.55f), V(0.62f, 0.02f, 0.8f), Black);
            for (int k = 0; k < 5; k++) b.Box(V(s * 2.15f, FbDeckY + 0.03f, 0.22f + k * 0.165f), V(0.6f, 0.025f, 0.06f), HullDark);
            // Rear deck hatch.
            b.Cylinder(V(s * 1.95f, FbDeckY, -1.85f), Axis.Y, 0.04f, 0.2f, 0.19f, 8, HullDark, HullLight);
            // Handrail along the well edge (posts + rail), below turret A's barrels.
            foreach (float z in (ReadOnlySpan<float>)[-1.3f, -0.4f, 0.5f, 1.3f])
                b.Box(V(s * 1.86f, FbDeckY + 0.07f, z), V(0.03f, 0.14f, 0.03f), Dark);
            b.Box(V(s * 1.86f, FbDeckY + 0.14f, 0), V(0.035f, 0.03f, 2.66f), Hazard);
            // Storage bins and an armour panel on the sloped flank.
            var tilt = Matrix4x4.CreateRotationZ(s * flank);
            foreach (float z in (ReadOnlySpan<float>)[1.35f, 0.25f, -2.6f])
            {
                var at = tilt * T(s * 2.92f, 1.76f, z);
                b.BevelBox(V(0, 0, 0), V(0.14f, 0.34f, 0.86f), 0.03f, HullDark, Dark, at);
                foreach (float dz in (ReadOnlySpan<float>)[-0.25f, 0.25f]) b.Box(V(s * 0.075f, 0.06f, dz), V(0.02f, 0.08f, 0.05f), FbSteel, null, at);
            }
            b.Box(V(0, 0, 0), V(0.05f, 0.4f, 0.9f), FbPlate, null, tilt * T(s * 2.89f, 1.74f, -1.2f));
        }
        // Breakwater: a V of raked plates on the glacis in front of turret A's barbette.
        var glacis = FbFrame(V(0, 1.95f, 2.35f), V(0, 1.05f, 3.95f), Vector3.UnitX, out _);
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            var arm = Matrix4x4.CreateRotationY(s * Deg(52)) * PitchUp(Deg(-12)) * T(0, 0.17f, 1.42f) * glacis;
            b.BevelBox(V(0, 0, -0.42f), V(0.07f, 0.3f, 0.84f), 0.02f, HullLight, Hull, arm);
        }
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            // Ladder at the rear corner of the sponson: rails and rungs.
            foreach (float dz in (ReadOnlySpan<float>)[-0.13f, 0.13f])
                b.Box(V(s * 3.03f, 1.62f, -3.4f + dz), V(0.03f, 0.9f, 0.03f), Dark);
            for (int k = 0; k < 5; k++) b.Box(V(s * 3.03f, 1.26f + k * 0.17f, -3.4f), V(0.03f, 0.025f, 0.26f), FbSteel);
            // Coolant pipes along the hall flank; ammo chute to the flak mount.
            FbRod(b, V(s * 1.64f, 2.18f, -1.5f), V(s * 1.64f, 2.18f, -4.1f), 0.035f, 6, FbCopper);
            FbRod(b, V(s * 1.645f, 2.26f, -1.5f), V(s * 1.645f, 2.26f, -4.1f), 0.03f, 6, Dark);
            FbBar(b, V(s * 1.75f, FbDeckY + 0.03f, -2.45f), V(s * 2.18f, FbDeckY + 0.2f, -2.45f), 0.12f, 0.07f, Dark);
            // Raised armour panels on the front and rear sponson decks.
            b.BevelBox(V(s * 2.1f, FbDeckY + 0.04f, -3.05f), V(0.5f, 0.08f, 0.4f), 0.03f, FbPlate, HullLight);
            b.BevelBox(V(s * 2.25f, FbDeckY + 0.045f, 1.85f), V(0.66f, 0.09f, 0.6f), 0.035f, FbPlate, HullLight);
            b.Box(V(s * 2.25f, FbDeckY + 0.095f, 1.85f), V(0.3f, 0.01f, 0.3f), FbTeamDark);
        }
        // Hall roof: walkways either side of turret B, armour lips on the edges, team band on the rear edge.
        b.Box(V(0, FbHallY + 0.006f, -3.95f), V(2.4f, 0.012f, 0.16f), Team);
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Box(V(s * 1.38f, FbHallY + 0.005f, -2.4f), V(0.36f, 0.01f, 1.9f), FbDeck);
            b.BevelBox(V(s * 1.56f, FbHallY + 0.05f, -2.62f), V(0.1f, 0.1f, 2.3f), 0.03f, HullDark, Dark);
            // Hall flank above the sponson deck: louvres and a lit door.
            for (int k = 0; k < 4; k++) b.Box(V(s * 1.625f, 2.3f + k * 0.07f, -3.15f), V(0.02f, 0.035f, 0.8f), Dark);
            b.Box(V(s * 1.625f, 2.3f, -2.0f), V(0.02f, 0.38f, 0.32f), HullDark);
            b.Box(V(s * 1.63f, 2.52f, -2.0f), V(0.02f, 0.04f, 0.2f), FbGlowWork);
            // Spare track links on the sloped sponson front.
            var front = FbFrame(V(s * 2.3f, FbDeckY, 2.25f), V(s * 2.3f, 1.63f, 3.98f), Vector3.UnitX, out _);
            for (int r = 0; r < 2; r++)
            for (int c = 0; c < 3; c++)
                b.Box(V((c - 1) * 0.3f + s * 0.05f, 0.03f, 0.35f + r * 0.2f), V(0.26f, 0.05f, 0.15f), FbTread, null, front);
            // Running lights along the outer deck edge, navigation lights at the blade corners.
            foreach (float z in (ReadOnlySpan<float>)[2.0f, 0.3f, -1.4f, -3.1f])
                b.Box(V(s * 2.78f, FbDeckY - 0.02f, z), V(0.03f, 0.04f, 0.1f), GlowC);
            b.Box(V(s * 2.9f, 0.9f, 4.02f), V(0.08f, 0.06f, 0.06f), s > 0 ? GlowR : GlowG);
        }
        // Sensor mast with a radar bar (right rear) and a whip antenna (left rear), outside turret B's sweep.
        b.Cylinder(V(-2.86f, FbDeckY, -3.05f), Axis.Y, 1.15f, 0.06f, 0.045f, 6, HullDark);
        b.Box(V(-2.86f, FbDeckY + 1.15f, -3.05f), V(0.1f, 0.06f, 0.46f), HullLight);
        b.Box(V(-2.86f, FbDeckY + 1.21f, -3.05f), V(0.06f, 0.05f, 0.06f), GlowR);
        b.Cylinder(V(2.88f, FbDeckY, -3.0f), Axis.Y, 2.05f, 0.025f, 0.012f, 4, Dark);
    }

    // ================================================================ turret

    /// <summary>
    /// Twin heavy gauss turret (origin = pivot on the barbette ring, +Z forward): faceted arrowhead gun house (the
    /// barrels' sleeves come out of its raked cheeks), two accelerator barrels with copper-and-cyan coil packs, rails
    /// and box muzzle brakes, a rangefinder bar across the roof, cupola, bustle vents and smoke launchers.
    /// </summary>
    private static void FbTurret(MeshBuilder t)
    {
        t.Cylinder(V(0, 0, 0), Axis.Y, 0.08f, 1.04f, 1.02f, 16, Dark, HullDark);
        // Gun house: undercut sides with a hard crease, raked roof edges, arrowhead front.
        Vector2[] house = [V2(-0.42f, 0), V2(0.42f, 0), V2(0.5f, 0.42f), V2(0.36f, 1f), V2(-0.36f, 1f), V2(-0.5f, 0.42f)];
        t.Loft(house, [new Station(-1.32f, 1.8f, 0.66f, 0, 0.08f), new Station(-1.02f, 2.15f, 0.88f, 0, 0.08f),
            new Station(0.3f, 2.25f, 0.88f, 0, 0.08f), new Station(1.32f, 0.5f, 0.42f, 0, 0.08f)], Axis.Z, Hull, HullLight);
        t.Box(V(0, 0.965f, -0.36f), V(1.12f, 0.012f, 1.24f), FbDeck);
        // Gun shield: a raked armour plate across the arrow tip, the sleeves come through it.
        t.Loft(MeshBuilder.Chamfered(1, 1, 0.12f), [new Station(1.02f, 1.36f, 0.5f, 0, 0.5f), new Station(1.2f, 1.3f, 0.44f, 0, 0.49f)], Axis.Z, HullDark, Hull, PitchUp(Deg(14)) * T(0, -0.25f, 0.1f));
        // Targeting sensor on the front roof: angular box with a red lens.
        t.BevelBox(V(-0.5f, 0.98f, 0.22f), V(0.26f, 0.14f, 0.3f), 0.04f, HullDark, Dark);
        t.Box(V(-0.5f, 0.98f, 0.375f), V(0.12f, 0.06f, 0.02f), GlowR);
        // Roof: team panel, cupola with a vision ring, rangefinder bar with lenses, bustle vents with heat glow,
        // blow-out panels.
        float roof = 0.97f;
        t.Box(V(0, roof + 0.005f, -0.3f), V(0.86f, 0.01f, 1.1f), Team);
        t.Box(V(0, roof + 0.005f, 0.42f), V(0.5f, 0.01f, 0.1f), FbTeamDark);
        t.Cylinder(V(0.55f, roof, -0.45f), Axis.Y, 0.11f, 0.18f, 0.16f, 8, HullLight, Hull);
        t.Cylinder(V(0.55f, roof + 0.055f, -0.45f), Axis.Y, 0.03f, 0.185f, 0.185f, 8, GlowC);
        t.Box(V(-0.55f, roof + 0.03f, -0.25f), V(0.3f, 0.06f, 0.34f), HullDark, HullLight); // hatch
        t.Box(V(0, roof + 0.05f, -0.68f), V(0.22f, 0.1f, 0.14f), HullDark);
        t.Box(V(0, roof + 0.15f, -0.68f), V(2.5f, 0.1f, 0.16f), HullLight);
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            t.Box(V(s * 1.24f, roof + 0.15f, -0.595f), V(0.07f, 0.07f, 0.02f), GlowC);
            t.Box(V(s * 0.52f, roof + 0.004f, -0.98f), V(0.42f, 0.01f, 0.14f), Dark);
        }
        t.Box(V(0, roof - 0.13f, -1.17f), V(1.1f, 0.02f, 0.16f), FbGlowHeat);
        for (int k = 0; k < 4; k++) t.Box(V(-0.42f + k * 0.28f, roof - 0.11f, -1.17f), V(0.1f, 0.04f, 0.18f), Dark);
        t.Cylinder(V(-0.7f, roof, -1.0f), Axis.Y, 0.8f, 0.022f, 0.01f, 4, Dark);
        t.Box(V(0.82f, roof + 0.06f, -0.15f), V(0.05f, 0.12f, 0.05f), Dark);
        t.Cylinder(V(0.82f, roof + 0.14f, -0.24f), Axis.Z, 0.2f, 0.07f, 0.08f, 8, HullDark, FbGlowWork);

        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            // Side stripes and skirt plates.
            t.Box(V(s * 1.1f, 0.45f, -0.3f), V(0.02f, 0.11f, 1.2f), Team);
            t.Box(V(s * 1.09f, 0.2f, -0.3f), V(0.04f, 0.18f, 1.4f), HullDark);
            // Smoke launchers on the cheeks, angled up and out.
            var cluster = Matrix4x4.CreateRotationY(s * Deg(35)) * PitchUp(Deg(30)) * T(s * 0.95f, 0.78f, 0.25f);
            foreach (int i in (ReadOnlySpan<int>)[-1, 1])
            foreach (int j in (ReadOnlySpan<int>)[0, 1])
                t.Cylinder(V(i * 0.05f, j * 0.08f, 0), Axis.Z, 0.15f, 0.035f, 0.035f, 6, Dark, Black, cluster);

            // Barrel: sleeve out of the cheek, tube, five coil packs (dark collar, copper winding, cyan band), rails,
            // box muzzle brake with side vents.
            float x = s * 0.46f, y = 0.5f;
            t.Cylinder(V(x, y, 0.5f), Axis.Z, 0.8f, 0.19f, 0.17f, 10, Dark, HullDark);
            t.Cylinder(V(x, y, 1.22f), Axis.Z, 0.07f, 0.19f, 0.19f, 10, Hull);
            t.Cylinder(V(x, y, 1.29f), Axis.Z, 1.45f, 0.09f, 0.08f, 10, FbGun);
            for (int k = 0; k < 5; k++)
            {
                float z = 1.42f + k * 0.2f;
                t.Cylinder(V(x, y, z), Axis.Z, 0.045f, 0.145f, 0.145f, 10, Dark);
                t.Cylinder(V(x, y, z + 0.045f), Axis.Z, 0.06f, 0.125f, 0.125f, 10, FbCopper);
                t.Cylinder(V(x, y, z + 0.105f), Axis.Z, 0.03f, 0.117f, 0.117f, 10, GlowC);
            }
            foreach (int k in (ReadOnlySpan<int>)[-1, 1])
                t.Box(V(x, y + k * 0.125f, 1.92f), V(0.06f, 0.03f, 1.16f), HullLight);
            t.BevelBox(V(x, y, 2.6f), V(0.32f, 0.15f, 0.14f), 0.035f, HullDark, Dark);
            t.BevelBox(V(x, y, 2.82f), V(0.3f, 0.14f, 0.16f), 0.035f, HullDark, Black);
            t.Box(V(x, y, 2.71f), V(0.15f, 0.1f, 0.08f), FbGun);
            // Bustle rack on the turret flank: two rails and three uprights.
            foreach (float yy in (ReadOnlySpan<float>)[0.32f, 0.62f])
                t.Box(V(s * 1.17f, yy, -0.72f), V(0.03f, 0.03f, 0.9f), Dark);
            foreach (float zz in (ReadOnlySpan<float>)[-1.15f, -0.72f, -0.29f])
                t.Box(V(s * 1.15f, 0.47f, zz), V(0.06f, 0.33f, 0.03f), Dark);
        }
    }
}
