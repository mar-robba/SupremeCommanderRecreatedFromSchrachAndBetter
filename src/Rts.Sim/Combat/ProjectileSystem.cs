using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Strategic;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// Moves projectiles, detects impacts and emits damage events.
/// PARALLEL phase over Projectiles.AliveList (projectiles alive at the start of the tick; the ones fired this tick
/// start moving next tick): each projectile integrates its own state (gravity, missile homing) and records its
/// end of life into per-chunk buffers. SEQUENTIAL phase: impacts are applied in chunk order (damage events,
/// effects) and slots freed, then the alive list is rebuilt so snapshots include this tick's new shots.
/// Impact rules:
/// - Straight shots/missiles hit the first enemy collision sphere along their path (any enemy on a layer the
///   weapon can target), else stop at the ground/water surface.
/// - Ballistic shells and bombs explode on ground/water contact (or on their target's sphere).
/// - Flak (area weapon fired at an aircraft) bursts at its closest approach when the target is inside the blast,
///   else at its aim point (predicted intercept), else when its lifetime runs out.
/// - Missiles steer (limited turn rate) toward the predicted intercept point of their target.
/// - DamageRadius &gt; 0 → AreaDamageEvent (layers = weapon TargetMask), else DamageEvent to the unit hit
///   (ground hits damage the nearest enemy whose sphere contains the impact point, if any).
/// - Shields (Strategic module): a segment entering an up enemy shield dome from outside before any other impact
///   is absorbed there (damage to the shield, no area damage); bombs that start inside an enemy dome (released by
///   an aircraft flying inside it) are absorbed by it at once. If the shield already collapsed earlier in the same
///   tick the projectile flies on. Strategic missiles/interceptors are stepped by Strategic/MissileSystem.
/// </summary>
public static class ProjectileSystem
{
    /// <summary>Missile turn rate in radians per second.</summary>
    public const float HomingTurnRate = 5f;
    /// <summary>Straight shots only collide with terrain this far below the surface (grazing shots fly on).</summary>
    public const float StraightGroundTolerance = 0.3f;
    private const int Chunk = 256;
    /// <summary>(M4) A missile with a fuel limit (WeaponBlueprint.FuelTime) lives FuelTime + this: the last seconds it
    /// falls ballistic without steering (ProjectileFlags.OutOfFuel), then expires.</summary>
    public const float FuelFallTime = 5f;
    private static readonly float HomingCos = DMath.Cos(HomingTurnRate * SimWorld.Dt);
    private static readonly float HomingSin = DMath.Sin(HomingTurnRate * SimWorld.Dt);

    public static void Run(SimWorld w)
    {
        var s = CombatState.Of(w);
        s.Prepare(w);
        s.Cover.Refresh(w); // (M3) wrecks as cover
        var P = w.Projectiles;
        var strat = StrategicState.Of(w);
        Naval.Torpedoes.Intercept(w, s); // sequential: torpedo defense shoots down torpedoes before they move
        int n = P.AliveCount;
        s.Impacts.Reset(Par.ChunkCount(n, Chunk));
        Par.For(n, Chunk, w, static (w, c, start, end) =>
        {
            var s = CombatState.Of(w);
            var P = w.Projectiles;
            var strat = StrategicState.Of(w);
            var impacts = s.Impacts[c];
            for (int k = start; k < end; k++)
            {
                int p = P.AliveList[k];
                if (!P.Alive[p]) continue;
                if (strat.IsMissile(P, p)) MissileSystem.Step(w, strat, p, impacts);
                else Step(w, s, strat, p, impacts);
            }
        });

        for (int c = 0; c < s.Impacts.ChunkCount; c++)
        {
            var impacts = s.Impacts[c];
            for (int k = 0; k < impacts.Count; k++)
            {
                int p = impacts[k].Projectile;
                if (!P.Alive[p]) continue; // destroyed earlier this tick (intercepted missile)
                if (Apply(w, impacts[k])) P.Free(p);
            }
            impacts.Clear();
        }
        P.RebuildAliveList();
    }

