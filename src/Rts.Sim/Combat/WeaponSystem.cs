using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// Turret aiming and firing. PARALLEL decision phase (each unit writes only its own WeaponState) that appends
/// <see cref="ShotRequest"/>s to per-chunk buffers, then a SEQUENTIAL phase that spawns projectiles (or applies
/// beam damage) in chunk order, so projectile slots/ids are identical for any thread count.
/// - Turret yaw (WeaponState.TurretHeading, world space) turns at TurretTurnRate; fires when the target is within
///   [MinRange, Range + target radius] horizontally and the yaw error is within FiringTolerance.
/// - Moving targets are led using their MoveState.Velocity. Ballistic weapons solve a gravity arc for their
///   MuzzleVelocity (high arc for indirect-fire units). Bombs (Ballistic + MuzzleVelocity 0) are released when
///   the predicted impact point (plane velocity, free fall) lands within Range of the predicted target position.
///   Beams (MuzzleVelocity 0, not ballistic) hit instantly.
/// - Cooldown = 1 / RateOfFire (fractional remainders carried over so average rates are exact).
/// </summary>
public static class WeaponSystem
{
    private const int Chunk = 128;
    private const float CooldownEps = 1e-4f;

    public static void InitUnit(SimWorld w, int i, UnitBlueprint bp)
    {
        var ws = w.Units.WeaponsOf(i);
        for (int k = 0; k < ws.Length; k++)
        {
            ws[k].TurretHeading = w.Units.Heading[i];
            ws[k].TurretPitch = 0;
            ws[k].Cooldown = 0;
            ws[k].RetargetTimer = (i + k) % 3;
            if (k < bp.Weapons.Length && bp.Weapons[k].AimDelay > 0) ws[k].SalvoTimer = Wait(bp.Weapons[k]); // (G6)
        }
    }

    public static void Run(SimWorld w)
    {
        var s = CombatState.Of(w);
        s.Prepare(w);
        var u = w.Units;
        int n = u.AliveCount;
        s.Shots.Reset(Par.ChunkCount(n, Chunk));
        Par.For(n, Chunk, w, static (w, c, start, end) =>
        {
            var s = CombatState.Of(w);
            var u = w.Units;
            var shots = s.Shots[c];
            for (int k = start; k < end; k++) UpdateUnit(w, s, u.AliveList[k], shots);
        });

        // Sequential: spawn in chunk order (deterministic slot allocation).
        for (int c = 0; c < s.Shots.ChunkCount; c++)
        {
            var shots = s.Shots[c];
            for (int k = 0; k < shots.Count; k++) Emit(w, shots[k]);
            shots.Clear();
        }

        for (int k = 0; k < n; k++)
        {
            int i = u.AliveList[k];
            if (s.Engaged[i] != 0) u.Flags[i] |= UnitFlags.Firing;
            else u.Flags[i] &= ~UnitFlags.Firing;
        }
    }

    /// <summary>(G6) <see cref="WeaponBlueprint.AimDelay"/> still to wait after a tick off the aim; one tick more than the delay,
    /// because the game draws between the last two ticks.</summary>
    private static float Wait(WeaponBlueprint wbp) => wbp.AimDelay + SimWorld.Dt;

    /// <summary>One tick of turret yaw toward <paramref name="desired"/>.</summary>
    private static float Turn(in WeaponInfo wi, float turret, float desired, float hull) => wi.HasArc
        ? WeaponArcs.Slew(wi, turret, desired, hull, wi.TurnRate * SimWorld.Dt) // (M4) turret arc
        : DMath.RotateTowards(turret, desired, wi.TurnRate * SimWorld.Dt);

