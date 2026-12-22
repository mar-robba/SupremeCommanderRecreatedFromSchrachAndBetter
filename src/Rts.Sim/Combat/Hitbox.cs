using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.Combat;

/// <summary>One compiled collision box: its corners in model space (X right, Y up, Z forward along the heading).</summary>
public readonly struct HitBox(Vector3 min, Vector3 max)
{
    public readonly Vector3 Min = min, Max = max;
    public Vector3 Centre => new((Min.X + Max.X) * 0.5f, (Min.Y + Max.Y) * 0.5f, (Min.Z + Max.Z) * 0.5f);
    public float Volume => (Max.X - Min.X) * (Max.Y - Min.Y) * (Max.Z - Min.Z);
}

/// <summary>
/// (owner session 2026-12-16) Unit hitboxes (combat.md "Hitboxes"): every unit is 1-3 boxes taken from its drawn 3D
/// model (<see cref="UnitBlueprint.Hitboxes"/>, <c>data/hitboxes.json</c>), turned with the hull heading (yaw only;
/// Y stays up, also for aircraft). Projectiles of every kind, torpedoes (box footprints on the ground plane) and
/// instant beams stop on the first enemy box they enter. Pure math, no state: the per-tick heading cosines are
/// <see cref="CombatState.HeadCos"/> / <see cref="CombatState.HeadSin"/>.
/// Frame = the drawn model's (client UnitRenderer.AddUnit: forward = (cos h, sin h), model X = up × forward =
/// (sin h, −cos h)): a world point p of a unit at (x, elevation, z) with heading h has model coordinates
/// Z = dx·cos h + dz·sin h, X = dx·sin h − dz·cos h, Y = p.y − elevation. WeaponSystem.MuzzleWorld takes model X the
/// other way round: the X of a blueprint's muzzle is minus the X of the drawn model and of its boxes.
/// </summary>
public static class Hitbox
{
    /// <summary>Smallest box side, so a flat model still has a box a shot can enter.</summary>
    public const float MinSide = 0.1f;

    /// <summary>The blueprint's boxes in model space: its Hitboxes, else one box of Visual.Size on the ground.</summary>
    public static HitBox[] Compile(UnitBlueprint bp)
    {
        if (bp.Hitboxes.Length == 0)
        {
            var s = bp.Visual.Size;
            return [FromSize(new Vector3(s.X, s.Y, s.Z), new Vector3(0, s.Y * 0.5f, 0))];
        }
        var r = new HitBox[bp.Hitboxes.Length];
        for (int i = 0; i < r.Length; i++) r[i] = FromSize(bp.Hitboxes[i].Size, bp.Hitboxes[i].Offset);
        return r;
    }

    private static HitBox FromSize(Vector3 size, Vector3 centre)
    {
        float hx = MathF.Max(MinSide, size.X) * 0.5f, hy = MathF.Max(MinSide, size.Y) * 0.5f, hz = MathF.Max(MinSide, size.Z) * 0.5f;
        return new HitBox(new Vector3(centre.X - hx, centre.Y - hy, centre.Z - hz), new Vector3(centre.X + hx, centre.Y + hy, centre.Z + hz));
    }

    /// <summary>Index of the box with the largest volume (the aim box; ties: the first).</summary>
    public static int MainBox(HitBox[] boxes)
    {
        int best = 0;
        for (int i = 1; i < boxes.Length; i++) if (boxes[i].Volume > boxes[best].Volume) best = i;
        return best;
    }

    /// <summary>Largest distance on the ground plane from the unit's position to a box corner (query margins).</summary>
    public static float Reach(HitBox[] boxes)
    {
        float r2 = 0;
        foreach (var b in boxes)
        {
            float x = MathF.Max(MathF.Abs(b.Min.X), MathF.Abs(b.Max.X)), z = MathF.Max(MathF.Abs(b.Min.Z), MathF.Abs(b.Max.Z));
            r2 = MathF.Max(r2, x * x + z * z);
        }
        return MathF.Sqrt(r2);
    }

    /// <summary>World point → model space of a unit at <paramref name="pos"/> (ground plane), <paramref name="elev"/>,
    /// heading cosine / sine <paramref name="c"/> / <paramref name="s"/>.</summary>
    public static Vector3 ToLocal(Vector3 p, Vector2 pos, float elev, float c, float s)
    {
        float dx = p.X - pos.X, dz = p.Z - pos.Y;
        return new Vector3(dx * s - dz * c, p.Y - elev, dx * c + dz * s);
    }

    /// <summary>Model point → world (inverse of <see cref="ToLocal"/>).</summary>
    public static Vector3 ToWorld(Vector3 m, Vector2 pos, float elev, float c, float s) =>
        new(pos.X + m.Z * c + m.X * s, elev + m.Y, pos.Y + m.Z * s - m.X * c);

    /// <summary>First parameter in [0, 1] where world segment a→b enters one of the boxes (0 if a starts inside one), or -1.</summary>
    public static float Segment(HitBox[] boxes, Vector2 pos, float elev, float c, float s, Vector3 a, Vector3 b)
    {
        var la = ToLocal(a, pos, elev, c, s);
        var lb = ToLocal(b, pos, elev, c, s);
        float best = -1f;
        for (int i = 0; i < boxes.Length; i++)
        {
            float t = Walls.SegmentBox(la, lb, boxes[i].Min, boxes[i].Max);
            if (t >= 0f && (best < 0f || t < best)) best = t;
        }
        return best;
    }

    /// <summary>Torpedoes: first parameter in [0, 1] where ground-plane segment a→b enters a box footprint (0 if a
    /// starts inside one), or -1. Depth does not count (the boxes reach the waterline; a torpedo runs below it).</summary>
    public static float Segment2D(HitBox[] boxes, Vector2 pos, float c, float s, Vector2 a, Vector2 b)
    {
        var la = ToLocal(new Vector3(a.X, 0, a.Y), pos, 0, c, s);
        var lb = ToLocal(new Vector3(b.X, 0, b.Y), pos, 0, c, s);
        float best = -1f;
        for (int i = 0; i < boxes.Length; i++)
        {
            var mn = new Vector3(boxes[i].Min.X, -1f, boxes[i].Min.Z);
            var mx = new Vector3(boxes[i].Max.X, 1f, boxes[i].Max.Z);
            float t = Walls.SegmentBox(la, lb, mn, mx);
            if (t >= 0f && (best < 0f || t < best)) best = t;
        }
        return best;
    }

    /// <summary>Heading cosine / sine as the combat systems use them (DMath: the same bits on every machine).</summary>
    public static (float Cos, float Sin) Heading(float h)
    {
        var (s, c) = DMath.SinCos(h);
        return (c, s);
    }
}