    private static void Step(SimWorld w, CombatState s, StrategicState strat, int p, List<ProjectileImpact> impacts)
    {
        var P = w.Projectiles;
        if ((P.Flags[p] & ProjectileFlags.Torpedo) != 0) { Naval.Torpedoes.Step(w, s, p, impacts); return; }
        var u = w.Units;
        var terrain = w.Terrain;
        const float dt = SimWorld.Dt;
        var flags = P.Flags[p];
        var pos0 = P.Pos[p];
        var vel = P.Vel[p];
        var th = P.Target[p];
        int tj = u.IsActive(th) ? th.Index : -1;

        if ((flags & ProjectileFlags.Homing) != 0)
        {
            // (M4) per-weapon turn rate and fuel (WeaponBlueprint.TurnRate / FuelTime)
            float hc = HomingCos, hs = HomingSin;
            bool fuel = false;
            var cu = s.Catalog.Units;
            int sb = P.SourceBp[p], swi = P.WeaponIndex[p];
            if ((uint)sb < (uint)cu.Length && (uint)swi < (uint)cu[sb].Weapons.Length)
            {
                ref readonly var hw = ref cu[sb].Weapons[swi];
                hc = hw.HomingCos;
                hs = hw.HomingSin;
                fuel = hw.FuelLimited;
            }
            if (fuel && P.TimeLeft[p] <= FuelFallTime)
            {
                // out of fuel: no more steering, it falls (own slot: parallel-safe)
                flags = (flags & ~ProjectileFlags.Homing) | ProjectileFlags.OutOfFuel;
                P.Flags[p] = flags;
                P.Gravity[p] = Ballistics.Gravity;
                Testing.SimCoverage.Hit(w, Testing.CoverageEvent.MissileOutOfFuel);
            }
            else if (tj >= 0)
            {
                // Lead pursuit: steer at the predicted intercept point (handles circling aircraft).
                var aim = Ballistics.LeadStraight(pos0, s.Center(u, tj), u.Move[tj].Velocity, s.Omega[tj], MathF.Max(1f, DMath.Length(vel)), out _);
                vel = Ballistics.Steer(vel, aim - pos0, hc, hs);
            }
        }
        float g = P.Gravity[p];
        if (g != 0) vel.Y -= g * dt;
        var pos1 = pos0 + vel * dt;
        float life = P.TimeLeft[p] - dt;
        P.Pos[p] = pos1;
        P.Vel[p] = vel;
        P.TimeLeft[p] = life;

        bool ballistic = (flags & ProjectileFlags.Ballistic) != 0;

        // Ground / water surface crossing along the segment (param in [0,1], 2 = none).
        float tol = ballistic ? 0f : StraightGroundTolerance;
        float h1 = pos1.Y - terrain.GetSurfaceHeight(new Vector2(pos1.X, pos1.Z)) + tol;
        float groundT = 2f;
        if (h1 < 0)
        {
            float h0 = pos0.Y - terrain.GetSurfaceHeight(new Vector2(pos0.X, pos0.Z)) + tol;
            groundT = h0 <= 0 ? 0 : h0 / (h0 - h1);
        }

        // Enemy shield dome entered from outside on this segment (Strategic module): absorbs the projectile unless
        // something else happens first. shieldT = 2 when none.
        // Bombs released by an aircraft flying INSIDE an enemy dome are absorbed by it at once (shieldT = -1: before
        // anything else on the segment), so bombers can't bomb under shields; other shots fired inside pass out.
        float shieldT;
        int shieldEntry = (flags & ProjectileFlags.Bomb) != 0 ? ShieldSystem.FirstContaining(strat, P.Army[p], pos0) : -1;
        if (shieldEntry >= 0) shieldT = -1f;
        else shieldEntry = ShieldSystem.FirstEntry(strat, P.Army[p], pos0, pos1, out shieldT);
        if (shieldEntry >= 0 && shieldT <= groundT)
        {
            groundT = 2f; // the ground beyond the dome is never reached
        }
        else if (shieldEntry >= 0) { shieldEntry = -1; shieldT = 2f; }

        // Flak fuse: burst at the closest approach to the air target if it is inside the blast, or when passing the
        // aim point (timed fuse set to the predicted intercept); if both happen this tick, the burst nearer the target.
        if ((flags & ProjectileFlags.ProximityFuse) != 0)
        {
            bool burst = false;
            var at = pos1;
            float best = float.MaxValue;
            bool air = tj >= 0 && s.Layer[tj] == LayerMask.Air;
            var c = air ? s.Center(u, tj) : P.TargetPos[p];
            if (air)
            {
                float t = Ballistics.ClosestParam(pos0, pos1, c);
                var pt = DMath.Lerp(pos0, pos1, t);
                float d2 = DMath.DistanceSquared(pt, c);
                var ti = s.Catalog.Units[u.Bp[tj]];
                float lethal = P.DamageRadius[p] + ti.TargetRadius;
                if (t <= groundT && (t < 1f || d2 <= ti.HitRadius * ti.HitRadius) && d2 <= lethal * lethal)
                {
                    burst = true; at = pt; best = d2;
                }
            }
            float ta = Ballistics.ClosestParam(pos0, pos1, P.TargetPos[p]);
            if (ta < 1f && ta <= groundT)
            {
                var pa = DMath.Lerp(pos0, pos1, ta);
                float d2 = DMath.DistanceSquared(pa, c);
                if (!burst || d2 < best) { burst = true; at = pa; }
            }
            if (burst && (shieldEntry < 0 || Ballistics.ClosestParam(pos0, pos1, at) <= shieldT))
            {
                impacts.Add(new ProjectileImpact { Projectile = p, Kind = ImpactKind.Burst, Unit = -1, Pos = at });
                return;
            }
        }

        // Direct hits on unit collision spheres.
        int hit = -1;
        float hitT = 2f;
        var mask = WeaponMask(w, p);
        if (!ballistic)
        {
            var v = new HitVisitor
            {
                W = w, S = s, Army = P.Army[p], Mask = mask, A = pos0, B = pos1, BestT = 2f, Best = -1,
            };
            var mid = new Vector2(pos0.X + pos1.X, pos0.Z + pos1.Z) * 0.5f;
            float half = DMath.Length(new Vector2(pos1.X - pos0.X, pos1.Z - pos0.Z)) * 0.5f;
            s.ForEachInRadius(w, mid, half + s.Catalog.MaxRadius + CombatState.GridSlack, s.EnemyArmies[P.Army[p]], ref v);
            hit = v.Best;
            hitT = v.BestT;
        }
        else if (tj >= 0)
        {
            float t = Ballistics.SegmentSphere(pos0, pos1, s.Center(u, tj), s.Catalog.Units[u.Bp[tj]].HitRadius);
            if (t >= 0) { hit = tj; hitT = t; }
        }
        // (M3) Wrecks give cover (Combat/WreckCover): a straight shot that enters a wreck dome before the unit, the
        // ground and a shield stops on the wreck, whoever fired it.
        if (!ballistic && s.Cover.Count > 0)
        {
            int wreck = s.Cover.FirstHit(w.Props, pos0, pos1, out float wreckT);
            if (wreck >= 0 && wreckT < hitT && wreckT <= groundT && wreckT <= shieldT)
            {
                impacts.Add(new ProjectileImpact { Projectile = p, Kind = ImpactKind.Wreck, Unit = -1, Prop = wreck, Pos = DMath.Lerp(pos0, pos1, wreckT) });
                return;
            }
        }
        if (hit >= 0 && hitT <= groundT && hitT <= shieldT)
        {
            impacts.Add(new ProjectileImpact { Projectile = p, Kind = ImpactKind.Unit, Unit = hit, Pos = DMath.Lerp(pos0, pos1, hitT) });
            return;
        }
        if (shieldEntry >= 0)
        {
            ref var dome = ref strat.Index.Entries[shieldEntry];
            var at = shieldT < 0 ? ShieldIndex.SurfaceAbove(dome, pos0) : DMath.Lerp(pos0, pos1, shieldT);
            impacts.Add(new ProjectileImpact { Projectile = p, Kind = ImpactKind.Shield, Unit = dome.Unit, Pos = at });
            return;
        }

        if (groundT <= 1f)
        {
            var gp = DMath.Lerp(pos0, pos1, groundT);
            int victim = P.DamageRadius[p] > 0 ? -1 : NearestEnemyAt(w, s, P.Army[p], mask, gp);
            impacts.Add(new ProjectileImpact { Projectile = p, Kind = ImpactKind.Ground, Unit = victim, Pos = gp });
            return;
        }

        if (life <= 0)
        {
            var kind = (flags & ProjectileFlags.ProximityFuse) != 0 ? ImpactKind.Burst : ImpactKind.Expire;
            impacts.Add(new ProjectileImpact { Projectile = p, Kind = kind, Unit = -1, Pos = pos1 });
            return;
        }

        if (pos1.X < -8 || pos1.Z < -8 || pos1.X > terrain.Width + 8 || pos1.Z > terrain.Height + 8)
            impacts.Add(new ProjectileImpact { Projectile = p, Kind = ImpactKind.Expire, Unit = -1, Pos = pos1 });
    }