    private static void UpdateUnit(SimWorld w, CombatState s, int i, List<ShotRequest> shots)
    {
        var u = w.Units;
        s.Engaged[i] = 0;
        if (!u.IsActive(i) || !u.IsComplete(i) || (u.Flags[i] & UnitFlags.Stunned) != 0) return; // EMP stun: no firing
        var info = s.Catalog.Units[u.Bp[i]];
        if (info.Weapons.Length == 0) return;
        var bp = w.Blueprints[u.Bp[i]];
        const float dt = SimWorld.Dt;
        var pos = u.Pos[i];
        float elev = u.Elevation[i];
        bool engaged = false;
        bool submerged = Naval.Submarines.WeaponsUnderwater(w, i); // divers (Atlantis), seabed walkers: only torpedoes + FiresSubmerged

        // (G6) the weapons that ride another's mount come after it: they read where it points this tick
        for (int n = 0; n < 2 * info.Weapons.Length; n++)
        {
            int wi = n % info.Weapons.Length;
            int mount = WeaponArcs.Mount(bp, wi);
            if ((mount >= 0) != (n >= info.Weapons.Length)) continue;
            ref var ws = ref u.Weapons[i * UnitStore.MaxWeapons + wi];
            ref readonly var winfo = ref info.Weapons[wi];
            var wbp = bp.Weapons[wi];
            if (winfo.Kind == WeaponKind.Manual) continue; // silo / missile defense (Strategic module)
            ws.Cooldown -= dt;
            if (ws.Cooldown < -dt) ws.Cooldown = -dt; // no burst after idling
            if (ws.SalvoLeft > 0) ws.SalvoTimer -= dt; // (U1) salvo / beam pulses pending
            if (winfo.Kind == WeaponKind.AntiTorpedo) continue; // torpedo defense: fired by Naval/Torpedoes.Intercept
            if (mount >= 0) ws.TurretHeading = u.Weapons[i * UnitStore.MaxWeapons + mount].TurretHeading;
            if ((submerged && !Naval.Submarines.FiresSubmerged(winfo.Kind, wbp)) || Naval.WalkingShips.TorpedoesHeld(w, i, bp, winfo.Kind))
            {
                ws.Target = UnitHandle.None; // own slot (parallel-safe); re-acquired after surfacing
                ws.SalvoLeft = 0;
                if (wbp.AimDelay > 0) ws.SalvoTimer = Wait(wbp);
                if (mount < 0) ws.TurretHeading = DMath.RotateTowards(ws.TurretHeading, u.Heading[i], winfo.TurnRate * dt);
                ws.TurretPitch = WeaponArcs.HasPitch(wbp) ? WeaponArcs.Elevate(wbp, ws.TurretPitch, 0, dt) : 0;
                continue;
            }

            // What are we shooting at?
            int tj = -1;
            Vector3 tc;
            Vector2 tv = Vector2.Zero;
            float tom = 0, tr = 0;
            if (u.IsActive(ws.Target))
            {
                tj = ws.Target.Index;
                tc = s.Center(u, tj);
                tv = u.Move[tj].Velocity;
                tom = s.Omega[tj];
                tr = s.Catalog.Units[u.Bp[tj]].TargetRadius;
            }
            else if (ws.HasGroundTarget)
            {
                var g = ws.GroundTarget;
                tc = new Vector3(g.X, w.Terrain.GetSurfaceHeight(g), g.Y);
            }
            else
            {
                // Idle: turret returns to the hull heading; a pending salvo / beam ends.
                ws.SalvoLeft = 0;
                if (wbp.AimDelay > 0) ws.SalvoTimer = Wait(wbp);
                if (mount < 0 && WeaponArcs.Borrower(u, i, bp, wi) < 0) // (G6) a mount lent to a rider stays with it
                    ws.TurretHeading = DMath.RotateTowards(ws.TurretHeading, u.Heading[i], winfo.TurnRate * dt);
                ws.TurretPitch = WeaponArcs.HasPitch(wbp) ? WeaponArcs.Elevate(wbp, ws.TurretPitch, 0, dt) : 0;
                continue;
            }

            if (winfo.Kind == WeaponKind.Bomb)
            {
                if (UpdateBomb(w, s, i, wi, ref ws, winfo, wbp, tj, tc, tv, tom, tr, shots)) engaged = true;
                continue;
            }

            var muzzle = new Vector3(pos.X, submerged ? Naval.Submarines.UnderwaterMuzzleY(w, elev + info.MuzzleHeight, winfo.Kind) : elev + info.MuzzleHeight, pos.Y);
            Vector3 aim, launch;
            float flight;
            bool solution = true;
            bool high = winfo.HighArc;
            switch (winfo.Kind)
            {
                case WeaponKind.Ballistic:
                    solution = Ballistics.SolveArc(muzzle, tc, wbp.MuzzleVelocity, Ballistics.Gravity, high, out launch, out flight);
                    // Mavor: a ridge in the way of the low arc -> lob it over (a pure function of terrain + positions).
                    if (solution && !high && wbp.HighArcWhenBlocked && !LineOfFire.IsArcClear(w.Terrain, muzzle, launch, flight)
                        && Ballistics.SolveArc(muzzle, tc, wbp.MuzzleVelocity, Ballistics.Gravity, true, out var hl, out var hf))
                    {
                        high = true;
                        launch = hl;
                        flight = hf;
                    }
                    aim = tc;
                    if (tv != Vector2.Zero)
                    {
                        var tp = new Vector2(tc.X, tc.Z);
                        for (int it = 0; it < 3; it++)
                        {
                            var pp = Ballistics.PredictPosition(tp, tv, tom, flight);
                            aim = new Vector3(pp.X, tc.Y, pp.Y);
                            solution = Ballistics.SolveArc(muzzle, aim, wbp.MuzzleVelocity, Ballistics.Gravity, high, out launch, out flight);
                        }
                    }
                    break;
                case WeaponKind.Beam:
                    aim = tc;
                    launch = Vector3.Zero;
                    flight = 0;
                    break;
                case WeaponKind.Torpedo:
                    aim = Ballistics.LeadStraight(muzzle, tc, tv, tom, wbp.MuzzleVelocity, out flight);
                    launch = Rts.Sim.Naval.Torpedoes.LaunchVelocity(muzzle, aim, wbp.MuzzleVelocity, ws.TurretHeading);
                    break;
                default:
                    aim = Ballistics.LeadStraight(muzzle, tc, tv, tom, wbp.MuzzleVelocity, out flight);
                    launch = SafeDir(aim - muzzle, ws.TurretHeading) * wbp.MuzzleVelocity;
                    break;
            }

            var toAim = new Vector2(aim.X - pos.X, aim.Z - pos.Y);
            float desiredYaw = DMath.LengthSquared(toAim) > 1e-6f ? DMath.HeadingOf(toAim) : ws.TurretHeading;
            if (mount < 0) ws.TurretHeading = Turn(winfo, ws.TurretHeading, desiredYaw, u.Heading[i]);
            else if (WeaponArcs.Borrower(u, i, bp, mount) == wi) // (G6) the mount is idle: it serves this target
            {
                ref var mws = ref u.Weapons[i * UnitStore.MaxWeapons + mount];
                mws.TurretHeading = ws.TurretHeading = Turn(info.Weapons[mount], mws.TurretHeading, desiredYaw, u.Heading[i]);
            }
            float desiredPitch = winfo.Kind == WeaponKind.Ballistic
                ? DMath.Atan2(launch.Y, DMath.Length(new Vector2(launch.X, launch.Z)))
                : DMath.Atan2(aim.Y - muzzle.Y, MathF.Max(1e-3f, DMath.Length(toAim)));
            bool hasPitch = WeaponArcs.HasPitch(wbp);
            ws.TurretPitch = hasPitch ? WeaponArcs.Elevate(wbp, ws.TurretPitch, desiredPitch, dt) : desiredPitch; // (G6)
            bool onTarget = MathF.Abs(DMath.AngleDiff(ws.TurretHeading, desiredYaw)) <= winfo.Tolerance
                && (!hasPitch || MathF.Abs(ws.TurretPitch - desiredPitch) <= winfo.Tolerance);
            // (G6) the drawn mount may still be on its way: the salvo timer, free between salvos, holds the wait (not the cooldown,
            // which the snapshot reads as a shot). Counted out of range too: the mount is on its way whenever there is a target.
            bool settling = false;
            if (wbp.AimDelay > 0 && ws.SalvoLeft == 0)
            {
                if (!onTarget) ws.SalvoTimer = Wait(wbp);
                else if (ws.SalvoTimer > CooldownEps) ws.SalvoTimer -= dt;
                settling = ws.SalvoTimer > CooldownEps;
            }

            float d2 = DMath.DistanceSquared(pos, new Vector2(tc.X, tc.Z));
            float maxR = wbp.Range + tr;
            if (d2 > maxR * maxR || d2 < wbp.MinRange * wbp.MinRange) continue;
            engaged = true;
            if (winfo.RequiresDeploy && !Deploy.IsDeployed(u, i)) continue; // (U1) fires only while deployed
            bool salvoShot = ws.SalvoLeft > 0; // (U1) the next shot of a salvo / beam pulse
            if ((salvoShot ? ws.SalvoTimer : ws.Cooldown) > CooldownEps || !solution) continue;
            if (!onTarget || settling) continue;
            if (wbp.EnergyPerShot > 0 && !Experimental.WeaponEnergy.TryConsume(w, i, wi, wbp.EnergyPerShot)) continue; // Mavor: charge first
            float ocDamage = 0; // ACU Overcharge: this shot spends the held charge (Combat/OverchargeSystem)
            bool oc = !salvoShot && wbp.Overcharge != null && (u.Flags[i] & OverchargeSystem.ArmedFlags) != 0 && OverchargeSystem.TryShot(w, i, wbp.Overcharge, out ocDamage);

            if (salvoShot)
            {
                ws.SalvoLeft--;
                ws.SalvoTimer += winfo.SalvoDelay;
            }
            else
            {
                ws.Cooldown += winfo.Reload; // Period + RackReload
                if (winfo.SalvoCount > 1)
                {
                    ws.SalvoLeft = winfo.SalvoCount - 1;
                    ws.SalvoTimer = winfo.SalvoDelay;
                }
            }
            var flashPos = muzzle + new Vector3(DMath.Cos(ws.TurretHeading), 0, DMath.Sin(ws.TurretHeading)) * (bp.Radius * 0.6f);
            if (wbp.Muzzles.Length > 0) // (U1) barrels fire in turn: the shot leaves from this one
            {
                if (ws.NextMuzzle >= wbp.Muzzles.Length) ws.NextMuzzle = 0;
                muzzle = MuzzleWorld(pos, elev, ws.TurretHeading, wbp.Muzzles[ws.NextMuzzle]);
                flashPos = muzzle;
                ws.NextMuzzle = (ws.NextMuzzle + 1) % wbp.Muzzles.Length;
            }
            bool beamPulse = salvoShot && wbp.Beam != null; // a running beam: no new muzzle flash
            if (salvoShot) Testing.SimCoverage.Hit(w, beamPulse ? Testing.CoverageEvent.BeamPulse : Testing.CoverageEvent.SalvoShot);
            int count = oc ? 1 : Math.Max(1, wbp.ProjectilesPerShot);
            for (int p = 0; p < count; p++)
            {
                var a = aim;
                var vel = launch;
                if (wbp.Spread > 0)
                {
                    var rng = w.RandomFor(i, 1 + wi * 64 + p);
                    float r = wbp.Spread * MathF.Sqrt(rng.NextFloat());
                    float ang = rng.NextFloat() * DMath.TwoPi;
                    a.X += DMath.Cos(ang) * r;
                    a.Z += DMath.Sin(ang) * r;
                    if (winfo.Kind == WeaponKind.Ballistic)
                    {
                        if (!Ballistics.SolveArc(muzzle, a, wbp.MuzzleVelocity, Ballistics.Gravity, high, out vel, out _)) vel = launch;
                    }
                    else if (winfo.Kind != WeaponKind.Beam)
                    {
                        vel = SafeDir(a - muzzle, ws.TurretHeading) * wbp.MuzzleVelocity;
                    }
                }

                var flags = ProjectileFlags.None;
                float life;
                switch (winfo.Kind)
                {
                    case WeaponKind.Ballistic:
                        flags |= ProjectileFlags.Ballistic;
                        life = flight * 1.5f + 2f;
                        break;
                    case WeaponKind.Homing:
                        flags |= ProjectileFlags.Homing;
                        life = winfo.FuelLimited ? wbp.FuelTime + ProjectileSystem.FuelFallTime : flight * 2f + 1.5f; // (M4) missile fuel
                        break;
                    case WeaponKind.Torpedo:
                        flags |= ProjectileFlags.Torpedo;
                        vel = Rts.Sim.Naval.Torpedoes.LaunchVelocity(muzzle, a, wbp.MuzzleVelocity, ws.TurretHeading);
                        life = Rts.Sim.Naval.Torpedoes.Lifetime(wbp, muzzle.Y - w.Terrain.WaterLevel);
                        break;
                    default:
                        life = MathF.Max(flight * 1.5f, wbp.Range * 1.25f / MathF.Max(1f, wbp.MuzzleVelocity)) + 0.3f;
                        break;
                }
                if (winfo.ProximityFuse && tj >= 0 && s.Layer[tj] == LayerMask.Air)
                {
                    // Flak: proximity fuse + timed fuse at the predicted intercept point (TargetPos).
                    flags |= ProjectileFlags.ProximityFuse;
                    if (winfo.Kind == WeaponKind.Direct) life = flight + 0.5f;
                }
                if (oc) flags |= ProjectileFlags.Overcharge;

                shots.Add(new ShotRequest
                {
                    Shooter = i,
                    Weapon = wi,
                    Bp = bp.Index,
                    Army = u.Army[i],
                    Source = u.HandleOf(i),
                    Target = tj >= 0 ? ws.Target : UnitHandle.None,
                    Pos = muzzle,
                    Vel = vel,
                    TargetPos = a,
                    Gravity = winfo.Kind == WeaponKind.Ballistic ? Ballistics.Gravity : 0f,
                    Life = life,
                    Damage = oc ? ocDamage : wbp.Damage,
                    DamageRadius = oc ? MathF.Max(0.5f, wbp.Overcharge!.DamageRadius) : wbp.DamageRadius,
                    Flags = flags,
                    Instant = winfo.Kind == WeaponKind.Beam,
                    Flash = p == 0 && !beamPulse,
                    FlashPos = flashPos,
                });
            }
        }

        if (engaged) s.Engaged[i] = 1;
    }

