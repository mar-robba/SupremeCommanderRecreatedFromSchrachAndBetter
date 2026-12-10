using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// Separation and crowd steering of surface units (E5; architecture/pathing.md "Movement step"). One neighbour query
/// per unit, inside the PARALLEL movement step: it reads only the <see cref="PathService.Sep"/> snapshot (last tick's
/// positions / velocities) and writes only the unit it iterates.
/// <list type="bullet">
/// <item>Separation push with the SupCom priorities (<see cref="AddSurfacePush"/>).</item>
/// <item>(E5) Anticipation (GAP2-19, time to collision): a mover predicts contacts within <see cref="Horizon"/> with
///   movers and enemies ahead and bends its desired velocity away from the predicted contact point, magnitude
///   (tH - tau) / tau; oncoming pairs both bias to their own right (Recoil: anti-parallel parties turn the same
///   local side). Idle friends are not avoided: they are pushed aside.</item>
/// <item>(E5) Waiting: a mover close behind a friend that moves the same way caps its speed at the friend's
///   forward speed (plus closing the gap) instead of pushing into it.</item>
/// </list>
/// </summary>
public static partial class MovementSystem
{
    /// <summary>(E5) Time-to-collision horizon of the anticipatory steering, seconds.</summary>
    public const float Horizon = 2f;
    /// <summary>(E5) Extra query reach of a moving unit for anticipation (cells), at most.</summary>
    public const float AnticipationReach = 3f;
    /// <summary>(E5) Crowd steering constants (movebench-tuned, architecture/pathing.md "Movement step").</summary>
    internal static class SteerTune
    {
        /// <summary>Wait behind a same-way friend in my lane (speed capped to its speed + Gain x gap).</summary>
        public static readonly bool Wait = true;
        /// <summary>Time-to-collision avoidance of friends crossing my way: off (it doubled the overlap of two crossing
        /// groups in movebench `cross`; the push handles them).</summary>
        public static readonly bool CrossTtc = false;
        /// <summary>A friend facing within ~45 deg of my way goes "my way".</summary>
        public static readonly float SameWayCos = 0.7f;
        /// <summary>Fraction of the radii sum that counts as contact for the lane test.</summary>
        public static readonly float Contact = 0.95f;
        /// <summary>Gap (cells) within which a follower waits / a queue's head counts as pressed.</summary>
        public static readonly float FollowReach = 1.5f;
        /// <summary>Speed (per s) a follower may close a gap with, above its leader's speed.</summary>
        public static readonly float Gain = 2f;
        /// <summary>A waiting unit gathers stuck time at this rate (a jam whose head never moves still repaths).</summary>
        public static readonly float StuckWait = 0.25f;
        /// <summary>The head of a queue ignores the group pace (else the queue never closes up: 2-3x slower groups).</summary>
        public static readonly bool Press = true;
        /// <summary>The wait never slows a unit below this fraction of its desired speed: a full stop behind friends
        /// clogs a choke (arches form at the mouth; movebench gap6_200 ratio 0.37 at 0, 0.93 at 0.85).</summary>
        public static readonly float Floor = 0.85f;
    }

    private struct SeparationVisitor : IUnitVisitor
    {
        public PathService.SepInfo[] Sep;
        public int Self;
        public int Team;
        public byte Kind;
        public Vector2 Pos;
        public float Radius;
        public float MaxReach2;
        public bool SelfMoving;
        public Vector2 Push;
        // (E5) anticipation: this unit's desired velocity this tick (Speed 0 = no anticipation)
        public Vector2 Fwd;
        public float Speed;
        public Vector2 Avoid;
        public float SpeedCap;
        /// <summary>A friend going my way waits right behind me: group pacing must not hold the queue.</summary>
        public bool Pressed;

        public bool Visit(int j)
        {
            ref var o = ref Sep[j];
            var d = Pos - o.Pos;
            float d2 = DMath.LengthSquared(d);
            if (d2 >= MaxReach2 || j == Self) return true; // cheap rejects first
            // Land-kind units also collide with ships (circle model); ships/subs use NavalMotion.Separation.
            if (o.Kind != Kind && !(Kind == Naval.NavalMotion.KindSurface && o.Kind == Naval.NavalMotion.KindShip)) return true;
            bool air = Kind == 2;
            bool jMoving = o.Moving != 0;
            bool friendly = o.Team == Team;
            if (Speed > 0) Anticipate(ref o, d, friendly, jMoving);
            float reach = Radius + o.Radius;
            if (air) reach += 1f;
            else if (!SelfMoving && jMoving && friendly) reach += 0.8f; // make way early for moving friends
            if (d2 >= reach * reach) return true;
            Vector2 n;
            float dist;
            if (d2 < 1e-8f)
            {
                // Exactly overlapping: deterministic direction from the unit index.
                n = DMath.Dir(Self * 2.399963f);
                dist = 0;
            }
            else
            {
                dist = MathF.Sqrt(d2);
                n = d / dist;
            }
            float overlap = (reach - dist) / reach;
            if (air) Push += n * (overlap * 0.5f);
            else AddSurfacePush(ref Push, n, d, overlap, friendly, SelfMoving, jMoving, o.Vel);
            return true;
        }