    private static LayerMask WeaponMask(SimWorld w, int p)
    {
        var P = w.Projectiles;
        var weapons = w.Blueprints[P.SourceBp[p]].Weapons;
        int wi = P.WeaponIndex[p];
        return (uint)wi < (uint)weapons.Length ? weapons[wi].TargetMask : LayerMask.All;
    }

    /// <summary>Sequential: damage + effects for one finished projectile. Returns false if the projectile flies on
    /// (it hit a shield that collapsed earlier this tick).</summary>
    private static bool Apply(SimWorld w, in ProjectileImpact imp)
    {
        var P = w.Projectiles;
        int p = imp.Projectile;
        Testing.SimCoverage.Impact(w, imp);
        switch (imp.Kind)
        {
            case ImpactKind.Expire: return true;
            case ImpactKind.Shield: return ShieldSystem.Damage(w, imp.Unit, P.Damage[p], imp.Pos, P.SourceBp[p], P.WeaponIndex[p]);
            case ImpactKind.Intercept: MissileSystem.ApplyIntercept(w, p, imp.Pos); return true;
            case ImpactKind.Detonation: MissileSystem.Detonate(w, p, imp.Pos); return true;
        }
        float radius = P.DamageRadius[p];
        int army = P.Army[p];
        int bp = P.SourceBp[p];
        EmpStun.OnImpact(w, bp, P.WeaponIndex[p], army, new Vector2(imp.Pos.X, imp.Pos.Z), imp.Unit); // EMP weapons
        var wbs = w.Blueprints[bp].Weapons;
        var wb = (uint)P.WeaponIndex[p] < (uint)wbs.Length ? wbs[P.WeaponIndex[p]] : null;
        if (radius > 0)
        {
            var ev = new AreaDamageEvent
            {
                Center = new Vector2(imp.Pos.X, imp.Pos.Z),
                Radius = radius,
                Amount = P.Damage[p],
                Source = P.Source[p],
                SourceArmy = army,
                Layers = WeaponMask(w, p),
                Falloff = wb?.DamageFalloff ?? 0.5f, // (M4)
                SparesFriends = wb != null && !wb.DamageFriendly,
                DamageType = wb?.DamageTypeIndex ?? 0, // (U1)
            };
            w.Events.AreaDamage.Add(ev);
            if (wb?.DoT != null) DamageOverTime.Queue(w, wb, ev, true, UnitHandle.None, ev.Amount, ev.Source, army); // (M4)
            if ((P.Flags[p] & ProjectileFlags.Overcharge) != 0) OverchargeSystem.TagLastAreaDamage(w, bp, P.WeaponIndex[p], imp.Pos, radius, army);
            CombatFx.Add(w, EffectKind.Explosion, imp.Pos, radius, army, bp, P.WeaponIndex[p]);
            return true;
        }
        if (imp.Kind == ImpactKind.Wreck) PropSystem.HurtWreck(w, imp.Prop, P.Damage[p]); // (M3) splash shots: the area event above
        else if (imp.Unit >= 0 && w.Units.IsActive(imp.Unit))
        {
            w.Events.Damage.Add(new DamageEvent
            {
                Target = w.Units.HandleOf(imp.Unit),
                Source = P.Source[p],
                SourceArmy = army,
                Amount = P.Damage[p],
                DamageType = wb?.DamageTypeIndex ?? 0, // (U1)
            });
            if (wb?.DoT != null) DamageOverTime.Queue(w, wb, default, false, w.Units.HandleOf(imp.Unit), P.Damage[p], P.Source[p], army); // (M4)
        }
        CombatFx.Add(w, EffectKind.Impact, imp.Pos, 0.5f, army, bp, P.WeaponIndex[p]);
        return true;
    }