    /// <summary>Bomber logic. Returns true while engaging (target within acquisition range).</summary>
    private static bool UpdateBomb(SimWorld w, CombatState s, int i, int wi, ref WeaponState ws, in WeaponInfo winfo,
        WeaponBlueprint wbp, int tj, Vector3 tc, Vector2 tv, float tom, float tr, List<ShotRequest> shots)
    {
        var u = w.Units;
        var pos = u.Pos[i];
        float elev = u.Elevation[i];
        ws.TurretHeading = u.Heading[i];
        ws.TurretPitch = -DMath.Pi * 0.5f;

        var tpos = new Vector2(tc.X, tc.Z);
        float acq = winfo.AcquireRange + tr;
        bool engaged = DMath.DistanceSquared(pos, tpos) <= acq * acq;
        if (elev - w.Terrain.GetSurfaceHeight(pos) < 1.5f) return engaged; // landed aircraft can't bomb

        var release = new Vector3(pos.X, elev - 0.3f, pos.Y);
        float groundY = tj >= 0 ? u.Elevation[tj] : tc.Y;
        float h = release.Y - groundY;
        float tFall = h > 0 ? MathF.Sqrt(2f * h / Ballistics.Gravity) : 0f;
        var v = u.Move[i].Velocity;
        var impact = pos + v * tFall;
        var predicted = Ballistics.PredictPosition(tpos, tv, tom, tFall);
        // Release when the predicted impact lands within the blast (capped by Range) of the predicted target
        // position, at the best moment: while the target is still ahead by more than one tick of flight, wait.
        float tol = MathF.Min(wbp.Range, MathF.Max(wbp.DamageRadius, 0.5f)) + tr;
        var miss = predicted - impact;
        if (DMath.LengthSquared(miss) > tol * tol) return engaged;
        float speed = DMath.Length(v);
        if (speed > 0.5f && DMath.Dot(miss, v) / speed > speed * SimWorld.Dt) return engaged;
        if (ws.Cooldown > CooldownEps) return engaged;

        ws.Cooldown += winfo.Period;
        int count = Math.Max(1, wbp.ProjectilesPerShot);
        for (int p = 0; p < count; p++)
        {
            var vel = new Vector3(v.X, 0, v.Y);
            if (wbp.Spread > 0)
            {
                var rng = w.RandomFor(i, 1 + wi * 64 + p);
                float r = wbp.Spread * MathF.Sqrt(rng.NextFloat());
                float ang = rng.NextFloat() * DMath.TwoPi;
                float inv = 1f / MathF.Max(0.5f, tFall);
                vel.X += DMath.Cos(ang) * r * inv;
                vel.Z += DMath.Sin(ang) * r * inv;
            }
            shots.Add(new ShotRequest
            {
                Shooter = i,
                Weapon = wi,
                Bp = u.Bp[i],
                Army = u.Army[i],
                Source = u.HandleOf(i),
                Target = tj >= 0 ? ws.Target : UnitHandle.None,
                Pos = release,
                Vel = vel,
                TargetPos = new Vector3(predicted.X, groundY, predicted.Y),
                Gravity = Ballistics.Gravity,
                Life = tFall * 2f + 2f,
                Damage = wbp.Damage,
                DamageRadius = wbp.DamageRadius,
                Flags = ProjectileFlags.Ballistic | ProjectileFlags.Bomb,
                Flash = false,
            });
        }
        return true;
    }