        /// <summary>(E5) Time-to-collision avoidance and waiting behind a same-way friend. <paramref name="d"/> = self - other.</summary>
        private void Anticipate(ref PathService.SepInfo o, Vector2 d, bool friendly, bool jMoving)
        {
            if (friendly && !jMoving) return; // idle friends step aside (SupCom priority push)
            var rel = -d;
            float ahead = DMath.Dot(rel, Fwd);
            float r = Radius + o.Radius;
            float cosDir = DMath.Dot(o.Dir, Fwd); // friend's facing vs my desired direction (0 for enemies / ships)
            if (friendly && cosDir > SteerTune.SameWayCos)
            {
                // Same-way friend: never avoided. Who is in front is decided along the pair's common direction (the sum
                // of both): two converging friends never both wait for each other.
                float rc = r * SteerTune.Contact;
                float lat = MathF.Abs(Fwd.X * rel.Y - Fwd.Y * rel.X);
                if (lat >= rc) return; // not in my lane: the push keeps us apart
                float front = DMath.Dot(rel, Fwd + o.Dir);
                if (front < 0)
                {
                    // It queues behind me: group pacing must not hold me (the queue's head keeps going).
                    if (SteerTune.Press && -ahead < r + SteerTune.FollowReach) Pressed = true;
                    return;
                }
                if (!SteerTune.Wait || ahead <= 0) return;
                float gap = ahead - DMath.Sqrt(rc * rc - lat * lat); // distance along my way until contact
                if (gap >= SteerTune.FollowReach) return;
                float along = MathF.Max(0, DMath.Dot(o.Vel, Fwd));
                SpeedCap = MathF.Min(SpeedCap, along + SteerTune.Gain * MathF.Max(0, gap));
                return;
            }
            if (ahead <= 0) return; // behind me: the other unit's business
            if (friendly && !SteerTune.CrossTtc && cosDir > -SteerTune.SameWayCos) return; // crossing friends: push only
            float rt = r + 0.15f;
            var v = Fwd * Speed - o.Vel; // relative velocity (self - other)
            float c = DMath.LengthSquared(rel) - rt * rt;
            if (c <= 0) return; // already in contact: the push handles it
            float a = DMath.LengthSquared(v);
            float b = DMath.Dot(rel, v);
            if (a < 1e-4f || b <= 0) return; // not closing in
            float disc = b * b - a * c;
            if (disc <= 0) return;
            float tau = (b - DMath.Sqrt(disc)) / a;
            if (tau <= 0 || tau >= Horizon) return;
            var dir = -rel + v * tau; // (x_self + v_self tau) - (x_other + v_other tau)
            float dl = DMath.Length(dir);
            var right = new Vector2(Fwd.Y, -Fwd.X);
            dir = dl > 0.25f * rt ? dir / dl : right;
            float oSpeed = DMath.Length(o.Vel);
            if (oSpeed > 0.2f && DMath.Dot(o.Vel, Fwd) < -0.5f * oSpeed) dir += right * 0.5f; // oncoming: both keep to their own right
            float mag = MathF.Min((Horizon - tau) / MathF.Max(tau, 0.05f), 3f);
            Avoid += dir * mag;
        }
    }

    /// <summary>
    /// Surface separation weighting (priorities): movers push through idle friends (0.25), friends both moving 0.6,
    /// idle units yield strongly (1.6) and sideways out of a moving friend's way; enemies push 1:1.
    /// <paramref name="d"/> = self − neighbour center offset (side choice).
    /// </summary>
    internal static void AddSurfacePush(ref Vector2 push, Vector2 n, Vector2 d, float overlap, bool friendly,
        bool selfMoving, bool jMoving, Vector2 jVel)
    {
        float weight = 1f;
        if (friendly)
        {
            if (selfMoving && !jMoving) weight = 0.25f; // push through idle friends; they step aside
            else if (selfMoving && jMoving) weight = 0.6f;
            else if (!selfMoving && jMoving)
            {
                weight = 1.6f;
                float vl = DMath.Length(jVel);
                if (vl > 0.1f)
                {
                    var side = new Vector2(-jVel.Y, jVel.X) / vl;
                    if (DMath.Dot(side, d) < 0) side = -side;
                    push += side * (overlap * 1.2f);
                }
            }
        }
        push += n * (overlap * weight);
    }

    /// <summary>Separation push only (air units, VTOLs: no anticipation).</summary>
    private static Vector2 Separation(SimWorld w, int i, UnitBlueprint bp, Vector2 pos, bool selfMoving)
    {
        float h = 0, s = 0;
        return Separation(w, i, bp, pos, selfMoving, ref h, ref s, 0f, out _);
    }