    private static int NearestEnemyAt(SimWorld w, CombatState s, int army, LayerMask mask, Vector3 pos)
    {
        var v = new NearestVisitor { W = w, S = s, Army = army, Mask = mask, Pos = new Vector2(pos.X, pos.Z), Best = -1, BestD2 = float.MaxValue };
        s.ForEachInRadius(w, v.Pos, s.Catalog.MaxRadius + 0.5f + CombatState.GridSlack, s.EnemyArmies[army], ref v);
        return v.Best;
    }

    /// <summary>Earliest enemy collision sphere crossed by segment A→B (ties: lowest index).</summary>
    private struct HitVisitor : IUnitVisitor
    {
        public SimWorld W;
        public CombatState S;
        public int Army;
        public LayerMask Mask;
        public Vector3 A, B;
        public float BestT;
        public int Best;

        public bool Visit(int j)
        {
            var u = W.Units;
            if (!S.IsEnemyArmy(Army, u.Army[j])) return true;
            if ((S.Layer[j] & Mask) == 0) return true;
            if (!u.IsActive(j)) return true;
            var info = S.Catalog.Units[u.Bp[j]];
            float t = info.IsWall ? Walls.SegmentHit(W, j, A, B) : Ballistics.SegmentSphere(A, B, S.Center(u, j), info.HitRadius); // walls: box (Combat/Walls)
            if (t < 0 || t > BestT || (t == BestT && j > Best)) return true;
            BestT = t;
            Best = j;
            return true;
        }
    }

    /// <summary>Nearest enemy whose radius (+0.5) contains the point (ground hits of single-target weapons).</summary>
    private struct NearestVisitor : IUnitVisitor
    {
        public SimWorld W;
        public CombatState S;
        public int Army;
        public LayerMask Mask;
        public Vector2 Pos;
        public int Best;
        public float BestD2;

        public bool Visit(int j)
        {
            var u = W.Units;
            if (!S.IsEnemyArmy(Army, u.Army[j])) return true;
            if ((S.Layer[j] & Mask) == 0) return true;
            if (!u.IsActive(j)) return true;
            float d2 = DMath.DistanceSquared(u.Pos[j], Pos);
            float r = S.Catalog.Units[u.Bp[j]].TargetRadius + 0.5f;
            if (d2 > r * r || d2 > BestD2 || (d2 == BestD2 && j > Best)) return true;
            Best = j;
            BestD2 = d2;
            return true;
        }
    }
}