    /// <summary>(V6) The cosmetic <see cref="EffectKind.Beam"/> of a shot: from the visual muzzle (FlashPos) to
    /// <paramref name="end"/>, Size = the pulse interval of a U1 Beam weapon (0 = an instant shot's default).</summary>
    private static void BeamFx(SimWorld w, in ShotRequest shot, Vector3 end)
    {
        var list = w.Events.Effects;
        if (list.Count >= CombatFx.MaxPendingEffects) return;
        var beam = w.Blueprints[shot.Bp].Weapons[shot.Weapon].Beam;
        list.Add(new EffectEvent { Kind = EffectKind.Beam, Pos = shot.FlashPos, Pos2 = end, Size = beam?.TickInterval ?? 0f,
            Army = shot.Army, BlueprintIndex = shot.Bp, WeaponIndex = shot.Weapon, Source = shot.Source });
    }

    /// <summary>(U1) World position of a barrel: offset in turret space (X along (-sin h, cos h), Y up, Z along the
    /// turret heading (cos h, sin h)) from the unit at ground position pos and elevation elev.</summary>
    public static Vector3 MuzzleWorld(Vector2 pos, float elev, float turretHeading, Vector3 offset)
    {
        float c = DMath.Cos(turretHeading), sn = DMath.Sin(turretHeading);
        return new Vector3(pos.X + c * offset.Z - sn * offset.X, elev + offset.Y, pos.Y + sn * offset.Z + c * offset.X);
    }