    /// <summary>
    /// Separation push of a surface / air unit; for a mover (<paramref name="desiredSpeed"/> &gt; 0, surface kind) also
    /// the anticipatory steering and the wait cap, applied to <paramref name="desiredHeading"/> / <paramref name="desiredSpeed"/>.
    /// </summary>
    private static Vector2 Separation(SimWorld w, int i, UnitBlueprint bp, Vector2 pos, bool selfMoving,
        ref float desiredHeading, ref float desiredSpeed, float freeSpeed, out bool waiting)
    {
        waiting = false;
        var paths = w.Paths;
        ref var self = ref paths.Sep[i];
        float maxReach = bp.Radius + paths.MaxMobileRadius + 1f;
        bool anticipate = selfMoving && desiredSpeed > 0.3f && self.Kind == Naval.NavalMotion.KindSurface;
        float speed = anticipate ? desiredSpeed : 0f;
        if (anticipate) maxReach += MathF.Min(AnticipationReach, speed * 0.75f);
        var v = new SeparationVisitor
        {
            Sep = paths.Sep,
            Self = i,
            Team = self.Team,
            Kind = self.Kind,
            Pos = pos,
            Radius = bp.Radius,
            MaxReach2 = maxReach * maxReach,
            SelfMoving = selfMoving,
            Fwd = DMath.Dir(desiredHeading),
            Speed = speed,
            SpeedCap = float.MaxValue,
        };
        VisitNear(w, pos, maxReach, ref v);
        if (anticipate)
        {
            if (v.Pressed && freeSpeed > desiredSpeed) desiredSpeed = freeSpeed; // the head of a queue keeps going
            var avoid = DMath.ClampLength(v.Avoid, 1.5f);
            if (DMath.LengthSquared(avoid) > 1e-6f)
            {
                var dv = v.Fwd + avoid * 0.5f;
                float dl = DMath.Length(dv);
                if (dl > 1e-3f)
                {
                    desiredHeading = DMath.HeadingOf(dv);
                    desiredSpeed *= MathF.Min(1f, dl);
                }
            }
            // Held back by a friend ahead (before the floor: the floor keeps the pressure on): not stuck (StepSurface).
            waiting = v.SpeedCap < 0.8f * desiredSpeed;
            v.SpeedCap = MathF.Max(v.SpeedCap, SteerTune.Floor * desiredSpeed);
            if (v.SpeedCap < desiredSpeed) desiredSpeed = v.SpeedCap;
        }
        return DMath.ClampLength(v.Push, 1.5f);
    }

    /// <summary>(E6 perf) Copies the <see cref="PathService.Sep"/> positions into the spatial grid's entry order
    /// (<see cref="PathService.SepPosByEntry"/>). Sequential, after the Sep snapshot is written, before the parallel step.</summary>
    private static void FillSepByEntry(SimWorld w)
    {
        var paths = w.Paths;
        var entries = w.Grid.Entries;
        var starts = w.Grid.CellStarts;
        int n = starts[^1];
        var pe = paths.SepPosByEntry;
        if (pe == null || pe.Length < entries.Length) pe = paths.SepPosByEntry = new Vector2[entries.Length];
        var sep = paths.Sep;
        for (int e = 0; e < n; e++) pe[e] = sep[entries[e]].Pos;
    }

    /// <summary>
    /// (E6 perf) <see cref="SpatialGrid.ForEachInRadius"/> for the separation visitor: the same cells in the same order,
    /// but a cell wholly beyond the reach is skipped (edge cells never: positions are clamped into them) and a unit is
    /// rejected by its distance from <see cref="PathService.SepPosByEntry"/> (one contiguous array, the same expression
    /// as <see cref="SeparationVisitor.Visit"/>'s first test) before the visitor reads its Sep entry. The visitor sees
    /// exactly the units it would not reject itself, in the same order: results are unchanged.
    /// </summary>
    private static void VisitNear(SimWorld w, Vector2 center, float radius, ref SeparationVisitor v)
    {
        var g = w.Grid;
        var pe = w.Paths.SepPosByEntry!;
        var entries = g.Entries;
        var starts = g.CellStarts;
        float inv = g.InvCellSize, cs = g.CellSize;
        int cols = g.Cols, rows = g.Rows;
        int x0 = Math.Clamp((int)((center.X - radius) * inv), 0, cols - 1);
        int x1 = Math.Clamp((int)((center.X + radius) * inv), 0, cols - 1);
        int z0 = Math.Clamp((int)((center.Y - radius) * inv), 0, rows - 1);
        int z1 = Math.Clamp((int)((center.Y + radius) * inv), 0, rows - 1);
        float r2 = v.MaxReach2;
        float cull = radius + 0.01f, cull2 = cull * cull;
        for (int cz = z0; cz <= z1; cz++)
        {
            float dz = cz == 0 || cz == rows - 1 ? 0f : MathF.Max(0f, MathF.Max(cz * cs - center.Y, center.Y - (cz + 1) * cs));
            for (int cx = x0; cx <= x1; cx++)
            {
                float dx = cx == 0 || cx == cols - 1 ? 0f : MathF.Max(0f, MathF.Max(cx * cs - center.X, center.X - (cx + 1) * cs));
                if (dx * dx + dz * dz > cull2) continue;
                int c = cz * cols + cx;
                for (int e = starts[c], end = starts[c + 1]; e < end; e++)
                {
                    var d = center - pe[e];
                    if (DMath.LengthSquared(d) >= r2) continue;
                    v.Visit(entries[e]);
                }
            }
        }
    }
}