    private static Vector3 SafeDir(Vector3 v, float fallbackYaw)
    {
        float l = DMath.Length(v);
        return l > 1e-4f ? v / l : new Vector3(DMath.Cos(fallbackYaw), 0, DMath.Sin(fallbackYaw));
    }

    /// <summary>Sequential: turns a shot request into a projectile (or instant beam damage) plus effects.</summary>
    private static void Emit(SimWorld w, in ShotRequest shot)
    {
        Testing.SimCoverage.Shot(w, shot.Bp, shot.Weapon, shot.Flash && (shot.Flags & ProjectileFlags.Overcharge) != 0);
        if (shot.Flash)
            CombatFx.Add(w, EffectKind.MuzzleFlash, shot.FlashPos, 0.4f + MathF.Min(shot.Damage, 200f) / 250f, shot.Army, shot.Bp, shot.Weapon, shot.Source);
        if (shot.Flash && (shot.Flags & ProjectileFlags.Overcharge) != 0)
            CombatFx.Add(w, EffectKind.Overcharge, shot.FlashPos, shot.DamageRadius, shot.Army, shot.Bp, shot.Weapon, shot.Source);

        if (shot.Instant)
        {
            var u = w.Units;
            var mask = w.Blueprints[shot.Bp].Weapons[shot.Weapon].TargetMask;
            var target = shot.Target;
            var cs = CombatState.Of(w);
            var hitPos = u.IsActive(target) ? cs.Center(u, target.Index) : shot.TargetPos;
            if (u.IsActive(target) && !cs.Catalog.Units[u.Bp[target.Index]].IsWall)
            {
                // (owner session 2026-12-16) the beam ends where it enters the target's hitbox (Combat/Hitbox)
                int tj = target.Index;
                var (hc, hs) = Hitbox.Heading(u.Heading[tj]); // not the per-tick cache: a forced target may be off the alive list
                float bt = Hitbox.Segment(cs.Catalog.Units[u.Bp[tj]].Boxes, u.Pos[tj], u.Elevation[tj], hc, hs, shot.Pos, hitPos);
                if (bt > 0f) hitPos = DMath.Lerp(shot.Pos, hitPos, bt);
            }
            // Enemy shield domes between the muzzle and the target absorb the beam (Strategic module).
            int fxBefore = w.Events.Effects.Count;
            if (Strategic.ShieldSystem.TryBlockInstant(w, shot.Army, shot.Pos, hitPos, shot.Damage, shot.Bp, shot.Weapon))
            {
                var fx = w.Events.Effects; // (V6) the beam ends on the dome: the ShieldHit just raised holds the point
                BeamFx(w, in shot, fx.Count > fxBefore && fx[^1].Kind == EffectKind.ShieldHit ? fx[^1].Pos : hitPos);
                return;
            }
            // An enemy wall on the beam's segment takes the hit instead (Combat/Walls).
            int wall = Walls.FirstOnSegment(w, cs, shot.Army, mask, shot.Pos, hitPos, out float wallT);
            if (wall >= 0 && wall != target.Index)
            {
                target = u.HandleOf(wall);
                hitPos = DMath.Lerp(shot.Pos, hitPos, wallT);
            }
            BeamFx(w, in shot, hitPos); // (V6) the beam itself, muzzle → hit
            EmpStun.OnImpact(w, shot.Bp, shot.Weapon, shot.Army, new Vector2(hitPos.X, hitPos.Z), u.IsActive(target) ? target.Index : -1);
            if (shot.DamageRadius > 0)
            {
                w.Events.AreaDamage.Add(new AreaDamageEvent
                {
                    Center = new Vector2(hitPos.X, hitPos.Z), Radius = shot.DamageRadius, Amount = shot.Damage,
                    Source = shot.Source, SourceArmy = shot.Army, Layers = mask,
                    Falloff = w.Blueprints[shot.Bp].Weapons[shot.Weapon].DamageFalloff, // (M4)
                    SparesFriends = !w.Blueprints[shot.Bp].Weapons[shot.Weapon].DamageFriendly,
                    DamageType = w.Blueprints[shot.Bp].Weapons[shot.Weapon].DamageTypeIndex, // (U1)
                });
                if ((shot.Flags & ProjectileFlags.Overcharge) != 0) OverchargeSystem.TagLastAreaDamage(w, shot.Bp, shot.Weapon, hitPos, shot.DamageRadius, shot.Army);
                CombatFx.Add(w, EffectKind.Explosion, hitPos, shot.DamageRadius, shot.Army, shot.Bp, shot.Weapon);
            }
            else
            {
                if (u.IsActive(target))
                    w.Events.Damage.Add(new DamageEvent { Target = target, Source = shot.Source, SourceArmy = shot.Army, Amount = shot.Damage,
                        DamageType = w.Blueprints[shot.Bp].Weapons[shot.Weapon].DamageTypeIndex }); // (U1)
                CombatFx.Add(w, EffectKind.Impact, hitPos, 0.5f, shot.Army, shot.Bp, shot.Weapon);
            }
            return;
        }

        if (w.Blueprints[shot.Bp].Weapons[shot.Weapon].Beam != null) BeamFx(w, in shot, shot.TargetPos); // (V6) a Beam weapon with a projectile: drawn to its aim point
        var P = w.Projectiles;
        int idx = P.Spawn(shot.Pos, shot.Vel, shot.Army, shot.Source, shot.Bp, shot.Weapon, shot.Target, shot.TargetPos,
            shot.Damage, shot.DamageRadius, shot.Life, shot.Gravity);
        if (idx >= 0) P.Flags[idx] = shot.Flags;
    }
}
